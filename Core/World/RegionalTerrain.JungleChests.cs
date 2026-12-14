using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly List<(GlobalTilePosition Center, GlobalTilePosition TopLeft, int Width, int Height)> JungleHuts = new();

    private sealed partial class BatchField
    {
        internal List<Point> JungleChestCenters { get; } = new();

        private bool CanPlaceJungleStructure(Rectangle area, int padding)
        {
            Rectangle search = Rectangle.Inflate(area, padding, padding);
            bool allowed = search.Left >= 0 && search.Top >= 0 && search.Right < _settings.Width && search.Bottom < _settings.Height;
            foreach (BatchField prior in _region._batch.OfType<BatchField>())
            {
                if (!allowed) break;
                if (!prior.ShimmerCenter.HasValue && prior.HiveOrigins.Count == 0 && prior.JungleChestCenters.Count == 0) continue;
                foreach (Rectangle occupied in prior.Structures)
                    if (search.IntersectsWith(occupied)) { allowed = false; break; }
            }
            foreach (Rectangle occupied in Structures)
                if (search.IntersectsWith(occupied)) { allowed = false; break; }
            for (int col = search.Left; allowed && col < search.Right; col++)
                for (int row = search.Top; allowed && row < search.Bottom; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    allowed = !tile.HasTile || tile.TileType is not (225 or 41 or 481 or 43 or 482 or 44 or 483 or 226 or 203 or 112 or 25 or 70 or 151 or 21 or 31 or 467 or 12 or 665 or 639);
                }
            return allowed;
        }

        private void GenerateJungleChests(ushort hutMaterial)
        {
            long regionStart = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            int x = _random.Next(40, _settings.Width - 40);
            int y = _random.Next((int)(_region._worldSurface + _region._rockLayer) / 2, _settings.Height - 400);
            double roomCount = _random.Next(7, 12);
            roomCount *= (double)_settings.Width / 4200.0;
            int attempts = 0;
            Rectangle area = default;
            for (int i = 0; (double)i < roomCount; i++)
            {
                bool retry = true;
                while (retry)
                {
                    attempts++;
                    x = _random.Next(40, _settings.Width / 2 - 40);
                    if (_settings.DungeonSide < 0)
                    {
                        x += _settings.Width / 2;
                    }
                    y = _random.Next((int)(_region._worldSurface + _region._rockLayer) / 2, _settings.Height - 400);
                    int halfWidth = _random.Next(2, 4);
                    int halfHeight = _random.Next(2, 4);
                    area = new Rectangle(x - halfWidth - 1, y - halfHeight - 1, halfWidth + 1, halfHeight + 1);
                    if (Cell(x, y).TileType == 60)
                    {
                        int clearance = 30;
                        retry = false;
                        for (int j = x - clearance; j < x + clearance; j += 3)
                        {
                            for (int k = y - clearance; k < y + clearance; k += 3)
                            {
                                TileSnapshot tile = Cell(j, k);
                                if (tile.HasTile && (tile.TileType == 225 || tile.TileType == 229 || tile.TileType == 226 || tile.TileType == 119 || tile.TileType == 120))
                                {
                                    retry = true;
                                }
                                if (tile.WallType == 86 || tile.WallType == 87)
                                {
                                    retry = true;
                                }
                            }
                        }
                        if (!CanPlaceJungleStructure(area, 1))
                        {
                            retry = true;
                        }
                    }
                    if (!retry)
                    {
                        ushort wall = 0;
                        if (hutMaterial == 119)
                        {
                            wall = 23;
                        }
                        else if (hutMaterial == 120)
                        {
                            wall = 24;
                        }
                        else if (hutMaterial == 158)
                        {
                            wall = 42;
                        }
                        else if (hutMaterial == 175)
                        {
                            wall = 45;
                        }
                        else if (hutMaterial == 45)
                        {
                            wall = 10;
                        }
                        for (int l = x - halfWidth - 1; l <= x + halfWidth + 1; l++)
                        {
                            for (int m = y - halfHeight - 1; m <= y + halfHeight + 1; m++)
                            {
                                {
                                    ref TileSnapshot editedTile = ref Cell(l, m, true);
                                    editedTile.HasTile = true;
                                    editedTile.TileType = hutMaterial;
                                    editedTile.LiquidAmount = 0;
                                    if (editedTile.LiquidType == LiquidID.Lava) editedTile.LiquidType = (ushort)LiquidID.Water;
                                }
                            }
                        }
                        for (int n = x - halfWidth; n <= x + halfWidth; n++)
                        {
                            for (int num9 = y - halfHeight; num9 <= y + halfHeight; num9++)
                            {
                                ref TileSnapshot editedTile = ref Cell(n, num9, true);
                                editedTile.HasTile = false;
                                editedTile.WallType = wall;
                            }
                        }
                        bool placedTorch = false;
                        int torchAttempts = 0;
                        while (!placedTorch && torchAttempts < 100)
                        {
                            torchAttempts++;
                            int torchX = _random.Next(x - halfWidth, x + halfWidth + 1);
                            int torchY = _random.Next(y - halfHeight, y + halfHeight - 2);
                            ref TileSnapshot torch = ref Cell(torchX, torchY, true);
                            if (torch.CheckingLiquid) continue;
                            torch.HalfBlock = false;
                            torch.FrameX = 0;
                            torch.HasTile = true;
                            torch.TileType = 4;
                            torch.FrameY = 66;
                            FrameJungleNeighbors(torchX, torchY);
                            torch.FrameX = (short)(SolidJungleCell(torchX, torchY + 1) ? 0 : SolidJungleCell(torchX - 1, torchY) ? 22 : SolidJungleCell(torchX + 1, torchY) ? 44 : 0);
                            FrameJungleNeighbors(torchX, torchY);
                            if (Cell(torchX, torchY).TileType == 4)
                            {
                                placedTorch = true;
                            }
                        }
                        for (int num13 = x - halfWidth - 1; num13 <= x + halfWidth + 1; num13++)
                        {
                            for (int num14 = y + halfHeight - 2; num14 <= y + halfHeight; num14++)
                            {
                                Cell(num13, num14, true).HasTile = false;
                            }
                        }
                        for (int num15 = x - halfWidth - 1; num15 <= x + halfWidth + 1; num15++)
                        {
                            for (int num16 = y + halfHeight - 2; num16 <= y + halfHeight - 1; num16++)
                            {
                                Cell(num15, num16, true).HasTile = false;
                            }
                        }
                        for (int column = x - halfWidth - 1; column <= x + halfWidth + 1; column++)
                        {
                            int remainingMud = 4;
                            int row = y + halfHeight + 2;
                            while (!Cell(column, row).HasTile && row < _settings.Height && remainingMud > 0)
                            {
                                {
                                    ref TileSnapshot editedTile = ref Cell(column, row, true);
                                    editedTile.HasTile = true;
                                    editedTile.TileType = 59;
                                }
                                row++;
                                remainingMud--;
                            }
                        }
                        halfWidth -= _random.Next(1, 3);
                        int roofY = y - halfHeight - 2;
                        while (halfWidth > -1)
                        {
                            for (int num21 = x - halfWidth - 1; num21 <= x + halfWidth + 1; num21++)
                            {
                                ref TileSnapshot editedTile = ref Cell(num21, roofY, true);
                                editedTile.HasTile = true;
                                editedTile.TileType = hutMaterial;
                            }
                            halfWidth -= _random.Next(1, 3);
                            roofY--;
                        }
                        JungleChestCenters.Add(new Point(x, y));
                        Structures.Add(area);
                        _region.JungleHuts.Add((new(checked(regionStart + x), y), new(checked(regionStart + area.Left), area.Top), area.Width, area.Height));

                        attempts = 0;
                    }
                    else if (attempts > _settings.Width * 10)
                    {
                        i++;
                        attempts = 0;
                        break;
                    }
                }
            }

        }
    }
}
