using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private MushroomField? _mushrooms;
    internal Point[] MushroomCenters => (_mushrooms ?? throw new InvalidOperationException("Mushroom stage has not run.")).Centers.ToArray();

    internal void ApplyMushroomPatches(ChunkGenContext ctx)
    {
        MushroomField field;
        lock (_desertLock)
        {
            _desert ??= new DesertField(this, ctx);
            _islands ??= new IslandField(this, ctx, _desert);
            field = _mushrooms ??= new MushroomField(this, ctx, _islands);
        }
        int left = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord key = ctx.Geometry.GetChunkCoord(left, ctx.ChunkStartY);
        if (field.Edits.TryGetValue(key, out JungleBlock? block))
        {
            foreach (int index in block.Modified)
            {
                int x = index / ctx.Geometry.Height, y = index % ctx.Geometry.Height;
                TileSnapshot tile = block.Tiles[index];
                ctx.Chunk.SetTileWithoutDirty(x, y, tile);
                if (tile.TileType == MushroomGrass || tile.WallType == 80) ctx.BiomeMap[x, y] = BiomeType.Mushroom;
            }
        }
        if (field.Water.TryGetValue(key, out List<(int X, int Y, int Order)>? queue))
        {
            foreach ((int x, int y, int order) in queue)
            {
                long global = ctx.GlobalX(x - left);
                if (order < ActiveLiquidLimit) ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = global, Y = y, InitialWaveOrder = order });
                else ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = global, Y = y, InitialWaveOrder = order });
            }
        }
    }

    private sealed class MushroomField : RegionalTileField
    {
        private const int ExclusionRadius = 100, CenterSpacing = 500, MaxCenters = 50;
        private readonly Rectangle _desertArea;
        private readonly RegionalTileRunner _runner;
        internal readonly List<Point> Centers = new();
        private readonly int[] _low, _high;
        private readonly int[]? _remixTop;

        internal MushroomField(RegionalTerrain region, ChunkGenContext ctx, IslandField islands) : base(region, ctx)
        {
            _previous = islands;
            LiquidCount = islands.LiquidCount;
            _desertArea = region.DesertState.Underground;
            _runner = new RegionalTileRunner(_settings, _random, PlaceRunnerMud);
            int width = _settings.Width, height = _settings.Height;
            _low = new int[width];
            _high = new int[width];
            Array.Fill(_low, height);
            if (_settings.Remix)
            {
                _remixTop = new int[width];
                Array.Fill(_remixTop, height);
                for (int x = 10; x < width - 10; x++)
                {
                    int top = height + _random.Next(3) - 350;
                    _remixTop[x] = top;
                    _low[x] = top;
                    _high[x] = height - 11;
                }
            }
            double count = Math.Min(width / 700.0, MaxCenters);
            for (int slot = 0; slot < count; slot++)
            {
                for (int attempt = 0; attempt <= width / 2; attempt++)
                {
                    int x = _random.Next((int)(width * 0.2), (int)(width * 0.8));
                    if (attempt > width / 4) x = _random.Next((int)(width * 0.25), (int)(width * 0.975));
                    int y = _settings.Remix ? _random.Next(region._worldSurface + 50, region._rockLayer - 50) : _random.Next(region._rockLayer + 50, height - 300);
                    bool allowed = true;
                    foreach (Point center in Centers)
                        if ((long)(x-center.X)*(x-center.X) + (long)(y-center.Y)*(y-center.Y) < CenterSpacing * CenterSpacing) { allowed = false; break; }
                    for (int col = x - ExclusionRadius; allowed && col < x + ExclusionRadius; col += 3)
                        for (int row = y - ExclusionRadius; row < y + ExclusionRadius; row += 3)
                        {
                            if ((uint)col < width && (uint)row < height && !_desertArea.Contains(col, row) && Cell(col, row).TileType is not (147 or 161 or 162 or 60 or 368 or 367)) continue;
                            allowed = false;
                            break;
                        }
                    if (!allowed) continue;
                    ShroomPatch(x, y);
                    for (int companion = 0; companion < 5; companion++) ShroomPatch(x + _random.Next(-40, 41), y + _random.Next(-40, 41));
                    Centers.Add(new Point(x,y));
                    break;
                }
            }
            // 第20项已经处理原有暴露泥。此后的材料或支撑变化只影响改格本身及相邻一格。
            IncludeEdits(region._desert!.Edits);
            IncludeEdits(islands.Edits);
            if (_settings.NotTheBees)
                foreach (var owner in region._grass.Value)
                    foreach ((int x, int y) in owner) Include(x, y);
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                if (_blocks[slot] is not JungleBlock block) continue;
                int left = slot / _rows * _geometry.Width, top = slot % _rows * _geometry.Height;
                foreach (int index in block.Modified) Include(left + index / _geometry.Height, top + index % _geometry.Height);
            }
            SpreadAndShape();
            FinishEdits();
        }

        protected override JungleBlock LoadInput(ChunkCoord owner)
        {
            JungleBlock block = base.LoadInput(owner);
            if (_remixTop != null)
            {
                int left = checked((int)_geometry.GetChunkStartX(owner));
                int top = _geometry.GetChunkStartY(owner);
                int bottom = Math.Min(_geometry.Height, _settings.Height - 10 - top);
                for (int col = 0; col < _geometry.Width; col++)
                    for (int row = Math.Max(0, _remixTop[left + col] - top); row < bottom; row++)
                    {
                        int index = col * _geometry.Height + row;
                        if (block.Tiles[index].TileType != 0) continue;
                        block.Tiles[index].TileType = MudMaterial;
                        block.Dirty[index] = true;
                        block.Modified.Add(index);
                    }
            }
            return block;
        }

        private void IncludeEdits(Dictionary<ChunkCoord, JungleBlock> edits)
        {
            foreach ((ChunkCoord key, JungleBlock block) in edits)
            {
                int left = checked((int)_geometry.GetChunkStartX(key));
                int top = _geometry.GetChunkStartY(key);
                foreach (int index in block.Modified)
                    Include(left + index / _geometry.Height, top + index % _geometry.Height);
            }
        }

        private void Include(int x, int y)
        {
            for (int col = Math.Max(0, x-1); col <= Math.Min(_settings.Width-1, x+1); col++)
            {
                _low[col] = Math.Min(_low[col], y-1);
                _high[col] = Math.Max(_high[col], y+1);
            }
        }

        private void ShroomPatch(int x, int y)
        {
            double scale = _settings.Width / 4200.0;
            if (_settings.Good && !_settings.Remix) scale *= 1.5;
            double size = _random.Next(80, 100) * scale, steps = _random.Next(20, 26) * scale;
            double first = steps - 1.0, cx = x, cy = y - steps * 0.3;
            double vx = _random.Next(-100, 101) * 0.005, vy = _random.Next(-200, -100) * 0.005;
            while (size > 0.0 && steps > 0.0)
            {
                size -= _random.Next(3);
                steps--;
                double radius = size * _random.Next(80, 120) * 0.01;
                int left = Math.Max(0, (int)(cx-size*0.5)), right = Math.Min(_settings.Width, (int)(cx+size*0.5));
                int top = Math.Max(0, (int)(cy-size*0.5)), bottom = Math.Min(_settings.Height, (int)(cy+size*0.5));
                for (int i = left; i < right; i++)
                {
                    double dx = i-cx;
                    for (int j = top; j < bottom; j++)
                    {
                        double dy = (j-cy)*2.3, distance = Math.Sqrt(dx*dx + dy*dy);
                        if (distance < radius*0.8 && Cell(i,j).LiquidKind == LiquidKind.Lava) Cell(i,j,true).LiquidAmount = 0;
                        bool carve = distance < radius*0.2 && j < cy;
                        if (!carve && distance >= radius*0.4*(0.95 + _random.NextDouble()*0.1)) continue;
                        ref TileSnapshot tile = ref Cell(i,j,true);
                        if (carve) tile.HasTile = false;
                        else
                        {
                            tile.TileType = MudMaterial;
                            if (steps == first && j > cy) tile.HasTile = true;
                        }
                        if (tile.WallType != 0) tile.WallType = 80;
                    }
                }
                cx += vx; cy += vy; cx += vx;
                vx += _random.Next(-100, 110)*0.005;
                vy -= _random.Next(110)*0.005;
                vx = vx < 0.0 ? -0.5 : 0.5;
                vy = Math.Clamp(vy,-0.5,0.5);
                for (int i = 0; i < 2; i++)
                {
                    int col, row;
                    do { col = (int)cx + _random.Next(-20,20); row = (int)cy + _random.Next(0,20); }
                    while (!Cell(col,row).HasTile && Cell(col,row).TileType != MudMaterial);
                    _runner.Run((col,row), (_random.Next(10,20), _random.Next(10,20), 0.0, 2.0), noYChange:true, mud:true);
                }
            }
        }

        private void PlaceRunnerMud(int x, int y, bool lava)
        {
            ref TileSnapshot tile = ref Cell(x,y,true);
            bool resist = tile.TileType is 45 or 147 or 189 or 190 or 196 or 460 or 396 or 400 or 401 or 397 or 398 or 399 or 404 or 368 or 367 or 226 or 237 ||
                tile.TileType == Sand && _desertArea.Contains(x,y) || tile.TileType == 1 && y < _region._worldSurface + _random.Next(-50,50);
            if (!resist) tile.TileType = MudMaterial;
            if (y > _region._holeWaterLine && tile.LiquidAmount > 0)
            {
                tile.LiquidAmount = 0;
                if (tile.LiquidKind is LiquidKind.Lava or LiquidKind.Water) tile.LiquidKind = LiquidKind.None;
            }
        }

        private void SpreadAndShape()
        {
            int width = _settings.Width, height = _settings.Height;
            SortedSet<int> grass = new();
            for (int x = 0; x < width; x++)
                for (int y = Math.Max(_region._worldSurface, _low[x]); y <= Math.Min(height - 1, _high[x]); y++)
                {
                    ref TileSnapshot tile = ref Cell(x,y);
                    if (!tile.HasTile) continue;
                    if (tile.TileType == MudMaterial && x >= 50 && x < width-50 && y >= 50 && y < height-50)
                    {
                        bool exposed = false;
                        for (int col = x-1; col <= x+1; col++)
                            for (int row = y-1; row <= y+1; row++)
                            {
                                ref TileSnapshot near = ref Cell(col,row);
                                if (!near.HasTile || near.TileType is 165 or 187 or 484 or 485) exposed = true;
                                if (near.LiquidKind == LiquidKind.Lava && near.LiquidAmount > 0) { exposed = false; break; }
                            }
                        if (exposed)
                        {
                            Cell(x,y,true).TileType = MushroomGrass;
                            tile.TileColor = 0;
                            tile.InvisibleBlock = tile.FullbrightBlock = false;
                        }
                    }
                    if (tile.TileType == MushroomGrass) grass.Add(x*height+y);
                }
            while (grass.Count != 0)
            {
                int index = grass.Min;
                grass.Remove(index);
                int x = index/height, y = index%height;
                if (!Cell(x,y).HasTile || Cell(x,y).TileType != MushroomGrass) continue;
                for (int col=x-1; col<=x+1; col++)
                    for (int row=y-1; row<=y+1; row++)
                    {
                        bool horizontal = Cell(col-1,row).HasTile && Cell(col+1,row).HasTile;
                        bool vertical = Cell(col,row-1).HasTile && Cell(col,row+1).HasTile;
                        ref TileSnapshot tile = ref Cell(col,row);
                        if (tile.HasTile && ((!Cell(col-1,row).HasTile && !Cell(col+1,row).HasTile) || (!Cell(col,row-1).HasTile && !Cell(col,row+1).HasTile)))
                        {
                            Cell(col,row,true);
                            tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                            tile.TileColor = tile.TileFrameNumber = 0;
                            tile.TileType = 0;
                            tile.FrameX = tile.FrameY = -1;
                            SquareFrame(col,row);
                        }
                        else if (!tile.HasTile && (horizontal || vertical))
                        {
                            Cell(col,row,true);
                            tile.HasTile = true;
                            tile.HalfBlock = false;
                            tile.FrameX = tile.FrameY = 0;
                            tile.TileType = MudMaterial;
                            SquareFrame(col,row);
                            for (int sign=-1; sign<=1; sign+=2)
                            {
                                int nearX = col+(horizontal ? sign : 0), nearY = y+(horizontal ? 0 : sign);
                                if (Cell(nearX,nearY).TileType == MushroomGrass) Cell(nearX,nearY,true).TileType = MudMaterial;
                            }
                        }
                    }
                if (_random.Next(4) != 0) continue;
                int nx=x+_random.Next(-20,21), ny=y+_random.Next(-20,21);
                if ((uint)nx >= width || (uint)ny >= height || Cell(nx,ny).TileType != MudMaterial) continue;
                Cell(nx,ny,true).TileType = MushroomGrass;
                if (ny >= _region._worldSurface && nx*height+ny > index && Cell(nx,ny).HasTile) grass.Add(nx*height+ny);
            }
        }

        private void CheckStoneDecoration(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            bool single = part.FrameY is 72 or 90;
            bool ceiling = part.FrameY is 72 or 18 or 0;
            int top = part.FrameY is 18 or 54 ? y - 1 : y;
            int height = single ? 1 : 2;
            TileSnapshot support = Cell(x, ceiling ? top - 1 : top + height);
            int style = support.TileType switch
            {
                TileID.Stone => 1, TileID.SnowBlock or TileID.IceBlock => 0,
                TileID.Sandstone or TileID.HardenedSand => 7, TileID.Granite => 8, TileID.Marble => 9,
                TileID.FleshIce => 12, TileID.HallowedIce => 10, TileID.CorruptIce => 11,
                TileID.Pearlstone or TileID.HallowHardenedSand or TileID.HallowSandstone => 4,
                TileID.Ebonstone or TileID.CorruptHardenedSand or TileID.CorruptSandstone => 5,
                TileID.Crimstone or TileID.CrimsonHardenedSand or TileID.CrimsonSandstone => 6,
                _ when _settings.DecorationRules.Moss[support.TileType] => 1, _ => -1
            };
            bool valid = support.HasTile && !support.Inactive && !support.HalfBlock && support.Slope == 0 &&
                IsJunglePassSolid(support.TileType) && style >= 0 && part.FrameX / 54 is 0 or 1 or (>= 4 and <= 12);
            if (!single) valid &= Cell(x, top).TileType == Cell(x, top + 1).TileType && Cell(x, top).FrameX == Cell(x, top + 1).FrameX;
            if (valid && part.FrameX / 54 != style)
            {
                short frame = (short)(style * 54 + _random.Next(3) * 18);
                for (int row = top; row < top + height; row++) Cell(x, row, true).FrameX = frame;
            }
            else if (!valid)
            {
                // 母本 TileFrame 对165仍递归调用 CheckTight，不能用 destroyObject 跳过相邻装饰。
                for (int row = top; row < top + height; row++)
                {
                    if (!Cell(x, row).HasTile || Cell(x, row).TileType != Cell(x, y).TileType) continue;
                    ref TileSnapshot tile = ref Cell(x, row, true);
                    tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                    tile.FrameX = tile.FrameY = -1;
                    tile.TileType = tile.TileFrameNumber = tile.TileColor = 0;
                    SquareFrame(x, row);
                }
            }
        }

        private void SquareFrame(int x, int y)
        {
            for (int col = x-1; col <= x+1; col++)
                for (int row = y-1; row <= y+1; row++)
                {
                    if (Cell(col, row).HasTile && Cell(col, row).TileType == TileID.Stalactite)
                    {
                        Frame(col, row, col == x && row == y);
                        CheckStoneDecoration(col, row);
                    }
                    else Frame(col,row,col==x && row==y);
                }
        }
    }
}
