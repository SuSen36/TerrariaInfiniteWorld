using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 陶罐。对应原版 "Pots"（WorldGen.cs:13826-13954）。
///
/// 原版参数（13856-13953）：
///   num3 = maxTilesX * maxTilesY * 0.0008；大世界 8064 个
///   每个罐子：y = genRand.Next((int)GenVars.worldSurfaceHigh, maxTilesY - 10)
///             x = genRand.Next(20, maxTilesX - 20)
///   沿该列向下，先找第一个"实心且上方不是岩浆/微光"的格作为地面；再继续向下，
///   对每行 l 调 PlacePot(x, l, 28, style)（48533）：
///     x..x+1 两列、l-1..l 两行必须没有图格；l+1 两列必须 nactive、非 halfBrick、slope 0、
///     tileSolid —— 满足才写 2x2 的 28 号图格。
///   样式先取 genRand.Next(0, 4)，再按"罐底图格/墙"覆盖成对应材质的样式段：
///     147/161/162 → 4..6；60（丛林草）→ 7..9；地牢墙 → 10..12；
///     41/43/44/481/482/483 → 10..12；22/23/25 → 16..18；199/200/203/204 → 22..24；
///     367 → 31..33；226 → 28..30；墙 187/216 → 34..36；低于地狱层 → 13..15。
///   13828/13829 临时把 137、130 标成实心，让罐子能落在这些"装饰性"图格上。
///
/// 无限世界换算：
///   - 0.0008/格的面积密度 ⇒ 每 chunk 期望 0.0008×30000 = 24 个。罐子带覆盖了
///     worldSurfaceHigh 以下几乎所有高度，竖直覆盖率足够，所以这个口径直接可用：
///     列距 = 8400/8064 ≈ 1（即每列一个候选），深度在带内均匀抽取，
///     chunk 只接住落在自己行范围内的那部分，期望仍是 24 个/200x150。
///   - 原版用"进度 > 0.75 / > 0.93 就把 y 强行改成 worldSurfaceLow / maxTilesY-150"
///     来保证两头也有罐子——那是进度条副作用，区块版按均匀分布即可覆盖，故不搬。
///   - noTrapsWorldGen 专属的 138 三连块段（13831-13855）不搬：那是特殊种子的陷阱堆，
///     与"陶罐"职责不同，且依赖世界级开关。
///   - 罐子不是箱子，不写 ctx.Chunk.Chests；罐内战利品由原版破坏逻辑（PotDropItem）决定。
/// </summary>
public sealed partial class PotsPass : ChunkGenPass
{
    /// <summary>原版 13856 的面积密度：每格期望罐子数 0.0008。</summary>
    private const double VanillaDensityPerTile = 0.0008;

    /// <summary>28 = 陶罐（原版 PlacePot 的 type 默认参数）。</summary>
    private const ushort PotTile = 28;

    /// <summary>物件贴图按 18 像素一格切。</summary>
    private const int FrameStep = 18;

    /// <summary>一个样式占 2 格宽、2 格高，所以样式基址按 36 走。</summary>
    private const int StyleStride = 36;

    /// <summary>陶罐的三种朝向（原版 num = genRand.Next(3) * 36）。</summary>
    private const int PotVariantCount = 3;

    /// <summary>worldSurfaceHigh 相对 WorldSurfaceBase 的偏移（与 ShiniesPass 同口径）。</summary>
    private const int WorldSurfaceHighOffset = 20;

    /// <summary>原版 y 上界 maxTilesY-10。</summary>
    private const int BottomMargin = 10;

    /// <summary>原版 Main.UnderworldLayer 的近似：世界底部 200 行是地狱。</summary>
    private const int UnderworldLayerOffset = 200;

    /// <summary>原版 13828/13829 临时标为实心的两种图格 id。</summary>
    private const ushort ForcedSolidTileA = 137;
    private const ushort ForcedSolidTileB = 130;

    /// <summary>落点最多横跨 2 格，重放邻带时按此半径外扩。</summary>
    private const int PotReach = 2;

    private const int SaltColumn = 10701;
    private const int SaltDepth = 10702;
    private const int SaltStyleBase = 10703;
    private const int SaltVariant = 10720;

    private static readonly int BandSpacing = ComputeBandSpacing();

    private readonly int _regionalVersion;

    public PotsPass() : this(0)
    {
    }

    internal PotsPass(int regionalVersion)
        : base("Pots", 1.0f,
            category: PassCategory.ResourceAndObject,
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
        int surfaceHigh = (int)ctx.WorldSurfaceBase + WorldSurfaceHighOffset;
        int maxTilesY = ctx.MaxTilesY;
        int bandMaxY = maxTilesY - BottomMargin;
        if (bandMaxY <= surfaceHigh || ctx.Geometry.Width <= 0)
        {
            return;
        }

        int underworldLayer = maxTilesY - UnderworldLayerOffset;

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - PotReach, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + PotReach, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * BandSpacing + ctx.HashRange(band, SaltColumn, 0, BandSpacing);

            // 罐子宽 2：两列都必须在本 chunk 内，否则"两列都空 + 两列都有托底"无法同时判定。
            if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkX(globalX + 1))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltDepth, surfaceHigh, bandMaxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            int localX = ctx.LocalX(globalX);
            int potRow = FindPotRow(ctx, localX, ctx.LocalY(startY));
            if (potRow == int.MinValue)
            {
                continue;
            }

