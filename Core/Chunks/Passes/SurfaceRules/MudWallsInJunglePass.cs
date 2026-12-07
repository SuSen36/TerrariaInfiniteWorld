using System;
using TerrariaInfiniteWorld.Core.Biomes;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 丛林地表的泥墙。对应原版 "Muds Walls In Jungle"（AddGenPasses 第 89 项，WorldGen.cs:16215）。
///
/// 原版先从左、右两端扫出丛林草(60) 的边界，得到 jungleMinX / jungleMaxX，
/// 然后在该范围内把墙 2（泥土墙）或 59 改成 15（丛林泥墙）；
/// 边界两格内 1/2 概率跳过、三格内 1/3 概率跳过，让边缘过渡更自然。
///
/// 无限世界没有「世界最左/最右的丛林」：丛林由 BiomeStream 周期产出，
/// 因此直接用群系判定代替 jungleMinX/MaxX，边缘概率用列到本 chunk 内最近的
/// 非丛林列的距离近似。
/// </summary>
public sealed class MudWallsInJunglePass : ChunkGenPass
{
    private const ushort DirtWall = 2;
    private const ushort MudWall = 59;
    private const ushort JungleWall = 15;

    private const int SaltRoll = 9301;

    private readonly int _regionalVersion;

    public MudWallsInJunglePass() : this(0)
    {
    }

    internal MudWallsInJunglePass(int regionalVersion)
        : base("Muds Walls In Jungle", 0.5f,
            category: PassCategory.BiomeMaterial,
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
        int surfaceLimit = Math.Min(height, (int)ctx.WorldSurfaceBase - ctx.ChunkStartY + 20);
        if (surfaceLimit <= 0)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            if (ctx.BiomeStream.GetBiomeAt(globalX, 0) != BiomeType.Jungle)
            {
                continue;
            }

            // 原版边界保护：距丛林边缘 ≤3 格的列按概率跳过。
            int distanceToEdge = DistanceToNonJungle(ctx, x);
            for (int y = 0; y < surfaceLimit; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.WallType != DirtWall && tile.WallType != MudWall)
                {
                    continue;
                }

                long key = globalX * 31L + (ctx.ChunkStartY + y);
                if (distanceToEdge <= 2 && ctx.Hash(key, SaltRoll) % 2 != 0)
                {
                    continue;
                }

                if (distanceToEdge <= 3 && ctx.Hash(key, SaltRoll + 1) % 3 != 0)
                {
                    continue;
                }

                tile.WallType = JungleWall;
                ctx.Chunk[x, y] = tile;
            }
        }
    }

    /// <summary>本列到最近的非丛林列的横向距离（限制在 chunk 内）。</summary>
    private static int DistanceToNonJungle(ChunkGenContext ctx, int localX)
    {
        int width = ctx.Geometry.Width;
        for (int d = 1; d <= 4; d++)
        {
            int left = localX - d;
            int right = localX + d;
            bool leftOut = left < 0 || ctx.BiomeStream.GetBiomeAt(ctx.ChunkStartX + left, 0) != BiomeType.Jungle;
            bool rightOut = right >= width || ctx.BiomeStream.GetBiomeAt(ctx.ChunkStartX + right, 0) != BiomeType.Jungle;
            if (leftOut || rightOut)
            {
                return d;
            }
        }

        return 5;
    }
}
