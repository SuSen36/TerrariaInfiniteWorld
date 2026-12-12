using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private int _caveCount, _caveRock, _caveIce, _caveSand, _caveLava, _caveShroom, _caveLimit;
        private readonly HashSet<Point> _countedCave = new();
        private readonly Stack<Point> _caveFrontier = new();
        private static readonly Point[] CaveNeighbors = [new(-1, 0), new(1, 0), new(0, -1), new(0, 1)];
        private ushort _caveCrackedBrick;
        private bool _caveIceSolid, _caveTempleSolid, _caveHiveSolid, _caveWoodSolid;

        internal bool IsCaveFrameSupport(ushort type) => SolidGenerationMaterial(type) && !NonSolidAtCaveStage(type);

        internal bool NonSolidAtCaveStage(ushort type) => (_caveCrackedBrick != 0 && type == _caveCrackedBrick) || type is 190 or 192 || type == 162 && !_caveIceSolid || type == 225 && !_caveHiveSolid || type == 226 && !_caveTempleSolid || type == 232 && !_caveWoodSolid;

        private bool CaveSolid(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            bool solid = tile.TileType switch
            {
                162 => _caveIceSolid,
                225 => _caveHiveSolid,
                226 => _caveTempleSolid,
                232 => _caveWoodSolid,
                190 or 192 => false,
                _ => tile.TileType != _caveCrackedBrick || _caveCrackedBrick == 0
            };
            return solid && SolidCell(x, y);
        }

        private int CountCave(int x, int y, bool jungle = false, bool lavaOk = false)
        {
            _caveCount = _caveRock = _caveIce = _caveSand = _caveLava = _caveShroom = 0;
            _countedCave.Clear();
            _caveFrontier.Clear();
            _caveFrontier.Push(new Point(x, y));
            // 母本只给非实心格去重。不同路径碰到同一块岩壁会分别计入 rockCount。
            while (_caveCount < _caveLimit && _caveFrontier.TryPop(out Point point))
            {
                x = point.X;
                y = point.Y;
                if (x <= 1 || x >= _settings.Width - 1 || y <= 1 || y >= _settings.Height - 1) { _caveCount = _caveLimit; break; }
                if (_countedCave.Contains(point)) continue;
                ref TileSnapshot tile = ref Cell(x, y);
                if (tile.WallType == 244 || tile.LiquidType == LiquidID.Shimmer && tile.LiquidAmount > 0 || !jungle && tile.WallType != 0) { _caveCount = _caveLimit; break; }
                if (!jungle && tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Lava)
                {
                    _caveLava++;
                    if (!lavaOk) { _caveCount = _caveLimit; break; }
                }
                if (tile.HasTile)
                {
                    if (tile.TileType == 70) _caveShroom++;
                    if (tile.TileType == 1) _caveRock++;
                    if (tile.TileType is 147 or 161) _caveIce++;
                    if (tile.TileType is 53 or 396 or 397) _caveSand++;
                }
                if (CaveSolid(x, y)) continue;
                _countedCave.Add(point);
                _caveCount++;
                _caveFrontier.Push(new Point(x, y + 1));
                _caveFrontier.Push(new Point(x, y - 1));
                _caveFrontier.Push(new Point(x + 1, y));
                _caveFrontier.Push(new Point(x - 1, y));
            }
            return _caveCount;
        }

        private void SpreadCaveWall(Point start, ushort wall)
        {
            Queue<Point> pending = new();
            HashSet<Point> scheduled = new() { start };
            pending.Enqueue(start);
            int air = 0;
            while (pending.TryDequeue(out Point point))
            {
                int x = point.X, y = point.Y;
                if (x < 1 || x >= _settings.Width - 1 || y < 1 || y >= _settings.Height - 1) continue;
                ref TileSnapshot tile = ref Cell(x, y);
                bool replace = wall == 15;
                if (replace ? tile.WallType == wall || tile.WallType is 4 or 40 or 3 or 87 or 34 : tile.WallType != 0) continue;
                bool solid = CaveSolid(x, y);
                if (replace && !solid && ++air >= 5000) continue;
                if (!solid || tile.HasTile) Cell(x, y, true).WallType = wall;
                if (solid) continue;
                foreach (Point offset in CaveNeighbors)
                {
                    Point neighbor = new(x + offset.X, y + offset.Y);
                    if (scheduled.Add(neighbor)) pending.Enqueue(neighbor);
                }
            }
        }

        private void GenerateCaveWalls(ushort crackedBrick)
        {
            _caveCrackedBrick = crackedBrick;
            _caveTempleSolid = true;
            _caveLimit = 1500;
            for (int band = 0; band < 3; band++)
            {
                if (band == 1 && !_settings.Remix) continue;
                int retries = band == 2 ? 1000 : 500;
                double target = _settings.Width * (band == 2 ? 0.02 : 0.04);
                if (band != 2) target = (int)target;
                for (int index = 0; index < target; index++)
                {
                    for (int attempt = 0; attempt <= retries; attempt++)
                    {
                        int x = _random.Next(200, _settings.Width - 200);
                        int y;
                        if (band == 2) y = _random.Next(_region._worldSurface, _region._holeLavaLine);
                        else if (band == 1) y = _random.Next(_region._rockLayer, _settings.Height - 350);
                        else
                        {
                            y = _random.Next((_region._worldSurface + _region._rockLayer) / 2, _settings.Height - 220);
                            if (_settings.Remix) y = _random.Next(_region._worldSurface + 25, _region._rockLayer);
                        }
                        if (band == 2 && Cell(x, y).WallType != 64) continue;
                        int count = CountCave(x, y, jungle: band == 2, lavaOk: band == 0);
                        if (count < 10 || count >= _caveLimit || attempt == retries) continue;
                        if (band == 1 && (_caveIce > 0 || _caveLava > 0 || _caveSand > 0)) break;
                        ushort wall;
                        if (band == 0)
                        {
                            int variant = _random.Next(2);
                            wall = _caveShroom > _caveRock * 0.75 ? (ushort)80 : _caveIce > 0 ? (ushort)(variant == 0 ? 40 : 71) : _caveLava > 0 ? (ushort)79 : _random.Next(4) switch { 0 => (ushort)59, 1 => (ushort)61, 2 => (ushort)170, _ => (ushort)171 };
                        }
                        else wall = band == 2 ? (ushort)15 : (ushort)(_random.Next(2) == 0 ? 2 : 63);
                        SpreadCaveWall(new Point(x, y), wall);
                        break;
                    }
                }
            }
        }
    }
}
