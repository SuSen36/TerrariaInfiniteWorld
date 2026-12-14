using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

internal interface ILiquidSettlementContext : IRegionalPassContext
{
    (List<(int X, int Y, int Kill)> Active, List<(int X, int Y)> Buffer, int Capacity) BeginSettlement();
    void RebuildSettleQueue();
    void UpdateSettleCell(int index);
    void DeleteSettleCell(int index, bool stuck);
    void EnqueueSettleCell(int x, int y);
    void ApplyUnderworldSeamPools();
    void FinishSettlement();
}

public sealed class SettleLiquidsPass : ChunkGenPass
{
    private const int SettleCycles = 10;
    private const int SettleRounds = 10;
    private const int StuckLimit = 10000;

    public SettleLiquidsPass()
        : base("Settle Liquids", 0.4f,
            category: PassCategory.LiquidAndPhysics,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int oldActive = ctx.Chunk.Liquids.Count;
        int oldBuffer = ctx.Chunk.LiquidBuffers.Count;
        RegionalTerrain region = ctx.Region;
        ILiquidSettlementContext input;
        lock (region.GenerationLock)
        {
            input = (ILiquidSettlementContext)region.FeatureInput(ctx, ChunkGenerator.RegionalSettleLiquidsVersion);
            if (!input.Published)
            {
                Generate(input, second: false);
                input.Publish();
            }
        }

        foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
            ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        input.ProjectWater(ctx);
        ctx.Chunk.Liquids.RemoveRange(0, oldActive);
        ctx.Chunk.LiquidBuffers.RemoveRange(0, oldBuffer);
    }

    internal static void Generate(ILiquidSettlementContext input, bool second)
    {
        RegionalTerrain region = input.Region;
        TerrainRegionSettings settings = region.Settings;
        (List<(int X, int Y, int Kill)> active, List<(int X, int Y)> buffer, int capacity) = input.BeginSettlement();
        (int cycle, int stuckCount, int stuckAmount) = second ? region.SettleUpdateState : default;
        int removalThreshold = settings.LiquidServerMode ? SettleCycles : 8;
        int slice = capacity / SettleCycles;
        for (int round = 0; round < SettleRounds; round++)
        {
            input.RebuildSettleQueue();
            int budget = (active.Count + buffer.Count) * 5;
            while (active.Count != 0 && budget-- > 0)
            {
                region.SettleQuickFall = true;
                int start = cycle * slice;
                cycle++;
                int end = cycle == SettleCycles ? active.Count : cycle * slice;
                if (end > active.Count)
                {
                    end = active.Count;
                    cycle = SettleCycles;
                }
                for (int i = start; i < end; i++) input.UpdateSettleCell(i);
                if (cycle != SettleCycles) continue;
                cycle = 0;
                for (int i = active.Count - 1; i >= 0; i--)
                {
                    (int x, int y, int kill) = active[i];
                    if (kill < removalThreshold) continue;
                    if (input.Cell(x, y).LiquidAmount == 254) input.Cell(x, y, true).LiquidAmount = byte.MaxValue;
                    input.DeleteSettleCell(i, false);
                }
                int refill = Math.Min(active.Count, buffer.Count);
                for (int i = 0; i < refill; i++)
                {
                    (int x, int y) = buffer[0];
                    input.Cell(x, y, true).CheckingLiquid = false;
                    input.EnqueueSettleCell(x, y);
                    buffer[0] = buffer[^1];
                    buffer.RemoveAt(buffer.Count - 1);
                }
                if (active.Count > 0 && Math.Abs(active.Count - stuckAmount) < 50) stuckCount++;
                else
                {
                    stuckCount = 0;
                    stuckAmount = active.Count;
                }
                if (stuckCount < StuckLimit) continue;
                for (int i = active.Count - 1; i >= 0; i--) input.DeleteSettleCell(i, true);
                stuckCount = 0;
            }
        }
        // 第99项在最后一次 WaterCheck 前对齐连续世界的地狱熔池。
        if (second && settings.ColumnMode == TerrainColumnMode.Continuous) input.ApplyUnderworldSeamPools();
        input.RebuildSettleQueue();
        region.SettleUpdateState = (cycle, stuckCount, stuckAmount);
        input.FinishSettlement();
    }
}
