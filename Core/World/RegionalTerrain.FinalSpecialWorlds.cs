using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void FinishNoTraps()
        {
            _lateSolid[138] = false;
            for (int i = 50; i < _settings.Width - 50; i++)
            {
                for (int j = 50; j < _settings.Height - 50; j++)
                {
                    bool crystal = _random.Next(5) == 0;
                    if (!_region._finalPassIndex!.Has(FinalMask.Special, i, j)) continue;
                    if (crystal && Cell(i, j).HasTile && Cell(i, j).TileType == 12 && Cell(i, j).FrameX == 0 && Cell(i, j).FrameY == 0)
                    {
                        Cell(i, j, true).TileType = 665;
                        Cell(i, j + 1, true).TileType = 665;
                        Cell(i + 1, j, true).TileType = 665;
                        Cell(i + 1, j + 1, true).TileType = 665;
                    }
                    if (i % 2 != 0 || j % 2 != 0 || !Cell(i, j).HasTile || (Cell(i, j).TileType != 105 && (Cell(i, j).TileType != 467 || (Cell(i, j).FrameX != 144 && Cell(i, j).FrameX != 162))))
                    {
                        continue;
                    }
                    bool flag = false;
                    for (int k = i - 1; k <= i + 1; k++)
                    {
                        for (int l = j - 1; l <= j + 1; l++)
                        {
                            if (Cell(k, l).WireRed)
                            {
                                flag = true;
                            }
                        }
                    }
                    if (!flag)
                    {
                        bool flag2 = false;
                        int num = 25;
                        int num2 = -1;
                        int num3 = -1;
                        for (int m = 0; m < num * num; m++)
                        {
                            num2 = _random.Next(i - num, i + num + 1);
                            num3 = _random.Next(j - num, j + num + 1);
                            if (Cell(num2, num3).WireRed)
                            {
                                flag2 = true;
                                break;
                            }
                        }
                        if (flag2)
                        {
                            int num4 = i;
                            int num5 = j;
                            Cell(num4, num5, true).WireRed = true;
                            while (num4 != num2)
                            {
                                if (num4 < num2)
                                {
                                    num4++;
                                }
                                if (num4 > num2)
                                {
                                    num4--;
                                }
                                Cell(num4, num5, true).WireRed = true;
                            }
                            while (num5 != num3)
                            {
                                if (num5 < num3)
                                {
                                    num5++;
                                }
                                if (num5 > num3)
                                {
                                    num5--;
                                }
                                Cell(num4, num5, true).WireRed = true;
                            }
                        }
                        else if (Cell(i, j).TileType == 105)
                        {
                            num = 15;
                            bool flag3 = false;
                            for (int n = 0; n < num * num; n++)
                            {
                                num2 = i + _random.Next(-num, num + 1);
                                num3 = j + _random.Next(-num, num + 1);
                                PlaceTrapObject(num2, num3, 135, _random.Next(2, 4));
                                if (Cell(num2, num3).TileType == 135)
                                {
                                    flag3 = true;
                                    break;
                                }
                            }
                            if (flag3)
                            {
                                int num6 = i;
                                int num7 = j;
                                Cell(num6, num7, true).WireRed = true;
                                while (num6 != num2)
                                {
                                    if (num6 < num2)
                                    {
                                        num6++;
                                    }
                                    if (num6 > num2)
                                    {
                                        num6--;
                                    }
                                    Cell(num6, num7, true).WireRed = true;
                                }
                                while (num7 != num3)
                                {
                                    if (num7 < num3)
                                    {
                                        num7++;
                                    }
                                    if (num7 > num3)
                                    {
                                        num7--;
                                    }
                                    Cell(num6, num7, true).WireRed = true;
                                }
                            }
                        }
                    }
                    if (Cell(i, j).TileType == 467)
                    {
                        int num8 = 8;
                        for (int num9 = 0; num9 < num8 * num8; num9++)
                        {
                            int num10 = i + _random.Next(-num8, num8 + 1);
                            int num11 = j + _random.Next(-num8, num8 + 1);
                            if (Cell(num10, num11).TileType != 0 && Cell(num10, num11).TileType != 1 && !_settings.StructureRules.IsOre(Cell(num10, num11).TileType) && Cell(num10, num11).TileType != 59 && Cell(num10, num11).TileType != 151)
                            {
                                continue;
                            }
                            bool flag4 = true;
                            for (int num12 = num10 - 1; num12 <= num10 + 1; num12++)
                            {
                                for (int num13 = num11 - 1; num13 <= num11 + 1; num13++)
                                {
                                    if (!CoastalSolid(num12, num13))
                                    {
                                        flag4 = false;
                                    }
                                }
                            }
                            if (!flag4)
                            {
                                continue;
                            }
                            Cell(num10, num11, true).TileType = 141;
                            Cell(num10, num11, true).FrameX = (Cell(num10, num11, true).FrameY = 0);
                            Cell(num10, num11, true).Slope = 0;
                            Cell(num10, num11, true).HalfBlock = false;
                            FrameDecorationTile(num10, num11, true);
                            if (Cell(num10, num11).TileType != 141)
                            {
                                continue;
                            }
                            int num14 = i;
                            int num15 = j;
                            Cell(num14, num15, true).WireRed = true;
                            while (num14 != num10)
                            {
                                if (num14 < num10)
                                {
                                    num14++;
                                }
                                if (num14 > num10)
                                {
                                    num14--;
                                }
                                Cell(num14, num15, true).WireRed = true;
                            }
                            while (num15 != num11)
                            {
                                if (num15 < num11)
                                {
                                    num15++;
                                }
                                if (num15 > num11)
                                {
                                    num15--;
                                }
                                Cell(num14, num15, true).WireRed = true;
                            }
                            break;
                        }
                    }
                    else
                    {
                        j++;
                    }
                }
            }
            _lateSolid[138] = true;
            ChangeFinalChestItems(0);
        }

        private void FinishTenthAnniversaryWorld()
        {
            if (!_settings.Remix)
            {
                if (!_settings.Good && !_settings.Drunk)
                {
                    HallowFinalIslands();
                    RefreshFinalIndex();
                }
                PaintTheDungeon(24, 24);
                PaintTheLivingTrees(12, 12);
                PaintTheTemple(10, 5);
                PaintTheClouds(12, 12);
                PaintTheSand(7, 7);
                PaintThePyramids(12, 12);
            }
            PaintTheTrees();
            PaintTheMushrooms();
            if (!_settings.Good)
            {
                for (int i = 50; i < _settings.Width - 50; i++)
                {
                    for (int j = 50; j < _settings.Height - 50; j++)
                    {
                        if (_random.Next(4) == 0 && _region._finalPassIndex!.Has(FinalMask.Special, i, j) && Cell(i, j).HasTile && Cell(i, j).TileType == 138 && Cell(i, j).FrameX == 0 && Cell(i, j).FrameY == 0)
                        {
                            Cell(i, j, true).TileType = 665;
                            Cell(i, j + 1, true).TileType = 665;
                            Cell(i + 1, j, true).TileType = 665;
                            Cell(i + 1, j + 1, true).TileType = 665;
                        }
                    }
                }
            }
            if (!_settings.Good)
            {
                ChangeFinalChestItems(1);
            }
        }

        private void HallowFinalIslands()
        {
            int bottom = FinalCloudBottom();
            for (int x = 20; x <= _settings.Width - 20; x++)
            foreach (int y in _region._finalPassIndex!.Rows(FinalMask.Special, x, 20, bottom))
            {
                if (!Cell(x, y).HasTile || Cell(x, y).TileType != 2) continue;
                if (Cell(x, y - 1).TileType is 596 or 616) KillDecorationTile(x, y - 1);
                for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    ushort wall = tile.WallType switch
                    {
                            63 or 64 or 65 or 66 or 67 or 68 or 69 or 70 or 81 or 264 or 265 or 268 => 70,
                            1 or 61 or 185 or 3 or 28 or 83 or 262 or 274 or 246 or 248 or 269 => 28,
                            216 or 217 or 219 or 218 or 304 or 305 or 307 or 306 => 219,
                            187 or 220 or 222 or 221 or 275 or 308 or 310 or 309 => 222,
                            188 or 192 or 200 or 204 or 212 or 276 or 280 or 288 or 292 or 300 => 200,
                            189 or 193 or 201 or 205 or 213 or 277 or 281 or 289 or 293 or 301 => 201,
                            190 or 194 or 202 or 206 or 214 or 278 or 282 or 290 or 294 or 302 => 202,
                            191 or 195 or 203 or 207 or 215 or 279 or 283 or 291 or 295 or 303 => 203,
                            _ => tile.WallType
                    };
                    if (wall != tile.WallType) { Cell(col, row, true).WallType = wall; SquareWallFrame(col, row); }
                    if (!tile.HasTile) continue;
                    ushort type = tile.TileType switch { 2 or 23 or 199 => 109, 477 => 492, 1 or 25 or 203 => 117, 161 or 163 or 200 => 164,
                        53 or 112 or 234 => 116, 397 or 398 or 399 => 402, 396 or 400 or 401 => 403,
                        _ when _settings.DecorationRules.Moss[tile.TileType] => 117, _ => tile.TileType };
                    if (type != tile.TileType)
                    {
                        TileSnapshot tree = Cell(col, row - 1);
                        if (type is not (402 or 403) && tree.HasTile && tree.TileType is (5 or 72 or 323 or >= 583 and <= 589 or 596 or 616 or 634))
                        {
                            bool valid = tree.TileType switch { 323 => type == 116, 5 or 596 or 616 => type is 109 or 492, _ => false };
                            if (!valid) KillDecorationTile(col, row - 1);
                        }
                        Cell(col, row, true).TileType = type;
                        FrameDecorationSquare(col, row);
                    }
                    else if (type is 32 or 352 or 69 or 655) KillDecorationTile(col, row);
                    if (tile.TileType == 59 && (Cell(col - 1, row).TileType == 109 || Cell(col + 1, row).TileType == 109 || Cell(col, row - 1).TileType == 109 || Cell(col, row + 1).TileType == 109))
                    { Cell(col, row, true).TileType = 0; FrameDecorationSquare(col, row); }
                }
                if (Cell(x, y - 1).TileType is 82 or 83 or 185 or 186 or 187 or 227) KillDecorationTile(x, y - 1);
                if (_random.Next(3) == 0) GrowTree(x, y);
            }
        }

        private void RefreshFinalIndex()
        {
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                JungleBlock? block = _blocks[slot];
                if (block == null || block.Modified.Count == 0) continue;
                ChunkCoord owner = new(checked(_firstChunk + slot / _rows), slot % _rows);
                long left = _geometry.GetChunkStartX(owner);
                int top = _geometry.GetChunkStartY(owner);
                foreach (int index in block.Modified)
                    _region._finalPassIndex!.Observe(checked(left + index / _geometry.Height), top + index % _geometry.Height, block.Tiles[index]);
            }
        }
    }
}
