using System;
using System.Collections.Generic;
using System.IO;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.WorldFeatures;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class VanillaSegmentChunkGenerator : IChunkGenerator, IChunkGeneratorPreloader
{
    private readonly IVanillaSegmentProvider _provider;
    private readonly IVanillaSegmentEvilProvider _evilProvider;
    private readonly VanillaOreVariantRandomizer _oreRandomizer;
    private readonly VanillaSegmentLayout _layout;
    private readonly VanillaSegmentSettings _settings;
    private readonly GlobalWorldFeatureSet _features;
    private readonly int _chunkWidth;
    private readonly int _chunkHeight;

    public VanillaSegmentChunkGenerator(IVanillaSegmentProvider provider, IVanillaSegmentEvilProvider evilProvider, VanillaOreVariantRandomizer oreRandomizer, ChunkGeometry geometry, VanillaSegmentSettings settings, GlobalWorldFeatureSet features)
    {
        _provider = provider;
        _evilProvider = evilProvider;
        _oreRandomizer = oreRandomizer;
        _settings = settings;
        _features = features;
        _layout = new VanillaSegmentLayout(settings);
        _chunkWidth = geometry.Width;
        _chunkHeight = geometry.Height;
    }

    public void Prepare(IReadOnlyCollection<ChunkCoord> coords, ChunkGeometry geometry)
    {
        HashSet<long> activeSegments = new();
        foreach (ChunkCoord coord in coords)
        {
            long startX = geometry.GetChunkStartX(coord);
            long endX = startX + geometry.Width - 1;
            activeSegments.Add(_layout.MapGlobalX(startX).SegmentIndex);
            activeSegments.Add(_layout.MapGlobalX(endX).SegmentIndex);
            if (_layout.IsFirstCoreColumn(startX))
            {
                _provider.ValidateSeam(_layout.GetSeamBefore(startX));
            }
        }

        foreach (long segmentIndex in activeSegments)
        {
            _provider.EnsureSegment(segmentIndex);
            _provider.PrefetchSegment(segmentIndex - 1);
            _provider.PrefetchSegment(segmentIndex + 1);
        }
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

            VanillaSegmentColumn source = MapSegmentSource(globalX);
            ChunkCoord sourceCoord = new(ChunkGeometry.FloorDiv(source.SourceX, geometry.Width), coord.Y);
            ChunkData? template = GetTemplateChunk(source.SegmentIndex, sourceCoord, templateCache);
            if (template == null)
            {
                continue;
            }

            int sourceLocalX = ChunkGeometry.FloorMod(source.SourceX, geometry.Width);
            VanillaSegmentEvil sourceEvil = _evilProvider.GetSegmentEvil(0);
            VanillaSegmentEvil targetEvil = _evilProvider.GetSegmentEvil(source.SegmentIndex);
            for (int y = 0; y < geometry.Height; y++)
            {
                TileSnapshot tile = VanillaSegmentEvilConverter.Convert(template[sourceLocalX, y], sourceEvil, targetEvil);
                tile = _oreRandomizer.Convert(tile, globalX, geometry.GetChunkStartY(coord) + y);
                chunk.SetTileWithoutDirty(x, y, tile);
            }
        }

        CopyVanillaPersistenceData(chunk, geometry, templateCache);
        chunk.Dirty = true;
        return chunk;
    }

    private void CopyVanillaPersistenceData(ChunkData chunk, ChunkGeometry geometry, Dictionary<SegmentChunkKey, ChunkData?> templateCache)
    {
        long chunkLeft = geometry.GetChunkStartX(chunk.Coord);
        long chunkRight = chunkLeft + geometry.Width - 1L;
        foreach (ChunkColumnRange range in EnumerateSourceRanges(chunk.Coord, geometry, templateCache))
        {
            CopyChests(chunk, range, chunkLeft, chunkRight);
            CopySigns(chunk, range, chunkLeft, chunkRight);
            CopyTileEntities(chunk, range, chunkLeft, chunkRight);
            CopyPressurePlates(chunk, range, chunkLeft, chunkRight);
            CopyMapTiles(chunk, range, chunkLeft, chunkRight);
            CopyModTiles(chunk, range, chunkLeft, chunkRight);
            CopyModContainers(chunk, range, chunkLeft, chunkRight);
            CopyLiquids(chunk, range, chunkLeft, chunkRight);
            CopyLiquidBuffers(chunk, range, chunkLeft, chunkRight);
        }
    }

    private IEnumerable<ChunkColumnRange> EnumerateSourceRanges(ChunkCoord coord, ChunkGeometry geometry, Dictionary<SegmentChunkKey, ChunkData?> templateCache)
    {
        long chunkStartX = geometry.GetChunkStartX(coord);
        ChunkColumnRange? current = null;
        for (int x = 0; x < geometry.Width; x++)
        {
            long globalX = chunkStartX + x;
            VanillaSegmentColumn source = MapSegmentSource(globalX);
            ChunkCoord sourceCoord = new(ChunkGeometry.FloorDiv(source.SourceX, geometry.Width), coord.Y);
            ChunkData? template = GetTemplateChunk(source.SegmentIndex, sourceCoord, templateCache);
            if (template == null)
            {
                if (current.HasValue)
                {
                    yield return current.Value;
                    current = null;
                }

                continue;
            }

            int sourceLocalX = ChunkGeometry.FloorMod(source.SourceX, geometry.Width);
            long sourceGlobalX = geometry.GetChunkStartX(sourceCoord) + sourceLocalX;
            if (current.HasValue &&
                current.Value.Template == template &&
                current.Value.TargetEndX + 1L == globalX &&
                current.Value.SourceEndX + 1L == sourceGlobalX)
            {
                ChunkColumnRange range = current.Value;
                range.TargetEndX = globalX;
                range.SourceEndX = sourceGlobalX;
                current = range;
            }
            else
            {
                if (current.HasValue)
                {
                    yield return current.Value;
                }

                current = new ChunkColumnRange(template, globalX, globalX, sourceGlobalX, sourceGlobalX);
            }
        }

        if (current.HasValue)
        {
            yield return current.Value;
        }
    }

    private VanillaSegmentColumn MapSegmentSource(long globalX)
    {
        if (_features.TryMapFeatureColumn(globalX, _settings.WorldWidth, _settings.OverlapWidth, _settings.CoreWidth, out int featureSourceX))
        {
            return new VanillaSegmentColumn(0, featureSourceX);
        }

        VanillaSegmentColumn source = _layout.MapGlobalX(globalX);
        int coreLocalX = source.SourceX - _settings.OverlapWidth;
        int offset = GetBlendedSegmentSourceOffset(source.SegmentIndex, coreLocalX);
        if (offset == 0)
        {
            return MapAwayFromIsolatedSource(source, globalX);
        }

        int signedOffset = GetSignedSourceOffset(offset);
        int shiftedCoreLocalX = Math.Clamp(coreLocalX + signedOffset, 0, _settings.CoreWidth - 1);
        if (shiftedCoreLocalX == coreLocalX)
        {
            return MapAwayFromIsolatedSource(source, globalX);
        }

        return MapAwayFromIsolatedSource(new VanillaSegmentColumn(source.SegmentIndex, _settings.OverlapWidth + shiftedCoreLocalX), globalX);
    }

    private VanillaSegmentColumn MapAwayFromIsolatedSource(VanillaSegmentColumn source, long globalX)
    {
        int remappedSourceX = _features.RemapAwayFromIsolatedSourceColumn(source.SourceX, _settings.WorldWidth, globalX);
        return remappedSourceX == source.SourceX ? source : new VanillaSegmentColumn(source.SegmentIndex, remappedSourceX);
    }

    private int GetBlendedSegmentSourceOffset(long segmentIndex, int coreLocalX)
    {
        int offset = GetSegmentSourceOffset(segmentIndex);
        int transitionWidth = GetTransitionWidth();
        if (transitionWidth <= 1)
        {
            return offset;
        }

        if (coreLocalX < transitionWidth)
        {
            int seamOffset = GetSeamSourceOffset(GetSegmentSourceOffset(segmentIndex - 1), offset);
            double amount = SmoothStep((double)coreLocalX / (transitionWidth - 1));
            return BlendSourceOffset(seamOffset, offset, amount);
        }

        int rightTransitionStart = _settings.CoreWidth - transitionWidth;
        if (coreLocalX >= rightTransitionStart)
        {
            int seamOffset = GetSeamSourceOffset(offset, GetSegmentSourceOffset(segmentIndex + 1));
            double amount = SmoothStep((double)(coreLocalX - rightTransitionStart) / (transitionWidth - 1));
            return BlendSourceOffset(offset, seamOffset, amount);
        }

        return offset;
    }

    private int GetSegmentSourceOffset(long segmentIndex)
    {
        if (segmentIndex == 0 || _settings.CoreWidth <= 1)
        {
            return 0;
        }

        int maxOffset = Math.Min(_settings.OverlapWidth / 8, _settings.CoreWidth / 64);
        if (maxOffset <= 0)
        {
            return 0;
        }

        int signedOffset = ChunkGeometry.FloorMod(_provider.GetSegmentSeed(segmentIndex), maxOffset * 2 + 1) - maxOffset;
        return ChunkGeometry.FloorMod(signedOffset, _settings.CoreWidth);
    }

    private int GetTransitionWidth()
    {
        return Math.Min(_settings.OverlapWidth, _settings.CoreWidth / 4);
    }

    private int GetSeamSourceOffset(int leftOffset, int rightOffset)
    {
        return BlendSourceOffset(leftOffset, rightOffset, 0.5d);
    }

    private int BlendSourceOffset(int fromOffset, int toOffset, double amount)
    {
        int delta = GetShortestSourceOffsetDelta(fromOffset, toOffset);
        return ChunkGeometry.FloorMod(fromOffset + (int)Math.Round(delta * amount), _settings.CoreWidth);
    }

    private int GetShortestSourceOffsetDelta(int fromOffset, int toOffset)
    {
        int half = _settings.CoreWidth / 2;
        return ChunkGeometry.FloorMod(toOffset - fromOffset + half, _settings.CoreWidth) - half;
    }

    private int GetSignedSourceOffset(int offset)
    {
        return GetShortestSourceOffsetDelta(0, offset);
    }

    private static double SmoothStep(double amount)
    {
        amount = Math.Clamp(amount, 0d, 1d);
        return amount * amount * (3d - 2d * amount);
    }

    private static void CopyChests(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredChest source in range.Template.Chests)
        {
            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.Chests.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopySigns(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredSign source in range.Template.Signs)
        {
            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.Signs.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyTileEntities(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredTileEntity source in range.Template.TileEntities)
        {
            if (!source.HasPosition)
            {
                continue;
            }

            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.TileEntities.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyPressurePlates(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredPressurePlate source in range.Template.PressurePlates)
        {
            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.PressurePlates.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyMapTiles(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredMapTile source in range.Template.MapTiles)
        {
            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.MapTiles.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyModTiles(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredModTileData source in range.Template.ModTiles)
        {
            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.ModTiles.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyModContainers(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredModContainerData source in range.Template.ModContainers)
        {
            if (!source.HasPosition)
            {
                continue;
            }

            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.ModContainers.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyLiquids(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredLiquid source in range.Template.Liquids)
        {
            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.Liquids.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyLiquidBuffers(ChunkData chunk, ChunkColumnRange range, long chunkLeft, long chunkRight)
    {
        foreach (StoredLiquidBuffer source in range.Template.LiquidBuffers)
        {
            CopyPositioned(source.GlobalX, range, chunkLeft, chunkRight, globalX => chunk.LiquidBuffers.Add(source.CopyTo(globalX)));
        }
    }

    private static void CopyPositioned(long sourceX, ChunkColumnRange range, long chunkLeft, long chunkRight, System.Action<long> copy)
    {
        if (!range.ContainsSourceX(sourceX))
        {
            return;
        }

        long globalX = range.ToTargetX(sourceX);
        if (globalX < chunkLeft || globalX > chunkRight)
        {
            return;
        }

        copy(globalX);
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

    private readonly record struct SegmentChunkKey(long SegmentIndex, ChunkCoord Coord);

    private record struct ChunkColumnRange(ChunkData Template, long TargetStartX, long TargetEndX, long SourceStartX, long SourceEndX)
    {
        public bool ContainsSourceX(long sourceX)
        {
            return sourceX >= SourceStartX && sourceX <= SourceEndX;
        }

        public long ToTargetX(long sourceX)
        {
            return TargetStartX + sourceX - SourceStartX;
        }
    }
}
