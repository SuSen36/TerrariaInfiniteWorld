using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 大理石群系。对应原版 "Marble"（AddGenPasses 第 15 项，WorldGen.cs:9570）。
///
/// 原版一个世界只放 Count 团（WorldGenRange 4..8，ScaleWith = WorldArea，期望 6），
/// 每团占一条 x 带，带宽 = (maxTilesX - 160) / Count（小世界约 700 格）；
/// y ∈ [rockLayer + 20, maxTilesY - 220)；形态来自 MarbleBiome.Place 的板块：
/// 宽 80..150、高 40..60，只把实心格换成 Marble（不填空气），type = Marble。
///
/// 无限世界：密度按「每 chunk 团数 = 原版密度 × 30000」折算。原版 Count 随世界面积缩放，
/// 所以逐格密度与世界尺寸无关，取小世界 4200x1200、期望 6 团作基准常数，
/// 换算后约 0.036 团 / chunk——大理石本来就是「稀少但巨大」，这样折算与原版观感一致。
/// 板块尺寸里没有 TileRunner 的 strength/steps，按等价关系换算成单次游走：
/// strength = 板块高度 40..60（首步直径即团块高度），steps = 板块宽度 80..160
/// （steps 决定路径长度，团块宽度 ≈ strength + 路径长度）。addTile 保持 false，
/// 原版 Marble 不在空气里造方块。
/// </summary>
public sealed partial class MarblePass : BiomePass
{
    /// <summary>密度折算基准：chunk = 200x150 = 30000 格。</summary>
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;

    /// <summary>原版 Count 的缩放基准：小世界 4200x1200。</summary>
    private const double VanillaWorldArea = 4200.0 * 1200.0;

    /// <summary>Count 区间 4..8 的期望值；原版每个世界只抽一次，区块版取期望以保证确定性。</summary>
    private const double VanillaCountExpectation = 6.0;

    /// <summary>原版每格的大理石团数密度；Count 与面积同比缩放，故与具体世界尺寸无关。</summary>
    private const double VanillaPatchesPerTile = VanillaCountExpectation / VanillaWorldArea;

    private const int RockLayerTopPadding = 20;
    private const int BottomPadding = 220;

    private const int MinStrength = 40;
    private const int MaxStrength = 60;
    private const int MinSteps = 80;
    private const int MaxSteps = 160;

    /// <summary>
    /// 撒点搜索半径：单团最大水平影响 = steps + strength / 2 ≈ 190，
    /// 取 200 让落在相邻 chunk 的团也能被本 chunk 重放。
    /// </summary>
    private const int SearchRadius = 200;

    private const int SaltMarble = 9601;

    private readonly bool _regional;

    public MarblePass(bool regional = false)
        : base("Marble", BiomeType.Marble, 1.0f,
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
        const int version = ChunkGenerator.RegionalMarbleVersion;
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
        if (minY <= 0 || maxY <= minY)
        {
            return;
        }

        PatchScatterChunk.Run(
            ctx, SaltMarble, VanillaPatchesPerTile * ChunkTiles, searchRadius: SearchRadius,
            minY: minY, maxY: maxY,
            minStrength: MinStrength, maxStrength: MaxStrength,
            minSteps: MinSteps, maxSteps: MaxSteps,
            type: TileID.Marble);
    }
}
