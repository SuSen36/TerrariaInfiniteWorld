using System;
using System.IO;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// 基于文件系统的 chunk 持久化后端。
/// 文件按 32×32 region 目录组织：r.{regionX}.{regionY}/c.{chunkX}.{chunkY}.tiwc。
/// 写入时先写临时文件再原子替换，避免断电导致数据损坏。
/// </summary>
// TODO: 可引入 LRU 内存缓存，避免对同一 chunk 的反复磁盘读取
// TODO: Save 方法可改为异步 I/O 以避免阻塞主线程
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

    /// <inheritdoc />
    public bool Exists(ChunkCoord coord)
    {
        return File.Exists(GetPath(coord));
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
    /// <remarks>先写入 .tmp 临时文件，再通过 File.Replace/Move 原子替换，保证写入安全。</remarks>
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

    /// <summary>
    /// 根据 chunk 坐标计算文件路径。
    /// 每 32×32 个 chunk 归入一个 region 目录。
    /// </summary>
    private string GetPath(ChunkCoord coord)
    {
        long regionX = ChunkGeometry.FloorDiv(coord.X, 32);
        int regionY = ChunkGeometry.FloorDiv(coord.Y, 32);
        string regionDirectory = Path.Combine(_rootDirectory, $"r.{regionX}.{regionY}");
        return Path.Combine(regionDirectory, $"c.{coord.X}.{coord.Y}.tiwc");
    }
}
