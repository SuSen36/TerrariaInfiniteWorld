using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {

        public void FramePlantPlacementWithPots(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                {
                    if (!InsideDecorationRegion(col, row, 6)) continue;
                    FrameDecorationTile(col, row, col == x && row == y);
                    if (Cell(col, row) is { HasTile: true, TileType: TileID.Pots }) CheckPlantPlacementPot(col, row);
                }
        }

        private void CheckPlantPlacementPot(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int left = x - part.FrameX / 18 % 2, top = y - part.FrameY / 18 % 2;
            int style = part.FrameY / 36;
            bool intact = true;
            for (int col = left; col < left + 2 && intact; col++)
            {
                TileSnapshot ground = Cell(col, top + 2);
                bool platform = _settings.DecorationRules.Platforms[ground.TileType];
                intact = ground.HasTile && !ground.Inactive && !ground.HalfBlock &&
                    (ground.Slope == 0 || platform && ground.Slope is 1 or 2) && (platform || DecorationMaterialSolid(ground.TileType));
                for (int row = top; row < top + 2 && intact; row++)
                {
                    TileSnapshot piece = Cell(col, row);
                    intact = piece.HasTile && piece.TileType == TileID.Pots && piece.FrameX / 18 % 2 == col - left &&
                        piece.FrameY == style * 36 + (row - top) * 18;
                }
            }
            if (!intact)
            {
                for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                        if (Cell(col, row) is { HasTile: true, TileType: TileID.Pots }) KillDecorationTile(col, row);
                // 原版专服在跳过碎片生成前仍会抽取这些样式的随机数。
                if (style is >= 25 and <= 30)
                {
                    int first = style < 28 ? 217 : 315, end = style < 28 ? 220 : 317;
                    _random.Next(first, end);
                    _random.Next(first, end);
                }
                else if (style is >= 31 and <= 33)
                    for (int pieces = _random.Next(2, 5); pieces > 0; pieces--) _random.Next(6);
            }
        }
    }
}
