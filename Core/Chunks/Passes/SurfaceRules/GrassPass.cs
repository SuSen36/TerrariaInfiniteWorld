using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域顺序选点，按块回放会相互影响的种草尝试。</summary>
public sealed class GrassPass : ChunkGenPass
{
    private const double GrassSeedDensity = 0.002;

    public GrassPass(bool regional = false)
        : base("Grass", 0.8f,
            category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int start = ctx.RegionStartX;
        foreach ((int column, int row) in ctx.Region.Grass[ctx.RegionOwner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            tile.HasTile = true;
            tile.TileType = TileID.Grass;
            ctx.Chunk[x, y] = tile;
        }
    }

    internal static GrassPlan BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        (int surfaceLow, int surfaceHigh) = region.GrassSurfaceBounds;
        Random random = new(seed);
        double attempts = (double)settings.Width * settings.Height * GrassSeedDensity;
        Dictionary<(int X, int Y), int> candidates = new();
        for (int i = 0; i < attempts; i++)
        {
            for (int band = 0; band < 2; band++)
            {
                int x = random.Next(1, settings.Width - 1);
                int y = band == 0 ? random.Next(surfaceLow, surfaceHigh) : random.Next(0, surfaceLow);
                y = y >= settings.Height ? settings.Height - 2 : y;
                if (y <= 0 || y >= settings.Height - 1) continue;
                // 泥土邻格只减不增。同一点后续尝试即使成功，也不会增加草点。
                candidates.TryAdd((x, y), candidates.Count);
            }
        }
        return new GrassPlan(region, candidates);
    }

    internal sealed class GrassPlan : ILookup<ChunkCoord, (int X, int Y)>
    {
        private static readonly (int X, int Y)[] NeighborOffsets = [(-1, 0), (1, 0), (0, -1), (0, 1)];

        private readonly record struct Seed(int Attempt, (int X, int Y) Point);

        private readonly ChunkGeometry _geometry = new();
        private readonly RegionalTerrain _region;
        private readonly Dictionary<(int X, int Y), int> _candidates;
        private readonly Dictionary<ChunkCoord, Lazy<List<Seed>>> _owners = new();
        private readonly Lazy<ILookup<ChunkCoord, (int X, int Y)>> _footprint;

        internal GrassPlan(RegionalTerrain region, Dictionary<(int X, int Y), int> candidates)
        {
            _region = region;
            _candidates = candidates;
            foreach (IGrouping<ChunkCoord, (int X, int Y)> owner in candidates.Keys.GroupBy(p => _geometry.GetChunkCoord(p.X, p.Y)))
            {
                _owners.Add(owner.Key, new(() => Materialize(owner)));
            }
            // 枚举足迹时恢复全区域首次落草的顺序，供后续 Pass 读取。
            _footprint = new(() => _owners.Values.SelectMany(owner => owner.Value)
                .OrderBy(seed => seed.Attempt)
                .ToLookup(seed => _geometry.GetChunkCoord(seed.Point.X, seed.Point.Y), seed => seed.Point));
        }

        public IEnumerable<(int X, int Y)> this[ChunkCoord owner] =>
            _owners.TryGetValue(owner, out Lazy<List<Seed>>? result)
                ? result.Value.Select(seed => seed.Point)
                : Array.Empty<(int, int)>();

        public int Count => _footprint.Value.Count;
        public bool Contains(ChunkCoord owner) => _owners.TryGetValue(owner, out Lazy<List<Seed>>? result) && result.Value.Count > 0;
        public IEnumerator<IGrouping<ChunkCoord, (int X, int Y)>> GetEnumerator() => _footprint.Value.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private List<Seed> Materialize(IGrouping<ChunkCoord, (int X, int Y)> owner)
        {
            Stack<(int X, int Y)> pending = new(owner);
            HashSet<(int X, int Y)> visited = new();
            HashSet<(int X, int Y)> neighbors = new();
            List<Seed> attempts = new();
            // 相邻候选可能跨块传递影响。闭包内的尝试按原顺序回放，闭包外不会改变其四邻。
            while (pending.TryPop(out (int X, int Y) point))
            {
                if (!visited.Add(point)) continue;
                attempts.Add(new Seed(_candidates[point], point));
                foreach ((int dx, int dy) in NeighborOffsets)
                {
                    (int X, int Y) neighbor = (point.X + dx, point.Y + dy);
                    neighbors.Add(neighbor);
                    if (_candidates.ContainsKey(neighbor) && !visited.Contains(neighbor)) pending.Push(neighbor);
                }
            }

            HashSet<(int X, int Y)> dirt = new();
            foreach (IGrouping<ChunkCoord, (int X, int Y)> points in neighbors.GroupBy(p => _geometry.GetChunkCoord(p.X, p.Y)))
                _region.CollectGrassDirt(points, dirt);

            attempts.Sort(static (left, right) => left.Attempt.CompareTo(right.Attempt));
            List<Seed> result = new();
            foreach (Seed seed in attempts)
            {
                (int x, int y) = seed.Point;
                if (!dirt.Contains((x - 1, y)) || !dirt.Contains((x + 1, y)) ||
                    !dirt.Contains((x, y - 1)) || !dirt.Contains((x, y + 1))) continue;
                // 中心可为空或非泥土，成功后不再能为后续尝试提供泥土邻格。
                dirt.Remove(seed.Point);
                if (_geometry.GetChunkCoord(x, y) == owner.Key) result.Add(seed);
            }
            return result;
        }
    }
}
