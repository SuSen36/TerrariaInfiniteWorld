using System;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 第28项矿脉。v36重放区域内的原版矿带与随机游走。
/// </summary>
public sealed class ShiniesPass : ChunkGenPass
{
    public ShiniesPass()
        : base("Shinies", 1.4f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        OrePlan plan = ctx.Region.Ores.Value;
        if (plan.Writes.TryGetValue(ctx.RegionOwner, out List<OreWrite>? writes))
        {
            int surface = ctx.Region.WorldLayers.Surface;
            TileSnapshot[] tiles = ctx.Chunk.GenerationTiles;
            foreach (OreWrite write in writes)
            {
                ref TileSnapshot tile = ref tiles[write.Y * ctx.Geometry.Width + write.X];
                if (CanReplace(tile.TileType, (write.Material, ctx.GlobalY(write.Y) < surface)))
                    tile.TileType = write.Material;
            }
        }
    }

    // 后续跨块读取借用已推进到矿脉入口的列优先图格，不创建邻块或重跑轨迹。
    internal static void ApplyOwner(IRegionalPassContext input, ChunkCoord owner)
    {
        OrePlan plan = input.Region.Ores.Value;
        int surface = input.Region.WorldLayers.Surface;
        int left = checked((int)input.Geometry.GetChunkStartX(owner));
        int top = input.Geometry.GetChunkStartY(owner);
        foreach (OreWrite write in plan.Writes[owner])
        {
            int x = left + write.X, y = top + write.Y;
            if (CanReplace(input.Cell(x, y).TileType, (write.Material, y < surface)))
                input.Cell(x, y, true).TileType = write.Material;
        }
    }

    internal readonly record struct OreWrite(byte X, byte Y, ushort Material);
    internal sealed record OrePlan(ChunkCoord[] Owners, Dictionary<ChunkCoord, List<OreWrite>> Writes);

    // 母本也会改未激活格的底层类型，沙岩仅允许矿物替换。
    internal static bool CanReplace(ushort original, (ushort Material, bool AboveSurface) target)
    {
        bool allowed = original != target.Material;
        if (original is TileID.Sandstone or TileID.HardenedSand)
            allowed &= TileID.Sets.Ore[target.Material];
        else
            allowed &= TileID.Sets.CanBeClearedDuringGeneration[original]
                && original is not (TileID.GoldBrick or TileID.SnowBlock or TileID.Cloud or TileID.MushroomBlock or TileID.RainCloud or TileID.SnowCloud)
                && (original != TileID.Sand || !target.AboveSurface);
        return allowed;
    }

