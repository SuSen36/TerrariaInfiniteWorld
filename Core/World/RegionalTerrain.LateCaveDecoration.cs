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
        internal bool FrameCaveGems { get; private set; }

        private void GenerateSpiderCaves(ushort crackedBrick)
        {
            LateCaveFraming = true;
            _caveCrackedBrick = crackedBrick;
            _caveWoodSolid = true;
            _caveLimit = 3500;
            int num = _settings.Width / 2;
            int num2 = (int)((double)_settings.Width * 0.005);
            if (_settings.Good)
            {
                num2 *= 3;
            }
            if (_settings.NotTheBees)
            {
                _caveHiveSolid = true;
            }
            int wordsPerRow = (_settings.Width + 63) / 64;
            ulong[][] visited = new ulong[_settings.Height][];
            int[] usedWords = new int[_caveLimit];
            for (int i = 0; i < num2; i++)
            {
                int num3 = 0;
                int x = _random.Next(200, _settings.Width - 200);
                int y = _random.Next((int)(_region._worldSurface + _region._rockLayer) / 2, _settings.Height - 230);
                if (_settings.Remix)
                {
                    y = _random.Next((int)_region._worldSurface, (int)_region._rockLayer);
                }
                int num4 = CountSpiderCave(x, y);
                while ((num4 >= 3500 || num4 < 500) && num3 < num)
                {
                    num3++;
                    x = _random.Next(200, _settings.Width - 200);
                    y = _random.Next((int)_region._rockLayer + 30, _settings.Height - 230);
                    if (_settings.Remix)
                    {
                        y = _random.Next((int)_region._worldSurface, (int)_region._rockLayer);
                    }
                    num4 = CountSpiderCave(x, y);
                    if (_caveShroom > 1)
                    {
                        num4 = 0;
                    }
                }
                if (num3 < num)
                {
                    SpreadSpiderCave(x, y);
                }
            }
            if (_settings.NotTheBees)
            {
                _caveHiveSolid = false;
            }
            _caveIceSolid = true;

            int CountSpiderCave(int x, int y)
            {
                _caveCount = _caveRock = _caveIce = _caveSand = _caveLava = _caveShroom = 0;
                int used = 0;
                _caveFrontier.Clear();
                _caveFrontier.Push(new Point(x, y));
                while (_caveCount < _caveLimit && _caveFrontier.TryPop(out Point point))
                {
                    x = point.X;
                    y = point.Y;
                    if (x <= 1 || x >= _settings.Width - 1 || y <= 1 || y >= _settings.Height - 1)
                    {
                        _caveCount = _caveLimit;
                        break;
                    }
                    int word = x >> 6;
                    ulong bit = 1UL << (x & 63);
                    ulong[] row = visited[y];
                    if (row != null && (row[word] & bit) != 0) continue;
                    ref TileSnapshot tile = ref Cell(x, y);
                    if (tile.WallType != 0 || tile.LiquidKind == LiquidKind.Shimmer && tile.LiquidAmount > 0)
                    {
                        _caveCount = _caveLimit;
                        break;
                    }
                    if (tile.LiquidAmount > 0 && tile.LiquidKind == LiquidKind.Lava) _caveLava++;
                    if (tile.HasTile)
                    {
                        switch (tile.TileType)
                        {
                            case 70: _caveShroom++; break;
                            case 1: _caveRock++; break;
                            case 147 or 161: _caveIce++; break;
                            case 53 or 396 or 397: _caveSand++; break;
                        }
                        if (!tile.Inactive && !tile.HalfBlock && tile.Slope == 0 && IsCaveFrameSupport(tile.TileType)) continue;
                    }
                    // 只标记可通行格。同一块岩壁从不同方向触及时仍逐次计数。
                    row ??= visited[y] = new ulong[wordsPerRow];
                    if (row[word] == 0) usedWords[used++] = y * wordsPerRow + word;
                    row[word] |= bit;
                    _caveCount++;
                    _caveFrontier.Push(new Point(x, y + 1));
                    _caveFrontier.Push(new Point(x, y - 1));
                    _caveFrontier.Push(new Point(x + 1, y));
                    _caveFrontier.Push(new Point(x - 1, y));
                }
                for (int j = 0; j < used; j++)
                {
                    int row = Math.DivRem(usedWords[j], wordsPerRow, out int word);
                    visited[row][word] = 0;
                }
                return _caveCount;
            }
        }

        private void GenerateGemCaves(ushort crackedBrick, double starMultiplier = 1.0)
        {
            LateCaveFraming = true;
            _caveCrackedBrick = crackedBrick;
            FrameCaveGems = true;
            _caveWoodSolid = _caveIceSolid = true;
            if (!_settings.NotTheBees)
            {
                _caveLimit = 300;
                double num = (double)_settings.Width * 0.003;
                if (_settings.Anniversary)
                {
                    num *= 1.5;
                }
                if (starMultiplier != 1.0)
                {
                    num *= starMultiplier;
                }
                for (int i = 0; (double)i < num; i++)
                {
                    int num2 = 0;
                    int x = _random.Next(200, _settings.Width - 200);
                    int y = _random.Next((int)_region._rockLayer + 30, _settings.Height - 230);
                    if (_settings.Remix)
                    {
                        y = _random.Next((int)_region._worldSurface + 30, (int)_region._rockLayer - 30);
                    }
                    int num3 = CountCave(x, y);
                    while ((num3 >= 300 || num3 < 50 || _caveLava > 0 || _caveIce > 0 || _caveRock == 0) && num2 < 1000)
                    {
                        num2++;
                        x = _random.Next(200, _settings.Width - 200);
                        y = _random.Next((int)_region._rockLayer + 30, _settings.Height - 230);
                        if (_settings.Remix)
                        {
                            y = _random.Next((int)_region._worldSurface + 30, (int)_region._rockLayer - 30);
                        }
                        num3 = CountCave(x, y);
                    }
                    if (num2 < 1000)
                    {
                        SpreadGemCave(x, y);
                    }
                }
            }
        }

        private void SpreadSpiderCave(int startX, int startY)
        {
            Queue<Point> queue = new();
            queue.Enqueue(new Point(startX, startY));
            while (queue.TryDequeue(out Point point))
            {
                int x = point.X, y = point.Y;
                if (x < 1 || y < 1 || x >= _settings.Width - 1 || y >= _settings.Height - 1) continue;
                ref TileSnapshot tile = ref Cell(x, y);
                if (tile.WallType != 0) continue;
                bool solid = CaveSolid(x, y);
                if (!solid || tile.HasTile) Cell(x, y, true).WallType = 62;
                if (solid) continue;
                SquareWallFrame(x, y);
                if (!tile.HasTile)
                {
                    tile.LiquidAmount = 0;
                    if (tile.LiquidKind == LiquidKind.Lava) tile.LiquidKind = LiquidKind.Water;
                    if (CaveSolid(x, y + 1) && _random.Next(3) == 0)
                    {
                        if (_random.Next(15) == 0) PlaceSpiderChest(x, y);
                        else
                        {
                            int style = _random.Next(19, 21);
                            // 蜘蛛洞阶段尚未恢复冰等材料的实心标志；通用物件支撑表不含该阶段状态。
                            if (!NonSolidAtCaveStage(Cell(x + 1, y + 1).TileType)) PlaceStructurePot(x, y, 28, style);
                        }
                    }
                    if (!tile.HasTile) PlaceSpiderDecoration(x, y);
                }
                foreach (Point offset in CaveNeighbors) queue.Enqueue(new Point(x + offset.X, y + offset.Y));
            }
        }

        private void PlaceSpiderChest(int x, int y)
        {
            if (PlaceStructureChest(x, y, 939, 15, nearCheck: true))
            {
                // 箱体占去罐子的一部分时，母本 CheckPot 也会拆除箱体外的剩余部件。
                Rectangle chest = new(x - 1, y - 1, 2, 2);
                Rectangle border = Rectangle.Inflate(chest, 1, 1);
                for (int col = border.Left; col < border.Right; col++)
                    for (int row = border.Top; row < border.Bottom; row++)
                    {
                        TileSnapshot part = Cell(col, row);
                        if (!part.HasTile || part.TileType != TileID.Pots) continue;
                        Rectangle pot = new(col - part.FrameX / 18 % 2, row - part.FrameY / 18 % 2, 2, 2);
                        if (pot.IntersectsWith(chest)) ClearChestTile(col, row);
                    }
            }
        }

        private void PlaceSpiderDecoration(int x, int y)
        {
            if (CaveSolid(x, y - 1) && _random.Next(3) == 0)
            {
                if (Cell(x, y).LiquidKind != LiquidKind.Shimmer)
                {
                    _random.Next(2);
                    short frame = (short)(108 + _random.Next(3) * 18);
                    if (!Cell(x, y + 1).HasTile)
                        for (int dy = 0; dy < 2; dy++)
                        {
                            ref TileSnapshot tile = ref Cell(x, y + dy, true);
                            tile.HasTile = true;
                            tile.TileType = 165;
                            tile.FrameX = frame;
                            tile.FrameY = (short)(dy * 18);
                        }
                    if (Cell(x, y).TileType == 165) CheckStoneDecoration(x, y);
                }
            }
            else if (CaveSolid(x, y + 1))
            {
                PlaceLargeSpiderPile(x, y);
                if (_random.Next(3) == 0)
                {
                    if (!Cell(x, y).HasTile)
                    {
                        int pileStyle = 34 + _random.Next(4);
                        if (!NonSolidAtCaveStage(Cell(x + 1, y + 1).TileType)) PlaceStructurePile(x, y, pileStyle, 1, 185);
                    }
                    if (!Cell(x, y).HasTile) PlaceStructurePile(x, y, 48 + _random.Next(6), 0, 185);
                }
            }
        }

        private void PlaceLargeSpiderPile(int x, int y)
        {
            int style = 9 + _random.Next(5);
            if (TileID.Sets.ResetsHalfBrickPlacementAttempt[TileID.LargePiles2])
            {
                ref TileSnapshot anchor = ref Cell(x, y, true);
                anchor.HalfBlock = false;
                anchor.FrameX = anchor.FrameY = 0;
            }
            bool valid = true;
            for (int col = x - 1; col <= x + 1; col++)
            {
                valid &= !Cell(col, y - 1).HasTile && !Cell(col, y).HasTile &&
                    StructureSupport(col, y + 1) && !NonSolidAtCaveStage(Cell(col, y + 1).TileType);
            }
            if (valid)
            {
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y; row++)
                    {
                        ref TileSnapshot part = ref StructureTile(col, row);
                        part.HasTile = true;
                        part.TileType = TileID.LargePiles2;
                        part.FrameX = (short)(style * 54 + (col - x + 1) * 18);
                        part.FrameY = (short)((row - y + 1) * 18);
                    }
            }
            FramePileNeighbors();
            if (Cell(x, y).HasTile)
            {
                if (_settings.StructureRules.BlocksWaterDrawing(TileID.LargePiles2)) SquareWallFrame(x, y);
                FramePileNeighbors();
            }

            void FramePileNeighbors()
            {
                FramingStructureObjects = true;
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++)
                    {
                        TileSnapshot tile = Cell(col, row);
                        if (tile.HasTile && tile.TileType == TileID.AshGrass) FrameHellNeighbor(col, row, 0);
                        else Frame(col, row, col == x && row == y);
                    }
                FramingStructureObjects = false;
            }
        }

        private void SpreadGemCave(int startX, int startY)
        {
            CountCave(startX, startY);
            bool[] gems = new bool[6];
            gems[_random.Next(6)] = true;
            for (int i = 0; i < gems.Length; i++) if (_random.Next(6) == 0) gems[i] = true;
            Queue<Point> queue = new();
            HashSet<Point> visited = new();
            queue.Enqueue(new Point(startX, startY));
            while (queue.TryDequeue(out Point point))
            {
                int x = point.X, y = point.Y;
                if (x < 1 || y < 1 || x >= _settings.Width - 1 || y >= _settings.Height - 1) continue;
                visited.Add(point);
                ref TileSnapshot tile = ref Cell(x, y);
                if (CaveSolid(x, y) || tile.WallType != 0)
                {
                    if (!tile.HasTile) continue;
                    TransformRock(x, y);
                    foreach (Point offset in CaveNeighbors) TransformRock(x + offset.X, y + offset.Y);
                    continue;
                }
                Cell(x, y, true).WallType = (ushort)(48 + ChooseGem());
                if (!tile.HasTile && _random.Next(2) == 0) PlaceExposedGem(point, ChooseGem());
                foreach (Point offset in CaveNeighbors)
                {
                    Point next = new(x + offset.X, y + offset.Y);
                    if (!visited.Contains(next)) queue.Enqueue(next);
                }
            }

            int ChooseGem()
            {
                int gem;
                do { gem = _random.Next(6); } while (!gems[gem]);
                return gem;
            }

            void TransformRock(int x, int y)
            {
                ushort type = Cell(x, y).TileType;
                if (type is 0 or 1 or 40 or 59 or 60 or 70 or 147 or 161)
                {
                    ushort gem = _random.Next(20) != 0 ? (ushort)1 : ChooseGem() switch { 0 => (ushort)67, 1 => (ushort)66, 2 => (ushort)63, 3 => (ushort)65, 4 => (ushort)64, _ => (ushort)68 };
                    if (type != gem) Cell(x, y, true).TileType = gem;
                }
            }
        }

        private void PlaceExposedGem(Point point, int style)
        {
            int x = point.X, y = point.Y;
            ref TileSnapshot tile = ref Cell(x, y, true);
            tile.HalfBlock = false;
            tile.FrameX = tile.FrameY = 0;
            if (CaveSolid(x - 1, y) && Cell(x - 1, y).TileType != 10 || CaveSolid(x + 1, y) && Cell(x + 1, y).TileType != 10 || CaveSolid(x, y - 1) || CaveSolid(x, y + 1))
            {
                tile.HasTile = true;
                tile.TileType = 178;
                tile.FrameX = (short)(style * 18);
                tile.FrameY = (short)(_random.Next(3) * 18);
                FrameStructureNeighbors(x, y);
                FrameStructureNeighbors(x, y);
            }
        }

        internal void FrameExposedGem(int x, int y)
        {
            int variant = _random.Next(3) * 18;
            TileSnapshot below = Cell(x, y + 1), left = Cell(x - 1, y), right = Cell(x + 1, y), above = Cell(x, y - 1);
            int basis = Supports(below) && !below.HalfBlock && below.Slope is not (1 or 2) ? 0 : Supports(left) && left.TileType != 10 && !left.HalfBlock && left.Slope is not (1 or 3) ? 108 : Supports(right) && right.TileType != 10 && !right.HalfBlock && right.Slope is not (2 or 4) ? 162 : Supports(above) && above.Slope is not (3 or 4) ? 54 : -1;
            ref TileSnapshot gem = ref Cell(x, y);
            if (basis >= 0 && (gem.FrameY < basis || gem.FrameY > basis + 36)) Cell(x, y, true).FrameY = (short)(basis + variant);

            bool Supports(TileSnapshot support) => support.HasTile && !support.Inactive && SolidGenerationMaterial(support.TileType) && support.TileType != _caveCrackedBrick && support.TileType is not (190 or 192 or 225 or 226);
        }
    }
}
