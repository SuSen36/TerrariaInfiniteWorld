using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 丛林蜥蜴祭坛。对应原版 "Lihzahrd Altars"（AddGenPasses，WorldGen.cs:16966-16994）。
///
/// 原版没有任何随机：它读 GenVars.lAltarX/Y（由 templePart2 在神庙里选定的一格），
/// 在该点写一个 3 宽 2 高的 237 LihzahrdAltar（frameX = 列*18、frameY = 行*18），
/// 再在它下面一行写 3 格 226 LihzahrdBrick 当基座。
///
/// 为什么锚点取"已存在的 237 占位"而不是结构起源：
///   本项目 JungleTemplePass 在神庙内部已经写下了一个单格 237 占位（它自己的注释里也写明多格 frame 未写），
///   这一格就是 lAltarX/Y 的等价物，而且它落在哪个 chunk 就由哪个 chunk 扩成 3×2——
///   既不依赖 OriginRegistry 是否已登记（邻 chunk 先生成时注册表可能还是空的），也不需要全局单例。
///
/// 无限世界适配：
///   - 每座神庙的祭坛仍只有一处：扫描本 chunk 时取 x 最小、再取 y 最小的那个 237 作为锚点；
///   - 3×2 的扩写会越过 chunk 边界：越界部分不写。相邻 chunk 看不到这一格占位，
///     因此不会替我们补——这是"不跨 chunk 直写"的代价，边界处的祭坛会被裁掉一两列；
///   - 幂等：锚点格的 frame 已经是非零值（说明已经扩写过）就跳过，避免重复执行时把 frame 打乱。
/// </summary>
public sealed class LihzahrdAltarsPass : ChunkGenPass
{
    /// <summary>237 LihzahrdAltar：神庙里的祭坛本体。</summary>
    private const ushort LihzahrdAltarTile = TileID.LihzahrdAltar;

    /// <summary>226 LihzahrdBrick：祭坛脚下那排砖。</summary>
    private const ushort LihzahrdBrickTile = TileID.LihzahrdBrick;

    /// <summary>原版祭坛是 3 宽 2 高。</summary>
    private const int AltarWidth = 3;
    private const int AltarHeight = 2;

    private readonly int _regionalVersion;

    public LihzahrdAltarsPass() : this(0)
    {
    }

    internal LihzahrdAltarsPass(int regionalVersion)
        : base("Lihzahrd Altars", 0.5f,
            category: PassCategory.StructureAndMacro,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyBatch(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (!TryFindAltarAnchor(ctx, width, height, out int localX, out int localY))
        {
            return;
        }

        ExpandAltar(ctx, localX, localY);
    }

    /// <summary>
    /// 找本 chunk 内的祭坛占位。按列优先、行次之的顺序取第一个，保证同一 chunk 无论跑几次都选同一格。
    /// </summary>
    private static bool TryFindAltarAnchor(ChunkGenContext ctx, int width, int height, out int localX, out int localY)
    {
        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || tile.TileType != LihzahrdAltarTile)
                {
                    continue;
                }

                localX = x;
                localY = y;
                return true;
            }
        }

        localX = 0;
        localY = 0;
        return false;
    }

    /// <summary>
    /// 原版 templePart2 末尾的 lAltarX/Y 写块：3×2 的 237 加脚下 3 格 226。
    /// 越界格跳过；锚点本身已带 frame 时视为已扩写，直接返回。
    /// </summary>
    private static void ExpandAltar(ChunkGenContext ctx, int anchorX, int anchorY)
    {
        TileSnapshot anchor = ctx.Chunk[anchorX, anchorY];

        // 幂等判据看第二列：锚点自己扩写后 frame 仍是 (0,0)，只有右侧那一格会带 frameX=18。
        if (anchorX + 1 < ctx.Geometry.Width)
        {
            TileSnapshot second = ctx.Chunk[anchorX + 1, anchorY];
            if (second.HasTile && second.TileType == LihzahrdAltarTile && second.FrameX != 0)
            {
                return;
            }
        }

        for (int dx = 0; dx < AltarWidth; dx++)
        {
            int localX = anchorX + dx;
            if (localX < 0 || localX >= ctx.Geometry.Width)
            {
                continue;
            }

            for (int dy = 0; dy < AltarHeight; dy++)
            {
                int localY = anchorY + dy;
                if (localY < 0 || localY >= ctx.Geometry.Height)
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[localX, localY];
                tile.HasTile = true;
                tile.TileType = LihzahrdAltarTile;
                tile.FrameX = (short)(dx * 18);
                tile.FrameY = (short)(dy * 18);
                tile.Slope = 0;
                tile.HalfBlock = false;
                tile.LiquidAmount = 0;
                tile.LiquidKind = LiquidKind.None;
                ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
            }

            // 原版在祭坛正下方一行写 226 当基座（三格都写，且清斜坡/半砖）。
            int pedestalY = anchorY + AltarHeight;
            if (pedestalY >= 0 && pedestalY < ctx.Geometry.Height)
            {
                TileSnapshot pedestal = ctx.Chunk[localX, pedestalY];
                pedestal.HasTile = true;
                pedestal.TileType = LihzahrdBrickTile;
                pedestal.FrameX = 0;
                pedestal.FrameY = 0;
                pedestal.Slope = 0;
                pedestal.HalfBlock = false;
                ctx.Chunk.SetTileWithoutDirty(localX, pedestalY, pedestal);
            }
        }
    }
}
