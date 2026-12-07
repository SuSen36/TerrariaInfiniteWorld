using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;
namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal (int X,int Y) LateLog = (-1,-1);
        private void GenerateFallenLog(double rockLow)
        {

                int num = _settings.Width / 2100;
                num = ((!_settings.Remix) ? (num + _random.Next(-1, 2)) : (num + _random.Next(0, 2)));
                for (int i = 0; i < num; i++)
                {
                    int num2 = BeachDistance + 20;
                    int num3 = 50000;
                    int num4 = 5000;
                    while (num3 > 0)
                    {
                        num3--;
                        int num5 = _random.Next(num2, _settings.Width - num2);
                        int j = _random.Next(10, (int)_region._worldSurface);
                        if (_settings.Remix)
                        {
                            j = _random.Next((int)rockLow, _settings.Height - 350);
                        }
                        bool flag = false;
                        if (num3 < num4)
                        {
                            flag = true;
                        }
                        if (num3 > num4 / 2)
                        {
                            while ((double)num5 > (double)_settings.Width * 0.4 && (double)num5 < (double)_settings.Width * 0.6)
                            {
                                num5 = _random.Next(num2, _settings.Width - num2);
                            }
                        }
                        if (!Cell(num5, j).HasTile && Cell(num5, j).WallType == 0)
                        {
                            bool flag2 = true;
                            if (_settings.Remix)
                            {
                                for (; !Cell(num5, j).HasTile && Cell(num5, j).WallType == 0 && j <= _settings.Height - 350; j++)
                                {
                                }
                            }
                            else
                            {
                                for (; !Cell(num5, j).HasTile && Cell(num5, j).WallType == 0 && (double)j <= _region._worldSurface; j++)
                                {
                                }
                            }
                            if ((double)j > _region._worldSurface - 10.0 && !_settings.Remix)
                            {
                                flag2 = false;
                            }
                            else if (!flag)
                            {
                                int num6 = 50;
                                for (int k = num5 - num6; k < num5 + num6; k++)
                                {
                                    if (k > 10 && k < _settings.Width - 10)
                                    {
                                        for (int l = j - num6; l < j + num6; l++)
                                        {
                                            if (l > 10 && l < _settings.Height - 10)
                                            {
                                                int type = Cell(k, l).TileType;
                                                switch (type)
                                                {
                                                case 189:
                                                    flag2 = false;
                                                    break;
                                                case 53:
                                                    flag2 = false;
                                                    break;
                                                default:
                                                    if (type is 41 or 43 or 44)
                                                    {
                                                        flag2 = false;
                                                    }
                                                    else if (_lateInput.CrimsonTiles[type])
                                                    {
                                                        flag2 = false;
                                                    }
                                                    else if (_lateInput.CorruptTiles[type])
                                                    {
                                                        flag2 = false;
                                                    }
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                }
                                if (flag2)
                                {
                                    int num7 = 10;
                                    int num8 = 10;
                                    for (int m = num5 - num7; m < num5 + num7; m++)
                                    {
                                        for (int n = j - num8; n < j - 1; n++)
                                        {
                                            if (Cell(m, n).HasTile && LateSolid(Cell(m, n).TileType))
                                            {
                                                flag2 = false;
                                            }
                                            if (Cell(m, n).WallType != 0)
                                            {
                                                flag2 = false;
                                            }
                                        }
                                    }
                                }
                            }
                            if (flag2 && (Cell(num5, j - 1).LiquidAmount == 0 || num3 < num4 / 5) && (Cell(num5, j).TileType == 2 || (_settings.NotTheBees && Cell(num5, j).TileType == 60)) && (Cell(num5 - 1, j).TileType == 2 || (_settings.NotTheBees && Cell(num5 - 1, j).TileType == 60)) && (Cell(num5 + 1, j).TileType == 2 || (_settings.NotTheBees && Cell(num5 + 1, j).TileType == 60)))
                            {
                                j--;
                                PlaceLateObject(num5,j,488);
                                if (Cell(num5, j).HasTile && Cell(num5, j).TileType == 488)
                                {
                                    if (_random.Next(2) == 0)
                                    {
                                        LateLog.X = num5;
                                        LateLog.Y = j;
                                    }
                                    num3 = -1;
                                }
                            }
                        }
                    }
                }
        }
    }
}
