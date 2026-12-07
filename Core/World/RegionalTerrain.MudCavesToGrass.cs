using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int ClumpLimit = 20, ScanMargin = 10, CounterMargin = 5;
    private const ushort MudMaterial = 59, JungleGrassMaterial = 60;
    private const byte SolidCell = 1, LavaCell = 2;

    private sealed partial class JungleField
    {
        private readonly Dictionary<ChunkCoord, byte[]> _clumpInputs = new();

        internal byte[] ClumpInput(ChunkCoord key, JungleBlock? source = null)
        {
            lock (_clumpInputs)
            {
                if (!_clumpInputs.TryGetValue(key, out byte[]? cells))
                {
                    int x = checked((int)_geometry.GetChunkStartX(key)), y = _geometry.GetChunkStartY(key);
                    source ??= _blocks[(int)key.X * _rows + key.Y] ?? Load(x, y);
                    cells = new byte[source.Tiles.Length];
                    // 本前缀能产生的活动材料均为可清除实心块；熔岩与活动位彼此独立。
                    for (int i = 0; i < cells.Length; i++)
                    {
                        ref TileSnapshot tile = ref source.Tiles[i];
                        cells[i] = (byte)((tile.HasTile ? SolidCell : 0) |
                            (tile.LiquidAmount > 0 && tile.LiquidKind == LiquidKind.Lava ? LavaCell : 0));
                    }
                    _clumpInputs.Add(key, cells);
                }
                return cells;
            }
        }
    }

    internal void ApplyMudCavesToGrass(ChunkGenContext ctx)
    {
        bool bees = Settings.NotTheBees && ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalBeeMudGrassVersion;
        ApplyMudCavesToGrass((ctx.Geometry, ctx.Coord, bees), (ctx.Chunk.GenerationTiles, 1, ctx.Geometry.Width));
    }

    // ChunkData 按行存储，区域前态按列存储。两种布局直接在各自的目标数组上执行同一套写入。
    private void ApplyMudCavesToGrass((ChunkGeometry Geometry, ChunkCoord Owner, bool Bees) area,
        (TileSnapshot[] Tiles, int XStride, int YStride) output)
    {
        int ownerX = ChunkGeometry.FloorMod(area.Geometry.GetChunkStartX(area.Owner), Settings.Width);
        int ownerY = area.Geometry.GetChunkStartY(area.Owner);
        int width = area.Geometry.Width, height = area.Geometry.Height;
        // 普通种子只会改动活动格。其上下各20行足以判定相连的小分量和暴露；蜂蜜种子也会改空格的墙与液体。
        int firstRow = area.Bees ? 0 : height, endRow = area.Bees ? height : 0;
        for (int x = 0; x < width && (firstRow != 0 || endRow != height); x++)
        {
            int offset = x * output.XStride;
            for (int y = 0; y < firstRow; y++)
            {
                if (!output.Tiles[offset + y * output.YStride].HasTile) continue;
                firstRow = y;
                break;
            }
            for (int y = height - 1; y >= endRow && y >= firstRow; y--)
            {
                if (!output.Tiles[offset + y * output.YStride].HasTile) continue;
                endRow = y + 1;
                break;
            }
        }
        int left = Math.Max(0, ownerX - ClumpLimit), top = Math.Max(0, ownerY + firstRow - ClumpLimit);
        int right = Math.Min(Settings.Width, ownerX + width + ClumpLimit);
        int bottom = endRow == 0 ? top : Math.Min(Settings.Height, ownerY + endRow + ClumpLimit);
        int stride = Math.Max(0, bottom - top) + 2;
        byte[] input = new byte[(right - left + 2) * stride];
        int Index(int x, int y) => (x - left + 1) * stride + y - top + 1;
        JungleField jungle = _jungle.Value;
        for (int col = left; col < right;)
        {
            int nextCol = Math.Min(right, col + width - col % width);
            for (int y = top; y < bottom;)
            {
                ChunkCoord key = area.Geometry.GetChunkCoord(col, y);
                int count = Math.Min(bottom - y, height - y % height);
                byte[] clump = jungle.ClumpInput(key);
                byte[]? choices = area.Bees && y < Settings.Height - BeeBottomMargin ? jungle.BeeChoices(key) : null;
                for (int x = col; x < nextCol; x++)
                {
                    Array.Copy(clump, SurfaceCellIndex(x, y), input, Index(x, y), count);
                    if (choices == null) continue;
                    int end = Math.Min(y + count, Settings.Height - BeeBottomMargin);
                    for (int row = y; row < end; row++)
                    {
                        byte choice = choices[SurfaceCellIndex(x, row)];
                        if ((choice & BeeSkip) != 0) continue;
                        bool honey = row <= _holeLavaLine + 2 && (row <= _rockLayer || x >= BeachDistance + 200 && x <= Settings.Width - BeachDistance - 200);
                        if (honey) input[Index(x, row)] &= SolidCell;
                        if (x < ownerX || x >= ownerX + width || row < ownerY || row >= ownerY + height) continue;
                        ref TileSnapshot tile = ref output.Tiles[(x - ownerX) * output.XStride + (row - ownerY) * output.YStride];
                        if (tile.HasTile && !tile.Inactive)
                        {
                            tile.TileType = tile.TileType switch
                            {
                                0 or MudMaterial => MudMaterial,
                                GrassMaterial => (choice & BeeDeep) != 0 ? MushroomGrass : JungleGrassMaterial,
                                >= 63 and <= 68 => CrispyHoney,
                                Sand when (choice & BeeSand) != 0 => HoneyBlock,
                                _ when (choice & BeeDeep) != 0 => CrispyHoney,
                                _ when (choice & BeeHive) != 0 => HiveMaterial,
                                _ => tile.TileType
                            };
                        }
                        if ((choice & BeeWall) != 0) tile.WallType = HiveWall;
                        if (honey && tile.LiquidAmount > 0) tile.LiquidKind = LiquidKind.Honey;
                    }
                }
                y += count;
            }
            col = nextCol;
        }

        // 泥与丛林草的实心性相同，完整遍历下每格的最终暴露判定与递归访问顺序无关。
        for (int x = Math.Max(ownerX, ScanMargin); x < Math.Min(ownerX + width, Settings.Width - ScanMargin); x++)
        {
            for (int y = Math.Max(ownerY + firstRow, ScanMargin); y < Math.Min(ownerY + endRow, Settings.Height - ScanMargin); y++)
            {
                ref TileSnapshot tile = ref output.Tiles[(x - ownerX) * output.XStride + (y - ownerY) * output.YStride];
                if (!tile.HasTile || tile.TileType != MudMaterial || !Exposed(Index(x, y))) continue;
                tile.TileType = JungleGrassMaterial;
                tile.TileColor = 0;
                tile.InvisibleBlock = tile.FullbrightBlock = false;

            }
        }

        // 小于20格的四连通分量至多延伸18格。扫描其任一合格列段末端与从段首计数等价。
        // 固液前态在本次查询中固定；已连通到至少20格的分量可复用该结论。
        const byte Visited = 1, Large = 2;
        byte[] seen = new byte[input.Length];
        int[] component = new int[ClumpLimit];
        int[] offsets = { -stride, stride, -1, 1 };
        for (int x = Math.Max(left, ScanMargin); x < Math.Min(right, Settings.Width - ScanMargin); x++)
        {
            for (int y = Math.Max(top, ScanMargin); y < Math.Min(bottom, Settings.Height - ScanMargin - 1); y++)
            {
                int seed = Index(x, y);
                if (seen[seed] != 0 || (input[seed] & SolidCell) == 0 || (input[seed + 1] & SolidCell) != 0) continue;
                RemoveClump(seed);
            }
        }

        bool Exposed(int center)
        {
            bool exposed = false;
            for (int col = center - stride; col <= center + stride; col += stride)
            {
                for (int row = col - 1; row <= col + 1; row++)
                {
                    if ((input[row] & LavaCell) != 0) { exposed = false; break; }
                    if ((input[row] & SolidCell) == 0) exposed = true;
                }
            }
            return exposed;
        }

        void RemoveClump(int seed)
        {
            component[0] = seed;
            seen[seed] = Visited;
            bool large = false;
            int count = 1;
            for (int i = 0; i < count && count < ClumpLimit && !large; i++)
            {
                foreach (int offset in offsets)
                {
                    int next = component[i] + offset;
                    if ((input[next] & SolidCell) == 0 || seen[next] == Visited) continue;
                    int x = left + next / stride - 1, y = top + next % stride - 1;
                    if (x < CounterMargin || x > Settings.Width - CounterMargin || y < CounterMargin || y > Settings.Height - CounterMargin) continue;
                    if (seen[next] == Large)
                    {
                        large = true;
                        break;
                    }
                    seen[next] = Visited;
                    component[count++] = next;
                    if (count == ClumpLimit) break;
                }
            }
            if (large || count == ClumpLimit)
            {
                for (int i = 0; i < count; i++) seen[component[i]] = Large;
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    int x = left + component[i] / stride - 1 - ownerX, y = top + component[i] % stride - 1 - ownerY;
                    if ((uint)x >= width || (uint)y >= height) continue;
                    ref TileSnapshot tile = ref output.Tiles[x * output.XStride + y * output.YStride];
                    tile.HasTile = false;
                }
            }
        }
    }
}
