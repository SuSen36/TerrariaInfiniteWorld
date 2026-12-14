using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Shared;
using TerrariaInfiniteWorld.Core.Persistence;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 水下宝箱。对应原版 "Water Chests"（WorldGen.cs:13146-13239）。
///
/// 原版分两段，参数逐字：
///   海洋洞穴宝藏（13149-13165）：num = GenVars.numOceanCaveTreasure，每个宝藏点在
///     radius 2.0→50.0 的扩张窗口里随机取点，要求 liquid > 250 且是水，
///     然后 AddBuriedChest(x, y, contain, Style:17, trySlope:海滩附近)；
///     contain 从 {863, 186, 277, 187, 4404} 里取。
///   通用水下箱（13167-13238）：count = 9 × (maxTilesX / 4200)；大世界 18 只。
///     每个箱子按 num4 轮转决定 contain：10% 取 863，否则按 1→186、2→4404、3→277、
///     其余→187 并复位；y 先取 [1, UnderworldLayer) 找水，再取 [worldSurface, UnderworldLayer)
///     找水；Style 17，靠海滩两列区域时 trySlope = true。
///
/// 无限世界换算：
///   - 两段都折算成列距 8400/count：海洋段 1200 列一个候选（且只认 Ocean 群系），
///     通用段 467 列一个候选；深度在带内均匀抽取，所以 chunk 内期望数
///     自动等于 count×chunkArea/bandArea，世界平均回到 count/336（= 面积密度口径）。
///   - 原版靠 10000 次重试撞"一格水"；区块版每带一个候选，改为从候选行向下扫
///     WaterSearchDepth 格找水，找到再找落脚面。找不到这一带就不产箱。
///   - GenVars.numOceanCaveTreasure / oceanCaveTreasure 是海洋洞生成期的世界级队列，
///     无限世界没有它：海洋段改为"Ocean 群系 + 水下（y > WaterLine）"，等价地表达
///     "海洋洞里的宝藏"。
///   - 原版两部分各用两段 y 区间（含 [1, UnderworldLayer) 那段专门覆盖地表以上的水域）；
///     这里合并成 [worldSurfaceLow - 60, UnderworldLayer) 一段，湖泊/海洋仍会命中。
///   - 箱子必须同时写进 ctx.Chunk.Chests，否则读档只剩 tile 没有 Chest 对象。
/// </summary>
public sealed partial class WaterChestsPass : ChunkGenPass
{
    /// <summary>原版 13168：9 × (maxTilesX / 4200) = 18（大世界）。</summary>
    private const int GenericChestCount = 18;

    /// <summary>海洋洞穴宝藏数：工程基准 GenDensity.WaterChests = 25 减去通用段 18。</summary>
    private const int OceanTreasureChestCount = 7;

    /// <summary>原版 Main.UnderworldLayer 的近似：世界底部 200 行是地狱。</summary>
    private const int UnderworldLayerOffset = 200;

    /// <summary>原版 13154 的扩张窗口从 2.0 到 50.0；区块版用固定 50 格竖直搜索窗代替。</summary>
    private const int WaterSearchDepth = 50;

    /// <summary>找落脚面时，水格下方最多再扫这么多格。</summary>
    private const int FloorSearchDepth = 24;

    /// <summary>原版 13160/13208 的液体阈值：liquid &gt; 250 才算"泡在水里"。</summary>
    private const int FullLiquidAmount = 250;

    /// <summary>原版 Style 17 = 水下箱（Containers 的样式序号）。</summary>
    private const int WaterChestStyle = 17;

    /// <summary>箱子锚点最多横跨 2 格，重放邻带时按此半径外扩。</summary>
    private const int ChestReach = ChestPlacementChunk.ChestWidth + 1;

    /// <summary>worldSurfaceLow 相对 WorldSurfaceBase 的偏移（与 ShiniesPass 同口径）。</summary>
    private const int WorldSurfaceLowOffset = 20;

    /// <summary>合并后的下界比 worldSurfaceLow 再低 60 行，用来覆盖地表以上的湖泊。</summary>
    private const int AboveSurfaceSlack = 60;

    private const int SaltGenericColumn = 10501;
    private const int SaltGenericDepth = 10502;
    private const int SaltOceanColumn = 10503;
    private const int SaltOceanDepth = 10504;

    private static readonly int GenericSpacing = ComputeSpacing(GenericChestCount);
    private static readonly int OceanSpacing = ComputeSpacing(OceanTreasureChestCount);

    private readonly int _regionalVersion;

    public WaterChestsPass() : this(0)
    {
    }

    internal WaterChestsPass(int regionalVersion)
        : base("Water Chests", 0.5f,
            category: PassCategory.ResourceAndObject,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
        _regionalVersion = regionalVersion;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        int version = _regionalVersion;
        BatchField layer;
        lock (region.GenerationLock)
        {
            layer = region.GenerationInput(ctx, version);
            if (!layer.Published)
            {
                Generate(layer);
                layer.Publish();
            }
        }
        layer.Project(ctx);
        region.ProjectStructures(ctx, version);
    }

    private void ApplyLegacy(ChunkGenContext ctx)
    {
        int surfaceBase = (int)ctx.WorldSurfaceBase;
        int maxTilesY = ctx.MaxTilesY;
        if (surfaceBase <= 0 || maxTilesY < 400 || ctx.Geometry.Width <= 0)
        {
            return;
        }

        int minY = Math.Max(1, surfaceBase - WorldSurfaceLowOffset - AboveSurfaceSlack);
        int maxY = maxTilesY - UnderworldLayerOffset;
        if (maxY <= minY)
        {
            return;
        }

        ScatterGenericChests(ctx, minY, maxY);
        ScatterOceanTreasures(ctx, minY, maxY);
        DeduplicateChests(ctx);
    }

