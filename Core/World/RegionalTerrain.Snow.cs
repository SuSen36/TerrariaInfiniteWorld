using System;
using System.Collections;
using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private readonly Lazy<RegionalSnow> _snow;
    internal RegionalSnow Snow => _snow.Value;

    private RegionalSnow BuildSnow()
    {
        Random random = new(_regionSeed);
        int limit = _holeLavaLine;
        int fringe = limit - random.Next(160, 200);
        if (Settings.Remix)
        {
            limit = Settings.Height - 250;
            fringe = limit - random.Next(160, 200);
        }
        return new RegionalSnow(this, random, (fringe, limit - 140));
    }

    internal sealed class RegionalSnow
    {
        private const int MaxTail = 50;
        private readonly int _width, _fringe;
        private readonly (int Left, int Right)[] _rows;
        private readonly BitArray?[] _tails;
        private readonly (int Left, int Right)[] _tailRowBounds;
        private readonly int[] _surfaceRuns;
        internal int Top { get; }
        internal int Fringe => _fringe;
        internal ReadOnlySpan<(int Left, int Right)> TailRowBounds => _tailRowBounds;
        internal int Bottom => _rows.Length - 1;
        internal int GemMinY { get; }
        internal int GemEndY { get; }

        internal RegionalSnow(RegionalTerrain region, Random random, (int Fringe, int Bottom) depth)
        {
            TerrainRegionSettings settings = region.Settings;
            _width = settings.Width;
            _fringe = depth.Fringe;
            Top = region._worldSurface;
            GemMinY = settings.Remix ? Top : (Top + region._rockLayer) / 2;
            GemEndY = settings.Remix ? settings.Height - 300 : region._holeLavaLine;
            _rows = new (int, int)[depth.Bottom + 1];
            _tails = new BitArray?[_width];
            _tailRowBounds = new (int, int)[Bottom - _fringe + MaxTail];
            Array.Fill(_tailRowBounds, (_width, 0));
            int left = settings.SnowLeft, right = settings.SnowRight, tail = 10;
            for (int y = 0; y < _rows.Length; y++)
            {
                left += random.Next(-4, 4);
                right += random.Next(-3, 5);
                if (y > 0)
                {
                    left = (left + _rows[y - 1].Left) / 2;
                    right = (right + _rows[y - 1].Right) / 2;
                }
                if (random.Next(4) == 0)
                {
                    int drift = settings.DungeonSide > 0 ? 1 : -1;
                    left += drift;
                    right += drift;
                }
                _rows[y] = (left, right);
                if (y < _fringe) continue;
                for (int x = left; x < right; x++)
                {
                    tail += random.Next(-3, 4);
                    if (random.Next(3) == 0)
                    {
                        tail += random.Next(-4, 5);
                        if (random.Next(3) == 0) tail += random.Next(-6, 7);
                    }
                    if (tail < 0) tail = random.Next(3);
                    else if (tail > MaxTail) tail = MaxTail - random.Next(3);
                    if ((uint)x >= _width || tail == 0) continue;
                    BitArray column = _tails[x] ??= new BitArray(_tailRowBounds.Length);
                    for (int k = y - _fringe; k < y - _fringe + tail; k++)
                    {
                        column[k] = true;
                        (int tailLeft, int tailRight) = _tailRowBounds[k];
                        _tailRowBounds[k] = (Math.Min(tailLeft, x), Math.Max(tailRight, x + 1));
                    }
                }
            }
            List<int> runs = new() { 0 };
            bool previous = Contains(0, (int)region.Surface[0]);
            for (int x = 1; x < _width; x++)
            {
                bool current = Contains(x, (int)region.Surface[x]);
                if (current != previous) runs.Add(x);
                previous = current;
            }
            runs.Add(_width);
            _surfaceRuns = runs.ToArray();
        }

        internal (int Left, int Right) Row(int y) => (uint)y < _rows.Length ? _rows[y] : (0, 0);

        internal bool Contains(int x, int y) => (uint)y < _rows.Length && x >= _rows[y].Left && x < _rows[y].Right;

        internal bool WritesMaterial(int x, int y) => y < _fringe ? Contains(x, y) :
            _tails[x] is BitArray tail && y - _fringe < tail.Length && tail[y - _fringe];

        internal (int Start, int End) SurfaceRun(int x)
        {
            int i = Array.BinarySearch(_surfaceRuns, x);
            if (i < 0) i = ~i - 1;
            return (_surfaceRuns[i], _surfaceRuns[i + 1]);
        }
    }
}
