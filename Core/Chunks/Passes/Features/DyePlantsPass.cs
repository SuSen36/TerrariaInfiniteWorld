using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 染料植物。对应原版 "Dye Plants"（AddGenPasses 第 77 项，WorldGen.cs:15456）。
///
/// 原版：遍历 maxTilesX 次，每次调用 plantDye(rand(100, maxTilesX-100), rand(100, UnderworldLayer))：
///   目标格必须实心；正上方必须为空或可覆盖的植物类（3/51/61/73/74/184）；
///   统计 90 格半径内是否已有 227（染料植物），有就放弃，避免成片；
///   草(2)/神圣草(109) 放样式 0，丛林草(60) 放另一档，其他底块按表；
///   最后统一执行 MatureTheHerbPlants 与 GrowGlowTulips 让部分植物直接成熟。
///
/// 无限世界：次数按每列 1 次折算（200 次/chunk），底块到样式的映射保持原版语义，
/// 植物 tile 固定 227；成熟化交给运行时的草药生长逻辑，不在生成期处理。
/// </summary>
public sealed partial class DyePlantsPass : ChunkGenPass
{
    private const ushort DyePlantTile = 227;

    /// <summary>原版统计邻域半径。</summary>
    private const int NearbyRadius = 90;

    private const int SaltX = 9901;
    private const int SaltY = 9902;
    private const int SaltStyle = 9903;

    private readonly int _regionalVersion;

    public DyePlantsPass() : this(0)
    {
    }

    internal DyePlantsPass(int regionalVersion)
        : base("Dye Plants", 0.6f,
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
                GenerateDyePlants(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width < 8 || height < 8)
        {
            return;
        }

        int surfaceBase = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            long key = ctx.ChunkStartX * 131L + x;
            int minY = Math.Max(1, 0);
            int maxY = Math.Max(minY + 1, surfaceBase - ctx.ChunkStartY);
            if (maxY <= minY)
            {
                continue;
            }

            int startY = ctx.HashRange(key, SaltY, minY, maxY);
            int groundY = -1;
            for (int y = startY; y < Math.Min(height, maxY); y++)
            {
                if (ctx.Chunk[x, y].HasTile)
                {
                    groundY = y;
                    break;
                }
            }

            if (groundY <= 0)
            {
                continue;
            }

            TileSnapshot above = ctx.Chunk[x, groundY - 1];
            if (above.HasTile && !IsPlantLike(above.TileType))
            {
                continue;
            }

            TileSnapshot ground = ctx.Chunk[x, groundY];
            int style = ResolveStyle(ctx, ground.TileType, key);
            if (style < 0)
            {
                continue;
            }

            if (HasNearbyDyePlant(ctx, x, groundY))
            {
                continue;
            }

            above.HasTile = true;
            above.TileType = DyePlantTile;
            above.FrameX = (short)(style * 18);
            above.FrameY = 0;
            ctx.Chunk[x, groundY - 1] = above;
        }
    }

    private static bool IsPlantLike(ushort tileType)
    {
        return tileType == 3 || tileType == 51 || tileType == 61 || tileType == 73 || tileType == 74 || tileType == 184;
    }

    /// <summary>原版按底块类型选样式：草/神圣草 → 0 起，丛林草 → 另一档，泥土系 → 8..11。</summary>
    private static int ResolveStyle(ChunkGenContext ctx, ushort groundType, long key)
    {
        int baseStyle;
        if (groundType == TileID.Grass || groundType == TileID.HallowedGrass)
        {
            baseStyle = 0;
        }
        else if (groundType == TileID.JungleGrass)
        {
            baseStyle = 4;
        }
        else if (groundType == TileID.Dirt || groundType == TileID.Mud
            || groundType == TileID.SnowBlock || groundType == TileID.IceBlock)
        {
            baseStyle = 8;
        }
        else
        {
            return -1;
        }

        return baseStyle + ctx.Hash(key, SaltStyle) % 4;
    }

    private static bool HasNearbyDyePlant(ChunkGenContext ctx, int localX, int localY)
    {
        int minX = Math.Max(0, localX - NearbyRadius);
        int maxX = Math.Min(ctx.Geometry.Width - 1, localX + NearbyRadius);
        int minY = Math.Max(0, localY - NearbyRadius);
        int maxY = Math.Min(ctx.Geometry.Height - 1, localY + NearbyRadius);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.HasTile && tile.TileType == DyePlantTile)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
