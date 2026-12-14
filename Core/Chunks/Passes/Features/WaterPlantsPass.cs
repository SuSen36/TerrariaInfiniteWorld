using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 水生植物。对应原版 "Water Plants"（AddGenPasses 第 94 项，WorldGen.cs:17242）。
///
/// 原版逐列扫 [20, maxTilesX-20) × [1, worldSurface)：
///   1/5 概率且该格有液体、且为空 → 1/2 放荷叶(518)、否则放香蒲(201) 并向上生长若干节；
///   之后若该格为空或已是香蒲/竹笋，再尝试放竹子（10..20 节）；
///   最后在水下从 UnderworldLayer 往上扫：沙(53)（2/3 概率）或 549 → GrowCheckSeaweed。
///
/// 无限世界：逐列处理本 chunk；荷叶/香蒲/海草按上述 tile 直接落格，
/// 竹子的多节生长由 RegionalWaterPlantsVersion 的区域批次 PlaceBamboo/CheckBamboo 实现
/// （见 RegionalTerrain.WaterPlants），按水深与相邻节计数逐节生长。
/// 原版的「已有植物就不重复放」通过落格前的空格检查近似。
/// </summary>
public sealed partial class WaterPlantsPass : ChunkGenPass
{
    private const ushort LilyPadTile = 518;
    private const ushort CattailTile = 201;
    private const ushort SeaweedTile = 549;
    private const ushort SandTile = 53;

    private const int SaltRoll = 9501;
    private const int SaltKind = 9502;
    private const int SaltWeed = 9503;

    private readonly int _regionalVersion;

    public WaterPlantsPass() : this(0)
    {
    }

    internal WaterPlantsPass(int regionalVersion)
        : base("Water Plants", 0.6f,
            category: PassCategory.SurfaceDecoration,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        int version = _regionalVersion;
        BatchField layer;
        lock (region.GenerationLock)
        {
            layer = region.GenerationInput(ctx, version);
            if (!layer.Published)
            {
                GenerateWaterPlants(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceBase = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            int startY = Math.Max(1, 0);
            int limit = Math.Min(height - 2, surfaceBase - ctx.ChunkStartY);
            for (int y = startY; y < limit; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.LiquidAmount <= 0 || tile.LiquidType != LiquidID.Water)
                {
                    continue;
                }

                long globalX = ctx.ChunkStartX + x;
                int globalY = ctx.ChunkStartY + y;
                long key = globalX * 31L + globalY;

                if (ctx.Hash(key, SaltRoll) % 5 != 0)
                {
                    continue;
                }

                if (tile.HasTile)
                {
                    continue;
                }

                bool lily = ctx.Hash(key, SaltKind) % 2 == 0;
                tile.HasTile = true;
                tile.TileType = lily ? LilyPadTile : CattailTile;
                tile.FrameX = 0;
                tile.FrameY = 0;
                ctx.Chunk[x, y] = tile;
            }

            // 水下海草：从地表往下找水面下的沙，2/3 概率长海草。
            // 海草要写入支撑块的上一格，首行的上一格属于相邻区块。
            int weedStart = Math.Max(1, surfaceBase - ctx.ChunkStartY);
            for (int y = weedStart; y < height - 3; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile)
                {
                    continue;
                }

                long globalX = ctx.ChunkStartX + x;
                int globalY = ctx.ChunkStartY + y;
                if (tile.TileType != SandTile && tile.TileType != SeaweedTile)
                {
                    continue;
                }

                if (tile.TileType == SandTile && ctx.Hash(globalX * 31L + globalY, SaltWeed) % 3 == 0)
                {
                    continue;
                }

                TileSnapshot above = ctx.Chunk[x, y - 1];
                if (above.HasTile || above.LiquidAmount < 200)
                {
                    continue;
                }

                above.HasTile = true;
                above.TileType = SeaweedTile;
                above.FrameX = 0;
                above.FrameY = 0;
                ctx.Chunk[x, y - 1] = above;
            }
        }
    }
}
