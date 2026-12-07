using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateLihzahrdAltars()
        {
            PrepareCoastalFraming();
            GlobalTilePosition altar = _region.TempleState?.Altar ?? throw new InvalidOperationException("Missing Jungle Temple altar origin.");
            int left = ChunkGeometry.FloorMod(altar.X, _settings.Width);
            for (int dx = 0; dx < 3; dx++)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    ref TileSnapshot tile = ref Cell(left + dx, altar.Y + dy, true);
                    tile.HasTile = true;
                    tile.TileType = 237;
                    tile.FrameX = (short)(dx * 18);
                    tile.FrameY = (short)(dy * 18);
                }
                ref TileSnapshot support = ref Cell(left + dx, altar.Y + 2, true);
                support.HasTile = true;
                support.Slope = 0;
                support.HalfBlock = false;
                support.TileType = 226;
            }
            for (int dx = 0; dx < 3; dx++)
                for (int dy = 0; dy < 2; dy++) FrameDecorationSquare(left + dx, altar.Y + dy);
        }
    }
}
