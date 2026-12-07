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
        private void GenerateVines()
        {
            foreach ((long globalX, ulong[]?[] groups) in _region._suffixCandidates!.Columns)
            {
                int x = ChunkGeometry.FloorMod(globalX, _settings.Width);
                if (x < 5 || x >= _settings.Width - 5) continue;
                for (int group = 0; group < 6; group++)
                {
                    int end = group switch { 0 => _settings.Remix ? _settings.Height - 200 : _region._worldSurface, 1 => _settings.Height - 5, _ => _settings.Height };
                    foreach (int y in SuffixCandidates.Rows(groups[group]))
                    {
                        if (y >= end || group == 1 && y < 5) continue;
                        TileSnapshot source = Cell(x, y);
                        if (!source.HasTile || group == 2 && _random.Next(5) != 0 || source.Slope is 3 or 4 || group == 0 && source.TileType == 192 && _random.Next(4) != 0) continue;
                        if (!AllowsMoreVines(x, y)) continue;
                        ushort vine = group switch { 0 => 52, 1 => 62, 2 => 528, 3 => 636, 4 => 205, _ => 638 };
                        if (group == 0)
                        {
                            if (source.WallType is 68 or 65 or 66 or 63 || Cell(x, y + 1).WallType is 68 or 65 or 66 or 63) vine = 382;
                            if (_settings.Remix && _random.Next(5) == 0) vine = 382;
                        }
                        else if (group == 1 && TryJungleHive(x, y)) continue;
                        if (_random.Next(5) >= 3) continue;
                        int length = _random.Next(1, 10);
                        for (int row = y + 1; row <= y + length && row < end && !Cell(x, row).HasTile; row++)
                        {
                            ref TileSnapshot growth = ref Cell(x, row, true);
                            growth.HasTile = true;
                            growth.TileType = vine;
                            if (group == 0) CopyAshTreeColor(ref growth, Cell(x, row - 1));
                        }
                    }
                }
            }
        }

        internal bool FrameVineSupport(int x, int y)
        {
            TileSnapshot vine = Cell(x, y), above = Cell(x, y - 1);
            int support = above.HasTile && !above.Inactive && above.Slope is not (3 or 4) ? above.TileType : -1;
            bool converted = false;
            if (support != vine.TileType)
            {
                ushort next = support switch
                {
                    60 or 62 => 62, 109 or 115 => 115, 23 or 636 or 661 => 636,
                    199 or 205 or 662 => 205, 2 or 52 when vine.TileType != 382 => 52,
                    382 => 382, 70 or 528 => 528, 633 or 638 => 638, _ => 0
                };
                converted = next != 0 && next != vine.TileType;
                if (converted)
                {
                    Cell(x, y, true).TileType = next;
                    FrameDecorationSquare(x, y);
                }
                else if (next == 0 && !(vine.TileType is 52 or 382 && support is 2 or 192))
                    KillDecorationTile(x, y);
            }
            return converted;
        }

        private bool TryJungleHive(int x, int y)
        {
            TileSnapshot above = Cell(x, y - 1), rightAbove = Cell(x + 1, y - 1);
            bool bee = _settings.NotTheBees && y < _settings.Height - 10 && above.HasTile && above.Slope is not (3 or 4) && rightAbove.HasTile && rightAbove.Slope is not (3 or 4) && above.TileType is 60 or 444 or 230;
            bool valid = bee || Cell(x + 1, y) is { HasTile: true, TileType: 60, Slope: not (3 or 4) } && _random.Next(40) == 0;
            if (valid)
            {
                for (int col = x; col <= x + 1; col++)
                for (int row = y + 1; row <= y + 2; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    if (tile.HasTile && (!_settings.DecorationRules.CuttableTiles[tile.TileType] || tile.TileType == 444) || tile.LiquidAmount != 0 || _settings.DecorationRules.HousingWalls[tile.WallType]) valid = false;
                }
            }
            if (valid)
            {
                int radius = bee ? _random.Next(3, 10) : 20;
                for (int col = x - radius; valid && col <= x + radius; col++)
                for (int row = y - radius; valid && row <= y + radius; row++)
                    if (Cell(col, row) is { HasTile: true, TileType: 444 }) valid = false;
            }
            if (valid)
            {
                for (int col = x; col <= x + 1; col++)
                for (int row = y + 1; row <= y + 2; row++) KillDecorationTile(col, row);
                for (int col = x; col <= x + 1; col++)
                for (int row = y + 1; row <= y + 2; row++)
                {
                    ref TileSnapshot hive = ref Cell(col, row, true);
                    hive.HasTile = true;
                    hive.TileType = 444;
                    hive.FrameX = (short)((col - x) * 18);
                    hive.FrameY = (short)((row - y - 1) * 18);
                }
            }
            return valid;
        }

        private bool AllowsMoreVines(int x, int y)
        {
            bool valid = InsideDecorationRegion(x, y, 30);
            int count = 0;
            bool obstructedOrigin = valid && Obstructs(x, y);
            for (int col = x - 4; valid && col <= x + 4; col++)
            for (int row = y - 6; valid && row <= y + 10; row++)
            {
                ushort type = Cell(col, row).TileType;
                if (!TileID.Sets.IsVine[type]) continue;
                count++;
                if (!obstructedOrigin && row > y && Visible(col, row)) count += (row - y) * (type == 528 ? 20 : 2);
                valid = count <= 60;
            }
            return valid;

            bool Obstructs(int col, int row) => Cell(col, row) is { HasTile: true, Inactive: false } tile && DecorationMaterialSolid(tile.TileType);
            bool Visible(int targetX, int targetY)
            {
                int dx = Math.Abs(targetX - x), dy = targetY - y, col = x, row = y;
                float xRate = dx == 0 ? 0f : Math.Max(1f, (float)dx / dy);
                float yRate = dx == 0 ? 1f : Math.Max(1f, (float)dy / dx);
                float xRemainder = 0, yRemainder = 0;
                bool horizontal = true, done = false, clear = true;
                while (!done && clear)
                {
                    ref float remainder = ref (horizontal ? ref xRemainder : ref yRemainder);
                    remainder += horizontal ? xRate : yRate;
                    int steps = (int)remainder;
                    remainder %= 1f;
                    for (int i = 0; i < steps && clear && !done; i++)
                    {
                        clear = !Obstructs(col, row) && (horizontal ? !Obstructs(col, row - 1) && !Obstructs(col, row + 1) : !Obstructs(col - 1, row) && !Obstructs(col + 1, row));
                        if (dx == 0 && dy == 0) done = true;
                        else if (horizontal) { col += Math.Sign(targetX - x); dx--; }
                        else { row++; dy--; }
                        if (dx == 0 && dy == 0 && steps == 1) done = true;
                    }
                    if (Obstructs(col, row)) clear = false;
                    if (horizontal && dy > 0 || !horizontal && dx > 0) horizontal = !horizontal;
                }
                return clear;
            }
        }
    }
}
