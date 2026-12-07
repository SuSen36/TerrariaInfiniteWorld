using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed class SurfaceTileReader(RegionalTerrain region, HashSet<(int X, int Y)>? liveTunnels = null, bool includeMountains = false)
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
            byte flags = _current[(x - _left) * ChunkGeometry.DefaultHeight + y - _top];
            // Tunnels 仍在写当前轨迹，同一格的下一次读取必须看到刚发生的写入。
            bool touched = (flags & Tunnel) != 0 || liveTunnels?.Contains((x, y)) == true;
            bool active = touched || ((flags & Dune) == 0 ? y >= (int)region.Surface[x] : (flags & ActiveDune) != 0);
            bool mountainFill = !active && (flags & Mountain) != 0;
            return (active || mountainFill, (flags & SandMaterial) != 0 && (!touched || y < region._worldSurface) && !mountainFill);
        }

        private byte[] LoadOwner(ChunkCoord owner)
        {
            byte[] cells = new byte[ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight];
            int Index(int x, int y) => (x - _left) * ChunkGeometry.DefaultHeight + y - _top;
            foreach (((int x, int y), TileSnapshot tile) in region._dunes.Value[owner])
                cells[Index(x, y)] = (byte)(Dune | (tile.HasTile ? ActiveDune : 0) | (tile.TileType == Sand ? SandMaterial : 0));
            foreach ((int x, int y) in region._ocean.Value[owner]) cells[Index(x, y)] |= SandMaterial;
            foreach ((int x, int y) in region._sandPatches.Value[owner]) cells[Index(x, y)] |= SandMaterial;
            if (liveTunnels == null)
                foreach ((int x, int y) in region._tunnels.Value[owner]) cells[Index(x, y)] |= Tunnel;
            if (includeMountains)
                foreach ((int x, int y) in region._mountains.Value[owner]) cells[Index(x, y)] |= Mountain;
            return cells;
        }
    }
}
