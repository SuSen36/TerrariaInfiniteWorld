using TerrariaInfiniteWorld.Core.World;
using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 生命木树洞的墙。对应原版 "Wood Tree Walls"（AddGenPasses，WorldGen.cs:11831-11857）。
///
/// 原版逐格扫描 x ∈ [25, maxTilesX-25)、y ∈ [25, worldSurface)：
///   先看"十字五点"（本格、上下左右）里有没有 191 LivingWood；
///   再看四个**对角**格（原版条件是 k != i &amp;&amp; l != j，等价于只查对角），
///   对角格必须是 191 或已经是 244 LivingWoodUnsafe 墙；
///   两条都成立就把本格墙刷成 244。
///
/// 为什么是逐格而不是撒团：原版没有 genRand、没有数量参数，密度完全由已有生命木决定，
/// 所以 chunk 版也是同一套局部判定——只要读得到邻格，任何 chunk 都能独立算出同一结果。
///
/// 无限世界适配：
///   - x/y 的 25 格边界是世界边缘保护带，无限世界没有边界，去掉；
///   - 邻格落在本 chunk 外时读不到：这一格跳过而不是猜。猜的话 chunk 接缝两侧会判出不同结论，
///     同一棵树的墙在边界处会缺一条——跳过至少保证两侧都按各自可见事实处理，不会互相打架；
///   - 只改墙，不动图格身份（原版也只写 wall）。
/// </summary>
public sealed class WoodTreeWallsPass : ChunkGenPass
{
    /// <summary>原版扫描起点：x/y 都从 25 开始。</summary>
    private const int ScanMargin = 25;

    /// <summary>191 LivingWood：树洞的诱因图格。</summary>
    private const ushort LivingWoodTile = TileID.LivingWood;

    /// <summary>244 LivingWoodUnsafe：树洞里那层背景墙。</summary>
    private const ushort LivingWoodWall = WallID.LivingWoodUnsafe;

    private readonly int _regionalVersion;

    public WoodTreeWallsPass() : this(0)
    {
    }

    public WoodTreeWallsPass(int regionalVersion)
        : base("Wood Tree Walls", 0.5f,
            category: regionalVersion > 0 ? PassCategory.TerrainShape : PassCategory.SurfaceDecoration,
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
        int worldSurface = (int)ctx.WorldSurfaceBase;
        if (width <= 2 || height <= 2 || worldSurface <= ScanMargin)
        {
            return;
        }

        int chunkTopY = ctx.ChunkStartY;
        int fromY = System.Math.Max(ScanMargin, chunkTopY);
        int toY = System.Math.Min(worldSurface - 1, chunkTopY + height - 1);
        if (toY < fromY)
        {
            return;
        }

        for (int x = 0; x < width; x++)
        {
            for (int globalY = fromY; globalY <= toY; globalY++)
            {
                int localY = globalY - chunkTopY;
                if (!HasLivingWoodInCross(ctx, x, localY))
                {
                    continue;
                }

                if (!DiagonalsAreWoodOrWoodWall(ctx, x, localY))
                {
                    continue;
                }

                TileSnapshot tile = ctx.Chunk[x, localY];
                tile.WallType = LivingWoodWall;
                ctx.Chunk.SetTileWithoutDirty(x, localY, tile);
            }
        }
    }

    /// <summary>
    /// 原版十字五点判定。任一点读不到（跨 chunk）就放弃这一格：缺一个点可能让"有生命木"变成假阴性，
    /// 也可能让"对角线干净"变成假阳性，两种都会写出与邻居不一致的墙。
    /// </summary>
    private static bool HasLivingWoodInCross(ChunkGenContext ctx, int localX, int localY)
    {
        return TryIsLivingWood(ctx, localX, localY, out bool center) && center
            || TryIsLivingWood(ctx, localX, localY - 1, out bool up) && up
            || TryIsLivingWood(ctx, localX - 1, localY, out bool left) && left
            || TryIsLivingWood(ctx, localX + 1, localY, out bool right) && right
            || TryIsLivingWood(ctx, localX, localY + 1, out bool down) && down;
    }

    /// <summary>原版对角判定：四个对角格必须都是 191 或 244 墙；任一读不到视为不满足。</summary>
    private static bool DiagonalsAreWoodOrWoodWall(ChunkGenContext ctx, int localX, int localY)
    {
        for (int dx = -1; dx <= 1; dx += 2)
        {
            for (int dy = -1; dy <= 1; dy += 2)
            {
                if (!TryGetTile(ctx, localX + dx, localY + dy, out TileSnapshot diagonal))
                {
                    return false;
                }

                if (diagonal.TileType != LivingWoodTile && diagonal.WallType != LivingWoodWall)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool TryIsLivingWood(ChunkGenContext ctx, int localX, int localY, out bool isLivingWood)
    {
        if (!TryGetTile(ctx, localX, localY, out TileSnapshot tile))
        {
            isLivingWood = false;
            return false;
        }

        // 原版只比 type，不看 active：残留 type 的格同样参与判定，这里保持同义。
        isLivingWood = tile.TileType == LivingWoodTile;
        return true;
    }

    private static bool TryGetTile(ChunkGenContext ctx, int localX, int localY, out TileSnapshot tile)
    {
        if (localX < 0 || localX >= ctx.Geometry.Width || localY < 0 || localY >= ctx.Geometry.Height)
        {
            tile = default;
            return false;
        }

        tile = ctx.Chunk[localX, localY];
        return true;
    }
}
