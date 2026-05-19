using System;
using System.IO;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// Stores chunks under 32x32 region directories to keep save folders scalable.
/// </summary>
public sealed class FileChunkStore : IChunkStore
{
    private readonly string _rootDirectory;

    public FileChunkStore(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
        {
            throw new ArgumentException("Chunk store root must not be empty.", nameof(rootDirectory));
        }

        _rootDirectory = rootDirectory;
        Directory.CreateDirectory(_rootDirectory);
    }

    public bool Exists(ChunkCoord coord)
    {
        return File.Exists(GetPath(coord));
    }

    public ChunkData? Load(ChunkCoord coord)
    {
        string path = GetPath(coord);
        if (!File.Exists(path))
        {
            return null;
        }

        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return ChunkSerializer.Read(stream);
    }

    public void Save(ChunkData chunk)
    {
        string path = GetPath(chunk.Coord);
        string directory = Path.GetDirectoryName(path) ?? _rootDirectory;
        Directory.CreateDirectory(directory);

        string tempPath = path + ".tmp";
        using (FileStream stream = File.Create(tempPath))
        {
            ChunkSerializer.Write(stream, chunk);
        }

        if (File.Exists(path))
        {
            File.Replace(tempPath, path, null);
        }
        else
        {
            File.Move(tempPath, path);
        }
        chunk.Dirty = false;
    }

    private string GetPath(ChunkCoord coord)
    {
        long regionX = ChunkGeometry.FloorDiv(coord.X, 32);
        int regionY = ChunkGeometry.FloorDiv(coord.Y, 32);
        string regionDirectory = Path.Combine(_rootDirectory, $"r.{regionX}.{regionY}");
        return Path.Combine(regionDirectory, $"c.{coord.X}.{coord.Y}.tiwc");
    }
}
