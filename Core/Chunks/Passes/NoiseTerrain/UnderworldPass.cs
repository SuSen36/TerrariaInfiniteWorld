using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.NoiseTerrain;

internal interface IUnderworldContext : IRegionalPassContext
{
    Span<TileSnapshot> EditColumn(int x, (int Start, int End) rows);
    void IndexUnderworldLiquidSources();
    void MarkUnderworldLiquid(int x, int y);
    void SettleUnderworldLiquid();
    void RunUnderworldRunner(int x, int y, double strength, int steps, int type, bool addTile = false,
        double speedX = 0, double speedY = 0, bool noYChange = false);
    void AddHellHouses();
    void FrameHellNeighbor(int x, int y, int depth, bool reset = false, bool underworld = false);
    void FrameHellSquare(int x, int y);
    void FrameLateWall(int x, int y);
    bool HasLiquidCapacity { get; }
    void QueueFrameLiquid(int x, int y);
    void FinishUnderworld(ReadOnlySpan<int> seamRoofs);
    void PlaceLateObject(int x, int y, ushort type, int style = 0);
}

public sealed partial class UnderworldPass : BiomePass
{
    internal const int LavaMargin = 10;
    internal const int AshRoofDepth = 20;
    internal const int SeamWidth = 32;
    private const int PillarSteps = 1000;
    private const int ForgeFailureLimit = 10000;
    private const int ColumnsPerForge = 200;
    private readonly int _version;

    public UnderworldPass() : this(ChunkGenerator.RegionalUnderworldVersion)
    {
    }

    internal UnderworldPass(int version)
        : base(version == ChunkGenerator.RegionalHellforgeVersion ? "Hellforge" : "Underworld", BiomeType.Underworld, 2.0f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
        _version = version;
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        IUnderworldContext input;
        lock (region.GenerationLock)
        {
            input = (IUnderworldContext)region.FeatureInput(ctx, _version);
            if (!input.Published)
            {
                if (_version == ChunkGenerator.RegionalHellforgeVersion) FurnishHellforges(input);
                else Generate(input);
                input.Publish();
            }
        }

        foreach ((int index, TileSnapshot tile) in input.ChangesFor(ctx.RegionOwner))
            ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        input.ProjectWater(ctx);
        region.ProjectStructures(ctx, _version);
    }

    internal static void Generate(IUnderworldContext input)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        int width = settings.Width, height = settings.Height;
        int seamWidth = settings.ColumnMode == TerrainColumnMode.Continuous ? SeamWidth : 0;
        Span<int> seamRoofs = stackalloc int[2 * seamWidth];
        input.IndexUnderworldLiquidSources();
        int roof = height - random.Next(150, 190);
        for (int x = 0; x < width; x++)
        {
            roof = Math.Clamp(roof + random.Next(-3, 4), height - 190, height - 160);
            if (x < seamWidth) seamRoofs[x] = roof;
            else if (x >= width - seamWidth) seamRoofs[x - width + 2 * seamWidth] = roof;
            int y = roof - AshRoofDepth - random.Next(3);
            while (y < height)
            {
                Span<TileSnapshot> column = input.EditColumn(x, (y, height));
                int ashCount = Math.Clamp(roof - y, 0, column.Length);
                foreach (ref TileSnapshot ash in column[..ashCount]) ash.TileType = TileID.Ash;
                foreach (ref TileSnapshot tile in column[ashCount..])
                {
                    tile.HasTile = false;
                    tile.LiquidAmount = 0;
                    if (tile.LiquidType == LiquidID.Lava) tile.LiquidType = (ushort)LiquidID.Water;
                }
                y += column.Length;
            }
        }

        int lavaLine = height - random.Next(40, 70);
        for (int x = LavaMargin; x < width - LavaMargin; x++)
        {
            lavaLine += random.Next(-10, 11);
            if (lavaLine > height - 60) lavaLine = height - 60;
            else if (lavaLine < height - 100) lavaLine = height - 120;
            for (int y = lavaLine; y < height - 10; y++)
            {
                // 整段位于已登记的挖空列中。
                ref TileSnapshot lava = ref input.Cell(x, y);
                lava.LiquidType = (ushort)LiquidID.Lava;
                lava.LiquidAmount = byte.MaxValue;
                input.MarkUnderworldLiquid(x, y);
            }
        }

