using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

public sealed partial class JungleTemplePass : StructurePass
{
    /// <summary>原版祭坛是 3 宽 2 高。</summary>
    private const int AltarWidth = 3;
    private const int AltarHeight = 2;

    private static void ApplyLegacyAltars(ChunkGenContext ctx)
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
    /// 越界格跳过；右侧格已有祭坛帧时视为已扩写。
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
                tile.LiquidType = (ushort)LiquidID.Water;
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
