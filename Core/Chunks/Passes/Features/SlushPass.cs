using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按雪区逐行范围与相邻植被转换泥、淤泥与石块。</summary>
public sealed class SlushPass : ChunkGenPass
{
    /// <summary>原版 7x7 邻域的半径（num = 3）。</summary>
    private const int GrowthRadius = 3;

    /// <summary>snowBottom 相对 lavaLine 的上移量，取自原版 Generate Ice Biome 的循环上界。</summary>
    private const int SnowDepthSlack = 140;

    /// <summary>岩层基准带半宽，用于 lavaLine 基准缺失时估计雪原下界。</summary>
    private const int RockBand = 20;

    private readonly bool _regional;

    public SlushPass() : this(false)
    {
    }

    public SlushPass(bool regional)
        : base("Slush", 0.5f,
            category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regional) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalSlushVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        // 原版 snowTop 就是 worldSurface，雪原从地表那一行开始。
        RegionalTerrain? region = ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalSnowVersion ? ctx.TerrainProfile.RegionAt(ctx.ChunkStartX) : null;
        int start = region == null ? 0 : ChunkGeometry.FloorMod(ctx.ChunkStartX, region.Settings.Width);
        int topY = region?.Snow.Top ?? (int)ctx.WorldSurfaceBase;
        if (topY <= 0 || topY >= ctx.MaxTilesY)
        {
            return;
        }

        int bottomY = region?.Snow.Bottom ?? SnowBottomY(ctx);
        if (bottomY <= topY)
        {
            return;
        }

        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.GlobalX(x);
            if (region == null && ctx.BiomeStream.GetBiomeAt(globalX, 0) != BiomeType.Snow)
            {
                continue;
            }

            for (int y = 0; y < height; y++)
            {
                int globalY = ctx.GlobalY(y);
                if (globalY < topY || globalY >= bottomY || region?.Snow.Contains(start + x, globalY) == false)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[x, y];
                // 原版 switch 只看 type，空气格的 type 是 0 不会命中；这里显式跳过空气，
                // 免得把残留 type 的空格写成雪泥。
                if (!tile.HasTile)
                {
                    continue;
                }

                ushort newType = tile.TileType;
                if (newType == TileID.Silt)
                {
                    newType = TileID.Slush;
                }
                else if (newType == TileID.Mud)
                {
                    if (!HasGrowthNearby(ctx, x, y))
                    {
                        newType = TileID.Slush;
                    }
                }
                else if (newType == TileID.Stone)
                {
                    newType = TileID.IceBlock;
                }

                if (newType == tile.TileType)
                {
                    continue;
                }

                tile.TileType = newType;
                ctx.Chunk.SetTileWithoutDirty(x, y, tile);
            }
        }
    }

    /// <summary>
    /// snowBottom：原版取 Generate Ice Biome 循环的上界 lavaLine - 140，再按世界高度截断。
    /// lavaLine 不可用时用岩层基准带兜底，避免整段雪原替换静默失效。
    /// </summary>
    private static int SnowBottomY(ChunkGenContext ctx)
    {
        int bottom = ctx.LavaLine > 0
            ? ctx.LavaLine - SnowDepthSlack
            : (int)ctx.RockLayerBase + RockBand;
        return Math.Min(ctx.MaxTilesY, bottom);
    }

    /// <summary>
    /// 原版的 7x7 邻域检查，命中丛林/蘑菇植被就放弃把泥土改成雪泥。
    /// 横向越界的列改查群系；纵向越界看不到就按「无植被」处理，两侧 chunk 结论一致。
    /// </summary>
    private static bool HasGrowthNearby(ChunkGenContext ctx, int localX, int localY)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        long globalX = ctx.GlobalX(localX);

        for (int dx = -GrowthRadius; dx <= GrowthRadius; dx++)
        {
            int nx = localX + dx;
            if (nx < 0 || nx >= width)
            {
                BiomeType neighborBiome = ctx.BiomeStream.GetBiomeAt(globalX + dx, 0);
                if (neighborBiome == BiomeType.Jungle || neighborBiome == BiomeType.Mushroom)
                {
                    return true;
                }
                continue;
            }

            for (int dy = -GrowthRadius; dy <= GrowthRadius; dy++)
            {
                int ny = localY + dy;
                if (ny < 0 || ny >= height)
                {
                    continue;
                }

                ushort neighborType = ctx.Chunk[nx, ny].TileType;
                if (neighborType == TileID.JungleGrass
                    || neighborType == TileID.MushroomGrass
                    || neighborType == TileID.MushroomPlants
                    || neighborType == TileID.MushroomTrees)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
