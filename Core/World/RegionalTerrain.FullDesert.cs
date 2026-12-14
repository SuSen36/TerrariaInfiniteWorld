using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Terraria;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private readonly object _desertLock = new();
    internal object GenerationLock => _desertLock;
    internal DesertField? _desert;

    internal (Rectangle Underground, Rectangle Hive, Rectangle Bounds, Rectangle Structure, bool Skip) DesertState
    {
        get
        {
            DesertField field = _desert ?? throw new InvalidOperationException("Desert stage has not run.");
            Rectangle structure = new(field.Combined.X, 50, field.Combined.Width, field.Combined.Bottom - 20);
            return (Rectangle.Inflate(field.Combined, 10, 10), field.Hive, field.HiveBounds, structure, field.SkipTileCheck);
        }
    }

    internal void ApplyFullDesert(ChunkGenContext ctx)
    {
        DesertField field;
        lock (_desertLock) field = _desert ??= new DesertField(this, ctx);
        ChunkCoord owner = ctx.RegionOwner;
        if (field.Changes.TryGetValue(owner, out (int Index, TileSnapshot Tile)[]? changes))
        {
            foreach ((int index, TileSnapshot tile) in changes)
            {
                int x = index / ctx.Geometry.Height, y = index % ctx.Geometry.Height;
                ctx.Chunk.SetTileWithoutDirty(x, y, tile);
                if (field.Combined.Contains(ctx.RegionStartX + x, ctx.GlobalY(y)))
                    ctx.BiomeMap[x, y] = BiomeType.Desert;
            }
        }
        if (field.Water.TryGetValue(owner,out List<(int X,int Y,int Order)>? queue))
        {
            int start = ctx.RegionStartX;
            foreach ((int x,int y,int order) in queue)
            {
                long global = ctx.GlobalX(x-start);
                if (order < ActiveLiquidLimit) ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = global, Y = y, InitialWaveOrder = order });
                else ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = global, Y = y, InitialWaveOrder = order });
            }
        }
    }

    internal sealed partial class JungleField
    {
        internal int LiquidCount => _previousWater + _water.Count;

        internal JungleBlock TakeDesertInput(ChunkCoord key)
        {
            lock (_clumpInputs)
            {
                int slot = checked((int)key.X * _rows + key.Y);
                JungleBlock block = _blocks[slot] ?? Load(checked((int)_geometry.GetChunkStartX(key)), _geometry.GetChunkStartY(key));
                ClumpInput(key, block);
                // 已发布的丛林修改及蜂蜜选择仍需原始格。其余块可原地继续，不再复制三万格。
                if (block.Modified.Count != 0 || _settings.NotTheBees)
                {
                    JungleBlock copy = new();
                    block.Tiles.CopyTo(copy.Tiles, 0);
                    block = copy;
                }
                else _blocks[slot] = null;
                return block;
            }
        }

        internal static ushort DesertWallFrame(int mask, int x, int y, int variant)
        {
            if (mask == 15) mask += CenterFrames[x % 3, y % 3];
            return WallFrames[mask * 4 + variant];
        }
    }

    internal sealed partial class DesertField : RegionalTileField
    {
        private const int SurfaceMargin = 5, HiveMargin = 20;
        private const int UnderworldDepth = 200;
        private readonly Dictionary<int,int> _surfaceByColumn = new();
        private int[] _heights = Array.Empty<int>();
        private int _mapStart, _mapBottom;
        private double _mapAverage;
        private int _columns, _clusterRows;
        internal Rectangle Combined { get; private set; }
        internal Rectangle Hive { get; private set; }
        private Rectangle _sand;
        internal bool SkipTileCheck { get; private set; }
        internal DesertField(RegionalTerrain region, ChunkGenContext ctx) : base(region, ctx)
        {
            ChoosePlacement();
            PlaceMound();
            _surfaceByColumn.Clear();
            ReadSurface(Combined.Left - SurfaceMargin, Combined.Width + SurfaceMargin * 2);
            PlaceEntrance();
            PlaceClusters();
            LiquidCount = region._jungle.Value.LiquidCount;
            AddTileVariance();
            Cleanup();
            if (_settings.Remix) ConvertExposedRemixSand();
            FinishEdits();
        }

        private void ReadSurface(int start, int width)
        {
            _mapStart = start;
            _heights = new int[width];
            int total = 0, bottom = 0, limit = 50 + _settings.Height / 2;
            for (int x = start; x < start + width; x++)
            {
                if (!_surfaceByColumn.TryGetValue(x,out int surface))
                {
                    surface = limit;
                    // 浮岛尚未生成。按块取一段连续列，遇到第一个实块就停止。
                    (int colSlot, int colCell) = _columnIndex[x];
                    for (int y = 50; y < limit && surface == limit;)
                    {
                        (int rowSlot, int rowCell) = _rowIndex[y];
                        JungleBlock block = _blocks[colSlot + rowSlot] ??= LoadInput(_geometry.GetChunkCoord(x, y));
                        int end = Math.Min(limit, y + _geometry.Height - rowCell);
                        for (int index = colCell + rowCell; y < end; y++, index++)
                        {
                            if (!block.Tiles[index].HasTile) continue;
                            surface = y;
                            break;
                        }
                    }
                    _surfaceByColumn.Add(x,surface);
                }
                _heights[x - start] = surface;
                total += surface;
                bottom = Math.Max(surface, bottom);
            }
            _mapBottom = Math.Min(bottom, _region._worldSurface - 10);
            _mapAverage = (double)total / width;
        }

        private void ChoosePlacement()
        {
            int half = _settings.Width / 2, side = _settings.DungeonSide;
            int center = half - (_random.Next(half) / 8 + half / 8) * side, tries = 0, sweeps = 0;
            double scale = (double)_settings.Width / WorldGen.WorldSizeSmallX;
            // 混合尺寸窗口沿纵轴采用母本同高度的世界规格，横轴仍按区域宽度计算。
            int verticalWidth = _settings.Width;
            if (_settings.ColumnMode == TerrainColumnMode.Continuous)
            {
                int widthForHeight = _settings.Height switch
                {
                    <= WorldGen.WorldSizeSmallY => WorldGen.WorldSizeSmallX,
                    <= WorldGen.WorldSizeMediumY => WorldGen.WorldSizeMediumX,
                    _ => WorldGen.WorldSizeLargeX
                };
                verticalWidth = Math.Min(verticalWidth, widthForHeight);
            }
            double verticalScale = (double)verticalWidth / WorldGen.WorldSizeSmallX;
            _columns = (int)(80.0 * scale);
            int width = _columns * 4;
            while (true)
            {
                _clusterRows = (int)((_random.NextDouble() * 0.5 + 1.5) * 170.0 * verticalScale);
                if (_settings.Remix) _clusterRows = (int)(340.0 * verticalScale);
                int left = center - width / 2;
                ReadSurface(left - SurfaceMargin, width + SurfaceMargin * 2);
                bool valid = true;
                for (int x = left; !SkipTileCheck && x < left + width; x++)
                {
                    if (Cell(x, _mapBottom).TileType is 59 or 60 or 147 or 161) { valid = false; break; }
                }
                if (valid)
                {
                    int top = (int)(_mapAverage + _mapBottom) / 2, hiveTop = top + _random.Next(40, 60);
                    // 地狱上沿之上保留蜂巢外圈和装饰刷新的邻格，簇布局与写入使用同一行数。
                    if (_settings.ColumnMode == TerrainColumnMode.Continuous)
                        _clusterRows = Math.Min(_clusterRows, (_settings.Height - UnderworldDepth - HiveMargin - 3 - hiveTop) / 2);
                    int height = _clusterRows * 2, shift = _settings.Anniversary ? (int)(20 * verticalScale) : 0;
                    Combined = new Rectangle(left, top, width, hiveTop + height - top);
                    Hive = new Rectangle(left, hiveTop + shift, width, height - shift);
                    _sand = new Rectangle(left, top, width, hiveTop + height / 2 - top + shift);
                    break;
                }
                center = half - (_random.Next(half) / 2 + half / 8 + _random.Next(tries / 12)) * side;
                if (++tries > _settings.Width / 4)
                {
                    side = -side;
                    tries = 0;
                    SkipTileCheck = ++sweeps >= 2;
                }
            }
        }

        private void PlaceMound()
        {
            int height = Math.Min(_sand.Height, Hive.Height / 2);
            int drift = 0, surfaceDrift = 0;
            for (int i = -SurfaceMargin; i < _sand.Width + SurfaceMargin; i++)
            {
                int x = _sand.X + i;
                double t = (double)(i + SurfaceMargin) / (_sand.Width + SurfaceMargin * 2) * 2.0 - 1.0;
                if (i % 3 == 0) drift = Math.Clamp(drift + _random.Next(-1, 2), -10, 10);
                surfaceDrift = Math.Clamp(surfaceDrift + _random.Next(-1, 2), -10, 10);
                int top = _sand.Top + height - (int)(Math.Sqrt(1.0 - t * t * t * t) * height) + drift;
                if (Math.Abs(t) < 1)
                {
                    double smooth = (Math.Abs(t) - 0.5) / (0.8 - 0.5);
                    int clear = Math.Min(top, 10 + (int)(_sand.Top - smooth * smooth * smooth * 20) + surfaceDrift);
                    for (int y = _heights[x - _mapStart] - 1; y < clear; y++)
                    {
                        ref TileSnapshot tile = ref Cell(x, y, true);
                        tile.HasTile = false;
                        tile.WallType = 0;
                    }
                }
                for (int y = _sand.Bottom - 1; y >= top; y--)
                {
                    ref TileSnapshot tile = ref Cell(x, y, true);
                    if (!_settings.Remix) tile.LiquidAmount = 0;
                    tile.HasTile = true;
                    tile.TileType = 53;
                    tile.HalfBlock = false;
                    tile.Slope = 0;
                    SquareWallFrame(x, y);
                }
            }
        }

        private void ConvertExposedRemixSand()
        {
            // 只有本阶段产生砂岩与硬沙。更早的沙格也会消耗随机数，所以保留其有序候选。
            int left = 50, right = Math.Min(_settings.Width - 50, Hive.Right + HiveMargin);
            int minY = _region._rockLayer - 1, maxY = _settings.Height - 50;
            SortedSet<int>?[] columns = new SortedSet<int>?[right];
            foreach ((int x, int y) in _region._sandPatches.Value.InRange((left, minY, right, maxY))) Include(x, y);
            foreach (IGrouping<ChunkCoord,(int X,int Y)> group in _region._ocean.Value)
                foreach ((int x,int y) in group) Include(x,y);
            foreach (IGrouping<ChunkCoord,KeyValuePair<(int X,int Y),TileSnapshot>> group in _region._dunes.Value)
                foreach (((int x,int y), TileSnapshot tile) in group) if (tile.TileType == 53) Include(x,y);
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                if (_blocks[slot] is not JungleBlock block) continue;
                int x0 = slot / _rows * _geometry.Width, y0 = slot % _rows * _geometry.Height;
                foreach (int index in block.Modified)
                    if (block.Tiles[index].TileType is 53 or 396 or 397) Include(x0 + index / _geometry.Height,y0 + index % _geometry.Height);
            }
            for (int x = left; x < right; x++)
            {
                int start = _region._rockLayer + _random.Next(-1,2);
                if (columns[x] is not SortedSet<int> candidates) continue;
                foreach (int y in candidates)
                {
                    if (y < start || Cell(x,y).TileType is not (396 or 397 or 53) || Solid(x,y-1)) continue;
                    for (int k=y; k < y + _random.Next(4,7) && Cell(x,k+1).HasTile && Cell(x,k).TileType is 396 or 397; k++)
                        Cell(x,k,true).TileType = 53;
                }
            }
            void Include(int x,int y)
            {
                if (x >= left && x < right && y >= minY && y < maxY) (columns[x] ??= new SortedSet<int>()).Add(y);
            }
        }

    }
}
