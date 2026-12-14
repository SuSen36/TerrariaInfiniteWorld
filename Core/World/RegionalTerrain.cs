using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;
using TerrainLandType = TerrariaInfiniteWorld.Core.Chunks.Passes.Shared.GenerationPassShared.TerrainLandType;

namespace TerrariaInfiniteWorld.Core.World;

public enum TerrainColumnMode { LegacyRegional, Continuous, VanillaReference }

public sealed record WorldDepthLevels(int Surface, int Rock, int Water, int Lava);

public readonly record struct OceanEdge(int WaterY, int SandY);
public sealed record OceanEdges(OceanEdge Left, OceanEdge Right);

public readonly record struct UnderworldChestOrder(int First, int Second, int Third, int Fourth, int Fifth);

public sealed partial record TerrainRegionSettings(int Seed, int Width, int Height, int LeftBeach, int RightBeach, int Padding,
    int Jungle, int SnowLeft, int SnowRight, int MinDunes, int MaxDunes, double PyramidChance,
    int MinDuneWidth, int MaxDuneWidth, double DuneHeight, bool Drunk, bool Remix, bool Good, bool Anniversary = false, int TunnelCapacity = 0, bool DontStarve = false, int DungeonSide = 0, bool NotTheBees = false, double DesertEntranceChance = 0.5, bool Crimson = false, bool CrimsonLeft = false,
    int MarbleMin = -1, int MarbleMax = -1, int GraniteMin = -1, int GraniteMax = -1,
    ushort Copper = 7, ushort Iron = 6, ushort Silver = 9, ushort Gold = 8)
{
    public bool BothEvils { get; init; }
    // 旧世界缺少该字段时仍按原来的矿种推进区域随机流。
    public bool AllOreVariants { get; init; }
    public TerrainColumnMode ColumnMode { get; init; }
    public WorldDepthLevels? PublishedLevels { get; init; }
    public OceanEdges? InitialOceanEdges { get; init; }
    public int BastCount { get; init; }
    public int BastLimit { get; init; }
    public int DungeonLocation { get; init; }
    public int[] StatueTiles { get; init; } = Array.Empty<int>();
    public int[] TrappedStatues { get; init; } = Array.Empty<int>();
    public int JungleItemCount { get; init; }
    public ushort JungleHut { get; init; }
    public bool NoTraps { get; init; }
    public UnderworldChestOrder? UnderworldChests { get; init; }
    public int UnderworldChestIndex { get; init; }
    public bool LiquidServerMode { get; init; }
    public bool WorldGenActive { get; init; } = true;
    public bool GeneratingWorld { get; init; }
    public bool ReducedMaxLiquids { get; init; }
    public double StarGameMultiplier { get; init; } = 1.0;
    public bool GeneratedShadowKey { get; init; }
}

// 每个区域只保留列剖面和局部特征。世界坐标始终由调用方按相同的整除规则寻址。
internal sealed partial class RegionalTerrain
{
    internal const int BeachDistance = 380;
    internal readonly Lazy<byte[][]> _smallHoles, _dirtLayerCaves, _rockLayerCaves;
    internal readonly int _holeWaterLine, _holeLavaLine;
    private readonly double _holeSurfaceHigh;
    internal byte[][] SmallHoleColumns => _smallHoles.Value;
    internal byte[][] DirtLayerCaveColumns => _dirtLayerCaves.Value;
    internal byte[][] RockLayerCaveColumns => _rockLayerCaves.Value;

    internal enum SurfaceCut : byte { Runner, Tunnel, WetTunnel }
    internal readonly Lazy<ILookup<ChunkCoord, KeyValuePair<(int X, int Y), SurfaceCut>>> _surfaceCaves;
    internal ILookup<ChunkCoord, KeyValuePair<(int X, int Y), SurfaceCut>> SurfaceCaves => _surfaceCaves.Value;

