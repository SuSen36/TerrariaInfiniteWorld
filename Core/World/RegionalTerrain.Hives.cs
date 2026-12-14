using System;
using System.Collections.Generic;
using System.Drawing;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly List<GlobalTilePosition> HiveLarvae = new();
    internal readonly List<(GlobalTilePosition TopLeft, int Width, int Height)> HiveProtectedAreas = new();

    internal sealed partial class BatchField
    {
        internal List<Point> LarvaPositions { get; } = new();
        internal List<(Point Origin, Rectangle Bounds, int FirstLarva, int LarvaCount, int FirstProtected, int ProtectedCount)> HiveOrigins { get; } = new();
        // Modified 是区域暂存块的写入日志，涵盖工具函数间接产生的帧和液体队列标记。
        // 每座蜂巢开启新的去重区间，以便两座结构写过同一格时都能登记该格。
        internal Rectangle CollectJungleWriteBounds(int[]? starts)
        {
            int left = _settings.Width, top = _settings.Height, right = 0, bottom = 0;
            for (int slot = 0; slot < _blocks.Length; slot++)
            {
                JungleBlock? block = _blocks[slot];
                int start = starts?[slot] ?? 0;
                if (block == null || start == block.Modified.Count) continue;
                ChunkCoord key = new(slot / _rows, slot % _rows);
                int chunkX = checked((int)_geometry.GetChunkStartX(key));
                int chunkY = _geometry.GetChunkStartY(key);
                for (int i = start; i < block.Modified.Count; i++)
                {
                    int index = block.Modified[i];
                    int x = chunkX + index / _geometry.Height, y = chunkY + index % _geometry.Height;
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x + 1);
                    bottom = Math.Max(bottom, y + 1);
                    if (starts != null) block.Dirty[index] = false;
                }
                if (starts != null) starts[slot] = block.Modified.Count;
            }
            return right == 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
        }
    }
}
