using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField : RegionalTileField
    {
        private void GenerateSilt()
        {
            double area = (double)_settings.Width * _settings.Height;
            int largeCount = (int)(area * 0.0001);
            int smallCount = (int)(area * 0.0005);
            RegionalTileRunner runner = new(_settings, _random, (x, y, _) => WriteSediment((x, y), TileID.Silt));
            for (int attempt = 0; attempt < largeCount + smallCount; attempt++)
            {
                int x = _random.Next(_settings.Width);
                int y = _random.Next(_region._rockHigh, _settings.Height);
                // 颠倒世界在常规深度之后再抽一次；被墙拒绝的候选不抽团参数。
                if (_settings.Remix) y = _random.Next(_region._worldSurface, _region._rockLayer);
                if (Cell(x, y).WallType is WallID.Sandstone or WallID.HardenedSand) continue;
                bool large = attempt < largeCount;
                int strength = large ? _random.Next(5, 12) : _random.Next(2, 5);
                int steps = large ? _random.Next(15, 50) : _random.Next(2, 5);
                runner.Run((x, y), (strength, steps, 0.0, 0.0));
            }
        }
    }
}
