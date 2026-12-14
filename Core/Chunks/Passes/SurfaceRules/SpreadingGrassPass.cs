using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>
/// 地表草蔓延与表层材质扩散。对应原版 "Spreading Grass"（AddGenPasses 第 70 项，WorldGen.cs:14002）。
///
/// 原版两轮：
///   1. 逐格扫 [50, maxTilesX-50) × [50, worldSurface]：
///      丛林草(60) 的 3×3 邻域里，泥土(0) 若有空气则变丛林草、否则变泥(59)；
///      石(1)/黏土(40)/矿 的 3×3 邻域里若存在空气且能识别出主导地表材质
///     （沙 53、泥 59、丛林草 60、冰 147、雪 161、腐化 199/23），就整格替换成该材质。
///   2. 逐列从上往下：上方有空气时遇到泥土(0) 就执行 SpreadGrass(0 → 2)。
///
/// 无限世界：丛林范围用群系判定代替 GenVars.jungleMinX/MaxX；两轮都只遍历本 chunk，
/// 第二轮的草蔓延复用 GrassSpreadChunk（邻域有空气才长草，并向相邻泥土递归）。
/// </summary>
public sealed partial class SpreadingGrassPass : ChunkGenPass
{
    private const ushort DirtTile = 0;
    private const ushort StoneTile = 1;
    private const ushort GrassTile = 2;
    private const ushort ClayTile = 40;
    private const ushort SandTile = 53;
    private const ushort MudTile = 59;
    private const ushort JungleGrassTile = 60;
    private const ushort IceTile = 147;
    private const ushort SnowTile = 161;
    private const ushort CorruptGrassTile = 23;
    private const ushort CrimsonGrassTile = 199;

    private readonly int _regionalVersion;

    public SpreadingGrassPass() : this(0)
    {
    }

    internal SpreadingGrassPass(int regionalVersion)
        : base("Spreading Grass", 0.8f,
            category: PassCategory.BiomeMaterial,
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
                Generate(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        SpreadJungleAndSurfaceMaterials(ctx);
        SeedSurfaceGrass(ctx);
    }

    /// <summary>原版第一轮：丛林草蔓延，以及石/黏土/矿按邻域主导材质替换。</summary>
    private static void SpreadJungleAndSurfaceMaterials(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceBase = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            int limit = Math.Min(height - 1, surfaceBase - ctx.ChunkStartY);
            for (int y = 0; y <= limit; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile)
                {
                    continue;
                }

                if (tile.TileType == JungleGrassTile)
                {
                    SpreadJungleGrassNeighbourhood(ctx, x, y);
                    continue;
                }

                bool convertible = tile.TileType == StoneTile
                    || tile.TileType == ClayTile
                    || TileID.Sets.Ore[tile.TileType];
                if (!convertible)
                {
                    continue;
                }

                TryConvertSurfaceMaterial(ctx, x, y);
            }
        }
    }

    private static void SpreadJungleGrassNeighbourhood(ChunkGenContext ctx, int localX, int localY)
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

                TileSnapshot neighbour = ctx.Chunk[x, y];
                if (!neighbour.HasTile || neighbour.TileType != DirtTile)
                {
                    continue;
                }

                bool openAbove = y - 1 >= 0 && !ctx.Chunk[x, y - 1].HasTile;
                neighbour.TileType = openAbove ? JungleGrassTile : MudTile;
                ctx.Chunk[x, y] = neighbour;
            }
        }
    }

    /// <summary>
    /// 原版第二段的判定：3×3 内只要有空气，就取邻域的主导体表层材质覆盖当前格。
    /// 沙优先（一旦出现沙就固定为沙），其后是泥/丛林草/冰/雪/腐化/猩红。
    /// </summary>
    private static void TryConvertSurfaceMaterial(ChunkGenContext ctx, int localX, int localY)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        ushort dominant = 0;
        bool hasOpen = false;

        for (int dx = -3; dx <= 3; dx++)
        {
            for (int dy = -3; dy <= 3; dy++)
            {
                int x = localX + dx;
                int y = localY + dy;
                if (x < 0 || x >= width || y < 0 || y >= height)
                {
                    continue;
                }

                TileSnapshot neighbour = ctx.Chunk[x, y];
                if (neighbour.HasTile)
                {
                    if (neighbour.TileType == SandTile)
                    {
                        dominant = SandTile;
                    }
                    else if (dominant != SandTile
                        && (neighbour.TileType == MudTile
                            || neighbour.TileType == JungleGrassTile
                            || neighbour.TileType == IceTile
                            || neighbour.TileType == SnowTile
                            || neighbour.TileType == CorruptGrassTile
                            || neighbour.TileType == CrimsonGrassTile))
                    {
                        dominant = neighbour.TileType;
                    }
                }
                else if (y < localY && neighbour.WallType == 0)
                {
                    hasOpen = true;
                }
            }
        }

        if (!hasOpen || dominant == 0)
        {
            return;
        }

        bool openAbove = localY - 1 >= 0 && !ctx.Chunk[localX, localY - 1].HasTile;

        if (dominant == CorruptGrassTile || dominant == CrimsonGrassTile)
        {
            if (openAbove)
            {
                return;
            }
        }
        else if (dominant == MudTile || dominant == JungleGrassTile)
        {
            dominant = openAbove ? JungleGrassTile : MudTile;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.TileType = dominant;
        ctx.Chunk[localX, localY] = tile;
    }

    /// <summary>原版第二轮：逐列表层泥土长草。</summary>
    private static void SeedSurfaceGrass(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceBase = (int)ctx.WorldSurfaceBase;

        for (int x = 0; x < width; x++)
        {
            int limit = Math.Min(height - 1, surfaceBase - ctx.ChunkStartY);
            bool openAbove = true;
            for (int y = 0; y <= limit; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.HasTile)
                {
                    if (openAbove && tile.TileType == DirtTile)
                    {
                        GrassSpreadChunk.Spread(ctx, x, y, DirtTile, GrassTile);
                    }

                    openAbove = false;
                }
                else if (tile.WallType == 0)
                {
                    openAbove = true;
                }
            }
        }
    }
}
