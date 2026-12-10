using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateSunflowers()
        {
            for (int attempt = 0; attempt < _settings.Width * 0.002; attempt++)
            {
                int center = _random.Next(_settings.Width);
                int left = Math.Max(0, center - _random.Next(10) - 7);
                int right = Math.Min(_settings.Width - 1, center + _random.Next(10) + 7);
                for (int x = left; x < right; x++)
                for (int y = 1; y < _region._worldSurface - 1; y++)
                {
                    TileSnapshot ground = Cell(x, y);
                    if (!ground.HasTile) continue;
                    if (ground.TileType == 2 && !Cell(x, y - 1).HasTile) PlaceSunflower(x, y - 1);
                    break;
                }
            }
        }

        private void PlaceSunflower(int x, int y)
        {
            if (!PreparePlantPlacement((x, y), 27)) return;
            bool valid = true;
            for (int col = x; col <= x + 1; col++)
            {
                TileSnapshot floor = Cell(col, y + 1);
                valid &= floor.HasTile && !floor.Inactive && !floor.HalfBlock && floor.Slope == 0 && floor.TileType is 2 or 109;
                for (int row = y - 3; row <= y; row++)
                    valid &= !Cell(col, row).HasTile && Cell(col, row).WallType == 0;
            }
            if (valid)
            {
                int head = _random.Next(3);
                for (int col = 0; col < 2; col++)
                for (int row = 0; row < 4; row++)
                {
                    int style = _random.Next(3);
                    ref TileSnapshot tile = ref Cell(x + col, y - 3 + row, true);
                    tile.TileType = 27;
                    tile.HasTile = true;
                    tile.FrameX = (short)(18 * col + 36 * (row < 2 ? head : style));
                    tile.FrameY = (short)(18 * row);
                }
            }
            FrameDecorationSquare(x, y);
            if (Cell(x, y).HasTile) FrameDecorationSquare(x, y);
        }

        private void GenerateHerbs()
        {
            double attempts = _settings.Width * 1.7;
            if (_settings.Remix) attempts *= 5;
            int radius = (int)(15 * (_settings.Width / 4200.0));
            int bottom = _settings.Height - 20;
            for (int i = 0; i < attempts; i++)
            {
                int x = _random.Next(20, _settings.Width - 20);
                int y;
                if (_settings.Remix) y = _random.Next(20, bottom);
                else if (_random.Next(40) == 0) y = _random.Next((_region._rockLayer + _settings.Height) / 2, bottom);
                else if (_random.Next(10) != 0) y = _random.Next(_region._worldSurface, bottom);
                else y = _random.Next(20, bottom);
                while (y < bottom && !Cell(x, y).HasTile) y++;
                TileSnapshot ground = Cell(x, y), air = Cell(x, y - 1);
                if (!ground.HasTile || ground.Inactive || ground.HalfBlock || ground.Slope != 0 || air.HasTile || air.LiquidAmount > 0) continue;
                int style = ground.TileType switch
                {
                    2 or 109 => 0, 60 => 1, 0 or 59 => 2, 23 or 661 or 25 or 203 or 199 or 662 => 3,
                    53 or 116 when x >= BeachDistance && x <= _settings.Width - BeachDistance => 4,
                    57 or 633 => 5, 147 or 163 or 164 or 161 or 200 => 6, _ => -1
                };
                if (style < 0) continue;
                int count = 0;
                for (int col = Math.Max(4, x - radius); col <= Math.Min(_settings.Width - 4, x + radius) && count < 5; col++)
                for (int row = Math.Max(4, y - radius); row <= Math.Min(_settings.Height - 4, y + radius); row++)
                    if (Cell(col, row).TileType is >= 82 and <= 84) count++;
                if (count >= 5) continue;
                ref TileSnapshot herb = ref Cell(x, y - 1, true);
                herb.TileType = 82;
                herb.HasTile = true;
                herb.FrameX = (short)(18 * style);
                herb.FrameY = 0;
            }
        }

        private void GenerateJunglePlants()
        {
            for (int i = 0; i < _settings.Width * 100; i++)
            {
                int x = _random.Next(40, _settings.Width / 2 - 40);
                if (_settings.DungeonSide < 0) x += _settings.Width / 2;
                int bottom = _settings.Height - 300;
                int y = _random.Next(bottom);
                while (y < bottom)
                {
                    ReadOnlySpan<TileSnapshot> column = ReadStoneColumn(x, y, bottom - y);
                    int offset = 0;
                    while (offset < column.Length && !column[offset].HasTile) offset++;
                    y += offset;
                    if (offset < column.Length) break;
                }
                ref readonly TileSnapshot ground = ref Cell(x, y);
                if (!ground.HasTile || ground.TileType != 60) continue;
                y--;
                PlaceJunglePlant((x, y), (_random.Next(8), 0));
                if (Cell(x, y).TileType != 233) PlaceJunglePlant((x, y), (_random.Next(12), 1));
            }
        }

        private void PlaceJunglePlant((int X, int Y) anchor, (int X, int Y) style)
        {
            (int x, int y) = anchor;
            int width = style.Y == 0 ? 3 : 2;
            bool valid = x >= 5 && y >= 5 && x <= _settings.Width - 5 && y <= _settings.Height - 5;
            for (int col = x - 1; valid && col < x - 1 + width; col++)
            {
                valid = DecorationSolid(col, y + 1) && Cell(col, y + 1).TileType == 60;
                for (int row = y - 1; row <= y; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    valid &= !tile.HasTile || tile.TileType is 61 or 62 or 655 or 69 or 74 || tile.TileType == 185 && tile.FrameY == 0;
                }
            }
            if (valid)
            {
                for (int col = x - 1; col < x - 1 + width; col++)
                for (int row = y - 1; row <= y; row++)
                {
                    if (!Cell(col, row).HasTile) continue;
                    ref TileSnapshot old = ref Cell(col, row, true);
                    old.HasTile = old.HalfBlock = old.InvisibleBlock = old.FullbrightBlock = false;
                    old.FrameX = old.FrameY = -1;
                    old.TileType = old.TileFrameNumber = old.TileColor = 0;
                    old.Inactive = false;
                    FrameDecorationSquare(col, row);
                }
                for (int col = 0; col < width; col++)
                for (int row = 0; row < 2; row++)
                {
                    ref TileSnapshot plant = ref Cell(x - 1 + col, y - 1 + row, true);
                    plant.HasTile = true;
                    plant.TileType = 233;
                    plant.FrameX = (short)(18 * (width * style.X + col));
                    plant.FrameY = (short)(36 * style.Y + 18 * row);
                }
            }
        }
    }
}
