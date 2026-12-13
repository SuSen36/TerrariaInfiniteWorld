using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按石材拒绝采样生成六种宝石，再按两个方向结算相邻列的沙。</summary>
public sealed class GemsPass : ChunkGenPass
{
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;

    /// <summary>原版撒点上限就是 maxTilesY，底部留几格免得 TileRunner 贴边越界。</summary>
    private const int BottomMargin = 10;

    // 原版循环变量 i 本身就是 tile id，直接当 type 传；保留数值，不绑定 TileID 名称。
    private const ushort Type63 = 63;
    private const ushort Type64 = 64;
    private const ushort Type65 = 65;
    private const ushort Type66 = 66;
    private const ushort Type67 = 67;
    private const ushort Type68 = 68;

    // 每段一个 salt：不同宝石共用 salt 会让各段的抽样互相锁定在同一批位置上。
    private const int Salt63 = 8300;
    private const int Salt64 = 8301;
    private const int Salt65 = 8302;
    private const int Salt66 = 8303;
    private const int Salt67 = 8304;
    private const int Salt68 = 8305;

    private readonly bool _regional;

    public GemsPass() : this(false)
    {
    }

    public GemsPass(bool regional)
        : base("Gems", 1.0f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regional = regional;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, ChunkGenerator.RegionalGemsVersion);
    }

    /// <summary>
    /// 宝石矿脉。对应原版 "Gems"（AddGenPasses 第 28 项，WorldGen.cs:11322）。
    ///
    /// 原版 for (i = 63..68) 六段共用同一套形状和深度，只有"列密度"不同：
    ///   数量 = maxTilesX * 系数 * 0.2，系数依次为 0.3 / 0.1 / 0.25 / 0.45 / 0.5 / 0.05；
    ///   圆心从 [worldSurface, maxTilesY) 里反复抽样，直到该格是石块（type == 1）；
    ///   TileRunner(圆心, strength = Next(2,6), steps = Next(3,7), type = i)，
    ///   addTile / overRide 都用默认值（false / true），所以宝石只替换已有方块、不填空气。
    ///
    /// 无限世界：原版数量按列给，折算时先除以地下带高度换成"每格密度"，再乘 chunk 面积 30000
    /// 得每 chunk 期望团数；撒点交给 PatchScatterChunk，每段独立 salt 保证跨 chunk 一致。
    ///
    /// 原版同一 pass 里 11365-11401 还有一段"两格竖排沙 → 向相邻列横移一格"的拉平循环，
    /// 它要写相邻列且需要整宽扫描，chunk 内无法局部化（写范围只到本 chunk），故不搬；
    /// 同类行为由 "Gravitating Sand" pass 承担。
    /// </summary>
    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceY = (int)ctx.WorldSurfaceBase;
        int rockY = (int)ctx.RockLayerBase;
        int maxBottom = (int)ctx.MaxTilesY - BottomMargin;

        // 地表/岩石层还没落定时直接退出：此时纵向跨度偏小，密度折算的分母不可信，
        // 会被放大成几十倍，宁可不生成也不要污染已经成型的区块。
        if (surfaceY <= 0 || rockY <= surfaceY || maxBottom <= rockY)
        {
            return;
        }

        // 原版六段只有一条纵向带（worldSurface → maxTilesY），不按深度分级，
        // 所以 RockLayerBase 不参与切带，只用来确认地下带已经足够厚。
        int span = maxBottom - surfaceY;

        ScatterGems(ctx, Salt63, 0.3 * 0.2, surfaceY, maxBottom, span, Type63);
        ScatterGems(ctx, Salt64, 0.1 * 0.2, surfaceY, maxBottom, span, Type64);
        ScatterGems(ctx, Salt65, 0.25 * 0.2, surfaceY, maxBottom, span, Type65);
        ScatterGems(ctx, Salt66, 0.45 * 0.2, surfaceY, maxBottom, span, Type66);
        ScatterGems(ctx, Salt67, 0.5 * 0.2, surfaceY, maxBottom, span, Type67);
        ScatterGems(ctx, Salt68, 0.05 * 0.2, surfaceY, maxBottom, span, Type68);
    }

    /// <summary>
    /// 单段撒点。perColumn 是原版"每列团数"，除以纵向跨度换成每格密度再乘 chunk 面积。
    /// </summary>
    private static void ScatterGems(ChunkGenContext ctx, int salt, double perColumn, int minY, int maxY, int span, ushort type)
    {
        double patchesPerChunk = perColumn / span * ChunkTiles;
        if (patchesPerChunk <= 0.0)
        {
            return;
        }

        // 原版是全局重试直到命中石块，chunk 内改成就近搜索：24 格约等于 chunk 短边，
        // 地下石块覆盖率足够高，不会因为搬不到石头而丢团。
        PatchScatterChunk.Run(
            ctx, salt, patchesPerChunk, searchRadius: 24,
            minY: minY, maxY: maxY,
            minStrength: 2, maxStrength: 6,
            minSteps: 3, maxSteps: 7,
            type: type,
            overRide: true, addTile: false);
    }
}
