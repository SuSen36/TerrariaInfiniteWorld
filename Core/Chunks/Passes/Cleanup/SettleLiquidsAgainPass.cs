using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Cleanup;

public sealed class SettleLiquidsAgainPass : ChunkGenPass
{
    public SettleLiquidsAgainPass()
        : base("Settle Liquids Again", 0.3f,
            category: PassCategory.CleanupAndFraming,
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
            input = (ILiquidSettlementContext)region.FeatureInput(ctx, ChunkGenerator.RegionalSettleLiquidsAgainVersion);
            if (!input.Published)
            {
                SettleLiquidsPass.Generate(input, second: true);
                input.Publish();
            }
        }

        foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
            ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        input.ProjectWater(ctx);
        ctx.Chunk.Liquids.RemoveRange(0, oldActive);
        ctx.Chunk.LiquidBuffers.RemoveRange(0, oldBuffer);
    }

}
