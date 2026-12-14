using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;
using static TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules.OceanSandPass;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed class SurfaceTileReader(RegionalTerrain region, HashSet<(int X, int Y)>? liveTunnels = null, bool includeMountains = false)
    {
        private const byte Dune = 1, ActiveDune = 2, SandMaterial = 4, Tunnel = 8, Mountain = 16;
        private readonly ChunkGeometry _geometry = new();
        private readonly Dictionary<ChunkCoord, byte[]> _owners = new();
        private byte[]? _current;
        private int _left, _top;

        internal (bool Active, bool Sand) Read(int x, int y)
        {
            if (_current == null || (uint)(x - _left) >= ChunkGeometry.DefaultWidth || (uint)(y - _top) >= ChunkGeometry.DefaultHeight)
            {
                ChunkCoord owner = _geometry.GetChunkCoord(x, y);
                _left = checked((int)_geometry.GetChunkStartX(owner));
                _top = _geometry.GetChunkStartY(owner);
                if (!_owners.TryGetValue(owner, out _current))
                {
                    _current = LoadOwner(owner);
                    _owners.Add(owner, _current);
                }
            }
            byte flags = _current.Length == 0 ? (byte)0 : _current[(x - _left) * ChunkGeometry.DefaultHeight + y - _top];
            // Tunnels 仍在写当前轨迹，同一格的下一次读取必须看到刚发生的写入。
            bool touched = (flags & Tunnel) != 0 || liveTunnels?.Contains((x, y)) == true;
            bool active = touched || ((flags & Dune) == 0 ? y >= (int)region.Surface[x] : (flags & ActiveDune) != 0);
            bool mountainFill = !active && (flags & Mountain) != 0;
            return (active || mountainFill, (flags & SandMaterial) != 0 && (!touched || y < region._worldSurface) && !mountainFill);
        }

        private byte[] LoadOwner(ChunkCoord owner)
        {
            IReadOnlyList<KeyValuePair<(int X, int Y), TileSnapshot>> dunes = region._dunes.Value[owner];
            region._ocean.Value.Owners.TryGetValue(owner, out OceanOwner? ocean);
            IReadOnlyList<(int X, int Y)> patches = region._sandPatches.Value[owner];
            ILookup<ChunkCoord, (int X, int Y)>? tunnels = liveTunnels == null ? region.Tunnels : null;
            ILookup<ChunkCoord, (int X, int Y)>? mountains = includeMountains ? region.Mountains : null;
            byte[] cells = Array.Empty<byte>();
            if (dunes.Count > 0 || ocean != null || patches.Count > 0 || tunnels?.Contains(owner) == true || mountains?.Contains(owner) == true)
            {
                cells = new byte[ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight];
                foreach (((int x, int y), TileSnapshot tile) in dunes)
                    cells[Index(x, y)] = (byte)(Dune | (tile.HasTile ? ActiveDune : 0) | (tile.TileType == Sand ? SandMaterial : 0));
                if (ocean != null)
                    foreach ((int x, int top, int end) in ocean.Columns)
                    {
                        int first = Index(x, top), stop = first + end - top;
                        for (int i = first; i < stop; i++) cells[i] |= SandMaterial;
                    }
                foreach ((int x, int y) in patches) cells[Index(x, y)] |= SandMaterial;
                if (tunnels != null)
                    foreach ((int x, int y) in tunnels[owner]) cells[Index(x, y)] |= Tunnel;
                if (mountains != null)
                    foreach ((int x, int y) in mountains[owner]) cells[Index(x, y)] |= Mountain;
            }
            int Index(int x, int y) => (x - _left) * ChunkGeometry.DefaultHeight + y - _top;
            return cells;
        }
    }
}
