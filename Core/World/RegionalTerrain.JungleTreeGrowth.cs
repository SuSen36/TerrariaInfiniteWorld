using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateUndergroundTrees(IEnumerable<Point> orderedJungleGrass)
        {
            int top = (int)_region._worldSurface - 1;
            int rows = _settings.Height - 350 - top;
            long cursor = 0;
            foreach (Point p in orderedJungleGrass)
            {
                if (p.Y < top || p.Y >= top + rows) continue;
                long index = (long)p.X * rows + p.Y - top;
                if (index < cursor) throw new ArgumentException(nameof(orderedJungleGrass));
                while (cursor < index) { _random.Next(10); cursor++; }
                if (_random.Next(10) == 0 || _settings.Drunk) GrowUndergroundTree(p.X, p.Y);
                cursor++;
            }
            while (cursor < (long)_settings.Width * rows) { _random.Next(10); cursor++; }
        }
        private bool UndergroundTreeSpaceIsClear(int left, int right, int top, int bottom, int sapling)
        {
            bool clear = left >= 0 && right < _settings.Width && top >= 0 && bottom < _settings.Height;
            for (int x = left; x <= right && clear; x++)
                for (int y = top; y <= bottom; y++)
                {
                    TileSnapshot tile = Cell(x, y);
                    if (!tile.HasTile) continue;
                    if (_settings.StructureRules.IsSapling(tile.TileType)) break;
                    if (!_settings.StructureRules.IgnoresSapling(tile.TileType)) { clear = false; break; }
                }
            return clear;
        }
        private void FrameLateWall(int x, int y)
        {
            TileSnapshot tile = Cell(x,y);
            if (tile.WallType != 0)
            {
                int mask = (Cell(x,y-1).WallType != 0 ? 1 : 0) | (Cell(x-1,y).WallType != 0 ? 2 : 0) |
                    (Cell(x+1,y).WallType != 0 ? 4 : 0) | (Cell(x,y+1).WallType != 0 ? 8 : 0);
                ushort bits = JungleField.DesertWallFrame(mask,x,y,tile.WallFrameBits & 3);
                if (tile.WallFrameBits != bits) Cell(x,y,true).WallFrameBits = bits;
            }
        }
        private void GrowUndergroundTree(int i, int y)
        {
            if (Cell(i, y).TileType != 60 || !(Cell(i, y).HasTile && !Cell(i, y).Inactive) || Cell(i, y).HalfBlock || Cell(i, y).Slope != 0 || Cell(i, y).TileType != 60 || ((!Cell(i - 1, y).HasTile || Cell(i - 1, y).TileType != 60) && (!Cell(i + 1, y).HasTile || Cell(i + 1, y).TileType != 60)))
            {
                return;
            }
            int num = 1;
            int num2 = _random.Next(5, 15);
            int num3 = num2 + 2;
            if (Cell(i, y).TileType == 60)
            {
                num3 += 5;
            }
            if (!UndergroundTreeSpaceIsClear(i - num, i + num, y - num3, y - 1, 20))
            {
                return;
            }
            bool flag = false;
            bool flag2 = false;
            int num4;
            for (int j = y - num2; j < y; j++)
            {
                Cell(i, j, true).TileFrameNumber = (byte)_random.Next(3);
                Cell(i, j, true).HasTile = true;
                Cell(i, j, true).TileType = 5;
                num4 = _random.Next(3);
                int num5 = _random.Next(10);
                if (j == y - 1 || j == y - num2)
                {
                    num5 = 0;
                }
                while (((num5 == 5 || num5 == 7) && flag) || ((num5 == 6 || num5 == 7) && flag2))
                {
                    num5 = _random.Next(10);
                }
                flag = false;
                flag2 = false;
                if (num5 == 5 || num5 == 7)
                {
                    flag = true;
                }
                if (num5 == 6 || num5 == 7)
                {
                    flag2 = true;
                }
                switch (num5)
                {
                case 1:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 0;
                        Cell(i, j, true).FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 0;
                        Cell(i, j, true).FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 0;
                        Cell(i, j, true).FrameY = 110;
                    }
                    break;
                case 2:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 22;
                        Cell(i, j, true).FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 22;
                        Cell(i, j, true).FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 22;
                        Cell(i, j, true).FrameY = 44;
                    }
                    break;
                case 3:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 44;
                        Cell(i, j, true).FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 44;
                        Cell(i, j, true).FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 44;
                        Cell(i, j, true).FrameY = 110;
                    }
                    break;
                case 4:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 22;
                        Cell(i, j, true).FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 22;
                        Cell(i, j, true).FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 22;
                        Cell(i, j, true).FrameY = 110;
                    }
                    break;
                case 5:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 88;
                        Cell(i, j, true).FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 88;
                        Cell(i, j, true).FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 88;
                        Cell(i, j, true).FrameY = 44;
                    }
                    break;
                case 6:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 66;
                        Cell(i, j, true).FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 66;
                        Cell(i, j, true).FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 66;
                        Cell(i, j, true).FrameY = 110;
                    }
                    break;
                case 7:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 110;
                        Cell(i, j, true).FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 110;
                        Cell(i, j, true).FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 110;
                        Cell(i, j, true).FrameY = 110;
                    }
                    break;
                default:
                    if (num4 == 0)
                    {
                        Cell(i, j, true).FrameX = 0;
                        Cell(i, j, true).FrameY = 0;
                    }
                    if (num4 == 1)
                    {
                        Cell(i, j, true).FrameX = 0;
                        Cell(i, j, true).FrameY = 22;
                    }
                    if (num4 == 2)
                    {
                        Cell(i, j, true).FrameX = 0;
                        Cell(i, j, true).FrameY = 44;
                    }
                    break;
                }
                if (num5 == 5 || num5 == 7)
                {
                    Cell(i - 1, j, true).HasTile = true;
                    Cell(i - 1, j, true).TileType = 5;
                    num4 = _random.Next(3);
                    if (_random.Next(3) < 2)
                    {
                        if (num4 == 0)
                        {
                            Cell(i - 1, j, true).FrameX = 44;
                            Cell(i - 1, j, true).FrameY = 198;
                        }
                        if (num4 == 1)
                        {
                            Cell(i - 1, j, true).FrameX = 44;
                            Cell(i - 1, j, true).FrameY = 220;
                        }
                        if (num4 == 2)
                        {
                            Cell(i - 1, j, true).FrameX = 44;
                            Cell(i - 1, j, true).FrameY = 242;
                        }
                    }
                    else
                    {
                        if (num4 == 0)
                        {
                            Cell(i - 1, j, true).FrameX = 66;
                            Cell(i - 1, j, true).FrameY = 0;
                        }
                        if (num4 == 1)
                        {
                            Cell(i - 1, j, true).FrameX = 66;
                            Cell(i - 1, j, true).FrameY = 22;
                        }
                        if (num4 == 2)
                        {
                            Cell(i - 1, j, true).FrameX = 66;
                            Cell(i - 1, j, true).FrameY = 44;
                        }
                    }
                }
                if (num5 != 6 && num5 != 7)
                {
                    continue;
                }
                Cell(i + 1, j, true).HasTile = true;
                Cell(i + 1, j, true).TileType = 5;
                num4 = _random.Next(3);
                if (_random.Next(3) < 2)
                {
                    if (num4 == 0)
                    {
                        Cell(i + 1, j, true).FrameX = 66;
                        Cell(i + 1, j, true).FrameY = 198;
                    }
                    if (num4 == 1)
                    {
                        Cell(i + 1, j, true).FrameX = 66;
                        Cell(i + 1, j, true).FrameY = 220;
                    }
                    if (num4 == 2)
                    {
                        Cell(i + 1, j, true).FrameX = 66;
                        Cell(i + 1, j, true).FrameY = 242;
                    }
                }
                else
                {
                    if (num4 == 0)
                    {
                        Cell(i + 1, j, true).FrameX = 88;
                        Cell(i + 1, j, true).FrameY = 66;
                    }
                    if (num4 == 1)
                    {
                        Cell(i + 1, j, true).FrameX = 88;
                        Cell(i + 1, j, true).FrameY = 88;
                    }
                    if (num4 == 2)
                    {
                        Cell(i + 1, j, true).FrameX = 88;
                        Cell(i + 1, j, true).FrameY = 110;
                    }
                }
            }
            int num6 = _random.Next(3);
            bool flag3 = false;
            bool flag4 = false;
            if ((Cell(i - 1, y).HasTile && !Cell(i - 1, y).Inactive) && !Cell(i - 1, y).HalfBlock && Cell(i - 1, y).Slope == 0 && (Cell(i - 1, y).TileType == 2 || Cell(i - 1, y).TileType == 23 || Cell(i - 1, y).TileType == 60 || Cell(i - 1, y).TileType == 109 || Cell(i - 1, y).TileType == 147 || _settings.StructureRules.SupportsTree(Cell(i - 1, y).TileType)))
            {
                flag3 = true;
            }
            if ((Cell(i + 1, y).HasTile && !Cell(i + 1, y).Inactive) && !Cell(i + 1, y).HalfBlock && Cell(i + 1, y).Slope == 0 && (Cell(i + 1, y).TileType == 2 || Cell(i + 1, y).TileType == 23 || Cell(i + 1, y).TileType == 60 || Cell(i + 1, y).TileType == 109 || Cell(i + 1, y).TileType == 147 || _settings.StructureRules.SupportsTree(Cell(i + 1, y).TileType)))
            {
                flag4 = true;
            }
            if (!flag3)
            {
                if (num6 == 0)
                {
                    num6 = 2;
                }
                if (num6 == 1)
                {
                    num6 = 3;
                }
            }
            if (!flag4)
            {
                if (num6 == 0)
                {
                    num6 = 1;
                }
                if (num6 == 2)
                {
                    num6 = 3;
                }
            }
            if (flag3 && !flag4)
            {
                num6 = 2;
            }
            if (flag4 && !flag3)
            {
                num6 = 1;
            }
            if (num6 == 0 || num6 == 1)
            {
                Cell(i + 1, y - 1, true).HasTile = true;
                Cell(i + 1, y - 1, true).TileType = 5;
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(i + 1, y - 1, true).FrameX = 22;
                    Cell(i + 1, y - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(i + 1, y - 1, true).FrameX = 22;
                    Cell(i + 1, y - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(i + 1, y - 1, true).FrameX = 22;
                    Cell(i + 1, y - 1, true).FrameY = 176;
                }
            }
            if (num6 == 0 || num6 == 2)
            {
                Cell(i - 1, y - 1, true).HasTile = true;
                Cell(i - 1, y - 1, true).TileType = 5;
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(i - 1, y - 1, true).FrameX = 44;
                    Cell(i - 1, y - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(i - 1, y - 1, true).FrameX = 44;
                    Cell(i - 1, y - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(i - 1, y - 1, true).FrameX = 44;
                    Cell(i - 1, y - 1, true).FrameY = 176;
                }
            }
            num4 = _random.Next(3);
            switch (num6)
            {
            case 0:
                if (num4 == 0)
                {
                    Cell(i, y - 1, true).FrameX = 88;
                    Cell(i, y - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(i, y - 1, true).FrameX = 88;
                    Cell(i, y - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(i, y - 1, true).FrameX = 88;
                    Cell(i, y - 1, true).FrameY = 176;
                }
                break;
            case 1:
                if (num4 == 0)
                {
                    Cell(i, y - 1, true).FrameX = 0;
                    Cell(i, y - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(i, y - 1, true).FrameX = 0;
                    Cell(i, y - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(i, y - 1, true).FrameX = 0;
                    Cell(i, y - 1, true).FrameY = 176;
                }
                break;
            case 2:
                if (num4 == 0)
                {
                    Cell(i, y - 1, true).FrameX = 66;
                    Cell(i, y - 1, true).FrameY = 132;
                }
                if (num4 == 1)
                {
                    Cell(i, y - 1, true).FrameX = 66;
                    Cell(i, y - 1, true).FrameY = 154;
                }
                if (num4 == 2)
                {
                    Cell(i, y - 1, true).FrameX = 66;
                    Cell(i, y - 1, true).FrameY = 176;
                }
                break;
            }
            if (_random.Next(8) != 0)
            {
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(i, y - num2, true).FrameX = 22;
                    Cell(i, y - num2, true).FrameY = 198;
                }
                if (num4 == 1)
                {
                    Cell(i, y - num2, true).FrameX = 22;
                    Cell(i, y - num2, true).FrameY = 220;
                }
                if (num4 == 2)
                {
                    Cell(i, y - num2, true).FrameX = 22;
                    Cell(i, y - num2, true).FrameY = 242;
                }
            }
            else
            {
                num4 = _random.Next(3);
                if (num4 == 0)
                {
                    Cell(i, y - num2, true).FrameX = 0;
                    Cell(i, y - num2, true).FrameY = 198;
                }
                if (num4 == 1)
                {
                    Cell(i, y - num2, true).FrameX = 0;
                    Cell(i, y - num2, true).FrameY = 220;
                }
                if (num4 == 2)
                {
                    Cell(i, y - num2, true).FrameX = 0;
                    Cell(i, y - num2, true).FrameY = 242;
                }
            }
            for (int col = i - 3; col <= i + 3; col++)
                        for (int row = y - num2 - 2; row <= y + 2; row++)
                        {
                            ref TileSnapshot segment = ref Cell(col, row);
                            if (segment.HasTile && _settings.StructureRules.IsFrameImportant(segment.TileType) && segment.LiquidAmount > 0 && !segment.CheckingLiquid && !BlocksQuickWater(segment) && LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit) QueueFrameLiquid(col,row);
                    if (!segment.HasTile || !_settings.StructureRules.IsFrameImportant(segment.TileType)) Frame(col,row,frameLiquidReaction:true);
                            else if (segment.TileType == 5 && segment.TileFrameNumber < 3)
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
                                    if (!ground.HasTile || !_settings.StructureRules.SupportsTree(ground.TileType) || !trunk.HasTile || trunk.TileType != 5)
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
                            FrameLateWall(col,row);
                    }
        }
    }
}
