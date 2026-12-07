using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal GlobalTilePosition? SpawnCandidate { get; private set; }

    internal int SpawnAttempts { get; private set; }

    private sealed partial class BatchField
    {
        private const int AnniversarySpawnBeachInset = 15;

        private void FindSpawnPoint(int beachBordersWidth)
        {
            int center = _settings.Width / 2;
            if (_settings.Anniversary && !_settings.Remix)
            {
                int beach = beachBordersWidth + AnniversarySpawnBeachInset;
                center = _random.Next(2) == 0 ? beach : _settings.Width - beach;
            }
            int radius = 5;
            int x = 0, y = 0;
            do
            {
                int candidate = center + _random.Next(-radius, radius + 1);
                for (int row = 0; row < _settings.Height; row++)
                {
                    if (!Cell(candidate, row).HasTile) continue;
                    x = candidate;
                    y = row;
                    break;
                }
                radius++;
            } while (y > _region._worldSurface || Cell(x, y - 1).LiquidAmount > 0);
            if (_settings.Remix)
            {
                int row = _settings.Height - 10;
                while (DecorationSolid(x, row)) row--;
                y = row + 1;
            }
            long regionStart = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            _region.SpawnAttempts = radius - 5;
            _region.SpawnCandidate = new GlobalTilePosition(checked(regionStart + x), y);
        }
    }
}