            int style = ResolveStyle(ctx, band, localX, potRow, underworldLayer);
            PlacePot(ctx, localX, potRow, style, ctx.HashRange(band, SaltVariant, 0, PotVariantCount));
        }
    }

    private static int ComputeBandSpacing()
    {
        double count = VanillaDensityPerTile * GenDensity.VanillaLargeMaxTilesX * GenDensity.VanillaLargeMaxTilesY;
        if (count <= 0.0)
        {
            return GenDensity.VanillaLargeMaxTilesX;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / count));
    }

    /// <summary>
    /// 从 startLocalY 向下找第一处能放罐子的行（返回罐子底行 = PlacePot 的 y）。
    ///
    /// 原版是先找地面、再从地面下一行继续找"2x2 fitting 且下方托底"的行，所以等价于
    /// "从起点向下找第一处 2x2 空位 + 托底"。扫出本 chunk 就放弃：相邻 chunk 对同一条带
    /// 会得出同样结论，不会两边各放一个。
    /// </summary>
    private static int FindPotRow(ChunkGenContext ctx, int localX, int startLocalY)
    {
        int bottomLimit = ctx.Geometry.Height - 2;
        int top = Math.Max(1, startLocalY);

        for (int localY = top; localY <= bottomLimit; localY++)
        {
            if (CanPlacePot(ctx, localX, localY))
            {
                return localY;
            }
        }

        return int.MinValue;
    }

    /// <summary>对应 PlacePot 的判定：两列、上一行与本行皆空，下一行两列都是可承托的实心块。</summary>
    private static bool CanPlacePot(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = 0; dx < 2; dx++)
        {
            if (ctx.Chunk[localX + dx, localY - 1].HasTile || ctx.Chunk[localX + dx, localY].HasTile)
            {
                return false;
            }
        }

        for (int dx = 0; dx < 2; dx++)
        {
            TileSnapshot support = ctx.Chunk[localX + dx, localY + 1];
            if (!support.HasTile || support.HalfBlock || support.Slope != 0 || !IsPotSupportSolid(support.TileType))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 原版在 pot pass 期间把 137/130 临时标成实心（13828/13829），这里用同一组白名单判定，
    /// 不去改 Main.tileSolid 全局表（那样会污染同 chunk 上其他 pass 的判定）。
    /// </summary>
    private static bool IsPotSupportSolid(ushort tileType)
    {
        if (tileType == ForcedSolidTileA || tileType == ForcedSolidTileB)
        {
            return true;
        }

        return tileType < Main.tileSolid.Length && Main.tileSolid[tileType];
    }

    /// <summary>
    /// 样式判定链，逐条照抄 13891-13938：每条分支用固定盐的哈希取值，因此带号相同的候选
    /// 在任何 chunk 重放都得到同一 style，不依赖前面的分支是否命中。
    /// </summary>
    private static int ResolveStyle(ChunkGenContext ctx, long band, int localX, int potRow, int underworldLayer)
    {
        int style = ctx.HashRange(band, SaltStyleBase + 0, 0, 4);

        // 罐底图格（原版 num7 = Main.tile[x, l + 1].type）与罐体所在行的墙（num8）。
        ushort support = ctx.Chunk[localX, potRow + 1].TileType;
        ushort wall = ctx.Chunk[localX, potRow].WallType;

        switch (support)
        {
            case 147:
            case 161:
            case 162:
                style = ctx.HashRange(band, SaltStyleBase + 1, 4, 7);
                break;
        }

        if (support == 60)
        {
            style = ctx.HashRange(band, SaltStyleBase + 2, 7, 10);
        }

        if (IsDungeonWall(wall))
        {
            style = ctx.HashRange(band, SaltStyleBase + 3, 10, 13);
        }

        switch (support)
        {
            case 41:
            case 43:
            case 44:
            case 481:
            case 482:
            case 483:
                style = ctx.HashRange(band, SaltStyleBase + 4, 10, 13);
                break;
        }

        switch (support)
        {
            case 22:
            case 23:
            case 25:
                style = ctx.HashRange(band, SaltStyleBase + 5, 16, 19);
                break;
        }

        switch (support)
        {
            case 199:
            case 200:
            case 203:
            case 204:
                style = ctx.HashRange(band, SaltStyleBase + 6, 22, 25);
                break;
        }

        if (support == 367)
        {
            style = ctx.HashRange(band, SaltStyleBase + 7, 31, 34);
        }

        if (support == 226)
        {
            style = ctx.HashRange(band, SaltStyleBase + 8, 28, 31);
        }

        if (wall == 187 || wall == 216)
        {
            style = ctx.HashRange(band, SaltStyleBase + 9, 34, 37);
        }

        if (ctx.GlobalY(potRow) > underworldLayer)
        {
            style = ctx.HashRange(band, SaltStyleBase + 10, 13, 16);
        }

        return style;
    }

    private static bool IsDungeonWall(ushort wallType)
    {
        return wallType < Main.wallDungeon.Length && Main.wallDungeon[wallType];
    }

    /// <summary>
    /// 对应 PlacePot 的写格：frameX = variant*36 + dx*18，
    /// frameY = (dy+1)*18 + style*36 —— 上排 dy=-1 得 0，下排 dy=0 得 18。
    /// </summary>
    private static void PlacePot(ChunkGenContext ctx, int localX, int potRow, int style, int variant)
    {
        int variantOffset = variant * StyleStride;

        for (int dx = 0; dx < 2; dx++)
        {
            for (int dy = -1; dy < 1; dy++)
            {
                int x = localX + dx;
                int y = potRow + dy;
                TileSnapshot tile = ctx.Chunk[x, y];
                tile.HasTile = true;
                tile.TileType = PotTile;
                tile.FrameX = (short)(variantOffset + dx * FrameStep);
                tile.FrameY = (short)((dy + 1) * FrameStep + style * StyleStride);
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.Inactive = false;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
                ctx.Chunk[x, y] = tile;
            }
        }
    }
}
