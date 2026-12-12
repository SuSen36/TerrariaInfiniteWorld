using System;
using System.Collections.Generic;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int MaterialSeamReach = 11;
    private const int MaterialTaperSegmentHeight = 8;
    private const int MaterialSeamSalt = 0x4D4154;

    private void BlendMaterialFootprintAtRegionEdges(HashSet<(int X, int Y)> footprint, ushort material)
    {
        if (Settings.ColumnMode == TerrainColumnMode.Continuous && Settings.Width >= MaterialSeamReach * 2)
        {
            int lastRow = Settings.Height - 2;
            int rock = Settings.PublishedLevels?.Rock ?? Settings.Height / 2;
            int surface = Settings.PublishedLevels?.Surface ?? Settings.Height / 3;
            (int top, int bottom, int spacing) = material switch
            {
                TileID.Stone => (1, lastRow, 10),
                TileID.Dirt => (surface + (rock - surface) / 3, lastRow, 20),
                _ => (1, Math.Min(lastRow, Settings.Remix ? Settings.Height - 350 : rock), 113)
            };
            int salt = MaterialSeamSalt + material * 8;
            long firstRegion = ChunkGeometry.FloorDiv(long.MinValue, Settings.Width);
            long lastRegion = long.MaxValue / Settings.Width;
            for (int side = 0; side < 2; side++)
            {
                bool right = side == 1;
                if (right ? RegionIndex >= lastRegion : RegionIndex <= firstRegion) continue;

                // 接缝使用右区编号。左右分别投影同一斑块的负、非负偏移。
                ChunkRandomState shared = new(Settings.Seed, right ? RegionIndex + 1 : RegionIndex);
                TaperLocalFootprint(shared, right);
                AddSharedDeposits(shared, right);
            }

            void TaperLocalFootprint(ChunkRandomState shared, bool right)
            {
                // 每段内插收窄宽度，避免把整列命中截断在同一条直线上。
                int edge = right ? Settings.Width - 1 : 0;
                int inward = right ? -1 : 1;
                int taperSalt = salt + (right ? 1 : 2);
                int from = shared.HashRange(0, taperSalt, 2, 8);
                for (int y = 1; y <= lastRow; y += MaterialTaperSegmentHeight)
                {
                    int next = y + MaterialTaperSegmentHeight;
                    int to = shared.HashRange(next, taperSalt, 2, 8);
                    for (int row = y; row < next && row <= lastRow; row++)
                    {
                        int width = from + (to - from) * (row - y) / MaterialTaperSegmentHeight;
                        for (int distance = 1; distance < width; distance++)
                            footprint.Remove((edge + distance * inward, row));
                    }
                    from = to;
                }
            }

            void AddSharedDeposits(ChunkRandomState shared, bool right)
            {
                int minOffset = right ? -MaterialSeamReach : 0;
                int maxOffset = right ? -1 : MaterialSeamReach - 1;
                for (int band = Math.Max(1, top); band <= bottom; band += spacing)
                {
                    int centerX = shared.HashRange(band, salt + 3, -4, 4);
                    int centerY = shared.HashRange(band, salt + 4, band, Math.Min(band + spacing, bottom + 1));
                    int radiusX = shared.HashRange(band, salt + 5, 3, 8);
                    int radiusY = shared.HashRange(band, salt + 6, 2, 6);
                    double tilt = shared.HashSignedFloat(band, salt + 7) * 0.45;
                    int first = Math.Max(minOffset, centerX - radiusX);
                    int last = Math.Min(maxOffset, centerX + radiusX);
                    for (int offset = first; offset <= last; offset++)
                    {
                        int dx = offset - centerX;
                        double axis = centerY + dx * tilt;
                        double radius = radiusY * Math.Sqrt(1 - (double)(dx * dx) / (radiusX * radiusX));
                        int x = right ? Settings.Width + offset : offset;
                        int firstY = Math.Max(1, (int)Math.Ceiling(axis - radius));
                        int lastY = Math.Min(lastRow, (int)Math.Floor(axis + radius));
                        for (int row = firstY; row <= lastY; row++) footprint.Add((x, row));
                    }
                }
            }
        }
    }
}
