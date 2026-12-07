using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void CleanFinalShimmer()
        {
            Point center = _region._batch[ChunkGenerator.RegionalShimmerVersion - ChunkGenerator.RegionalMarbleVersion]!.ShimmerCenter!.Value;
            int left = Math.Max(0, center.X - 150), right = Math.Min(_settings.Width - 1, center.X + 150);
            if (_settings.GeneratingWorld)
            {
                for (int x = left; x <= right; x++)
                foreach (int y in _region._finalPassIndex!.Rows(FinalMask.Water, x, Math.Max(0, center.Y - 150), Math.Min(_settings.Height, center.Y + 76)))
                {
                    int dx = x - center.X, dy = y - center.Y;
                    if (dx * dx + dy * dy < 150 * 150 && Cell(x, y).LiquidKind != LiquidKind.Shimmer)
                    {
                        Cell(x, y, true).LiquidAmount = 0;
                        if (Cell(x, y).LiquidKind == LiquidKind.Water) Cell(x, y, true).LiquidKind = LiquidKind.None;
                    }
                }
            }
            for (int y = center.Y - 120; y <= center.Y + 120; y++)
            for (int x = center.X - 120; x <= center.X + 120; x++)
            {
                int dx = Math.Abs(x - center.X), dy = Math.Abs(y - center.Y);
                if (dx * dx + dy * dy < 120 * 120 && InsideDecorationRegion(x, y))
                {
                    ushort type = Cell(x, y).TileType;
                    if (type is 22 or 204 || _settings.DecorationRules.ConvertibleMoss[type]) Cell(x, y, true).TileType = 1;
                    else if (type is 51 or 56 or 229 or 230 or 659 or 184) Cell(x, y, true).HasTile = false;
                }
                double sx = dx * (1.0 + _random.NextDouble() * 0.02);
                double sy = dy * (y > center.Y ? 1.2 : 1.4) * (1.0 + _random.NextDouble() * 0.02);
                if (sx * sx + sy * sy < 90 * 90) PurifyShimmerTiles(x, y);
            }
            byte amount = 127;
            int row = center.Y;
            while (row < _settings.Height && (Cell(center.X, row).LiquidAmount <= amount || Cell(center.X, row).LiquidKind != LiquidKind.Shimmer))
            {
                for (int x = center.X; x >= 0 && !Cell(x, row).HasTile; x--) Fill(x);
                for (int x = center.X; x < _settings.Width && !Cell(x, row).HasTile; x++) Fill(x);
                amount = 255;
                row++;
                if (row < _settings.Height && Cell(center.X, row).HasTile) break;
            }
            if (_settings.Anniversary)
            {
                for (int x = Math.Max(0, center.X - 170); x <= Math.Min(_settings.Width - 1, center.X + 170); x++)
                for (int y = center.Y + 40; y < _settings.Height - 430; y++)
                {
                    if (Cell(x, y).TileType is 373 or 374 or 375) Cell(x, y, true).HasTile = false;
                    if (Cell(x, y).LiquidAmount > 0 && Cell(x, y).LiquidKind != LiquidKind.Shimmer) FloodFinalShimmer(x, y);
                }
            }
            RefreshFinalIndex();
            for (int x = 10; x < _settings.Width - 10; x++)
            foreach (int y in _region._finalPassIndex!.Rows(FinalMask.ShimmerTree, x, 10, _settings.Height - 10))
                if (Cell(x, y).LiquidAmount > 0 && Cell(x, y).LiquidKind == LiquidKind.Shimmer && Cell(x, y).TileType == 5) KillDecorationTile(x, y);

            void Fill(int x)
            {
                Cell(x, row, true).LiquidAmount = amount;
                Cell(x, row, true).LiquidKind = LiquidKind.Shimmer;
            }
        }

        private void PurifyShimmerTiles(int x, int y)
        {
            for (int col = x - 3; col <= x + 3; col++)
            for (int row = y - 3; row <= y + 3; row++)
            {
                if (!InsideDecorationRegion(col, row, 1) || Math.Abs(col - x) + Math.Abs(row - y) >= 6) continue;
                TileSnapshot part = Cell(col, row);
                ushort wall = part.WallType switch
                {
                    69 or 70 or 81 => (ushort)(row < _region._worldSurface ? _random.Next(10) == 0 ? 65 : 63 : 64),
                    3 or 28 or 83 or 246 or 248 or 269 => 1, 262 => 61, 274 => 185,
                    188 or 192 or 200 or 204 or 276 or 280 or 288 or 292 or 300 => 212,
                    189 or 193 or 201 or 205 or 277 or 281 or 289 or 293 or 301 => 213,
                    190 or 194 or 202 or 206 or 278 or 282 or 290 or 294 or 302 => 214,
                    191 or 195 or 203 or 207 or 279 or 283 or 291 or 295 or 303 => 215,
                    80 => (ushort)(row < _region._worldSurface + 4.0 + _random.Next(3) || row > (_settings.Height + _region._rockLayer) / 2.0 - 3 + _random.Next(3) ? 15 : 64),
                    217 or 218 or 219 or 304 or 305 or 306 or 307 => 216,
                    220 or 221 or 222 or 275 or 308 or 309 or 310 => 187,
                    _ => part.WallType
                };
                if (wall != part.WallType)
                {
                    Cell(col, row, true).WallType = wall;
                    SquareWallFrame(col, row);
                }
                if (!part.HasTile) continue;
                ushort type = part.TileType switch
                {
                    492 => 477, 661 or 662 or 70 => 60, 23 or 199 or 109 => 2,
                    25 or 117 or 203 => 1, 112 or 116 or 234 => 53,
                    398 or 402 or 399 => 397, 400 or 403 or 401 => 396, 163 or 164 or 200 => 161,
                    _ => part.TileType
                };
                if (type != part.TileType)
                {
                    TileSnapshot above = Cell(col, row - 1);
                    if (type is not (397 or 396) && above.HasTile && above.TileType is (5 or 72 or 323 or >= 583 and <= 589 or 596 or 616 or 634))
                    {
                        bool allowed = above.TileType switch { 323 => type == 53, 72 => type == 70, >= 583 and <= 589 or 634 => false, _ => type is 2 or 60 or 477 };
                        if (!allowed) KillDecorationTile(col, row - 1);
                    }
                    Cell(col, row, true).TileType = type;
                    FrameDecorationSquare(col, row);
                }
                else if (type is 32 or 352) KillDecorationTile(col, row);
            }
        }

        private void FloodFinalShimmer(int x, int y)
        {
            const int limit = 3500;
            HashSet<Point> connected = new();
            Stack<Point> work = new();
            work.Push(new Point(x, y));
            bool bounded = true;
            while (bounded && connected.Count < limit && work.TryPop(out Point p))
            {
                if (p.X <= 1 || p.X >= _settings.Width - 1 || p.Y <= 1 || p.Y >= _settings.Height - 1) { bounded = false; break; }
                TileSnapshot tile = Cell(p.X, p.Y);
                if (!(tile.HasTile && tile.TileType == 56) && (CoastalSolid(p.X, p.Y) || tile.LiquidKind == LiquidKind.Shimmer || tile.LiquidAmount == 0)) continue;
                if (!connected.Add(p)) continue;
                work.Push(new Point(p.X, p.Y + 1));
                work.Push(new Point(p.X, p.Y - 1));
                work.Push(new Point(p.X + 1, p.Y));
                work.Push(new Point(p.X - 1, p.Y));
            }
            if (bounded && connected.Count < limit)
                foreach (Point p in connected)
                {
                    ref TileSnapshot tile = ref Cell(p.X, p.Y, true);
                    tile.LiquidKind = LiquidKind.Shimmer;
                    tile.LiquidAmount = 255;
                    if (tile.TileType is 5 or 56 || tile.TileType != 28 && _settings.DecorationRules.CuttableTiles[tile.TileType]) KillDecorationTile(p.X, p.Y);
                }
        }
    }
}
