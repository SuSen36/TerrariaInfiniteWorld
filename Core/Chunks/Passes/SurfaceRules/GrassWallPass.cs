using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 地表草墙。对应原版 "Grass Wall"（AddGenPasses 第 74 项，WorldGen.cs:15152）。
///
/// 原版分两轮：
///   1. 逐格 1/4 概率：若该格是草(2) 且墙是泥土墙(2) 或草墙(63)，并且邻域存在
///      「无墙且非实心」的格，就把邻域里「墙 2 或 15 且非实心」的格蔓成草墙(63)；
///   2. 逐格：草墙(63) 有 1/10 概率变成另一档草墙(65)；泥土(0) 的邻域只要有墙 63/65
///      就执行一次普通草蔓延。
///
/// 无限世界：两轮都只遍历本 chunk；「邻域」在 chunk 边界处按已生成的部分处理，
/// 不跨 chunk 读取，因此不会因为邻 chunk 未生成而把草墙切断在一条直线上。
/// </summary>
public sealed class GrassWallPass : ChunkGenPass
{
    private const ushort DirtWall = 2;
    private const ushort DirtWallAlt = 15;
    private const ushort GrassWall = 63;
    private const ushort GrassWallAlt = 65;

    private const int SaltRoll = 8801;

    private readonly int _regionalVersion;

    public GrassWallPass() : this(0)
    {
    }

    internal GrassWallPass(int regionalVersion)
        : base("Grass Wall", 0.5f,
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
        SpreadGrassWall(ctx);
        FinishGrassWall(ctx);
    }

    /// <summary>
    /// 原版第一轮：草块 + 泥/草墙，邻域有空气时把泥墙蔓成草墙。
    /// </summary>
    private static void SpreadGrassWall(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceY = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            int startY = Math.Max(0, surfaceY - ctx.ChunkStartY);
            for (int y = startY; y < height; y++)
            {
                long globalX = ctx.ChunkStartX + x;
                int globalY = ctx.ChunkStartY + y;
                if (ctx.Hash(globalX * 31L + globalY, SaltRoll) % 4 != 0)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || tile.TileType != TileID.Grass)
                {
                    continue;
                }

                if (tile.WallType != DirtWall && tile.WallType != GrassWall)
                {
                    continue;
                }

                if (!HasOpenNeighbour(ctx, x, y))
                {
                    continue;
                }

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int nx = x + dx;
                        int ny = y + dy;
                        if (nx < 0 || nx >= width || ny < 0 || ny >= height)
                        {
                            continue;
                        }

                        TileSnapshot neighbour = ctx.Chunk[nx, ny];
                        if (neighbour.HasTile)
                        {
                            continue;
                        }

                        if (neighbour.WallType != DirtWall && neighbour.WallType != DirtWallAlt)
                        {
                            continue;
                        }

                        neighbour.WallType = GrassWall;
                        ctx.Chunk[nx, ny] = neighbour;
                    }
                }
            }
        }
    }

    /// <summary>
    /// 原版第二轮：草墙有 1/10 换成另一档，泥土邻域有草墙时长草。
    /// </summary>
    private static void FinishGrassWall(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceY = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            int startY = Math.Max(0, surfaceY - ctx.ChunkStartY);
            for (int y = startY + 10; y < height; y++)
            {
                long globalX = ctx.ChunkStartX + x;
                int globalY = ctx.ChunkStartY + y;
                TileSnapshot tile = ctx.Chunk[x, y];

                if (tile.WallType == GrassWall && ctx.Hash(globalX * 31L + globalY, SaltRoll + 1) % 10 == 0)
                {
                    tile.WallType = GrassWallAlt;
                    ctx.Chunk[x, y] = tile;
                    continue;
                }

                if (!tile.HasTile || tile.TileType != TileID.Dirt)
                {
                    continue;
                }

                if (HasGrassWallNeighbour(ctx, x, y))
                {
                    GrassSpreadChunkProxy(ctx, x, y);
                }
            }
        }
    }

    private static void GrassSpreadChunkProxy(ChunkGenContext ctx, int localX, int localY)
    {
        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.TileType = TileID.Grass;
        ctx.Chunk[localX, localY] = tile;
    }

    private static bool HasOpenNeighbour(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int x = localX + dx;
                int y = localY + dy;
                if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile && tile.WallType == 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasGrassWallNeighbour(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int x = localX + dx;
                int y = localY + dy;
                if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
                {
                    continue;
                }

                ushort wall = ctx.Chunk[x, y].WallType;
                if (wall == GrassWall || wall == GrassWallAlt)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
