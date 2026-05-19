using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// Maps an infinite global X coordinate into a source segment and its safe core column.
/// </summary>
public sealed class VanillaSegmentLayout
{
    private readonly VanillaSegmentSettings _settings;

    public VanillaSegmentLayout(VanillaSegmentSettings settings)
    {
        _settings = settings;
    }

    public VanillaSegmentColumn MapGlobalX(long globalX)
    {
        long segmentIndex = ChunkGeometry.FloorDiv(globalX, _settings.CoreWidth);
        int coreLocalX = ChunkGeometry.FloorMod(globalX, _settings.CoreWidth);
        int sourceX = _settings.OverlapWidth + coreLocalX;
        return new VanillaSegmentColumn(segmentIndex, sourceX);
    }

    public bool IsFirstCoreColumn(long globalX)
    {
        return ChunkGeometry.FloorMod(globalX, _settings.CoreWidth) == 0;
    }

    public VanillaSegmentSeam GetSeamBefore(long globalX)
    {
        long rightSegmentIndex = ChunkGeometry.FloorDiv(globalX, _settings.CoreWidth);
        return new VanillaSegmentSeam(rightSegmentIndex - 1, rightSegmentIndex, _settings.OverlapWidth + _settings.CoreWidth - 1, _settings.OverlapWidth);
    }
}
