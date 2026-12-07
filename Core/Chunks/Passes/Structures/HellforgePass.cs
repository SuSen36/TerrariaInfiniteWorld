using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 地狱房屋里的熔炉。对应原版 "Hellforge"（AddGenPasses，WorldGen.cs:13955-14001）。
///
/// 原版数量 = maxTilesX / 200（一个 8400 宽的世界约 42 个），每个都要随机点：
///   x ∈ [1, maxTilesX)、y ∈ [maxTilesY-250, maxTilesY-30)，
///   只有当该格背景墙是 13 HellstoneBrickUnsafe 或 14 ObsidianBrickUnsafe（也就是地狱房屋内部）时才继续；
///   从该格向下找到第一块实心格，退一格（贴着地面），PlaceTile(77 Hellforge)；放不进去就重试，最多 1 万次。
///
/// 为什么不需要结构起源：原版并不绑"世界唯一的那间地狱房"，它只是反复抽样直到抽中任意一间地狱房的墙。
/// 所以 chunk 版把"反复抽样"换成"每 200 列一个候选带"，候选列内按哈希取一个地狱深度行，
/// 再在该列深度带里找第一格 13/14 墙——命不中就不放，与原版"抽不到就换点"同义，也不需要全局单例。
///
/// 无限世界适配：
///   - 采样改成带：每 BandSpacing(200) 列一个候选，落点只由带号哈希决定，任何 chunk 独立可重放；
///   - 原版的 1 万次重试在新模型里是"带内定向找墙"，次数上界由深度带高度决定，不引入全局计数；
///   - 只在本 chunk 内读墙与地面：候选列落在 chunk 外时跳过（那个 chunk 自己会算）。
/// </summary>
public sealed class HellforgePass : StructurePass
{
    /// <summary>原版数量 maxTilesX/200 折算成每 200 列一个候选。</summary>
    private const int BandSpacing = 200;

    /// <summary>原版地狱深度带：y ∈ [maxTilesY-250, maxTilesY-30)。</summary>
    private const int HellBandTopSlack = 250;
    private const int HellBandBottomSlack = 30;

    /// <summary>13/14：地狱砖墙 / 黑曜石砖墙，只有地狱房屋内部才有。</summary>
    private const ushort HellstoneBrickWall = WallID.HellstoneBrickUnsafe;
    private const ushort ObsidianBrickWall = WallID.ObsidianBrickUnsafe;

    private const ushort HellforgeTile = TileID.Hellforge;

    private const int SaltColumn = 15101;
    private const int SaltRow = 15102;

    public HellforgePass()
        : base("Hellforge", global::TerrariaInfiniteWorld.Core.Chunks.StructureType.Custom, 85, 0.5f,
            category: PassCategory.StructureAndMacro,
            readScope: PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int maxTilesY = ctx.MaxTilesY;
        if (width <= 0 || maxTilesY <= HellBandTopSlack + HellBandBottomSlack)
        {
            return;
        }

        int bandTopY = maxTilesY - HellBandTopSlack;
        int bandBottomY = maxTilesY - HellBandBottomSlack;
        if (bandBottomY <= bandTopY)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX, BandSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX - 1, BandSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * BandSpacing + ctx.HashRange(band, SaltColumn, 0, BandSpacing);
            if (!ctx.IsInChunkX(globalX))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltRow, bandTopY, bandBottomY);
            if (!TryFindHouseInterior(ctx, globalX, startY, bandTopY, bandBottomY, out int wallY))
            {
                continue;
            }

            TryPlaceForge(ctx, globalX, wallY, bandBottomY);
        }
    }

    /// <summary>
    /// 从候选行开始找第一格带地狱房屋墙的空格。先往下再往上：原版是"随机抽到哪算哪"，
    /// 这里固定顺序只是为了让同一带在任何 chunk 上抽到同一格。
    /// </summary>
    private static bool TryFindHouseInterior(
        ChunkGenContext ctx,
        long globalX,
        int startY,
        int bandTopY,
        int bandBottomY,
        out int wallY)
    {
        int localX = ctx.LocalX(globalX);

        for (int globalY = startY; globalY <= bandBottomY; globalY++)
        {
            if (IsHouseWallCell(ctx, localX, globalY))
            {
                wallY = globalY;
                return true;
            }
        }

        for (int globalY = startY - 1; globalY >= bandTopY; globalY--)
        {
            if (IsHouseWallCell(ctx, localX, globalY))
            {
                wallY = globalY;
                return true;
            }
        }

        wallY = 0;
        return false;
    }

    private static bool IsHouseWallCell(ChunkGenContext ctx, int localX, int globalY)
    {
        if (!ctx.IsInChunkY(globalY))
        {
            return false;
        }

        TileSnapshot tile = ctx.Chunk[localX, ctx.LocalY(globalY)];
        if (tile.HasTile)
        {
            return false;
        }

        return tile.WallType == HellstoneBrickWall || tile.WallType == ObsidianBrickWall;
    }

    /// <summary>
    /// 原版的落座动作：从墙格向下找第一块实心，退一格放熔炉。下方一路到地狱底都没地面时放弃。
    /// </summary>
    private static void TryPlaceForge(ChunkGenContext ctx, long globalX, int wallY, int bandBottomY)
    {
        int localX = ctx.LocalX(globalX);

        for (int globalY = wallY; globalY <= bandBottomY; globalY++)
        {
            if (!ctx.IsInChunkY(globalY))
            {
                // 地面在 chunk 之外：看不到落点，交给拥有那一行的 chunk（它同样能算出这一带）。
                return;
            }

            TileSnapshot ground = ctx.Chunk[localX, ctx.LocalY(globalY)];
            if (!ground.HasTile || !IsSolid(ground.TileType))
            {
                continue;
            }

            int forgeY = globalY - 1;
            if (!ctx.IsInChunkY(forgeY))
            {
                return;
            }

            TileSnapshot target = ctx.Chunk[localX, ctx.LocalY(forgeY)];
            if (target.HasTile)
            {
                return;
            }

            target.HasTile = true;
            target.TileType = HellforgeTile;
            target.FrameX = 0;
            target.FrameY = 0;
            target.Slope = 0;
            target.HalfBlock = false;
            target.LiquidAmount = 0;
            target.LiquidKind = LiquidKind.None;
            ctx.Chunk.SetTileWithoutDirty(localX, ctx.LocalY(forgeY), target);
            return;
        }
    }

    /// <summary>实心判定：越界（mod 图格）一律当非实心，避免读全局表时越界。</summary>
    private static bool IsSolid(ushort tileType)
    {
        return tileType < Main.tileSolid.Length && Main.tileSolid[tileType];
    }
}
