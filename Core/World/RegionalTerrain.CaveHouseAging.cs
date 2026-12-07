using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void AgeCaveHouseRoom(Rectangle room, CaveHouseMaterial material, HouseStyle style)
        {

            if (material == CaveHouseMaterial.Wood)
            {
                for (int i = 0; i < room.Width * room.Height / 16; i++)
                {
                    int x = room.X + _random.Next(1, room.Width - 1);
                    int y = room.Y + _random.Next(1, room.Height - 1);
                    Visit(new(x, y, 2, 2), 0.5, 0.3, (col, row) =>
                    {
                        if (Cell(col, row).HasTile) return;
                        Cell(col, row, true).WallType = 0;
                        SetHouseTile(new(col, row), 51);
                    });
                }
                Visit(room, 0.85, 0.3, (x, y) =>
                {
                    TileSnapshot tile = Cell(x, y);
                    if (tile.WallType == style.Wall && !(tile.HasTile && tile.TileType is 245 or 246 or 240 or 241 or 242)) WearWall(x, y, 2);
                });
                Visit(room, 0.95, -1, (x, y) =>
                {
                    if (Cell(x, y).HasTile && Cell(x, y).TileType is 30 or 321 or 158) ClearHouseBlock(x, y);
                });
            }
            else
            {
                ushort first = material switch { CaveHouseMaterial.Jungle => 60, CaveHouseMaterial.Ice => 161, CaveHouseMaterial.Mushroom => 70, CaveHouseMaterial.Desert => 396, CaveHouseMaterial.Granite => 368, _ => 367 };
                double skip = material switch { CaveHouseMaterial.Mushroom => 0.7, CaveHouseMaterial.Desert => 0.8, _ => 0.6 };
                double blotch = material switch { CaveHouseMaterial.Mushroom => 0.5, CaveHouseMaterial.Desert => 0.2, _ => 0.6 };
                Visit(room, skip, blotch, (x, y) =>
                {
                    if (!Cell(x, y).HasTile || Cell(x, y).TileType != style.Tile) return;
                    SetHouseTile(new(x, y), first);
                    if (material is CaveHouseMaterial.Ice or CaveHouseMaterial.Jungle or CaveHouseMaterial.Desert && _random.NextDouble() >= (material == CaveHouseMaterial.Desert ? 0.5 : 0.8))
                        SetHouseTile(new(x, y), material == CaveHouseMaterial.Desert ? (ushort)397 : material == CaveHouseMaterial.Ice ? (ushort)147 : (ushort)59);
                });
                foreach (int row in new[] { room.Top, room.Bottom - 1 })
                    Visit(new(room.Left + 1, row, room.Width - 2, 1), material is CaveHouseMaterial.Desert or CaveHouseMaterial.Jungle or CaveHouseMaterial.Ice ? 0.5 : material == CaveHouseMaterial.Mushroom ? 0.6 : 0.8, -1, (x, y) =>
                    {
                        TileSnapshot support = Cell(x, y);
                        if (!support.HasTile || support.TileType != first && !(material == CaveHouseMaterial.Desert && support.TileType == 397)) return;
                        y += material == CaveHouseMaterial.Mushroom ? -1 : 1;
                        if (material == CaveHouseMaterial.Jungle && !Cell(x, y).HasTile)
                        {
                            int length = _random.Next(3, room.Height + 1);
                            for (int j = 0; j < length && !Cell(x, y + j).HasTile; j++)
                            {
                                ref TileSnapshot vine = ref Cell(x, y + j, true);
                                vine.TileType = 62;
                                vine.HasTile = true;
                            }
                        }
                        else if (material == CaveHouseMaterial.Mushroom && !Cell(x, y).HasTile)
                        {
                            ref TileSnapshot mushroom = ref Cell(x, y, true);
                            mushroom.WallType = 0;
                            mushroom.WallFrameBits &= 3;
                            mushroom.TileType = 71;
                            mushroom.HasTile = true;
                            mushroom.FrameX = mushroom.FrameY = 0;
                            mushroom.TileColor = mushroom.WallColor = mushroom.Slope = mushroom.LiquidAmount = 0;
                            mushroom.HalfBlock = mushroom.CheckingLiquid = mushroom.InvisibleBlock = mushroom.InvisibleWall = mushroom.FullbrightBlock = mushroom.FullbrightWall = false;
                            mushroom.LiquidKind = LiquidKind.Water;
                        }
                        else if (material is not (CaveHouseMaterial.Mushroom or CaveHouseMaterial.Jungle) && Cell(x, y).LiquidKind != LiquidKind.Shimmer)
                        {
                            PlaceStoneDecoration(x, y, _random.Next(2) == 0, _random.Next(3));
                            if (Cell(x, y).TileType == 165) CheckStoneDecoration(x, y);
                        }
                    });
                Visit(room, material == CaveHouseMaterial.Desert ? 0.8 : 0.85, material == CaveHouseMaterial.Ice ? 0.8 : 0.3, (x, y) =>
                {
                    TileSnapshot tile = Cell(x, y);
                    if (material == CaveHouseMaterial.Mushroom) Cell(x, y, true).WallType = 0;
                    else if (material == CaveHouseMaterial.Ice) { if (!(tile.HasTile && tile.TileType is 245 or 246 or 240 or 241 or 242)) WearWall(x, y, 40); }
                    else if (material != CaveHouseMaterial.Desert || tile.WallType == style.Wall)
                        PlaceHouseWall(new(x, y), material switch { CaveHouseMaterial.Desert => (ushort)216, CaveHouseMaterial.Granite => (ushort)180, CaveHouseMaterial.Jungle => (ushort)64, _ => (ushort)178 });
                });
            }

            void WearWall(int x, int y, ushort surfaceWall)
            {
                if (room.Y > _region._worldSurface)
                {
                    Cell(x, y, true).WallType = 0;
                    SquareWallFrame(x + 1, y);
                    SquareWallFrame(x - 1, y);
                    SquareWallFrame(x, y + 1);
                    SquareWallFrame(x, y - 1);
                }
                else PlaceHouseWall(new(x, y), surfaceWall);
            }

            void Visit(Rectangle area, double failureChance, double blotchChance, Action<int, int> apply)
            {
                for (int x = area.Left; x < area.Right; x++)
                    for (int y = area.Top; y < area.Bottom; y++)
                    {
                        if (_random.NextDouble() < failureChance) continue;
                        int left = 0, right = 0, top = 0, bottom = 0;
                        if (blotchChance >= 0)
                        {
                            _random.NextDouble();
                            if (_random.NextDouble() < blotchChance)
                            {
                                left = _random.Next(-1, 1);
                                right = _random.Next(2);
                                top = _random.Next(-1, 1);
                                bottom = _random.Next(2);
                            }
                        }
                        for (int col = left; col <= right; col++)
                            for (int row = top; row <= bottom; row++) apply(x + col, y + row);
                    }
            }
        }
    }
}
