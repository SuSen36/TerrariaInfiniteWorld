using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>饥荒种子专属的波形洞穴，在地表洞穴之后写入本区块。</summary>
public sealed class WavyCavesPass : ChunkGenPass
{
    private const int WaveSpacing = 80;
    private const int WaveWorldMargin = 20;

    public WavyCavesPass() : base("Wavy Caves", 0.5f, category: PassCategory.TerrainShape,
        readScope: PassReadScope.GlobalLogicalWorld, writeScope: PassWriteScope.TargetChunkOnly,
        randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.TerrainProfile.Regions!.DontStarve)
        {
            int start = ctx.RegionStartX;
            ChunkCoord owner = ctx.RegionOwner;
            WaveEffects effects = ctx.Region.WavyCaveEffects;
            foreach (WaveEdit edit in effects.Tiles[owner])
            {
                int x = edit.X - start, y = ctx.LocalY(edit.Y);
                TileSnapshot tile = ctx.Chunk[x, y];
                if (edit.Killed)
                {
                    tile.HasTile = false;
                    tile.TileType = 0;
                    tile.Slope = tile.TileColor = 0;
                    tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                }
                tile.FrameX = edit.FrameX;
                tile.FrameY = edit.FrameY;
                ctx.Chunk[x, y] = tile;
            }
            foreach ((int column, int row, bool buffered, int order) in effects.Water[owner])
            {
                int x = column - start, y = ctx.LocalY(row);
                TileSnapshot tile = ctx.Chunk[x, y];
                tile.CheckingLiquid = true;
                ctx.Chunk[x, y] = tile;
                if (buffered) ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = ctx.GlobalX(x), Y = row, InitialWaveOrder = order });
                else ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = ctx.GlobalX(x), Y = row, InitialWaveOrder = order });
            }
        }
    }

    internal static IReadOnlyList<WaveSlice> BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        int surface = region.WorldLayers.Surface;
        Random random = new(seed);
        double scale = settings.Width / 4200.0;
        int count = (int)(35.0 * (scale * scale));
        if (settings.Remix) count /= 3;
        List<WaveSlice> slices = new();
        int previousY = 0;
        for (int i = 0; i < count; i++)
        {
            int startY = random.Next(surface + 100, settings.Height - 300);
            for (int retry = 0; retry < 100 && Math.Abs(startY - previousY) < WaveSpacing; retry++)
                startY = random.Next(surface + 100, settings.Height - 300);
            previousY = startY;
            double fraction = (double)i / (count - 1);
            int startX = WaveSpacing + (int)((settings.Width - 2 * WaveSpacing) * fraction);
            TraceWave(startX, startY);
        }
        return slices;

        void TraceWave(int x, int startY)
        {
            double strength = 12 + random.Next(3, 6);
            double percent = 0.25 + random.NextDouble();
            int steps = random.Next(300, 500);
            int direction = x > settings.Width / 2 ? -1 : 1;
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
                if (x < WaveWorldMargin || x >= settings.Width - WaveWorldMargin) continue;
                int end = Math.Min(first + height, settings.Height - WaveWorldMargin);
                int top = Math.Max(first, WaveWorldMargin);
                // 回放按原顺序逐格推进，到结果发布时才按块归属。
                if (top < end) slices.Add(new(x, top, end));
            }
        }
    }
}