    internal readonly TerrainRegionSettings Settings;
    internal readonly long RegionIndex;
    internal OceanEdges? BeachEdges { get; set; }
    internal readonly double[] Surface;
    internal readonly double[] Rock;
    private readonly double _decorationSurfaceLow, _decorationRockLow;
    internal readonly int _regionSeed;
    internal readonly int _surfaceLow, _surfaceHigh, _rockHigh;
    internal int SurfaceLow => _surfaceLow;
    internal IReadOnlyList<int> TunnelCenters => _tunnels.Value.Centers;
    internal IReadOnlyList<long> LakeXs { get; set; } = Array.Empty<long>();
    internal readonly Lazy<byte[]> DirtWallDepths;
    internal readonly Lazy<MaterialFootprint> RocksInDirt;
    internal readonly Lazy<(MaterialFootprint Footprint, int[] RemixStart)> DirtInRocks;
    internal readonly Lazy<(MaterialFootprint Footprint, int[] FirstActive)> Clay;
    internal readonly Lazy<ShiniesPass.OrePlan> Ores;
    internal readonly Lazy<SandPatchesPass.SandPatchPlan> _sandPatches;
    private readonly Lazy<TunnelsPass.TunnelPlan> _tunnels;
    internal ILookup<ChunkCoord, (int X, int Y)> Tunnels => _tunnels.Value.Tiles;
    private readonly Lazy<MountCavesPass.MountainPlan> _mountains;
    internal SandPatchesPass.SandPatchPlan SandPatches => _sandPatches.Value;
    internal ILookup<ChunkCoord, (int X, int Y)> Mountains => _mountains.Value.Tiles;
    internal IReadOnlyList<(int X, int Y)> WebAnchors => _mountains.Value.Anchors;
    private readonly TerrainProfile _profile;
    internal readonly int _worldSurface;
    internal readonly int _rockLayer;
    internal (int Surface, int Rock) WorldLayers => (_worldSurface, _rockLayer);
    internal (double Surface, double SurfaceLow, double SurfaceHigh, double Rock, double RockLow, double RockHigh, int Water, int Lava) TerrainPassLayers { get; }
    internal readonly int _lastSurface, _lastRock;
    private readonly Random _terrainRandom;

