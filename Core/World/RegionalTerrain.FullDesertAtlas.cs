using System;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal abstract partial class RegionalTileField
    {
        // 对应 WorldGen.TileFrame 的草边、材料过渡和普通自动拼接图集，保留母本优先级。
        private static (int X, int Y, Edge Merge) SelectFrame(ReadOnlySpan<int> neighbors, int material, int variant, bool odd, int? grassSubstrate = null)
        {
            int up = neighbors[0], down = neighbors[1], left = neighbors[2], right = neighbors[3];
            int upLeft = neighbors[4], upRight = neighbors[5], downLeft = neighbors[6], downRight = neighbors[7];
            int substrate = grassSubstrate ?? (material is 60 or 70 ? 59 : 0);
            bool grass = grassSubstrate.HasValue || material is 2 or 60 or 70;
            int fx = -1, fy = -1;
            Edge merged = Edge.None;
            if (grass)
            {
                if (up != material && up != substrate && (down == material || down == substrate))
                {
                    if (left == substrate && right == material)
                    {
                        (fx, fy) = (18 * variant, 198);
                    }
                    else if (left == material && right == substrate)
                    {
                        (fx, fy) = (54 + 18 * variant, 198);
                    }
                }
                else if (down != material && down != substrate && (up == material || up == substrate))
                {
                    if (left == substrate && right == material)
                    {
                        (fx, fy) = (18 * variant, 216);
                    }
                    else if (left == material && right == substrate)
                    {
                        (fx, fy) = (54 + 18 * variant, 216);
                    }
                }
                else if (left != material && left != substrate && (right == material || right == substrate))
                {
                    if (up == substrate && down == material)
                    {
                        (fx, fy) = (72, 144 + 18 * variant);
                    }
                    else if (down == material && up == substrate)
                    {
                        (fx, fy) = (72, 90 + 18 * variant);
                    }
                }
                else if (right != material && right != substrate && (left == material || left == substrate))
                {
                    if (up == substrate && down == material)
                    {
                        (fx, fy) = (90, 144 + 18 * variant);
                    }
                    else if (down == material && right == up)
                    {
                        (fx, fy) = (90, 90 + 18 * variant);
                    }
                }
                else if (up == material && down == material && left == material && right == material)
                {
                    if (upLeft != material && upRight != material && downLeft != material && downRight != material)
                    {
                        if (downRight == substrate)
                        {
                            (fx, fy) = (108 + 18 * variant, 324);
                        }
                        else if (upRight == substrate)
                        {
                            (fx, fy) = (108 + 18 * variant, 342);
                        }
                        else if (downLeft == substrate)
                        {
                            (fx, fy) = (108 + 18 * variant, 360);
                        }
                        else if (upLeft == substrate)
                        {
                            (fx, fy) = (108 + 18 * variant, 378);
                        }
                        else
                        {
                            (fx, fy) = (144 + 54 * variant, 234);
                        }
                    }
                    else if (upLeft != material && downRight != material)
                    {
                        (fx, fy) = (36 + 18 * variant, 306);
                    }
                    else if (upRight != material && downLeft != material)
                    {
                        (fx, fy) = (90 + 18 * variant, 306);
                    }
                    else if (upLeft != material && upRight == material && downLeft == material && downRight == material)
                    {
                        (fx, fy) = (54, 108 + 36 * variant);
                    }
                    else if (upLeft == material && upRight != material && downLeft == material && downRight == material)
                    {
                        (fx, fy) = (36, 108 + 36 * variant);
                    }
                    else if (upLeft == material && upRight == material && downLeft != material && downRight == material)
                    {
                        (fx, fy) = (54, 90 + 36 * variant);
                    }
                    else if (upLeft == material && upRight == material && downLeft == material && downRight != material)
                    {
                        (fx, fy) = (36, 90 + 36 * variant);
                    }
                }
                else if (up == material && down == substrate && left == material && right == material && upLeft == -1 && upRight == -1)
                {
                    (fx, fy) = (108 + 18 * variant, 18);
                }
                else if (up == substrate && down == material && left == material && right == material && downLeft == -1 && downRight == -1)
                {
                    (fx, fy) = (108 + 18 * variant, 36);
                }
                else if (up == material && down == material && left == substrate && right == material && upRight == -1 && downRight == -1)
                {
                    (fx, fy) = (198, 18 * variant);
                }
                else if (up == material && down == material && left == material && right == substrate && upLeft == -1 && downLeft == -1)
                {
                    (fx, fy) = (180, 18 * variant);
                }
                else if (up == material && down == substrate && left == material && right == material)
                {
                    if (upRight != -1)
                    {
                        (fx, fy) = (54, 108 + 36 * variant);
                    }
                    else if (upLeft != -1)
                    {
                        (fx, fy) = (36, 108 + 36 * variant);
                    }
                }
                else if (up == substrate && down == material && left == material && right == material)
                {
                    if (downRight != -1)
                    {
                        (fx, fy) = (54, 90 + 36 * variant);
                    }
                    else if (downLeft != -1)
                    {
                        (fx, fy) = (36, 90 + 36 * variant);
                    }
                }
                else if (up == material && down == material && left == material && right == substrate)
                {
                    if (upLeft != -1)
                    {
                        (fx, fy) = (54, 90 + 36 * variant);
                    }
                    else if (downLeft != -1)
                    {
                        (fx, fy) = (54, 108 + 36 * variant);
                    }
                }
                else if (up == material && down == material && left == substrate && right == material)
                {
                    if (upRight != -1)
                    {
                        (fx, fy) = (36, 90 + 36 * variant);
                    }
                    else if (downRight != -1)
                    {
                        (fx, fy) = (36, 108 + 36 * variant);
                    }
                }
                else if ((up == substrate && down == material && left == material && right == material) || (up == material && down == substrate && left == material && right == material) || (up == material && down == material && left == substrate && right == material) || (up == material && down == material && left == material && right == substrate))
                {
                    (fx, fy) = (18 + 18 * variant, 18);
                }
                if ((up == material || up == substrate) && (down == material || down == substrate) && (left == material || left == substrate) && (right == material || right == substrate))
                {
                    if (upLeft != material && upLeft != substrate && (upRight == material || upRight == substrate) && (downLeft == material || downLeft == substrate) && (downRight == material || downRight == substrate))
                    {
                        (fx, fy) = (54, 108 + 36 * variant);
                    }
                    else if (upRight != material && upRight != substrate && (upLeft == material || upLeft == substrate) && (downLeft == material || downLeft == substrate) && (downRight == material || downRight == substrate))
                    {
                        (fx, fy) = (36, 108 + 36 * variant);
                    }
                    else if (downLeft != material && downLeft != substrate && (upLeft == material || upLeft == substrate) && (upRight == material || upRight == substrate) && (downRight == material || downRight == substrate))
                    {
                        (fx, fy) = (54, 90 + 36 * variant);
                    }
                    else if (downRight != material && downRight != substrate && (upLeft == material || upLeft == substrate) && (downLeft == material || downLeft == substrate) && (upRight == material || upRight == substrate))
                    {
                        (fx, fy) = (36, 90 + 36 * variant);
                    }
                }
                if (up != substrate && up != material && down == material && left != substrate && left != material && right == material && downRight != substrate && downRight != material)
                {
                    (fx, fy) = (90 + 18 * variant, 270);
                }
                else if (up != substrate && up != material && down == material && left == material && right != substrate && right != material && downLeft != substrate && downLeft != material)
                {
                    (fx, fy) = (144 + 18 * variant, 270);
                }
                else if (down != substrate && down != material && up == material && left != substrate && left != material && right == material && upRight != substrate && upRight != material)
                {
                    (fx, fy) = (90 + 18 * variant, 288);
                }
                else if (down != substrate && down != material && up == material && left == material && right != substrate && right != material && upLeft != substrate && upLeft != material)
                {
                    (fx, fy) = (144 + 18 * variant, 288);
                }
                else if (up != material && up != substrate && down == material && left == material && right == material && downLeft != material && downLeft != substrate && downRight != material && downRight != substrate)
                {
                    (fx, fy) = (144 + 54 * variant, 216);
                }
                else if (down != material && down != substrate && up == material && left == material && right == material && upLeft != material && upLeft != substrate && upRight != material && upRight != substrate)
                {
                    (fx, fy) = (144 + 54 * variant, 252);
                }
                else if (left != material && left != substrate && down == material && up == material && right == material && upRight != material && upRight != substrate && downRight != material && downRight != substrate)
                {
                    (fx, fy) = (126 + 54 * variant, 234);
                }
                else if (right != material && right != substrate && down == material && up == material && left == material && upLeft != material && upLeft != substrate && downLeft != material && downLeft != substrate)
                {
                    (fx, fy) = (162 + 54 * variant, 234);
                }
                else if (up != substrate && up != material && (down == substrate || down == material) && left == substrate && right == substrate)
                {
                    (fx, fy) = (36 + 18 * variant, 270);
                }
                else if (down != substrate && down != material && (up == substrate || up == material) && left == substrate && right == substrate)
                {
                    (fx, fy) = (36 + 18 * variant, 288);
                }
                else if (left != substrate && left != material && (right == substrate || right == material) && up == substrate && down == substrate)
                {
                    (fx, fy) = (0, 270 + 18 * variant);
                }
                else if (right != substrate && right != material && (left == substrate || left == material) && up == substrate && down == substrate)
                {
                    (fx, fy) = (18, 270 + 18 * variant);
                }
                else if (up == material && down == substrate && left == substrate && right == substrate)
                {
                    (fx, fy) = (198 + 18 * variant, 288);
                }
                else if (up == substrate && down == material && left == substrate && right == substrate)
                {
                    (fx, fy) = (198 + 18 * variant, 270);
                }
                else if (up == substrate && down == substrate && left == material && right == substrate)
                {
                    (fx, fy) = (198 + 18 * variant, 306);
                }
                else if (up == substrate && down == substrate && left == substrate && right == material)
                {
                    (fx, fy) = (144 + 18 * variant, 306);
                }
                if (up != material && up != substrate && down == material && left == material && right == material)
                {
                    if ((downLeft == substrate || downLeft == material) && downRight != substrate && downRight != material)
                    {
                        (fx, fy) = (18 * variant, 324);
                    }
                    else if ((downRight == substrate || downRight == material) && downLeft != substrate && downLeft != material)
                    {
                        (fx, fy) = (54 + 18 * variant, 324);
                    }
                }
                else if (down != material && down != substrate && up == material && left == material && right == material)
                {
                    if ((upLeft == substrate || upLeft == material) && upRight != substrate && upRight != material)
                    {
                        (fx, fy) = (18 * variant, 342);
                    }
                    else if ((upRight == substrate || upRight == material) && upLeft != substrate && upLeft != material)
                    {
                        (fx, fy) = (54 + 18 * variant, 342);
                    }
                }
                else if (left != material && left != substrate && up == material && down == material && right == material)
                {
                    if ((upRight == substrate || upRight == material) && downRight != substrate && downRight != material)
                    {
                        (fx, fy) = (54 + 18 * variant, 360);
                    }
                    else if ((downRight == substrate || downRight == material) && upRight != substrate && upRight != material)
                    {
                        (fx, fy) = (18 * variant, 360);
                    }
                }
                else if (right != material && right != substrate && up == material && down == material && left == material)
                {
                    if ((upLeft == substrate || upLeft == material) && downLeft != substrate && downLeft != material)
                    {
                        (fx, fy) = (18 * variant, 378);
                    }
                    else if ((downLeft == substrate || downLeft == material) && upLeft != substrate && upLeft != material)
                    {
                        (fx, fy) = (54 + 18 * variant, 378);
                    }
                }
                if ((up == material || up == substrate) && (down == material || down == substrate) && (left == material || left == substrate) && (right == material || right == substrate) && upLeft != -1 && upRight != -1 && downLeft != -1 && downRight != -1)
                {
                    if (odd)
                    {
                        (fx, fy) = (108 + 18 * variant, 198);
                    }
                    else
                    {
                        (fx, fy) = (18 + 18 * variant, 18);
                    }
                }
                if (up == substrate) up = -2;
                if (down == substrate) down = -2;
                if (left == substrate) left = -2;
                if (right == substrate) right = -2;
                if (upLeft == substrate) upLeft = -2;
                if (upRight == substrate) upRight = -2;
                if (downLeft == substrate) downLeft = -2;
                if (downRight == substrate) downRight = -2;
            }
            if (fx == -1 && fy == -1)
            {
                if (up >= 0 && up != material) up = -1;
                if (down >= 0 && down != material) down = -1;
                if (left >= 0 && left != material) left = -1;
                if (right >= 0 && right != material) right = -1;
                if (up != -1 && down != -1 && left != -1 && right != -1)
                {
                    if (up == -2 && down == material && left == material && right == material)
                    {
                        (fx, fy) = (144 + 18 * variant, 108);
                        merged |= Edge.Up;
                    }
                    else if (up == material && down == -2 && left == material && right == material)
                    {
                        (fx, fy) = (144 + 18 * variant, 90);
                        merged |= Edge.Down;
                    }
                    else if (up == material && down == material && left == -2 && right == material)
                    {
                        (fx, fy) = (162, 126 + 18 * variant);
                        merged |= Edge.Left;
                    }
                    else if (up == material && down == material && left == material && right == -2)
                    {
                        (fx, fy) = (144, 126 + 18 * variant);
                        merged |= Edge.Right;
                    }
                    else if (up == -2 && down == material && left == -2 && right == material)
                    {
                        (fx, fy) = (36, 90 + 36 * variant);
                        merged |= Edge.Up;
                        merged |= Edge.Left;
                    }
                    else if (up == -2 && down == material && left == material && right == -2)
                    {
                        (fx, fy) = (54, 90 + 36 * variant);
                        merged |= Edge.Up;
                        merged |= Edge.Right;
                    }
                    else if (up == material && down == -2 && left == -2 && right == material)
                    {
                        (fx, fy) = (36, 108 + 36 * variant);
                        merged |= Edge.Down;
                        merged |= Edge.Left;
                    }
                    else if (up == material && down == -2 && left == material && right == -2)
                    {
                        (fx, fy) = (54, 108 + 36 * variant);
                        merged |= Edge.Down;
                        merged |= Edge.Right;
                    }
                    else if (up == material && down == material && left == -2 && right == -2)
                    {
                        (fx, fy) = (180, 126 + 18 * variant);
                        merged |= Edge.Left;
                        merged |= Edge.Right;
                    }
                    else if (up == -2 && down == -2 && left == material && right == material)
                    {
                        (fx, fy) = (144 + 18 * variant, 180);
                        merged |= Edge.Up;
                        merged |= Edge.Down;
                    }
                    else if (up == -2 && down == material && left == -2 && right == -2)
                    {
                        (fx, fy) = (198, 90 + 18 * variant);
                        merged |= Edge.Up;
                        merged |= Edge.Left;
                        merged |= Edge.Right;
                    }
                    else if (up == material && down == -2 && left == -2 && right == -2)
                    {
                        (fx, fy) = (198, 144 + 18 * variant);
                        merged |= Edge.Down;
                        merged |= Edge.Left;
                        merged |= Edge.Right;
                    }
                    else if (up == -2 && down == -2 && left == material && right == -2)
                    {
                        (fx, fy) = (216, 144 + 18 * variant);
                        merged |= Edge.Up;
                        merged |= Edge.Down;
                        merged |= Edge.Right;
                    }
                    else if (up == -2 && down == -2 && left == -2 && right == material)
                    {
                        (fx, fy) = (216, 90 + 18 * variant);
                        merged |= Edge.Up;
                        merged |= Edge.Down;
                        merged |= Edge.Left;
                    }
                    else if (up == -2 && down == -2 && left == -2 && right == -2)
                    {
                        (fx, fy) = (108 + 18 * variant, 198);
                        merged |= Edge.Up;
                        merged |= Edge.Down;
                        merged |= Edge.Left;
                        merged |= Edge.Right;
                    }
                    else if (up == material && down == material && left == material && right == material)
                    {
                        if (upLeft == -2)
                        {
                            (fx, fy) = (18, 108 + 36 * variant);
                        }
                        if (upRight == -2)
                        {
                            (fx, fy) = (0, 108 + 36 * variant);
                        }
                        if (downLeft == -2)
                        {
                            (fx, fy) = (18, 90 + 36 * variant);
                        }
                        if (downRight == -2)
                        {
                            (fx, fy) = (0, 90 + 36 * variant);
                        }
                    }
                }
                else
                {
                    if (!grass)
                    {
                        if (up == -1 && down == -2 && left == material && right == material)
                        {
                            (fx, fy) = (234 + 18 * variant, 0);
                            merged |= Edge.Down;
                        }
                        else if (up == -2 && down == -1 && left == material && right == material)
                        {
                            (fx, fy) = (234 + 18 * variant, 18);
                            merged |= Edge.Up;
                        }
                        else if (up == material && down == material && left == -1 && right == -2)
                        {
                            (fx, fy) = (234 + 18 * variant, 36);
                            merged |= Edge.Right;
                        }
                        else if (up == material && down == material && left == -2 && right == -1)
                        {
                            (fx, fy) = (234 + 18 * variant, 54);
                            merged |= Edge.Left;
                        }
                    }
                    if (up != -1 && down != -1 && left == -1 && right == material)
                    {
                        if (up == -2 && down == material)
                        {
                            (fx, fy) = (72, 144 + 18 * variant);
                            merged |= Edge.Up;
                        }
                        else if (down == -2 && up == material)
                        {
                            (fx, fy) = (72, 90 + 18 * variant);
                            merged |= Edge.Down;
                        }
                    }
                    else if (up != -1 && down != -1 && left == material && right == -1)
                    {
                        if (up == -2 && down == material)
                        {
                            (fx, fy) = (90, 144 + 18 * variant);
                            merged |= Edge.Up;
                        }
                        else if (down == -2 && up == material)
                        {
                            (fx, fy) = (90, 90 + 18 * variant);
                            merged |= Edge.Down;
                        }
                    }
                    else if (up == -1 && down == material && left != -1 && right != -1)
                    {
                        if (left == -2 && right == material)
                        {
                            (fx, fy) = (18 * variant, 198);
                            merged |= Edge.Left;
                        }
                        else if (right == -2 && left == material)
                        {
                            (fx, fy) = (54 + 18 * variant, 198);
                            merged |= Edge.Right;
                        }
                    }
                    else if (up == material && down == -1 && left != -1 && right != -1)
                    {
                        if (left == -2 && right == material)
                        {
                            (fx, fy) = (18 * variant, 216);
                            merged |= Edge.Left;
                        }
                        else if (right == -2 && left == material)
                        {
                            (fx, fy) = (54 + 18 * variant, 216);
                            merged |= Edge.Right;
                        }
                    }
                    else if (up != -1 && down != -1 && left == -1 && right == -1)
                    {
                        if (up == -2 && down == -2)
                        {
                            (fx, fy) = (108, 216 + 18 * variant);
                            merged |= Edge.Up;
                            merged |= Edge.Down;
                        }
                        else if (up == -2)
                        {
                            (fx, fy) = (126, 144 + 18 * variant);
                            merged |= Edge.Up;
                        }
                        else if (down == -2)
                        {
                            (fx, fy) = (126, 90 + 18 * variant);
                            merged |= Edge.Down;
                        }
                    }
                    else if (up == -1 && down == -1 && left != -1 && right != -1)
                    {
                        if (left == -2 && right == -2)
                        {
                            (fx, fy) = (162 + 18 * variant, 198);
                            merged |= Edge.Left;
                            merged |= Edge.Right;
                        }
                        else if (left == -2)
                        {
                            (fx, fy) = (18 * variant, 252);
                            merged |= Edge.Left;
                        }
                        else if (right == -2)
                        {
                            (fx, fy) = (54 + 18 * variant, 252);
                            merged |= Edge.Right;
                        }
                    }
                    else if (up == -2 && down == -1 && left == -1 && right == -1)
                    {
                        (fx, fy) = (108, 144 + 18 * variant);
                        merged |= Edge.Up;
                    }
                    else if (up == -1 && down == -2 && left == -1 && right == -1)
                    {
                        (fx, fy) = (108, 90 + 18 * variant);
                        merged |= Edge.Down;
                    }
                    else if (up == -1 && down == -1 && left == -2 && right == -1)
                    {
                        (fx, fy) = (18 * variant, 234);
                        merged |= Edge.Left;
                    }
                    else if (up == -1 && down == -1 && left == -1 && right == -2)
                    {
                        (fx, fy) = (54 + 18 * variant, 234);
                        merged |= Edge.Right;
                    }
                }
            }
            if (fx < 0 || fy < 0)
            {
                if (grass)
                {
                    if (up == -2) up = material;
                    if (down == -2) down = material;
                    if (left == -2) left = material;
                    if (right == -2) right = material;
                    if (upLeft == -2) upLeft = material;
                    if (upRight == -2) upRight = material;
                    if (downLeft == -2) downLeft = material;
                    if (downRight == -2) downRight = material;
                }
                if (up == material && down == material && left == material && right == material)
                {
                    if (upLeft != material && upRight != material)
                    {
                        (fx, fy) = (108 + 18 * variant, 18);
                    }
                    else if (downLeft != material && downRight != material)
                    {
                        (fx, fy) = (108 + 18 * variant, 36);
                    }
                    else if (upLeft != material && downLeft != material)
                    {
                        (fx, fy) = (180, 18 * variant);
                    }
                    else if (upRight != material && downRight != material)
                    {
                        (fx, fy) = (198, 18 * variant);
                    }
                    else
                    {
                        (fx, fy) = (18 + 18 * variant, 18);
                    }
                }
                else if (up != material && down == material && left == material && right == material)
                {
                    (fx, fy) = (18 + 18 * variant, 0);
                }
                else if (up == material && down != material && left == material && right == material)
                {
                    (fx, fy) = (18 + 18 * variant, 36);
                }
                else if (up == material && down == material && left != material && right == material)
                {
                    (fx, fy) = (0, 18 * variant);
                }
                else if (up == material && down == material && left == material && right != material)
                {
                    (fx, fy) = (72, 18 * variant);
                }
                else if (up != material && down == material && left != material && right == material)
                {
                    (fx, fy) = (36 * variant, 54);
                }
                else if (up != material && down == material && left == material && right != material)
                {
                    (fx, fy) = (18 + 36 * variant, 54);
                }
                else if (up == material && down != material && left != material && right == material)
                {
                    (fx, fy) = (36 * variant, 72);
                }
                else if (up == material && down != material && left == material && right != material)
                {
                    (fx, fy) = (18 + 36 * variant, 72);
                }
                else if (up == material && down == material && left != material && right != material)
                {
                    (fx, fy) = (90, 18 * variant);
                }
                else if (up != material && down != material && left == material && right == material)
                {
                    (fx, fy) = (108 + 18 * variant, 72);
                }
                else if (up != material && down == material && left != material && right != material)
                {
                    (fx, fy) = (108 + 18 * variant, 0);
                }
                else if (up == material && down != material && left != material && right != material)
                {
                    (fx, fy) = (108 + 18 * variant, 54);
                }
                else if (up != material && down != material && left != material && right == material)
                {
                    (fx, fy) = (162, 18 * variant);
                }
                else if (up != material && down != material && left == material && right != material)
                {
                    (fx, fy) = (216, 18 * variant);
                }
                else if (up != material && down != material && left != material && right != material)
                {
                    (fx, fy) = (162 + 18 * variant, 54);
                }
            }
            if (fx < 0 || fy < 0) (fx, fy) = (18 + variant * 18, 18);
            return (fx, fy, merged);
        }
    }
}
