using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void RemoveBrokenTraps()
        {
            if (_settings.NoTraps && !_settings.Anniversary && !_settings.NotTheBees) return;
            PrepareCoastalFraming();
            FinalPassIndex index = _region._finalPassIndex!;
            HashSet<Point> visited = new();
            Queue<Point> pending = new();
            HashSet<Point> connected = new();
            List<Point> wireOrder = new();
            for (int x = 50; x < _settings.Width - 50; x++)
                foreach (int y in index.Rows(FinalMask.Wire, x, 50, _settings.Height - 50))
                {
                    Point start = new(x, y);
                    if (visited.Contains(start) || !Cell(x, y).WireRed) continue;
                    connected.Clear();
                    wireOrder.Clear();
                    pending.Clear();
                    pending.Enqueue(start);
                    bool mechanism = false, trigger = false;
                    while (pending.TryDequeue(out Point p))
                    {
                        if (!InsideDecorationRegion(p.X, p.Y, 5) || !index.Has(FinalMask.Wire, p.X, p.Y)) continue;
                        TileSnapshot tile = Cell(p.X, p.Y);
                        if (!tile.WireRed) continue;
                        connected.Add(p);
                        visited.Add(p);
                        wireOrder.Add(p);
                        mechanism |= IsMechanism(tile);
                        trigger |= IsTrigger(tile);
                        if (mechanism && trigger) break;
                        Enqueue(p.X - 1, p.Y);
                        Enqueue(p.X + 1, p.Y);
                        Enqueue(p.X, p.Y - 1);
                        Enqueue(p.X, p.Y + 1);
                    }
                    if (mechanism && trigger) continue;
                    foreach (Point p in wireOrder)
                    {
                        ref TileSnapshot tile = ref Cell(p.X, p.Y, true);
                        tile.WireRed = false;
                        if (IsMechanism(tile))
                        {
                            if (tile.Actuator) tile.Actuator = false;
                            else if (tile.TileType != 105) KillDecorationTile(p.X, p.Y);
                        }
                        else if (IsTrigger(tile))
                        {
                            if (tile.TileType == 314) tile.FrameX = 1;
                            else if (tile.TileType == 411)
                            {
                                int left = p.X - tile.FrameX / 18 % 2, top = p.Y - tile.FrameY / 18 % 2;
                                KillDecorationTile(p.X, p.Y);
                                for (int col = left; col < left + 2; col++)
                                for (int row = top; row < top + 2; row++)
                                    if (Cell(col, row).HasTile && Cell(col, row).TileType == 411) KillDecorationTile(col, row);
                            }
                            else KillDecorationTile(p.X, p.Y);
                        }
                    }
                }
            void Enqueue(int x, int y)
            {
                Point p = new(x, y);
                if (!connected.Contains(p)) pending.Enqueue(p);
            }
            static bool IsMechanism(TileSnapshot tile) => tile.Actuator || tile.HasTile && tile.TileType is
                (137 or 443 or 105 or 349 or 141 or 142 or 143 or 42 or 34 or 130 or 131 or 506 or 546 or 557 or 593 or 594);
            static bool IsTrigger(TileSnapshot tile) => tile.HasTile && (tile.TileType is 135 or 136 or 132 or 144 or 411 or 441 or 468 ||
                                                                         tile.TileType == 467 && tile.FrameX / 36 == 4 || tile.TileType == 314 && tile.FrameX is 20 or 21);
        }

        private void FrameBrokenTrapBoulder(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            int offset = tile.FrameX / 18;
            int style = offset > 1 ? 36 : 0;
            int left = x - offset + style / 18;
            int top = y - tile.FrameY % 36 / 18;
            if (!_breakingCoastalObject && tile.HasTile && InsideDecorationRegion(left, top - 1) && InsideDecorationRegion(left + 1, top + 2))
            {
                bool intact = true;
                for (int col = left; col < left + 2; col++)
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot part = Cell(col, row);
                    intact &= part.HasTile && part.TileType == tile.TileType && part.FrameX == (col - left) * 18 + style && part.FrameY == (row - top) * 18 + tile.FrameY / 36 * 36;
                }
                if (!intact || !CoastalSupport(left, top + 2) && !CoastalSupport(left + 1, top + 2) &&
                    !ProtectsBoulder(Cell(left, top - 1).TileType) && !ProtectsBoulder(Cell(left + 1, top - 1).TileType))
                {
                    _breakingCoastalObject = true;
                    for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                        if (Cell(col, row).TileType == tile.TileType) KillDecorationTile(col, row);
                    _breakingCoastalObject = false;
                }
            }

            bool ProtectsBoulder(ushort type) => _settings.DecorationRules.BasicChest[type] || type is 88 or 441 or 468 or 470 or 475;
        }
    }
}