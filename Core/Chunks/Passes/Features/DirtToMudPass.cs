using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按母本轨迹生成泥团。</summary>
public sealed class DirtToMudPass : ChunkGenPass
{
    public DirtToMudPass()
        : base("Dirt To Mud", 0.9f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        lock (region.GenerationLock)
        {
            IRegionalPassContext input = region.FeatureInput(ctx, ChunkGenerator.RegionalDirtToMudVersion);
            if (!input.Published)
            {
                Generate(input);
                input.Publish();
            }
            foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
                ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        }
    }

    internal static void Generate(IRegionalPassContext input)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        double count = (double)settings.Width * settings.Height * 0.001;
        int top = settings.Remix ? input.Region.WorldLayers.Surface : (int)input.Region.TerrainPassLayers.RockLow;
        int bottom = settings.Remix ? (int)input.Region.TerrainPassLayers.RockLow : settings.Height;
        for (int attempt = 0; attempt < count; attempt++)
        {
            int x = random.Next(settings.Width);
            int y = random.Next(top, bottom);
            RunDirtToMud((x, y), (random.Next(2, 6), random.Next(2, 40)));
        }

        void RunDirtToMud((int X, int Y) start, (int Strength, int Steps) path)
        {
            double strength = path.Strength;
            int steps = path.Steps;
            if (settings.Drunk)
            {
                strength *= 1.0 + random.Next(-80, 81) * 0.01;
                steps = (int)(steps * (1.0 + random.Next(-80, 81) * 0.01));
            }
            else if (settings.Remix) strength *= 1.0 + random.Next(-50, 51) * 0.01;
            else if (settings.Good)
            {
                strength *= 1.0 + random.Next(-80, 81) * 0.015;
                steps += random.Next(3);
            }

            double cx = start.X, cy = start.Y;
            double vx = random.Next(-10, 11) * 0.1, vy = random.Next(-10, 11) * 0.1;
            // 母本为所有材质抽取岩浆标志，本次写泥不使用结果。
            if (settings.Good) random.Next(4);
            int remaining = steps;
            while (strength > 0.0 && remaining > 0)
            {
                if (settings.Drunk && random.Next(30) == 0)
                {
                    cx += random.Next(-100, 101) * 0.05;
                    cy += random.Next(-100, 101) * 0.05;
                }
                if (cy < 0.0) remaining = 0;
                double size = strength * ((double)remaining / steps);
                remaining--;
                StampDirtToMud((cx, cy), (strength * 0.5, size * 0.5));
                cx += vx;
                cy += vy;
                // 本步最大强度小于 50，母本仍先取醉酒世界的随机分支。
                if (settings.Drunk) random.Next(3);
                vx += random.Next(-10, 11) * 0.05;
                if (settings.Drunk) vx += random.Next(-10, 11) * 0.25;
                vx = Math.Clamp(vx, -1.0, 1.0);
                vy = Math.Clamp(vy + random.Next(-10, 11) * 0.05, -0.5, 0.5);
                if (cy < input.Region.WorldLayers.Rock + 100.0) vy = 1.0;
                if (cy > settings.Height - 300) vy = -1.0;
            }
        }

        void StampDirtToMud((double X, double Y) center, (double Strength, double Bounds) radius)
        {
            int left = Math.Max(1, (int)(center.X - radius.Bounds));
            int right = Math.Min(settings.Width - 1, (int)(center.X + radius.Bounds));
            int top = Math.Max(1, (int)(center.Y - radius.Bounds));
            int bottom = Math.Min(settings.Height - 1, (int)(center.Y + radius.Bounds));
            for (int x = left; x < right; x++)
            {
                for (int y = top; y < bottom; y++)
                {
                    ref TileSnapshot tile = ref input.Cell(x, y);
                    // 活动沙块跳过距离抽样，空气格保留的沙类型仍参与抽样。
                    if (tile.HasTile && tile.TileType == TileID.Sand) continue;
                    double limit = radius.Strength * (1.0 + random.Next(-10, 11) * 0.015);
                    if (Math.Abs(x - center.X) + Math.Abs(y - center.Y) >= limit) continue;
                    ushort original = tile.TileType;
                    bool blocked = IsProtected(original);
                    if (original == TileID.Sand) blocked = input.Region.DesertState.Underground.Contains(x, y);
                    else if (original == TileID.Stone) blocked = y < input.Region.WorldLayers.Surface + random.Next(-50, 50);
                    if (!blocked && original != TileID.Mud) input.Cell(x, y, true).TileType = TileID.Mud;
                    if (y <= input.Region.TerrainPassLayers.Water || tile.LiquidAmount == 0) continue;
                    ref TileSnapshot drained = ref input.Cell(x, y, true);
                    drained.LiquidAmount = 0;
                    if (drained.LiquidType == LiquidID.Lava) drained.LiquidType = (ushort)LiquidID.Water;
                }
            }
        }
    }

    // 泥团和淤泥共用保护材料，沙和石的判定取决于各自的轨迹。
    internal static bool IsProtected(ushort type) => type is
        TileID.GoldBrick or TileID.SnowBlock or TileID.Cloud or TileID.MushroomBlock or
        TileID.RainCloud or TileID.SnowCloud or TileID.Sandstone or TileID.HardenedSand or
        TileID.CorruptSandstone or TileID.CrimsonSandstone or TileID.CorruptHardenedSand or
        TileID.CrimsonHardenedSand or TileID.DesertFossil or TileID.Marble or TileID.Granite or
        TileID.LihzahrdBrick or TileID.LihzahrdAltar;
}
