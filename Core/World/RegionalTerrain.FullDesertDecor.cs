using System;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class DesertField
    {
        private void AddTileVariance()
        {
            Rectangle area = Rectangle.Inflate(Hive, HiveMargin, HiveMargin);
            for (int x = Math.Max(1,area.Left); x < Math.Min(_settings.Width-1,area.Right); x++)
            {
                for (int y = Math.Max(1,area.Top); y < Math.Min(_settings.Height-3,area.Bottom); y++)
                {
                    if (!Cell(x,y).HasTile || Cell(x,y).TileType != 396) continue;
                    bool above = !Cell(x,y-1).HasTile && !Cell(x,y-2).HasTile && !Cell(x,y-3).HasTile;
                    bool below = !Cell(x,y+1).HasTile && !Cell(x,y+2).HasTile && !Cell(x,y+3).HasTile;
                    if (_settings.Remix && y > _region._rockLayer + _random.Next(-1,2)) continue;
                    if (above && _random.Next(20) == 0) PlaceDecoration(x,y-1,485,_random.Next(4));
                    else if (above && _random.Next(5) == 0) PlaceDecoration(x,y-1,484,0);
                    else if ((above ^ below) && _random.Next(5) == 0) PlaceDecoration(x,y + (above ? -1 : 1),165,0);
                    else if (above && _random.Next(5) == 0) PlaceDecoration(x,y-1,187,29+_random.Next(6));
                }
            }
        }

        private void PlaceDecoration(int x,int y,ushort type,int style)
        {
            ref TileSnapshot target = ref Cell(x, y, true);
            target.HalfBlock = false;
            target.FrameX = target.FrameY = 0;
            if (type == 165)
            {
                if (Cell(x,y).LiquidType != LiquidID.Shimmer)
                {
                    bool small = _random.Next(2) == 0;
                    int variant = _random.Next(3);
                    bool ceiling = Solid(x,y-1) && !Cell(x,y).HasTile && !Cell(x,y+1).HasTile;
                    bool floor = Solid(x,y+1) && !Cell(x,y).HasTile && !Cell(x,y-1).HasTile;
                    int support = ceiling ? Cell(x,y-1).TileType : Cell(x,y+1).TileType;
                    int baseX = support switch { 396 or 397 => 378, 1 => 54, 225 when ceiling => 162, 147 or 161 when ceiling => 0, _ => -1 };
                    if (baseX >= 0 && (ceiling || floor))
                    {
                        int fx = baseX + variant * 18;
                        small |= support == 225;
                        if (small) Set(x, y, fx, ceiling ? 72 : 90);
                        else
                        {
                            int top = ceiling ? y : y-1;
                            Set(x, top, fx, ceiling ? 0 : 36);
                            Set(x, top+1, fx, ceiling ? 18 : 54);
                        }
                    }
                }
                SquareFrame();
            }
            else
            {
                int left = type == 485 ? x : x-1, width = type == 187 ? 3 : 2;
                bool valid = true;
                for (int i = left; i < left+width; i++)
                {
                    if (!Solid(i,y+1)) valid = false;
                    for (int j = y-1; j <= y; j++)
                    {
                        ref TileSnapshot tile = ref Cell(i,j);
                        if (tile.HasTile && (type != 485 || tile.TileType is not (165 or 187 or 485))) valid = false;
                        if (type == 485 && tile.LiquidAmount > 0 && tile.LiquidType == LiquidID.Lava) valid = false;
                    }
                }
                if (valid)
                {
                    int baseX = (type == 187 ? 54 : 36) * style;
                    for (int i = left; i < left+width; i++)
                        for (int j = y-1; j <= y; j++) Set(i,j,baseX+(i-left)*18,(j-y+1)*18);
                }
                if (type == 187 || type == 485 && valid) SquareFrame();
            }
            if (Cell(x,y).HasTile) SquareFrame();

            void Set(int col,int row,int fx,int fy)
            {
                ref TileSnapshot tile = ref Cell(col,row,true);
                tile.HasTile = true;
                tile.TileType = type;
                tile.FrameX = (short)fx;
                tile.FrameY = (short)fy;
            }
            void SquareFrame()
            {
                for (int col=x-1; col<=x+1; col++)
                    for (int row=y-1; row<=y+1; row++) Frame(col,row,col==x && row==y);
            }
        }
    }
}
