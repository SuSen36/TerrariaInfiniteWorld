using System;
using System.IO;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

public sealed class VanillaChunkTemplateGenerator : IChunkGenerator
{
    private readonly IChunkStore _store;
    private readonly long _templateStartChunkX;
    private readonly long _templateChunkCount;
    private readonly int _chunkWidth;
    private readonly int _chunkHeight;

    public VanillaChunkTemplateGenerator(IChunkStore store, ChunkGeometry geometry, int vanillaWorldWidth)
    {
        if (vanillaWorldWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(vanillaWorldWidth));
        }

        _store = store;
        _templateStartChunkX = 0;
        _templateChunkCount = ChunkGeometry.FloorDiv(vanillaWorldWidth - 1, geometry.Width) + 1L;
        _chunkWidth = geometry.Width;
        _chunkHeight = geometry.Height;
    }

    public ChunkData Generate(ChunkCoord coord, ChunkGeometry geometry)
    {
        ChunkCoord templateCoord = new(GetTemplateChunkX(coord.X), coord.Y);
        ChunkData? template = _store.Load(templateCoord);
        if (template == null)
        {
            return new ChunkData(coord, geometry.Width, geometry.Height)
            {
                Generated = true,
                Dirty = true
            };
        }
        ValidateTemplate(template);

        ChunkData chunk = new(coord, geometry.Width, geometry.Height)
        {
            Generated = true
        };

        for (int x = 0; x < geometry.Width; x++)
        {
            for (int y = 0; y < geometry.Height; y++)
            {
                chunk.SetTileWithoutDirty(x, y, template[x, y]);
            }
        }

        chunk.Dirty = true;
        return chunk;
    }

    private long GetTemplateChunkX(long chunkX)
    {
        if (_templateChunkCount <= 0)
        {
            throw new InvalidDataException("Vanilla template chunk count must be positive.");
        }

        long offset = (chunkX - _templateStartChunkX) % _templateChunkCount;
        if (offset < 0)
        {
            offset += _templateChunkCount;
        }

        return _templateStartChunkX + offset;
    }

    private void ValidateTemplate(ChunkData template)
    {
        if (template.Width != _chunkWidth || template.Height != _chunkHeight)
        {
            throw new InvalidDataException($"Template chunk size {template.Width}x{template.Height} does not match {_chunkWidth}x{_chunkHeight}.");
        }
    }
}
