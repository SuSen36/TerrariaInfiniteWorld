using System.Collections.Generic;
using System.IO;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class VanillaSegmentChunkGenerator : IChunkGenerator, IChunkGeneratorPreloader, IChunkGenerationReadiness
{
    private readonly IVanillaSegmentProvider _provider;
    private readonly VanillaSegmentLayout _layout;
    private readonly int _chunkWidth;
    private readonly int _chunkHeight;

    public VanillaSegmentChunkGenerator(IVanillaSegmentProvider provider, ChunkGeometry geometry, VanillaSegmentSettings settings)
    {
        _provider = provider;
        _layout = new VanillaSegmentLayout(settings);
        _chunkWidth = geometry.Width;
        _chunkHeight = geometry.Height;
    }

    public void Prepare(IReadOnlyCollection<ChunkCoord> coords, ChunkGeometry geometry)
    {
        HashSet<long> activeSegments = CollectSegments(coords, geometry);
        foreach (long segmentIndex in activeSegments)
        {
            _ = _provider.EnsureSegment(segmentIndex);
        }

        PrefetchAdjacent(activeSegments);
    }

    public bool EnsureReady(IReadOnlyCollection<ChunkCoord> coords, ChunkGeometry geometry)
    {
        bool ready = true;
        HashSet<long> activeSegments = CollectSegments(coords, geometry);
        foreach (long segmentIndex in activeSegments)
        {
            ready &= _provider.EnsureSegment(segmentIndex);
        }

        PrefetchAdjacent(activeSegments);

        return ready;
    }

    public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
    {
        ChunkData chunk = new(coord, geometry.Width, geometry.Height)
        {
            Generated = true
        };
        Dictionary<SegmentChunkKey, ChunkData?> templateCache = new();
        long chunkStartX = geometry.GetChunkStartX(coord);

        for (int x = 0; x < geometry.Width; x++)
        {
            long globalX = chunkStartX + x;
            if (_layout.IsFirstCoreColumn(globalX))
            {
                _provider.ValidateSeam(_layout.GetSeamBefore(globalX));
            }

            VanillaSegmentColumn source = _layout.MapGlobalX(globalX);
            ChunkCoord sourceCoord = new(ChunkGeometry.FloorDiv(source.SourceX, geometry.Width), coord.Y);
            ChunkData? template = GetTemplateChunk(source.SegmentIndex, sourceCoord, templateCache);
            if (template == null)
            {
                continue;
            }

            int sourceLocalX = ChunkGeometry.FloorMod(source.SourceX, geometry.Width);
            for (int y = 0; y < geometry.Height; y++)
            {
                chunk.SetTileWithoutDirty(x, y, template[sourceLocalX, y]);
            }
        }

        chunk.Dirty = true;
        _provider.SaveGeneratedChunk(chunk);
        return chunk;
    }

    private ChunkData? GetTemplateChunk(long segmentIndex, ChunkCoord coord, Dictionary<SegmentChunkKey, ChunkData?> templateCache)
    {
        SegmentChunkKey key = new(segmentIndex, coord);
        if (!templateCache.TryGetValue(key, out ChunkData? template))
        {
            template = _provider.LoadChunk(segmentIndex, coord);
            if (template != null)
            {
                ValidateTemplate(template);
            }

            templateCache[key] = template;
        }

        return template;
    }

    private void ValidateTemplate(ChunkData template)
    {
        if (template.Width != _chunkWidth || template.Height != _chunkHeight)
        {
            throw new InvalidDataException($"Template chunk size {template.Width}x{template.Height} does not match {_chunkWidth}x{_chunkHeight}.");
        }
    }

    private HashSet<long> CollectSegments(IReadOnlyCollection<ChunkCoord> coords, ChunkGeometry geometry)
    {
        HashSet<long> activeSegments = new();
        foreach (ChunkCoord coord in coords)
        {
            long startX = geometry.GetChunkStartX(coord);
            long endX = startX + geometry.Width - 1;
            activeSegments.Add(_layout.MapGlobalX(startX).SegmentIndex);
            activeSegments.Add(_layout.MapGlobalX(endX).SegmentIndex);
        }

        return activeSegments;
    }

    private void PrefetchAdjacent(HashSet<long> activeSegments)
    {
        foreach (long segmentIndex in activeSegments)
        {
            _provider.PrefetchSegment(segmentIndex - 1);
            _provider.PrefetchSegment(segmentIndex + 1);
        }
    }

    private readonly record struct SegmentChunkKey(long SegmentIndex, ChunkCoord Coord);
}
