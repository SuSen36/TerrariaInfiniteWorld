using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks;

// 只借用正在生成的版本。随机流、写入归属和前态游标随区域层存活，不保存在共享 Pass 实例中。
internal interface IRegionalPassContext
{
    RegionalTerrain Region { get; }
    Random Random { get; }
    bool Published { get; }
    void Publish();
    ReadOnlySpan<(int Index, TileSnapshot Tile)> ChangesFor(ChunkCoord owner);
    long RegionOriginX { get; }
    ChunkGeometry Geometry { get; }
    ref TileSnapshot Cell(int x, int y, bool write = false);
    ReadOnlySpan<TileSnapshot> ReadStoneColumn(int x, int y, int count);
    (int Top, int Bottom)[] FindFallingRows(bool sandOnly);
    IEnumerable<(int X, int Y)> CurrentWetCells(int distance = 0);
    void FrameJungleNeighbors(int x, int y);
    void ProjectWater(ChunkGenContext ctx);
}