    internal RegionalTerrain(TerrainRegionSettings settings, long region, TerrainProfile profile)
    {
        Settings = settings;
        RegionIndex = region;
        _profile = profile;
        _oceanBedNoise = new CoordinateNoise(settings.Seed ^ OceanBedNoiseSalt);
        StructureNoTraps = settings.NoTraps;
        if (settings.UnderworldChests is UnderworldChestOrder order)
            StructureHellChestItems = [order.First, order.Second, order.Third, order.Fourth, order.Fifth];
        StructureHellChestIndex = settings.UnderworldChestIndex;
        StructureShadowKeyGenerated = settings.GeneratedShadowKey;
        ulong hash = unchecked((ulong)region);
        hash = unchecked((hash ^ (hash >> 30)) * 0xbf58476d1ce4e5b9UL);
        hash = unchecked((hash ^ (hash >> 27)) * 0x94d049bb133111ebUL);
        _regionSeed = settings.Seed ^ unchecked((int)(hash ^ (hash >> 31)));
        _dunes = new(() => DunesPass.BuildPlan(this, _regionSeed));
        _ocean = new(() => OceanSandPass.BuildPlan(this, _regionSeed));
        Ores = new(() => ShiniesPass.BuildPlan(this, _regionSeed));
        _sandPatches = new(() => SandPatchesPass.BuildPlan(this, _regionSeed));
        _tunnels = new(() => TunnelsPass.BuildPlan(this, _regionSeed));
        _mountains = new(() => MountCavesPass.BuildPlan(this, _regionSeed));
        DirtWallDepths = new(() => DirtWallBackgroundsPass.BuildDepths(settings.Width, _regionSeed));
        RocksInDirt = new(() => RocksInDirtPass.BuildPlan(this, _regionSeed));
        DirtInRocks = new(() => DirtInRocksPass.BuildPlan(this, _regionSeed));
        Clay = new(() => ClayPass.BuildPlan(this, _regionSeed));
        _smallHoles = new(() => new HoleReplay(this, RegionalCave.SmallHoles).Build(_regionSeed));
        _dirtLayerCaves = new(() => new HoleReplay(this, RegionalCave.DirtLayer).Build(_regionSeed));
        _rockLayerCaves = new(() => new HoleReplay(this, RegionalCave.RockLayer).Build(_regionSeed));
        _surfaceCaves = new(() => SurfaceCavesPass.BuildPlan(this, _regionSeed));
        _snow = new(BuildSnow);
        _grass = new(() => GrassPass.BuildPlan(this, _regionSeed));
        _jungle = new(() => new JungleField(this));
        _waveSlices = new(() => WavyCavesPass.BuildPlan(this, _regionSeed));
        _waveEffects = new(BuildWaveEffects);
        _terrainRandom = new Random(_regionSeed);
        Surface = new double[settings.Width];
        Rock = new double[settings.Width];
        int padding = settings.Padding;
        TerrainLandType landType = TerrainLandType.Plateau;
        int remaining = 0;
        double surface = (double)Settings.Height * 0.3;
        surface *= (double)_terrainRandom.Next(90, 110) * 0.005;
        double rock = surface + (double)Settings.Height * 0.2;
        rock *= (double)_terrainRandom.Next(90, 110) * 0.01;
        if (Settings.Remix)
        {
            rock = (double)Settings.Height * 0.5;
            if (Settings.Width > 2500)
            {
                rock = (double)Settings.Height * 0.6;
            }
            rock *= (double)_terrainRandom.Next(95, 106) * 0.01;
        }
        double highestSurface = surface, highestRock = rock;
        double lowestSurface = surface, lowestRock = rock;
        double beachLimit = (double)Settings.Height * 0.23;
        remaining = Settings.LeftBeach + padding;
        for (int i = 0; i < Settings.Width; i++)
        {
            if (settings.ColumnMode == TerrainColumnMode.Continuous)
            {
                long globalX = unchecked(region * (long)settings.Width + i);
                (surface, rock) = profile.SampleContinuousLayers(globalX);
                Surface[i] = surface;
                Rock[i] = rock;
                if (i == 0) { lowestSurface = highestSurface = surface; lowestRock = highestRock = rock; }
                lowestSurface = Math.Min(lowestSurface, surface);
                highestSurface = Math.Max(highestSurface, surface);
                lowestRock = Math.Min(lowestRock, rock);
                highestRock = Math.Max(highestRock, rock);
                continue;
            }
            lowestSurface = Math.Min(lowestSurface, surface);
            lowestRock = Math.Min(lowestRock, rock);
            highestSurface = Math.Max(highestSurface, surface);
            highestRock = Math.Max(highestRock, rock);
            if (remaining <= 0)
            {
                landType = (TerrainLandType)_terrainRandom.Next(0, 5);
                remaining = _terrainRandom.Next(5, 40);
                if (landType == TerrainLandType.Plateau)
                {
                    remaining *= (int)((double)_terrainRandom.Next(5, 30) * 0.2);
                }
            }
            remaining--;
            if ((double)i > (double)Settings.Width * 0.45 && (double)i < (double)Settings.Width * 0.55 && (landType == TerrainLandType.Mountain || landType == TerrainLandType.Valley))
            {
                landType = (TerrainLandType)_terrainRandom.Next(3);
            }
            if ((double)i > (double)Settings.Width * 0.48 && (double)i < (double)Settings.Width * 0.52)
            {
                landType = TerrainLandType.Plateau;
            }
            surface += GenerateWorldSurfaceOffset(landType);
            double lower = 0.17;
            double upper = 0.26;
            if (Settings.Drunk)
            {
                lower = 0.15;
                upper = 0.28;
            }
            if (i < Settings.LeftBeach + padding || i > Settings.RightBeach - padding)
            {
                surface = Math.Clamp(surface, (double)Settings.Height * 0.17, beachLimit);
            }
            else if (surface < (double)Settings.Height * lower)
            {
                surface = (double)Settings.Height * lower;
                remaining = 0;
            }
            else if (surface > (double)Settings.Height * upper)
            {
                surface = (double)Settings.Height * upper;
                remaining = 0;
            }
            while (_terrainRandom.Next(0, 3) == 0)
            {
                rock += (double)_terrainRandom.Next(-2, 3);
            }
            if (Settings.Remix)
            {
                if (Settings.Width > 2500)
                {
                    if (rock > (double)Settings.Height * 0.7)
                    {
                        rock -= 1.0;
                    }
                }
                else if (rock > (double)Settings.Height * 0.6)
                {
                    rock -= 1.0;
                }
            }
            else
            {
                if (rock < surface + (double)Settings.Height * 0.06)
                {
                    rock += 1.0;
                }
                if (rock > surface + (double)Settings.Height * 0.35)
                {
                    rock -= 1.0;
                }
            }
            Surface[i] = surface;
            Rock[i] = rock;
            if (i == Settings.RightBeach - padding)
            {
                if (surface > beachLimit)
                {
                    RetargetSurfaceHistory(i, beachLimit);
                }
                landType = TerrainLandType.Plateau;
                remaining = Settings.Width - i;
            }
        }
        // 母本在每列推进前记录极值，右岸回修不回滚极值。
        _lastSurface = (int)surface;
        _lastRock = (int)rock;
        _worldSurface = (int)(highestSurface + 25.0);
        _rockLayer = _worldSurface + (int)((highestRock - _worldSurface) / 6.0) * 6;
        _holeWaterLine = (_rockLayer + Settings.Height) / 2 + _terrainRandom.Next(-100, 20);
        _holeLavaLine = _holeWaterLine + _terrainRandom.Next(50, 80);
        if (Settings.Remix) _holeLavaLine = (int)(_worldSurface * 4.0 + rock) / 5;
        if (settings.ColumnMode == TerrainColumnMode.Continuous && profile.PublishedLevels is WorldDepthLevels levels)
            (_worldSurface, _rockLayer, _holeWaterLine, _holeLavaLine) = (levels.Surface, levels.Rock, levels.Water, levels.Lava);
        // 母本固定全局层高之后，再为候选带调整地表高界与岩层低界的间隔。
        const double minimumGap = 20.0;
        if (lowestRock < highestSurface + minimumGap)
        {
            double midpoint = (lowestRock + highestSurface) / 2.0;
            double halfGap = Math.Max(Math.Abs(lowestRock - highestSurface), minimumGap) / 2.0;
            lowestRock = midpoint + halfGap;
            highestSurface = midpoint - halfGap;
        }
        TerrainPassLayers = (surface, lowestSurface, highestSurface, rock, lowestRock, highestRock, _holeWaterLine, _holeLavaLine);
        _decorationSurfaceLow = lowestSurface;
        _decorationRockLow = lowestRock;
        _surfaceLow = (int)lowestSurface;
        _surfaceHigh = (int)highestSurface;
        _holeSurfaceHigh = highestSurface;
        _rockHigh = (int)highestRock;
    }

