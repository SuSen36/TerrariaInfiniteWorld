using System;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField : RegionalTileField
    {
        private ChunkCoord[]? _oreOwners;
        private Dictionary<ChunkCoord, List<(int X, int Y, ushort Material)>>? _oreWrites;

        private void GenerateShinies()
        {
            // 只采用醉酒世界的逐矿脉选种和双邪恶矿带，不改变 TileRunner 的形状与随机游走。
            bool allOres = _settings.AllOreVariants || _settings.Drunk;
            ushort copper = _settings.Copper, iron = _settings.Iron, silver = _settings.Silver, gold = _settings.Gold;
            if (!allOres)
            {
                // 旧存档保留原有 Reset 重放，避免改变未生成区域。
                Random reset = new(_settings.Seed);
                reset.Next(2); // crimsonLeft
                reset.Next(10, 200); // RandomizeWeather
                int wind;
                do { wind = reset.Next(-400, 401); } while (wind == 0);
                for (int remaining = 5; remaining > 0; remaining--) reset.Next(remaining);
                reset.Next(172800, 259200); // slimeRainTime
                reset.Next(8640, 86400); // cloudBGActive
                bool allTiers = !_settings.DontStarve;
                copper = reset.Next(2) == 0 ? TileID.Tin : TileID.Copper;
                iron = allTiers && reset.Next(2) == 0 ? TileID.Lead : TileID.Iron;
                silver = reset.Next(2) == 0 ? TileID.Tungsten : TileID.Silver;
                gold = allTiers && reset.Next(2) == 0 ? TileID.Platinum : TileID.Gold;
            }
            int surfaceLow = _region._surfaceLow, surfaceHigh = _region._surfaceHigh;
            int rockLow = _region._rockLow, rockHigh = _region._rockHigh;
            int surface = _region._worldSurface, rock = _region._rockLayer, bottom = _settings.Height;
            bool remix = _settings.Remix;
            double area = (double)_settings.Width * bottom;
            ushort material = 0;
            Dictionary<ChunkCoord, List<(int X, int Y, ushort Material)>> plan = new();
            RegionalTileRunner runner = new(_settings, _random, (x, y, _) =>
            {
                ChunkCoord owner = _geometry.GetChunkCoord(x, y);
                if (!plan.TryGetValue(owner, out List<(int X, int Y, ushort Material)>? writes))
                {
                    writes = new List<(int X, int Y, ushort Material)>();
                    plan.Add(owner, writes);
                }
                writes.Add((x, y, material));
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
                    _settings.Crimson ? TileID.Crimtane : TileID.Demonite, 0, 0)
            ];
            foreach ((double density, int top, int end, int strengthMin, int strengthMax, int stepsMin, int stepsMax,
                ushort resetType, ushort normal, ushort alternate) in bands)
            {
                int count = (int)(area * density);
                for (int attempt = 0; attempt < count; attempt++)
                {
                    material = allOres && alternate != 0 ? (_random.Next(2) == 0 ? normal : alternate) : resetType;
                    int x = _random.Next(_settings.Width), y = _random.Next(top, end);
                    int strength = _random.Next(strengthMin, strengthMax), steps = _random.Next(stepsMin, stepsMax);
                    runner.Run((x, y), (strength, steps, 0, 0));
                }
            }

            ChunkCoord[] owners = plan.Keys.ToArray();
            Array.Sort(owners, static (left, right) =>
            {
                int byX = left.X.CompareTo(right.X);
                return byX != 0 ? byX : left.Y.CompareTo(right.Y);
            });
            _oreOwners = owners;
            _oreWrites = plan;
        }

        private void WriteOreOrWeb((int X, int Y) position, ushort material)
        {
            (int x, int y) = position;
            ref TileSnapshot tile = ref Cell(x, y);
            ushort original = tile.TileType;
            bool web = material == TileID.Cobweb;
            bool replace = (!web || !tile.HasTile) && original != material;
            if (original is TileID.Sandstone or TileID.HardenedSand) replace &= TileID.Sets.Ore[material];
            else replace &= TileID.Sets.CanBeClearedDuringGeneration[original]
                && original is not (TileID.GoldBrick or TileID.SnowBlock or TileID.Cloud or TileID.MushroomBlock or TileID.RainCloud or TileID.SnowCloud)
                && (original != TileID.Sand || y >= _region._worldSurface);

            // overRide 控制改类型；addTile 的激活、排液、清熔岩位独立执行。
            bool fill = web && (!tile.HasTile || tile.LiquidAmount != 0 || tile.LiquidType == LiquidID.Lava);
            if (replace || fill)
            {
                ref TileSnapshot edited = ref Cell(x, y, true);
                if (replace) edited.TileType = material;
                if (fill)
                {
                    edited.HasTile = true;
                    edited.LiquidAmount = 0;
                    if (edited.LiquidType == LiquidID.Lava) edited.LiquidType = (ushort)LiquidID.Water;
                }
            }
        }
    }
}
