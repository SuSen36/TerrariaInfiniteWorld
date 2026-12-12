namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>地下沙团。新版按区域重放选点和沙团轨迹，旧存档保留既有生成版本。</summary>
public sealed class SandPatchesPass : ChunkGenPass
{
    /// <summary>沙团平均间距（格）。原版 8400 宽世界约 109 个，即每 77 格一个。</summary>
    private const int PatchSpacing = 77;

    private const int MinStrength = 15;
    private const int MaxStrength = 70;
    private const int MinSteps = 20;
    private const int MaxSteps = 130;

    private const int SaltCenterJitter = 7301;
    private const int SaltDepth = 7302;
    private const int SaltStrength = 7303;
    private const int SaltSteps = 7304;
    private const int SaltRunnerSeed = 7305;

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
