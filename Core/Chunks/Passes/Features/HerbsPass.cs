using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地下草药。对应原版 "Herbs"（AddGenPasses 第 76 项，WorldGen.cs:15442）。
///
/// 原版：次数 = maxTilesX * 1.7，每次调用 PlantAlch()：
///   x = rand(20, maxTilesX-20)；
///   y 起点按权重选：40% 从岩层下半段、10% 从地表以下任意、其余从地表以下；
///   向下找第一个实心块，要求正上方为空且无液体；
///   统计半径 15 内已有草药数（Main.tileAlch），少于 5 才继续；
///   最后按底块类型决定草药样式：草/神圣草 → 0，丛林草 → 1，泥土/泥 → 2，沙 → 3，其余按默认。
///
/// 无限世界：次数按每列 1.7 次折算（200 列 → 340 次/chunk），
/// 底块到样式的映射保持原版语义，草药 tile = 82 + style。
/// </summary>
public sealed class HerbsPass : ChunkGenPass
{
    private const ushort HerbBaseTile = 82;
    private const int AttemptsPerChunk = 340;

    /// <summary>原版同一片区内允许的最大草药数量。</summary>
    private const int MaxHerbsNearby = 5;

    /// <summary>原版统计邻域半径（15 格 × maxTilesX/4200）。</summary>
    private const int NearbyRadius = 15;

    private const int SaltX = 9801;
    private const int SaltY = 9802;
    private const int SaltStyle = 9803;

    private readonly int _regionalVersion;

    public HerbsPass() : this(0)
    {
    }

    internal HerbsPass(int regionalVersion)
        : base("Herbs", 0.6f,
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

        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;

        for (int i = 0; i < AttemptsPerChunk; i++)
        {
            long key = ctx.ChunkStartX * 131L + i;
            int localX = ctx.HashRange(key, SaltX, 20, Math.Max(21, width - 20));

            int depthRoll = ctx.Hash(key, SaltY) % 100;
            int minY;
            if (depthRoll < 40)
            {
                minY = Math.Max(1, (rockBase + ctx.MaxTilesY) / 2);
            }
            else if (depthRoll < 50)
            {
                minY = 20;
            }
            else
            {
                minY = Math.Max(1, surfaceBase);
            }

            int maxY = Math.Min(height - 21, ctx.MaxTilesY - 21 - ctx.ChunkStartY);
            int startY = ctx.HashRange(key, SaltY + 1, Math.Min(minY - ctx.ChunkStartY, maxY - 1), maxY);
            if (startY < 0)
            {
                startY = 0;
            }

            int groundY = -1;
            for (int y = startY; y < height - 20; y++)
            {
                if (ctx.Chunk[localX, y].HasTile)
                {
                    groundY = y;
                    break;
                }
            }

            if (groundY <= 1)
            {
                continue;
            }

            TileSnapshot above = ctx.Chunk[localX, groundY - 1];
            if (above.HasTile || above.LiquidAmount != 0)
            {
                continue;
            }

            TileSnapshot ground = ctx.Chunk[localX, groundY];
            if (!ground.HasTile)
            {
                continue;
            }

            if (CountNearbyHerbs(ctx, localX, groundY) >= MaxHerbsNearby)
            {
                continue;
            }

            int style = ResolveHerbStyle(ctx, localX, groundY, key);
            if (style < 0)
            {
                continue;
            }

            above.HasTile = true;
            above.TileType = (ushort)(HerbBaseTile + style);
            above.FrameX = 0;
            above.FrameY = 0;
            ctx.Chunk[localX, groundY - 1] = above;
        }
    }

    private static int CountNearbyHerbs(ChunkGenContext ctx, int localX, int localY)
    {
        int count = 0;
        int minX = Math.Max(0, localX - NearbyRadius);
        int maxX = Math.Min(ctx.Geometry.Width - 1, localX + NearbyRadius);
        int minY = Math.Max(0, localY - NearbyRadius);
        int maxY = Math.Min(ctx.Geometry.Height - 1, localY + NearbyRadius);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.HasTile && tile.TileType >= HerbBaseTile && tile.TileType <= HerbBaseTile + 6)
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// 原版按底块类型选择草药样式：草/神圣草 0、丛林草 1、泥土/泥 2、沙 3，
    /// 其余底块（雪、石等）不种草药。
    /// </summary>
    private static int ResolveHerbStyle(ChunkGenContext ctx, int localX, int localY, long key)
    {
        ushort ground = ctx.Chunk[localX, localY].TileType;
        int baseStyle = ground switch
        {
            TileID.Grass => 0,
            TileID.HallowedGrass => 0,
            TileID.JungleGrass => 1,
            TileID.Dirt => 2,
            TileID.Mud => 2,
            TileID.Sand => 3,
            _ => -1
        };

        if (baseStyle < 0)
        {
            return -1;
        }

        // 原版每种底块只对应一种草药，样式漂移只用于让群落看起来不单调。
        int drift = ctx.Hash(key, SaltStyle) % 3;
        return Math.Clamp(baseStyle + drift - 1, 0, 6);
    }
}
