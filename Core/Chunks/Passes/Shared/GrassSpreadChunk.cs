using System;
using Terraria;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

/// <summary>
/// 原版 <c>WorldGen.SpreadGrass</c> 的 chunk 版本（WorldGen.cs:69417）。
///
/// 判定链与原版一致：
///   1. 目标格必须是指定的 dirt 类型；
///   2. 检查 3x3 邻域：只要有一格不是实心（即旁边有空气），就允许长草；
///      邻域出现岩浆时直接放弃；
///   3. 目标格必须可被生成期清除，且上方不能是腐化草(27)（对特定草种）；
///   4. 通过后把目标格改成 grass，并对邻域内仍是 dirt 的格递归蔓延（深度上限 1000）。
///
/// 与源码的差异：本 chunk 之外的邻域格按「空气」处理（允许长草），
/// 避免因为邻 chunk 尚未生成而在 chunk 边界形成一条不長草的缝。
/// </summary>
public static class GrassSpreadChunk
{
    private const int MaxSpreadDepth = 1000;

    public static void Spread(ChunkGenContext ctx, int localX, int localY, ushort dirtType, ushort grassType)
    {
        SpreadInternal(ctx, localX, localY, dirtType, grassType, 0);
    }

    private static void SpreadInternal(
        ChunkGenContext ctx,
        int localX,
        int localY,
        ushort dirtType,
        ushort grassType,
        int depth)
    {
        if (depth > MaxSpreadDepth)
        {
            return;
        }

        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;
        if (localX < 0 || localX >= width || localY < 0 || localY >= height)
        {
            return;
        }

        TileSnapshot tile = ctx.Chunk[localX, localY];
        if (!tile.HasTile || tile.TileType != dirtType)
        {
            return;
        }

        int minX = Math.Max(0, localX - 1);
        int maxX = Math.Min(width - 1, localX + 1);
        int minY = Math.Max(0, localY - 1);
        int maxY = Math.Min(height - 1, localY + 1);

        bool allSolid = true;
        for (int x = minX; x <= maxX && allSolid; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                TileSnapshot neighbour = ctx.Chunk[x, y];
                if (!neighbour.HasTile || !Main.tileSolid[neighbour.TileType])
                {
                    allSolid = false;
                    break;
                }

                if (neighbour.LiquidAmount > 0 && neighbour.LiquidKind == LiquidKind.Lava)
                {
                    allSolid = true;
                    break;
                }
            }
        }

        if (allSolid)
        {
            return;
        }

        if (!TileID.Sets.CanBeClearedDuringGeneration[tile.TileType])
        {
            return;
        }

        // 原版判的是 Main.tile[i, j - 1].type == 27，27 是向日葵：向日葵下方不长草。
        // y 向下增大，上方是 localY - 1。
        if (localY - 1 >= 0)
        {
            TileSnapshot above = ctx.Chunk[localX, localY - 1];
            if (above.HasTile && above.TileType == TileID.Sunflower)
            {
                return;
            }
        }

        tile.TileType = grassType;
        ctx.Chunk[localX, localY] = tile;

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                if (x == localX && y == localY)
                {
                    continue;
                }

                TileSnapshot neighbour = ctx.Chunk[x, y];
                if (!neighbour.HasTile || neighbour.TileType != dirtType)
                {
                    continue;
                }

                SpreadInternal(ctx, x, y, dirtType, grassType, depth + 1);
            }
        }
    }
}
