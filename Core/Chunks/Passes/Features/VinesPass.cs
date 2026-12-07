using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地表与丛林的垂藤。对应原版 "Vines"（AddGenPasses 第 81 项，WorldGen.cs:15635）。
///
/// 原版分两段：
///   1. 普通藤：逐列从 y=0 扫到 worldSurface，维护 remaining（剩余藤长）。
///      草(2) 且 GrowMoreVines 成立时，rand(5) &lt; 3 则 remaining = rand(1,10)；
///      藤的 tile 默认 52，若该格或下方墙是 68/65/66/63 则用 382（丛林藤）。
///      往下每遇到空格就把 remaining 消耗一格。
///   2. 丛林藤：逐列从 y=5 扫到 maxTilesY-5，丛林草(60) 且 GrowMoreVines 成立时，
///      向下用 tile 62 生成藤蔓。
///
/// GrowMoreVines 的语义是「邻域 4×6×10 内已有藤蔓就不再长」，用来避免藤蔓成片。
///
/// 无限世界：两段都只遍历本 chunk；GrowMoreVines 只在 chunk 内判定，
/// 边界列可能比原版多长一两根，但不会出现整片空白。
/// </summary>
public sealed class VinesPass : ChunkGenPass
{
    private const ushort VineTile = 52;
    private const ushort JungleVineTile = 382;
    private const ushort JungleVineTileAlt = 62;

    private const int SaltRoll = 9201;
    private const int SaltLength = 9202;
    private const int SaltJungleRoll = 9203;

    private readonly int _regionalVersion;

    public VinesPass() : this(0)
    {
    }

    internal VinesPass(int regionalVersion)
        : base("Vines", 0.6f,
            category: PassCategory.SurfaceDecoration,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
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
        GrowSurfaceVines(ctx);
        GrowJungleVines(ctx);
    }

    private static void GrowSurfaceVines(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        for (int x = 0; x < width; x++)
        {
            int surfaceY = ctx.SurfaceYInt[x];
            int localSurface = surfaceY - ctx.ChunkStartY;
            if (localSurface <= 0)
            {
                continue;
            }

            int limit = Math.Min(height - 1, localSurface);
            int remaining = 0;

            for (int y = 0; y <= limit; y++)
            {
                long globalX = ctx.ChunkStartX + x;
                int globalY = ctx.ChunkStartY + y;
                TileSnapshot tile = ctx.Chunk[x, y];

                if (remaining > 0 && !tile.HasTile)
                {
                    tile.HasTile = true;
                    tile.TileType = ShouldUseJungleVine(ctx, x, y) ? JungleVineTile : VineTile;
                    tile.FrameX = 0;
                    tile.FrameY = 0;
                    ctx.Chunk[x, y] = tile;
                    remaining--;
                    continue;
                }

                remaining = 0;

                if (!tile.HasTile || tile.TileType != TileID.Grass)
                {
                    continue;
                }

                if (!GrowMoreVines(ctx, x, y))
                {
                    continue;
                }

                if (ctx.Hash(globalX * 31L + globalY, SaltRoll) % 5 < 3)
                {
                    remaining = ctx.HashRange(globalX * 31L + globalY, SaltLength, 1, 10);
                }
            }
        }
    }

    private static void GrowJungleVines(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        for (int x = 0; x < width; x++)
        {
            int remaining = 0;
            for (int y = 5; y < height - 5; y++)
            {
                long globalX = ctx.ChunkStartX + x;
                int globalY = ctx.ChunkStartY + y;
                TileSnapshot tile = ctx.Chunk[x, y];

                if (remaining > 0 && !tile.HasTile)
                {
                    tile.HasTile = true;
                    tile.TileType = JungleVineTileAlt;
                    tile.FrameX = 0;
                    tile.FrameY = 0;
                    ctx.Chunk[x, y] = tile;
                    remaining--;
                    continue;
                }

                remaining = 0;

                if (!tile.HasTile || tile.TileType != TileID.JungleGrass)
                {
                    continue;
                }

                if (!GrowMoreVines(ctx, x, y))
                {
                    continue;
                }

                remaining = ctx.HashRange(globalX * 31L + globalY, SaltJungleRoll, 1, 10);
            }
        }
    }

    /// <summary>
    /// 原版 GrowMoreVines：邻域 4×6×10 内只要已有藤蔓就返回 false。
    /// 这里只扫描本 chunk，越界视为「没有藤蔓」。
    /// </summary>
    private static bool GrowMoreVines(ChunkGenContext ctx, int localX, int localY)
    {
        int minX = Math.Max(0, localX - 4);
        int maxX = Math.Min(ctx.Geometry.Width - 1, localX + 4);
        int minY = Math.Max(0, localY - 6);
        int maxY = Math.Min(ctx.Geometry.Height - 1, localY + 10);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.HasTile && TileID.Sets.IsVine[tile.TileType])
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool ShouldUseJungleVine(ChunkGenContext ctx, int localX, int localY)
    {
        ushort wall = ctx.Chunk[localX, localY].WallType;
        if (wall == 68 || wall == 65 || wall == 66 || wall == 63)
        {
            return true;
        }

        if (localY + 1 < ctx.Geometry.Height)
        {
            ushort belowWall = ctx.Chunk[localX, localY + 1].WallType;
            return belowWall == 68 || belowWall == 65 || belowWall == 66 || belowWall == 63;
        }

        return false;
    }
}
