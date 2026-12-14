using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using DuneEdit = System.Collections.Generic.KeyValuePair<(int X, int Y), TerrariaInfiniteWorld.Core.Chunks.TileSnapshot>;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class DunesPass : ChunkGenPass
{
    public DunesPass()
        : base("Dunes", 1.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        IReadOnlyList<DuneEdit> edits = ctx.Region.Dunes[ctx.RegionOwner];
        int left = ctx.RegionStartX, top = ctx.ChunkStartY;
        for (int i = 0; i < edits.Count; i++)
        {
            ((int x, int y), TileSnapshot tile) = edits[i];
            ctx.Chunk[x - left, y - top] = tile;
        }
    }

    private const int ClearDepth = 10;
    internal readonly record struct DuneStroke(int X, int Top, int Bottom);

    private sealed class DuneOwner(ChunkCoord key) : List<DuneEdit>, IGrouping<ChunkCoord, DuneEdit>
    {
        public ChunkCoord Key { get; } = key;
    }

    internal sealed class DuneLayout(RegionalTerrain region) : IEnumerable<IGrouping<ChunkCoord, DuneEdit>>
    {
        private readonly ChunkGeometry _geometry = new();
        private readonly Dictionary<ChunkCoord, List<DuneStroke>> _strokes = new();
        private readonly Dictionary<ChunkCoord, Lazy<DuneOwner>> _owners = new();
        internal readonly List<Rectangle> Structures = new();
        internal readonly List<(int X, int Y)> PyramidCandidates = new();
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
                    if (tile.HasTile && tile.TileType != TileID.Sand) Write((x, y), default);
                }
                for (int y = Math.Max(top - 1, stroke.Top); y < Math.Min(bottom + 1, stroke.Bottom); y++)
                {
                    Write((x, y), new TileSnapshot { HasTile = true, TileType = TileID.Sand });
                    Smooth(x + 1, y); Smooth(x - 1, y); Smooth(x, y + 1); Smooth(x, y - 1); Smooth(x, y);
                }
            }
            DuneOwner result = new(key) { Capacity = indices.Count };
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

    internal static DuneLayout BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        DuneLayout layout = new(region);
        List<DuneStroke>?[] history = new List<DuneStroke>?[settings.Width];
        Random random = new(seed);
        int count = random.Next(settings.MinDunes, settings.MaxDunes + 1);
        int jungleGap = (int)(600.0 * ((double)settings.Width / 4200.0));
        for (int i = 0; i < count; i++)
        {
            int origin, originY;
            int tries = 0;
            do
            {
                origin = random.Next(500, settings.Width - 500);
                originY = random.Next(settings.Height);
                tries++;
            } while ((tries < settings.Width && Math.Abs(origin - settings.Jungle) < jungleGap)
                || Math.Abs(origin - settings.Width / 2) < 300
                || (tries < settings.Width * 2 && origin > settings.SnowLeft - 300 && origin < settings.SnowRight + 300));
            int leftHeight = (int)(random.Next(60, 100) * settings.DuneHeight);
            int rightHeight = (int)(random.Next(60, 100) * settings.DuneHeight);
            int leftWidth = random.Next(settings.MinDuneWidth, settings.MaxDuneWidth + 1);
            int rightWidth = random.Next(settings.MinDuneWidth, settings.MaxDuneWidth + 1);
            // 两侧先读取同一前态，再依次放置；下一个候选则能读到本次修改。
            int left = origin - leftWidth / 2 + 30 - leftWidth / 2;
            int right = origin + rightWidth / 2 - 30 - rightWidth / 2;
            int[] leftSurface = ReadSurface(left, leftWidth);
            bool leftWind = random.Next(2) != 0;
            int[] rightSurface = ReadSurface(right, rightWidth);
            bool rightWind = random.Next(2) != 0;
            PlaceSingle(left, leftSurface, leftWind);
            layout.Structures.Add(new Rectangle(left, originY - leftHeight / 2, leftWidth, leftHeight));
            PlaceSingle(right, rightSurface, rightWind);
            layout.Structures.Add(new Rectangle(right, originY - rightHeight / 2, rightWidth, rightHeight));
            if (random.NextDouble() <= (settings.Drunk ? 1.0 : settings.PyramidChance))
            {
                int candidate = random.Next(origin - 200, origin + 200);
                int top = FirstActive(candidate, 0, settings.Height);
                if (top < settings.Height) layout.PyramidCandidates.Add((candidate, top + 20));
            }
        }
        return layout;

        int[] ReadSurface(int left, int width)
        {
            int[] heights = new int[width + 40];
            for (int i = 0; i < heights.Length; i++)
            {
                int x = left - 20 + i;
                heights[i] = FirstActive(x, 50, 50 + settings.Height / 2);
            }
            return heights;
        }

        int FirstActive(int x, int start, int limit)
        {
            int original = Math.Max(start, (int)region.Surface[x]);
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
                Hill(center, span, ((1.0 - Math.Abs(fraction - 0.5) * 2.0) * 0.3 + 0.2) * settings.DuneHeight);
            }
            int additional = random.Next(2) + 1;
            for (int i = 0; i < additional; i++) Hill(left + width / 2 + random.Next(-10, 11), width / 2, 0.8 * settings.DuneHeight);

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
}
