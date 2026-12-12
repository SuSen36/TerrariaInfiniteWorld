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
        private readonly int[] _mossPalette = new int[3];
        private static readonly ushort[] NeonMossTypes = [539, 536, 534, 625];
        private ushort _mossTile, _mossWall, _neonMoss;
        private SortedSet<(int X, int Y)>? _mossCandidates;
        private (int X, int Y) _mossCursor;

        private IEnumerable<(int X, int Y)> PreviousMossCells()
        {
            HashSet<(int X, int Y)> locations = new();
            IReadOnlyList<bool> moss = _settings.DecorationRules.Moss;
            foreach (BatchField? field in _region._batch)
            {
                if (field == null) break;
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in field.OrderedChanges)
                    foreach ((int index, TileSnapshot tile) in edits)
                    {
                        if (!tile.HasTile || !moss[tile.TileType]) continue;
                        int x = checked((int)_geometry.GetChunkStartX(owner)) + index / _geometry.Height;
                        int y = _geometry.GetChunkStartY(owner) + index % _geometry.Height;
                        locations.Add((x, y));
                    }
            }
            foreach ((int x, int y) in locations)
                if (Cell(x, y).HasTile && moss[Cell(x, y).TileType]) yield return (x, y);
        }

        private void GenerateMoss(Point shimmer, IEnumerable<(int X, int Y)> previousMoss, ushort crackedBrick)
        {
            SortedSet<(int X, int Y)> candidates = new(previousMoss);
            _caveCrackedBrick = crackedBrick;
            _caveIceSolid = _caveWoodSolid = true;
            _mossCursor = (-1, -1);
            _mossCandidates = candidates;
            if (!_settings.NotTheBees || _settings.Remix)
            {
                RollMossPalette();
                int num = _settings.Width / 2100;
                if (_settings.Remix)
                {
                    num = (int)((double)num * 1.5);
                }
                else if (_settings.Anniversary)
                {
                    num *= 2;
                }
                int num2 = 0;
                int num3 = 0;
                while (num3 < num)
                {
                    int num4 = _random.Next(100, _settings.Width - 100);
                    if (_settings.Remix)
                    {
                        num4 = _random.Next((int)((double)_settings.Width * 0.3), (int)((double)_settings.Width * 0.7));
                    }
                    else if (_settings.Anniversary)
                    {
                        if (_random.Next(2) == 0)
                        {
                            RollMossPalette(justNeon: true);
                        }
                    }
                    else if (_settings.Good)
                    {
                        while ((double)num4 > (double)_settings.Width * 0.42 && (double)num4 < (double)_settings.Width * 0.48)
                        {
                            num4 = _random.Next(100, _settings.Width - 100);
                        }
                    }
                    else if (!_settings.Drunk)
                    {
                        while ((double)num4 > (double)_settings.Width * 0.38 && (double)num4 < (double)_settings.Width * 0.62)
                        {
                            num4 = _random.Next(100, _settings.Width - 100);
                        }
                    }
                    int num5 = ((!_settings.Remix) ? _random.Next((int)_region._rockLayer + 40, _region._holeLavaLine - 40) : _random.Next((int)_region._worldSurface + 50, (int)_region._rockLayer - 50));
                    bool flag = false;
                    int num6 = 50;
                    for (int i = num4 - num6; i <= num4 + num6; i++)
                    {
                        for (int j = num5 - num6; j <= num5 + num6; j++)
                        {
                            if (Cell(i, j).HasTile)
                            {
                                int type = Cell(i, j).TileType;
                                if (_settings.Remix)
                                {
                                    if (type == 60 || type == 161 || type == 147 || (type is 41 or 43 or 44) || type == 25 || type == 203)
                                    {
                                        flag = true;
                                        i = num4 + num6 + 1;
                                        break;
                                    }
                                }
                                else if (type == 70 || type == 60 || type == 367 || type == 368 || type == 161 || type == 147 || type == 396 || type == 397 || (type is 41 or 43 or 44))
                                {
                                    flag = true;
                                    i = num4 + num6 + 1;
                                    break;
                                }
                            }
                        }
                    }
                    if (flag)
                    {
                        num2++;
                        if (num2 > _settings.Width)
                        {
                            num3++;
                        }
                    }
                    else
                    {
                        num2 = 0;
                        num3++;
                        int maxY = _region._holeLavaLine;
                        if (_settings.Remix)
                        {
                            maxY = (int)_region._rockLayer + 50;
                        }
                        GenerateNeonMoss(num4, num5, maxY);
                    }
                }
                _caveLimit = 2500;
                for (int k = 0; k < (int)((double)_settings.Width * 0.01); k++)
                {
                    int num7 = 0;
                    int num8 = _random.Next(200, _settings.Width - 200);
                    int num9 = _random.Next((int)(_region._worldSurface + _region._rockLayer) / 2, _region._holeWaterLine);
                    if (_settings.Remix)
                    {
                        num9 = _random.Next((int)_region._worldSurface, (int)_region._rockLayer);
                    }
                    if (!(NearShimmer(num8, num9)))
                    {
                        int num10 = CountCave(num8, num9);
                        while ((num10 >= 2500 || num10 < 10 || _caveLava > 0 || _caveIce > 0 || _caveRock == 0 || _caveShroom > 0) && num7 < 1000)
                        {
                            num7++;
                            num8 = _random.Next(200, _settings.Width - 200);
                            num9 = _random.Next((int)_region._rockLayer + 30, _settings.Height - 230);
                            num10 = CountCave(num8, num9);
                        }
                        if (num7 < 1000)
                        {
                            SelectMoss(num8, num9);
                            SpreadCaveMoss(num8, num9);
                        }
                    }
                }
                for (int l = 0; l < _settings.Width; l++)
                {
                    int num11 = _random.Next(50, _settings.Width - 50);
                    int num12 = ((!_settings.Remix) ? _random.Next((int)(_region._worldSurface + _region._rockLayer) / 2, _region._holeLavaLine) : _random.Next((int)_region._worldSurface, _settings.Height - 300));
                    if (!(NearShimmer(num11, num12)) && Cell(num11, num12).TileType == 1)
                    {
                        SelectMoss(num11, num12);
                        SetCandidate(num11, num12, _mossTile);
                    }
                }
                double num13 = (double)_settings.Width * 0.05;
                while (num13 > 0.0)
                {
                    int num14 = _random.Next(50, _settings.Width - 50);
                    int num15 = ((!_settings.Remix) ? _random.Next((int)(_region._worldSurface + _region._rockLayer) / 2, _region._holeLavaLine) : _random.Next((int)_region._worldSurface, _settings.Height - 300));
                    if (!(NearShimmer(num14, num15)) && Cell(num14, num15).TileType == 1 && (!Cell(num14 - 1, num15).HasTile || !Cell(num14 + 1, num15).HasTile || !Cell(num14, num15 - 1).HasTile || !Cell(num14, num15 + 1).HasTile))
                    {
                        SelectMoss(num14, num15);
                        SetCandidate(num14, num15, _mossTile);
                        num13 -= 1.0;
                    }
                }
                num13 = (double)_settings.Width * 0.065;
                if (_settings.Remix)
                {
                    num13 *= 2.0;
                }
                while (num13 > 0.0)
                {
                    int num16 = _random.Next(50, _settings.Width - 50);
                    int num17 = ((!_settings.Remix) ? _random.Next(_region._holeWaterLine, (_settings.Height - 200)) : _random.Next(_region._holeLavaLine, (int)_region._rockLayer + 50));
                    if (Cell(num16, num17).TileType == 1 && (!Cell(num16 - 1, num17).HasTile || !Cell(num16 + 1, num17).HasTile || !Cell(num16, num17 - 1).HasTile || !Cell(num16, num17 + 1).HasTile))
                    {
                        int num18 = 25;
                        int num19 = 0;
                        for (int m = num16 - num18; m < num16 + num18; m++)
                        {
                            for (int n = num17 - num18; n < num17 + num18; n++)
                            {
                            if (Cell(m, n).LiquidAmount > 0 && Cell(m, n).LiquidType == LiquidID.Lava)
                                {
                                    num19++;
                                }
                            }
                        }
                        if (num19 > 20)
                        {
                            SetCandidate(num16, num17, 381);
                            num13 -= 1.0;
                        }
                        else
                        {
                            num13 -= 0.002;
                        }
                    }
                    num13 -= 0.001;
                }
                while (candidates.Count != 0)
                {
                    (int x, int y) = candidates.Min;
                    candidates.Remove((x, y));
                    TileSnapshot seed = Cell(x, y);
                    if (!seed.HasTile || seed.TileType is not (>= 179 and <= 183 or 381 or 534 or 536 or 539 or 625 or 627)) continue;
                    _mossCursor = (x, y);
                    foreach (Point offset in CaveNeighbors) SpreadGrass(x + offset.X, y + offset.Y, 1, seed.TileType);
                }
                _mossCandidates = null;
            }
            bool NearShimmer(int x, int y) => (double)(x - shimmer.X) * (x - shimmer.X) + (double)(y - shimmer.Y) * (y - shimmer.Y) < 150 * 150;
            void SetCandidate(int x, int y, ushort type)
            {
                Cell(x, y, true).TileType = type;
                if (Cell(x, y).HasTile) candidates.Add((x, y));
            }
        }

        private void RollMossPalette(bool justNeon = false)
        {
            _neonMoss = NeonMossTypes[_random.Next(NeonMossTypes.Length)];
            if (!justNeon)
                for (int slot = 0; slot < _mossPalette.Length; slot++)
                {
                    int color;
                    do { color = _random.Next(5); } while (Array.IndexOf(_mossPalette, color, 0, slot) >= 0);
                    _mossPalette[slot] = color;
                }
        }

        private void SelectMoss(int x, int y)
        {
            int color = _mossPalette[x < _settings.Width * 0.334 ? 0 : x < _settings.Width * 0.667 ? 1 : 2];
            _mossWall = (ushort)(54 + color);
            _mossTile = (ushort)(179 + color);
        }

        private void SpreadCaveMoss(int startX, int startY)
        {
            Queue<Point> queue = new();
            HashSet<Point> visited = new();
            queue.Enqueue(new Point(startX, startY));
            while (queue.TryDequeue(out Point point))
            {
                int x = point.X, y = point.Y;
                if (x < 1 || y < 1 || x >= _settings.Width - 1 || y >= _settings.Height - 1) continue;
                visited.Add(point);
                ref TileSnapshot tile = ref Cell(x, y);
                bool stop = CaveSolid(x, y) || tile.WallType != 0;
                if (tile.WallType == 0 && (!stop || tile.HasTile)) Cell(x, y, true).WallType = _mossWall;
                if (stop && tile.HasTile && tile.TileType == 1)
                {
                    Cell(x, y, true).TileType = _mossTile;
                    _mossCandidates!.Add((x, y));
                }
                if (stop) continue;
                foreach (Point offset in CaveNeighbors)
                {
                    Point neighbor = new(x + offset.X, y + offset.Y);
                    if (!visited.Contains(neighbor)) queue.Enqueue(neighbor);
                }
            }
        }

        private void GenerateNeonMoss(int i, int j, int maxY)
        {
            double centerX = i, centerY = j;
            double speedX = _random.NextDouble() * 4 - 2, speedY = _random.NextDouble() * 4 - 2;
            if (speedX == 0) speedX = 1;
            while (speedX * speedX + speedY * speedY < 16) { speedX *= 1.5; speedY *= 1.5; }
            double num = _random.Next(60, 80);
            double num2 = _random.Next(30, 40);
            double num3 = (double)_settings.Width / 4200.0;
            if (_settings.Good)
            {
                num3 *= 1.5;
            }
            num *= num3;
            num2 *= num3;
            while (num2 > 0.0)
            {
                num *= 0.98;
                num2 -= 1.0;
                int num4 = (int)(centerX - num);
                int num5 = (int)(centerX + num);
                int num6 = (int)(centerY - num);
                int num7 = (int)(centerY + num);
                if (num4 < 1)
                {
                    num4 = 1;
                }
                if (num5 > _settings.Width - 1)
                {
                    num5 = _settings.Width - 1;
                }
                if (num6 < 1)
                {
                    num6 = 1;
                }
                if (num7 > _settings.Height - 1)
                {
                    num7 = _settings.Height - 1;
                }
                if (_settings.Remix)
                {
                    if ((double)num6 < _region._worldSurface)
                    {
                        num6 = (int)_region._worldSurface;
                        if (speedY < 5.0)
                        {
                            speedY = 5.0;
                        }
                    }
                }
                else if ((double)num6 < _region._rockLayer)
                {
                    num6 = (int)_region._rockLayer;
                    if (speedY < 5.0)
                    {
                        speedY = 5.0;
                    }
                }
                if (num7 > maxY)
                {
                    num7 = maxY;
                    if (speedY > -5.0)
                    {
                        speedY = -5.0;
                    }
                }
                double num8 = num * (1.0 + _random.NextDouble() * 0.4 - 0.2);
                for (int k = num4; k < num5; k++)
                {
                    for (int l = num6; l < num7; l++)
                    {
                        double dx = k - centerX, dy = l - centerY;
                        if (dx * dx + dy * dy < num8 * 0.8 * (num8 * 0.8) && Cell(k, l).HasTile && Cell(k, l).TileType == 1 && (!Cell(k - 1, l).HasTile || !Cell(k + 1, l).HasTile || !Cell(k, l - 1).HasTile || !Cell(k, l + 1).HasTile))
                        {
                            SpreadGrass(k - 1, l, 1, _neonMoss);
                        }
                    }
                }
                centerX += speedX;
                centerY += speedY;
                speedX += _random.NextDouble() * 4.0 - 2.0;
                speedY += _random.NextDouble() * 4.0 - 2.0;
                speedY = Math.Clamp(speedY, -10.0, 10.0);
                speedX = Math.Clamp(speedX, -10.0, 10.0);
            }
        }
    }
}
