using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 花岗岩群系。对应原版 "Granite"（AddGenPasses 第 16 项，WorldGen.cs:9612）。
///
/// 原版不调用 TileRunner：先在 [rockLayer + 20, maxTilesY - 220) 里按宽度分带抽 Count 个中心
/// （Count 随世界宽度缩放，小世界期望 6 个，带间距约 700 列），再交给 GraniteBiome.Place
/// 在 200x200 区域按压力写花岗岩（368）与花岗岩墙（180）。
///
/// 区块版把「全图 N 团」折成 PatchScatterChunk 的全局 X 分带撒点：
///   - 密度取原版每格概率，乘 chunk 格数（30000）得每 chunk 期望团数；分带间距回到 700 列。
///   - strength/steps 用等效 TileRunner 近似 200x200 压力场：团块直径 ≈ strength + 路径长度。
///   - addTile 保持 false：只把已有实心格换成花岗岩，不在空气里造方块。
/// </summary>
public sealed partial class GranitePass : BiomePass
{
    /// <summary>原版 Count 的缩放基准：小世界宽度 4200 列。</summary>
    private const double VanillaWorldWidth = 4200.0;

    /// <summary>Count 区间 4..8 的期望值；原版每个世界只抽一次，区块版取期望以保持确定性。</summary>
    private const double VanillaCountExpectation = 6.0;

    private const double ChunkWidth = ChunkGeometry.DefaultWidth;
    private const double ChunkHeight = ChunkGeometry.DefaultHeight;
    private const double ChunkTiles = ChunkWidth * ChunkHeight;

    /// <summary>
    /// 原版密度是一维 x 密度（每 700 列一个中心）；换成每格概率需要纵深基准，取 chunk 高度，
    /// 于是「密度 × 30000 格」恰好还原每 chunk 0.286 团、分带间距 700 列。
    /// </summary>
    private const double VanillaDensityPerTile =
        VanillaCountExpectation / (VanillaWorldWidth * ChunkHeight);

    /// <summary>原版 y 下限 rockLayer + 20；rockLayer 用 RockLayerBase 近似。</summary>
    private const int RockLayerTopPadding = 20;

    /// <summary>原版矩形高度把底部 200 格让开，加上起点 20 格偏移，最深中心在 maxTilesY - 221。</summary>
    private const int BottomPadding = 220;

    /// <summary>200x200 压力场的等效团块直径区间。</summary>
    private const int MinStrength = 80;
    private const int MaxStrength = 120;

    /// <summary>压力扩散的等效路径长度；strength + steps 覆盖约 200 格。</summary>
    private const int MinSteps = 70;
    private const int MaxSteps = 130;

    /// <summary>单团最大水平影响半径 steps + strength / 2，用于挑选需要重放的分带。</summary>
    private const int SearchRadius = 200;

    private const int SaltPatch = 9701;

    private readonly bool _regional;

    public GranitePass(bool regional = false)
        : base("Granite", BiomeType.Granite, 1.0f,
            category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        const int version = ChunkGenerator.RegionalGraniteVersion;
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
        int minY = (int)ctx.RockLayerBase + RockLayerTopPadding;
        int maxY = ctx.MaxTilesY - BottomPadding;
        if (maxY <= minY)
        {
            return;
        }

        double patchesPerChunk = VanillaDensityPerTile * ChunkTiles;
        if (patchesPerChunk <= 0.0)
        {
            return;
        }

        PatchScatterChunk.Run(
            ctx, SaltPatch, patchesPerChunk, SearchRadius,
            minY: minY, maxY: maxY,
            minStrength: MinStrength, maxStrength: MaxStrength,
            minSteps: MinSteps, maxSteps: MaxSteps,
            type: TileID.Granite);

        BackfillWalls(ctx);
    }

    /// <summary>
    /// 原版 GraniteBiome 同时写花岗岩墙，而 TileRunnerChunk 只改 tile；这里按「花岗岩格必带
    /// 花岗岩墙」回填。判定只看本格，任何 chunk 独立重放结果一致。
    /// </summary>
    private static void BackfillWalls(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        for (int localX = 0; localX < width; localX++)
        {
            for (int localY = 0; localY < height; localY++)
            {
                TileSnapshot tile = ctx.Chunk[localX, localY];
                if (!tile.HasTile || tile.TileType != TileID.Granite || tile.WallType == WallID.GraniteUnsafe)
                {
                    continue;
                }

                tile.WallType = WallID.GraniteUnsafe;
                ctx.Chunk[localX, localY] = tile;
            }
        }
    }
}
