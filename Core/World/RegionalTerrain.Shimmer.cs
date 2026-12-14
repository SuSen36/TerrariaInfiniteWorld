using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal GlobalTilePosition? ShimmerPosition { get; set; }

    internal sealed partial class BatchField
    {
        internal Point? ShimmerCenter { get; set; }

        public bool GrowShimmerTree(ushort treeType, int checkedX, int checkedY)
        {
            int i;
            for (i = checkedY; Cell(checkedX, i).TileType == 590; i++)
            {
            }
            if (Cell(checkedX - 1, i - 1).LiquidAmount != 0 || Cell(checkedX, i - 1).LiquidAmount != 0 || Cell(checkedX + 1, i - 1).LiquidAmount != 0)
            {
                return false;
            }
            TileSnapshot tile = Cell(checkedX, i);
            if (!(tile.HasTile && !tile.Inactive) || tile.HalfBlock || tile.Slope != 0)
            {
                return false;
            }
            bool flag = _settings.StructureRules.IsGemTreeWall(Cell(checkedX, i - 1).WallType);
            if (!_settings.StructureRules.IsGemTreeGround(tile.TileType) || !flag)
            {
                return false;
            }
            if ((!Cell(checkedX - 1, i).HasTile || !_settings.StructureRules.IsGemTreeGround(Cell(checkedX - 1, i).TileType)) && (!Cell(checkedX + 1, i).HasTile || !_settings.StructureRules.IsGemTreeGround(Cell(checkedX + 1, i).TileType)))
            {
                return false;
            }
            TileSnapshot cache = tile;

            int num = 2;
            int num2 = _random.Next(7, 13);
            int num3 = num2 + 4;
            if (!ShimmerTreeClear((checkedX - num, checkedX + num), (i - num3, i - 1)))
            {
                return false;
            }
            bool flag2 = false;
            bool flag3 = false;
            int num4;
            for (int j = i - num2; j < i; j++)
            {
                ref TileSnapshot tile2 = ref Cell(checkedX, j, true);
                tile2.TileFrameNumber = (byte)_random.Next(3);
                tile2.HasTile = true;
                tile2.TileType = treeType;
                tile2.TileColor = cache.TileColor;

                tile2.FullbrightBlock = cache.FullbrightBlock;

                tile2.InvisibleBlock = cache.InvisibleBlock;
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
                    tile3.TileType = treeType;
                    tile3.TileColor = cache.TileColor;

                    tile3.FullbrightBlock = cache.FullbrightBlock;

                    tile3.InvisibleBlock = cache.InvisibleBlock;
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
                tile4.TileType = treeType;
                tile4.TileColor = cache.TileColor;

                tile4.FullbrightBlock = cache.FullbrightBlock;

                tile4.InvisibleBlock = cache.InvisibleBlock;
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
            if ((Cell(checkedX - 1, i).HasTile && !Cell(checkedX - 1, i).Inactive) && !Cell(checkedX - 1, i).HalfBlock && Cell(checkedX - 1, i).Slope == 0 && _settings.StructureRules.SupportsTree(Cell(checkedX - 1, i).TileType))
            {
                flag4 = true;
            }
            if ((Cell(checkedX + 1, i).HasTile && !Cell(checkedX + 1, i).Inactive) && !Cell(checkedX + 1, i).HalfBlock && Cell(checkedX + 1, i).Slope == 0 && _settings.StructureRules.SupportsTree(Cell(checkedX + 1, i).TileType))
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
                Cell(checkedX + 1, i - 1, true).TileType = treeType;
                Cell(checkedX + 1, i - 1, true).TileColor = cache.TileColor;

                Cell(checkedX + 1, i - 1, true).FullbrightBlock = cache.FullbrightBlock;

                Cell(checkedX + 1, i - 1, true).InvisibleBlock = cache.InvisibleBlock;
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
                Cell(checkedX - 1, i - 1, true).TileType = treeType;
                Cell(checkedX - 1, i - 1, true).TileColor = cache.TileColor;

                Cell(checkedX - 1, i - 1, true).FullbrightBlock = cache.FullbrightBlock;

                Cell(checkedX - 1, i - 1, true).InvisibleBlock = cache.InvisibleBlock;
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
            if (_version == ChunkGenerator.RegionalStalacVersion)
            {
                RangeFrame(checkedX - 2, i - num2 - 1, checkedX + 2, i + 1);
                return true;
            }
            for (int col = checkedX - 3; col <= checkedX + 3; col++)
                for (int row = i - num2 - 2; row <= i + 2; row++)
                {
                    ref TileSnapshot segment = ref Cell(col, row);
                    if (!segment.HasTile || !_settings.StructureRules.IsFrameImportant(segment.TileType)) Frame(col, row);
                    else if (segment.TileType is >= 583 and <= 589 && segment.TileFrameNumber < 3)
                    {
                        // RangeFrame 的 CheckTreeWithSettings 以已保存的 frameNumber 重选连枝和根部的帧。
                        int fx = segment.FrameX, fy = segment.FrameY;
                        bool fork = fx == 88 && fy is >= 0 and <= 44 || fx == 66 && fy is >= 66 and <= 130 ||
                            fx == 110 && fy is >= 66 and <= 110 || fx == 132 && fy is >= 0 and <= 176;
                        bool root = fx is (0 or 66 or 88) && fy is >= 132 and <= 176;
                        if (fork || root)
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

        private bool ShimmerTreeClear((int Left, int Right) columns, (int Top, int Bottom) rows)
        {
            bool clear = columns.Left >= 0 && columns.Right < _settings.Width && rows.Top >= 0 && rows.Bottom < _settings.Height;
            for (int col = columns.Left; clear && col <= columns.Right; col++)
                for (int row = rows.Top; row <= rows.Bottom; row++)
                {
                    ref TileSnapshot tile = ref Cell(col, row);
                    if (!tile.HasTile) continue;
                    if (_settings.StructureRules.IsSapling(tile.TileType)) break;
                    if (_settings.StructureRules.IgnoresSapling(tile.TileType)) continue;
                    clear = false;
                    break;
                }
            return clear;
        }
    }
}
