using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 宝石树（原版 pass 名为 "Stalac"，AddGenPasses 第 95 项，WorldGen.cs:17309）。
///
/// 原版逐格扫 [20, maxTilesX-20) × [worldSurface, maxTilesY-20)：
///   条件为 `(tenthAnniversary || drunkWorldGen || genRand.Next(5) == 0)` 且正上方无液体；
///   用 rand(7) 在 583..589 之间选一种宝石树，然后 TryGrowingTreeByType(type, i, j)。
/// 583..589 对应 7 种宝石树（琥珀/紫晶/黄玉/蓝玉/翡翠/红玉/钻石）。
///
/// 无限世界：逐列处理本 chunk，1/5 概率作为候选；地表必须是草/雪地/沙，
/// 树干按「竖直柱 + 顶部两格冠」的简化形态写入，宝石种类由 Hash 选。
/// 原版的完整树形（多级分枝与 frame 表）依赖树物件系统，这里不复制。
/// </summary>
public sealed class StalacPass : ChunkGenPass
{
    private const ushort MinGemTreeTile = 583;
    private const int GemTreeVariants = 7;

    private const int SaltRoll = 10101;
    private const int SaltVariant = 10102;
    private const int SaltHeight = 10103;

    private readonly int _regionalVersion;

    public StalacPass() : this(0)
    {
    }

    internal StalacPass(int regionalVersion)
        : base("Stalac", 0.5f,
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
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width < 40 || height < 40)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            if (ctx.Hash(globalX, SaltRoll) % 5 != 0)
            {
                continue;
            }

            int groundY = FindGround(ctx, x);
            if (groundY <= 2)
            {
                continue;
            }

            TileSnapshot ground = ctx.Chunk[x, groundY];
            if (!ground.HasTile)
            {
                continue;
            }

            bool plantable = ground.TileType == TileID.Grass
                || ground.TileType == TileID.SnowBlock
                || ground.TileType == TileID.Sand
                || ground.TileType == TileID.JungleGrass;
            if (!plantable)
            {
                continue;
            }

            TileSnapshot above = ctx.Chunk[x, groundY - 1];
            if (above.HasTile || above.LiquidAmount != 0)
            {
                continue;
            }

            ushort treeTile = (ushort)(MinGemTreeTile + ctx.Hash(globalX, SaltVariant) % GemTreeVariants);
            int trunkHeight = ctx.HashRange(globalX, SaltHeight, 3, 9);

            for (int i = 1; i <= trunkHeight; i++)
            {
                int y = groundY - i;
                if (y < 1 || y >= height)
                {
                    break;
                }

                TileSnapshot cell = ctx.Chunk[x, y];
                if (cell.HasTile)
                {
                    break;
                }

                cell.HasTile = true;
                cell.TileType = treeTile;
                cell.FrameX = 0;
                cell.FrameY = 0;
                ctx.Chunk[x, y] = cell;
            }
        }
    }

    private static int FindGround(ChunkGenContext ctx, int localX)
    {
        int startY = Math.Max(0, (int)ctx.WorldSurfaceBase - ctx.ChunkStartY - 20);
        for (int y = startY; y < ctx.Geometry.Height; y++)
        {
            if (ctx.Chunk[localX, y].HasTile)
            {
                return y;
            }
        }

        return -1;
    }
}
