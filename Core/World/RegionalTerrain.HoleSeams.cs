using System;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (int SurfaceLow, int SurfaceHigh, int RockHigh) GetHoleEdgeLayers(long edgeX)
    {
        // 用实际共享地形剖面取接缝附近的候选深度，避免两侧各自引入区域极值。
        long sampleDistance = Math.Clamp(Settings.Width / 4, 1, ChunkGeometry.DefaultWidth);
        double surfaceLow = double.MaxValue, surfaceHigh = double.MinValue, rockHigh = double.MinValue;
        for (long offset = -sampleDistance; offset <= sampleDistance; offset += sampleDistance)
        {
            long x = (long)Int128.Clamp((Int128)edgeX + offset, long.MinValue, long.MaxValue);
            (double surface, double rock) = _profile.SampleContinuousLayers(x);
            surfaceLow = Math.Min(surfaceLow, surface);
            surfaceHigh = Math.Max(surfaceHigh, surface);
            rockHigh = Math.Max(rockHigh, rock);
        }
        return ((int)surfaceLow, (int)surfaceHigh, (int)rockHigh);
    }
}