    private void RetargetSurfaceHistory(int last, double limit)
    {
        const int history = 500;
        for (int step = 0; step < history / 2 && Surface[last] > limit; step++)
        {
            for (int offset = 0; offset < history - step * 2 && offset <= last; offset++)
            {
                Surface[last - offset] -= 1.0;
                if (Surface[last - offset] <= limit) break;
            }
        }
    }

    private double GenerateWorldSurfaceOffset(TerrainLandType landType)
    {
        double num = 0.0;
        if ((Settings.Drunk || Settings.Good || Settings.Remix) && _terrainRandom.Next(2) == 0)
        {
            switch (landType)
            {
            case TerrainLandType.Plateau:
                while (_terrainRandom.Next(0, 6) == 0)
                {
                    num += (double)_terrainRandom.Next(-1, 2);
                }
                break;
            case TerrainLandType.Hill:
                while (_terrainRandom.Next(0, 3) == 0)
                {
                    num -= 1.0;
                }
                while (_terrainRandom.Next(0, 10) == 0)
                {
                    num += 1.0;
                }
                break;
            case TerrainLandType.Dale:
                while (_terrainRandom.Next(0, 3) == 0)
                {
                    num += 1.0;
                }
                while (_terrainRandom.Next(0, 10) == 0)
                {
                    num -= 1.0;
                }
                break;
            case TerrainLandType.Mountain:
                while (_terrainRandom.Next(0, 3) != 0)
                {
                    num -= 1.0;
                }
                while (_terrainRandom.Next(0, 6) == 0)
                {
                    num += 1.0;
                }
                break;
            case TerrainLandType.Valley:
                while (_terrainRandom.Next(0, 3) != 0)
                {
                    num += 1.0;
                }
                while (_terrainRandom.Next(0, 5) == 0)
                {
                    num -= 1.0;
                }
                break;
            }
        }
        else
        {
            switch (landType)
            {
            case TerrainLandType.Plateau:
                while (_terrainRandom.Next(0, 7) == 0)
                {
                    num += (double)_terrainRandom.Next(-1, 2);
                }
                break;
            case TerrainLandType.Hill:
                while (_terrainRandom.Next(0, 4) == 0)
                {
                    num -= 1.0;
                }
                while (_terrainRandom.Next(0, 10) == 0)
                {
                    num += 1.0;
                }
                break;
            case TerrainLandType.Dale:
                while (_terrainRandom.Next(0, 4) == 0)
                {
                    num += 1.0;
                }
                while (_terrainRandom.Next(0, 10) == 0)
                {
                    num -= 1.0;
                }
                break;
            case TerrainLandType.Mountain:
                while (_terrainRandom.Next(0, 2) == 0)
                {
                    num -= 1.0;
                }
                while (_terrainRandom.Next(0, 6) == 0)
                {
                    num += 1.0;
                }
                break;
            case TerrainLandType.Valley:
                while (_terrainRandom.Next(0, 2) == 0)
                {
                    num += 1.0;
                }
                while (_terrainRandom.Next(0, 5) == 0)
                {
                    num -= 1.0;
                }
                break;
            }
        }
        return num;
    }

}
