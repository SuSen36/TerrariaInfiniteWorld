using System.Drawing;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateAltars()
        {
            int width = _settings.Width;
            int height = _settings.Height;
            int count = (int)((long)width * height * 3.3e-6) * (_settings.Remix ? 3 : 1);
            int minY = (2 * _region._worldSurface + _region._rockLayer) / 3;
            int maxY = (_region._rockLayer + 2 * (height - 350)) / 3;
            double oceanLevel = (_region._worldSurface + _region._rockLayer) * 0.5 + 40;
            Point shimmer = Point.Empty;
            foreach (BatchField prior in _region._batch.OfType<BatchField>())
                if (prior.ShimmerCenter is Point center) shimmer = center;

            for (int altar = 0; altar < count; altar++)
            {
                for (int attempt = 0; attempt < 10000; attempt++)
                {
                    int x, y;
                    do
                    {
                        do x = _random.Next(281, width - 283);
                        while (x > width * 0.45 && x < width * 0.55);
                        y = _random.Next(minY, maxY);
                        if (_settings.Remix) y = _random.Next(100, (int)(height * 0.9));
                    } while ((y <= oceanLevel && (x < 380 || x > width - 380)) ||
                        (long)(x - shimmer.X) * (x - shimmer.X) + (long)(y - shimmer.Y) * (y - shimmer.Y) < 150 * 150);
                    bool crimson = (_settings.Drunk || _settings.BothEvils) ? _settings.CrimsonLeft == (x < width / 2) : _settings.Crimson;
                    if (!Cell(x, y).HasTile && Cell(x, y + 1).HasTile)
                    {
                        bool nearby = false;
                        for (int col = x - 3; col <= x + 3 && !nearby; col++)
                            for (int row = y - 3; row <= y + 3 && !nearby; row++)
                            {
                                TileSnapshot tile = Cell(col, row);
                                nearby = tile.HasTile && tile.TileType == 26;
                            }
                        if (!nearby) PlaceRegionalAltar(new Point(x, y), crimson ? 1 : 0);
                    }
                    if (Cell(x, y).TileType == 26) break;
                }
            }
        }

        // 负样式表示神庙祭坛，两个母本调用共用 Place3x2 的支撑和帧规则。
        private void PlaceRegionalAltar(Point origin, int style)
        {
            int x = origin.X, y = origin.Y;
            bool valid = x >= 5 && x <= _settings.Width - 5 && y >= 5 && y <= _settings.Height - 5;
            for (int col = x - 1; col <= x + 1 && valid; col++)
            {
                TileSnapshot support = Cell(col, y + 1);
                bool platform = support.TileType is 19 or 427 or (>= 435 and <= 439);
                valid = !Cell(col, y - 1).HasTile && !Cell(col, y).HasTile && support.HasTile && !support.Inactive &&
                    !support.HalfBlock && IsJunglePassSolid(support.TileType) && (support.Slope == 0 || platform && support.Slope <= 2) &&
                    (style < 0 || support.TileType is not (138 or 484 or 664 or 665));
            }
            if (valid)
            {
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y; row++)
                    {
                        ref TileSnapshot tile = ref Cell(col, row, true);
                        tile.HasTile = true;
                        tile.TileType = style < 0 ? (ushort)237 : (ushort)26;
                        tile.FrameX = (short)((style > 0 ? 54 : 0) + (col - x + 1) * 18);
                        tile.FrameY = (short)((row - y + 1) * 18);
                    }
            }
        }
    }
}
