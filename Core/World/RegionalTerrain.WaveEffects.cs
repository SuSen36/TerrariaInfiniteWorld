using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int ActiveLiquidLimit = 24999;
    private const int BufferedLiquidLimit = 49998;
    private const int FrameDepthLimit = 25;

    [Flags]
    private enum WaveLayer : ushort { Dune = 1, SandPatch = 2, Tunnel = 4, Mountain = 8, Stone = 16, Dirt = 32, Clay = 64, SurfaceRunner = 128, SurfaceTunnel = 256, WetTunnel = 512 }
    private struct WaveCell
    {
        internal WaveLayer Layers;
        internal TileSnapshot Tile;
        internal bool Initialized, Changed, Killed;
    }
    private readonly record struct WaveEdit(int X, int Y, short FrameX, short FrameY, bool Killed);
    private sealed record WaveEffects(ILookup<ChunkCoord, WaveEdit> Tiles, ILookup<ChunkCoord, (int X, int Y, bool Buffered, int Order)> Water);
    private readonly Lazy<WaveEffects> _waveEffects;

    private WaveEffects BuildWaveEffects()
    {
        ChunkGeometry geometry = new();
        int rows = (Settings.Height + geometry.Height - 1) / geometry.Height;
        // 只为波形或递归邻格触及的区块解码前序材料。临时状态不写入其它 owner。
        WaveCell[][] inputs = new WaveCell[((Settings.Width + geometry.Width - 1) / geometry.Width) * rows][];
        List<(int X, int Y)> changes = new();
        List<(int X, int Y, bool Buffered, int Order)> water = new();
        foreach (WaveSlice slice in _waveSlices.Value)
        {
            for (int y = slice.Top; y < slice.End; y++)
            {
                int x = slice.X;
                ref WaveCell cell = ref Read(x, y);
                if (!cell.Tile.HasTile) continue;
                cell.Tile.HasTile = false;
                cell.Tile.FrameX = cell.Tile.FrameY = -1;
                cell.Tile.Slope = 0;
                cell.Killed = true;
                if (!cell.Changed) changes.Add((x, y));
                cell.Changed = true;
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++) Frame(col, row, 0);
            }
        }
        List<WaveEdit> edits = new(changes.Count);
        foreach ((int x, int y) in changes)
        {
            ref WaveCell cell = ref Read(x, y);
            edits.Add(new WaveEdit(x, y, cell.Tile.FrameX, cell.Tile.FrameY, cell.Killed));
        }
        return new WaveEffects(edits.ToLookup(e => geometry.GetChunkCoord(e.X, e.Y)), water.ToLookup(e => geometry.GetChunkCoord(e.X, e.Y)));

        ref WaveCell Read(int x, int y)
        {
            int slot = x / ChunkGeometry.DefaultWidth * rows + y / ChunkGeometry.DefaultHeight;
            WaveCell[] cells = inputs[slot];
            if (cells == null)
            {
                cells = LoadSurfaceCaveChunk(geometry.GetChunkCoord(x, y));
                inputs[slot] = cells;
            }
            ref WaveCell cell = ref cells[SurfaceCellIndex(x, y)];
            DecodeSurfaceCaveTile(ref cell, (x, y));
            return ref cell;
        }


        Edge Frame(int x, int y, int depth)
        {
            if (x <= 5 || y <= 5 || x >= Settings.Width - 5 || y >= Settings.Height - 5) return Edge.None;
            ref WaveCell cell = ref Read(x, y);
            ref TileSnapshot tile = ref cell.Tile;
            if (!tile.HasTile)
            {
                if (tile.LiquidAmount > 0 && !tile.CheckingLiquid && water.Count < ActiveLiquidLimit + BufferedLiquidLimit)
                {
                    tile.CheckingLiquid = true;
                    water.Add((x, y, water.Count >= ActiveLiquidLimit, water.Count));
                }
                return Edge.None;
            }
            short previousX = tile.FrameX, previousY = tile.FrameY;
            int material = tile.TileType;
            byte slope = tile.Slope;
            bool half = tile.HalfBlock;
            int up = Neighbor(x, y - 1, Edge.Down, slope is 1 or 2);
            int down = Neighbor(x, y + 1, Edge.Up, slope is 3 or 4);
            int left = Neighbor(x - 1, y, Edge.Right, slope is 2 or 4);
            int right = Neighbor(x + 1, y, Edge.Left, slope is 1 or 3);
            (short fx, short fy, Edge merged) = WaveFrame(up, down, left, right,
                Neighbor(x - 1, y - 1, Edge.None, false), Neighbor(x + 1, y - 1, Edge.None, false),
                Neighbor(x - 1, y + 1, Edge.None, false), Neighbor(x + 1, y + 1, Edge.None, false));
            tile.FrameX = fx;
            tile.FrameY = fy;
            if (!cell.Changed && (previousX != fx || previousY != fy)) { changes.Add((x, y)); cell.Changed = true; }
            if (depth + 1 < FrameDepthLimit && previousX >= 0 && previousY >= 0 && previousX != fx && previousY != fy)
            {
                Frame(x - 1, y, depth + 1);
                Frame(x + 1, y, depth + 1);
                Frame(x, y - 1, depth + 1);
                Frame(x, y + 1, depth + 1);
            }
            return merged;

            int Neighbor(int col, int row, Edge toward, bool blocked)
            {
                TileSnapshot adjacent = Read(col, row).Tile;
                bool hidden = toward switch { Edge.Down => adjacent.Slope is 3 or 4, Edge.Up => adjacent.Slope is 1 or 2,
                    Edge.Right => adjacent.Slope is 1 or 3, Edge.Left => adjacent.Slope is 2 or 4, _ => false };
                int kind = Air;
                bool horizontal = toward is Edge.Left or Edge.Right;
                bool sameMaterial = adjacent.TileType == material || material is 1 or Sand && adjacent.TileType is 1 or Sand;
                bool hiddenHalf = toward == Edge.Down && half || toward == Edge.Up && adjacent.HalfBlock ||
                    horizontal && (half && !adjacent.HalfBlock && !sameMaterial || !half && adjacent.HalfBlock && adjacent.TileType != material);
                if (!blocked && !hidden && !hiddenHalf && adjacent.HasTile)
                {
                    bool joinedSlope = toward == Edge.Down && (slope is 3 or 4 || adjacent.Slope is 1 or 2) ||
                        toward == Edge.Up && (slope is 1 or 2 || adjacent.Slope is 3 or 4);
                    bool joinedHalf = toward == Edge.Down && adjacent.HalfBlock || toward is Edge.Left or Edge.Right && half && adjacent.HalfBlock;
                    if (sameMaterial || joinedSlope || joinedHalf) kind = Same;
                    else if (adjacent.TileType == 0) kind = DirtMerge;
                    else if (material == 0 && (toward == Edge.None || (Frame(col, row, depth) & toward) != 0)) kind = Same;
                }
                return kind;
            }
        }
    }

    internal void ApplyWaveEffects(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        WaveEffects effects = _waveEffects.Value;
        foreach (WaveEdit edit in effects.Tiles[owner])
        {
            int x = edit.X - start, y = ctx.LocalY(edit.Y);
            TileSnapshot tile = ctx.Chunk[x, y];
            if (edit.Killed)
            {
                tile.HasTile = false;
                tile.TileType = 0;
                tile.Slope = tile.TileColor = 0;
                tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
            }
            tile.FrameX = edit.FrameX;
            tile.FrameY = edit.FrameY;
            ctx.Chunk[x, y] = tile;
        }
        foreach ((int column, int row, bool buffered, int order) in effects.Water[owner])
        {
            int x = column - start, y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            tile.CheckingLiquid = true;
            ctx.Chunk[x, y] = tile;
            if (buffered) ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = ctx.GlobalX(x), Y = row, InitialWaveOrder = order });
            else ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = ctx.GlobalX(x), Y = row, InitialWaveOrder = order });
        }
    }
}
