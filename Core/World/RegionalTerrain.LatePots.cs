using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateLatePots(double low, double high, double starMultiplier)
        {
            if (_settings.NoTraps)
            {
			_lateSolid[138] = true;
			int num = (int)((double)(_settings.Width * _settings.Height) * 0.0004);
			if (_settings.Remix)
			{
				num /= 2;
			}
			for (int i = 0; i < num; i++)
			{
				int num2 = _random.Next(50, _settings.Width - 50);
				int j;
				for (j = _random.Next((int)_region._worldSurface, _settings.Height - 250); !Cell(num2, j).HasTile && j < _settings.Height - 250; j++)
				{
				}
				j--;
				if (Cell(num2, j).LiquidKind != LiquidKind.Shimmer)
				{
					PlaceTrapObject(num2,j,138,0);
					PlaceTrapObject(num2 + 2,j,138,0);
					PlaceTrapObject(num2 + 1,j - 2,138,0);
				}
			}
			_lateSolid[138] = false;
		}
            double num3 = (double)(_settings.Width * _settings.Height) * 0.0008;
                num3 *= starMultiplier;
                for (int k = 0; (double)k < num3; k++)
                {
                    double num4 = (double)k / num3;
                    bool flag = false;
                    int num5 = 0;
                    while (!flag)
                    {
                        int num6 = _random.Next((int)high, _settings.Height - 10);
                        if (num4 > 0.93)
                        {
                            num6 = _settings.Height - 150;
                        }
                        else if (num4 > 0.75)
                        {
                            num6 = (int)low;
                        }
                        int x = _random.Next(20, _settings.Width - 20);
                        bool flag2 = false;
                        for (int l = num6; l < _settings.Height - 20; l++)
                        {
                            if (!flag2)
                            {
                                if (Cell(x, l).HasTile && LateSolid(Cell(x, l).TileType) && Cell(x, l - 1).LiquidKind != LiquidKind.Lava && Cell(x, l - 1).LiquidKind != LiquidKind.Shimmer)
                                {
                                    flag2 = true;
                                }
                            }
                            else if (!((double)l < _region._worldSurface) || Cell(x, l).WallType != 0)
                            {
                                int style = _random.Next(0, 4);
                                int num7 = 0;
                                int num8 = 0;
                                if (l < _settings.Height - 5)
                                {
                                    num7 = Cell(x, l + 1).TileType;
                                    num8 = Cell(x, l).WallType;
                                }
                                if (num7 == 147 || num7 == 161 || num7 == 162)
                                {
                                    style = _random.Next(4, 7);
                                }
                                if (num7 == 60)
                                {
                                    style = _random.Next(7, 10);
                                }
                                if (_settings.StructureRules.IsDungeonWall(Cell(x, l).WallType))
                                {
                                    style = _random.Next(10, 13);
                                }
                                if (num7 == 41 || num7 == 43 || num7 == 44 || num7 == 481 || num7 == 482 || num7 == 483)
                                {
                                    style = _random.Next(10, 13);
                                }
                                if (num7 == 22 || num7 == 23 || num7 == 25)
                                {
                                    style = _random.Next(16, 19);
                                }
                                if (num7 == 199 || num7 == 203 || num7 == 204 || num7 == 200)
                                {
                                    style = _random.Next(22, 25);
                                }
                                if (num7 == 367)
                                {
                                    style = _random.Next(31, 34);
                                }
                                if (num7 == 226)
                                {
                                    style = _random.Next(28, 31);
                                }
                                if (num8 == 187 || num8 == 216)
                                {
                                    style = _random.Next(34, 37);
                                }
                                if (l > (_settings.Height - 200))
                                {
                                    style = _random.Next(13, 16);
                                }
                                if (!OceanDepths(x, l) && Cell(x, l).LiquidKind != LiquidKind.Shimmer && TryLatePot(x, l, style))
                                {
                                    flag = true;
                                    break;
                                }
                                num5++;
                                if (num5 >= 10000)
                                {
                                    flag = true;
                                    break;
                                }
                            }
                        }
                    }
                }
        }
        private bool TryLatePot(int x, int y, int style)
        {
            bool valid = !(_settings.Remix && x > _settings.Width * 0.48 && x < _settings.Width * 0.52 && y > _settings.Height - 220);
            for (int col=x;col<x+2;col++)
            {
                TileSnapshot floor=Cell(col,y+1);
                valid &= !Cell(col,y-1).HasTile && !Cell(col,y).HasTile && floor.HasTile && !floor.Inactive && !floor.HalfBlock && floor.Slope==0 && LateSolid(floor.TileType);
            }
            if (valid)
            {
                int frame=_random.Next(3)*36;
                for (int dx=0;dx<2;dx++)
                    for (int dy=0;dy<2;dy++)
                    {
                        ref TileSnapshot tile=ref Cell(x+dx,y-1+dy,true);
                        tile.HasTile=true; tile.TileType=28; tile.FrameX=(short)(frame+dx*18); tile.FrameY=(short)(style*36+dy*18); tile.HalfBlock=false;
                    }
            }
            return valid;
        }
    }
}
