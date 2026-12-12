using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;
using DuneEdit = System.Collections.Generic.KeyValuePair<(int X, int Y), TerrariaInfiniteWorld.Core.Chunks.TileSnapshot>;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const ushort Sand = 53;
    private const int OceanJoinWidth = 128;
    private const int OceanBedPeriod = 93;
    private const int OceanSandPeriod = 37;
    private const int OceanBedNoiseSalt = 0x4F434E;
    private readonly CoordinateNoise _oceanBedNoise;
    private const int OceanJoinBed = 17;
    private const double OceanJoinDepthFraction = 0.40;
    private readonly List<Rectangle> _duneStructures = new();
    internal IReadOnlyList<Rectangle> DuneStructures => _duneStructures;
    private readonly Lazy<DuneLayout> _dunes;
    private readonly Lazy<OceanLayout> _ocean;

    internal void ApplyDunes(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord key = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        foreach (KeyValuePair<(int X, int Y), TileSnapshot> change in _dunes.Value[key])
        {
            int x = change.Key.X - start;
            int y = change.Key.Y - ctx.ChunkStartY;
            ctx.Chunk[x, y] = change.Value;
        }
    }

    internal void ApplyOceanSand(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord key = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        if (_ocean.Value.Owners.TryGetValue(key, out OceanOwner? owner))
        {
            foreach ((int column, int top, int end) in owner.Columns)
            {
                int x = column - start;
                for (int y = top - ctx.ChunkStartY; y < end - ctx.ChunkStartY; y++)
                {
                    TileSnapshot tile = ctx.Chunk[x, y];
                    tile.TileType = Sand;
                    ctx.Chunk[x, y] = tile;
                }
            }
        }
    }

    private const int ClearDepth = 10;
    private readonly record struct DuneStroke(int X, int Top, int Bottom);

    private sealed class DuneOwner(ChunkCoord key) : List<DuneEdit>, IGrouping<ChunkCoord, DuneEdit>
    {
        public ChunkCoord Key { get; } = key;
    }

    private sealed class DuneLayout(RegionalTerrain region) : IEnumerable<IGrouping<ChunkCoord, DuneEdit>>
    {
        private readonly ChunkGeometry _geometry = new();
        private readonly Dictionary<ChunkCoord, List<DuneStroke>> _strokes = new();
        private readonly Dictionary<ChunkCoord, Lazy<DuneOwner>> _owners = new();
        internal readonly Dictionary<int, (int Top, int Bottom)> SandRows = new();
        internal IReadOnlyList<DuneEdit> this[ChunkCoord key] => _owners.TryGetValue(key, out Lazy<DuneOwner>? owner) ? owner.Value : Array.Empty<DuneEdit>();

        internal void Add(DuneStroke stroke)
        {
            int x = stroke.X;
            if (stroke.Top < stroke.Bottom)
            {
                (int Top, int Bottom) rows = (stroke.Top, stroke.Bottom - 1);
                if (SandRows.TryGetValue(x, out (int Top, int Bottom) previous))
                    rows = (Math.Min(previous.Top, rows.Top), Math.Max(previous.Bottom, rows.Bottom));
                SandRows[x] = rows;
            }
            ChunkCoord first = _geometry.GetChunkCoord(x - 1, stroke.Top - ClearDepth - 1);
            ChunkCoord last = _geometry.GetChunkCoord(x + 1, Math.Max(stroke.Top, stroke.Bottom));
            for (long column = first.X; column <= last.X; column++)
            for (int row = first.Y; row <= last.Y; row++)
            {
                ChunkCoord key = new(column, row);
                if (!_strokes.TryGetValue(key, out List<DuneStroke>? strokes))
                {
                    _strokes.Add(key, strokes = new());
                    _owners.Add(key, new(() => Materialize(key)));
                }
                strokes.Add(stroke);
            }
        }

        public IEnumerator<IGrouping<ChunkCoord, DuneEdit>> GetEnumerator()
        {
            foreach (Lazy<DuneOwner> owner in _owners.Values)
                if (owner.Value.Count > 0) yield return owner.Value;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private DuneOwner Materialize(ChunkCoord key)
        {
            int left = checked((int)_geometry.GetChunkStartX(key)), top = _geometry.GetChunkStartY(key);
            int right = left + _geometry.Width, bottom = top + _geometry.Height;
            // Smooth 只读取四邻 active。边界外一格只需保留直接笔刷写入，不产生本 owner 的输出。
            int stride = _geometry.Height + 2;
            TileSnapshot[] cells = new TileSnapshot[(_geometry.Width + 2) * stride];
            bool[] written = new bool[cells.Length];
            List<int> indices = new();
            foreach (DuneStroke stroke in _strokes[key])
            {
                int x = stroke.X;
                for (int y = Math.Max(top - 1, stroke.Top - ClearDepth); y < Math.Min(bottom + 1, stroke.Top); y++)
                {
                    TileSnapshot tile = Read(x, y);
                    if (tile.HasTile && tile.TileType != Sand) Write((x, y), default);
                }
                for (int y = Math.Max(top - 1, stroke.Top); y < Math.Min(bottom + 1, stroke.Bottom); y++)
                {
                    Write((x, y), new TileSnapshot { HasTile = true, TileType = Sand });
                    Smooth(x + 1, y); Smooth(x - 1, y); Smooth(x, y + 1); Smooth(x, y - 1); Smooth(x, y);
                }
            }
            DuneOwner result = new(key);
            foreach (int index in indices) result.Add(new((left - 1 + index / stride, top - 1 + index % stride), cells[index]));
            return result;

            TileSnapshot Read(int x, int y)
            {
                int index = (x - left + 1) * stride + y - top + 1;
                TileSnapshot tile = cells[index];
                if (!written[index])
                {
                    tile.FrameX = tile.FrameY = -1;
                    tile.HasTile = y >= (int)region.Surface[x];
                    tile.TileType = (ushort)(tile.HasTile && y >= region.Rock[x] ? 1 : 0);
                }
                return tile;
            }

            void Write((int X, int Y) position, TileSnapshot tile)
            {
                (int x, int y) = position;
                int index = (x - left + 1) * stride + y - top + 1;
                if (!written[index] && x >= left && x < right && y >= top && y < bottom) indices.Add(index);
                written[index] = true;
                cells[index] = tile;
            }

            void Smooth(int x, int y)
            {
                if (x >= left && x < right && y >= top && y < bottom)
                {
                    TileSnapshot tile = Read(x, y);
                    if (tile.HasTile)
                    {
                        int mask = (Read(x, y - 1).HasTile ? 8 : 0) | (Read(x, y + 1).HasTile ? 4 : 0)
                            | (Read(x - 1, y).HasTile ? 2 : 0) | (Read(x + 1, y).HasTile ? 1 : 0);
                        byte slope = mask switch { 10 => 3, 9 => 4, 6 => 1, 5 => 2, _ => 0 };
                        if (slope != tile.Slope || tile.HalfBlock != (mask == 4))
                        {
                            tile.Slope = slope;
                            tile.HalfBlock = mask == 4;
                            Write((x, y), tile);
                        }
                    }
                }
            }
        }
    }

    private DuneLayout BuildDunes()
    {
        DuneLayout layout = new(this);
        List<DuneStroke>?[] history = new List<DuneStroke>?[Settings.Width];
        Random random = new(_regionSeed);
        int count = random.Next(Settings.MinDunes, Settings.MaxDunes + 1);
        int jungleGap = (int)(600.0 * ((double)Settings.Width / 4200.0));
        for (int i = 0; i < count; i++)
        {
            int origin, originY;
            int tries = 0;
            do
            {
                origin = random.Next(500, Settings.Width - 500);
                originY = random.Next(Settings.Height);
                tries++;
            } while ((tries < Settings.Width && Math.Abs(origin - Settings.Jungle) < jungleGap)
                || Math.Abs(origin - Settings.Width / 2) < 300
                || (tries < Settings.Width * 2 && origin > Settings.SnowLeft - 300 && origin < Settings.SnowRight + 300));
            int leftHeight = (int)(random.Next(60, 100) * Settings.DuneHeight);
            int rightHeight = (int)(random.Next(60, 100) * Settings.DuneHeight);
            int leftWidth = random.Next(Settings.MinDuneWidth, Settings.MaxDuneWidth + 1);
            int rightWidth = random.Next(Settings.MinDuneWidth, Settings.MaxDuneWidth + 1);
            // 两侧先读取同一前态，再依次放置；下一个候选则能读到本次修改。
            int left = origin - leftWidth / 2 + 30 - leftWidth / 2;
            int right = origin + rightWidth / 2 - 30 - rightWidth / 2;
            int[] leftSurface = ReadSurface(left, leftWidth);
            bool leftWind = random.Next(2) != 0;
            int[] rightSurface = ReadSurface(right, rightWidth);
            bool rightWind = random.Next(2) != 0;
            PlaceSingle(left, leftSurface, leftWind);
            _duneStructures.Add(new Rectangle(left, originY - leftHeight / 2, leftWidth, leftHeight));
            PlaceSingle(right, rightSurface, rightWind);
            _duneStructures.Add(new Rectangle(right, originY - rightHeight / 2, rightWidth, rightHeight));
            if (random.NextDouble() <= (Settings.Drunk ? 1.0 : Settings.PyramidChance))
            {
                int candidate = random.Next(origin - 200, origin + 200);
                int top = FirstActive(candidate, 0, Settings.Height);
                if (top < Settings.Height) _dunePyramidCandidates.Add((candidate, top + 20));
            }
        }
        return layout;

        int[] ReadSurface(int left, int width)
        {
            int[] heights = new int[width + 40];
            for (int i = 0; i < heights.Length; i++)
            {
                int x = left - 20 + i;
                heights[i] = FirstActive(x, 50, 50 + Settings.Height / 2);
            }
            return heights;
        }

        int FirstActive(int x, int start, int limit)
        {
            int original = Math.Max(start, (int)Surface[x]);
            int sand = limit;
            if (history[x] is List<DuneStroke> strokes)
            {
                // 沙一旦写入就不会被清除；原地形只会失去各笔刷顶部十格的覆盖区间。
                foreach (DuneStroke stroke in strokes)
                    if (stroke.Bottom > Math.Max(start, stroke.Top)) sand = Math.Min(sand, Math.Max(start, stroke.Top));
                int previous;
                do
                {
                    previous = original;
                    foreach (DuneStroke stroke in strokes)
                        if (original >= stroke.Top - ClearDepth && original < stroke.Top) original = stroke.Top;
                } while (original < sand && original != previous);
            }
            return Math.Min(original, sand);
        }

        void PlaceSingle(int left, int[] heights, bool rightWind)
        {
            int width = heights.Length - 40;
            int hills = random.Next(3) + 8;
            for (int i = 0; i < hills - 1; i++)
            {
                int span = (int)(2.0 / hills * width);
                int center = (int)((double)i / hills * width + left) + span * 2 / 5 + random.Next(-5, 6);
                double fraction = (double)i / (hills - 2);
                Hill(center, span, ((1.0 - Math.Abs(fraction - 0.5) * 2.0) * 0.3 + 0.2) * Settings.DuneHeight);
            }
            int additional = random.Next(2) + 1;
            for (int i = 0; i < additional; i++) Hill(left + width / 2 + random.Next(-10, 11), width / 2, 0.8 * Settings.DuneHeight);

            void Hill(int center, int span, double scale)
            {
                int start = center - span / 2;
                int end = center + span / 2;
                int y1 = heights[start - left + 20];
                int y2 = heights[end - left + 20];
                int peakX = (start + end) / 2;
                int peakY = (y1 + y2) / 2 - (int)(35.0 * scale);
                int shift = random.Next((end - peakX) / 16, (end - peakX) / 4 + 1);
                peakX += rightWind ? shift : -shift;
                int bend = (int)(scale * 12.0);
                Curve(start, y1, peakX, peakY, rightWind ? bend / -2 : bend);
                Curve(peakX, peakY, end, y2, rightWind ? bend : bend / -2);
            }

            void Curve(int x1, int y1, int x2, int y2, int bend)
            {
                int midX = (x1 + x2) / 2;
                int midY = (y1 + y2) / 2 + bend;
                (int, int) previous = (-1,-1);
                for (double t = 0; t <= 1.0; t += 0.5 / (x2 - x1))
                {
                    double ax = x1 + (midX - x1) * t, bx = midX + (x2 - midX) * t;
                    double ay = y1 + (midY - y1) * t, by = midY + (y2 - midY) * t;
                    int x = (int)(ax + (bx - ax) * t);
                    int top = (int)(ay + (by - ay) * t);
                    if ((x, top) == previous) continue;
                    previous = (x, top);
                    int bottom = heights[x - left + 20] + (int)(Math.Sqrt(width / 2 - Math.Abs(x - (left + width / 2))) * 3.0);
                    DuneStroke stroke = new(x, top, bottom);
                    (history[x] ??= new()).Add(stroke);
                    layout.Add(stroke);
                }
            }
        }
    }

    private sealed class OceanLayout : IEnumerable<IGrouping<ChunkCoord, (int X, int Y)>>
    {
        private readonly ChunkGeometry _geometry = new();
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

    private sealed class OceanOwner(ChunkCoord key) : IGrouping<ChunkCoord, (int X, int Y)>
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

    private (double Floor, double Base) SampleOceanBed(int x)
    {
        long globalX = unchecked(RegionIndex * Settings.Width + x);
        double depth = (Rock[x] - Surface[x]) * OceanJoinDepthFraction;
        // 用全局列的地表和岩层限定水深，同一片海的两半共用连续的海床起伏与沙层厚度。
        double relief = (_oceanBedNoise.Sample(globalX, OceanBedPeriod) - 0.5) * OceanJoinBed;
        double sandDepth = OceanJoinBed + (_oceanBedNoise.Sample(globalX, OceanSandPeriod) - 0.5) * 6;
        double floor = Surface[x] + depth + relief;
        return (floor, floor + sandDepth);
    }

    private OceanLayout BuildOceanSand()
    {
        SandPatchRandom random = new(_regionSeed);
        OceanLayout sand = new();
        Dictionary<int, (int Top, int Bottom)> duneRows = _dunes.Value.SandRows;
        for (int i = 0; i < 3; i++)
        {
            int center;
            do { center = random.Next(Settings.Width); }
            while (center > Settings.Width * 0.4 && center < Settings.Width * 0.6);
            int radius = random.Next(35, 90);
            if (i == 1) radius += (int)(random.Next(20, 40) * ((double)Settings.Width / 4200.0));
            random.Next(3); random.Next(35, 90); random.Next(3);
            if (i == 1) continue;
            int start = i == 0 ? 0 : Settings.RightBeach;
            int end = i == 0 ? Settings.LeftBeach : Settings.Width;
            int depth = random.Next(50, 100);
            for (int x = start; x < end; x++)
            {
                if (random.Next(2) == 0) depth = Math.Clamp(depth + random.Next(-1, 2), 50, 200);
                int top = (int)Surface[x];
                if (duneRows.TryGetValue(x, out (int Top, int Bottom) rows)) top = Math.Min(top, rows.Top);
                if (x == (start + end) / 2 && random.Next(6) == 0) _oceanPyramidCandidates.Add((x, top));
                int thickness = Math.Min(depth, Math.Min(x - start, end - x)) + random.Next(5);
                int jointDistance = i == 0 ? x : Settings.Width - 1 - x;
                int jointWidth = Math.Min(OceanJoinWidth, (end - start) / 2);
                bool joinsOcean = Settings.ColumnMode == TerrainColumnMode.Continuous && jointDistance < jointWidth;
                int sandEnd = top + thickness;
                if (joinsOcean)
                {
                    // 区域外缘是同一片海的海底。陆侧仍保留沙层原有的收尖和随机消耗。
                    int sharedWidth = jointWidth / 3;
                    double t = (double)Math.Max(0, jointDistance - sharedWidth) / (jointWidth - sharedWidth);
                    double nativeWeight = t * t * (3.0 - 2.0 * t);
                    double baseY = SampleOceanBed(x).Base;
                    sandEnd = Math.Clamp((int)Math.Ceiling(baseY + (sandEnd - baseY) * nativeWeight), top, Settings.Height);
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
