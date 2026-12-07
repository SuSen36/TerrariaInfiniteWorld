using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const double GrassSeedDensity = 0.002;
    private readonly Lazy<ILookup<ChunkCoord, (int X, int Y)>> _grass;

    private ILookup<ChunkCoord, (int X, int Y)> BuildGrass()
    {
        ChunkGeometry geometry = new();
        Random random = new(_regionSeed);
        double attempts = (double)Settings.Width * Settings.Height * GrassSeedDensity;
        List<(int X, int Y)> candidates = new();
        HashSet<(int X, int Y)> neighbors = new();
        for (int i = 0; i < attempts; i++)
        {
            for (int band = 0; band < 2; band++)
            {
                int x = random.Next(1, Settings.Width - 1);
                int y = band == 0 ? random.Next(_surfaceLow, _surfaceHigh) : random.Next(0, _surfaceLow);
                if (y >= Settings.Height) y = Settings.Height - 2;
                // 顶行没有上方泥土，底行没有下方泥土。
                if (y <= 0 || y >= Settings.Height - 1) continue;
                candidates.Add((x, y));
                neighbors.Add((x - 1, y));
                neighbors.Add((x + 1, y));
                neighbors.Add((x, y - 1));
                neighbors.Add((x, y + 1));
            }
        }

        HashSet<(int X, int Y)> dirt = new();
        foreach (IGrouping<ChunkCoord, (int X, int Y)> owner in neighbors.GroupBy(p => geometry.GetChunkCoord(p.X, p.Y)))
        {
            WaveCell[] cells = LoadSurfaceCaveChunk(owner.Key);
            if (Settings.DontStarve)
            {
                foreach (WaveEdit edit in _waveEffects.Value.Tiles[owner.Key])
                    if (edit.Killed) cells[SurfaceCellIndex(edit.X, edit.Y)].Killed = true;
            }
            foreach ((int x, int y) in owner)
            {
                ref WaveCell cell = ref cells[SurfaceCellIndex(x, y)];
                if (cell.Killed || Snow.WritesMaterial(x, y)) continue;
                DecodeSurfaceCaveTile(ref cell, (x, y));
                if (cell.Tile.HasTile && cell.Tile.TileType == 0) dirt.Add((x, y));
            }
        }
        HashSet<(int X, int Y)> grass = new();
        foreach ((int x, int y) in candidates)
        {
            if (!dirt.Contains((x - 1, y)) || !dirt.Contains((x + 1, y)) ||
                !dirt.Contains((x, y - 1)) || !dirt.Contains((x, y + 1))) continue;
            // 中心可为空或非泥土。成功后，它不再能为后续候选提供泥土邻格。
            grass.Add((x, y));
            dirt.Remove((x, y));
        }
        return grass.ToLookup(p => geometry.GetChunkCoord(p.X, p.Y));
    }

    internal void ApplyGrass(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        foreach ((int column, int row) in _grass.Value[owner])
        {
            int x = column - start, y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            tile.HasTile = true;
            tile.TileType = 2;
            ctx.Chunk[x, y] = tile;
        }
    }
}
