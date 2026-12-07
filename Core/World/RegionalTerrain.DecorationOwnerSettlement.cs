using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal void SettleDecorationOwners(IEnumerable<Point> candidates, IReadOnlyList<bool> clearable)
        {
            if (_settings.NotTheBees) ApplyBeeMaterials();
            _lateSolid[130]=_lateSolid[137]=false;
            foreach(Point point in candidates)
            {
                int i=point.X,j=point.Y;
                if(i<20 || i>=_settings.Width-20 || j<20 || j>=_settings.Height-20) continue;

                        if ((double)j < _region._worldSurface && OceanDepths(i, j) && Cell(i, j).TileType == 53 && Cell(i, j).HasTile)
                        {
                            if ((Cell(i, j).Slope is 3 or 4))
                            {
                                Cell(i, j, true).Slope = 0;
                            }
                            for (int k = j + 1; k < j + _random.Next(4, 7) && (!Cell(i, k).HasTile || (Cell(i, k).TileType != 397 && Cell(i, k).TileType != 53)) && (!Cell(i, k + 1).HasTile || (Cell(i, k + 1).TileType != 397 && Cell(i, k + 1).TileType != 53 && Cell(i, k + 1).TileType != 495)) && (!Cell(i, k + 2).HasTile || (Cell(i, k + 2).TileType != 397 && Cell(i, k + 2).TileType != 53 && Cell(i, k + 2).TileType != 495)); k++)
                            {
                                Cell(i, k, true).TileType = 0;
                                Cell(i, k, true).HasTile = true;
                                Cell(i, k, true).HalfBlock = false;
                                Cell(i, k, true).Slope = 0;
                            }
                        }
                        if (Cell(i, j).WallType == 187 || Cell(i, j).WallType == 216)
                        {
                            if (Cell(i, j).TileType == 59 || Cell(i, j).TileType == 123 || Cell(i, j).TileType == 224)
                            {
                                Cell(i, j, true).TileType = 397;
                            }
                            if (Cell(i, j).TileType == 368 || Cell(i, j).TileType == 367)
                            {
                                Cell(i, j, true).TileType = 397;
                            }
                            if ((double)j <= _region._rockLayer)
                            {
                                Cell(i, j, true).LiquidAmount = 0;
                            }
                            else if (Cell(i, j).LiquidAmount > 0)
                            {
                                Cell(i, j, true).LiquidAmount = byte.MaxValue;
                                Cell(i,j,true).LiquidKind = LiquidKind.Lava;
                            }
                        }
                        if ((double)j < _region._worldSurface && Cell(i, j).HasTile && Cell(i, j).TileType == 53 && Cell(i, j + 1).WallType == 0 && !LateSolidTile(i, j + 1))
                        {
                            ushort num = 0;
                            int num2 = 3;
                            for (int l = i - num2; l <= i + num2; l++)
                            {
                                for (int m = j - num2; m <= j + num2; m++)
                                {
                                    if (Cell(l, m).WallType > 0)
                                    {
                                        num = Cell(l, m).WallType;
                                        break;
                                    }
                                }
                            }
                            if (num > 0)
                            {
                                Cell(i, j + 1, true).WallType = num;
                                if (Cell(i, j).WallType == 0)
                                {
                                    Cell(i, j, true).WallType = num;
                                }
                            }
                        }
                        if (Cell(i, j).TileType != 19 && clearable[Cell(i, j).TileType])
                        {
                            if ((Cell(i, j).Slope is 1 or 2) || Cell(i, j).HalfBlock)
                            {
                                if (Cell(i, j).TileType != 225 || !Cell(i, j).HalfBlock)
                                {
                                    if (!LateSolidTile(i, j + 1))
                                    {
                                        Cell(i, j, true).HasTile = false;
                                    }
                                    if (Cell(i + 1, j).TileType == 137 || Cell(i - 1, j).TileType == 137)
                                    {
                                        Cell(i, j, true).HasTile = false;
                                    }
                                }
                            }
                            else if ((Cell(i, j).Slope is 3 or 4))
                            {
                                if (!LateSolidTile(i, j - 1))
                                {
                                    Cell(i, j, true).HasTile = false;
                                }
                                if (Cell(i + 1, j).TileType == 137 || Cell(i - 1, j).TileType == 137)
                                {
                                    Cell(i, j, true).HasTile = false;
                                }
                            }
                        }

            }
        }
    }
}
