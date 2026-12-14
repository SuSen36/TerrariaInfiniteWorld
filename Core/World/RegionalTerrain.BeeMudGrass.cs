using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal const int ClumpLimit = MudCavesToGrassPass.ClumpLimit;
    internal const int BeeBottomMargin = 180, BeeHoneyCoast = BeachDistance + 200;
    internal const byte BeeSkip = 1, BeeSand = 2, BeeDeep = 4, BeeHive = 8, BeeWall = 16;
    private const ushort GrassMaterial = 2, ClayMaterial = 40, MudMaterial = 59, JungleGrassMaterial = 60;
    internal const ushort MushroomGrass = 70, HiveMaterial = 225, HoneyBlock = 229, CrispyHoney = 230, HiveWall = 86;

    internal byte[]? CopyMudGrassInput(
        (ChunkGeometry Geometry, ChunkCoord Owner, int Left, int Top, int Right, int Bottom, byte[] Cells, int Stride) input,
        ReadOnlySpan<int> honeyEnds)
    {
        JungleField jungle = _jungle.Value;
        byte[]? ownerChoices = null;
        int beeEnd = Settings.Height - BeeBottomMargin;
        int height = input.Geometry.Height;
        for (int col = input.Left; col < input.Right;)
        {
            int localX = input.Geometry.GetLocalX(col);
            int nextCol = Math.Min(input.Right, col + input.Geometry.Width - localX);
            for (int y = input.Top; y < input.Bottom;)
            {
                ChunkCoord key = input.Geometry.GetChunkCoord(col, y);
                int localY = input.Geometry.GetLocalY(y);
                int count = Math.Min(input.Bottom - y, height - localY);
                byte[] clump = jungle.ClumpInput(key);
                byte[]? choices = !honeyEnds.IsEmpty && y < beeEnd ? jungle.BeeChoices(key) : null;
                if (key == input.Owner) ownerChoices = choices;

                int source = localX * height + localY;
                int target = (col - input.Left + 1) * input.Stride + y - input.Top + 1;
                for (int x = col; x < nextCol; x++, source += height, target += input.Stride)
                {
                    Array.Copy(clump, source, input.Cells, target, count);
                    if (choices == null) continue;

                    int honeyCount = Math.Min(count, honeyEnds[x - input.Left] - y);
                    for (int offset = 0; offset < honeyCount; offset++)
                    {
                        ref byte flags = ref input.Cells[target + offset];
                        if ((flags & MudCavesToGrassPass.LavaCell) != 0 && (choices[source + offset] & BeeSkip) == 0)
                            flags &= MudCavesToGrassPass.SolidCell;
                    }
                }
                y += count;
            }
            col = nextCol;
        }
        return ownerChoices;
    }

    internal sealed partial class JungleField
    {
        private readonly Dictionary<ChunkCoord, byte[]> _clumpInputs = new();

        internal byte[] ClumpInput(ChunkCoord key, JungleBlock? source = null)
        {
            lock (_clumpInputs)
            {
                if (!_clumpInputs.TryGetValue(key, out byte[]? cells))
                {
                    int x = checked((int)_geometry.GetChunkStartX(key)), y = _geometry.GetChunkStartY(key);
                    int slot = (int)key.X * _rows + key.Y;
                    // 邻带先读到的完整块留给首次写入它的阶段。后续邻带只读下方的掩码。
                    source ??= _blocks[slot] ??= Load(x, y);
                    cells = new byte[source.Tiles.Length];
                    // 本前缀能产生的活动材料均为可清除实心块；熔岩与活动位彼此独立。
                    for (int i = 0; i < cells.Length; i++)
                    {
                        ref TileSnapshot tile = ref source.Tiles[i];
                        cells[i] = (byte)((tile.HasTile ? MudCavesToGrassPass.SolidCell : 0) |
                            (tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Lava ? MudCavesToGrassPass.LavaCell : 0));
                    }
                    _clumpInputs.Add(key, cells);
                }
                return cells;
            }
        }

        private readonly Dictionary<ChunkCoord, byte[]> _beeChoices = new();
        private Random? _beeRandom;
        private int _beeColumn;
        internal ulong[][] BeeMaterialColumns { get; private set; } = Array.Empty<ulong[]>();

        internal byte[] BeeChoices(ChunkCoord owner)
        {
            lock (_beeChoices)
            {
                _beeRandom ??= new Random(_region._regionSeed);
                // 母本的短路分支决定下一列的随机位置。按需推进区域列游标，只缓存选择位。
                while (_beeColumn <= owner.X)
                {
                    int left = _beeColumn * _geometry.Width;
                    int endY = _settings.Height - BeeBottomMargin;
                    if (BeeMaterialColumns.Length == 0) BeeMaterialColumns = new ulong[_settings.Width][];
                    JungleBlock[] sources = new JungleBlock[_rows];
                    byte[][] choices = new byte[_rows][];
                    for (int row = 0; row < _rows; row++)
                    {
                        ChunkCoord key = new(_beeColumn, row);
                        choices[row] = new byte[_geometry.Width * _geometry.Height];
                        _beeChoices.Add(key, choices[row]);
                        if (row * _geometry.Height < endY)
                            sources[row] = _blocks[_beeColumn * _rows + row] ?? Load(left, row * _geometry.Height);
                    }
                    for (int x = left, column = 0; x < left + _geometry.Width; x++, column += _geometry.Height)
                    {
                        ulong[] candidates = BeeMaterialColumns[x] = new ulong[(endY + 63) / 64];
                        for (int row = 0, y = 0; y < endY; row++)
                        {
                            TileSnapshot[] tiles = sources[row].Tiles;
                            byte[] rowChoices = choices[row];
                            int end = Math.Min(endY, y + _geometry.Height);
                            for (int index = column; y < end; index++, y++)
                            {
                                ref readonly TileSnapshot tile = ref tiles[index];
                                rowChoices[index] = Choose(tile, x, y);
                                if (tile.HasTile || tile.WallType != 0 || tile.LiquidAmount != 0 || tile.TileType == 52)
                                    candidates[y / 64] |= 1UL << (y & 63);
                            }
                        }
                    }
                    _beeColumn++;
                }
                return _beeChoices[owner];
            }
        }

        private byte Choose(in TileSnapshot tile, int x, int y)
        {
            Random random = _beeRandom!;
            int width = _settings.Width, edge = width / 7;
            byte choice = 0;
            bool skip = _settings.Remix && (x < edge + random.Next(3) || x >= width - edge - random.Next(3) ||
                y > (_region._worldSurface * 2.0 + _region._rockLayer) / 3.0 + random.Next(3) && y < _settings.Height - 350 - random.Next(3));
            if (skip) choice = BeeSkip;
            else
            {
                if (tile.HasTile && !tile.Inactive && tile.TileType != ClayMaterial && tile.TileType is not (>= 63 and <= 68))
                {
                    if (tile.TileType == Sand)
                    {
                        if (x < BeachDistance + random.Next(3) || x > width - BeachDistance - random.Next(3)) choice |= BeeSand;
                    }
                    else
                    {
                        // 第19项尚无沙岩或硬化沙，但母本在检查类型之前已经抽取海岸偏移。
                        if (x > BeachDistance - random.Next(3)) random.Next(3);
                        if (tile.TileType != 0 && tile.TileType != MudMaterial)
                        {
                            if (y > _region._holeLavaLine + random.Next(-2, 3) + 2) choice |= BeeDeep;
                            else if (tile.TileType != GrassMaterial && (!_settings.Remix || y > _region._worldSurface + random.Next(-1, 2))) choice |= BeeHive;
                        }
                    }
                }
                if (tile.WallType == 40 && (!_settings.Remix || y > _region._worldSurface + random.Next(-1, 2))) choice |= BeeWall;
            }
            return choice;
        }
    }
}
