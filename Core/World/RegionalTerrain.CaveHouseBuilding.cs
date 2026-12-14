using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal abstract partial class RegionalTileField
    {
        private void FrameHouseFurniture(int x, int y, BatchField house)
        {
            TileSnapshot part = Cell(x, y);
            bool statue = part.TileType is 105 or 506;
            bool hanging = part.TileType == 34;
            bool workbench = part.TileType == TileID.WorkBenches;
            bool twoByOneFurniture = workbench || part.TileType == TileID.Anvils;
            bool door = part.TileType == 10, pile = part.TileType == 185;
            (int width, int height) = part.TileType switch
            {
                10 => (1, 3), 34 => (3, 3), 101 => (3, 4), 105 or 506 => (2, 3), TileID.Anvils or TileID.WorkBenches or 185 => (2, 1), _ => (3, 2)
            };
            int baseX = part.FrameX / (width * 18) * width * 18;
            int baseY = part.FrameY / (height * 18) * height * 18;
            int left = x - (part.FrameX - baseX) / 18, top = y - (part.FrameY - baseY) / 18;
            TileSnapshot ceiling = Cell(hanging ? left + 1 : x, top - 1);
            bool valid = !door || ceiling.HasTile && !ceiling.Inactive && !ceiling.HalfBlock && ceiling.Slope == 0 && house.IsCaveFrameSupport(ceiling.TileType);
            if (hanging) valid = ceiling.HasTile && !ceiling.Inactive && house.IsCaveFrameSupport(ceiling.TileType);
            for (int col = left; col < left + width; col++)
            {
                TileSnapshot floor = Cell(col, top + height);
                bool platform = _settings.StructureRules.IsPlatform(floor.TileType);
                if (door) valid &= floor.Slope == 0 && house.IsCaveFrameSupport(floor.TileType);
                valid &= hanging || floor.HasTile && !floor.Inactive && !floor.HalfBlock &&
                    (house.IsCaveFrameSupport(floor.TileType) || platform || workbench && _settings.StructureRules.IsSolidTop(floor.TileType) ||
                        !twoByOneFurniture && floor.TileType is 14 or 16 or 18 or 87 or 88 or 101 or 469) &&
                    (floor.Slope is not (1 or 2) || platform && floor.FrameX / 18 is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
                for (int row = top; row < top + height; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    valid &= twoByOneFurniture
                        ? tile.TileType == part.TileType && tile.FrameX == Cell(left, y).FrameX + (col - left) * 18
                        : tile.HasTile && tile.TileType == part.TileType && (door || tile.FrameX == baseX + (col - left) * 18 && tile.FrameY == baseY + (row - top) * 18);
                }
            }
            if (!valid)
            {
                _destroyObject = true;
                // Check3x2 的移除遍历包含地基行。Check2xX 按行遍历，其余类型按列遍历。
                int rows = width == 3 && height == 2 ? 3 : height;
                for (int index = 0; index < width * rows; index++)
                {
                    int col = left + (statue ? index % width : index / rows);
                    int row = top + (statue ? index / width : index % rows);
                    ref TileSnapshot tile = ref Cell(col, row);
                    if (!tile.HasTile || tile.TileType != part.TileType) continue;
                    // KillTile_MakeTileDust 在专服上也为吊灯的十次碎屑选择各抽一次 genRand。
                    if (hanging)
                        for (int dust = 0; dust < 10; dust++) _random.Next(2);
                    Cell(col, row, true);
                    tile.HasTile = tile.Inactive = tile.HalfBlock = tile.InvisibleBlock = tile.FullbrightBlock = false;
                    tile.TileType = tile.TileFrameNumber = tile.TileColor = 0;
                    tile.FrameX = tile.FrameY = -1;
                    if (_settings.StructureRules.BlocksWaterDrawing(part.TileType)) house.FrameGenerationWall(col, row);
                    for (int i = col - 1; i <= col + 1; i++)
                        for (int j = row - 1; j <= row + 1; j++) Frame(i, j, i == col && j == row);
                }
                _destroyObject = false;
                if (pile || twoByOneFurniture)
                    for (int col = left; col < left + 2; col++)
                        for (int i = col - 1; i <= col + 1; i++)
                            for (int j = y - 1; j <= y + 1; j++) Frame(i, j, i == col && j == y);
                if (!statue && !pile && !door && !twoByOneFurniture)
                    for (int i = left - 1; i < left + 4; i++)
                        for (int j = top - 1; j < top + 4; j++) Frame(i, j);
            }
        }
    }
}
