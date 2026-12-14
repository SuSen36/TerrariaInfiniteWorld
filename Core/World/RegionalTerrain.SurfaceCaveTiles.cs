using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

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
        Stamp(Tunnels[key], WaveLayer.Tunnel);
        Stamp(Mountains[key], WaveLayer.Mountain);
        Stamp(RocksInDirt.Value[key], WaveLayer.Stone);
        Stamp(DirtInRocks.Value.Footprint[key], WaveLayer.Dirt);
        Stamp(Clay.Value.Footprint[key], WaveLayer.Clay);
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
                t.LiquidType = (ushort)LiquidID.Water;
            }
            if ((layers & WaveLayer.Mountain) != 0 && !t.HasTile) { t.TileType = 0; t.HasTile = true; }
            if ((layers & WaveLayer.Stone) != 0 && (t.TileType == 0 || t.TileType == Sand && y >= _worldSurface)) t.TileType = 1;
            if ((layers & WaveLayer.Dirt) != 0 && (t.TileType == 1 || t.TileType == Sand && y >= _worldSurface)) t.TileType = 0;
            if (Settings.Remix && t.HasTile && y >= DirtInRocks.Value.RemixStart[x] && t.TileType <= 1) t.TileType = (ushort)(1 - t.TileType);
            if ((layers & WaveLayer.Clay) != 0 && t.TileType <= 1)
            {
                int top = Clay.Value.FirstActive[x];
                t.TileType = y >= top && y < top + ClayPass.SurfaceDepth ? (ushort)0 : (ushort)40;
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
                    t.LiquidType = (ushort)(hit == (int)HoleHit.Lava ? LiquidID.Lava : LiquidID.Water);
                }
            }
            if ((layers & (WaveLayer.SurfaceTunnel | WaveLayer.WetTunnel)) != 0 || (layers & WaveLayer.SurfaceRunner) != 0 && t.TileType != Sand) t.HasTile = false;
            if ((layers & WaveLayer.WetTunnel) != 0)
            {
                t.LiquidAmount = byte.MaxValue;
            }
            cell.Initialized = true;
        }
    }

    private static int SurfaceCellIndex(int x, int y) => (x % ChunkGeometry.DefaultWidth) * ChunkGeometry.DefaultHeight + y % ChunkGeometry.DefaultHeight;
}
