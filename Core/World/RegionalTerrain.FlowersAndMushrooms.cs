using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal (int X, int Y)? RemainingLog;

        private void GenerateFlowers()
        {
            (int X, int Y) log = _region.InitialFallenLog;
            int count = (int)(_settings.Width * 0.004) * (_settings.Remix ? 6 : 1);
            for (int attempt = 0; attempt < count; attempt++)
            {
                int x = _random.Next(100, _settings.Width - 100);
                int width = _random.Next(15, 30), height = _random.Next(15, 30);
                int y = height;
                if (_settings.Remix)
                {
                    width = _random.Next(15, 45);
                    height = _random.Next(15, 45);
                    y = _random.Next(_region._rockLayer, _settings.Height - 350);
                }
                else
                {
                    int end = _region._worldSurface - height - 1;
                    while (y < end && !Cell(x, y).HasTile) y++;
                    if (y >= end) continue;
                }
                if (log.X >= 0) { x = log.X; y = log.Y; log.X = -1; }
                int style = 21 + 3 * _random.Next(8);
                for (int col = x - width; col < x + width; col++)
                for (int row = y - height; row < y + height; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    if (tile.TileType == 488 || _suffixSolid![tile.TileType]) continue;
                    if (tile.TileType == 3)
                    {
                        ref TileSnapshot flower = ref Cell(col, row, true);
                        flower.FrameX = (short)((style + _random.Next(3)) * 18);
                        if (_random.Next(3) != 0) flower.TileType = 73;
                        continue;
                    }
                    TileSnapshot ground = Cell(col, row + 1);
                    bool replaceable = !tile.HasTile || tile.TileType is 185 or 186 or 187 || tile.TileType == 5 && col < _settings.Width * 0.48 || col > _settings.Width * 0.52;
                    if (!replaceable || ground.WallType != 0 || ground.TileType != 2 && (tile.HasTile || !OreOrStone(ground.TileType))) continue;
                    if (OreOrStone(ground.TileType))
                    {
                        Cell(col, row + 1, true).TileType = 2;
                        if (OreOrStone(Cell(col, row + 2).TileType)) Cell(col, row + 2, true).TileType = 2;
                    }
                    KillDecorationTile(col, row);
                    if (_random.Next(2) == 0)
                    {
                        ref TileSnapshot floor = ref Cell(col, row + 1, true);
                        floor.Slope = 0;
                        floor.HalfBlock = false;
                    }
                    PlaceGroundPlant((col, row), 3);
                    if (Cell(col, row) is { HasTile: true, TileType: 3 })
                    {
                        ref TileSnapshot flower = ref Cell(col, row, true);
                        flower.FrameX = (short)((style + _random.Next(3)) * 18);
                        if (_random.Next(3) != 0) flower.TileType = 73;
                    }
                    if (OreOrStone(Cell(col, row + 2).TileType)) Cell(col, row + 2, true).TileType = 0;
                }
            }
            RemainingLog = log;
            bool OreOrStone(ushort type) => type is 1 or 40 || _settings.StructureRules.IsOre(type);
        }

        internal void FrameSmallPile(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            bool wide = part.FrameY == 18;
            int left = wide ? x - part.FrameX / 18 % 2 : x;
            int right = wide ? left + 1 : left;
            if (wide && _destroyingPile) return;
            TileSnapshot first = Cell(left, y), last = Cell(right, y);
            bool valid = !wide || first.TileType == 185 && last.TileType == 185 && last.FrameX == first.FrameX + 18;
            if (wide && first.FrameX is >= 1368 and <= 1458 && Cell(left, y + 1).TileType is not (2 or 477 or 492) && Cell(right, y + 1).TileType is not (2 or 477 or 492))
            {
                Cell(left, y, true).FrameX -= 1368;
                Cell(right, y, true).FrameX -= 1368;
            }
            int style = wide ? Cell(left, y).FrameX / 36 + (Cell(left, y).FrameY / 18 - 1) * 52 : first.FrameX / 18;
            bool snow = wide ? style is >= 25 and <= 30 : style is >= 36 and <= 47;
            bool sand = wide ? style is (>= 41 and <= 46) or (>= 62 and <= 64) : style is (>= 54 and <= 59) or (>= 73 and <= 76);
            for (int col = left; col <= right; col++)
            {
                TileSnapshot floor = Cell(col, y + 1);
                ushort type = floor.TileType;
                valid &= floor.HasTile && !floor.Inactive && !floor.HalfBlock && (_suffixSolid![type] || _settings.StructureRules.IsSolidTop(type)) &&
                    (floor.Slope is not (1 or 2) || TileID.Sets.Platforms[type] && floor.FrameX / 18 is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
                if (snow) valid &= TileID.Sets.Snow[type] || TileID.Sets.Conversion.Ice[type] || type is 162 or 224;
                if (sand) valid &= TileID.Sets.Conversion.Sand[type] || TileID.Sets.Conversion.HardenedSand[type] || TileID.Sets.Conversion.Sandstone[type];
            }
            if (!valid && wide)
            {
                _destroyingPile = true;
                for (int col = left; col <= right; col++)
                    if (Cell(col, y).TileType == 185) KillDecorationTile(col, y);
                _destroyingPile = false;
                FrameDecorationSquare(left, y);
                FrameDecorationSquare(right, y);
            }
            else if (!valid) KillDecorationTile(x, y);
        }

        private void GenerateMushrooms()
        {
            int count = (int)(_settings.Width * 0.002) * (_settings.Remix ? 9 : 1);
            for (int attempt = 0; attempt < count; attempt++)
            {
                int x = _random.Next(20, _settings.Width - 20);
                int width = _random.Next(4, 10), height = _random.Next(15, 30);
                int y = 1;
                if (_settings.Remix)
                {
                    width = _random.Next(8, 17);
                    height = _random.Next(8, 17);
                    y = _random.Next(_region._rockLayer, _settings.Height - 350);
                    if (!Cell(x, y).HasTile) continue;
                }
                else
                {
                    while (y < _region._worldSurface - 1 && !Cell(x, y).HasTile) y++;
                    if (y >= _region._worldSurface - 1) continue;
                }
                if (y < height) continue;
                for (int col = Math.Max(10, x - width); col < Math.Min(x + width, _settings.Width - 9); col++)
                for (int row = y - height; row < Math.Min(y + height, _settings.Height - 9); row++)
                {
                    ushort type = Cell(col, row).TileType;
                    if (type is 3 or 24 or 201) Cell(col, row, true).FrameX = (short)(type == 201 ? 270 : 144);
                }
            }
        }
    }
}
