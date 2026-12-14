using System;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>成对重放小孔轨迹，只把命中投影到当前块。</summary>
public sealed class SmallHolesPass : ChunkGenPass
{
    private const double Density = 0.0015;

    public SmallHolesPass(bool earlyTerrain = false)
        : base("Small Holes", 1.0f,
            category: earlyTerrain ? PassCategory.TerrainShape : PassCategory.CaveAndCarving,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        HoleReplay.Apply(ctx, ctx.Region.SmallHoleColumns);
    }

    internal static void PlaceCaves(HoleReplay replay)
    {
        TerrainRegionSettings settings = replay.Region.Settings;
        Random random = replay.Random;
        double lastSurface = replay.Region.Surface[^1];
        int pairs = (int)(replay.Area * Density);
        for (int i = 0; i < pairs; i++)
        {
            bool flood = random.Next(5) == 0;
            PlaceRunner(false, flood);
            PlaceRunner(true, flood);
        }

        void PlaceRunner(bool large, bool flood)
        {
            // 两个起点分别抽样。周年世界首个起点不受海岸和出生区筛选。
            int x, y;
            do
            {
                x = random.Next(replay.MinX, replay.MaxX);
                y = random.Next(replay.Layers.SurfaceHigh, settings.Height);
            } while (!replay.IsEdge && (large || settings.Remix || !settings.Anniversary) &&
                (((x < HoleReplay.BeachAvoidance || x > settings.Width - HoleReplay.BeachAvoidance) && y < replay.HoleSurfaceHigh) ||
                (x > settings.Width * 0.45 && x < settings.Width * 0.55 && y < lastSurface)));
            int strength = large ? random.Next(8, 15) : random.Next(2, 5);
            int steps = large ? random.Next(7, HoleReplay.SmallStepLimit) : random.Next(2, 20);
            if (settings.Remix && y > replay.Region.WorldLayers.Rock)
            {
                strength = (int)(strength * (large ? 0.7 : 0.8));
                steps = (int)(steps * 0.9);
            }
            replay.Run((x, y, flood), (strength, steps, 0, 0, false));
        }
    }
}
