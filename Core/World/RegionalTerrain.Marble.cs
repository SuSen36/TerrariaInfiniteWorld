using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {

        internal static void ResetStone(ref TileSnapshot tile, ushort type)
        {
            ushort previous = tile.TileType;
            tile = new TileSnapshot { HasTile = true, WallType = tile.WallType,
                TileType = previous is 7 or 166 or 6 or 167 or 9 or 168 or 8 or 169 or 22 or 204 or 37 or 58 or 107 or 221 or 108 or 222 or 111 or 223 or 211 ? previous : type };
        }

        // owner 内同一列的格子连续。只加载当前段，选址提前失败时不触碰下一 owner。
        private static bool StoneSolidOrSloped(in TileSnapshot tile) =>
            tile.HasTile && !tile.Inactive && tile.TileType is not (165 or 187 or 484 or 485);

        internal bool StoneSolidOrSloped(int x, int y) => StoneSolidOrSloped(in Cell(x, y));

        internal static bool StoneSolid(in TileSnapshot tile) => StoneSolidOrSloped(in tile) && !tile.HalfBlock && tile.Slope == 0;

        internal bool StoneSolid(int x, int y) => StoneSolid(in Cell(x, y));

        internal void SmoothStone(int x, int y)
        {
            Smooth(x+1,y); Smooth(x-1,y); Smooth(x,y+1); Smooth(x,y-1); Smooth(x,y);
            void Smooth(int col, int row)
            {
                ref TileSnapshot tile = ref Cell(col,row);
                if (StoneSolidOrSloped(in tile) && tile.TileType is not (190 or 30))
                {
                    ref TileSnapshot upper = ref Cell(col,row-1);
                    bool above = upper.HasTile && !upper.Inactive;
                    int mask = (above ? 8 : 0) | (StoneSolidOrSloped(col,row+1) ? 4 : 0) | (StoneSolidOrSloped(col-1,row) ? 2 : 0) | (StoneSolidOrSloped(col+1,row) ? 1 : 0);
                    if (mask is not (10 or 9) || StoneSolidOrSloped(in upper))
                    {
                        byte slope = mask switch { 10 => 3, 9 => 4, 6 => 1, 5 => 2, _ => 0 };
                        if (tile.Slope != slope || tile.HalfBlock != (mask == 4))
                        {
                            Cell(col,row,true);
                            tile.Slope = slope;
                            tile.HalfBlock = mask == 4;
                        }
                    }
                }
            }
        }

        internal void PlaceStoneTight(int x, int y)
        {
            if (Cell(x,y).LiquidType != LiquidID.Shimmer)
            {
                PlaceStoneDecoration(x,y,_random.Next(2) == 0,_random.Next(3));
                if (Cell(x,y).TileType == 165) CheckStoneDecoration(x,y);
            }
        }

        internal void CheckStoneDecoration(int x, int y)
        {
            TileSnapshot part = Cell(x,y);
            bool single = part.FrameY is 72 or 90;
            bool ceiling = part.FrameY is 72 or 18 or 0;
            int top = part.FrameY is 18 or 54 ? y-1 : y;
            int height = single ? 1 : 2;
            int support = ceiling ? top-1 : top+height;
            int style = Cell(x,support).TileType switch { 1 => 1, 147 or 161 => 0, 396 or 397 => 7,
                368 => 8, 367 => 9, 200 => 12, 164 => 10, 163 => 11, 117 or 402 or 403 => 4,
                25 or 398 or 400 => 5, 203 or 399 or 401 => 6, _ => -1 };
            bool valid = StoneSolid(x,support) && style >= 0 && Cell(x,top).FrameX / 54 is not (2 or 3);
            if (!single) valid &= Cell(x,top).TileType == Cell(x,top+1).TileType && Cell(x,top).FrameX == Cell(x,top+1).FrameX;
            if (valid && Cell(x,top).FrameX / 54 != style)
            {
                short frame = (short)(style * 54 + _random.Next(3) * 18);
                for (int row=top; row<top+height; row++) Cell(x,row,true).FrameX = frame;
            }
            else if (!valid)
            {
                for (int row = top; row < top+height; row++)
                {
                    ref TileSnapshot tile = ref Cell(x,row);
                    if (!tile.HasTile || tile.TileType != Cell(x,y).TileType) continue;
                    Cell(x,row,true);
                    tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                    tile.FrameX = tile.FrameY = -1;
                    tile.TileType = tile.TileFrameNumber = tile.TileColor = 0;
                    for (int col=x-1; col<=x+1; col++)
                        for (int j=row-1; j<=row+1; j++) Frame(col,j,col==x && j==row);
                }
            }
        }

        internal void PlaceStoneDecoration(int x, int y, bool small, int variation)
        {
            bool ceiling = StoneSolid(x,y-1) && !Cell(x,y).HasTile && !Cell(x,y+1).HasTile;
            bool floor = !ceiling && StoneSolid(x,y+1) && !Cell(x,y).HasTile && !Cell(x,y-1).HasTile;
            if (ceiling || floor)
            {
                ushort support = Cell(x,ceiling ? y-1 : y+1).TileType;
                int style = support switch { 147 or 161 or 163 or 164 or 200 when ceiling => 0, 1 => 54, 225 => 162,
                    396 or 397 => 378, 368 => 432, 367 => 486, _ => -1 };
                if (style >= 0)
                {
                    small |= support == 225;
                    int top = ceiling || small ? y : y-1;
                    int frame = small ? (ceiling ? 72 : 90) : (ceiling ? 0 : 36);
                    for (int part = 0; part < (small ? 1 : 2); part++)
                    {
                        ref TileSnapshot tile = ref Cell(x,top+part,true);
                        tile.HasTile = true;
                        tile.TileType = 165;
                        tile.FrameX = (short)(style + variation * 18);
                        tile.FrameY = (short)(frame + part * 18);
                    }
                }
            }
        }
    }
}
