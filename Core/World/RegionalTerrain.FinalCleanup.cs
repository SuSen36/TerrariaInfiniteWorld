using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateFinalCleanup()
        {
            PrepareCoastalFraming();
            FinalPassIndex index = _region._finalPassIndex!;
            long left = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            FillFinalWallHoles(index, left);
            for (int x = 0; x < _settings.Width; x++)
            foreach (int y in index.Rows(FinalMask.Cleanup, x, 0, _settings.Height))
            {
                TileSnapshot tile = Cell(x, y);
                if (y + 1 < _settings.Height && tile.HasTile && tile.TileType is (53 or 112 or 234 or 224 or 123) && !CoastalSolid(x, y + 1))
                {
                    int end = SettleFinalSand(x, y);
                    for (int row = y + 1; row <= end; row++) index.Observe(checked(left + x), row, Cell(x, row));
                    if (y > 0 && Cell(x, y - 1).TileType == 323) FrameDecorationTile(x, y - 1);
                }
                if (tile.WallType is 187 or 216 && tile.LiquidAmount > 0 && !_settings.Remix)
                {
                    ref TileSnapshot liquid = ref Cell(x, y, true);
                    liquid.LiquidAmount = 255;
                    liquid.LiquidKind = LiquidKind.Lava;
                }
                ushort type = Cell(x, y).TileType;
                if (type is 485 or 187 or 165 or 28 or 10 or 11 or 26 or 323 or 5 or 72 or >= 583 and <= 589 or 596 or 616 or 634)
                {
                    FrameDecorationTile(x, y);
                    if (Cell(x, y).HasTile && InsideDecorationRegion(x, y, 6))
                    {
                        if (type == 11) FrameFinalOpenDoor(x, y);
                        if (type is 187 or 28 or 10) FramePileObject(x, y);
                        if (type is >= 583 and <= 589 or 634) FrameFinalTree(x, y, type);
                    }
                }
                if (Cell(x, y).TileType == 137)
                {
                    Cell(x, y, true).Slope = 0;
                    Cell(x, y, true).HalfBlock = false;
                }
                tile = Cell(x, y);
                if (tile.HasTile && _settings.StructureRules.IsBoulder(tile.TileType))
                {
                    int bx = x - tile.FrameX / 18, by = y - tile.FrameY / 18;
                    if (bx >= 0 && bx + 1 < _settings.Width && by > 0 && by + 1 < _settings.Height)
                    {
                        bool altar = false;
                        for (int col = bx; col <= bx + 1; col++)
                        {
                            if (Cell(col, by - 1).HasTile && Cell(col, by - 1).TileType == 26) { altar = true; break; }
                            for (int row = by; row <= by + 1; row++) SetPart(col, row, tile.TileType, (short)((col - bx) * 18), (short)((row - by) * 18));
                        }
                        if (altar)
                            for (int col = bx; col <= bx + 1; col++)
                            for (int row = by; row <= by + 1; row++) SetPart(col, row, (ushort)(tile.TileType == 484 ? 397 : 0), 0, 0);
                    }
                }
                if (Cell(x, y).TileType == 323 && Cell(x, y).LiquidAmount != 0) KillDecorationTile(x, y);
                if (_settings.StructureRules.IsDungeonWall(Cell(x, y).WallType))
                {
                    if (Cell(x, y).LiquidKind == LiquidKind.Lava) Cell(x, y, true).LiquidKind = Cell(x, y).LiquidAmount == 0 ? LiquidKind.None : LiquidKind.Water;
                    if (Cell(x, y).HasTile && Cell(x, y).TileType == 56)
                    {
                        KillDecorationTile(x, y);
                        Cell(x, y, true).LiquidKind = LiquidKind.Water;
                        Cell(x, y, true).LiquidAmount = 255;
                    }
                }
                if (Cell(x, y).HasTile && Cell(x, y).TileType == 314)
                    for (int row = y; row >= Math.Max(0, y - 14); row--)
                    {
                        ref TileSnapshot track = ref Cell(x, row, true);
                        track.LiquidAmount = 0;
                        if (track.LiquidKind == LiquidKind.Water) track.LiquidKind = LiquidKind.None;
                    }
                if (Cell(x, y).HasTile && Cell(x, y).TileType == 332 && y + 1 < _settings.Height && !Cell(x, y + 1).HasTile)
                {
                    ref TileSnapshot below = ref Cell(x, y + 1, true);
                    below = new TileSnapshot { HasTile = true, TileType = 332 };
                    index.Observe(checked(left + x), y + 1, below);
                }
                if (x > BeachDistance && x < _settings.Width - BeachDistance && y < _region._worldSurface && Cell(x, y).LiquidAmount is > 0 and < 255)
                {
                    TileSnapshot west = Cell(x - 1, y), east = Cell(x + 1, y), below = Cell(x, y + 1);
                    IReadOnlyList<bool> clouds = _settings.DecorationRules.Clouds;
                    if (west.LiquidAmount < 255 && east.LiquidAmount < 255 && below.LiquidAmount < 255 && !clouds[west.TileType] && !clouds[east.TileType] && !clouds[below.TileType])
                    {
                        Cell(x, y, true).LiquidAmount = 0;
                        if (Cell(x, y).LiquidKind == LiquidKind.Water) Cell(x, y, true).LiquidKind = LiquidKind.None;
                    }
                }
            }
            int required = _settings.Width <= 4200 ? 3 : _settings.Width <= 6400 ? 6 : 9;
            if (_settings.Anniversary) required *= 5;
            for (int attempt = 1; attempt < 3000 && required > 0; attempt++)
            {
                int x = _random.Next(50, _settings.Width - 50), y = _random.Next(50, _settings.Height - 200);
                TileSnapshot tile = Cell(x, y);
                if (!tile.HasTile || !(tile.TileType is 0 or 668 || _settings.NotTheBees && tile.TileType == 59)) continue;
                ref TileSnapshot dirtiest = ref Cell(x, y, true);
                dirtiest.Slope = 0;
                dirtiest.HalfBlock = dirtiest.Inactive = false;
                dirtiest.TileType = 668;
                required--;
            }
            if (_settings.NoTraps || _settings.Anniversary || _settings.Drunk || _settings.NotTheBees || _settings.Good || _settings.Remix) RefreshFinalIndex();
            if (_settings.NoTraps) { FinishNoTraps(); RefreshFinalIndex(); }
            if (_settings.Anniversary) { FinishTenthAnniversaryWorld(); RefreshFinalIndex(); }
            if (_settings.Drunk) { FinishDrunkGen(); RefreshFinalIndex(); }
            if (_settings.NotTheBees)
            {
                ApplyBeeMaterials();
                RefreshFinalIndex();
                FinishNotTheBees();
                RefreshFinalIndex();
            }
            if (_settings.Good) { FinishGetGoodWorld(); RefreshFinalIndex(); }
            if (_settings.Remix) { FinishRemixWorld(); RefreshFinalIndex(); }
            CleanFinalShimmer();

            void SetPart(int x, int y, ushort type, short frameX, short frameY)
            {
                ref TileSnapshot part = ref Cell(x, y, true);
                part.HasTile = true;
                part.Slope = 0;
                part.HalfBlock = false;
                part.TileType = type;
                part.FrameX = frameX;
                part.FrameY = frameY;
                index.Observe(checked(left + x), y, part);
            }
        }

        private void FillFinalWallHoles(FinalPassIndex index, long left)
        {
            Queue<Point> pending = new();
            HashSet<Point> visited = new();
            Dictionary<ushort, int> border = new();
            for (int column = 0; column < _settings.Width; column++)
            {
                int x = Math.Clamp(column, 2, _settings.Width - 3);
                foreach (int above in index.Rows(FinalMask.Wall, x, 2, _region._worldSurface - 1))
                {
                    int y = above + 1;
                    if (index.Has(FinalMask.Wall, x, y)) continue;
                    pending.Clear();
                    visited.Clear();
                    border.Clear();
                    pending.Enqueue(new Point(x, y));
                    while (visited.Count < 150 && pending.TryDequeue(out Point pos))
                    {
                        if (!InsideDecorationRegion(pos.X, pos.Y, 1) || !visited.Add(pos)) continue;
                        if (index.Has(FinalMask.Wall, pos.X, pos.Y))
                        {
                            ushort wall = Cell(pos.X, pos.Y).WallType;
                            border[wall] = border.GetValueOrDefault(wall) + 1;
                            continue;
                        }
                        if (index.Has(FinalMask.Active, pos.X, pos.Y) && index.Has(FinalMask.Active, pos.X - 1, pos.Y) &&
                            index.Has(FinalMask.Active, pos.X + 1, pos.Y) && index.Has(FinalMask.Active, pos.X, pos.Y - 1) &&
                            index.Has(FinalMask.Active, pos.X, pos.Y + 1)) continue;
                        Enqueue(pos.X - 1, pos.Y);
                        Enqueue(pos.X + 1, pos.Y);
                        Enqueue(pos.X, pos.Y - 1);
                        Enqueue(pos.X, pos.Y + 1);
                    }
                    if (pending.Count != 0 || visited.Count == 1) continue;
                    ushort fill = 2;
                    int maximum = -1;
                    foreach ((ushort wall, int count) in border)
                        if (count > maximum) { maximum = count; fill = wall; }
                    foreach (Point pos in visited)
                    {
                        if (index.Has(FinalMask.Wall, pos.X, pos.Y)) continue;
                        ref TileSnapshot tile = ref Cell(pos.X, pos.Y, true);
                        tile.WallType = fill;
                        index.Observe(checked(left + pos.X), pos.Y, tile);
                    }
                }
            }
            void Enqueue(int x, int y)
            {
                Point pos = new(x, y);
                if (!visited.Contains(pos)) pending.Enqueue(pos);
            }
        }

        private void FrameFinalOpenDoor(int x, int y)
        {
            TileSnapshot door = Cell(x, y);
            int frame = door.FrameX % 72;
            int hinge = x + (frame == 18 ? -1 : frame == 36 ? 1 : 0);
            int left = frame is 36 or 54 ? hinge - 1 : hinge;
            int top = y - door.FrameY % 54 / 18;
            bool intact = CoastalSolid(hinge, top - 1) && CoastalSolid(hinge, top + 3);
            for (int col = left; intact && col < left + 2; col++)
                for (int row = top; row < top + 3; row++) intact &= Cell(col, row).HasTile && Cell(col, row).TileType == 11;
            if (!intact)
                for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 3; row++) KillCoastalDecoration(col, row);
        }

        private int SettleFinalSand(int x, int y)
        {
            ushort type = Cell(x, y).TileType;
            ushort support = type switch { 53 => 397, 112 => 398, 234 => 399, 224 => 147, 123 => 1, _ => throw new InvalidOperationException() };
            int end = y + 1;
            TileSnapshot below = Cell(x, end);
            if (y < _region._worldSurface + 10 && !below.HasTile && below.WallType != 191 && !OceanDepths(x, y))
            {
                int count = 10;
                for (int row = end; row < Math.Min(end + 10, _settings.Height); row++)
                {
                    TileSnapshot candidate = Cell(x, row);
                    if (candidate.HasTile && candidate.TileType == 314) { count = 0; break; }
                }
                while (!Cell(x, end).HasTile && count > 0 && end < _settings.Height - 50)
                {
                    ref TileSnapshot above = ref Cell(x, end - 1, true);
                    above.Slope = 0;
                    above.HalfBlock = false;
                    ref TileSnapshot fill = ref Cell(x, end, true);
                    fill.TileType = type;
                    fill.HasTile = true;
                    fill.Slope = 0;
                    fill.HalfBlock = false;
                    end++;
                    count--;
                }
                TileSnapshot last = Cell(x, end);
                if (count == 0 && !last.HasTile)
                {
                    ref TileSnapshot foundation = ref Cell(x, end, true);
                    foundation.TileType = support;
                    foundation.HasTile = true;
                }
                else if (last.HasTile && LateSolid(last.TileType) && !_settings.DecorationRules.SolidTops[last.TileType])
                {
                    ref TileSnapshot foundation = ref Cell(x, end, true);
                    foundation.Slope = 0;
                    foundation.HalfBlock = false;
                }
            }
            else if (LateSolid(below.TileType) && !_settings.DecorationRules.SolidTops[below.TileType] && (below.Slope is 1 or 2 || below.HalfBlock))
            {
                ref TileSnapshot foundation = ref Cell(x, end, true);
                foundation.Slope = 0;
                foundation.HalfBlock = false;
            }
            else Cell(x, y, true).TileType = support;
            return end;
        }
    }
}