    private static void ScatterGenericChests(ChunkGenContext ctx, int minY, int maxY)
    {
        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - ChestReach, GenericSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + ChestReach, GenericSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * GenericSpacing + ctx.HashRange(band, SaltGenericColumn, 0, GenericSpacing);
            if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkX(globalX + ChestPlacementChunk.ChestWidth - 1))
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltGenericDepth, minY, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            TryPlaceInWater(ctx, globalX, startY);
        }
    }

    /// <summary>
    /// 海洋洞穴宝藏：原版点来自 oceanCaveTreasure 队列，无限世界改为"Ocean 群系 + 水面以下"。
    /// </summary>
    private static void ScatterOceanTreasures(ChunkGenContext ctx, int minY, int maxY)
    {
        int waterMin = Math.Max(minY, ctx.WaterLine);
        if (maxY <= waterMin)
        {
            return;
        }

        long chunkStartX = ctx.ChunkStartX;
        long chunkEndX = chunkStartX + ctx.Geometry.Width;
        long firstBand = ChunkGeometry.FloorDiv(chunkStartX - ChestReach, OceanSpacing);
        long lastBand = ChunkGeometry.FloorDiv(chunkEndX + ChestReach, OceanSpacing);

        for (long band = firstBand; band <= lastBand; band++)
        {
            long globalX = band * OceanSpacing + ctx.HashRange(band, SaltOceanColumn, 0, OceanSpacing);
            if (!ctx.IsInChunkX(globalX) || !ctx.IsInChunkX(globalX + ChestPlacementChunk.ChestWidth - 1))
            {
                continue;
            }

            BiomeType biome = ctx.BiomeStream.GetBiomeAt(globalX, 0);
            if (biome != BiomeType.Ocean)
            {
                continue;
            }

            int startY = ctx.HashRange(band, SaltOceanDepth, waterMin, maxY);
            if (!ctx.IsInChunkY(startY))
            {
                continue;
            }

            TryPlaceInWater(ctx, globalX, startY);
        }
    }

    /// <summary>
    /// 从 startY 向下找一格满水（liquid &gt; 250 且是水），再从那格往下找箱子落脚面。
    /// 原版是"随机取点直到撞上水"，区块版把"撞"换成"扫"，这样每带最多产出一次，
    /// 且在同一个 chunk 上重放结论相同。
    /// </summary>
    private static void TryPlaceInWater(ChunkGenContext ctx, long globalX, int startY)
    {
        int localX = ctx.LocalX(globalX);
        int chunkEndYExclusive = ctx.ChunkStartY + ctx.Geometry.Height;
        int waterLimit = Math.Min(startY + WaterSearchDepth, chunkEndYExclusive - 1);

        for (int globalY = startY; globalY <= waterLimit; globalY++)
        {
            int localY = ctx.LocalY(globalY);
            if (localY < 0 || localY >= ctx.Geometry.Height)
            {
                break;
            }

            TileSnapshot cell = ctx.Chunk[localX, localY];
            if (cell.HasTile || cell.LiquidAmount <= FullLiquidAmount || cell.LiquidType != LiquidID.Water)
            {
                continue;
            }

            int slotTop = localY;
            int floorLimit = Math.Min(slotTop + FloorSearchDepth, ctx.Geometry.Height - ChestPlacementChunk.ChestHeight - 1);
            int slot = ChestPlacementChunk.FindSlot(ctx, localX, slotTop, floorLimit);
            if (slot == int.MinValue)
            {
                continue;
            }

            if (HasChestAt(ctx, localX, slot))
            {
                return;
            }

            ChestPlacementChunk.Place(ctx, localX, slot, WaterChestStyle);
            RegisterChest(ctx, ctx.GlobalX(localX), ctx.GlobalY(slot));
            return;
        }
    }

    private static int ComputeSpacing(int count)
    {
        if (count <= 0)
        {
            return GenDensity.VanillaLargeMaxTilesX;
        }

        return Math.Max(1, (int)Math.Round(GenDensity.VanillaLargeMaxTilesX / (double)count));
    }

    private static bool HasChestAt(ChunkGenContext ctx, int localX, int localY)
    {
        long globalX = ctx.GlobalX(localX);
        int globalY = ctx.GlobalY(localY);
        List<StoredChest> chests = ctx.Chunk.Chests;
        for (int i = 0; i < chests.Count; i++)
        {
            if (chests[i].GlobalX == globalX && chests[i].Y == globalY)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 登记箱子的持久化记录（坐标口径 = Chest.x/Chest.y = 左上角）。
    /// 原版放置时就写 contain 物品（轮转：186/4404/277/187，10% 换成 863），
    /// 区块版把战利品留给 loot 层，这里只保证 Chest 对象存在。
    /// </summary>
    private static void RegisterChest(ChunkGenContext ctx, long globalX, int globalY)
    {
        List<StoredChest> chests = ctx.Chunk.Chests;
        for (int i = 0; i < chests.Count; i++)
        {
            if (chests[i].GlobalX == globalX && chests[i].Y == globalY)
            {
                return;
            }
        }

        chests.Add(new StoredChest
        {
            GlobalX = globalX,
            Y = globalY,
            Name = string.Empty
        });
    }

    private static void DeduplicateChests(ChunkGenContext ctx)
    {
        List<StoredChest> chests = ctx.Chunk.Chests;
        for (int i = chests.Count - 1; i >= 1; i--)
        {
            for (int j = i - 1; j >= 0; j--)
            {
                if (chests[i].GlobalX == chests[j].GlobalX && chests[i].Y == chests[j].Y)
                {
                    chests.RemoveAt(i);
                    break;
                }
            }
        }
    }
}
