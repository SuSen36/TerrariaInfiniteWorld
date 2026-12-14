using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地面的堆叠物（骨堆、石块堆）。对应原版 "Piles"（AddGenPasses，WorldGen.cs:14517-14710）。
///
/// 原版两段抽样，都不是 TileRunner 的团状挖掘，而是"找地面、按地面材质选外观"的物件摆放：
///   主段：数量 = maxTilesX * 0.06（8400 宽约 504 个）。抽样点 y ∈ [worldSurface, maxTilesY-300)，
///         必须是空气，向下走到地面；外观 num4 = rand(22)（落在 16..22 再抽一次），
///         再按脚下材质改判：
///           土(0)/石(1)/苔藓石 且 1/5 概率 → 187 LargePiles2、样式 23..28
///           深度越过 maxTilesY-300 / 地牢墙 / 脚下是 30 木块、19 平台、25 魔石、203 猩红石 → 样式 0..6
///           雪(147)/冰(161)/薄冰(162) → 样式 26..31
///           丛林草(60) → 187、样式 0..5
///           灰烬(57)/狱石(58) 且 2/3 概率 → 187、样式 6..8
///           丛林蜥蜴砖(226) → 187、样式 18..22
///           蘑菇草(70) → 样式 32..34
///           沙岩(396)/硬化沙(397)/沙漠化石(404) → 187、样式 29..34
///           花岗岩(368) → 187、样式 35..40；大理石(367) → 187、样式 41..46
///           仍是 186 且样式 7..15 时 1/75 概率改判 187、样式 17
///         放成 186 且样式 ≤ 7 时，再在附近撒 1..4 个 185 SmallPiles（偏移 −10..10、上移 0..4 格）。
///   深段：数量 = maxTilesX * 0.01（约 84 个），y ∈ [maxTilesY-300, maxTilesY-10)，规则同上但少了材质细分。
///
/// 为什么不用 TileRunnerChunk：这一 Pass 写的 186/187/185 是"物件"（带 style 的贴图），
/// 用 TileRunner 的椭圆团会把一片地形成片染成堆叠物，和原版"贴着地面放一个"完全不是一回事。
///
/// 无限世界适配：
///   - 数量与世界宽度成正比（0.06、0.01 每列），折算成每 chunk 团数后按全局 X 分带：
///     主段每 17 列一个候选（200×0.06≈12 个/chunk），深段每 100 列一个（200×0.01=2 个/chunk）；
///   - 原版"抽到空点再重试"换成"带内定列 + 向下找地面"，命中不了就放弃这一带；
///   - 物件是多格贴图，frame 需要 TileObjectData 才能算全；本工程没有物件放置器，
///     这里按 AltarsPass 的既有做法只写单格 + style 进 FrameY/FrameX，
///     多格拼接交给运行时 SectionTileFrame 重算；
///   - 收尾的 Main.tileSolid[...] 开关是全局静态表，不是 chunk 数据，不移植。
/// </summary>
public sealed partial class PilesPass : ChunkGenPass
{
    /// <summary>主段密度 0.06 个/列 → 每 chunk（200 列）12 个 → 带间距 17 列。</summary>
    private const int MainBandSpacing = 17;

    /// <summary>深段密度 0.01 个/列 → 每 chunk 2 个 → 带间距 100 列。</summary>
    private const int DeepBandSpacing = 100;

    /// <summary>原版主段 y 上界：maxTilesY-300；深段也从这里开始，到 maxTilesY-10。</summary>
    private const int DeepTopSlack = 300;
    private const int DeepBottomSlack = 10;

    /// <summary>地面搜索上限：原版靠重试，这里给一个上界避免整列扫到地狱底。</summary>
    private const int MaxGroundSearchDepth = 120;

    private const ushort LargePiles = TileID.LargePiles;
    private const ushort LargePiles2 = TileID.LargePiles2;
    private const ushort SmallPiles = TileID.SmallPiles;

    private const int SaltColumn = 15201;
    private const int SaltRow = 15202;
    private const int SaltStyle = 15203;
    private const int SaltReroll = 15204;
    private const int SaltMossReroll = 15205;
    private const int SaltRare = 15206;
    private const int SaltSmallCount = 15207;
    private const int SaltSmallOffsetX = 15208;
    private const int SaltSmallOffsetY = 15209;
    private const int SaltSmallStyle = 15210;

    private readonly int _regionalVersion;

    public PilesPass() : this(0)
    {
    }

