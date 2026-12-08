using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal (int X, int Y) LeftShellStart { get; private set; }
        internal (int X, int Y) RightShellStart { get; private set; }

        private void GenerateBeaches()
        {
            int floridaSide = _random.Next(4) == 0 ? _random.Next(2) : -1;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                int length = _random.Next(220, 260);
                if (_settings.DungeonSide == (left ? 1 : -1)) length = 275;
                int start = left ? Math.Min(length, _settings.LeftBeach - 50) - 1 :
                    Math.Max(_settings.Width - length, _settings.RightBeach + 50);
                int floor = 0;
                while (floor < _settings.Height && !Cell(start, floor).HasTile) floor++;
                if (floor == _settings.Height) throw new InvalidOperationException($"Beach start column {start} has no floor.");
                int seaLevel = floor + _random.Next(1, 5);
                int shellX = 0, count = 0;
                double depth = 1.0;
                for (int x = start; x >= 0 && x < _settings.Width; x += left ? -1 : 1)
                {
                    if (left ? x > 30 : x < _settings.Width - 30)
                    {
                        count++;
                        double scale = count switch
                        {
                            < 3 => 0.2, < 6 => 0.15, < 9 => 0.1, < 15 => 0.07, < 50 => 0.05,
                            < 75 => 0.04, < 100 => 0.03, < 125 => 0.02, < 150 => 0.01,
                            < 175 => 0.005, < 200 => 0.001, < 230 => 0.01, < 235 => 0.05,
                            < 240 => 0.1, < 245 => 0.05, < 255 => 0.01, _ => 0.0
                        };
                        if (side == floridaSide) scale = count switch
                        {
                            < 3 => 0.001, < 6 => 0.002, < 9 => 0.004, < 15 => 0.007, < 50 => 0.01,
                            < 75 => 0.014, < 100 => 0.019, < 125 => 0.027, < 150 => 0.038,
                            < 175 => 0.052, < 200 => 0.08, < 230 => 0.12, < 235 => 0.16,
                            < 240 => 0.27, < 245 => 0.43, < 255 => 0.6, _ => 0.0
                        };
                        if (count < 255) depth += _random.Next(10, 20) * scale;
                    }
                    else depth += 1.0;
                    int bed = _random.Next(15, 20);
                    double scanBottom = seaLevel + depth + bed;
                    double airBottom = seaLevel + depth * 0.75 - 3.0;
                    int yEnd = Math.Min(_settings.Height, (int)Math.Ceiling(scanBottom));
                    for (int y = 0; y < yEnd; y++)
                    {
                        ref TileSnapshot tile = ref Cell(x, y);
                        TileSnapshot result = tile;
                        result.WallType = 0;
                        if (y < airBottom)
                        {
                            result.HasTile = false;
                            if (y >= seaLevel)
                            {
                                result.LiquidAmount = y == seaLevel ? (byte)127 : byte.MaxValue;
                                if (result.LiquidKind == LiquidKind.None || (y > seaLevel && result.LiquidKind == LiquidKind.Lava))
                                    result.LiquidKind = LiquidKind.Water;
                                if (y == seaLevel && shellX == 0) shellX = x;
                            }
                        }
                        else if (y > seaLevel)
                        {
                            result.TileType = 53;
                            result.HasTile = true;
                        }
                        if (result.WallType != tile.WallType || result.HasTile != tile.HasTile || result.TileType != tile.TileType ||
                            result.LiquidAmount != tile.LiquidAmount || result.LiquidKind != tile.LiquidKind) Cell(x, y, true) = result;
                    }
                }
                if (left) LeftShellStart = (shellX, floor);
                else RightShellStart = (shellX, floor);
            }
        }
    }
}
