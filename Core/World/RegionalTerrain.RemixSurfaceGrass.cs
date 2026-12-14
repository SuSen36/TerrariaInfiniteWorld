using System;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool BlocksMovingLiquid(in TileSnapshot tile) => _version == ChunkGenerator.RegionalSpreadingGrassVersion
            ? tile.HasTile && !tile.Inactive && tile.TileType is not (138 or 484 or 546) && (_lateSolid[tile.TileType] || tile.TileType == 379) && !_settings.StructureRules.IsSolidTop(tile.TileType)
            : BlocksInitialLiquid(tile);

        private void SpreadRemixGrass()
        {
            LateDecorationCandidates index = _region._decorationCandidates!;
            for (int sweep = 0; sweep < 2; sweep++)
            for (int x = 5; x < _settings.Width - 5; x++)
            {
                int top = (int)_lateInput.RockLow + _random.Next(-1, 2);
                ReadOnlySpan<ulong> words = index.RemixColumn(x);
                for (int w = top / 64; w < words.Length && w * 64 < _settings.Height - 200; w++)
                for (ulong bits = words[w]; bits != 0; bits &= bits - 1)
                {
                    int y = w * 64 + BitOperations.TrailingZeroCount(bits);
                    if (y < top || y >= _settings.Height - 200) continue;
                    TileSnapshot tile = Cell(x, y);
                    if (sweep == 0 && tile.HasTile && tile.TileType == 0)
                    {
                        bool exposed = false;
                        for (int dx = -1; dx <= 1 && !exposed; dx++)
                            for (int dy = -1; dy <= 1; dy++) exposed |= !Cell(x + dx, y + dy).HasTile;
                        if (exposed) Cell(x, y, true).TileType = 2;
                    }
                    else if (sweep == 1 && tile.TileType == 2 && !Cell(x, y - 1).HasTile && _random.Next(20) == 0) PlaceSunflower(x, y - 1);
                }
            }
            int edge = _settings.Width / 7;
            for (int x = 10; x < _settings.Width - 10; x++)
            for (int y = 10; y < _settings.Height - 10; y++)
            {
                // 三个短路条件逐列消耗母本随机流，只有索引命中的邻格会加载 owner。
                if (!(y < _region._worldSurface + _random.Next(3) || x < edge + _random.Next(3) || x >= _settings.Width - edge - _random.Next(3))) continue;
                bool crimson = _settings.Drunk ? (x < _settings.Width / 2 + _random.Next(-2, 3)) == _settings.CrimsonLeft : _settings.Crimson;
                for (int col = x - 1; col <= x + 1; col++)
                {
                    ReadOnlySpan<ulong> words = index.RemixColumn(col);
                    for (int row = y - 1; !words.IsEmpty && row <= y + 1; row++)
                        if ((words[row / 64] & (1UL << (row & 63))) != 0) ConvertRemixMaterial(col, row, crimson);
                }
                ReadOnlySpan<ulong> center = index.RemixColumn(x);
                if (!center.IsEmpty && (center[y / 64] & (1UL << (y & 63))) != 0 && (Cell(x, y).TileColor != 0 || Cell(x, y).WallColor != 0))
                    Cell(x, y, true).TileColor = Cell(x, y, true).WallColor = 0;
            }
            _lateSolid[225] = true;
            IndexUnderworldLiquidSources();
            if (_settings.GeneratingWorld) ClearSettleShimmerWater(_lateInput.Shimmer);
            SettleUnderworldLiquid();
            if (_settings.GeneratingWorld) ClearSettleShimmerWater(_lateInput.Shimmer);
            foreach ((int x, int y) in IndexedSettleRows((_settings.Height - 200, _settings.Height - 136), ((int)(_settings.Width * 0.31), (int)(_settings.Width * 0.69) + 14)))
                if (Cell(x, y).LiquidAmount != 0) Cell(x, y, true).LiquidAmount = 0;
            _lateSolid[225] = _lateSolid[484] = false;
        }

        private void ConvertRemixMaterial(int x, int y, bool crimson)
        {
            TileSnapshot tile = Cell(x, y);
            ushort wall = tile.WallType;
            int newWall = WallID.Sets.Conversion.Grass[wall] ? crimson ? 81 : 69 : WallID.Sets.Conversion.Stone[wall] ? crimson ? 83 : 3 :
                WallID.Sets.Conversion.HardenedSand[wall] ? crimson ? 218 : 217 : WallID.Sets.Conversion.Sandstone[wall] ? crimson ? 221 : 220 :
                WallID.Sets.Conversion.NewWall1[wall] ? crimson ? 192 : 188 : WallID.Sets.Conversion.NewWall2[wall] ? crimson ? 193 : 189 :
                WallID.Sets.Conversion.NewWall3[wall] ? crimson ? 194 : 190 : WallID.Sets.Conversion.NewWall4[wall] ? crimson ? 195 : 191 : wall;
            if (wall != 0 && newWall != wall)
            {
                Cell(x, y, true).WallType = (ushort)newWall;
                SquareWallFrame(x, y);
            }
            ushort type = tile.TileType;
            int target = _lateInput.Moss[type] || TileID.Sets.Conversion.Stone[type] ? crimson ? 203 : 25 : TileID.Sets.Conversion.JungleGrass[type] ? crimson ? 662 : 661 :
                TileID.Sets.Conversion.Grass[type] ? crimson ? 199 : 23 : TileID.Sets.Conversion.Ice[type] ? crimson ? 200 : 163 : TileID.Sets.Conversion.Sand[type] ? crimson ? 234 : 112 :
                TileID.Sets.Conversion.HardenedSand[type] ? crimson ? 399 : 398 : TileID.Sets.Conversion.Sandstone[type] ? crimson ? 401 : 400 : TileID.Sets.Conversion.Thorn[type] ? crimson ? 352 : 32 : type;
            if (tile.HasTile && target != type)
            {
                TileSnapshot tree = Cell(x, y - 1);
                if (tree.HasTile && (tree.TileType is 5 or 72 or 323 or 596 or 616) && (target is 203 or 25 or 662 or 661 or 199 or 23 or 200 or 163 or 234 or 112))
                {
                    bool valid = tree.TileType == 323 ? TileID.Sets.Conversion.Sand[target] : tree.TileType == 5 && (TileID.Sets.Conversion.Grass[target] || TileID.Sets.Conversion.JungleGrass[target]);
                    if (!valid) KillDecorationTile(x, y - 1);
                }
                Cell(x, y, true).TileType = (ushort)target;
                FrameDecorationSquare(x, y);
            }
        }
    }
}