    internal PilesPass(int regionalVersion)
        : base("Piles", 0.6f,
            category: PassCategory.SurfaceDecoration,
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
                Generate(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
        region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int maxTilesY = ctx.MaxTilesY;
        int worldSurface = (int)ctx.WorldSurfaceBase;
        if (width <= 0 || maxTilesY <= DeepTopSlack + DeepBottomSlack || worldSurface <= 0)
        {
            return;
        }

        PlaceBand(ctx, MainBandSpacing, worldSurface, maxTilesY - DeepTopSlack, deepSection: false);
        PlaceBand(ctx, DeepBandSpacing, maxTilesY - DeepTopSlack, maxTilesY - DeepBottomSlack, deepSection: true);
    }

    /// <summary>
    /// 一个密度段：按 bandSpacing 铺候选列，每带只放一个堆。
    /// 两段的参数同源，只有 y 区间与"是否走深段规则"不同。
    /// </summary>
    private static void PlaceBand(
        ChunkGenContext ctx,
        int bandSpacing,
        int minY,
        int maxY,
        bool deepSection)
    {
        if (maxY <= minY)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX, bandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX - 1, bandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * bandSpacing + ctx.HashRange(band, SaltColumn + (deepSection ? 64 : 0), 0, bandSpacing);
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltRow + (deepSection ? 64 : 0), minY, maxY);
            int localX = ctx.LocalX(globalX);

            // 原版只在空格上落堆，再向下贴地。
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            if (ctx.Chunk[localX, ctx.LocalY(startY)].HasTile)
            {
                continue;
            }

            int groundY = FindGround(ctx, localX, startY);
            if (groundY < 0)
            {
                continue;
            }

            int pileY = groundY - 1;
            if (!ctx.IsInChunkY(pileY))
            {
                continue;
            }

            TileSnapshot target = ctx.Chunk[localX, ctx.LocalY(pileY)];
            if (target.HasTile)
            {
                continue;
            }

            ResolvePile(ctx, band, deepSection, localX, pileY, groundY, out ushort pileType, out int style);
            PlacePile(ctx, localX, ctx.LocalY(pileY), pileType, style);

            // 原版：放成 186 且样式 ≤ 7 时，再在附近撒 1..4 个 185 小堆。
            if (pileType == LargePiles && style <= 7)
            {
                PlaceSmallPiles(ctx, band, localX, pileY);
            }
        }
    }

    /// <summary>
    /// 从起点向下找第一块实心地面。原版 `while (!active) j++;` 没有上限（世界底为止），
    /// 这里给 MaxGroundSearchDepth 上界：超过它还没地面，说明落点在竖井或大洞里，放弃这一带。
    /// 地面落在 chunk 外时同样放弃：看不到地面就没法选外观。
    /// </summary>
    private static int FindGround(ChunkGenContext ctx, int localX, int startY)
    {
        int limit = Math.Min(ctx.MaxTilesY - 1, startY + MaxGroundSearchDepth);
        for (int globalY = startY; globalY <= limit; globalY++)
        {
            if (!ctx.IsInChunkY(globalY))
            {
                return -1;
            }

            TileSnapshot tile = ctx.Chunk[localX, ctx.LocalY(globalY)];
            // 原版的落地面判据是 active()（任何图格都算地面），不是 SolidTile。
            if (tile.HasTile)
            {
                return globalY;
            }
        }

        return -1;
    }

    /// <summary>
    /// 原版的材质分派表，逐条照抄顺序与概率。深段少了苔藓/丛林草/蘑菇草/沙漠几支，
    /// 因为原版那段循环里本来就没有它们。
    /// </summary>
    private static void ResolvePile(
        ChunkGenContext ctx,
        long band,
        bool deepSection,
        int localX,
        int pileY,
        int groundY,
        out ushort pileType,
        out int style)
    {
        pileType = LargePiles;
        style = ctx.HashRange(band, SaltStyle, 0, 22);
        if (style >= 16)
        {
            style = ctx.HashRange(band, SaltReroll, 0, 22);
        }

        TileSnapshot ground = ctx.Chunk[localX, ctx.LocalY(groundY)];
        ushort groundType = ground.TileType;
        TileSnapshot anchor = ctx.Chunk[localX, ctx.LocalY(pileY)];
        int wall = anchor.WallType;

        if (!deepSection
            && (groundType == TileID.Dirt || groundType == TileID.Stone || IsMoss(groundType))
            && ctx.Hash(band, SaltMossReroll) % 5 == 0)
        {
            style = ctx.HashRange(band, SaltMossReroll, 23, 29);
            pileType = LargePiles2;
        }

        if (groundY > ctx.MaxTilesY - DeepTopSlack
            || IsDungeonWall(wall)
            || groundType == TileID.WoodBlock
            || groundType == TileID.Platforms
            || groundType == TileID.Ebonstone
            || groundType == TileID.Crimstone)
        {
            style = ctx.HashRange(band, SaltRare, 0, 7);
            pileType = LargePiles;
        }

        if (groundType == TileID.SnowBlock || groundType == TileID.IceBlock || groundType == TileID.BreakableIce)
        {
            style = ctx.HashRange(band, SaltRare + 1, 26, 32);
            pileType = LargePiles;
        }

        if (!deepSection && groundType == TileID.JungleGrass)
        {
            pileType = LargePiles2;
            style = ctx.HashRange(band, SaltRare + 2, 0, 6);
        }

        if ((groundType == TileID.Ash || groundType == TileID.Hellstone) && ctx.Hash(band, SaltRare + 3) % 3 < 2)
        {
            pileType = LargePiles2;
            style = ctx.HashRange(band, SaltRare + 4, 6, 9);
        }

        if (!deepSection && groundType == TileID.LihzahrdBrick)
        {
            pileType = LargePiles2;
            style = ctx.HashRange(band, SaltRare + 5, 18, 23);
        }

        if (!deepSection && groundType == TileID.MushroomGrass)
        {
            style = ctx.HashRange(band, SaltRare + 6, 32, 35);
            pileType = LargePiles;
        }

        if (!deepSection
            && (groundType == TileID.Sandstone || groundType == TileID.HardenedSand || groundType == TileID.DesertFossil))
        {
            style = ctx.HashRange(band, SaltRare + 7, 29, 35);
            pileType = LargePiles2;
        }

        if (!deepSection && groundType == TileID.Granite)
        {
            style = ctx.HashRange(band, SaltRare + 8, 35, 41);
            pileType = LargePiles2;
        }

        if (!deepSection && groundType == TileID.Marble)
        {
            style = ctx.HashRange(band, SaltRare + 9, 41, 47);
            pileType = LargePiles2;
        }

        if (!deepSection
            && pileType == LargePiles
            && style >= 7
            && style <= 15
            && ctx.Hash(band, SaltRare + 10) % 75 == 0)
        {
            pileType = LargePiles2;
            style = 17;
        }
    }

    /// <summary>
    /// 原版 PlaceSmallPile 的 1..4 个伴随小堆：偏移 −10..10 格、上移 0..4 格，
    /// 落点必须空，再向下贴地。
    /// </summary>
    private static void PlaceSmallPiles(ChunkGenContext ctx, long band, int localX, int pileY)
    {
        int count = ctx.HashRange(band, SaltSmallCount, 1, 5);
        long globalX = ctx.GlobalX(localX);

        for (int i = 0; i < count; i++)
        {
            int offsetX = ctx.HashRange(band * 7 + i, SaltSmallOffsetX, -10, 11);
            int offsetY = ctx.HashRange(band * 7 + i, SaltSmallOffsetY, 0, 5);
            long smallX = globalX + offsetX;
            int smallY = pileY - offsetY;

            if (!ctx.IsInChunk(smallX, smallY))
            {
                continue;
            }

            int lx = ctx.LocalX(smallX);
            if (ctx.Chunk[lx, ctx.LocalY(smallY)].HasTile)
            {
                continue;
            }

            int groundY = FindGround(ctx, lx, smallY);
            if (groundY < 0 || !ctx.IsInChunkY(groundY - 1))
            {
                continue;
            }

            int style = ctx.HashRange(band * 7 + i, SaltSmallStyle, 12, 36);
            PlacePile(ctx, lx, ctx.LocalY(groundY - 1), SmallPiles, style);
        }
    }

    /// <summary>
    /// 原版 PlaceTile / PlaceSmallPile：把一个物件格写上。多格物件的 frame 需要 TileObjectData，
    /// 这里只把 style 写进 frame，其余交给运行时重算（与 AltarsPass 的祭坛占位同一处理）。
    /// </summary>
    private static void PlacePile(ChunkGenContext ctx, int localX, int localY, ushort pileType, int style)
    {
        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.HasTile = true;
        tile.TileType = pileType;
        tile.FrameX = 0;
        tile.FrameY = (short)(style * 18);
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.LiquidAmount = 0;
        tile.LiquidType = (ushort)LiquidID.Water;
        ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
    }

    private static bool IsMoss(ushort tileType)
    {
        return tileType < Main.tileMoss.Length && Main.tileMoss[tileType];
    }

    private static bool IsDungeonWall(int wall)
    {
        return wall >= 0 && wall < Main.wallDungeon.Length && Main.wallDungeon[wall];
    }
}
