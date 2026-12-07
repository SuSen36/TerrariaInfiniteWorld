using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;
namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal readonly List<int> OrePatches=new();
        private int _lateCopper, _lateIron;
        private bool LateSolidTile(int x, int y)
        {
            TileSnapshot tile = Cell(x,y);
            return tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0 && LateSolid(tile.TileType) && !_settings.StructureRules.IsPlatform(tile.TileType);
        }
        private void GenerateOrePatches(double low, double surface,int oreCapacity)
        {

                int num = _random.Next(_settings.Width * 5 / 4200, _settings.Width * 10 / 4200);
                for (int i = 0; i < num; i++)
                {
                    int num2 = _settings.Width / 420;
                    while (num2 > 0)
                    {
                        num2--;
                        int num3 = _random.Next(BeachDistance, _settings.Width - BeachDistance);
                        while ((double)num3 >= (double)_settings.Width * 0.48 && (double)num3 <= (double)_settings.Width * 0.52)
                        {
                            num3 = _random.Next(BeachDistance, _settings.Width - BeachDistance);
                        }
                        int y = _random.Next((int)low, (int)surface);
                        bool flag = false;
                        for (int j = 0; j < OrePatches.Count; j++)
                        {
                            if (Math.Abs(num3 - OrePatches[j]) < 200)
                            {
                                flag = true;
                            }
                        }
                        if (!flag && OrePatch(num3, y))
                        {
                            if (OrePatches.Count < oreCapacity - 1)
                            {
                                OrePatches.Add(num3);
                            }
                            break;
                        }
                    }
                }
                num = _random.Next(1, _settings.Width * 7 / 4200);
                for (int k = 0; k < num; k++)
                {
                    int num4 = _settings.Width / 420;
                    while (num4 > 0)
                    {
                        num4--;
                        int num5 = _random.Next(BeachDistance, _settings.Width - BeachDistance);
                        while ((double)num5 >= (double)_settings.Width * 0.47 && (double)num5 <= (double)_settings.Width * 0.53)
                        {
                            num5 = _random.Next(BeachDistance, _settings.Width - BeachDistance);
                        }
                        int y2 = _random.Next((int)low, (int)surface);
                        bool flag2 = false;
                        for (int l = 0; l < OrePatches.Count; l++)
                        {
                            if (Math.Abs(num5 - OrePatches[l]) < 100)
                            {
                                flag2 = true;
                            }
                        }
                        if (!flag2 && StonePatch(num5, y2))
                        {
                            break;
                        }
                    }
                }
        }
        private bool OrePatch(int X, int Y)
        {











            ushort num = (ushort)_lateCopper;
            if (_random.Next(3) == 0)
            {
                num = (ushort)_lateIron;
            }
            int num2 = X;
            int num3 = Y;
            while (!LateSolidTile(num2, num3))
            {
                num3++;
                if ((double)num3 > _region._worldSurface)
                {
                    return false;
                }
            }
            if (!_lateInput.Grass[Cell(num2, num3).TileType] || !_lateInput.Grass[Cell(num2 - 1, num3).TileType] || !_lateInput.Grass[Cell(num2 + 1, num3).TileType])
            {
                return false;
            }
            if (Cell(num2, num3).WallType > 0)
            {
                return false;
            }
            for (int i = num2 - 10; i <= num2 + 10; i++)
            {
                for (int j = num3 + 7; j <= num3 + 30; j++)
                {
                    if (!Cell(i, j).HasTile || (Cell(i, j).TileType is 41 or 43 or 44) || _lateInput.Clouds[Cell(i, j).TileType] || _lateInput.Sand[Cell(i, j).TileType] || Cell(i, j).WallType == 0)
                    {
                        return false;
                    }
                }
            }
            num3 += _random.Next(2);
            Cell(num2, num3, true).TileType = num;
            Cell(num2, num3, true).HasTile = true;
            OreHelper(num2, num3);
            int num4 = num3;
            while (num3 < num4 + _random.Next(8, 13))
            {
                num2 += _random.Next(-1, 2);
                num3 += _random.Next(1, 3);
                if (_random.Next(3) == 0)
                {
                    num3++;
                }
                Cell(num2, num3, true).TileType = num;
                Cell(num2, num3, true).HasTile = true;
                OreHelper(num2, num3);
                if (_random.Next(4) == 0)
                {
                    int num5 = num2 + _random.Next(-2, 3);
                    int num6 = num3 + _random.Next(2);
                    Cell(num5, num6, true).TileType = num;
                    Cell(num5, num6, true).HasTile = true;
                    OreHelper(num5, num6);
                }
            }
            double centerX=num2, centerY=num3;
            double velocityX = _random.NextDouble() * 0.6 - 0.3;
            double velocityY = _random.NextDouble() * 0.5 + 0.5
            ;
            double num7 = _random.Next(5, 9);
            int num8 = _random.Next(9, 14);
            if (_random.Next(3) == 0)
            {
                num7 += (double)_random.Next(2);
            }
            if (_random.Next(3) == 0)
            {
                num8 += _random.Next(2);
            }
            while (num8 > 0)
            {
                num8--;
                for (int k = num2 - (int)num7 * 4; (double)k <= (double)num2 + num7 * 4.0; k++)
                {
                    for (int l = num3 - (int)num7 * 4; (double)l <= (double)num3 + num7 * 4.0; l++)
                    {
                        double num9 = num7 * (0.5 + _random.NextDouble() * 0.5) * 0.1;
                        double num10 = num7 * (0.7 + _random.NextDouble() * 0.6) * 0.3;
                        if (_random.Next(8) == 0)
                        {
                            num10 *= 2.0;
                        }
                        double dx=centerX-k, dy=centerY-l;
                        double distance=Math.Sqrt(dx*dx+dy*dy);
                        if (distance < num9)
                        {
                            Cell(k, l, true).HasTile = false;
                        }
                        else if (distance < num10)
                        {
                            Cell(k, l, true).TileType = num;
                            if (_random.Next(4) == 0)
                            {
                                Cell(k, l, true).HasTile = true;
                            }
                            OreHelper(k, l);
                        }
                    }
                }
                centerX += velocityX;
                centerY += velocityY;
                velocityX += _random.NextDouble() * 0.2 - 0.1;
                velocityY += _random.NextDouble() * 0.2 - 0.1;


            }
            return true;
        }
        private bool StonePatch(int X, int Y)
        {











            int num = Y;
            while (!LateSolidTile(X, num))
            {
                num++;
                if ((double)num > _region._worldSurface)
                {
                    return false;
                }
            }
            if (!_lateInput.Grass[Cell(X, num).TileType] || !_lateInput.Grass[Cell(X - 1, num).TileType] || !_lateInput.Grass[Cell(X + 1, num).TileType])
            {
                return false;
            }
            if (Cell(X, num).WallType > 0)
            {
                return false;
            }
            for (int i = X - 10; i <= X + 10; i++)
            {
                for (int j = num + 7; j <= num + 30; j++)
                {
                    if (!Cell(i, j).HasTile || (Cell(i, j).TileType is 41 or 43 or 44) || _lateInput.Clouds[Cell(i, j).TileType] || _lateInput.Sand[Cell(i, j).TileType] || Cell(i, j).WallType == 0 || Cell(i, j).TileType == 199 || Cell(i, j).TileType == 23)
                    {
                        return false;
                    }
                }
            }
            double centerX=X, centerY=num;
            double velocityX = _random.NextDouble() * 0.6 - 0.3;
            double velocityY = _random.NextDouble() * 0.5 + 0.5
            ;
            double num2 = _random.Next(13, 18);
            int num3 = _random.Next(13, 19);
            if (_random.Next(3) == 0)
            {
                num2 += (double)_random.Next(3);
            }
            if (_random.Next(3) == 0)
            {
                num3 += _random.Next(3);
            }
            while (num3 > 0)
            {
                num3--;
                for (int k = X - (int)num2 * 4; (double)k <= (double)X + num2 * 4.0; k++)
                {
                    for (int l = num - (int)num2 * 4; (double)l <= (double)num + num2 * 4.0; l++)
                    {
                        double num4 = num2 * (0.7 + _random.NextDouble() * 0.6) * 0.3;
                        if (_random.Next(8) == 0)
                        {
                            num4 *= 2.0;
                        }
                        double dx=centerX-k, dy=centerY-l;
                        double distance=Math.Sqrt(dx*dx+dy*dy);
                        if (distance < num4 * 2.0 && !Cell(k, l).HasTile && Cell(k, l + 1).HasTile && Cell(k, l + 1).TileType == 1 && _random.Next(7) == 0 && LateSolidTile(k - 1, l + 1) && LateSolidTile(k + 1, l + 1))
                        {
                            if (_random.Next(3) != 0)
                            {
                                PlaceLateObject(k,l,186, _random.Next(7, 13));
                            }
                            if (_random.Next(3) != 0)
                            {
                                PlaceStructurePile(k, l, _random.Next(6), 1, 185);
                            }
                            PlaceStructurePile(k, l, _random.Next(6), 0, 185);
                        }
                        if (distance < num4)
                        {
                            if (LateSolid(Cell(k, l).TileType))
                            {
                                Cell(k, l, true).TileType = 1;
                            }
                        }
                    }
                }
                centerX += velocityX;
                centerY += velocityY;
                velocityX += _random.NextDouble() * 0.2 - 0.1;
                velocityY += _random.NextDouble() * 0.2 - 0.1;


            }
            return true;
        }
        private void OreHelper(int X, int Y)
        {
            for (int i = X - 1; i <= X + 1; i++)
            {
                for (int j = Y - 1; j <= Y + 1; j++)
                {
                    if (Cell(i, j).TileType == 1 || Cell(i, j).TileType == 40)
                    {
                        Cell(i, j, true).TileType = 0;
                    }
                }
            }
        }
    }
}
