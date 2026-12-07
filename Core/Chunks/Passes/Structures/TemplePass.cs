using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 丛林神庙内部摆件。对应原版 "Temple"（AddGenPasses，WorldGen.cs:13564-13570 → WorldGen.templePart2，WorldGen.cs:27616-27821）。
///
/// 原版这一 Pass 只做一件事：在 makeTemple 已经挖好、铺好 87 墙的神庙矩形 [tLeft,tRight)×[tTop,tBottom) 里摆放东西：
///   1. tRooms*1.9 次 mayanTrap（陷阱群，含多格 frame 与坐标回溯）；
///   2. tRooms*0.35 次埋宝箱；
///   3. tRooms*1.25 次 105 Statues（样式 43..45），放在随机空格向下找到的地面上；
///   4. tRooms*1.35 次家具，1/3 概率各为 18 WorkBenches(样式 10) / 14 Tables(样式 9) / 15 Chairs(样式 12)；
///   5. 1..3 幅 240 Painting3X3（样式 88），避开已有 240 与 4 格内的 226。
///   每个候选格都要求 wall == 87 且当前没有图格——即"神庙内部"。
///
/// 为什么不用 OriginRegistry 取神庙矩形：神庙起源只在其锚点 chunk 生成时登记，
/// 邻 chunk 先于锚点生成时注册表是空的（JungleTemplePass 自己也要按锚点重推导才能补上）。
/// 装饰物是逐格局部物件、不需要"这是哪一座神庙"这个身份，用 87 墙当判据任何 chunk 都能独立重算，
/// 也就不必为它引入跨 chunk 的结构起源读取。
///
/// 无限世界适配：
///   - tRooms 在无限世界没有对应量：本项目 JungleTemplePass 固定建三层房间，故取 tRooms = 3 作代理，
///     折算后每 chunk 约 2 个雕像、2 件家具、1 幅画（一座神庙约跨 2 个 chunk）；
///   - 原版"随机点 + 10000 次重试"换成"每件给固定次数尝试"，尝试点的坐标由 (chunk, 序号) 哈希决定；
///   - 多格物件的 frame 需要 TileObjectData，这里只把 style 写进 frame，其余交给运行时重算（与 AltarsPass 同）；
///   - mayanTrap 的陷阱群与埋宝箱不移植：前者依赖多格 frame 与坐标回溯，后者属于宝箱 Pass 的职责，
///     写在这里会和 BuriedChests 抢同一格。
/// </summary>
public sealed class TemplePass : StructurePass
{
    /// <summary>87 LihzahrdBrickUnsafe：神庙内部的唯一稳定判据。</summary>
    private const ushort LihzahrdWall = WallID.LihzahrdBrickUnsafe;

    private const ushort StatueTile = TileID.Statues;
    private const ushort WorkBenchTile = TileID.WorkBenches;
    private const ushort TableTile = TileID.Tables;
    private const ushort ChairTile = TileID.Chairs;
    private const ushort PaintingTile = TileID.Painting3X3;

    /// <summary>原版三个系数：雕像 1.25、家具 1.35、画 1..3；除以约 2 个 chunk 的神庙宽度。</summary>
    private const int StatuesPerChunk = 2;
    private const int FurniturePerChunk = 2;
    private const int PaintingsPerChunk = 1;

    /// <summary>每件摆件的尝试次数：替代原版的 10000 次重试，取一个够小、可确定的值。</summary>
    private const int AttemptsPerItem = 24;

    /// <summary>从候选格向下找地面的上限：神庙房间高度 20..35，留两倍余量。</summary>
    private const int FloorSearchDepth = 90;

    private const int SaltStatue = 15401;
    private const int SaltFurniture = 15402;
    private const int SaltPainting = 15403;
    private const int SaltStyle = 15404;

    public TemplePass()
        : base("Temple", StructureType.JungleTemple, 95, 0.5f,
            category: PassCategory.StructureAndMacro,
            readScope: PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        PlaceStatues(ctx, width, height);
        PlaceFurniture(ctx, width, height);
        PlacePainting(ctx, width, height);
    }

    /// <summary>原版 num8 组：105 Statues，样式 43..45，落在房间地面上一格。</summary>
    private static void PlaceStatues(ChunkGenContext ctx, int width, int height)
    {
        for (int i = 0; i < StatuesPerChunk; i++)
        {
            if (!TryFindTempleFloor(ctx, SaltStatue, i, width, height, out int localX, out int localY))
            {
                continue;
            }

            int style = ctx.HashRange(ctx.ChunkStartX + i, SaltStyle, 43, 46);
            PlaceObject(ctx, localX, localY, StatueTile, style);
        }
    }

