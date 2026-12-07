using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly List<(GlobalTilePosition Center, int Width)> OasisPositions = new();

    private sealed partial class BatchField
    {
        private const int OasisHeight = 20;
        private const ushort OasisSand = 53;
        internal readonly List<(int X, int Y, int HalfWidth)> Oases = new();

        private void GenerateOasis()
        {
            if (!_settings.NotTheBees)
            {
                int count = _settings.Width / 2100 + _random.Next(2);
                int margin = BeachDistance + 300;
                for (int i = 0; i < count && _settings.Width > 2 * margin && _region._worldSurface > 100; i++)
                {
                    for (int attempt = 0; attempt < _settings.Width * 2; attempt++)
                    {
                        int x = _random.Next(margin, _settings.Width - margin);
                        int y = _random.Next(100, _region._worldSurface);
                        if (PlaceRegionalOasis(x, y)) break;
                    }
                }
            }
        }

        private bool PlaceRegionalOasis(int x, int y)
        {
            bool allowed = !Cell(x, y).HasTile && Cell(x, y).WallType == 0;
            while (allowed && y <= _region._worldSurface && !Cell(x, y).HasTile && Cell(x, y).WallType == 0) y++;
            allowed = allowed && y <= _region._worldSurface - 10 && Cell(x, y).TileType == OasisSand;
            foreach ((int priorX, int priorY, int _) in Oases)
            {
                long dx = x - priorX, dy = y - priorY;
                if (dx * dx + dy * dy < 350L * 350) allowed = false;
            }
            if (allowed)
            {
                int width = _random.Next(45, 61);
                for (int col = x - width - 50; col <= x + width + 50 && allowed; col++)
                {
                    for (int row = y - OasisHeight; row <= y + OasisHeight + 4; row++)
                    {
                        TileSnapshot tile = Cell(col, row);
                        bool near = Math.Abs(col - x) < width && Math.Abs(row - y) < OasisHeight / 2;
                        if (tile.HasTile ? ((tile.TileType != 137 && SolidGenerationMaterial(tile.TileType)) || tile.TileType is 19 or 239 or 380 or 427 or (>= 435 and <= 439)) && tile.TileType != OasisSand : near && (tile.LiquidAmount > 0 || tile.WallType > 0))
                        {
                            allowed = false;
                            break;
                        }
                    }
                }
                if (allowed)
                {
                    int originalY = y;
                    while (y - originalY <= 20 && (!Cell(x - width, y + 5).HasTile || Cell(x - width, y + 5).WallType != 0 ||
                        !Cell(x + width, y + 5).HasTile || Cell(x + width, y + 5).WallType != 0)) y++;
                    CarveRegionalOasis((x, y), width);
                    if (Oases.Count < 20)
                    {
                        Oases.Add((x, y, width));
                        long start = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
                        _region.OasisPositions.Add((new(checked(start + x), y), width));
                    }
                }
            }
            return allowed;
        }

        private void CarveRegionalOasis((int X, int Y) center, int width)
        {
            int radius = width / 2;
            int right = Math.Min(_settings.Width, center.X + width * 3);
            for (int x = Math.Max(0, center.X - width * 3); x < right; x++)
            {
                double dx = Math.Abs(x - center.X) * 0.7;
                double factor = (1.0 - (double)Math.Abs(x - center.X) / (right - center.X)) * 2.3;
                factor *= factor;
                factor *= factor;
                for (int y = Math.Max(0, center.Y - OasisHeight * 4); y < Math.Min(_settings.Height, center.Y + OasisHeight * 3); y++)
                {
                    double dy = Math.Abs(y - center.Y) * 1.35;
                    double limit = radius * (0.53 + _random.NextDouble() * 0.04);
                    TileSnapshot tile = Cell(x, y);
                    if (dx * dx + dy * dy < limit * limit)
                    {
                        if (y == center.Y + 1) tile.LiquidAmount = 127;
                        else if (y > center.Y + 1) tile.LiquidAmount = byte.MaxValue;
                        if (tile.LiquidKind is LiquidKind.None or LiquidKind.Water or LiquidKind.Lava)
                            tile.LiquidKind = tile.LiquidAmount > 0 ? LiquidKind.Water : LiquidKind.None;
                        tile.HasTile = false;
                    }
                    else if (y < center.Y && dx < limit + Math.Abs(y - center.Y) * 3 * factor && tile.TileType == OasisSand) tile.HasTile = false;
                    else if (y >= center.Y && dx < limit + Math.Abs(y - center.Y) * factor && tile.WallType == 0)
                    {
                        if (!tile.HasTile || !(tile.TileType != 137 && SolidGenerationMaterial(tile.TileType))) tile.TileType = OasisSand;
                        tile.HasTile = true;
                        tile.Slope = 0;
                        tile.HalfBlock = false;
                    }
                    else continue;
                    Cell(x, y, true) = tile;
                }
            }
            for (int x = center.X - width * 2; x < center.X + width * 2; x++)
            {
                double dx = Math.Abs(x - center.X) * 0.7;
                for (int y = center.Y + OasisHeight * 2; y >= center.Y; y--)
                {
                    double dy = Math.Abs(y - center.Y) * 1.35;
                    double limit = radius * 0.5700000000000001;
                    if (dx * dx + dy * dy <= limit * limit || Cell(x, y).HasTile || Cell(x, y).WallType != 0) continue;
                    int rightEdge = OasisSupportEdge((x, y), 1);
                    int leftEdge = OasisSupportEdge((x, y), -1);
                    if (leftEdge < 0 || rightEdge < 0) continue;
                    int lift = 0;
                    for (int col = leftEdge + 1; col < rightEdge; col++)
                    {
                        if (rightEdge - leftEdge > 5 && _random.Next(5) == 0) lift = _random.Next(5, 10);
                        ref TileSnapshot baseTile = ref Cell(col, y, true);
                        baseTile.HasTile = true;
                        baseTile.TileType = OasisSand;
                        if (lift <= 0) continue;
                        lift--;
                        ref TileSnapshot cap = ref Cell(col, y - 1, true);
                        cap.HasTile = true;
                        cap.TileType = OasisSand;
                    }
                }
            }
        }

        private int OasisSupportEdge((int X, int Y) start, int direction)
        {
            int edge = -1;
            for (int step = 0; step <= 50; step++)
            {
                int x = start.X + step * direction;
                TileSnapshot ground = Cell(x, start.Y + 1);
                TileSnapshot tile = Cell(x, start.Y);
                if (!ground.HasTile || !((ground.TileType != 137 && SolidGenerationMaterial(ground.TileType)) || ground.TileType is 19 or 239 or 380 or 427 or (>= 435 and <= 439)) || tile.WallType != 0) break;
                if (!tile.HasTile) continue;
                if ((tile.TileType != 137 && SolidGenerationMaterial(tile.TileType)) || tile.TileType is 19 or 239 or 380 or 427 or (>= 435 and <= 439)) edge = x;
                break;
            }
            return edge;
        }
    }
}
