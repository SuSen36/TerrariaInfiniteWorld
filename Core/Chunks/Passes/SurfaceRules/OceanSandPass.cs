using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules.SandPatchesPass;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class OceanSandPass : ChunkGenPass
{
    public OceanSandPass()
        : base("Ocean Sand", 1.2f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.Region.Ocean.Owners.TryGetValue(ctx.RegionOwner, out OceanOwner? owner))
        {
            int left = ctx.RegionStartX, top = ctx.ChunkStartY;
            int width = ctx.Geometry.Width;
            TileSnapshot[] tiles = ctx.Chunk.GenerationTiles;
            foreach ((int x, int first, int end) in owner.Columns)
            {
                int index = (first - top) * width + x - left;
                for (int y = first; y < end; y++, index += width) tiles[index].TileType = TileID.Sand;
            }
            ctx.Chunk.Dirty = true;
        }
    }

    internal sealed class OceanLayout : IEnumerable<IGrouping<ChunkCoord, (int X, int Y)>>
    {
        private readonly ChunkGeometry _geometry = new();
        internal readonly List<(int X, int Y)> PyramidCandidates = new();
        internal readonly Dictionary<ChunkCoord, OceanOwner> Owners = new();
        internal IEnumerable<(int X, int Y)> this[ChunkCoord key] => Owners.TryGetValue(key, out OceanOwner? owner) ? owner : Array.Empty<(int, int)>();

        internal void AddColumn(int x, (int Top, int End) run)
        {
            for (int y = run.Top; y < run.End;)
            {
                ChunkCoord key = _geometry.GetChunkCoord(x, y);
                int end = Math.Min(run.End, _geometry.GetChunkStartY(key) + _geometry.Height);
                if (!Owners.TryGetValue(key, out OceanOwner? owner))
                {
                    owner = new OceanOwner(key);
                    Owners.Add(key, owner);
                }
                owner.Columns.Add((x, y, end));
                y = end;
            }
        }

        public IEnumerator<IGrouping<ChunkCoord, (int X, int Y)>> GetEnumerator() => Owners.Values.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal sealed class OceanOwner(ChunkCoord key) : IGrouping<ChunkCoord, (int X, int Y)>
    {
        public ChunkCoord Key { get; } = key;
        internal readonly List<(int X, int Top, int End)> Columns = new();

        public IEnumerator<(int X, int Y)> GetEnumerator()
        {
            foreach ((int x, int top, int end) in Columns)
                for (int y = top; y < end; y++) yield return (x, y);
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal static OceanLayout BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        SandPatchRandom random = new(seed);
        OceanLayout sand = new();
        Dictionary<int, (int Top, int Bottom)> duneRows = region.Dunes.SandRows;
        for (int i = 0; i < 3; i++)
        {
            int center;
            do { center = random.Next(settings.Width); }
            while (center > settings.Width * 0.4 && center < settings.Width * 0.6);
            // 中间一轮的沙带由 SandPatches 处理，仍须推进同一随机流。
            random.Next(35, 90);
            if (i == 1) random.Next(20, 40);
            random.Next(3); random.Next(35, 90); random.Next(3);
            if (i == 1) continue;
            int start = i == 0 ? 0 : settings.RightBeach;
            int end = i == 0 ? settings.LeftBeach : settings.Width;
            int depth = random.Next(50, 100);
            for (int x = start; x < end; x++)
            {
                if (random.Next(2) == 0) depth = Math.Clamp(depth + random.Next(-1, 2), 50, 200);
                int top = (int)region.Surface[x];
                if (duneRows.TryGetValue(x, out (int Top, int Bottom) rows)) top = Math.Min(top, rows.Top);
                if (x == (start + end) / 2 && random.Next(6) == 0) sand.PyramidCandidates.Add((x, top));
                int thickness = Math.Min(depth, Math.Min(x - start, end - x)) + random.Next(5);
                int jointDistance = i == 0 ? x : settings.Width - 1 - x;
                int jointWidth = Math.Min(RegionalTerrain.OceanJoinWidth, (end - start) / 2);
                bool joinsOcean = settings.ColumnMode == TerrainColumnMode.Continuous && jointDistance < jointWidth;
                int sandEnd = top + thickness;
                if (joinsOcean)
                {
                    // 区域外缘是同一片海的海底。陆侧仍保留沙层原有的收尖和随机消耗。
                    int sharedWidth = jointWidth / 3;
                    double t = (double)Math.Max(0, jointDistance - sharedWidth) / (jointWidth - sharedWidth);
                    double nativeWeight = t * t * (3.0 - 2.0 * t);
                    double baseY = region.SampleOceanBed(x).Base;
                    sandEnd = Math.Clamp((int)Math.Ceiling(baseY + (sandEnd - baseY) * nativeWeight), top, settings.Height);
                }
                if (x >= start + 5 && x <= end - 5)
                {
                    // 内侧两次抽样必定命中。维持母本随机推进，只登记这一列的范围。
                    random.Advance(2 * thickness);
                    sand.AddColumn(x, (top, sandEnd));
                }
                else
                {
                    int run = top;
                    for (int y = top; y < top + thickness; y++)
                    {
                        if (x > start + random.Next(5) && x < end - random.Next(5)) continue;
                        if (!joinsOcean) sand.AddColumn(x, (run, y));
                        run = y + 1;
                    }
                    sand.AddColumn(x, (joinsOcean ? top : run, sandEnd));
                }
            }
        }
        return sand;
    }
}
