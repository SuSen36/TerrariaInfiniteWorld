using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateSlush()
        {
            RegionalSnow snow = _region.Snow;
            for (int y = snow.Top; y < snow.Bottom; y++)
            {
                (int left, int right) = snow.Row(y);
                for (int x = Math.Max(0, left); x < Math.Min(right, _settings.Width); x++)
                {
                    // 母本按底层 type 分支，未激活格也保留并转换其材料。
                    switch (Cell(x, y).TileType)
                    {
                        case TileID.Mud when HasSlushGrowth(x, y):
                            break;
                        case TileID.Mud:
                        case TileID.Silt:
                            Cell(x, y, true).TileType = TileID.Slush;
                            break;
                        case TileID.Stone:
                            Cell(x, y, true).TileType = TileID.IceBlock;
                            break;
                    }
                }
            }
        }

        private bool HasSlushGrowth(int x, int y)
        {
            const int radius = 3;
            int colStart = Math.Max(0, x - radius);
            int colEnd = Math.Min(_settings.Width - 1, x + radius);
            int rowStart = Math.Max(0, y - radius);
            int rowEnd = Math.Min(_settings.Height - 1, y + radius);
            bool found = false;
            for (int col = colStart; !found && col <= colEnd; col++)
            {
                for (int row = rowStart; row <= rowEnd; row++)
                {
                    ushort type = Cell(col, row).TileType;
                    found = type is TileID.JungleGrass or TileID.MushroomGrass or TileID.MushroomPlants or TileID.MushroomTrees;
                    if (found) break;
                }
            }
            return found;
        }
    }
}