        for (int x = 0; x < width; x++)
        {
            if (random.Next(50) != 0) continue;
            int y = height - 65;
            while (!input.Cell(x, y).HasTile && y > height - 135) y--;
            input.RunUnderworldRunner(random.Next(0, width), y + random.Next(20, 50), random.Next(15, 20),
                PillarSteps, TileID.Ash, true, 0.0, random.Next(1, 3), noYChange: true);
        }
        input.SettleUnderworldLiquid();
        bool centralCaves = settings.Drunk || settings.Remix;
        for (int x = 0; x < width; x++)
        {
            if (random.Next(13) != 0) continue;
            int y = height - 65;
            while (y > height - 140)
            {
                ref readonly TileSnapshot tile = ref input.Cell(x, y);
                if (tile.LiquidAmount == 0 && !tile.HasTile) break;
                y--;
            }
            // 特殊种子在中心区外也要分别抽取主柱和支柱的概率。
            bool outside = x <= width * 0.4 || x >= width * 0.6;
            if (!centralCaves || random.Next(3) == 0 || outside)
                input.RunUnderworldRunner(x, y - random.Next(2, 5), random.Next(5, 30), PillarSteps,
                    TileID.Ash, true, 0.0, random.Next(1, 3), noYChange: true);
            double scale = random.Next(1, 3);
            if (random.Next(3) == 0) scale *= 0.5;
            if (!centralCaves || random.Next(3) == 0 || outside)
            {
                if (random.Next(2) == 0)
                    input.RunUnderworldRunner(x, y - random.Next(2, 5), (int)(random.Next(5, 15) * scale),
                        (int)(random.Next(10, 15) * scale), TileID.Ash, true, 1.0, 0.3);
                if (random.Next(2) == 0)
                {
                    scale = random.Next(1, 3);
                    input.RunUnderworldRunner(x, y - random.Next(2, 5), (int)(random.Next(5, 15) * scale),
                        (int)(random.Next(10, 15) * scale), TileID.Ash, true, -1.0, 0.3);
                }
            }
            input.RunUnderworldRunner(x + random.Next(-10, 10), y + random.Next(-10, 10), random.Next(5, 15),
                random.Next(5, 10), -2, false, random.Next(-1, 3), random.Next(-1, 3));
            if (random.Next(3) == 0)
                input.RunUnderworldRunner(x + random.Next(-10, 10), y + random.Next(-10, 10), random.Next(10, 30),
                    random.Next(10, 20), -2, false, random.Next(-1, 3), random.Next(-1, 3));
            if (random.Next(5) == 0)
                input.RunUnderworldRunner(x + random.Next(-15, 15), y + random.Next(-15, 10), random.Next(15, 30),
                    random.Next(5, 20), -2, false, random.Next(-1, 3), random.Next(-1, 3));
        }
        for (int attempt = 0; attempt < width; attempt++)
            input.RunUnderworldRunner(random.Next(20, width - 20), random.Next(height - 180, height - 10),
                random.Next(2, 7), random.Next(2, 7), -2);
        if (centralCaves)
        {
            for (int attempt = 0; attempt < width * 2; attempt++)
                input.RunUnderworldRunner(random.Next((int)(width * 0.35), (int)(width * 0.65)),
                    random.Next(height - 180, height - 10), random.Next(5, 20), random.Next(5, 10), -2);
        }
        for (int x = 0; x < width; x++)
        for (int y = height - 145; y <= height - 144; y++)
        {
            if (input.Cell(x, y).HasTile) continue;
            ref TileSnapshot lava = ref input.Cell(x, y, true);
            lava.LiquidAmount = byte.MaxValue;
            lava.LiquidType = (ushort)LiquidID.Lava;
            input.MarkUnderworldLiquid(x, y);
        }
        int deposits = (int)((width * height) * 0.0008);
        for (int attempt = 0; attempt < deposits; attempt++)
            input.RunUnderworldRunner(random.Next(0, width), random.Next(height - 140, height),
                random.Next(2, 7), random.Next(3, 7), TileID.Hellstone);

