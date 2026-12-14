using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>地下沙团按区域选点，按块展开轨迹。</summary>
public sealed class SandPatchesPass : ChunkGenPass
{
    public SandPatchesPass()
        : base("Sand Patches", 0.8f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int start = ctx.RegionStartX;
        foreach ((int column, int row) in ctx.Region.SandPatches[ctx.RegionOwner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            // addTile=false 也会修改空气格的底层类型。
            tile.TileType = TileID.Sand;
            ctx.Chunk[x, y] = tile;
        }
    }

    internal static SandPatchPlan BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        (int surface, int rock) = region.WorldLayers;
        SandPatchRandom random = new(seed);
        SandPatchPlan plan = new(random, settings.Width);
        RegionalTileRunner runner = new(settings, random, sand: plan);
        int count = (int)(settings.Width * 0.013);
        if (settings.Remix) count /= 4;
        for (int patch = 0; patch < count; patch++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next(surface, rock);
            if (settings.Remix) y = random.Next(rock - 100, settings.Height - 350);
            while (x > settings.Width * 0.46 && x < settings.Width * 0.54 && y < surface + 150)
            {
                x = random.Next(settings.Width);
                y = random.Next(surface, rock);
            }
            double strength = random.Next(15, 70);
            int steps = random.Next(20, 130);
            runner.Run((x, y), (strength, steps, 0, 0));
        }
        return plan;
    }

    // 有种子 Random 的减法序列：拿到连续 55 个结果后，后续结果由间距 55 和 34 的两项唯一确定。
    // 布局阶段整批推进半径抽样，不访问格子；展开时从该步起点恢复同一序列。
    internal sealed class SandPatchRandom : Random
    {
        private const int Period = 55, Lag = 34;
        private int[] _words = new int[Period];
        private int _index;

        internal SandPatchRandom(int seed) : base(0)
        {
            Random source = new(seed);
            for (int i = 0; i < Period; i++) _words[i] = source.Next();
        }

        internal SandPatchRandom Copy()
        {
            SandPatchRandom copy = (SandPatchRandom)MemberwiseClone();
            copy._words = (int[])_words.Clone();
            return copy;
        }

        internal void Advance(int count)
        {
            _index += count;
            while (_index >= Period)
            {
                for (int i = 0; i < Lag; i++)
                {
                    int value = _words[i] - _words[i + Period - Lag];
                    _words[i] = value + ((value >> 31) & int.MaxValue);
                }
                for (int i = Lag; i < Period; i++)
                {
                    int value = _words[i] - _words[i - Lag];
                    _words[i] = value + ((value >> 31) & int.MaxValue);
                }
                _index -= Period;
            }
        }

        public override int Next(int maxValue) => Next(0, maxValue);

        public override int Next(int minValue, int maxValue)
        {
            int value = _words[_index];
            Advance(1);
            return minValue + (int)(value * (1.0 / int.MaxValue) * (maxValue - minValue));
        }
    }

    internal sealed class SandPatchPlan(SandPatchRandom random, int width)
    {
        private sealed record Step(int Left, int Top, int Right, int Bottom, double X, double Y, double Radius, SandPatchRandom Start)
        {
            // 落沙只读取每列的首末命中行。半径流仍按列推进，两端找到命中即停止判格。
            internal void IncludeLimits((int Top, int Bottom)[] rows)
            {
                SandPatchRandom cursor = Start.Copy();
                int height = Bottom - Top;
                Span<int> noise = height <= 256 ? stackalloc int[height] : new int[height];
                for (int x = Left; x < Right; x++)
                {
                    ref (int Top, int Bottom) range = ref rows[x];
                    if (Top >= range.Top && Bottom - 1 <= range.Bottom) { cursor.Advance(height); continue; }
                    for (int i = 0; i < noise.Length; i++) noise[i] = cursor.Next(-10, 11);
                    double dx = Math.Abs(x - X);
                    for (int y = Top; y < Bottom && y < range.Top; y++)
                        if (dx + Math.Abs(y - Y) < Radius * (1.0 + noise[y - Top] * 0.015)) { range.Top = y; break; }
                    for (int y = Bottom - 1; y >= Top && y > range.Bottom; y--)
                        if (dx + Math.Abs(y - Y) < Radius * (1.0 + noise[y - Top] * 0.015)) { range.Bottom = y; break; }
                }
            }
        }
        private readonly Dictionary<ChunkCoord, List<Step>> _steps = new();
        private readonly Dictionary<ChunkCoord, Lazy<List<(int X, int Y)>>> _owners = new();

