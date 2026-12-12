using System;
using System.Collections.Generic;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 丛林常春藤宝箱。对应原版 "Jungle Chests Placement"（WorldGen.cs:13114-13145）。
///
/// 原版这一步只做一件事（13122）：对 Jungle Chests 阶段记进 GenVars.JChestX/Y 的每个房间，
/// 调 AddBuriedChest(JChestX[i] + genRand.Next(2), JChestY[i], GetNextJungleChestItem(),
/// notNearOtherChests:false, Style:10)；失败就把 3x4 挖空再放一次。房间本体不在这里造。
///
/// 区块版的对应关系：
///   1. 房间由同目录的 JungleChestsPass 挖，并在本 pass 之前（阶段 11）就把 2x2 箱子写好了。
///      两个 pass 之间隔着阶段 12 的液体结算，无法共享内存状态，所以本 pass 用**完全相同的
///      带参数**（列距 442、盐 10601/10602、深度带 [(worldSurface+rockLayer)/2, maxTilesY-400)、
///      房间半宽 2、箱位 centerX-1 / centerY+1）独立重放同一条带——同一 band 在两处指向同一
///      房间，这是跨 pass 对齐的唯一可靠方式。
///   2. 本 pass 的职责因此收敛为"确认并登记"：箱位已是 Containers 就直接把箱子写进
///      ctx.Chunk.Chests；若箱位空着但可以放（2x2 空、两列下方实心），补写一只同样式箱子。
///      不重复挖洞——两个 pass 都挖会把同一房间重挖并二次扩容，跨 chunk 也不再一致。
///   3. 原版"失败就挖 3x4 再放"的兜底不搬：区块版房间要么已被 JungleChestsPass 挖好、
///      要么根本没挖（起点不落在本 chunk），没有可救的残局。
///   4. Style 10（常春藤箱）与 JungleChestsPass 的箱种哈希共用盐 10603，保证两处写出的
///      frame 一致；不一致会在 chunk 边界出现半只金箱半只藤箱。
///
/// 元数据是"资源与物件"：这里只写/登记一只 2x2 箱子，没有可注册的整体结构。
/// </summary>
public sealed class JungleChestsPlacementPass : ChunkGenPass
{
    // --- 以下参数必须与 JungleChestsPass 逐字相同（同一 band 要指向同一房间同一箱位）---

    /// <summary>房间内腔半宽/半高：2 → 5x5。</summary>
    private const int RoomHalf = 2;

    /// <summary>原版在房间下方补地板的深度。</summary>
    private const int FloorDepth = 4;

    /// <summary>房间自身 + 判定盒子多出的一圈。</summary>
    private const int ScanReach = RoomHalf + 1;

    /// <summary>原版 y 上界 maxTilesY-400。</summary>
    private const int UnderworldGuard = 400;

    private const int SaltCenterX = 10601;
    private const int SaltCenterY = 10602;
    private const int SaltChestKind = 10603;

    // --- 箱子几何 ---

    private const int ChestWidth = 2;
    private const int ChestHeight = 2;

    /// <summary>物件贴图按 18 像素一格切。</summary>
    private const int FrameStep = 18;

    /// <summary>一个样式占 2 格宽，所以同一样式的下一列要偏移 36 像素。</summary>
    private const int StyleStride = ChestWidth * FrameStep;

    /// <summary>原版 13122 给丛林箱传 style 10（常春藤箱）；1 号是金箱。</summary>
    private const int ChestStyleGold = 1;
    private const int ChestStyleIvy = 10;

    /// <summary>226 = 蜥蜴砖；86/87 = 神庙墙（原版 13117 那一段排除的材质）。</summary>
    private const ushort LihzahrdBrickTile = 226;
    private const ushort LihzahrdBrickWallA = 86;
    private const ushort LihzahrdBrickWallB = 87;

    /// <summary>列距 = 大型世界宽度 / 大世界丛林房间数（9.5 × 8400/4200 = 19 个 ⇒ 442 列）。</summary>
    private static readonly int BandSpacing = ComputeBandSpacing();