        if (settings.Remix)
        {
            int left = (int)(width * 0.38), right = (int)(width * 0.62);
            int floor = height - 1, low = height - 135;
            bool reachedPlateau = false;
            input.SettleUnderworldLiquid();
            for (int x = left; floor < height - 1 || x < right; x++)
            {
                if (!reachedPlateau)
                {
                    floor -= random.Next(1, 4);
                    reachedPlateau = floor < low;
                }
                else if (x >= right) floor = Math.Min(height - 1, floor + random.Next(1, 4));
                else
                {
                    if ((x <= width / 2 - 5 || x >= width / 2 + 5) && random.Next(4) == 0)
                    {
                        if (random.Next(3) == 0) floor += random.Next(-1, 2);
                        else if (random.Next(6) == 0) floor += random.Next(-2, 3);
                        else if (random.Next(8) == 0) floor += random.Next(-4, 5);
                    }
                    floor = Math.Clamp(floor, height - 160, low);
                }
                for (int y = floor; y > floor - 20; y--) input.Cell(x, y, true).LiquidAmount = 0;
                for (int y = floor; y < height; y++)
                {
                    ref TileSnapshot fill = ref input.Cell(x, y, true);
                    // Clear(TileDataType.All) 保留帧变体和 skipLiquid 位。
                    fill = new TileSnapshot { HasTile = true, TileType = TileID.Ash,
                        TileFrameNumber = fill.TileFrameNumber, WallFrameBits = (ushort)(fill.WallFrameBits & 3),
                        SkipLiquid = fill.SkipLiquid };
                }
            }
            input.SettleUnderworldLiquid();
            GrowAshForest((left, right + 15), true);
        }
        else if (!settings.Drunk) GrowAshForest((25, width - 25), false);
        input.AddHellHouses();
        if (settings.Drunk) GrowAshForest((25, width - 25), false);
        input.FinishUnderworld(seamRoofs);

        void GrowAshForest((int Left, int Right) range, bool plateau)
        {
            bool edgesOnly = !plateau && !settings.Drunk;
            for (int x = range.Left; x < range.Right; x++)
            {
                if (edgesOnly && x >= width * 0.17 && x <= width * 0.83) continue;
                // 母本在每次判断行上界时重新抽样，包括退出循环的那一次。
                for (int y = height - 300; y < (plateau ? height - 115 : height - 100 + random.Next(-1, 2)); y++)
                {
                    ref TileSnapshot tile = ref input.Cell(x, y, plateau);
                    if (plateau) tile.LiquidAmount = 0;
                    if (tile.TileType != TileID.Ash || !tile.HasTile) continue;
                    if (!input.Cell(x - 1, y - 1).HasTile || !input.Cell(x, y - 1).HasTile || !input.Cell(x + 1, y - 1).HasTile ||
                        !input.Cell(x - 1, y).HasTile || !input.Cell(x + 1, y).HasTile || !input.Cell(x - 1, y + 1).HasTile ||
                        !input.Cell(x, y + 1).HasTile || !input.Cell(x + 1, y + 1).HasTile)
                        input.Cell(x, y, true).TileType = TileID.AshGrass;
                }
            }
            int end = plateau ? height - 115 : height - 50;
            for (int x = range.Left; x < range.Right; x++)
            {
                if (edgesOnly && x >= width * 0.17 && x <= width * 0.83) continue;
                for (int y = height - 200; y < end; y++)
                {
                    ref readonly TileSnapshot tile = ref input.Cell(x, y);
                    if (tile.TileType == TileID.AshGrass && tile.HasTile && !input.Cell(x, y - 1).HasTile && random.Next(3) == 0)
                        GrowAshTree(input, (x, y));
                }
            }
        }
    }

    internal static void FurnishHellforges(IUnderworldContext input)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        for (int forge = 0; forge < settings.Width / ColumnsPerForge; forge++)
        {
            int failures = 0;
            while (failures < ForgeFailureLimit)
            {
                int x = random.Next(1, settings.Width);
                int y = random.Next(settings.Height - 250, settings.Height - 30);
                // 没有抽中堡砖墙不计失败。母本把越界的家具尝试计入失败次数。
                try
                {
                    if (input.Cell(x, y).WallType is not (WallID.HellstoneBrickUnsafe or WallID.ObsidianBrickUnsafe)) continue;
                    while (!input.Cell(x, y).HasTile && y < settings.Height - 20) y++;
                    y--;
                    input.PlaceLateObject(x, y, TileID.Hellforge);
                    if (input.Cell(x, y).TileType == TileID.Hellforge) break;
                }
                catch (Exception)
                {
                    failures++;
                    continue;
                }
                failures++;
            }
        }
    }
}
