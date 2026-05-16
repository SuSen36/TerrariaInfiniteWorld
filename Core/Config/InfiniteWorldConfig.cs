namespace TerrariaInfiniteWorld.Core.Config;

public sealed class InfiniteWorldConfig
{
    public int RecenterThresholdTiles { get; init; } = 800;

    public int RecenterShiftTiles { get; init; } = 2000;

    public int DynamicBoundaryPaddingTiles { get; init; } = 800;

    public int AutosaveIntervalTicks { get; init; } = 1800;
}
