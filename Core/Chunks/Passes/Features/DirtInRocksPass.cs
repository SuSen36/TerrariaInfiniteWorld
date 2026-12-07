using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按区域岩层低界生成泥土轨迹。</summary>
public sealed class DirtInRocksPass : ChunkGenPass
{
    private const double ChunkTiles = 200.0 * 150.0;
    private const int SaltDeep = 7801;

    public DirtInRocksPass()
        : base("Dirt In Rocks", 0.9f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalDirtInRocksVersion)
        {
            ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyDirtInRocks(ctx);
        }
        else if ((int)ctx.RockLayerBase < ctx.MaxTilesY - 1)
        {
            PatchScatterChunk.Run(
                ctx, SaltDeep, 0.005 * ChunkTiles, searchRadius: 32,
                minY: (int)ctx.RockLayerBase, maxY: ctx.MaxTilesY - 1,
                minStrength: 2, maxStrength: 6,
                minSteps: 2, maxSteps: 40,
                type: TileID.Dirt);
        }
    }
}
