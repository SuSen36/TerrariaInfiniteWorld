using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class WallVarietyPass : ChunkGenPass
{
    private const int Capacity = 1000;
    private const int ShimmerRadius = 150;
    private static readonly Point[] WallOutlineOffsets =
    {
        new(1, 0), new(-1, 0), new(0, 1), new(0, -1), new(1, 1), new(1, -1), new(-1, 1), new(-1, -1)
    };

    public WallVarietyPass()
        : base("Wall Variety", 1.0f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        ILateGrowthContext input;
        lock (region.GenerationLock)
        {
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalWallVarietyVersion);
            if (!input.Published)
            {
                Generate(input);
                input.Publish();
            }
        }

        foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
            ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        input.ProjectWater(ctx);
    }

    internal static void Generate(ILateGrowthContext input)
    {
        RegionalTerrain region = input.Region;
        TerrainRegionSettings settings = region.Settings;
        Random random = input.Random;
        (Point shimmerCenter, int lastSurface, int lavaLine, double lastRock) = region.WallVarietyInput;
        ushort crackedType = region.DungeonState!.Value.CrackedType;
        int remaining = (int)(300.0 * ((double)(settings.Width * settings.Height) / 5040000.0));
        HashSet<Point> shape = new(Capacity);
        Queue<Point> pending = new(Capacity);
        while (remaining > 0)
        {
            int x = random.Next(2, settings.Width - 2), y = random.Next(lastSurface, settings.Height - 190);
            long dx = x - shimmerCenter.X, dy = y - shimmerCenter.Y;
            if (dx * dx + dy * dy < ShimmerRadius * ShimmerRadius) continue;
            ref readonly TileSnapshot floor = ref input.Cell(x, y);
            ref readonly TileSnapshot entrance = ref input.Cell(x, y - 1);
            int wallBase;
            if (floor.TileType == 60) wallBase = 204;
            else if (floor.TileType != 1 || entrance.WallType != 0) continue;
            else if (settings.Remix) wallBase = y > lastRock ? 196 : y > lavaLine && random.Next(2) == 0 ? 208 : 212;
            else wallBase = y < lastRock ? 196 : y >= lavaLine ? 208 : 212;
            ushort wall = (ushort)(wallBase + random.Next(4));
            if (!floor.HasTile || entrance.HasTile) continue;

            pending.Clear();
            shape.Clear();
            pending.Enqueue(new Point(x, y - 1));
            bool invalid = false;
            while (pending.Count > 0 && shape.Count < Capacity && !invalid)
            {
                Point p = pending.Dequeue();
                ref readonly TileSnapshot t = ref input.Cell(p.X, p.Y);
                if (t.HasTile && !t.Inactive && t.TileType != crackedType && t.TileType is not (162 or 190 or 192 or 226) && RegionalTerrain.SolidGenerationMaterial(t.TileType)) continue;
                if (!shape.Add(p)) continue;
                // 区域边界会截断搜索，跨界洞室不能按本区的封闭洞室铺墙。
                if (settings.ColumnMode == TerrainColumnMode.Continuous && (p.X == 1 || p.X == settings.Width - 2))
                {
                    invalid = true;
                    break;
                }
                foreach (Point offset in WallOutlineOffsets)
                {
                    ref readonly TileSnapshot near = ref input.Cell(p.X + offset.X, p.Y + offset.Y);
                    if (!near.HasTile || near.TileType is not (147 or 161 or 396 or 397 or 70 or 191)) continue;
                    invalid = true;
                    break;
                }
                if (invalid) break;
                if (p.X + 1 < settings.Width - 1) pending.Enqueue(new Point(p.X + 1, p.Y));
                if (p.X > 1) pending.Enqueue(new Point(p.X - 1, p.Y));
                if (p.Y + 1 < settings.Height - 1) pending.Enqueue(new Point(p.X, p.Y + 1));
                if (p.Y > 1) pending.Enqueue(new Point(p.X, p.Y - 1));
            }
            if (invalid || shape.Count <= 50) continue;
            while (pending.Count > 0 && shape.Contains(pending.Peek())) pending.Dequeue();
            if (pending.Count > 0) continue;

            // FloodFill 以 y-1 为原点，OuterOutline 按 y 投影。重复的外缘写入也会重抽墙帧。
            foreach (Point p in shape)
            {
                PlaceVarietyWall(new Point(p.X, p.Y + 1), wall);
                foreach (Point offset in WallOutlineOffsets)
                {
                    Point neighbor = new(p.X + offset.X, p.Y + offset.Y);
                    if (!shape.Contains(neighbor)) PlaceVarietyWall(new Point(neighbor.X, neighbor.Y + 1), wall);
                }
            }
            remaining--;
        }

        void PlaceVarietyWall(Point p, ushort wall)
        {
            if (p.Y < settings.Height && input.Cell(p.X, p.Y).WallType != 87)
            {
                input.Cell(p.X, p.Y, true).WallType = wall;
                input.FrameGenerationWall(p.X, p.Y);
                input.FrameGenerationWall(p.X + 1, p.Y);
                input.FrameGenerationWall(p.X - 1, p.Y);
                input.FrameGenerationWall(p.X, p.Y - 1);
                input.FrameGenerationWall(p.X, p.Y + 1);
            }
        }
    }
}
