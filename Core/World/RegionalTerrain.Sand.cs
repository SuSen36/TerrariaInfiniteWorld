using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const ushort Sand = 53;
    internal const int OceanJoinWidth = 128;
    private const int OceanBedPeriod = 93;
    private const int OceanSandPeriod = 37;
    private const int OceanBedNoiseSalt = 0x4F434E;
    private readonly CoordinateNoise _oceanBedNoise;
    private const int OceanJoinBed = 17;
    private const double OceanJoinDepthFraction = 0.40;
    internal readonly Lazy<DunesPass.DuneLayout> _dunes;
    internal readonly Lazy<OceanSandPass.OceanLayout> _ocean;
    internal DunesPass.DuneLayout Dunes => _dunes.Value;
    internal OceanSandPass.OceanLayout Ocean => _ocean.Value;
    internal IReadOnlyList<Rectangle> DuneStructures => Dunes.Structures;

    internal (double Floor, double Base) SampleOceanBed(int x)
    {
        long globalX = unchecked(RegionIndex * Settings.Width + x);
        double depth = (Rock[x] - Surface[x]) * OceanJoinDepthFraction;
        // 用全局列的地表和岩层限定水深，同一片海的两半共用连续的海床起伏与沙层厚度。
        double relief = (_oceanBedNoise.Sample(globalX, OceanBedPeriod) - 0.5) * OceanJoinBed;
        double sandDepth = OceanJoinBed + (_oceanBedNoise.Sample(globalX, OceanSandPeriod) - 0.5) * 6;
        double floor = Surface[x] + depth + relief;
        return (floor, floor + sandDepth);
    }
}