        private readonly List<Step> _ordered = new();
        private (int Top, int Bottom)[]? _rows;

        internal IEnumerable<(int X, int Y)> InRange((int Left, int Top, int Right, int Bottom) box)
        {
            foreach ((ChunkCoord owner, Lazy<List<(int X, int Y)>> values) in _owners)
            {
                if (owner.X * ChunkGeometry.DefaultWidth >= box.Right || (owner.X + 1) * ChunkGeometry.DefaultWidth <= box.Left ||
                    owner.Y * ChunkGeometry.DefaultHeight >= box.Bottom || (owner.Y + 1) * ChunkGeometry.DefaultHeight <= box.Top) continue;
                foreach ((int x, int y) in values.Value)
                    if (x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom) yield return (x, y);
            }
        }

        internal void IncludeColumnLimits((int Top, int Bottom)[] destination)
        {
            if (_rows == null)
            {
                (int Top, int Bottom)[] rows = new (int, int)[width];
                Array.Fill(rows, (int.MaxValue, -1));
                foreach (Step step in _ordered) step.IncludeLimits(rows);
                _rows = rows;
            }
            for (int x = 0; x < width; x++)
                destination[x] = (Math.Min(destination[x].Top, _rows[x].Top), Math.Max(destination[x].Bottom, _rows[x].Bottom));
        }

        internal IReadOnlyList<(int X, int Y)> this[ChunkCoord owner] =>
            _owners.TryGetValue(owner, out Lazy<List<(int X, int Y)>>? result) ? result.Value : Array.Empty<(int, int)>();

        internal void Record((int Left, int Top, int Right, int Bottom) bounds, (double X, double Y, double Strength) brush)
        {
            if (bounds.Right > bounds.Left && bounds.Bottom > bounds.Top)
            {
                Step step = new(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, brush.X, brush.Y, brush.Strength * 0.5, random.Copy());
                _ordered.Add(step);
                random.Advance((bounds.Right - bounds.Left) * (bounds.Bottom - bounds.Top));
                for (int x = bounds.Left / ChunkGeometry.DefaultWidth; x <= (bounds.Right - 1) / ChunkGeometry.DefaultWidth; x++)
                for (int y = bounds.Top / ChunkGeometry.DefaultHeight; y <= (bounds.Bottom - 1) / ChunkGeometry.DefaultHeight; y++)
                {
                    ChunkCoord owner = new(x, y);
                    if (!_steps.TryGetValue(owner, out List<Step>? steps))
                    {
                        _steps.Add(owner, steps = new List<Step>());
                        _owners.Add(owner, new(() => Materialize(owner, steps)));
                    }
                    steps.Add(step);
                }
            }
        }

        private static List<(int X, int Y)> Materialize(ChunkCoord owner, List<Step> steps)
        {
            const int width = ChunkGeometry.DefaultWidth, height = ChunkGeometry.DefaultHeight;
            int left = checked((int)owner.X * width), top = owner.Y * height;
            bool[] seen = new bool[width * height];
            List<(int X, int Y)> result = new();
            foreach (Step step in steps)
            {
                int firstY = Math.Max(top, step.Top), endY = Math.Min(top + height, step.Bottom);
                int previous = 0;
                SandPatchRandom cursor = step.Start.Copy();
                for (int x = Math.Max(left, step.Left); x < Math.Min(left + width, step.Right); x++)
                {
                    int offset = (x - step.Left) * (step.Bottom - step.Top) + firstY - step.Top;
                    cursor.Advance(offset - previous);
                    previous = offset + endY - firstY;
                    double dx = Math.Abs(x - step.X);
                    for (int y = firstY; y < endY; y++)
                    {
                        double limit = step.Radius * (1.0 + cursor.Next(-10, 11) * 0.015);
                        int index = (x - left) * height + y - top;
                        if (seen[index] || dx + Math.Abs(y - step.Y) >= limit) continue;
                        seen[index] = true;
                        result.Add((x, y));
                    }
                }
            }
            return result;
        }
    }
}
