using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 丛林地下宝箱房。对应原版 "Jungle Chests"（AddGenPasses 第 46 项，WorldGen.cs:12070-12226）。
///
/// 原版流程：在非地牢侧的半张图上撒 count = rand(7,12) × maxTilesX/4200 个点，每个点要求
/// 锚点图格是丛林草(60)，并以 3 格步长扫 ±30 的盒子，遇到 225/229/226/119/120 或墙 86/87
/// （神庙/丛林蜥蜴材料）就换点；成功后把 (x±num5, y±num6) 内腔挖空、铺小屋木墙，外圈填
/// 小屋木块，再补火把/地板/屋顶阶梯，并把房间坐标塞进 GenVars.JChestX/Y 交给几十个 pass
/// 之后的 "Chests" 阶段去放箱子与战利品。
///
/// 区块版（本文件）收敛成可独立重放的形态：
///   - 候选只由全局 X 分带决定，深度由 band 哈希决定；同一 band 在任何 chunk 里都重放出
///     同一房间，接缝两侧不需要互相通信，也不需要 OriginRegistry（本 pass 不改结构注册表）。
///   - 房间固定 5x5（对应原版 num5/num6 ∈ [2,4) 的 2 档），腔壁统一铺 JungleUnsafe 丛林泥墙。
///   - 箱子在本 pass 直接落 2x2（TileID.Containers，frame = style*36 + dx*18 / dy*18），
///     因为无限世界没有 GenVars.JChestX/Y 这条跨 pass 队列。原版在 13122/13142 行用
///     style 10 放丛林箱，而 Containers 的 10 号样式就是常春藤箱、1 号是金箱——
///     1.4.4 的 TileID 里没有 GoldChest/IvyChest 这两个成员，箱种只能靠 style 表达。
///   - 箱子内部物品不写：战利品表属于后续宝箱 loot pass，这里只保证箱体格与 frame 正确。
/// </summary>
public sealed partial class JungleChestsPass : ChunkGenPass
{
    /// <summary>房间内腔半宽/半高：2 → 5x5，正好容下 2x2 箱子并留出站立与走位空间。</summary>
    private const int RoomHalf = 2;

    private const int ChestWidth = 2;
    private const int ChestHeight = 2;

    /// <summary>
    /// Containers(21) 的样式序号：原版 13122/13142 行给丛林箱传 style 10（常春藤箱），
    /// 金箱是 1 号。1.4.4 的 TileID 没有 GoldChest/IvyChest 成员，箱种只能由 style 表达。
    /// </summary>
    private const int ChestStyleGold = 1;
    private const int ChestStyleIvy = 10;

    /// <summary>原版在房间下方把悬空段补成泥(59) 最多 4 行，这里沿用同一深度。</summary>
    private const int FloorDepth = 4;

    /// <summary>原版 y 上界是 maxTilesY - 400，用来避开地狱与岩浆带。</summary>
    private const int UnderworldGuard = 400;

    /// <summary>房间自身 + 判定盒子多出的一圈；候选必须整盒落在本 chunk 内。</summary>
    private const int ScanReach = RoomHalf + 1;

    /// <summary>226 = TileID.LihzahrdBrick；86/87 = 神庙墙（原版扫描里排除的 86/87）。</summary>
    private const ushort LihzahrdBrickTile = 226;
    private const ushort LihzahrdBrickWallA = 86;
    private const ushort LihzahrdBrickWallB = 87;

    private const int SaltCenterX = 10601;
    private const int SaltCenterY = 10602;
    private const int SaltChestKind = 10603;

    /// <summary>
    /// 候选列间隔。原版数量 = rand(7,12) × (maxTilesX / 4200)，取 9.5 档均值折算成列距，
    /// 这样"每多少格一座"在无限世界里保持与原版相同的数量级。
    /// </summary>
    private static readonly int BandSpacing = ComputeBandSpacing();

    private readonly int _regionalVersion;

    public JungleChestsPass() : this(0)
    {
    }

