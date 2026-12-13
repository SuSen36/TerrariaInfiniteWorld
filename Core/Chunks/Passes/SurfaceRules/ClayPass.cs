using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域地层高度生成黏土团，并还原首个实块起五格内的黏土。</summary>
public sealed class ClayPass : ChunkGenPass
{
    private const double ChunkTiles = ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight;
    private const int SurfaceBand = 20;

    private const int SaltUpper = 7901;
    private const int SaltSurface = 7902;
    private const int SaltDeep = 7903;

    public ClayPass()
        : base("Clay", 0.7f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyClay(ctx);
    }

    /// <summary>
    /// 原版末段：逐列从地表向下 5 格内把黏土改回泥土，避免地表出现黏土。
    /// </summary>
    private static void CleanSurfaceClay(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        for (int x = 0; x < width; x++)
        {
            int surfaceY = ctx.SurfaceYInt[x];
            if (surfaceY <= 0)
            {
                continue;
            }

            int limit = surfaceY + 5;
            for (int globalY = surfaceY; globalY < limit; globalY++)
            {
                if (!ctx.IsInChunkY(globalY))
                {
                    break;
                }

                int localY = globalY - ctx.ChunkStartY;
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (tile.HasTile && tile.TileType == TileID.ClayBlock)
                {
                    tile.TileType = TileID.Dirt;
                    ctx.Chunk[x, localY] = tile;
                }
            }
        }
    }
}
