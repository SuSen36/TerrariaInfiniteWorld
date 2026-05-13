using System;
using System.Collections.Generic;
using System.IO;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class VanillaChunkTemplateGenerator : IChunkGenerator
{
    private readonly IChunkStore _store;
    private readonly int _chunkWidth;
    private readonly int _chunkHeight;
    private readonly int _vanillaWorldWidth;

    public VanillaChunkTemplateGenerator(IChunkStore store, ChunkGeometry geometry, int vanillaWorldWidth)
    {
        if (vanillaWorldWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(vanillaWorldWidth));
        }

        _store = store;
        _chunkWidth = geometry.Width;
        _chunkHeight = geometry.Height;
        _vanillaWorldWidth = vanillaWorldWidth;
    }

    public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
    {
        ChunkData chunk = new(coord, geometry.Width, geometry.Height)
        {
            Generated = true
        };
        Dictionary<ChunkCoord, ChunkData?> templateCache = new();
        long chunkStartX = geometry.GetChunkStartX(coord);

        for (int x = 0; x < geometry.Width; x++)
        {
            long globalX = chunkStartX + x;
            int sourceX = GetTemplateSourceX(globalX);
            ChunkCoord templateCoord = new(ChunkGeometry.FloorDiv(sourceX, geometry.Width), coord.Y);
            ChunkData? template = GetTemplateChunk(templateCoord, templateCache);
            if (template == null)
            {
                continue;
            }

            int sourceLocalX = ChunkGeometry.FloorMod(sourceX, geometry.Width);
            for (int y = 0; y < geometry.Height; y++)
            {
                chunk.SetTileWithoutDirty(x, y, template[sourceLocalX, y]);
            }
        }

        chunk.Dirty = true;
        return chunk;
    }

    private ChunkData? GetTemplateChunk(ChunkCoord coord, Dictionary<ChunkCoord, ChunkData?> templateCache)
    {
        if (!templateCache.TryGetValue(coord, out ChunkData? template))
        {
            template = _store.Load(coord);
            if (template != null)
            {
                ValidateTemplate(template);
            }

            templateCache[coord] = template;
        }

        return template;
    }

    private int GetTemplateSourceX(long globalX)
    {
        if (_vanillaWorldWidth == 1)
        {
            return 0;
        }

        long period = 2L * (_vanillaWorldWidth - 1);
        long offset = globalX % period;
        if (offset < 0)
        {
            offset += period;
        }

        long sourceX = offset < _vanillaWorldWidth ? offset : period - offset;
        return (int)sourceX;
    }

    private void ValidateTemplate(ChunkData template)
    {
        if (template.Width != _chunkWidth || template.Height != _chunkHeight)
        {
            throw new InvalidDataException($"Template chunk size {template.Width}x{template.Height} does not match {_chunkWidth}x{_chunkHeight}.");
        }
    }
}
