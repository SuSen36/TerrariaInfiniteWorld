using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal bool FrameCaveGems { get; set; }

        internal void FrameExposedGem(int x, int y)
        {
            int variant = _random.Next(3) * 18;
            TileSnapshot below = Cell(x, y + 1), left = Cell(x - 1, y), right = Cell(x + 1, y), above = Cell(x, y - 1);
            int basis = Supports(below) && !below.HalfBlock && below.Slope is not (1 or 2) ? 0 : Supports(left) && left.TileType != 10 && !left.HalfBlock && left.Slope is not (1 or 3) ? 108 : Supports(right) && right.TileType != 10 && !right.HalfBlock && right.Slope is not (2 or 4) ? 162 : Supports(above) && above.Slope is not (3 or 4) ? 54 : -1;
            ref TileSnapshot gem = ref Cell(x, y);
            if (basis >= 0 && (gem.FrameY < basis || gem.FrameY > basis + 36)) Cell(x, y, true).FrameY = (short)(basis + variant);

            bool Supports(TileSnapshot support) => support.HasTile && !support.Inactive && SolidGenerationMaterial(support.TileType) && support.TileType != _caveCrackedBrick && support.TileType is not (190 or 192 or 225 or 226);
        }
    }
}
