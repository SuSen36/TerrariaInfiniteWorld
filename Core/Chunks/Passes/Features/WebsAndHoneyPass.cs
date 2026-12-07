using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 蜘蛛洞的蛛网与蜂巢的蜂蜜。对应原版 "Webs And Honey"（AddGenPasses 第 79 项，WorldGen.cs:15466）。
///
/// 原版逐列扫 [worldSurface, maxTilesY - 100)：
///   墙 86（蜘蛛洞墙）→ 该格有液体就改成蜂蜜；1/3 概率再撒一团蛛网；
///   墙 62（蜂巢墙）  → 清空该格液体；
///   墙 62 且该格为空 → 1/10 概率跳过，否则看 5x5 邻域是否有实心块，有就放蛛网(51)。
///
/// 无限世界：直接遍历本 chunk 的列（不再限定 [100, maxTilesX - 100] 的边界保护，
/// 因为 chunk 本身已经裁剪了范围），墙/液体判定与原版一致。
/// </summary>
public sealed class WebsAndHoneyPass : ChunkGenPass
{
    private const int SpiderWall = 86;
    private const int HiveWall = 62;

    /// <summary>原版 PlaceTight 的蛛网团半径。</summary>
    private const int WebClusterRadius = 3;

    private const int SaltWeb = 8701;

    private readonly int _regionalVersion;

    public WebsAndHoneyPass() : this(0)
    {
    }

    internal WebsAndHoneyPass(int regionalVersion)
        : base("Webs And Honey", 0.6f,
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
        int surfaceY = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            int startY = Math.Max(0, surfaceY - ctx.ChunkStartY);
            for (int y = startY; y < height; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                long globalX = ctx.ChunkStartX + x;
                int globalY = ctx.ChunkStartY + y;

                if (tile.WallType == SpiderWall)
                {
                    if (tile.LiquidAmount > 0)
                    {
                        tile.LiquidKind = LiquidKind.Honey;
                        ctx.Chunk[x, y] = tile;
                    }

                    if (ctx.Hash(globalX * 31L + globalY, SaltWeb) % 3 == 0)
                    {
                        PlaceWebCluster(ctx, x, y, globalX, globalY);
                    }
                }
                else if (tile.WallType == HiveWall)
                {
                    if (tile.LiquidAmount > 0)
                    {
                        tile.LiquidAmount = 0;
                        ctx.Chunk[x, y] = tile;
                    }

                    if (!tile.HasTile && ctx.Hash(globalX * 31L + globalY, SaltWeb + 1) % 10 != 0)
                    {
                        if (HasSolidNeighbour(ctx, x, y))
                        {
                            tile.HasTile = true;
                            tile.TileType = TileID.Cobweb;
                            tile.FrameX = 0;
                            tile.FrameY = 0;
                            ctx.Chunk[x, y] = tile;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// 原版 PlaceTight：在以 (x, y) 为中心的方形范围内撒蛛网，只填非实心格。
    /// </summary>
    private static void PlaceWebCluster(ChunkGenContext ctx, int localX, int localY, long globalX, int globalY)
    {
        for (int dx = -WebClusterRadius; dx <= WebClusterRadius; dx++)
        {
            for (int dy = -WebClusterRadius; dy <= WebClusterRadius; dy++)
            {
                int x = localX + dx;
                int y = localY + dy;
                if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
                {
                    continue;
                }

                if (ctx.Hash((globalX + dx) * 31L + (globalY + dy), SaltWeb + 2) % 4 != 0)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.HasTile)
                {
                    continue;
                }

                tile.HasTile = true;
                tile.TileType = TileID.Cobweb;
                tile.FrameX = 0;
                tile.FrameY = 0;
                ctx.Chunk[x, y] = tile;
            }
        }
    }

    private static bool HasSolidNeighbour(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = -2; dx <= 2; dx++)
        {
            for (int dy = -2; dy <= 2; dy++)
            {
                int x = localX + dx;
                int y = localY + dy;
                if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
                {
                    continue;
                }

                if (ctx.Chunk[x, y].HasTile)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
