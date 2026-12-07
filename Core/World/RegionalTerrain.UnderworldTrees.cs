using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool GrowAshTree(int checkedX, int checkedY)
        {
            int i;
            for (i = checkedY; Cell(checkedX, i).TileType == 20; i++)
            {
            }
            if (Cell(checkedX - 1, i - 1).LiquidAmount != 0 || Cell(checkedX, i - 1).LiquidAmount != 0 || Cell(checkedX + 1, i - 1).LiquidAmount != 0)
            {
                return false;
            }
            TileSnapshot tile = Cell(checkedX, i);
            if ((!tile.HasTile || tile.Inactive) || tile.HalfBlock || tile.Slope != 0)
            {
                return false;
            }
            bool flag = WallID.Sets.AllowsPlantsToGrow[Cell(checkedX, i - 1).WallType];
            if (tile.TileType != 633 || !flag)
            {
                return false;
            }
            if ((!Cell(checkedX - 1, i).HasTile || Cell(checkedX - 1, i).TileType != 633) && (!Cell(checkedX + 1, i).HasTile || Cell(checkedX + 1, i).TileType != 633))
            {
                return false;
            }
            int num = 2;
            int num2 = _random.Next(7, 13);
            int num3 = num2 + 4;
            for (int x = checkedX - num; x <= checkedX + num; x++)
            for (int y = i - num3; y < i; y++)
            {
                if (y < 0) return false;
                TileSnapshot check = Cell(x, y);
                if (check.HasTile && TileID.Sets.CommonSapling[check.TileType]) break;
                if (check.HasTile && !TileID.Sets.IgnoredByGrowingSaplings[check.TileType]) return false;
            }
            bool flag2 = false;
            bool flag3 = false;
            int num4;
            for (int j = i - num2; j < i; j++)
            {
                ref TileSnapshot tile2 = ref Cell(checkedX, j, true);
                tile2.TileFrameNumber = (byte)_random.Next(3);
                tile2.HasTile = true;
                tile2.TileType = 634;
                CopyAshTreeColor(ref tile2, tile);
                num4 = _random.Next(3);
                int num5 = _random.Next(10);
                if (j == i - 1 || j == i - num2)
                {
                    num5 = 0;
                }
                while (((num5 == 5 || num5 == 7) && flag2) || ((num5 == 6 || num5 == 7) && flag3))
                {
                    num5 = _random.Next(10);
                }
                flag2 = false;
                flag3 = false;
                if (num5 == 5 || num5 == 7)
                {
                    flag2 = true;
                }
                if (num5 == 6 || num5 == 7)
                {
                    flag3 = true;
                }
                switch (num5)
                {
                case 1:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 110;
                    }
                    break;
                case 2:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 44;
                    }
                    break;
                case 3:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 44;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 44;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 44;
                        tile2.FrameY = 110;
                    }
                    break;
                case 4:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 22;
                        tile2.FrameY = 110;
                    }
                    break;
                case 5:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 88;
                        tile2.FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 88;
                        tile2.FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 88;
                        tile2.FrameY = 44;
                    }
                    break;
                case 6:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 66;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 66;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 66;
                        tile2.FrameY = 110;
                    }
                    break;
                case 7:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 110;
                        tile2.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 110;
                        tile2.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 110;
                        tile2.FrameY = 110;
                    }
                    break;
                default:
                    if (num4 == 0)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        tile2.FrameX = 0;
                        tile2.FrameY = 44;
                    }
                    break;
                }
                if (num5 == 5 || num5 == 7)
                {
                    ref TileSnapshot tile3 = ref Cell(checkedX - 1, j, true);
                    tile3.HasTile = true;
                    tile3.TileType = 634;
                    CopyAshTreeColor(ref tile3, tile);
                    num4 = _random.Next(3);
                    if (_random.Next(3) < 2)
                    {
                        if (num4 == 0)
                        {
                            tile3.FrameX = 44;
                            tile3.FrameY = 198;
                        }
                        if (num4 == 1)
                        {
                            tile3.FrameX = 44;
                            tile3.FrameY = 220;
                        }
                        if (num4 == 2)
                        {
                            tile3.FrameX = 44;
                            tile3.FrameY = 242;
                        }
                    }
                    else
                    {
                        if (num4 == 0)
                        {
                            tile3.FrameX = 66;
                            tile3.FrameY = 0;
                        }
                        if (num4 == 1)
                        {
                            tile3.FrameX = 66;
                            tile3.FrameY = 22;
                        }
                        if (num4 == 2)
                        {
                            tile3.FrameX = 66;
                            tile3.FrameY = 44;
                        }
                    }
                }
                if (num5 != 6 && num5 != 7)
                {
                    continue;
                }
                ref TileSnapshot tile4 = ref Cell(checkedX + 1, j, true);
                tile4.HasTile = true;
                tile4.TileType = 634;
                CopyAshTreeColor(ref tile4, tile);
                num4 = _random.Next(3);
                if (_random.Next(3) < 2)
                {
                    if (num4 == 0)
                    {
                        tile4.FrameX = 66;
                        tile4.FrameY = 198;
                    }
                    if (num4 == 1)
                    {
                        tile4.FrameX = 66;
                        tile4.FrameY = 220;
                    }
                    if (num4 == 2)
                    {
                        tile4.FrameX = 66;
                        tile4.FrameY = 242;
                    }
                }
                else
                {
                    if (num4 == 0)
                    {
                        tile4.FrameX = 88;
                        tile4.FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        tile4.FrameX = 88;
                        tile4.FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        tile4.FrameX = 88;
                        tile4.FrameY = 110;
                    }
                }
            }
            bool flag4 = false;
            bool flag5 = false;
            if ((Cell(checkedX - 1, i).HasTile && !Cell(checkedX - 1, i).Inactive) && !Cell(checkedX - 1, i).HalfBlock && Cell(checkedX - 1, i).Slope == 0 && (Cell(checkedX - 1, i).TileType is 2 or 23 or 60 or 70 or 109 or 147 or 199 or 477 or 492 or 633 or 661 or 662))
            {
                flag4 = true;
            }
            if ((Cell(checkedX + 1, i).HasTile && !Cell(checkedX + 1, i).Inactive) && !Cell(checkedX + 1, i).HalfBlock && Cell(checkedX + 1, i).Slope == 0 && (Cell(checkedX + 1, i).TileType is 2 or 23 or 60 or 70 or 109 or 147 or 199 or 477 or 492 or 633 or 661 or 662))
            {
                flag5 = true;
            }
            if (_random.Next(3) == 0)
            {
                flag4 = false;
            }
            if (_random.Next(3) == 0)
            {
                flag5 = false;
            }
            if (flag5)
            {
                Cell(checkedX + 1, i - 1, true).HasTile = true;
                Cell(checkedX + 1, i - 1, true).TileType = 634;
                CopyAshTreeColor(ref Cell(checkedX + 1, i - 1, true), tile);
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX + 1, i - 1, true).FrameX = 22;
                    Cell(checkedX + 1, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX + 1, i - 1, true).FrameX = 22;
                    Cell(checkedX + 1, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX + 1, i - 1, true).FrameX = 22;
                    Cell(checkedX + 1, i - 1, true).FrameY = 176;
                }
            }
            if (flag4)
            {
                Cell(checkedX - 1, i - 1, true).HasTile = true;
                Cell(checkedX - 1, i - 1, true).TileType = 634;
                CopyAshTreeColor(ref Cell(checkedX - 1, i - 1, true), tile);
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX - 1, i - 1, true).FrameX = 44;
                    Cell(checkedX - 1, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX - 1, i - 1, true).FrameX = 44;
                    Cell(checkedX - 1, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX - 1, i - 1, true).FrameX = 44;
                    Cell(checkedX - 1, i - 1, true).FrameY = 176;
                }
            }
            num4 = _random.Next(3);
            if (flag4 && flag5)
            {
                if (num4 == 0)
                {
                    Cell(checkedX, i - 1, true).FrameX = 88;
                    Cell(checkedX, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - 1, true).FrameX = 88;
                    Cell(checkedX, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - 1, true).FrameX = 88;
                    Cell(checkedX, i - 1, true).FrameY = 176;
                }
            }
            else if (flag4)
            {
                if (num4 == 0)
                {
                    Cell(checkedX, i - 1, true).FrameX = 0;
                    Cell(checkedX, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - 1, true).FrameX = 0;
                    Cell(checkedX, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - 1, true).FrameX = 0;
                    Cell(checkedX, i - 1, true).FrameY = 176;
                }
            }
            else if (flag5)
            {
                if (num4 == 0)
                {
                    Cell(checkedX, i - 1, true).FrameX = 66;
                    Cell(checkedX, i - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - 1, true).FrameX = 66;
                    Cell(checkedX, i - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - 1, true).FrameX = 66;
                    Cell(checkedX, i - 1, true).FrameY = 176;
                }
            }
            if (_random.Next(13) != 0)
            {
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX, i - num2, true).FrameX = 22;
                    Cell(checkedX, i - num2, true).FrameY = 198;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - num2, true).FrameX = 22;
                    Cell(checkedX, i - num2, true).FrameY = 220;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - num2, true).FrameX = 22;
                    Cell(checkedX, i - num2, true).FrameY = 242;
                }
            }
            else
            {
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(checkedX, i - num2, true).FrameX = 0;
                    Cell(checkedX, i - num2, true).FrameY = 198;
                }
                if (num4 == 1)
                {
                    Cell(checkedX, i - num2, true).FrameX = 0;
                    Cell(checkedX, i - num2, true).FrameY = 220;
                }
                if (num4 == 2)
                {
                    Cell(checkedX, i - num2, true).FrameX = 0;
                    Cell(checkedX, i - num2, true).FrameY = 242;
                }
            }

            for (int col = checkedX - 3; col <= checkedX + 3; col++)
                for (int row = i - num2 - 2; row <= i + 2; row++)
                {
                    ref TileSnapshot segment = ref Cell(col, row);
                    if (!segment.HasTile || !_settings.StructureRules.IsFrameImportant(segment.TileType)) FrameHellNeighbor(col, row, 0, underworld: true);
                    else if (segment.TileType == TileID.TreeAsh && segment.TileFrameNumber < 3)
                    {
                        if (segment.LiquidAmount > 0 && !segment.CheckingLiquid && LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit)
                        {
                            Cell(col, row, true).CheckingLiquid = true;
                            ChunkCoord owner = _geometry.GetChunkCoord(col, row);
                            if (!Water.TryGetValue(owner, out List<(int, int, int)>? queue)) Water.Add(owner, queue = new());
                            queue.Add((col, row, LiquidCount++));
                        }
                        // RangeFrame 的 CheckTreeWithSettings 以已保存的 frameNumber 重选连枝和根部的帧。
                        int fx = segment.FrameX, fy = segment.FrameY;
                        bool fork = fx == 88 && fy is >= 0 and <= 44 || fx == 66 && fy is >= 66 and <= 130 ||
                            fx == 110 && fy is >= 66 and <= 110 || fx == 132 && fy is >= 0 and <= 176;
                        bool root = fx is (0 or 66 or 88) && fy is >= 132 and <= 176;
                        if (fx is 22 or 44 && fy is >= 132 and <= 176)
                        {
                            TileSnapshot ground = Cell(col, row + 1);
                            TileSnapshot trunk = Cell(col + (fx == 22 ? -1 : 1), row);
                            if (!ground.HasTile || ground.TileType != TileID.AshGrass || !trunk.HasTile || trunk.TileType != TileID.TreeAsh)
                            {
                                // KillTile 对灰烬树的十个碎屑分别抽取两次生成随机数。
                                for (int dust = 0; dust < 10; dust++)
                                {
                                    _random.Next(10);
                                    _random.Next(12);
                                }
                                Cell(col, row, true);
                                segment.HasTile = segment.HalfBlock = segment.Inactive = segment.InvisibleBlock = segment.FullbrightBlock = false;
                                segment.TileType = segment.TileColor = segment.TileFrameNumber = 0;
                                segment.FrameX = segment.FrameY = -1;
                                FrameHellSquare(col, row);
                            }
                        }
                        else if (fork || root)
                        {
                            ref TileSnapshot left = ref Cell(col - 1, row);
                            ref TileSnapshot right = ref Cell(col + 1, row);
                            bool hasLeft = left.HasTile && left.TileType == segment.TileType;
                            bool hasRight = right.HasTile && right.TileType == segment.TileType;
                            (int frameX, int baseY) = (root, hasLeft, hasRight) switch
                            {
                                (false, true, true) => (110, 66), (false, true, false) => (88, 0),
                                (false, false, true) => (66, 66), (true, true, true) => (88, 132),
                                (true, true, false) => (66, 132), (true, false, true) => (0, 132),
                                _ => (0, 0)
                            };
                            int frameY = baseY + 22 * segment.TileFrameNumber;
                            if (fx != frameX || fy != frameY)
                            {
                                ref TileSnapshot framed = ref Cell(col, row, true);
                                framed.FrameX = (short)frameX;
                                framed.FrameY = (short)frameY;
                            }
                        }
                    }
                    ref TileSnapshot wall = ref Cell(col, row);
                    if (wall.WallType == 0) continue;
                    int mask = (Cell(col,row-1).WallType != 0 ? 1 : 0) | (Cell(col-1,row).WallType != 0 ? 2 : 0) |
                        (Cell(col+1,row).WallType != 0 ? 4 : 0) | (Cell(col,row+1).WallType != 0 ? 8 : 0);
                    ushort frame = JungleField.DesertWallFrame(mask,col,row,wall.WallFrameBits & 3);
                    if (frame != wall.WallFrameBits) Cell(col,row,true).WallFrameBits = frame;
                }
            return true;
        }

        private static void CopyAshTreeColor(ref TileSnapshot target, TileSnapshot source)
        {
            target.TileColor = source.TileColor;
            target.FullbrightBlock = source.FullbrightBlock;
            target.InvisibleBlock = source.InvisibleBlock;
        }
    }
}
