namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按逻辑区域采样连续地表，在所属区块写入双向泥土轨迹。旧存档沿用原有轨迹。</summary>
public sealed class TunnelsPass : ChunkGenPass
{
    /// <summary>隧道平均间距（格）。原版 8400 宽世界约 12 条。</summary>
    private const int TunnelSpacing = 667;

    private const int SampleCount = 10;
    private const int MinSampleStep = 5;
    private const int MaxSampleStep = 11;
    private const int MinSurfaceDrop = 11;
    private const int MaxSurfaceDrop = 16;
    private const int MinStrength = 5;
    private const int MaxStrength = 8;
    private const int MinSteps = 6;
    private const int MaxSteps = 9;

    /// <summary>单条隧道可能影响的最大水平半跨度，用于筛选需要处理的隧道。</summary>
    private const int MaxTunnelHalfSpan = 160;

    private const int SaltCenterJitter = 7401;
    private const int SaltSampleStep = 7402;
    private const int SaltDrop = 7403;
    private const int SaltStrengthA = 7404;
    private const int SaltStepsA = 7405;
    private const int SaltStrengthB = 7406;
    private const int SaltStepsB = 7407;
    private const int SaltSeed = 7408;

    public TunnelsPass()
        : base("Tunnels", 0.6f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
                    ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyTunnels(ctx);
        
    }

    /// <summary>
    /// 取指定全局列的地表高度。采样点可能落在本 chunk 之外，此时用最近的边界列近似，
    /// 不引入对邻 chunk 的依赖。
    /// </summary>
    private static int SurfaceAt(ChunkGenContext ctx, long globalX)
    {
        long local = globalX - ctx.ChunkStartX;
        if (local >= 0 && local < ctx.Geometry.Width)
        {
            return ctx.SurfaceYInt[(int)local];
        }

        return ctx.SurfaceYInt[local < 0 ? 0 : ctx.Geometry.Width - 1];
    }
}
