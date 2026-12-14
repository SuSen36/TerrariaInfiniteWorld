using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal readonly int[] _mossPalette = new int[3];
        internal ushort _mossTile, _mossWall, _neonMoss;
        internal SortedSet<(int X, int Y)>? _mossCandidates;
        internal (int X, int Y) _mossCursor;

        internal int _caveCount, _caveRock, _caveIce, _caveSand, _caveLava, _caveShroom, _caveLimit;
        internal readonly HashSet<Point> _countedCave = new();
        internal readonly Stack<Point> _caveFrontier = new();
        internal static readonly Point[] CaveNeighbors = [new(-1, 0), new(1, 0), new(0, -1), new(0, 1)];
        internal ushort _caveCrackedBrick;
        internal bool _caveIceSolid, _caveTempleSolid, _caveHiveSolid, _caveWoodSolid;

        internal bool IsCaveFrameSupport(ushort type) => SolidGenerationMaterial(type) && !NonSolidAtCaveStage(type);

        internal bool NonSolidAtCaveStage(ushort type) => (_caveCrackedBrick != 0 && type == _caveCrackedBrick) || type is 190 or 192 || type == 162 && !_caveIceSolid || type == 225 && !_caveHiveSolid || type == 226 && !_caveTempleSolid || type == 232 && !_caveWoodSolid;

        internal bool CaveSolid(int x, int y)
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

        internal int CountCave(int x, int y, bool jungle = false, bool lavaOk = false)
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
    }
}
