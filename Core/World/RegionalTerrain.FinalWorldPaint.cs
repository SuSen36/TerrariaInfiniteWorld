using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private int FinalCloudBottom()
        {
            int bottom = 0;
            for (int x = 20; x < _settings.Width - 20; x++)
                foreach (int y in _region._finalPassIndex!.Rows(FinalMask.Cloud, x, Math.Max(bottom,20), _region._worldSurface))
                    if (Cell(x, y).HasTile && _settings.DecorationRules.Clouds[Cell(x, y).TileType]) bottom = y;
            return bottom;
        }

        private void FinishDrunkGen()
        {
            byte color = (byte)_random.Next(13, 25);
            byte b = 16;
            for (int i = 0; i < _settings.Width; i++)
            {
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, 0, _settings.Height))
                {
                    if (!Cell(i, j).HasTile || !(Cell(i, j).TileType is 41 or 43 or 44))
                    {
                        continue;
                    }
                    if (Cell(i, j).TileType == 44)
                    {
                        color = (byte)_random.Next(13, 15);
                        if (_random.Next(2) == 0)
                        {
                            color = (byte)_random.Next(23, 25);
                        }
                    }
                    if (Cell(i, j).TileType == 43)
                    {
                        color = (byte)_random.Next(15, 19);
                    }
                    if (Cell(i, j).TileType == 41)
                    {
                        color = (byte)_random.Next(19, 23);
                    }
                }
            }
            for (int k = 10; k < _settings.Width - 10; k++)
            {
                foreach (int l in _region._finalPassIndex!.Rows(FinalMask.Special, k, 10, _settings.Height - 10))
                {
                    if (Cell(k, l).HasTile && ((Cell(k, l).TileType is 41 or 43 or 44) || (Cell(k, l).TileType is 481 or 482 or 483)))
                    {
                        Cell(k, l, true).TileColor = color;
                    }
                    if (_settings.StructureRules.IsDungeonWall(Cell(k, l).WallType))
                    {
                        Cell(k, l, true).WallColor = 25;
                    }
                    if (Cell(k, l).HasTile)
                    {
                        if (Cell(k, l).TileType == 60)
                        {
                            int num = 1;
                            for (int m = k - num; m <= k + num; m++)
                            {
                                for (int n = l - num; n <= l + num; n++)
                                {
                                    if (Cell(m, n).TileType == 147 || Cell(m, n).TileType == 161)
                                    {
                                        Cell(m, n, true).TileType = 59;
                                    }
                                }
                            }
                        }
                        bool flag2 = false;
                        if (Cell(k, l).TileType == 226)
                        {
                            flag2 = true;
                        }
                        if (Cell(k, l).TileType == 137)
                        {
                            int num2 = Cell(k, l).FrameY / 18;
                            if (num2 >= 1 && num2 <= 4)
                            {
                                flag2 = true;
                            }
                        }
                        if (flag2)
                        {
                            Cell(k, l, true).TileColor = b;
                        }
                    }
                    if (Cell(k, l).WallType == 87)
                    {
                        Cell(k, l, true).WallColor = b;
                    }
                }
            }
            ChangeFinalChestItems(2);
        }

        private void FinishGetGoodWorld()
        {
            int num = FinalCloudBottom();
            byte b = (byte)_random.Next(13, 25);
            for (int k = 0; k < _settings.Width; k++)
            {
                foreach (int l in _region._finalPassIndex!.Rows(FinalMask.Special, k, 0, _settings.Height))
                {
                    if (!Cell(k, l).HasTile || !(Cell(k, l).TileType is 41 or 43 or 44))
                    {
                        continue;
                    }
                    if (Cell(k, l).TileType == 44)
                    {
                        b = (byte)_random.Next(13, 15);
                        if (_random.Next(2) == 0)
                        {
                            b = (byte)_random.Next(23, 25);
                        }
                    }
                    if (Cell(k, l).TileType == 43)
                    {
                        b = (byte)_random.Next(15, 19);
                    }
                    if (Cell(k, l).TileType == 41)
                    {
                        b = (byte)_random.Next(19, 23);
                    }
                }
            }
            for (int m = 0; m < _settings.Width; m++)
            {
                foreach (int n in _region._finalPassIndex!.Rows(FinalMask.Special, m, 5, _settings.Height - 5))
                {
                    if (Cell(m, n).HasTile && ((Cell(m, n).TileType is 41 or 43 or 44) || (Cell(m, n).TileType is 481 or 482 or 483)))
                    {
                        Cell(m, n, true).TileColor = b;
                    }
                    if (_settings.StructureRules.IsDungeonWall(Cell(m, n).WallType))
                    {
                        Cell(m, n, true).WallColor = b;
                    }
                    if (Cell(m, n).HasTile)
                    {
                        bool flag2 = false;
                        if (Cell(m, n).TileType == 226)
                        {
                            flag2 = true;
                        }
                        if (Cell(m, n).TileType == 137)
                        {
                            int num2 = Cell(m, n).FrameY / 18;
                            if (num2 >= 1 && num2 <= 4)
                            {
                                flag2 = true;
                            }
                        }
                        if (flag2)
                        {
                            Cell(m, n, true).TileColor = 17;
                        }
                    }
                    if (Cell(m, n).WallType == 87)
                    {
                        Cell(m, n, true).WallColor = 25;
                    }
                    if (!Cell(m, n).HasTile)
                    {
                        continue;
                    }
                    if (!_settings.Remix && Cell(m, n).TileType == 57 && _random.Next(15) == 0)
                    {
                        if (Cell(m, n - 1).TileType == 57)
                        {
                            Cell(m, n, true).HasTile = false;
                        }
                        Cell(m, n, true).LiquidAmount = byte.MaxValue;
                        Cell(m, n, true).LiquidKind = LiquidKind.Lava;
                    }
                    if (n < num && Cell(m, n).TileType == 2)
                    {
                        if (_settings.Crimson)
                        {
                            Cell(m, n, true).TileType = 199;
                        }
                        else
                        {
                            Cell(m, n, true).TileType = 23;
                        }
                        if (Cell(m, n - 1).TileType == 3)
                        {
                            Cell(m, n - 1, true).HasTile = false;
                        }
                        if (Cell(m, n - 1).TileType == 73)
                        {
                            Cell(m, n - 1, true).HasTile = false;
                        }
                        if (Cell(m, n - 1).TileType == 27)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 596)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 616)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 82)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 83)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 186)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 187)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 185)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                        if (Cell(m, n - 1).TileType == 227)
                        {
                            KillDecorationTile(m, n - 1);
                        }
                    }
                }
            }
            ChangeFinalChestItems(3);
        }

        private void PaintTheDungeon(byte tilePaintColor, byte wallPaintColor)
        {
            for (int i = 0; i < _settings.Width; i++)
            {
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, 0, _settings.Height))
                {
                    if (Cell(i, j).HasTile)
                    {
                        if ((Cell(i, j).TileType is 41 or 43 or 44) || (Cell(i, j).TileType is 481 or 482 or 483))
                        {
                            Cell(i, j, true).TileColor = tilePaintColor;
                        }
                        if (Cell(i, j).TileType == 19)
                        {
                            int num = Cell(i, j).FrameY / 18;
                            if (num >= 6 && num <= 12)
                            {
                                Cell(i, j, true).TileColor = tilePaintColor;
                            }
                        }
                    }
                    if (_settings.StructureRules.IsDungeonWall(Cell(i, j).WallType))
                    {
                        Cell(i, j, true).WallColor = wallPaintColor;
                    }
                }
            }
        }

        private void PaintTheLivingTrees(byte livingTreePaintColor, byte livingTreeWallPaintColor)
        {
            for (int i = 0; i < _settings.Width; i++)
            {
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, 0, _settings.Height))
                {
                    if (Cell(i, j).HasTile)
                    {
                        if (Cell(i, j).WallType == 244)
                        {
                            Cell(i, j, true).TileColor = livingTreePaintColor;
                        }
                        else if (Cell(i, j).TileType == 192 || Cell(i, j).TileType == 191)
                        {
                            Cell(i, j, true).TileColor = livingTreePaintColor;
                        }
                        else if (Cell(i, j).TileType == 52 || Cell(i, j).TileType == 382)
                        {
                            int x = i;
                            int y = j;
                            while (y > 20 && Cell(x, y).HasTile && Cell(x, y).TileType is (52 or 382 or 62 or 115 or 205 or 528 or 636 or 638)) y--;
                            if (Cell(x, y).TileType == 192)
                            {
                                Cell(i, j, true).TileColor = livingTreePaintColor;
                            }
                        }
                        else if (Cell(i, j).TileType == 187)
                        {
                            int num = 0;
                            while (j + num < _settings.Height - 1 && Cell(i, j + num).TileType == 187)
                            {
                                num++;
                            }
                            if (Cell(i, j + num).TileType == 192)
                            {
                                Cell(i, j, true).TileColor = livingTreePaintColor;
                            }
                        }
                    }
                    if (Cell(i, j).WallType == 244)
                    {
                        Cell(i, j, true).WallColor = livingTreeWallPaintColor;
                    }
                }
            }
        }

        private void PaintTheTemple(byte tilePaintColor, byte wallPaintColor)
        {
            for (int i = 0; i < _settings.Width; i++)
            {
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, 0, _settings.Height))
                {
                    if (Cell(i, j).HasTile)
                    {
                        bool flag = false;
                        if (Cell(i, j).TileType == 226)
                        {
                            flag = true;
                        }
                        if (Cell(i, j).TileType == 137)
                        {
                            int num = Cell(i, j).FrameY / 18;
                            if (num >= 1 && num <= 4)
                            {
                                flag = true;
                            }
                        }
                        if (flag)
                        {
                            Cell(i, j, true).TileColor = tilePaintColor;
                        }
                    }
                    if (Cell(i, j).WallType == 87)
                    {
                        Cell(i, j, true).WallColor = wallPaintColor;
                    }
                }
            }
        }

        private void PaintTheClouds(byte tilePaintColor, byte wallPaintColor)
        {
            for (int i = 0; i < _settings.Width; i++)
            {
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, 0, _settings.Height))
                {
                    if (Cell(i, j).HasTile && (Cell(i, j).TileType == 189 || Cell(i, j).TileType == 196 || Cell(i, j).TileType == 460))
                    {
                        Cell(i, j, true).TileColor = tilePaintColor;
                    }
                    if (Cell(i, j).WallType == 73)
                    {
                        Cell(i, j, true).WallColor = wallPaintColor;
                    }
                }
            }
        }

        private void PaintTheSand(byte tilePaintColor, byte wallPaintColor)
        {
            for (int i = 20; i < _settings.Width - 20; i++)
            {
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, 20, _settings.Height - 20))
                {
                    if (Cell(i, j).HasTile && (Cell(i, j).TileType == 53 || Cell(i, j).TileType == 396 || Cell(i, j).TileType == 397))
                    {
                        Cell(i, j, true).TileColor = tilePaintColor;
                        if ((double)j > _region._worldSurface)
                        {
                            if (Cell(i, j - 1).TileType == 165 || Cell(i, j - 1).TileType == 185 || Cell(i, j - 1).TileType == 186 || Cell(i, j - 1).TileType == 187)
                            {
                                Cell(i, j - 1, true).TileColor = tilePaintColor;
                            }
                            if (Cell(i, j - 2).TileType == 165 || Cell(i, j - 2).TileType == 185 || Cell(i, j - 2).TileType == 186 || Cell(i, j - 2).TileType == 187)
                            {
                                Cell(i, j - 2, true).TileColor = tilePaintColor;
                            }
                            if (Cell(i, j + 1).TileType == 165)
                            {
                                Cell(i, j + 1, true).TileColor = tilePaintColor;
                            }
                            if (Cell(i, j + 2).TileType == 165)
                            {
                                Cell(i, j + 2, true).TileColor = tilePaintColor;
                            }
                        }
                    }
                    if (Cell(i, j).WallType == 187 || Cell(i, j).WallType == 216)
                    {
                        Cell(i, j, true).WallColor = tilePaintColor;
                    }
                }
            }
        }

        private void PaintThePyramids(byte tilePaintColor, byte wallPaintColor)
        {
            for (int i = 0; i < _settings.Width; i++)
            {
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, 0, _settings.Height))
                {
                    if (Cell(i, j).HasTile && Cell(i, j).TileType == 151)
                    {
                        Cell(i, j, true).TileColor = tilePaintColor;
                    }
                    if (Cell(i, j).WallType == 34)
                    {
                        Cell(i, j, true).WallColor = wallPaintColor;
                    }
                }
            }
        }

        private void PaintTheTrees()
        {
            int num = 20;
            if (_settings.Remix)
            {
                num = (int)_region._worldSurface;
            }
            byte b = (byte)_random.Next(1, 13);
            bool flag = false;
            for (int i = 20; i < _settings.Width - 20; i++)
            {
                bool flag2 = false;
                foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, num, _settings.Height - 20))
                {
                    if (Cell(i, j).HasTile && (Cell(i, j).TileType == 5 || Cell(i, j).TileType == 323 || Cell(i, j).TileType == 596 || Cell(i, j).TileType == 616))
                    {
                        Cell(i, j, true).TileColor = b;
                        flag2 = true;
                        flag = true;
                    }
                }
                if (flag && !flag2)
                {
                    flag = false;
                    b++;
                    if (b > 12)
                    {
                        b = 1;
                    }
                }
            }
        }

        private void PaintTheMushrooms()
        {
            int num = _settings.Height - 20;
            byte b = (byte)_random.Next(1, 13);
            if (_settings.Remix)
            {
                b = 2;
                num = _settings.Height - 500;
                int num2 = _random.Next(5, 31);
                if (_random.Next(2) == 0)
                {
                    num2 = _random.Next(5, 16);
                }
                for (int i = 20; i < _settings.Width - 20; i++)
                {
                    if (i % num2 == 0)
                    {
                        b++;
                        if (b > 12)
                        {
                            b = 1;
                        }
                    }
                    foreach (int j in _region._finalPassIndex!.Rows(FinalMask.Special, i, _settings.Height - 450, _settings.Height - 20))
                    {
                        if (Cell(i, j).HasTile && (Cell(i, j).TileType == 70 || Cell(i, j).TileType == 578 || Cell(i, j).TileType == 190 || Cell(i, j).TileType == 71 || Cell(i, j).TileType == 528 || (Cell(i, j).TileType == 519 && Cell(i, j).FrameY == 90)))
                        {
                            Cell(i, j, true).TileColor = b;
                        }
                        if (Cell(i, j).WallType == 80 || Cell(i, j).WallType == 74)
                        {
                            Cell(i, j, true).WallColor = b;
                        }
                    }
                }
            }
            b = (byte)_random.Next(1, 13);
            int num3 = 0;
            for (int k = 20; k < _settings.Width - 20; k++)
            {
                foreach (int l in _region._finalPassIndex!.Rows(FinalMask.Special, k, 20, num))
                {
                    if (Cell(k, l).HasTile && (Cell(k, l).TileType == 70 || Cell(k, l).TileType == 578 || Cell(k, l).TileType == 190 || Cell(k, l).TileType == 71 || Cell(k, l).TileType == 528 || (Cell(k, l).TileType == 519 && Cell(k, l).FrameY == 90)))
                    {
                        Cell(k, l, true).TileColor = b;
                        num3 = 10;
                    }
                    if (Cell(k, l).WallType == 80 || Cell(k, l).WallType == 74)
                    {
                        Cell(k, l, true).WallColor = b;
                        num3 = 10;
                    }
                }
                num3--;
                if (num3 == 0)
                {
                    b += (byte)_random.Next(1, 3);
                    if (b > 12)
                    {
                        b = 1;
                    }
                }
            }
        }
    }
}
