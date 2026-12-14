using System;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

/// <summary>按区域选址并生成地表土山。</summary>
public sealed class MountCavesPass : ChunkGenPass
{
    public MountCavesPass()
        : base("Mount Caves", 0.7f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        int start = ctx.RegionStartX;
        foreach ((int column, int row) in ctx.Region.Mountains[ctx.RegionOwner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            if (tile.HasTile) continue;
            tile.HasTile = true;
            tile.TileType = TileID.Dirt;
            ctx.Chunk[x, y] = tile;
        }
    }

    internal sealed record MountainPlan(ILookup<ChunkCoord, (int X, int Y)> Tiles, IReadOnlyList<(int X, int Y)> Anchors);

    internal static MountainPlan BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        int surface = region.WorldLayers.Surface;
        Random random = new(seed);
        RegionalTerrain.SurfaceTileReader tiles = new(region);
        HashSet<(int X, int Y)> footprint = new();
        List<(int X, int Y)> centers = new();
        ChunkGeometry geometry = new();
        int minX = (int)(settings.Width * 0.25), maxX = (int)(settings.Width * 0.75);
        int count = (int)(settings.Width * 0.001);
        if (settings.Remix) count = (int)(count * 1.5);
        for (int attempt = 0; attempt < count; attempt++)
        {
            int x = random.Next(minX, maxX);
            while (!settings.Remix && Math.Abs(x - settings.Width / 2) < 90) x = random.Next(minX, maxX);
            // 母本对过近的候选重复检查同一 X 直到超限，中间没有随机调用。
            if (centers.Any(previous => Math.Abs(previous.X - x) < 100)) continue;
            int y = 0;
            while (y < surface && !footprint.Contains((x, y)) && !tiles.Read(x, y).Active) y++;
            if (y == surface) continue;
            bool blocked = false;
            for (int col = x - 50; col < x + 50 && !blocked; col++)
            {
                for (int row = y - 25; row < y + 25 && !blocked; row++)
                {
                    (bool active, bool sand) = tiles.Read(col, row);
                    // 至此的前序 Pass 只生成泥土、石或沙。山体只向空格填泥。
                    blocked = active && sand;
                }
            }
            if (blocked) continue;
            MarkMountain(x, y);
            centers.Add((x, y));
        }
        return new MountainPlan(footprint.ToLookup(point => geometry.GetChunkCoord(point.X, point.Y)), centers);

        void MarkMountain(int x, int y)
        {
            double size = random.Next(80, 120);
            double steps = random.Next(40, 55);
            if (settings.Remix) steps *= 1.5;
            double cx = x, cy = y + steps / 2.0;
            double vx = random.Next(-10, 11) * 0.1, vy = random.Next(-20, -10) * 0.1;
            while (size > 0 && steps > 0)
            {
                size -= random.Next(4);
                steps--;
                int left = Math.Max(0, (int)(cx - size * 0.5));
                int right = Math.Min(settings.Width, (int)(cx + size * 0.5));
                int top = Math.Max(0, (int)(cy - size * 0.5));
                int bottom = Math.Min(settings.Height, (int)(cy + size * 0.5));
                double radius = size * random.Next(80, 120) * 0.01 * 0.4;
                for (int col = left; col < right; col++)
                {
                    double dx = col - cx;
                    for (int row = top; row < bottom; row++)
                    {
                        double dy = row - cy;
                        if (dx * dx + dy * dy < radius * radius) footprint.Add((col, row));
                    }
                }
                cx += vx;
                cy += vy;
                vx = Math.Clamp(vx + random.Next(-10, 11) * 0.05, -0.5, 0.5);
                vy = Math.Clamp(vy + random.Next(-10, 11) * 0.05, -1.5, -0.5);
            }
        }
    }
}
