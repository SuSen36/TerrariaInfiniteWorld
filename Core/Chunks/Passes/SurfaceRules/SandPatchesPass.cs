namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>地下沙团。新版按区域重放选点和沙团轨迹，旧存档保留既有生成版本。</summary>
public sealed class SandPatchesPass : ChunkGenPass
{
    public SandPatchesPass()
        : base("Sand Patches", 0.8f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplySandPatches(ctx);
    }
}