    /// <summary>原版 num13 组：家具三选一（工作台 10 / 桌子 9 / 椅子 12）。</summary>
    private static void PlaceFurniture(ChunkGenContext ctx, int width, int height)
    {
        for (int i = 0; i < FurniturePerChunk; i++)
        {
            if (!TryFindTempleFloor(ctx, SaltFurniture, i, width, height, out int localX, out int localY))
            {
                continue;
            }

            int pick = ctx.HashRange(ctx.ChunkStartX + i, SaltFurniture + 1, 0, 3);
            switch (pick)
            {
                case 0:
                    PlaceObject(ctx, localX, localY, WorkBenchTile, 10);
                    break;
                case 1:
                    PlaceObject(ctx, localX, localY, TableTile, 9);
                    break;
                default:
                    PlaceObject(ctx, localX, localY, ChairTile, 12);
                    break;
            }
        }
    }

    /// <summary>原版 num18 组：240 Painting3X3，样式 88，附近 4 格内不能已有 226 或别的画。</summary>
    private static void PlacePainting(ChunkGenContext ctx, int width, int height)
    {
        for (int i = 0; i < PaintingsPerChunk; i++)
        {
            if (!TryFindTempleFloor(ctx, SaltPainting, i, width, height, out int localX, out int localY))
            {
                continue;
            }

            if (HasNearbyPaintingOrBrick(ctx, localX, localY))
            {
                continue;
            }

            PlaceObject(ctx, localX, localY, PaintingTile, 88);
        }
    }

    /// <summary>
    /// 找一个"神庙内部的地面落点"：候选格必须是墙 87 且无图格，向下找到第一块实心后退一格。
    /// 读不到地面（越过 chunk 底）就放弃这次尝试——看不到地面就没法保证摆件贴地。
    /// </summary>
    private static bool TryFindTempleFloor(
        ChunkGenContext ctx,
        int salt,
        int index,
        int width,
        int height,
        out int localX,
        out int localY)
    {
        localX = 0;
        localY = 0;

        for (int attempt = 0; attempt < AttemptsPerItem; attempt++)
        {
            int saltAttempt = salt + attempt * 2;
            int candidateX = ctx.HashRange(ctx.ChunkStartX + index, saltAttempt, 0, width);
            int candidateY = ctx.HashRange(ctx.ChunkStartX + index, saltAttempt + 1, 0, height);

            TileSnapshot candidate = ctx.Chunk[candidateX, candidateY];
            if (candidate.HasTile || candidate.WallType != LihzahrdWall)
            {
                continue;
            }

            int limit = System.Math.Min(height - 1, candidateY + FloorSearchDepth);
            for (int probeY = candidateY + 1; probeY <= limit; probeY++)
            {
                if (!ctx.Chunk[candidateX, probeY].HasTile)
                {
                    continue;
                }

                int placeY = probeY - 1;
                if (placeY < 0 || placeY >= height || ctx.Chunk[candidateX, placeY].HasTile)
                {
                    return false;
                }

                localX = candidateX;
                localY = placeY;
                return true;
            }
        }

        return false;
    }

    /// <summary>原版画作的重叠检查：7 格内已有画、或 4 格内已有丛林蜥蜴砖，就换点。</summary>
    private static bool HasNearbyPaintingOrBrick(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = -4; dx <= 4; dx++)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                int x = localX + dx;
                int y = localY + dy;
                if (x < 0 || x >= ctx.Geometry.Width || y < 0 || y >= ctx.Geometry.Height)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile)
                {
                    continue;
                }

                if (tile.TileType == PaintingTile)
                {
                    return true;
                }

                if (System.Math.Abs(dx) <= 4 && System.Math.Abs(dy) <= 4 && tile.TileType == TileID.LihzahrdBrick)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>写一个摆件格：只落单格 + style 进 frameY，多格拼接到运行时重算。</summary>
    private static void PlaceObject(ChunkGenContext ctx, int localX, int localY, ushort tileType, int style)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        if (tile.HasTile)
        {
            return;
        }

        tile.HasTile = true;
        tile.TileType = tileType;
        tile.FrameX = 0;
        tile.FrameY = (short)(style * 18);
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.LiquidAmount = 0;
        tile.LiquidKind = LiquidKind.None;
        ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
    }
}