    internal static OrePlan BuildPlan(RegionalTerrain region, int seed)
    {
        TerrainRegionSettings settings = region.Settings;
        ChunkGeometry geometry = new();
        Random random = new(seed);
        // 只采用醉酒世界的逐矿脉选种和双邪恶矿带，不改变 TileRunner 的形状与随机游走。
        // 母本的普通世界在 Reset 选定各档矿种，只有醉酒世界逐矿脉抽取。
        bool allOres = settings.Drunk || settings.ColumnMode != TerrainColumnMode.VanillaReference && settings.AllOreVariants;
        ushort copper = settings.Copper, iron = settings.Iron, silver = settings.Silver, gold = settings.Gold;
        if (!allOres)
        {
            // 旧存档保留原有 Reset 重放，避免改变未生成区域。
            Random reset = new(settings.Seed);
            reset.Next(2); // crimsonLeft
            reset.Next(10, 200); // RandomizeWeather
            int wind;
            do { wind = reset.Next(-400, 401); } while (wind == 0);
            for (int remaining = 5; remaining > 0; remaining--) reset.Next(remaining);
            reset.Next(172800, 259200); // slimeRainTime
            reset.Next(8640, 86400); // cloudBGActive
            bool allTiers = !settings.DontStarve;
            copper = reset.Next(2) == 0 ? TileID.Tin : TileID.Copper;
            iron = allTiers && reset.Next(2) == 0 ? TileID.Lead : TileID.Iron;
            silver = reset.Next(2) == 0 ? TileID.Tungsten : TileID.Silver;
            gold = allTiers && reset.Next(2) == 0 ? TileID.Platinum : TileID.Gold;
        }
        int surfaceLow = (int)region.TerrainPassLayers.SurfaceLow, surfaceHigh = (int)region.TerrainPassLayers.SurfaceHigh;
        int rockLow = (int)region.TerrainPassLayers.RockLow, rockHigh = (int)region.TerrainPassLayers.RockHigh;
        int surface = region.WorldLayers.Surface, rock = region.WorldLayers.Rock, bottom = settings.Height;
        bool remix = settings.Remix;
        double area = (double)settings.Width * bottom;
        ushort material = 0;
        Dictionary<ChunkCoord, List<OreWrite>> plan = new();
        RegionalTerrain.RegionalTileRunner runner = new(settings, random, (x, y, _) =>
        {
            ChunkCoord owner = geometry.GetChunkCoord(x, y);
            if (!plan.TryGetValue(owner, out List<OreWrite>? writes))
            {
                writes = new List<OreWrite>();
                plan.Add(owner, writes);
            }
            writes.Add(new OreWrite(checked((byte)geometry.GetLocalX(x)), checked((byte)geometry.GetLocalY(y)), material));
        });

        // 每一带独立截断团数。酒醉的两条半密度邪恶矿带在世界邪恶矿带之前。
        (double Density, int Top, int Bottom, int StrengthMin, int StrengthMax, int StepsMin, int StepsMax,
            ushort ResetType, ushort Normal, ushort Alternate)[] bands =
        [
            (0.00006, surfaceLow, surfaceHigh, 3, 6, 2, 6, copper, TileID.Copper, TileID.Tin),
            (0.00008, surfaceHigh, rockHigh, 3, 7, 3, 7, copper, TileID.Copper, TileID.Tin),
            (0.0002, rockLow, bottom, 4, 9, 4, 8, copper, TileID.Copper, TileID.Tin),
            (0.00003, surfaceLow, surfaceHigh, 3, 7, 2, 5, iron, TileID.Iron, TileID.Lead),
            (0.00008, surfaceHigh, rockHigh, 3, 6, 3, 6, iron, TileID.Iron, TileID.Lead),
            (0.0002, rockLow, bottom, 4, 9, 4, 8, iron, TileID.Iron, TileID.Lead),
            (0.000026, remix ? rock - 100 : surfaceHigh, remix ? bottom - 250 : rockHigh, 3, 6, 3, 6, silver, TileID.Silver, TileID.Tungsten),
            (0.00015, remix ? surface : rockLow, remix ? rock : bottom, 4, 9, 4, 8, silver, TileID.Silver, TileID.Tungsten),
            (0.00017, 0, surfaceLow, 4, 9, 4, 8, silver, TileID.Silver, TileID.Tungsten),
            (0.00012, remix ? surface : rockLow, remix ? rock : bottom, 4, 8, 4, 8, gold, TileID.Gold, TileID.Platinum),
            (0.00012, 0, surfaceLow - 20, 4, 8, 4, 8, gold, TileID.Gold, TileID.Platinum),
            (allOres ? 0.0000225 / 2.0 : 0.0, rock, bottom, 3, 6, 4, 8, TileID.Crimtane, 0, 0),
            (allOres ? 0.0000225 / 2.0 : 0.0, rock, bottom, 3, 6, 4, 8, TileID.Demonite, 0, 0),
            (remix ? 0.0000425 : 0.0000225, remix ? surface : rock, remix ? rock : bottom, 3, 6, 4, 8,
                settings.Crimson ? TileID.Crimtane : TileID.Demonite, 0, 0)
        ];
        foreach ((double density, int top, int end, int strengthMin, int strengthMax, int stepsMin, int stepsMax,
            ushort resetType, ushort normal, ushort alternate) in bands)
        {
            int count = (int)(area * density);
            for (int attempt = 0; attempt < count; attempt++)
            {
                material = allOres && alternate != 0 ? (random.Next(2) == 0 ? normal : alternate) : resetType;
                int x = random.Next(settings.Width), y = random.Next(top, end);
                int strength = random.Next(strengthMin, strengthMax), steps = random.Next(stepsMin, stepsMax);
                runner.Run((x, y), (strength, steps, 0, 0));
            }
        }

        ChunkCoord[] owners = plan.Keys.ToArray();
        Array.Sort(owners, static (left, right) =>
        {
            int byX = left.X.CompareTo(right.X);
            return byX != 0 ? byX : left.Y.CompareTo(right.Y);
        });
        return new OrePlan(owners, plan);
    }
}
