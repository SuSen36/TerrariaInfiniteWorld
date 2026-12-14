using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>从 Mount Caves 留下的原始锚点按顺序开口并向下延伸洞道。</summary>
public sealed class MountainCavesPass : ChunkGenPass
{
    private const int OpenaterSteps = 100;
    private const double RockDepthMargin = 50.0;
    private const int VelocityRollMin = -10;
    private const int VelocityRollMax = 11;
    private const double VelocityScale = 0.05;

    public MountainCavesPass()
        : base("Mountain Caves", 0.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        IRegionalPassContext input;
        lock (region.GenerationLock)
        {
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalMountainCavesVersion);
            if (!input.Published)
            {
                Generate(input);
                input.Publish();
            }
        }

        int chunkHeight = ctx.Geometry.Height;
        foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
        {
            ctx.Chunk.SetTileWithoutDirty(index / chunkHeight, index % chunkHeight, tile);
        }
        input.ProjectWater(ctx);
    }

    internal static void Generate(IRegionalPassContext input)
    {
        RegionalTerrain region = input.Region;
        IReadOnlyList<(int X, int Y)> anchors = region.WebAnchors;
        TerrainRegionSettings settings = region.Settings;
        int width = settings.Width, height = settings.Height;
        int midpoint = width / 2;
        double depthLimit = region.WorldLayers.Rock + RockDepthMargin;
        Random random = input.Random;
        bool[] clearable = TileID.Sets.CanBeClearedDuringGeneration;

        foreach ((int x, int y) in anchors)
        {
            CaveOpenater(x, y);
            Cavinator((x, y), random.Next(40, 50));
        }

        void CaveOpenater(int x, int y)
        {
            double size = random.Next(7, 12);
            int direction = random.Next(2) == 0 ? -1 : 1;
            if (random.Next(10) != 0)
            {
                direction = x < midpoint ? 1 : -1;
            }

            double halfSize = size * 0.5;
            double minVx = direction - 0.5, maxVx = direction + 0.5;
            double cx = x, cy = y, vx = direction, vy = 0.0;
            for (int remaining = OpenaterSteps; remaining > 0; remaining--)
            {
                ref readonly TileSnapshot center = ref input.Cell((int)cx, (int)cy);
                // 即使中心已到无墙格或保护块，最后一步也照常雕刻和消耗随机数。
                if (center.WallType == 0 || (center.HasTile && !clearable[center.TileType]))
                {
                    remaining = 1;
                }

                CarveMountainStep((cx, cy, size, halfSize), keepSand: false);
                cx += vx;
                cy += vy;
                vx = Math.Clamp(vx + random.Next(VelocityRollMin, VelocityRollMax) * VelocityScale, minVx, maxVx);
                vy = Math.Clamp(vy + random.Next(VelocityRollMin, VelocityRollMax) * VelocityScale, -0.5, 0.0);
            }
        }

        void Cavinator((int X, int Y) start, int remaining)
        {
            double size = random.Next(7, 15);
            int direction = random.Next(2) == 0 ? -1 : 1;
            int length = random.Next(20, 40);
            double cx = start.X, cy = start.Y, vx = direction, vy = random.Next(10, 20) * 0.01;
            double halfSize = size * 0.5;
            double minVx = direction - 0.5, maxVx = direction + 0.5;
            for (int step = 0; step < length; step++)
            {
                CarveMountainStep((cx, cy, size, halfSize), keepSand: true);
                cx += vx;
                cy += vy;
                vx = Math.Clamp(vx + random.Next(VelocityRollMin, VelocityRollMax) * VelocityScale, minVx, maxVx);
                vy = Math.Clamp(vy + random.Next(VelocityRollMin, VelocityRollMax) * VelocityScale, 0.0, 2.0);
            }

            if (remaining > 0 && (int)cy < depthLimit)
            {
                Cavinator(((int)cx, (int)cy), remaining - 1);
            }
        }

        void CarveMountainStep((double X, double Y, double Size, double HalfSize) center, bool keepSand)
        {
            int left = Math.Max(0, (int)(center.X - center.HalfSize));
            int right = Math.Min(width, (int)(center.X + center.HalfSize));
            int top = Math.Max(0, (int)(center.Y - center.HalfSize));
            int bottom = Math.Min(height, (int)(center.Y + center.HalfSize));
            double radius = center.Size * random.Next(80, 120) * 0.01 * 0.4;
            for (int x = left; x < right; x++)
            {
                double dx = x - center.X;
                double dxSquared = dx * dx;
                if (Math.Sqrt(dxSquared) >= radius)
                {
                    continue;
                }

                for (int y = top; y < bottom; y++)
                {
                    double dy = y - center.Y;
                    // 母本以开方后的 double 比较，圆周上相等的格子保留。
                    if (Math.Sqrt(dxSquared + dy * dy) >= radius)
                    {
                        continue;
                    }

                    ref readonly TileSnapshot tile = ref input.Cell(x, y);
                    if (tile.HasTile && clearable[tile.TileType] && (!keepSand || tile.TileType != TileID.Sand))
                    {
                        input.Cell(x, y, true).HasTile = false;
                    }
                }
            }
        }
    }
}
