using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateWetJungle()
        {
            for (int x = 0; x < _settings.Width; x++)
            {
                for (int y = _region._surfaceLow; y < _region._worldSurface - 1; y++)
                {
                    ref TileSnapshot surface = ref Cell(x, y);
                    if (!surface.HasTile) continue;
                    if (surface.TileType == 60)
                    {
                        for (int row = y - 1; row >= y - 2; row--)
                        {
                            ref TileSnapshot liquid = ref Cell(x, row);
                            if (liquid.LiquidAmount == byte.MaxValue && liquid.LiquidKind != LiquidKind.None) continue;
                            Cell(x, row, true);
                            liquid.LiquidAmount = byte.MaxValue;
                            if (liquid.LiquidKind == LiquidKind.None) liquid.LiquidKind = LiquidKind.Water;
                        }
                    }
                    break;
                }
            }
        }
    }
}
