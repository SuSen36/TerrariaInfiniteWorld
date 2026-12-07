using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    // 波形改帧和种草读取同一洞穴前缀。按需展开被查询区块的材料足迹。
    private WaveCell[] LoadSurfaceCaveChunk(ChunkCoord key)
    {
        WaveCell[] cells = new WaveCell[ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight];
        foreach (((int col, int row), TileSnapshot value) in _dunes.Value[key])
        {
            ref WaveCell dune = ref cells[SurfaceCellIndex(col, row)];
            dune.Tile = value;
            dune.Layers = WaveLayer.Dune;
        }
        Stamp(_ocean.Value[key], WaveLayer.SandPatch);
        Stamp(_sandPatches.Value[key], WaveLayer.SandPatch);
        Stamp(_tunnels.Value[key], WaveLayer.Tunnel);
        Stamp(_mountains.Value[key], WaveLayer.Mountain);
        Stamp(_rocksInDirt.Value[key], WaveLayer.Stone);
        Stamp(_dirtInRocks.Value.Footprint[key], WaveLayer.Dirt);
        Stamp(_clay.Value.Footprint[key], WaveLayer.Clay);
        foreach (((int col, int row), SurfaceCut cut) in _surfaceCaves.Value[key])
            cells[SurfaceCellIndex(col, row)].Layers |= cut == SurfaceCut.Runner ? WaveLayer.SurfaceRunner : cut == SurfaceCut.WetTunnel ? WaveLayer.WetTunnel : WaveLayer.SurfaceTunnel;
        void Stamp(IEnumerable<(int X, int Y)> points, WaveLayer layer)
        {
            foreach ((int col, int row) in points) cells[SurfaceCellIndex(col, row)].Layers |= layer;
        }
        return cells;
    }

    private void DecodeSurfaceCaveTile(ref WaveCell cell, (int X, int Y) point)
    {
        (int x, int y) = point;
        if (!cell.Initialized)
        {
            WaveLayer layers = cell.Layers;
            ref TileSnapshot t = ref cell.Tile;
            if ((layers & WaveLayer.Dune) == 0)
            {
                t.HasTile = y >= (int)Surface[x];
                t.TileType = t.HasTile && y >= (int)Math.Ceiling(Rock[x]) ? (ushort)1 : (ushort)0;
                t.FrameX = t.FrameY = -1;
            }
            if ((layers & WaveLayer.SandPatch) != 0) t.TileType = Sand;
            if ((layers & WaveLayer.Tunnel) != 0)
            {
                if (t.TileType != Sand || y >= _worldSurface) t.TileType = 0;
                t.HasTile = true;
                t.LiquidAmount = 0;
                t.LiquidKind = LiquidKind.None;
            }
            if ((layers & WaveLayer.Mountain) != 0 && !t.HasTile) { t.TileType = 0; t.HasTile = true; }
            if ((layers & WaveLayer.Stone) != 0 && (t.TileType == 0 || t.TileType == Sand && y >= _worldSurface)) t.TileType = 1;
            if ((layers & WaveLayer.Dirt) != 0 && (t.TileType == 1 || t.TileType == Sand && y >= _worldSurface)) t.TileType = 0;
            if (Settings.Remix && t.HasTile && y >= _dirtInRocks.Value.RemixStart[x] && t.TileType <= 1) t.TileType = (ushort)(1 - t.TileType);
            if ((layers & WaveLayer.Clay) != 0 && t.TileType <= 1)
            {
                int top = _clay.Value.FirstActive[x];
                t.TileType = y >= top && y < top + ClaySurfaceDepth ? (ushort)0 : (ushort)40;
            }
            if (t.HasTile && t.TileType != Sand)
            {
                int shift = (y & 3) * 2;
                int hit = ((_smallHoles.Value[x]?[y / 4] ?? 0) >> shift) & 3;
                if (hit == 0) hit = ((_dirtLayerCaves.Value[x]?[y / 4] ?? 0) >> shift) & 3;
                if (hit == 0) hit = ((_rockLayerCaves.Value[x]?[y / 4] ?? 0) >> shift) & 3;
                if (hit != 0) t.HasTile = false;
                if (hit >= (int)HoleHit.Water)
                {
                    t.LiquidAmount = byte.MaxValue;
                    t.LiquidKind = hit == (int)HoleHit.Lava ? LiquidKind.Lava : LiquidKind.Water;
                }
            }
            if ((layers & (WaveLayer.SurfaceTunnel | WaveLayer.WetTunnel)) != 0 || (layers & WaveLayer.SurfaceRunner) != 0 && t.TileType != Sand) t.HasTile = false;
            if ((layers & WaveLayer.WetTunnel) != 0)
            {
                t.LiquidAmount = byte.MaxValue;
                if (t.LiquidKind == LiquidKind.None) t.LiquidKind = LiquidKind.Water;
            }
            cell.Initialized = true;
        }
    }

    private static int SurfaceCellIndex(int x, int y) => (x % ChunkGeometry.DefaultWidth) * ChunkGeometry.DefaultHeight + y % ChunkGeometry.DefaultHeight;
}
