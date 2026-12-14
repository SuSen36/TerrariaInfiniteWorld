using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按候选格墙体筛选两段淤泥轨迹。</summary>
public sealed class SiltPass : ChunkGenPass
{
    /// <summary>原版第一段密度：每格面积 1e-4 团。</summary>
    private const double LargeDensity = 0.0001;

    /// <summary>原版第二段密度：每格面积 5e-4 团。</summary>
    private const double SmallDensity = 0.0005;

    public SiltPass()
        : base("Silt", 0.8f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        lock (region.GenerationLock)
        {
            IRegionalPassContext input = region.FeatureInput(ctx, ChunkGenerator.RegionalSiltVersion);
            if (!input.Published)
            {
                Generate(input);
                input.Publish();
            }
            foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
                ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        }
    }

    internal static void Generate(IRegionalPassContext input)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        double area = (double)settings.Width * settings.Height;
        int largeCount = (int)(area * LargeDensity);
        int smallCount = (int)(area * SmallDensity);
        RegionalTerrain.RegionalTileRunner runner = new(settings, random, (x, y, _) =>
        {
            ushort original = input.Cell(x, y).TileType;
            bool blocked = original == TileID.Sand ? y < input.Region.WorldLayers.Surface : DirtToMudPass.IsProtected(original);
            if (!blocked && original != TileID.Silt) input.Cell(x, y, true).TileType = TileID.Silt;
        });
        for (int attempt = 0; attempt < largeCount + smallCount; attempt++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next((int)input.Region.TerrainPassLayers.RockHigh, settings.Height);
            // 颠倒世界在常规深度之后再抽一次；被墙拒绝的候选不抽团参数。
            if (settings.Remix) y = random.Next(input.Region.WorldLayers.Surface, input.Region.WorldLayers.Rock);
            if (input.Cell(x, y).WallType is WallID.Sandstone or WallID.HardenedSand) continue;
            bool large = attempt < largeCount;
            int strength = large ? random.Next(5, 12) : random.Next(2, 5);
            int steps = large ? random.Next(15, 50) : random.Next(2, 5);
            runner.Run((x, y), (strength, steps, 0.0, 0.0));
        }
    }
}
