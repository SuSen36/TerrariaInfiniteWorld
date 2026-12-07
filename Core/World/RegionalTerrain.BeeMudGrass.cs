using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int BeeBottomMargin = 180;
    private const byte BeeSkip = 1, BeeSand = 2, BeeDeep = 4, BeeHive = 8, BeeWall = 16;
    private const ushort GrassMaterial = 2, ClayMaterial = 40, MushroomGrass = 70;
    private const ushort HiveMaterial = 225, HoneyBlock = 229, CrispyHoney = 230, HiveWall = 86;

    private sealed partial class JungleField
    {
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
                    for (int x = left; x < left + _geometry.Width; x++)
                    {
                        ulong[] candidates = BeeMaterialColumns[x] = new ulong[(endY + 63) / 64];
                        for (int y = 0; y < endY; y++)
                        {
                            int row = y / _geometry.Height, index = SurfaceCellIndex(x, y);
                            ref TileSnapshot tile = ref sources[row].Tiles[index];
                            choices[row][index] = Choose(tile, x, y);
                            if (tile.HasTile || tile.WallType != 0 || tile.LiquidAmount != 0 || tile.TileType == 52)
                                candidates[y / 64] |= 1UL << (y & 63);
                        }
                    }
                    _beeColumn++;
                }
                return _beeChoices[owner];
            }
        }

        private byte Choose(TileSnapshot tile, int x, int y)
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
