using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (GlobalTilePosition Left, GlobalTilePosition Right)? ShellStarts { get; private set; }

    private sealed partial class BatchField
    {
        private const ushort ShellBlock = 495;
        private const ushort HardenedSand = 397;
        private static readonly (int Min, int Max)[] ShellOffsets = { (10, 35), (40, 65), (70, 95), (100, 125), (10, 25) };

        private void GenerateShellPiles(BatchField beaches)
        {
            LeftShellStart = beaches.LeftShellStart;
            RightShellStart = beaches.RightShellStart;
            if (_settings.DontStarve) GenerateMarblePiles();
            for (int side = 0; side < 2 && !_settings.NotTheBees; side++)
            {
                if (_random.Next(2) != 0) continue;
                int outward = side == 0 ? -1 : 1;
                (int startX, int startY) = side == 0 ? LeftShellStart : RightShellStart;
                int x = startX, y = startY;
                for (int col = Math.Max(1, startX - 20); col <= Math.Min(_settings.Width - 2, startX + 20); col++)
                {
                    for (int row = Math.Max(1, startY - 10); row <= Math.Min(_settings.Height - 1, startY + 10); row++)
                    {
                        TileSnapshot sand = Cell(col, row), air = Cell(col, row - 1), sea = Cell(col + outward, row);
                        if (!sand.HasTile || sand.TileType != OasisSand || air.HasTile || air.LiquidAmount != 0 || sea.HasTile || sea.LiquidAmount == 0) continue;
                        x = col;
                        y = row;
                    }
                }
                y -= 50;
                x += outward * _random.Next(5);
                int extra = 0;
                if (_random.Next(2) == 0) extra += _random.Next(10);
                if (_random.Next(3) == 0) extra += _random.Next(15);
                if (side == 0)
                {
                    x -= extra;
                    LeftShellStart = (x, y);
                }
                else
                {
                    // 母本右岸的两次额外偏移仍修改左岸起点。
                    LeftShellStart = (LeftShellStart.X + extra, LeftShellStart.Y);
                    RightShellStart = (x, y);
                }
                if (_random.Next(4) != 0) PlaceShellPile(x, y);
                int chance = _random.Next(2, 4);
                for (int i = 0; i < ShellOffsets.Length; i++)
                {
                    if (_random.Next(chance) != 0) continue;
                    int offset = _random.Next(ShellOffsets[i].Min, ShellOffsets[i].Max);
                    PlaceShellPile(x + (i == ShellOffsets.Length - 1 ? -outward : outward) * offset, y);
                }
            }
            long regionStart = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            _region.ShellStarts = (new(checked(regionStart + LeftShellStart.X), LeftShellStart.Y), new(checked(regionStart + RightShellStart.X), RightShellStart.Y));
        }

        private void PlaceShellPile(int x, int y)
        {
            bool valid = x >= 0 && x < _settings.Width && y >= 0;
            while (valid && y <= _region._worldSurface && !SolidCell(x, y)) y++;
            if (valid && y <= _region._worldSurface && Cell(x, y).TileType == OasisSand && Cell(x, y).WallType == 0)
            {
                y--;
                double cx = x, cy = y;
                double vx = _random.NextDouble() * 0.6 - 0.3, vy = _random.NextDouble() * 0.5 + 0.5;
                int radius = _random.Next(2, 4);
                if (_random.Next(10) == 0) radius++;
                int steps = _random.Next(3, 6);
                for (int step = 0; step < steps; step++)
                {
                    for (int col = x - radius * 4; col <= x + radius * 4; col++)
                    {
                        double dx = (cx - col) * 0.6;
                        for (int row = y + radius * 4; row > y - radius * 4; row--)
                        {
                            double limit = radius * _random.Next(70, 91) * 0.01;
                            double dy = cy - row;
                            if (dx * dx + dy * dy >= limit * limit) continue;
                            bool shell = row <= y + 1 || _random.Next(6) == 0;
                            if (col < 0 || col >= _settings.Width || row < 0 || row + 3 >= _settings.Height) continue;
                            if (!shell && Cell(col, row).TileType == ShellBlock) continue;
                            for (int depth = 0; depth <= (shell ? 3 : 0); depth++)
                            {
                                if (depth > 0 && Cell(col, row + depth).HasTile) break;
                                ref TileSnapshot tile = ref Cell(col, row + depth, true);
                                tile.HasTile = true;
                                tile.TileType = !shell || depth == 2 ? OasisSand : depth == 3 ? HardenedSand : ShellBlock;
                                tile.HalfBlock = false;
                                tile.Slope = 0;
                            }
                        }
                    }
                    cx += vx;
                    cy += vy;
                    // 母本未保存 Clamp 返回值。
                    vx += _random.NextDouble() * 0.2 - 0.1;
                    vy += _random.NextDouble() * 0.2 - 0.1;
                }
            }
        }
    }
}
