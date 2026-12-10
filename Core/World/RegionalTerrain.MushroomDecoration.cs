using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using Point = System.Drawing.Point;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateMushroomsAndJunglePlants()
        {
            for (int i = 0; i < _settings.Width; i++)
            {
                for (int j = 0; j < _settings.Height; j++)
                {
                    if (Cell(i, j).HasTile)
                    {
                        if (j >= (int)_region._worldSurface && Cell(i, j).TileType == 70 && !Cell(i, j - 1).HasTile)
                        {
                            for (int attempt = 0; attempt < 3 && !Cell(i, j - 1).HasTile; attempt++)
                            {
                                if (GrowTree(i, j)) FrameMushroomTreePlatforms(i, j);
                            }
                            if (!Cell(i, j - 1).HasTile) PlaceMushroomOrJunglePlant((i, j - 1), 71);
                        }
                        if (Cell(i, j).TileType == 60 && !Cell(i, j - 1).HasTile)
                        {
                            PlaceMushroomOrJunglePlant((i, j - 1), 61);
                        }
                    }
                }
            }
        }

        private void FrameMushroomTreePlatforms(int x, int ground)
        {
            int firstTrunk = ground;
            while (firstTrunk > 0 && Cell(x, firstTrunk - 1) is { HasTile: true, TileType: TileID.Trees }) firstTrunk--;
            // GrowTree 的 RangeFrame 覆盖树冠两侧和地基下方的平台。
            for (int col = x - 3; col <= x + 3; col++)
                for (int row = firstTrunk - 2; row <= ground + 2; row++)
                {
                    if (!InsideDecorationRegion(col, row, 6)) continue;
                    TileSnapshot tile = Cell(col, row);
                    if (tile.HasTile && _settings.DecorationRules.Platforms[tile.TileType]) FrameHellNeighbor(col, row, 0);
                }
        }

        private void PlaceMushroomOrJunglePlant((int X, int Y) anchor, ushort num)
        {
            (int i, int j) = anchor;
            if (!PreparePlantPlacement(anchor, num)) return;
            ref TileSnapshot tile = ref Cell(i,j,true);
            if (num == 61)
                    {
                        if (j + 1 < _settings.Height && Cell(i, j + 1).HasTile && Cell(i, j + 1).Slope == 0 && !Cell(i, j + 1).HalfBlock && Cell(i, j + 1).TileType == 60)
                        {
                            bool flag = (double)j > _region._rockLayer || _settings.Remix || _settings.Remix;
                            if (_random.Next(16) == 0 && (double)j > _region._worldSurface)
                            {
                                tile.HasTile = true;
                                tile.TileType = 69;
                                FrameDecorationSquare(i, j);
                            }
                            else if (_random.Next(60) == 0 && flag)
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                tile.FrameX = 144;
                            }
                            else if (_random.Next(230) == 0 && flag)
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                tile.FrameX = 162;
                            }
                            else if (_random.Next(15) == 0)
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                if (_random.Next(3) != 0)
                                {
                                    tile.FrameX = (short)(_random.Next(2) * 18 + 108);
                                }
                                else
                                {
                                    tile.FrameX = (short)(_random.Next(13) * 18 + 180);
                                }
                            }
                            else
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                tile.FrameX = (short)(_random.Next(6) * 18);
                            }
                        }
                    }
                    else
                    {
                        if (j + 1 < _settings.Height && Cell(i, j + 1).HasTile && Cell(i, j + 1).Slope == 0 && !Cell(i, j + 1).HalfBlock && Cell(i, j + 1).TileType == 70)
                        {
                            Point val = default(Point);
                            val = new Point(-1, -1);
                            if ((double)j > _region._worldSurface)
                            {
                                val = PlaceCatTail(i, j);
                            }
                            if (InsideDecorationRegion(val.X, val.Y))
                            {
                                {
                                    int num5 = _random.Next(14);
                                    for (int k = 0; k < num5; k++)
                                    {
                                        GrowCatTail(val.X, val.Y);
                                    }
                                    FrameDecorationSquare(val.X, val.Y);
                                }
                            }
                            else
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                tile.FrameX = (short)(_random.Next(5) * 18);
                            }
                        }
                    }
                    if (tile.HasTile) FramePlantPlacementWithPots(i, j);
        }

        private Point PlaceCatTail(int x, int j)
        {
            int num = j;
            Point result = default(Point);
            result = new Point(-1, -1);
            if (x < 50 || x > _settings.Width - 50 || num < 50 || num > _settings.Height - 50)
            {
                return result;
            }
            if ((Cell(x, num).HasTile && Cell(x, num).TileType != 71) || Cell(x, num).LiquidAmount == 0 || Cell(x, num).LiquidKind is not (LiquidKind.None or LiquidKind.Water))
            {
                return result;
            }
            while (Cell(x, num).LiquidAmount > 0 && num > 50)
            {
                num--;
            }
            num++;
            if (Cell(x, num).HasTile || Cell(x, num - 1).HasTile || Cell(x, num).LiquidAmount == 0 || Cell(x, num).LiquidKind is not (LiquidKind.None or LiquidKind.Water))
            {
                return result;
            }
            if (Cell(x, num).WallType != 0 && Cell(x, num).WallType != 80 && Cell(x, num).WallType != 81 && Cell(x, num).WallType != 69 && (Cell(x, num).WallType < 63 || Cell(x, num).WallType > 68))
            {
                return result;
            }
            int num2 = 7;
            int num3 = 0;
            for (int i = x - num2; i <= x + num2; i++)
            {
                for (int k = num - num2; k <= num + num2; k++)
                {
                    if (Cell(i, k).HasTile && Cell(i, k).TileType == 519)
                    {
                        num3++;
                        break;
                    }
                }
            }
            if (num3 > 3)
            {
                return result;
            }
            int l;
            for (l = num; (!Cell(x, l).HasTile || !SolidGenerationMaterial(Cell(x, l).TileType)) && l < _settings.Height - 50; l++)
            {
                if (Cell(x, l).HasTile && Cell(x, l).TileType != 71)
                {
                    return result;
                }
            }
            int num4 = 8 - 1;
            if (l - num > num4)
            {
                return result;
            }
            if (l - num < 2)
            {
                return result;
            }
            int type = Cell(x, l).TileType;
            if (!(Cell(x, l).HasTile && !Cell(x, l).Inactive))
            {
                return result;
            }
            int num5 = -1;
            switch (type)
            {
            case 2:
            case 477:
                num5 = 0;
                break;
            case 53:
                if (x < BeachDistance || x > _settings.Width - BeachDistance)
                {
                    return result;
                }
                num5 = 18;
                break;
            case 199:
            case 234:
            case 662:
                num5 = 54;
                break;
            case 23:
            case 112:
            case 661:
                num5 = 72;
                break;
            case 70:
                num5 = 90;
                break;
            }
            if (num5 < 0)
            {
                return result;
            }
            if (Cell(x, l).Slope is 1 or 2 &&  _random.Next(3) != 0)
            {
                Cell(x, l, true).Slope = 0;
            }
            else if (Cell(x, l).Slope is 1 or 2 || Cell(x, l).HalfBlock)
            {
                return result;
            }
            num = l - 1;
            Cell(x, num, true).HasTile = true;
            Cell(x, num, true).TileType = 519;
            Cell(x, num, true).FrameX = 0;
            Cell(x, num, true).FrameY = (short)num5;
            Cell(x, num, true).HalfBlock = false;
            Cell(x, num, true).Slope = 0;
            CopyAshTreeColor(ref Cell(x, num, true), Cell(x, num + 1));
            FrameDecorationSquare(x, num);
            return new Point(x, num);
        }

        private void GrowCatTail(int x, int j)
        {
            int num = j;
            ref TileSnapshot tile = ref Cell(x, num);
            while (true)
            {
                tile = ref Cell(x, num, true);
                if (tile.LiquidAmount <= 0 || num <= 50)
                {
                    break;
                }
                num--;
            }
            num++;
            int num2 = num;
            while (true)
            {
                tile = ref Cell(x, num2, true);
                if (tile.HasTile)
                {
                    tile = ref Cell(x, num2, true);
                    if (SolidGenerationMaterial(tile.TileType))
                    {
                        tile = ref Cell(x, num2, true);

                        {
                            break;
                        }
                    }
                }
                if (num2 >= _settings.Height - 50)
                {
                    break;
                }
                num2++;
            }
            num = num2 - 1;
            while (true)
            {
                tile = ref Cell(x, num, true);
                if (!tile.HasTile)
                {
                    break;
                }
                tile = ref Cell(x, num, true);
                if (tile.TileType != 519)
                {
                    break;
                }
                num--;
            }
            num++;
            tile = ref Cell(x, num, true);
            if (tile.FrameX == 90)
            {
                tile = ref Cell(x, num - 1, true);
                if (tile.HasTile)
                {
                    tile = ref Cell(x, num - 1, true);
                    if (_settings.DecorationRules.CuttableTiles[tile.TileType])
                    {
                        KillDecorationTile(x, num - 1);
                    }
                }
            }
            tile = ref Cell(x, num - 1, true);
            if (tile.HasTile)
            {
                return;
            }
            tile = ref Cell(x, num, true);
            if (tile.FrameX == 0)
            {
                tile = ref Cell(x, num, true);
                tile.FrameX = 18;
                FrameDecorationSquare(x, num);
            }
            else
            {
                tile = ref Cell(x, num, true);
                if (tile.FrameX == 18)
                {
                    tile = ref Cell(x, num, true);
                    tile.FrameX = (short)(18 * _random.Next(2, 5));
                    tile = ref Cell(x, num - 1, true);
                    tile.HasTile = true;
                    tile = ref Cell(x, num - 1, true);
                    tile.TileType = 519;
                    tile = ref Cell(x, num - 1, true);
                    tile.FrameX = 90;
                    tile = ref Cell(x, num - 1, true);
                    tile.FrameY = Cell(x, num).FrameY;
                    tile = ref Cell(x, num - 1, true);
                    tile.HalfBlock = false;
                    tile = ref Cell(x, num - 1, true);
                    tile.Slope = 0;
                    tile = ref Cell(x, num - 1, true);
                    CopyAshTreeColor(ref tile, Cell(x, num));
                    FrameDecorationSquare(x, num);
                }
                else
                {
                    tile = ref Cell(x, num, true);
                    if (tile.FrameX == 90)
                    {
                        tile = ref Cell(x, num - 1, true);
                        if (tile.LiquidAmount == 0)
                        {
                            tile = ref Cell(x, num - 2, true);
                            if (!tile.HasTile)
                            {
                                tile = ref Cell(x, num, true);
                                if (tile.LiquidAmount <= 0)
                                {
                                    tile = ref Cell(x, num + 1, true);
                                    if (tile.LiquidAmount <= 0)
                                    {
                                        tile = ref Cell(x, num + 2, true);
                                        if (tile.LiquidAmount <= 0)
                                        {
                                            goto IL_0482;
                                        }
                                    }
                                }
                                if (_random.Next(3) == 0)
                                {
                                    tile = ref Cell(x, num, true);
                                    tile.FrameX = 108;
                                    tile = ref Cell(x, num - 1, true);
                                    tile.HasTile = true;
                                    tile = ref Cell(x, num - 1, true);
                                    tile.TileType = 519;
                                    tile = ref Cell(x, num - 1, true);
                                    tile.FrameX = 90;
                                    tile = ref Cell(x, num - 1, true);
                    tile.FrameY = Cell(x, num).FrameY;
                                    tile = ref Cell(x, num - 1, true);
                                    tile.HalfBlock = false;
                                    tile = ref Cell(x, num - 1, true);
                                    tile.Slope = 0;
                                    tile = ref Cell(x, num - 1, true);
                                    CopyAshTreeColor(ref tile, Cell(x, num));
                                    FrameDecorationSquare(x, num);
                                    goto IL_0670;
                                }
                            }
                            goto IL_0482;
                        }
                        tile = ref Cell(x, num, true);
                        tile.FrameX = 108;
                        tile = ref Cell(x, num - 1, true);
                        tile.HasTile = true;
                        tile = ref Cell(x, num - 1, true);
                        tile.TileType = 519;
                        tile = ref Cell(x, num - 1, true);
                        tile.FrameX = 90;
                        tile = ref Cell(x, num - 1, true);
                    tile.FrameY = Cell(x, num).FrameY;
                        tile = ref Cell(x, num - 1, true);
                        tile.HalfBlock = false;
                        tile = ref Cell(x, num - 1, true);
                        tile.Slope = 0;
                        tile = ref Cell(x, num - 1, true);
                        CopyAshTreeColor(ref tile, Cell(x, num));
                        FrameDecorationSquare(x, num);
                    }
                }
            }
            goto IL_0670;
            IL_0670:
            FrameDecorationSquare(x, num - 1, resetFrame: false);
            return;
            IL_0482:
            int num3 = _random.Next(3);
            tile = ref Cell(x, num, true);
            tile.FrameX = (short)(126 + num3 * 18);
            tile = ref Cell(x, num - 1, true);
            tile.HasTile = true;
            tile = ref Cell(x, num - 1, true);
            tile.TileType = 519;
            tile = ref Cell(x, num - 1, true);
            tile.FrameX = (short)(180 + num3 * 18);
            tile = ref Cell(x, num - 1, true);
                    tile.FrameY = Cell(x, num).FrameY;
            tile = ref Cell(x, num - 1, true);
            tile.HalfBlock = false;
            tile = ref Cell(x, num - 1, true);
            tile.Slope = 0;
            tile = ref Cell(x, num - 1, true);
            CopyAshTreeColor(ref tile, Cell(x, num));
            FrameDecorationSquare(x, num);
            goto IL_0670;
        }
    }
}
