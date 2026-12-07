using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 雪地冰层中的宝石。对应原版 "Gems In Ice Biome"（AddGenPasses 第 86 项，WorldGen.cs:16110）。
///
/// 原版：次数 = maxTilesX * 0.25；每次在雪地范围（GenVars.snowMinX/MaxX）内取 x、
/// y ∈ [(worldSurface + rockLayer) / 2, lavaLine)；若该格是冰/雪/薄冰/雪泥
/// （147/161/162/224），就在 1..3 的随机小方块里把空格放成 178（宝石），
/// 样式由 rand(12) 映射到 0..5。
///
/// 无限世界：雪地范围用群系判定代替；次数按每列 0.25 次折算（200 列 → 50 次/chunk）。
/// </summary>
public sealed class GemsInIceBiomePass : ChunkGenPass
{
    private const ushort GemTile = 178;

    private const ushort IceTile = 147;
    private const ushort SnowTile = 161;
    private const ushort ThinIceTile = 162;
    private const ushort SnowMudTile = 224;

    private const int SaltRoll = 9601;
    private const int SaltY = 9602;
    private const int SaltStyle = 9603;
    private const int SaltBox = 9604;

    private readonly int _regionalVersion;

    public GemsInIceBiomePass() : this(0)
    {
    }

    internal GemsInIceBiomePass(int regionalVersion)
        : base("Gems In Ice Biome", 0.5f,
            category: PassCategory.ResourceAndObject,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        RegionalTerrain? region = ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalSnowVersion ? ctx.TerrainProfile.RegionAt(ctx.ChunkStartX) : null;
        int start = region == null ? 0 : ChunkGeometry.FloorMod(ctx.ChunkStartX, region.Settings.Width);
        int minY = region?.Snow.GemMinY ?? (surfaceBase + rockBase) / 2;
        int maxY = region?.Snow.GemEndY ?? Math.Min(ctx.LavaLine, ctx.MaxTilesY - 1);
        if (minY >= maxY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            if (ctx.Hash(globalX, SaltRoll) % 4 != 0)
            {
                continue;
            }

            int globalY = ctx.HashRange(globalX, SaltY, minY, maxY);
            bool inSnow = region == null ? ctx.BiomeStream.GetBiomeAt(globalX, 0) == BiomeType.Snow : region.Snow.Contains(start + x, globalY);
            if (!inSnow)
            {
                continue;
            }

            int localY = globalY - ctx.ChunkStartY;
            if (localY < 0 || localY >= height)
            {
                continue;
            }

            TileSnapshot target = ctx.Chunk[x, localY];
            if (!target.HasTile)
            {
                continue;
            }

            if (target.TileType != IceTile && target.TileType != SnowTile
                && target.TileType != ThinIceTile && target.TileType != SnowMudTile)
            {
                continue;
            }

            int style = MapGemStyle(ctx.HashRange(globalX, SaltStyle, 0, 12));
            int left = ctx.HashRange(globalX, SaltBox, 1, 4);
            int right = ctx.HashRange(globalX, SaltBox + 1, 1, 4);
            int up = ctx.HashRange(globalX, SaltBox + 2, 1, 4);
            int down = ctx.HashRange(globalX, SaltBox + 3, 1, 4);

            for (int dx = -left; dx < right; dx++)
            {
                for (int dy = -up; dy < down; dy++)
                {
                    int cx = x + dx;
                    int cy = localY + dy;
                    if (cx < 0 || cx >= width || cy < 0 || cy >= height)
                    {
                        continue;
                    }

                    TileSnapshot cell = ctx.Chunk[cx, cy];
                    if (cell.HasTile)
                    {
                        continue;
                    }

                    cell.HasTile = true;
                    cell.TileType = GemTile;
                    cell.FrameX = 0;
                    cell.FrameY = 0;
                    ctx.Chunk[cx, cy] = cell;
                }
            }
        }
    }

    /// <summary>原版把 rand(12) 映射成宝石样式 0..5（11 及以上是 5）。</summary>
    internal static int MapGemStyle(int roll)
    {
        if (roll < 3)
        {
            return 0;
        }

        if (roll < 6)
        {
            return 1;
        }

        if (roll < 8)
        {
            return 2;
        }

        if (roll < 10)
        {
            return 3;
        }

        return roll >= 11 ? 5 : 4;
    }
}