    public JungleChestsPass(int regionalVersion)
        : base(regionalVersion == ChunkGenerator.RegionalJungleChestsPlacementVersion ? "Jungle Chests Placement" : "Jungle Chests", 0.5f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.StructureAndMacro,
            readScope: PassReadScope.GlobalLogicalWorld,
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
                if (version == ChunkGenerator.RegionalJungleChestsVersion) Generate(layer);
                else if (version == ChunkGenerator.RegionalJungleChestsPlacementVersion) GenerateJungleChestsPlacement(layer);
                else throw new ArgumentOutOfRangeException(nameof(version));
                layer.Publish();
            }
        }
        layer.Project(ctx);
        if (version == ChunkGenerator.RegionalJungleChestsPlacementVersion) region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        if (surfaceBase <= 0 || rockBase <= surfaceBase || ctx.Geometry.Width <= 0)
        {
            return;
        }

        // 原版 y ∈ [(worldSurface + rockLayer) / 2, maxTilesY - 400)：房间埋在岩层以下，
        // 但不许掉进地狱。
        int minY = (surfaceBase + rockBase) >> 1;
        int maxY = ctx.MaxTilesY - UnderworldGuard;
        if (maxY <= minY)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - ScanReach, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + ScanReach, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long centerX = band * BandSpacing + ctx.HashRange(band, SaltCenterX, 0, BandSpacing);
            int centerY = ctx.HashRange(band, SaltCenterY, minY, maxY);

            // 房间、地板、箱子必须整体落在本 chunk 内。一旦拆到两个 chunk，"腔底是否实心"
            // 这类判定各自只看半张事实，两侧可能得出相反结论，接缝就会裂开。
            if (!RoomFitsChunk(ctx, centerX, centerY))
            {
                continue;
            }

            // 原版靠锚点图格是丛林草来隐式判群系；区块版直接查群系地图，
            // 因为它对全局 X/深度是纯函数，跨 chunk 结果必然一致。
            int depth = centerY - surfaceBase;
            if (depth < 0)
            {
                depth = 0;
            }

            if (ctx.BiomeStream.GetBiomeAt(centerX, depth) != BiomeType.Jungle)
            {
                continue;
            }

            PlaceRoom(ctx, centerX, centerY, band);
        }
    }

    private static int ComputeBandSpacing()
    {
        double n = GenDensity.VanillaLargeMaxTilesX / 4200.0;
        double count = 9.5 * n;
        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / count));
    }

    private static bool RoomFitsChunk(ChunkGenContext ctx, long centerX, int centerY)
    {
        int top = centerY - ScanReach;
        int bottom = centerY + ScanReach + FloorDepth;
        return ctx.IsInChunkX(centerX - ScanReach)
            && ctx.IsInChunkX(centerX + ScanReach)
            && ctx.IsInChunkY(top)
            && ctx.IsInChunkY(bottom);
    }

    private static void PlaceRoom(ChunkGenContext ctx, long centerX, int centerY, long band)
    {
        // 原版锚点必须是丛林草(60)，且靠上万次重试等它命中；无限世界每带只有一个候选，
        // 只认草等于永不触发，所以放宽到"丛林材质"：裸面由 Mud Caves To Grass 转成草，
        // 深处的泥仍是泥，两者都是丛林实心体，不会让房间漂到别的群系里。
        if (!IsJungleMaterial(Cell(ctx, centerX, centerY)))
        {
            return;
        }

        // 原版 3 格步长扫 ±30 找 225/229/226/119/120 与墙 86/87，语义是"别挖进神庙"。
        // 区块版只扫房间自身 ±3：房间只有 5 格，远处神庙不可能与它相交。
        if (HitsTempleMaterial(ctx, centerX, centerY))
        {
            return;
        }

        CarveRoom(ctx, centerX, centerY);
        FillFloor(ctx, centerX, centerY);
        PlaceChest(ctx, centerX, centerY, band);
    }

    /// <summary>
    /// 挖 5x5 空腔并把腔壁铺上 JungleUnsafe。原版铺的是小屋木墙（GenVars.jungleHut 对应的
    /// 23/24/42/45/10），随世界种子五选一；区块版按需求统一用丛林泥墙，房间的观感从"木屋"
    /// 变成"丛林地下的房间"，但不再需要世界级的 jungleHut 变量。
    /// </summary>
    private static void CarveRoom(ChunkGenContext ctx, long centerX, int centerY)
    {
        for (long x = centerX - RoomHalf; x <= centerX + RoomHalf; x++)
        {
            for (int y = centerY - RoomHalf; y <= centerY + RoomHalf; y++)
            {
                TileSnapshot tile = Cell(ctx, x, y);
                tile.HasTile = false;
                tile.TileType = 0;
                tile.WallType = WallID.JungleUnsafe;
                tile.FrameX = 0;
                tile.FrameY = 0;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
                tile.Slope = 0;
                tile.HalfBlock = false;
                ctx.Chunk[ctx.LocalX(x), ctx.LocalY(y)] = tile;
            }
        }
    }

    /// <summary>
    /// 原版把房间下方最多 4 行的悬空段补成泥(59)，保证箱子有落脚面、房间不挂在洞穴顶上。
    /// 区块版没有木框，所以从腔底下一行就开始补；遇到实心即停，与原版 while(!active) 一致。
    /// </summary>
    private static void FillFloor(ChunkGenContext ctx, long centerX, int centerY)
    {
        int floorTop = centerY + RoomHalf + 1;

        for (long x = centerX - RoomHalf; x <= centerX + RoomHalf; x++)
        {
            for (int y = floorTop; y < floorTop + FloorDepth; y++)
            {
                int localX = ctx.LocalX(x);
                int localY = ctx.LocalY(y);
                TileSnapshot tile = ctx.Chunk[localX, localY];
                if (tile.HasTile)
                {
                    break;
                }

                tile.HasTile = true;
                tile.TileType = TileID.Mud;
                tile.FrameX = 0;
                tile.FrameY = 0;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
                tile.Slope = 0;
                tile.HalfBlock = false;
                ctx.Chunk[localX, localY] = tile;
            }
        }
    }

    /// <summary>
    /// 2x2 箱子压在腔底两行：上沿 centerY+1、下沿 centerY+2，正好坐住刚补的泥地板。
    /// 箱位固定为腔正中与其左一列，不随 chunk 变化，否则同一座房间在不同 chunk 里会长出两种箱位。
    /// 战利品不在这里写——见类注释最后一条。
    /// </summary>
    private static void PlaceChest(ChunkGenContext ctx, long centerX, int centerY, long band)
    {
        // 原版箱种由世界级 jungleHut/风格决定；区块版用 band 哈希在两种丛林箱之间二选一，
        // 同一 band 恒定，因此跨 chunk 重放时箱种不会翻转。
        int style = (ctx.Hash(band, SaltChestKind) & 1) == 0 ? ChestStyleGold : ChestStyleIvy;

        long baseX = centerX - ChestWidth / 2;
        int baseY = centerY + RoomHalf - ChestHeight + 1;

        for (int dx = 0; dx < ChestWidth; dx++)
        {
            for (int dy = 0; dy < ChestHeight; dy++)
            {
                int localX = ctx.LocalX(baseX + dx);
                int localY = ctx.LocalY(baseY + dy);
                TileSnapshot tile = ctx.Chunk[localX, localY];
                tile.HasTile = true;
                tile.TileType = TileID.Containers;
                // 2x2 多格物件的 frame 是"样式基址 + 格内偏移"：漏掉 style*36 会画成金箱。
                tile.FrameX = (short)(style * 36 + dx * 18);
                tile.FrameY = (short)(dy * 18);
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
                ctx.Chunk[localX, localY] = tile;
            }
        }
    }

    private static bool HitsTempleMaterial(ChunkGenContext ctx, long centerX, int centerY)
    {
        for (long x = centerX - ScanReach; x <= centerX + ScanReach; x++)
        {
            for (int y = centerY - ScanReach; y <= centerY + ScanReach; y++)
            {
                TileSnapshot tile = Cell(ctx, x, y);
                if (tile.HasTile && tile.TileType == LihzahrdBrickTile)
                {
                    return true;
                }

                if (tile.WallType == LihzahrdBrickWallA || tile.WallType == LihzahrdBrickWallB)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsJungleMaterial(TileSnapshot tile)
    {
        return tile.HasTile && (tile.TileType == TileID.Mud || tile.TileType == TileID.JungleGrass);
    }

    private static TileSnapshot Cell(ChunkGenContext ctx, long globalX, int globalY)
    {
        return ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(globalY)];
    }
}
