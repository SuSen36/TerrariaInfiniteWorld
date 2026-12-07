using System;
using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地下随机宝石。对应原版 "Random Gems"（AddGenPasses 第 87 项，WorldGen.cs:16139）。
///
/// 原版两段：
///   1. 遍历 maxTilesX 次：x 随机，y ∈ [rockLayer, maxTilesY - 300)；
///      若该格为空、无岩浆、不是地牢墙且墙不是 27，就放一颗 178，
///      样式由 rand(12) 映射到 0..5；
///   2. 再遍历 maxTilesX 次：y ∈ [worldSurface, maxTilesY - 300)；
///      若该格为空、无岩浆且墙是 216 或 187，就在 1..3 的随机小方块里放 178，样式固定 6。
///
/// 无限世界：两段都按「每列一次」折算（200 次/chunk），位置由 Hash 派生。
/// </summary>
public sealed class RandomGemsPass : ChunkGenPass
{
    private const ushort GemTile = 178;
    private const int AmberStyle = 6;

    private const int SaltDeepY = 9701;
    private const int SaltDeepStyle = 9702;
    private const int SaltShallowY = 9703;
    private const int SaltBox = 9704;

    private readonly int _regionalVersion;

    public RandomGemsPass() : this(0)
    {
    }

    internal RandomGemsPass(int regionalVersion)
        : base("Random Gems", 0.5f,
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
        int rockBase = (int)ctx.RockLayerBase;
        int surfaceBase = (int)ctx.WorldSurfaceBase;

        PlaceDeepGems(ctx, width, height, rockBase);
        PlaceAmberPockets(ctx, width, height, surfaceBase);
    }

    /// <summary>原版第一段：岩层以下的单颗宝石。</summary>
    private static void PlaceDeepGems(ChunkGenContext ctx, int width, int height, int rockBase)
    {
        int minY = Math.Max(1, rockBase);
        int maxY = Math.Min(ctx.MaxTilesY - 300, ctx.MaxTilesY - 1);
        if (minY >= maxY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            int globalY = ctx.HashRange(globalX, SaltDeepY, minY, maxY);
            int localY = globalY - ctx.ChunkStartY;
            if (localY < 0 || localY >= height)
            {
                continue;
            }

            TileSnapshot tile = ctx.Chunk[x, localY];
            if (tile.HasTile || tile.LiquidKind == LiquidKind.Lava)
            {
                continue;
            }

            if (Main.wallDungeon[tile.WallType] || tile.WallType == 27)
            {
                continue;
            }

            // 宝石种类由 frameX 表达，统一交给生成结束后的 SectionTileFrame 决定样式，
            // 这里只保证图格落位正确。
            tile.HasTile = true;
            tile.TileType = GemTile;
            tile.FrameX = 0;
            tile.FrameY = 0;
            ctx.Chunk[x, localY] = tile;
        }
    }

    /// <summary>原版第二段：琥珀色宝石（墙 216/187）的小方块。</summary>
    private static void PlaceAmberPockets(ChunkGenContext ctx, int width, int height, int surfaceBase)
    {
        int minY = Math.Max(1, surfaceBase);
        int maxY = Math.Min(ctx.MaxTilesY - 300, ctx.MaxTilesY - 1);
        if (minY >= maxY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            int globalY = ctx.HashRange(globalX, SaltShallowY, minY, maxY);
            int localY = globalY - ctx.ChunkStartY;
            if (localY < 0 || localY >= height)
            {
                continue;
            }

            TileSnapshot anchor = ctx.Chunk[x, localY];
            if (anchor.HasTile || anchor.LiquidKind == LiquidKind.Lava)
            {
                continue;
            }

            if (anchor.WallType != 216 && anchor.WallType != 187)
            {
                continue;
            }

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
}
