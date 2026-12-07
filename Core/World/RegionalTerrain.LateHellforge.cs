using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void FurnishHellforges()
        {

                for (int i = 0; i < _settings.Width / 200; i++)
                {
                    bool flag = false;
                    int num = 0;
                    while (!flag)
                    {
                        int num2 = _random.Next(1, _settings.Width);
                        int j = _random.Next(_settings.Height - 250, _settings.Height - 30);
                        try
                        {
                            if (Cell(num2, j).WallType == 13 || Cell(num2, j).WallType == 14)
                            {
                                for (; !Cell(num2, j).HasTile && j < _settings.Height - 20; j++)
                                {
                                }
                                j--;
                                PlaceLateObject(num2, j, 77);
                                if (Cell(num2, j).TileType == 77)
                                {
                                    flag = true;
                                }
                                else
                                {
                                    num++;
                                    if (num >= 10000)
                                    {
                                        flag = true;
                                    }
                                }
                            }
                        }
                        catch
                        {
                            num++;
                            if (num >= 10000)
                            {
                                flag = true;
                            }
                        }
                    }
                }
        }
    }
}
