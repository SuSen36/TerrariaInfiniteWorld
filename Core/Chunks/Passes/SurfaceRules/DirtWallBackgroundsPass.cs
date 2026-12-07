using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域列的随机游走深度铺设地表背景墙。</summary>
public sealed class DirtWallBackgroundsPass : ChunkGenPass
{
    private const int SaltExtraDepth = 7601;

    public DirtWallBackgroundsPass()
        : base("Dirt Wall Backgrounds", 0.9f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalDirtWallBackgroundsVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyDirtWallBackgrounds(ctx);
        }
        else
        {
            ApplyLegacy(ctx);
        }
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        for (int x = 0; x < width; x++)
        {
            long globalX = ctx.ChunkStartX + x;
            int surfaceY = ctx.SurfaceYInt[x];
            if (surfaceY <= 0 || surfaceY >= ctx.MaxTilesY)
            {
                continue;
            }

            int extra = ctx.HashRange(globalX, SaltExtraDepth, 0, 11);
            int limit = Math.Min(ctx.MaxTilesY - 1, surfaceY + 10 + extra);

            for (int globalY = surfaceY; globalY <= limit; globalY++)
            {
                if (!ctx.IsInChunkY(globalY))
                {
                    continue;
                }

                int localY = globalY - ctx.ChunkStartY;
                TileSnapshot tile = ctx.Chunk[x, localY];
                if (!tile.HasTile || tile.WallType == WallID.Cave6Unsafe)
                {
                    continue;
                }

                tile.WallType = tile.TileType == TileID.IceBlock
                    ? (ushort)WallID.IceUnsafe
                    : (ushort)WallID.DirtUnsafe;
                ctx.Chunk[x, localY] = tile;
            }
        }
    }
}
