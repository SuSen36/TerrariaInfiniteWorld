using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;
namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void SpreadSurfaceGrass(IEnumerable<Point> orderedCandidates, IEnumerable<Point> exposedRuns, int jungleMin, int jungleMax)
        {
            if (_settings.NotTheBees && !_settings.Remix) return;
            foreach(Point p in orderedCandidates)
            {
                int i=p.X,j=p.Y;
                int type=Cell(i,j).TileType;

                                if (Cell(i, j).HasTile && type == 60)
                                {
                                    for (int k = i - 1; k <= i + 1; k++)
                                    {
                                        for (int l = j - 1; l <= j + 1; l++)
                                        {
                                            if (Cell(k, l).HasTile && Cell(k, l).TileType == 0)
                                            {
                                                if (!Cell(k, l - 1).HasTile)
                                                {
                                                    Cell(k, l, true).TileType = 60;
                                                }
                                                else
                                                {
                                                    Cell(k, l, true).TileType = 59;
                                                }
                                            }
                                        }
                                    }
                                }
                                else if (type == 1 || type == 40 || _settings.StructureRules.IsOre((ushort)type))
                                {
                                    int num = 3;
                                    bool flag = false;
                                    ushort num2 = 0;
                                    for (int m = i - num; m <= i + num; m++)
                                    {
                                        for (int n = j - num; n <= j + num; n++)
                                        {
                                            if (Cell(m, n).HasTile)
                                            {
                                                if (Cell(m, n).TileType == 53 || num2 == 53)
                                                {
                                                    num2 = 53;
                                                }
                                                else if (Cell(m, n).TileType == 59 || Cell(m, n).TileType == 60 || Cell(m, n).TileType == 147 || Cell(m, n).TileType == 161 || Cell(m, n).TileType == 199 || Cell(m, n).TileType == 23)
                                                {
                                                    num2 = Cell(m, n).TileType;
                                                }
                                            }
                                            else if (n < j && Cell(m, n).WallType == 0)
                                            {
                                                flag = true;
                                            }
                                        }
                                    }
                                    if (flag)
                                    {
                                        switch (num2)
                                        {
                                        case 23:
                                        case 199:
                                            if (Cell(i, j - 1).HasTile)
                                            {
                                                num2 = 0;
                                            }
                                            break;
                                        case 59:
                                        case 60:
                                            if (i >= jungleMin && i <= jungleMax)
                                            {
                                                num2 = (ushort)(Cell(i, j - 1).HasTile ? 59u : 60u);
                                            }
                                            break;
                                        }
                                        Cell(i, j, true).TileType = num2;
                                    }
                                }
        
            }
            foreach(Point p in exposedRuns) if(Cell(p.X,p.Y).HasTile && Cell(p.X,p.Y).TileType==0) SpreadGrass(p.X,p.Y,0,2);
            if (_settings.Remix) SpreadRemixGrass();
        }
    }
}
