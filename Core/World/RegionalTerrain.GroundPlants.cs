using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool PreparePlantPlacement((int X, int Y) anchor, ushort type)
        {
            (int x, int y) = anchor;
            TileSnapshot before = Cell(x, y);
            bool valid = (before.LiquidAmount == 0 && !before.CheckingLiquid || type is not (3 or 24 or 27 or 32 or 51 or 69 or 72 or 201 or 352 or 637 or 656)) && (!before.HasTile || before.TileType != 488);
            if (valid && _settings.DecorationRules.ResetsPlacementFrame[type] && (!before.HasTile || !_settings.StructureRules.IsFrameImportant(before.TileType)))
            {
                ref TileSnapshot tile = ref Cell(x, y, true);
                tile.HalfBlock = false;
                tile.FrameX = tile.FrameY = 0;
            }
            return valid;
        }

        private void FrameDecorationSquare(int x, int y, bool resetFrame = true)
        {
            for (int col = x - 1; col <= x + 1; col++)
            for (int row = y - 1; row <= y + 1; row++)
            {
                if (col <= 5 || row <= 5 || col >= _settings.Width - 5 || row >= _settings.Height - 5) continue;
                FrameDecorationTile(col, row, resetFrame && col == x && row == y);
            }
        }

        private void GenerateWeeds(bool halloween)
        {
            if (halloween)
            {
                for (int i = 40; i < _settings.Width - 40; i++)
                {
                    for (int j = 50; (double)j < _region._worldSurface; j++)
                    {
                        if (Cell(i, j).HasTile && Cell(i, j).TileType == 2 && _random.Next(15) == 0)
                        {
                            PlacePumpkin(i, j - 1);
                            int num = _random.Next(5);
                            for (int k = 0; k < num; k++)
                            {
                                GrowPumpkin(i, j - 1, 254);
                            }
                        }
                    }
                }
            }
            for (int x = 0; x < _settings.Width; x++)
            {
                (int columnSlot, int columnOffset) = _columnIndex[x];
                for (int y = 1; y < _settings.Height;)
                {
                    (int rowSlot, int rowOffset) = _rowIndex[y];
                    JungleBlock block = _blocks[columnSlot + rowSlot] ??= LoadInput(_geometry.GetChunkCoord(x, y));
                    int length = Math.Min(_geometry.Height - rowOffset, _settings.Height - y);
                    ReadOnlySpan<TileSnapshot> column = block.Tiles.AsSpan(columnOffset + rowOffset, length);
                    foreach (ref readonly TileSnapshot ground in column)
                    {
                        ushort plant = 0;
                        if (ground.HasTile) plant = ground.TileType switch { 2 => 3, 23 => 24, 199 => 201, 633 => 637, _ => 0 };
                        if (plant != 0 && !ground.Inactive && !Cell(x, y - 1).HasTile)
                        {
                            PlaceGroundPlant((x, y - 1), plant);
                            if (plant == 3) CopyAshTreeColor(ref Cell(x, y - 1, true), ground);
                        }
                        y++;
                    }
                }
            }
        }

        private void PlacePumpkin(int x, int superY)
        {
            ushort num = 254;
            int num2 = _random.Next(6) * 36;
            if (x < 5 || x > _settings.Width - 5 || superY < 5 || superY > _settings.Height - 5)
            {
                return;
            }
            bool flag = true;
            for (int i = x - 1; i < x + 1; i++)
            {
                for (int j = superY - 1; j < superY + 1; j++)
                {
                    if (Cell(i, j).HasTile && Cell(i, j).TileType != 3 && Cell(i, j).TileType != 73 && Cell(i, j).TileType != 113 && Cell(i, j).TileType != 110 && (Cell(i, j).TileType != 185 || Cell(i, j).FrameY != 0))
                    {
                        flag = false;
                    }
                    if (Cell(i, j).LiquidAmount > 0)
                    {
                        flag = false;
                    }
                }
                if (!DecorationSolid(i, superY + 1) || !_settings.DecorationRules.SupportsPumpkin(num, Cell(i, superY + 1).TileType) || _settings.DecorationRules.GolfGrass[Cell(i, superY + 1).TileType])
                {
                    flag = false;
                }
            }
            if (flag)
            {
                Cell(x - 1, superY - 1, true).HasTile = true;
                Cell(x - 1, superY - 1, true).FrameY = (short)num2;
                Cell(x - 1, superY - 1, true).FrameX = 0;
                Cell(x - 1, superY - 1, true).TileType = num;
                Cell(x, superY - 1, true).HasTile = true;
                Cell(x, superY - 1, true).FrameY = (short)num2;
                Cell(x, superY - 1, true).FrameX = 18;
                Cell(x, superY - 1, true).TileType = num;
                Cell(x - 1, superY, true).HasTile = true;
                Cell(x - 1, superY, true).FrameY = (short)(num2 + 18);
                Cell(x - 1, superY, true).FrameX = 0;
                Cell(x - 1, superY, true).TileType = num;
                Cell(x, superY, true).HasTile = true;
                Cell(x, superY, true).FrameY = (short)(num2 + 18);
                Cell(x, superY, true).FrameX = 18;
                Cell(x, superY, true).TileType = num;
            }
        }

        private void GrowPumpkin(int i, int j, int type)
        {
            bool flag = false;
            int num = j;
            ref TileSnapshot tile = ref Cell(i, j, true);
            int num2;
            for (num2 = tile.FrameY / 18; num2 > 1; num2 -= 2)
            {
            }
            num -= num2;
            tile = ref Cell(i, j, true);
            int num3 = tile.FrameX / 18;
            int num4 = 0;
            while (num3 > 1)
            {
                num3 -= 2;
                num4++;
            }
            num3 = i - num3;
            int num5 = num4 * 36;
            if (num4 >= 4)
            {
                return;
            }
            for (int k = num3; k < num3 + 2; k++)
            {
                for (int l = num; l < num + 2; l++)
                {
                    tile = ref Cell(k, l, true);
                    if (tile.HasTile)
                    {
                        tile = ref Cell(k, l, true);
                        if (tile.TileType == type)
                        {
                            tile = ref Cell(k, l, true);
                            if (tile.FrameX == (k - num3) * 18 + num5)
                            {
                                continue;
                            }
                        }
                    }
                    flag = true;
                }
                if (DecorationSolid(k, num + 2))
                {
                    tile = ref Cell(k, num + 2, true);
                    if (_settings.DecorationRules.SupportsPumpkin(type, tile.TileType))
                    {
                        continue;
                    }
                }
                flag = true;
            }
            if (!flag)
            {
                for (int m = num3; m < num3 + 2; m++)
                {
                    for (int n = num; n < num + 2; n++)
                    {
                        tile = ref Cell(m, n, true);
                        if (tile.TileType == type)
                        {
                            tile = ref Cell(m, n, true);
                            if (tile.HasTile)
                            {
                                tile = ref Cell(m, n, true);
                                tile.FrameX += 36;
                            }
                        }
                    }
                }
            }
        }

        private static readonly int[] PlanterFrames = { 6, 7, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 24, 27, 30, 33, 36, 39, 42 };


        private static readonly int[] GrassFlowerFrames = { 6, 7, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 };


        private static readonly int[] CrimsonFlowerFrames = { 6, 7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20, 21, 22 };


        private static readonly int[] AshFlowerFrames = { 6, 7, 8, 9, 10 };


        private void PlaceGroundPlant((int X, int Y) anchor, ushort num)
        {
                    (int i, int j) = anchor;
                    if (!PreparePlantPlacement(anchor, num)) return;
                    ref TileSnapshot tile = ref Cell(i, j, true);
                    if (j >= 1 && !Cell(i, j + 1).HalfBlock && Cell(i, j + 1).Slope == 0)
                    {
                        if (num == 24 && _random.Next(13) == 0)
                        {
                            tile.HasTile = true;
                            tile.TileType = 32;
                            FrameGroundPlantPlacement(i, j);
                        }
                        else if (num == 201 && _random.Next(13) == 0)
                        {
                            tile.HasTile = true;
                            tile.TileType = 352;
                            FrameGroundPlantPlacement(i, j);
                        }
                        else if (Cell(i, j + 1).TileType == 78 || Cell(i, j + 1).TileType == 380 || Cell(i, j + 1).TileType == 579)
                        {
                            tile.HasTile = true;
                            tile.TileType = (ushort)num;
                            int num3 = PlanterFrames[_random.Next(PlanterFrames.Length)];
                            switch (num3)
                            {
                            case 21:
                            case 24:
                            case 27:
                            case 30:
                            case 33:
                            case 36:
                            case 39:
                            case 42:
                                num3 += _random.Next(3);
                                break;
                            }
                            tile.FrameX = (short)(num3 * 18);
                        }
                        else if (tile.WallType >= 0 && _settings.DecorationRules.PlantWalls[tile.WallType] && Cell(i, j + 1).WallType >= 0 && Cell(i, j + 1).WallType < _settings.DecorationRules.PlantWalls.Length && _settings.DecorationRules.PlantWalls[Cell(i, j + 1).WallType])
                        {
                            if (_random.Next(50) == 0 || ((num == 24 || num == 201) && _random.Next(40) == 0))
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                if (num == 201)
                                {
                                    tile.FrameX = 270;
                                }
                                else
                                {
                                    tile.FrameX = 144;
                                }
                            }
                            else if (_random.Next(35) == 0 || (Cell(i, j).WallType >= 63 && Cell(i, j).WallType <= 70))
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                int num4 = GrassFlowerFrames[_random.Next(GrassFlowerFrames.Length)];
                                if (num == 201)
                                {
                                    num4 = CrimsonFlowerFrames[_random.Next(CrimsonFlowerFrames.Length)];
                                }
                                if (num == 637)
                                {
                                    num4 = AshFlowerFrames[_random.Next(AshFlowerFrames.Length)];
                                }
                                tile.FrameX = (short)(num4 * 18);
                            }
                            else
                            {
                                tile.HasTile = true;
                                tile.TileType = (ushort)num;
                                tile.FrameX = (short)(_random.Next(6) * 18);
                            }
                        }
                    }
                    if (tile.HasTile) FrameGroundPlantPlacement(i, j);
                }

        private void FrameGroundPlantPlacement(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                {
                    if (!InsideDecorationRegion(col, row, 6)) continue;
                    if (_version == ChunkGenerator.RegionalWeedsVersion && Cell(col, row) is { HasTile: true, TileType: TileID.LargePiles2 })
                    {
                        if (_lateSolid.Length == 0)
                        {
                            _lateSolid = (bool[])_settings.ResetSolidity.Clone();
                            _lateSolid[484] = _lateSolid[659] = false;
                            for (int version = ChunkGenerator.RegionalJungleChestsVersion; version < _version; version++)
                                foreach ((ushort type, bool solid) in _region.SolidityChanges(version)) _lateSolid[type] = solid;
                        }
                        // 禁止地形刷帧在 Check3x2 的拆除过程中重新校验同一物件。
                        _destroyObject = true;
                        CheckLargePile(col, row);
                        _destroyObject = false;
                    }
                    FrameDecorationTile(col, row, col == x && row == y);
                }
        }

        private void GenerateWebsAndHoney()
        {
            for (int i = 100; i < _settings.Width - 100; i++)
            {
                int num = (int)_region._worldSurface;
                if (_settings.DontStarve)
                {
                    num = 50;
                }
                for (int j = num; j < _settings.Height - 100; j++)
                {
                    if (Cell(i, j).WallType == 86)
                    {
                        if (Cell(i, j).LiquidAmount > 0)
                        {
                            Cell(i, j, true).LiquidType = (ushort)LiquidID.Honey;
                        }
                        if (_random.Next(3) == 0)
                        {
                            PlaceTight(i, j);
                        }
                    }
                    if (Cell(i, j).WallType == 62)
                    {
                        Cell(i, j, true).LiquidAmount = 0;
                        Cell(i, j, true).LiquidType = (ushort)LiquidID.Water;
                    }
                    if (Cell(i, j).WallType == 62 && !Cell(i, j).HasTile && _random.Next(10) != 0)
                    {
                        int num2 = _random.Next(2, 5);
                        int num3 = i - num2;
                        int num4 = i + num2;
                        int num5 = j - num2;
                        int num6 = j + num2;
                        bool flag = false;
                        for (int k = num3; k <= num4; k++)
                        {
                            for (int l = num5; l <= num6; l++)
                            {
                                if (DecorationSolid(k, l))
                                {
                                    flag = true;
                                    break;
                                }
                            }
                        }
                        if (flag)
                        {
                            if (PreparePlantPlacement((i, j), 51))
                            {
                                ref TileSnapshot web = ref Cell(i, j, true);
                                web.HasTile = true;
                                web.TileType = 51;
                                FrameDecorationSquare(i, j);
                            }
                            FrameDecorationTile(i, j);
                        }
                    }
                }
            }
        }
    }
}
