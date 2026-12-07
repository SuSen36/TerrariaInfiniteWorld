using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private const int WaveSpacing = 80;
    private const int WaveWorldMargin = 20;
    private readonly record struct WaveSlice(int X, int Top, int End);
    private readonly Lazy<ILookup<ChunkCoord, WaveSlice>> _wavyCaves;

    private readonly Lazy<WaveSlice[]> _waveSlices;

    private WaveSlice[] BuildWavyCaves()
    {
        Random random = new(_regionSeed);
        double scale = Settings.Width / 4200.0;
        int count = (int)(35.0 * (scale * scale));
        if (Settings.Remix) count /= 3;
        List<WaveSlice> slices = new();
        ChunkGeometry geometry = new();
        int previousY = 0;
        for (int i = 0; i < count; i++)
        {
            int startY = random.Next(_worldSurface + 100, Settings.Height - 300);
            for (int retry = 0; retry < 100 && Math.Abs(startY - previousY) < WaveSpacing; retry++)
                startY = random.Next(_worldSurface + 100, Settings.Height - 300);
            previousY = startY;
            double fraction = (double)i / (count - 1);
            int startX = WaveSpacing + (int)((Settings.Width - 2 * WaveSpacing) * fraction);
            TraceWave(startX, startY);
        }
        return slices.ToArray();

        void TraceWave(int x, int startY)
        {
            double strength = 12 + random.Next(3, 6);
            double percent = 0.25 + random.NextDouble();
            int steps = random.Next(300, 500);
            int direction = x > Settings.Width / 2 ? -1 : 1;
            int minimum = 2 + random.Next(2), maximum = 15 + random.Next(11), growth = 1 + random.Next(2);
            int ramp = (int)Math.Ceiling((double)maximum / growth);
            double amplitude = 1.0, frequency = 1.0;
            int drift = (int)(-1.0 + random.NextDouble() * 3.0);
            int height = minimum, phase = 0;
            for (int step = 0; step < steps; step++)
            {
                x += direction;
                if (step >= ramp && step < steps - ramp)
                {
                    phase++;
                    amplitude = Math.Clamp(amplitude + (random.NextDouble() - 0.5) * 0.25, 0.5, 2.0);
                    frequency = Math.Clamp(frequency + (random.NextDouble() - 0.5) * 0.02, 0.9, 1.1);
                }
                double y = startY + Math.Sin(phase * 0.1 * frequency * percent) * amplitude * strength + phase * drift;
                int oldHeight = height;
                if (step < ramp) height = Math.Min(maximum, height + growth);
                else if (step >= steps - ramp) height = Math.Max(minimum, height - growth);
                // 母本先整数除以四，再对带偏移的 Y 向零截断。
                int first = (int)(y - (oldHeight + height) / 4);
                if (x < WaveWorldMargin || x >= Settings.Width - WaveWorldMargin) continue;
                int end = Math.Min(first + height, Settings.Height - WaveWorldMargin);
                for (int top = Math.Max(first, WaveWorldMargin); top < end;)
                {
                    int next = Math.Min(end, top + geometry.Height - geometry.GetLocalY(top));
                    slices.Add(new WaveSlice(x, top, next));
                    top = next;
                }
            }
        }
    }

    internal void ApplyWavyCaves(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        foreach (WaveSlice slice in _wavyCaves.Value[owner])
        {
            int x = slice.X - start;
            for (int row = slice.Top; row < slice.End; row++)
            {
                int y = ctx.LocalY(row);
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile) continue;
                // KillTile 对前缀中的实块清除类型、帧与块涂层。已空格保留底层数据。
                tile.HasTile = false;
                tile.TileType = 0;
                tile.FrameX = tile.FrameY = -1;
                tile.TileColor = 0;
                tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                ctx.Chunk[x, y] = tile;
            }
        }
    }
}
