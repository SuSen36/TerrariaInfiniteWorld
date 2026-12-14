using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按区域岩层低界生成泥土轨迹。</summary>
public sealed class DirtInRocksPass : ChunkGenPass
{
    public DirtInRocksPass()
        : base("Dirt In Rocks", 0.9f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int start = ctx.RegionStartX;
        ChunkCoord owner = ctx.RegionOwner;
        (MaterialFootprint footprint, int[] remixStart) = ctx.Region.DirtInRocks.Value;
        foreach ((int column, int row) in footprint[owner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            // 此前缀只有泥、石、沙。母本写入底层 type，保护地表线以上的沙。
            if (tile.TileType == TileID.Stone || (tile.TileType == TileID.Sand && row >= ctx.Region.WorldLayers.Surface))
            {
                tile.TileType = TileID.Dirt;
                ctx.Chunk[x, y] = tile;
            }
        }
        if (ctx.Region.Settings.Remix) SwapRemixDirtAndStone(ctx, remixStart);
    }

    private static void SwapRemixDirtAndStone(ChunkGenContext ctx, int[] remixStart)
    {
        int start = ctx.RegionStartX;
        int bottom = Math.Min(ctx.Geometry.Height, ctx.LocalY(ctx.Region.Settings.Height));
        for (int x = 0; x < ctx.Geometry.Width; x++)
        {
            int top = Math.Max(0, ctx.LocalY(remixStart[start + x]));
            for (int y = top; y < bottom; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || (tile.TileType != TileID.Dirt && tile.TileType != TileID.Stone)) continue;
                tile.TileType = tile.TileType == TileID.Dirt ? TileID.Stone : TileID.Dirt;
                ctx.Chunk[x, y] = tile;
            }
        }
    }

    internal static (MaterialFootprint Footprint, int[] RemixStart) BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        Random random = new(seed);
        MaterialFootprint hits = new(settings);
        RegionalTerrain.RegionalTileRunner runner = new(settings, random, (x, y, _) => hits.Add(x, y));
        double count = (double)settings.Width * settings.Height * 0.005;
        for (int attempt = 0; attempt < count; attempt++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next((int)region.TerrainPassLayers.RockLow, settings.Height);
            runner.Run((x, y), (random.Next(2, 6), random.Next(2, 40), 0, 0));
        }
        hits.BlendEdges(region, TileID.Dirt);
        // 颠倒世界各列的起始行使用最后一条轨迹之后的随机状态。
        int[] remixStart = settings.Remix ? new int[settings.Width] : Array.Empty<int>();
        for (int x = 0; x < remixStart.Length; x++) remixStart[x] = region.WorldLayers.Surface + random.Next(-1, 3);
        return (hits, remixStart);
    }
}
