using System;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int HoleEdgeSalt = 0x484F4C;
    private const int SmallHoleStepLimit = 30;
    private const int DirtHoleStepLimit = 200;
    private const int RockHoleStepLimit = 300;
    private const int RemixRockInitialSpeedBound = 22;

    private int GetHoleEdgeReach(RegionalCave cave)
    {
        int reach = 0;
        if (Settings.ColumnMode == TerrainColumnMode.Continuous)
        {
            int steps = cave switch
            {
                RegionalCave.SmallHoles => SmallHoleStepLimit - 1,
                RegionalCave.DirtLayer => Settings.Remix ? (int)((DirtHoleStepLimit - 1) * 1.9) : DirtHoleStepLimit - 1,
                _ => Settings.Remix ? Math.Max((int)((RockHoleStepLimit - 1) * 0.7), DirtHoleStepLimit - 1) : RockHoleStepLimit - 1
            };
            double strength = cave == RegionalCave.RockLayer && Settings.Remix ? 25 : cave == RegionalCave.RockLayer ? 19 : 14;
            if (cave == RegionalCave.DirtLayer && Settings.Remix) strength *= 1.1;
            // 覆盖游走和笔刷的最远落点，以起点划分候选，保留每条轨迹的完整形状。
            if (Settings.Drunk) steps = (int)(steps * 1.8) * 6;
            else if (Settings.Good && !Settings.Remix) steps += 2;
            strength *= Settings.Drunk ? 1.8 : Settings.Remix ? 1.5 : Settings.Good ? 2.2 : 1.0;
            reach = steps + (int)Math.Ceiling(strength * 0.5);
            if (cave == RegionalCave.RockLayer && Settings.Remix) reach += RemixRockInitialSpeedBound - 1;
            reach = Math.Min(reach, Settings.Width / 2);
        }
        return reach;
    }

    private (int SurfaceLow, int SurfaceHigh, int RockHigh) GetHoleEdgeLayers(long edgeX)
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