    public JungleChestsPlacementPass()
        : base("Jungle Chests Placement", 0.5f,
            category: PassCategory.ResourceAndObject,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int rockBase = (int)ctx.RockLayerBase;
        if (surfaceBase <= 0 || rockBase <= surfaceBase || ctx.Geometry.Width <= 0)
        {
            return;
        }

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

            // 与 JungleChestsPass 同一条裁剪：房间整体不在本 chunk 内时，那边也没挖，
            // 这边就不该补箱，否则会给"压根不存在的房间"凭空放一只箱子。
            if (!RoomFitsChunk(ctx, centerX, centerY))
            {
                continue;
            }

            int depth = centerY - surfaceBase;
            if (depth < 0)
            {
                depth = 0;
            }

            if (ctx.BiomeStream.GetBiomeAt(centerX, depth) != BiomeType.Jungle)
            {
                continue;
            }

            if (!IsJungleMaterial(Cell(ctx, centerX, centerY)))
            {
                continue;
            }

            if (HitsTempleMaterial(ctx, centerX, centerY))
            {
                continue;
            }

            int style = (ctx.Hash(band, SaltChestKind) & 1) == 0 ? ChestStyleGold : ChestStyleIvy;
            TryPlaceOrRegister(ctx, centerX, centerY, style);
        }
    }

    private static int ComputeBandSpacing()
    {
        double n = GenDensity.VanillaLargeMaxTilesX / 4200.0;
        double count = 9.5 * n;
        if (count <= 0.0)
        {
            return GenDensity.VanillaLargeMaxTilesX;
        }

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

    /// <summary>
    /// 箱位：JungleChestsPass.PlaceChest 用的是 baseX = centerX - ChestWidth/2、
    /// baseY = centerY + RoomHalf - ChestHeight + 1，即腔底两行。
    /// </summary>
    private static void TryPlaceOrRegister(ChunkGenContext ctx, long centerX, int centerY, int style)
    {
        long baseX = centerX - ChestWidth / 2;
        int baseY = centerY + RoomHalf - ChestHeight + 1;

        if (!ctx.IsInChunk(baseX, baseY)
            || !ctx.IsInChunk(baseX + ChestWidth - 1, baseY + ChestHeight))
        {
            return;
        }

        int localX = ctx.LocalX(baseX);
        int localY = ctx.LocalY(baseY);

        if (HasChestTile(ctx, localX, localY))
        {
            // 房间那边已经放好箱子：本 pass 只补持久化记录。
            RegisterChest(ctx, ctx.GlobalX(localX), ctx.GlobalY(localY));
            return;
        }

        if (!CanPlaceChest(ctx, localX, localY))
        {
            return;
        }

        WriteChest(ctx, localX, localY, style);
        RegisterChest(ctx, ctx.GlobalX(localX), ctx.GlobalY(localY));
    }

    private static bool HasChestTile(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = 0; dx < ChestWidth; dx++)
        {
            for (int dy = 0; dy < ChestHeight; dy++)
            {
                TileSnapshot tile = ctx.Chunk[localX + dx, localY + dy];
                if (tile.HasTile && (tile.TileType == TileID.Containers || tile.TileType == TileID.Containers2))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 2x2 必须无图格（水可以，箱内腔体本来是空的），且下方两列实心可承托。
    /// 支撑格排除容器：箱子不能踩在另一只箱子上。
    /// </summary>
    private static bool CanPlaceChest(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = 0; dx < ChestWidth; dx++)
        {
            for (int dy = 0; dy < ChestHeight; dy++)
            {
                if (ctx.Chunk[localX + dx, localY + dy].HasTile)
                {
                    return false;
                }
            }
        }

        for (int dx = 0; dx < ChestWidth; dx++)
        {
            TileSnapshot support = ctx.Chunk[localX + dx, localY + ChestHeight];
            if (!support.HasTile || !Main.tileSolid[support.TileType])
            {
                return false;
            }

            if (support.TileType == TileID.Containers || support.TileType == TileID.Containers2)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 写 2x2 丛林宝箱：Containers 的 frame 是 style*36 + dx*18 与 dy*18，
    /// 与 JungleChestsPass.PlaceChest 逐格同构，跨 pass 不会写出错位的半只箱子。
    /// </summary>
    private static void WriteChest(ChunkGenContext ctx, int localX, int localY, int style)
    {
        for (int dx = 0; dx < ChestWidth; dx++)
        {
            for (int dy = 0; dy < ChestHeight; dy++)
            {
                TileSnapshot tile = ctx.Chunk[localX + dx, localY + dy];
                tile.HasTile = true;
                tile.TileType = TileID.Containers;
                tile.FrameX = (short)(style * StyleStride + dx * FrameStep);
                tile.FrameY = (short)(dy * FrameStep);
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.Inactive = false;
                tile.LiquidAmount = 0;
                tile.LiquidType = (ushort)LiquidID.Water;
                ctx.Chunk[localX + dx, localY + dy] = tile;
            }
        }
    }

    /// <summary>
    /// 登记箱子的持久化记录（坐标口径 = Chest.x/Chest.y = 左上角）。
    /// 战利品由 loot 层按 GetNextJungleChestItem 的轮转规则补，这里只保证 Chest 对象存在。
    /// </summary>
    private static void RegisterChest(ChunkGenContext ctx, long globalX, int globalY)
    {
        List<StoredChest> chests = ctx.Chunk.Chests;
        for (int i = 0; i < chests.Count; i++)
        {
            if (chests[i].GlobalX == globalX && chests[i].Y == globalY)
            {
                return;
            }
        }

        chests.Add(new StoredChest
        {
            GlobalX = globalX,
            Y = globalY,
            Name = string.Empty
        });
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
