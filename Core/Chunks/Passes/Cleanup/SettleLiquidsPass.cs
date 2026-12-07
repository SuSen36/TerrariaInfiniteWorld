using System;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

/// <summary>
/// 旧生成路径按区块向下搬运液体。第51项母本的 QuickWater、WaterCheck 和活动/缓冲队列迭代会跨列与跨块传播，不能用这里的写入作为等价观察点。
/// </summary>
public sealed class SettleLiquidsPass : ChunkGenPass
{
    private readonly int _regionalVersion;

    public SettleLiquidsPass() : this(0)
    {
    }

    public SettleLiquidsPass(int regionalVersion)
        : base("Settle Liquids", 0.4f,
            category: PassCategory.LiquidAndPhysics,
            readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (_regionalVersion > 0) ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplySettleLiquids(ctx, _regionalVersion);
        else ApplyLegacy(ctx);
    }

    private static void ApplyLegacy(ChunkGenContext ctx)
    {
        int width = ctx.Geometry.Width;
        int height = ctx.Geometry.Height;

        // 自下而上处理：上层液体能找到下层已经让出的空间，避免来回搬。
        for (int x = 0; x < width; x++)
        {
            for (int y = height - 1; y >= 0; y--)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (tile.LiquidAmount == 0)
                {
                    continue;
                }

                int targetY = y;
                while (targetY + 1 < height)
                {
                    TileSnapshot below = ctx.Chunk[x, targetY + 1];
                    if (below.HasTile || below.LiquidAmount >= byte.MaxValue)
                    {
                        break;
                    }

                    targetY++;
                }

                if (targetY == y)
                {
                    continue;
                }

                TileSnapshot dest = ctx.Chunk[x, targetY];
                int room = byte.MaxValue - dest.LiquidAmount;
                int moved = tile.LiquidAmount < room ? tile.LiquidAmount : room;
                if (moved <= 0)
                {
                    continue;
                }

                dest.LiquidAmount = (byte)(dest.LiquidAmount + moved);
                dest.LiquidKind = tile.LiquidKind;
                tile.LiquidAmount = (byte)(tile.LiquidAmount - moved);

                ctx.Chunk[x, targetY] = dest;
                ctx.Chunk[x, y] = tile;
            }
        }
    }
}
