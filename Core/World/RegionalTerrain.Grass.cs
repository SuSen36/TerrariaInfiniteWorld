using System;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly Lazy<GrassPass.GrassPlan> _grass;
    internal GrassPass.GrassPlan Grass => _grass.Value;
    internal (int Low, int High) GrassSurfaceBounds => (_surfaceLow, _surfaceHigh);

    internal void CollectGrassDirt(IGrouping<ChunkCoord, (int X, int Y)> points, HashSet<(int X, int Y)> dirt)
    {
        WaveCell[] cells = LoadSurfaceCaveChunk(points.Key);
        if (Settings.DontStarve)
        {
            foreach (WaveEdit edit in _waveEffects.Value.Tiles[points.Key])
            {
                if (edit.Killed) cells[SurfaceCellIndex(edit.X, edit.Y)].Killed = true;
            }
        }
        foreach ((int x, int y) in points)
        {
            ref WaveCell cell = ref cells[SurfaceCellIndex(x, y)];
            if (cell.Killed || Snow.WritesMaterial(x, y)) continue;
            DecodeSurfaceCaveTile(ref cell, (x, y));
            if (cell.Tile.HasTile && cell.Tile.TileType == TileID.Dirt) dirt.Add((x, y));
        }
    }
}
