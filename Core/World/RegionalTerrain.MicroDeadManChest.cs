using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal bool MicroCaveCountChanged { get; private set; }

    private sealed partial class BatchField
    {
        private sealed record DartTrapPlacementAttempt(Point position, int directionX, int x, int y, int xPush);
        private sealed record BoulderPlacementAttempt(Point position, int yPush, int requiredHeight, int bestType);
        private sealed record WirePlacementAttempt(Point position, int dirX, int dirY, int steps);
        private sealed record ExplosivePlacementAttempt(Point position);
        private List<DartTrapPlacementAttempt> _dartTrapPlacementSpots = null!;
        private List<WirePlacementAttempt> _wirePlacementSpots = null!;
        private List<BoulderPlacementAttempt> _boulderPlacementSpots = null!;
        private List<ExplosivePlacementAttempt> _explosivePlacementAttempt = null!;
        private Dictionary<Point, byte[][]> _microChestItems = null!;

        private List<Point> FindMicroChestCandidates()
        {
            _dartTrapPlacementSpots = new();
            _wirePlacementSpots = new();
            _boulderPlacementSpots = new();
            _explosivePlacementAttempt = new();
            _microChestItems = new();
            List<Point> candidates = new();
            int slots = 0;
            foreach (BatchField? prior in _region._batch)
            {
                if (prior == null) break;
                foreach ((int x, int y, byte[][] items) in prior.StructureChestOrder)
                {
                    if (slots == 8000) break;
                    slots++;
                    Point anchor = new(x, y);
                    _microChestItems[anchor] = items;
                    if (!IsGoodMicroChest(anchor)) continue;
                    ClearMicroChestCaches();
                    FindBoulderTrapSpots(new Point(x, y + 1));
                    FindDartTrapSpots(new Point(x, y + 1));
                    if (AreThereEnoughTraps() && CanPlaceMicro(new Rectangle(x, y, 1, 1), 10, true)) candidates.Add(anchor);
                }
            }
            return candidates;
        }

        private bool IsGoodMicroChest(Point p)
        {
            if (p.X < 50 || p.Y < 50 || p.X >= _settings.Width - 50 || p.Y >= _settings.Height - 50 || OceanDepths(p.X, p.Y)) return false;
            TileSnapshot chest = Cell(p.X, p.Y);
            if (chest.TileType != 21 || chest.FrameX / 36 != 1 || !_lateInput.Clearable[Cell(p.X, p.Y + 2).TileType]) return false;
            for (int x = p.X - 20; x <= p.X + 20; x++)
                for (int y = p.Y - 20; y <= p.Y + 20; y++)
                {
                    TileSnapshot tile = Cell(x, y);
                    if (tile.WireRed || tile.WireBlue || tile.WireGreen || tile.WireYellow) return false;
                }
            int limit = _region.GrassWallCount?.Limit ?? DirtCountLimit;
            _caveCount = _caveRock = _caveIce = _caveSand = _caveLava = _caveShroom = 0;
            _countedCave.Clear();
            _caveFrontier.Clear();
            _caveFrontier.Push(p);
            while (_caveCount < limit && _caveFrontier.TryPop(out Point current))
            {
                int x = current.X, y = current.Y;
                if (_countedCave.Contains(current)) continue;
                if (x <= 1 || y <= 1 || x >= _settings.Width - 1 || y >= _settings.Height - 1) { _caveCount = limit; break; }
                TileSnapshot tile = Cell(x, y);
                if (tile.WallType != 0 || tile.LiquidType == LiquidID.Shimmer && tile.LiquidAmount > 0) { _caveCount = limit; break; }
                if (tile.LiquidType == LiquidID.Lava && tile.LiquidAmount > 0) _caveLava++;
                if (tile.HasTile)
                {
                    if (tile.TileType == 70) _caveShroom++;
                    if (tile.TileType == 1) _caveRock++;
                    if (tile.TileType is 147 or 161) _caveIce++;
                    if (tile.TileType is 53 or 396 or 397) _caveSand++;
                }
                if (MicroSolidTile(x, y)) continue;
                _countedCave.Add(current);
                _caveCount++;
                _caveFrontier.Push(new Point(x, y + 1)); _caveFrontier.Push(new Point(x, y - 1));
                _caveFrontier.Push(new Point(x + 1, y)); _caveFrontier.Push(new Point(x - 1, y));
            }
            _region.MicroCaveCountChanged = true;
            _region.CaveCounts = (_caveCount, limit, _caveRock, _caveIce, _caveSand, _caveLava, _caveShroom);
            return _caveCount >= 40;
        }

        private void TurnGoldChestIntoDeadMansChest(Point position)
        {
            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                {
                    ref TileSnapshot tile = ref Cell(position.X + dx, position.Y + dy, true);
                    tile.TileType = 467;
                    tile.FrameX = (short)(144 + dx * 18);
                    tile.FrameY = (short)(dy * 18);
                }
            if (_random.Next(3) == 0 && _microChestItems.TryGetValue(position, out byte[][]? original))
            {
                byte[][] items = (byte[][])original.Clone();
                for (int slot = items.Length - 2; slot > 0; slot--)
                    if (original[slot].Length != 0) items[slot + 1] = original[slot];
                IRegionalChestInventory addition = _settings.StructureRules.CreateChestInventory(_random);
                addition[1] = new RegionalChestItem(5007);
                items[1] = addition.CaptureItems()[1];
                ChunkCoord owner = _geometry.GetChunkCoord(position.X, position.Y);
                if (!StructureChests.TryGetValue(owner, out List<(int X, int Y, byte[][] Items)>? chests)) StructureChests.Add(owner, chests = new());
                chests.Add((position.X, position.Y, items));
                MicroUpdatedChests.Add(position);
            }
        }

        private bool PlaceDeadManChest(Point origin)
        {
            if (!IsGoodMicroChest(origin))
            {
                return false;
            }
            ClearMicroChestCaches();
            Point position = default(Point);
            position = new Point(origin.X, origin.Y + 1);
            FindBoulderTrapSpots(position);
            FindDartTrapSpots(position);
            FindExplosiveTrapSpots(position);
            if (!AreThereEnoughTraps())
            {
                return false;
            }
            TurnGoldChestIntoDeadMansChest(origin);
            foreach (DartTrapPlacementAttempt dartTrapPlacementSpot in _dartTrapPlacementSpots)
            {
                ActuallyPlaceDartTrap(dartTrapPlacementSpot.position, dartTrapPlacementSpot.directionX, dartTrapPlacementSpot.x, dartTrapPlacementSpot.y, dartTrapPlacementSpot.xPush);
            }
            foreach (WirePlacementAttempt wirePlacementSpot in _wirePlacementSpots)
            {
                PlaceWireLine(wirePlacementSpot.position, wirePlacementSpot.dirX, wirePlacementSpot.dirY, wirePlacementSpot.steps);
            }
            foreach (BoulderPlacementAttempt boulderPlacementSpot in _boulderPlacementSpots)
            {
                ActuallyPlaceBoulderTrap(boulderPlacementSpot.position, boulderPlacementSpot.yPush, boulderPlacementSpot.requiredHeight, boulderPlacementSpot.bestType);
            }
            foreach (ExplosivePlacementAttempt item in _explosivePlacementAttempt)
            {
                ActuallyPlaceExplosive(item.position);
            }
            PlaceWiresForExplosives(origin);
            return true;
        }

        private void PlaceWiresForExplosives(Point origin)
        {
            if (_explosivePlacementAttempt.Count <= 0)
            {
                return;
            }
            PlaceWireLine(origin, 0, 1, _explosivePlacementAttempt[0].position.Y - origin.Y);
            int num = _explosivePlacementAttempt[0].position.X;
            int num2 = _explosivePlacementAttempt[0].position.X;
            int y = _explosivePlacementAttempt[0].position.Y;
            for (int i = 1; i < _explosivePlacementAttempt.Count; i++)
            {
                int x = _explosivePlacementAttempt[i].position.X;
                if (num > x)
                {
                    num = x;
                }
                if (num2 < x)
                {
                    num2 = x;
                }
            }
            PlaceWireLine(new Point(num, y), 1, 0, num2 - num);
        }

        private bool AreThereEnoughTraps()
        {
            if (_boulderPlacementSpots.Count >= 1 || _explosivePlacementAttempt.Count >= 1)
            {
                return _dartTrapPlacementSpots.Count >= 1;
            }
            return false;
        }

        private void ClearMicroChestCaches()
        {
            _dartTrapPlacementSpots.Clear();
            _wirePlacementSpots.Clear();
            _boulderPlacementSpots.Clear();
            _explosivePlacementAttempt.Clear();
        }

        private void FindBoulderTrapSpots(Point position)
        {
            int x = position.X;
            int num = _random.Next(_settings.MicroBiomes.NumberOfBoulderTraps.Minimum, _settings.MicroBiomes.NumberOfBoulderTraps.Maximum + 1);
            int num2 = _random.Next(_settings.MicroBiomes.NumberOfStepsBetweenBoulderTraps.Minimum, _settings.MicroBiomes.NumberOfStepsBetweenBoulderTraps.Maximum + 1);
            x -= num / 2 * num2;
            int num3 = position.Y - 6;
            for (int i = 0; i <= num; i++)
            {
                FindBoulderTrapSpot(new Point(x, num3));
                x += num2;
            }
            if (_boulderPlacementSpots.Count <= 0)
            {
                return;
            }
            int num4 = _boulderPlacementSpots[0].position.X;
            int num5 = _boulderPlacementSpots[0].position.X;
            for (int j = 1; j < _boulderPlacementSpots.Count; j++)
            {
                int x2 = _boulderPlacementSpots[j].position.X;
                if (num4 > x2)
                {
                    num4 = x2;
                }
                if (num5 < x2)
                {
                    num5 = x2;
                }
            }
            if (num4 > position.X)
            {
                num4 = position.X;
            }
            if (num5 < position.X)
            {
                num5 = position.X;
            }
            _wirePlacementSpots.Add(new WirePlacementAttempt(new Point(num4, num3 - 1), 1, 0, num5 - num4));
            _wirePlacementSpots.Add(new WirePlacementAttempt(position, 0, -1, 7));
        }

        private void FindBoulderTrapSpot(Point position)
        {
            int x = position.X;
            int y = position.Y;
            for (int i = 0; i < 50; i++)
            {
                if (Cell(x, y - i).HasTile)
                {
                    PlaceBoulderTrapSpot(new Point(x, y - i), i);
                    break;
                }
            }
        }

        private void PlaceBoulderTrapSpot(Point position, int yPush)
        {
            int[] array = new int[_lateSolid.Length];
            for (int i = position.X; i < position.X + 2; i++)
            {
                for (int j = position.Y - 4; j <= position.Y; j++)
                {
                    TileSnapshot tile = Cell(i, j);
                    if (tile.HasTile && !_settings.StructureRules.IsFrameImportant(tile.TileType) && _lateSolid[tile.TileType])
                    {
                        array[tile.TileType]++;
                    }
                    if ((tile.HasTile && !_lateInput.Clearable[tile.TileType]) || (tile.HasTile && _microTiles.ContainerTiles[tile.TileType]))
                    {
                        return;
                    }
                }
            }
            for (int k = position.X - 1; k < position.X + 2 + 1; k++)
            {
                for (int l = position.Y - 4 - 1; l <= position.Y - 4 + 2; l++)
                {
                    TileSnapshot tile2 = Cell(k, l);
                    if (!tile2.HasTile || _microTiles.ContainerTiles[tile2.TileType])
                    {
                        return;
                    }
                }
            }
            int num = 2;
            int num2 = position.X - num;
            int num3 = position.Y - 4 - num;
            int num4 = position.X + num + 1;
            int num5 = position.Y - 4 + num + 1;
            for (int m = num2; m <= num4; m++)
            {
                for (int n = num3; n <= num5; n++)
                {
                    TileSnapshot tile3 = Cell(m, n);
                    if (tile3.HasTile && _microTiles.ContainerTiles[tile3.TileType])
                    {
                        return;
                    }
                }
            }
            int num6 = -1;
            for (int num7 = 0; num7 < array.Length; num7++)
            {
                if (num6 == -1 || array[num6] < array[num7])
                {
                    num6 = num7;
                }
            }
            _boulderPlacementSpots.Add(new BoulderPlacementAttempt(position, yPush - 1, 4, num6));
        }

        private void FindDartTrapSpots(Point position)
        {
            int num = _random.Next(_settings.MicroBiomes.NumberOfDartTraps.Minimum, _settings.MicroBiomes.NumberOfDartTraps.Maximum + 1);
            int num2 = ((_random.Next(2) != 0) ? 1 : (-1));
            int steps = -1;
            for (int i = 0; i < num; i++)
            {
                bool num3 = FindDartTrapSpotSingle(position, num2);
                num2 *= -1;
                position.Y--;
                if (num3)
                {
                    steps = i;
                }
            }
            _wirePlacementSpots.Add(new WirePlacementAttempt(new Point(position.X, position.Y + num), 0, -1, steps));
        }

        private bool FindDartTrapSpotSingle(Point position, int directionX)
        {
            int x = position.X;
            int y = position.Y;
            for (int i = 0; i < 20; i++)
            {
                TileSnapshot t = Cell(x + i * directionX, y);
                if ((!t.HasTile || !_microTiles.ContainerTiles[t.TileType]) && t.HasTile && _lateSolid[t.TileType])
                {
                    if (i >= 5 && !t.Actuator && !_settings.StructureRules.IsFrameImportant(t.TileType) && _lateInput.Clearable[t.TileType])
                    {
                        _dartTrapPlacementSpots.Add(new DartTrapPlacementAttempt(position, directionX, x, y, i));
                        return true;
                    }
                    return false;
                }
            }
            return false;
        }

        private void FindExplosiveTrapSpots(Point position)
        {
            int x = position.X;
            int num = position.Y + 3;
            List<int> list = new List<int>();
            if (IsGoodSpotsForExplosive(x, num))
            {
                list.Add(x);
            }
            x++;
            if (IsGoodSpotsForExplosive(x, num))
            {
                list.Add(x);
            }
            int num2 = -1;
            if (list.Count > 0)
            {
                num2 = list[_random.Next(list.Count)];
            }
            list.Clear();
            x += _random.Next(2, 6);
            int num3 = 4;
            for (int i = x; i < x + num3; i++)
            {
                if (IsGoodSpotsForExplosive(i, num))
                {
                    list.Add(i);
                }
            }
            int num4 = -1;
            if (list.Count > 0)
            {
                num4 = list[_random.Next(list.Count)];
            }
            x = position.X - num3 - _random.Next(2, 6);
            for (int j = x; j < x + num3; j++)
            {
                if (IsGoodSpotsForExplosive(j, num))
                {
                    list.Add(j);
                }
            }
            int num5 = -1;
            if (list.Count > 0)
            {
                num5 = list[_random.Next(list.Count)];
            }
            if (num5 != -1)
            {
                _explosivePlacementAttempt.Add(new ExplosivePlacementAttempt(new Point(num5, num)));
            }
            if (num2 != -1)
            {
                _explosivePlacementAttempt.Add(new ExplosivePlacementAttempt(new Point(num2, num)));
            }
            if (num4 != -1)
            {
                _explosivePlacementAttempt.Add(new ExplosivePlacementAttempt(new Point(num4, num)));
            }
        }

        private bool IsGoodSpotsForExplosive(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            if (tile.HasTile && _microTiles.ContainerTiles[tile.TileType])
            {
                return false;
            }
            if (tile.HasTile && _lateSolid[tile.TileType] && !_settings.StructureRules.IsFrameImportant(tile.TileType) && !_settings.StructureRules.IsSolidTop(tile.TileType))
            {
                return true;
            }
            return false;
        }

        private void ActuallyPlaceDartTrap(Point position, int directionX, int x, int y, int xPush)
        {
            ref TileSnapshot t = ref Cell(x + xPush * directionX, y, true);
            t.TileType = 137;
            t.FrameY = 0;
            if (directionX == -1)
            {
                t.FrameX = 18;
            }
            else
            {
                t.FrameX = 0;
            }
            t.Slope = 0;
            t.HalfBlock = false;
            SmoothFrame(x, y, true);
            PlaceWireLine(position, directionX, 0, xPush);
        }

        private void PlaceWireLine(Point start, int offsetX, int offsetY, int steps)
        {
            for (int i = 0; i <= steps; i++)
            {
                Cell(start.X + offsetX * i, start.Y + offsetY * i, true).WireRed = true;
            }
        }

        private void ActuallyPlaceBoulderTrap(Point position, int yPush, int requiredHeight, int bestType)
        {
            for (int i = position.X; i < position.X + 2; i++)
            {
                for (int j = position.Y - requiredHeight; j <= position.Y + 2; j++)
                {
                    ref TileSnapshot tile = ref Cell(i, j, true);
                    if (j < position.Y - requiredHeight + 2)
                    {
                        ClearTrapTile(i, j);
                    }
                    else if (j <= position.Y)
                    {
                        if (!tile.HasTile)
                        {
                            tile.HasTile = true;
                            tile.TileType = (ushort)bestType;
                        }
                        tile.Slope = 0;
                        tile.HalfBlock = false;
                        tile.Actuator = true;
                        tile.WireRed = true;
                        SmoothFrame(i, j, true);
                    }
                    else
                    {
                        ClearTrapTile(i, j);
                    }
                }
            }
            int num = position.X + 1;
            int num2 = position.Y - requiredHeight + 1;
            int num3 = 3;
            int num4 = num - num3;
            int num5 = num2 - num3;
            int num6 = num + num3 - 1;
            int num7 = num2 + num3 - 1;
            for (int k = num4; k <= num6; k++)
            {
                for (int l = num5; l <= num7; l++)
                {
                    if (Cell(k, l).TileType != 138)
                    {
                        Cell(k, l, true).TileType = 1;
                    }
                }
            }
            PlaceMicroObject(num, num2, 138);
            PlaceWireLine(position, 0, 1, yPush);
        }

        private void ActuallyPlaceExplosive(Point position)
        {
            ref TileSnapshot tile = ref Cell(position.X, position.Y, true);
            tile.TileType = 141;
            tile.FrameX = (tile.FrameY = 0);
            tile.Slope = 0;
            tile.HalfBlock = false;
            SmoothFrame(position.X, position.Y, true);
            if (tile.HasTile && !CoastalSupport(position.X, position.Y + 1))
                KillPileNeighbor(position.X, position.Y);
        }
    }
}
