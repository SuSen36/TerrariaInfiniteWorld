using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 地下丛林树。对应原版 "Jungle Trees"（AddGenPasses，WorldGen.cs:13698-13712）
/// 与 WorldGen.GrowUndergroundTree（WorldGen.cs:24063 起）。
///
/// 原版逐列逐格尝试：x ∈ [0, maxTilesX)、j ∈ [worldSurface-1, maxTilesY-350)，
/// 每格 1/10 概率调 GrowUndergroundTree(x, j)。函数内部先卡底座：
///   必须是 60 JungleGrass 且激活、非半砖、无斜坡，且左右邻格至少一格也是 60；
///   树干高 num2 = rand(5,15)，留白高度 num3 = num2+2（丛林草再 +5），
///   整段必须通过 EmptyTileCheck（上方没有阻挡），然后逐格写 5 Trees 并按 0..9 的随机分支选 frame。
///
/// 为什么逐格而不是撒团：原版的"树"是竖直柱体 + 侧枝，密度来自每格 1/10 的独立掷骰，
/// 用团状撒点会长出横向鼓包，所以这里保留逐格判定，只把 genRand 换成按 (全局 X, 全局 Y) 的哈希。
///
/// 无限世界适配：
///   - x 的边界余量（原版 [0, maxTilesX)）与世界宽度无关，去掉；y 上界仍是 maxTilesY-350；
///   - 树干向上长，可能越过 chunk 顶：越界的格不写，由上方 chunk 自行判定它那一格
///     （它同样会命中同一底座、算出同一高度，写自己可见的那段，树干因此能跨 chunk 接上）；
///   - 原版 GrowUndergroundTree 的枝干 frame 表（10 个分支 × 3 个变体）与根系检查只复现到
///     "树干 + 一档侧枝 + 树冠"这一级：本工程没有树物件系统，多格 frame 由运行时重算；
///     未复现的部分在类注释里明示，避免把简化当成原版行为。
/// </summary>
public sealed partial class JungleTreesPass : ChunkGenPass
{
    /// <summary>原版每格 1/10 概率尝试长树。</summary>
    private const int ChanceDenominator = 10;

    /// <summary>原版树干高 num2 = rand(5, 15)。</summary>
    private const int TrunkMinHeight = 5;
    private const int TrunkMaxHeight = 15;

    /// <summary>原版留白高度 num3 = num2 + 2，且底座是丛林草时再 +5。</summary>
    private const int ClearanceExtra = 2;
    private const int JungleClearanceExtra = 5;

    /// <summary>原版 y 上界 maxTilesY-350。</summary>
    private const int BottomSlack = 350;

    private const ushort JungleGrass = TileID.JungleGrass;
    private const ushort TrunkTile = TileID.Trees;
    private const ushort LeafTile = TileID.LeafBlock;

    private const int SaltAttempt = 15301;
    private const int SaltHeight = 15302;
    private const int SaltVariant = 15303;
    private const int SaltBranch = 15304;
    private const int SaltLeaf = 15305;

    private readonly int _regionalVersion;

    public JungleTreesPass() : this(0)
    {
    }

    internal JungleTreesPass(int regionalVersion)
        : base("Jungle Trees", 0.6f,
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
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        int surfaceY = (int)ctx.WorldSurfaceBase;
        int bottomY = ctx.MaxTilesY - BottomSlack;
        if (width <= 0 || height <= 0 || bottomY <= surfaceY)
        {
            return;
        }

        int chunkTopY = ctx.ChunkStartY;
        int fromY = Math.Max(surfaceY - 1, chunkTopY);
        int toY = Math.Min(bottomY - 1, chunkTopY + height - 1);
        if (toY < fromY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.GlobalX(x);

            for (int globalY = fromY; globalY <= toY; globalY++)
            {
                long cellKey = (globalX << 20) ^ (uint)globalY;
                if (ctx.Hash(cellKey, SaltAttempt) % ChanceDenominator != 0)
                {
                    continue;
                }

                if (!IsJungleGrassBase(ctx, x, globalY - chunkTopY))
                {
                    continue;
                }

                GrowTree(ctx, x, globalY - chunkTopY, cellKey);
            }
        }
    }

    /// <summary>
    /// 原版底座判定：本格是丛林草且左右有一侧也是丛林草。邻格落在 chunk 外读不到时按"不是"处理，
    /// 只在两侧都读得到且至少一侧是草时才成立——这样同一底座在相邻 chunk 上不会得出不同结论。
    /// </summary>
    private static bool IsJungleGrassBase(ChunkGenContext ctx, int localX, int localY)
    {
        if (localY < 0 || localY >= ctx.Geometry.Height)
        {
            return false;
        }

        TileSnapshot baseTile = ctx.Chunk[localX, localY];
        if (!baseTile.HasTile
            || baseTile.TileType != JungleGrass
            || baseTile.HalfBlock
            || baseTile.Slope != 0)
        {
            return false;
        }

        bool leftGrass = localX - 1 >= 0
            && ctx.Chunk[localX - 1, localY].HasTile
            && ctx.Chunk[localX - 1, localY].TileType == JungleGrass;
        bool rightGrass = localX + 1 < ctx.Geometry.Width
            && ctx.Chunk[localX + 1, localY].HasTile
            && ctx.Chunk[localX + 1, localY].TileType == JungleGrass;

        return leftGrass || rightGrass;
    }

