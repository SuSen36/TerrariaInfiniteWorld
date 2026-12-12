namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域选址并生成地表土山，旧存档沿用早期生成版本。</summary>
public sealed class MountCavesPass : ChunkGenPass
{
    /// <summary>山体平均间距（格）。原版 8400 宽世界约 8 座。</summary>
    private const int MountainSpacing = 1000;

    /// <summary>Mountinater 的初始半径上限（80..120），用于筛选需要处理的锚点。</summary>
    private const int MaxMountainRadius = 120;

    private const int SaltCenterJitter = 7501;
    private const int SaltSeed = 7502;

    public MountCavesPass()
        : base("Mount Caves", 0.7f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
                    ctx.TerrainProfile.RegionAt(ctx.ChunkStartX).ApplyMountains(ctx);
        
    }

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
