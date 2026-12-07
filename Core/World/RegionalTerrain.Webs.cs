using System.Collections.Generic;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    // BuildMountains 在每次成功的 MarkMountain 后按调用顺序登记原始起点。
    private readonly List<(int X, int Y)> _webMountCaves = new();

    private sealed partial class BatchField : RegionalTileField
    {
        private void GenerateWebs()
        {
            _ = _region._mountains.Value;
            List<(int X, int Y)> anchors = _region._webMountCaves;
            int width = _settings.Width, height = _settings.Height;
            int count = (int)((double)width * height * 0.0006);
            RegionalTileRunner runner = new(_settings, _random, (x, y, _) => WriteOreOrWeb((x, y), TileID.Cobweb));
            for (int attempt = 0; attempt < count; attempt++)
            {
                // 即使前几个候选取自山洞锚点，母本仍先消耗两次选址抽样。
                int x = _random.Next(20, width - 20);
                int y = _random.Next(_region._surfaceHigh, height - 20);
                if (attempt < anchors.Count) (x, y) = anchors[attempt];
                if (Cell(x, y).HasTile || (y <= _region._worldSurface && Cell(x, y).WallType == 0)) continue;

                while (!Cell(x, y).HasTile && y > _region._surfaceLow) y--;
                y++;
                int direction = _random.Next(2) == 0 ? -1 : 1;
                while (!Cell(x, y).HasTile && x > 10 && x < width - 10) x += direction;
                x -= direction;
                if (y <= _region._worldSurface && Cell(x, y).WallType == 0) continue;

                int strength = _random.Next(4, 11), steps = _random.Next(2, 4);
                runner.Run((x, y), (strength, steps, direction, -1.0));
            }
        }
    }
}