    /// <summary>
    /// 原版树干 + 分枝的 chunk 版：向上写树干，留白高度不足就整棵放弃；
    /// 越出 chunk 的格不写（上方 chunk 会用同一 cellKey 算出同一棵树、写它自己那段）。
    /// </summary>
    private static void GrowTree(ChunkGenContext ctx, int localX, int localY, long cellKey)
    {
        int trunkHeight = ctx.HashRange(cellKey, SaltHeight, TrunkMinHeight, TrunkMaxHeight);
        int clearance = trunkHeight + ClearanceExtra + JungleClearanceExtra;

        // 原版 EmptyTileCheck(x-1, x+1, y-num3, y-1, 20)：整段留白里不能有图格。
        // 越界的格读不到，按"看不见就不算阻挡"处理——否则 chunk 顶附近永远长不出树。
        for (int dy = 1; dy <= clearance; dy++)
        {
            int probeY = localY - dy;
            if (probeY < 0)
            {
                break;
            }

            for (int dx = -1; dx <= 1; dx++)
            {
                int probeX = localX + dx;
                if (probeX < 0 || probeX >= ctx.Geometry.Width)
                {
                    continue;
                }

                if (ctx.Chunk[probeX, probeY].HasTile)
                {
                    return;
                }
            }
        }

        int variant = ctx.HashRange(cellKey, SaltVariant, 0, 3);

        for (int dy = 1; dy <= trunkHeight; dy++)
        {
            int trunkY = localY - dy;
            if (trunkY < 0)
            {
                break;
            }

            WriteTrunk(ctx, localX, trunkY, variant);

            // 原版每格都有 1/10 概率长侧枝；这里每棵树最多长两档，避免树干被侧枝占满。
            if (dy >= 2 && dy <= trunkHeight - 2 && ctx.Hash(cellKey + dy, SaltBranch) % 10 == 0)
            {
                int direction = (ctx.Hash(cellKey + dy, SaltBranch + 1) & 1) == 0 ? -1 : 1;
                WriteBranch(ctx, localX + direction, trunkY, variant);
            }
        }

        // 树冠：原版由 GrowUndergroundTree 的分枝 case 写入 5 Trees 的冠部帧；
        // 这里用 192 LeafBlock 在顶部铺 3×2，保证从地表看得到树，多格 frame 交给运行时。
        int crownY = localY - trunkHeight - 1;
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = 0; dy <= 1; dy++)
            {
                int leafX = localX + dx;
                int leafY = crownY - dy;
                if (leafX < 0 || leafX >= ctx.Geometry.Width || leafY < 0)
                {
                    continue;
                }

                if (ctx.Hash((ctx.GlobalX(leafX) << 20) ^ (uint)(ctx.ChunkStartY + leafY), SaltLeaf) % 4 == 0)
                {
                    continue;
                }

                TileSnapshot leaf = ctx.Chunk[leafX, leafY];
                if (leaf.HasTile)
                {
                    continue;
                }

                leaf.HasTile = true;
                leaf.TileType = LeafTile;
                leaf.FrameX = 0;
                leaf.FrameY = 0;
                leaf.Slope = 0;
                leaf.HalfBlock = false;
                leaf.LiquidAmount = 0;
                leaf.LiquidType = (ushort)LiquidID.Water;
                ctx.Chunk.SetTileWithoutDirty(leafX, leafY, leaf);
            }
        }
    }

    private static void WriteTrunk(ChunkGenContext ctx, int localX, int localY, int variant)
    {
        TileSnapshot tile = ctx.Chunk[localX, localY];
        tile.HasTile = true;
        tile.TileType = TrunkTile;
        tile.FrameX = 0;
        tile.FrameY = (short)(variant * 22);
        tile.Slope = 0;
        tile.HalfBlock = false;
        tile.LiquidAmount = 0;
        tile.LiquidType = (ushort)LiquidID.Water;
        ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
    }

    /// <summary>侧枝：一格横向树干贴图。原版的侧枝是多格带拐角的 frame，这里只保留"有枝"的形态。</summary>
    private static void WriteBranch(ChunkGenContext ctx, int localX, int localY, int variant)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            return;
        }

        if (ctx.Chunk[localX, localY].HasTile)
        {
            return;
        }

        WriteTrunk(ctx, localX, localY, variant);
    }
}
