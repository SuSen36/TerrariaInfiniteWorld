using System;
using System.Drawing;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using LatePassIndex = TerrariaInfiniteWorld.Core.World.RegionalTerrain.LatePassIndex;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class GlowingMushroomsPass : ChunkGenPass
{
    private const int MushroomGrassGroup = 2;
    private const int TreeAttempts = 3;
    private const int FrameMargin = 6;
    private const int FrameSize = 18;

    public GlowingMushroomsPass()
        : base("Glowing Mushrooms and Jungle Plants", 0.5f,
            category: PassCategory.SurfaceDecoration,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalGlowingMushroomsVersion);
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
        TerrainRegionSettings settings = input.Region.Settings;
        (int surface, int rock) = input.Region.WorldLayers;
        Random random = input.Random;
        foreach ((long globalX, ulong[]?[] groups) in input.Region.LateIndex.Columns)
        {
            ulong[]? jungle = groups[LatePassIndex.JungleGrassGroup];
            ulong[]? mushrooms = groups[MushroomGrassGroup];
            int words = jungle?.Length ?? mushrooms?.Length ?? 0;
            if (words == 0) continue;
            int x = ChunkGeometry.FloorMod(globalX, settings.Width);
            // 两种底块共用随机流。按字合并候选，刷帧后仍以当前层的格子为准。
            for (int word = 0; word < words; word++)
            for (ulong bits = (jungle?[word] ?? 0UL) | (mushrooms?[word] ?? 0UL); bits != 0; bits &= bits - 1)
            {
                int y = word * 64 + BitOperations.TrailingZeroCount(bits);
                if (y == 0 || y >= settings.Height) continue;
                ref readonly TileSnapshot ground = ref input.Cell(x, y);
                if (!ground.HasTile) continue;
                if (y >= surface && ground.TileType == TileID.MushroomGrass && !input.Cell(x, y - 1).HasTile)
                {
                    for (int attempt = 0; attempt < TreeAttempts && !input.Cell(x, y - 1).HasTile; attempt++)
                        if (input.GrowTree(x, y)) FrameMushroomTreePlatforms(x, y);
                    if (!input.Cell(x, y - 1).HasTile) PlaceMushroomOrJunglePlant((x, y - 1), TileID.MushroomPlants);
                }
                if (ground.TileType == TileID.JungleGrass && !input.Cell(x, y - 1).HasTile)
                    PlaceMushroomOrJunglePlant((x, y - 1), TileID.JunglePlants);
            }
        }

        void FrameMushroomTreePlatforms(int x, int ground)
        {
            int firstTrunk = ground;
            while (firstTrunk > 0 && input.Cell(x, firstTrunk - 1) is { HasTile: true, TileType: TileID.Trees }) firstTrunk--;
            // GrowTree 的 RangeFrame 还覆盖树冠两侧和地基下方的平台。
            int right = Math.Min(settings.Width - FrameMargin - 1, x + 3);
            int bottom = Math.Min(settings.Height - FrameMargin - 1, ground + 2);
            for (int col = Math.Max(FrameMargin, x - 3); col <= right; col++)
            for (int row = Math.Max(FrameMargin, firstTrunk - 2); row <= bottom; row++)
            {
                ref readonly TileSnapshot tile = ref input.Cell(col, row);
                if (tile.HasTile && settings.DecorationRules.Platforms[tile.TileType]) input.FrameHellNeighbor(col, row, 0);
            }
        }

        void PlaceMushroomOrJunglePlant((int X, int Y) anchor, ushort type)
        {
            (int x, int y) = anchor;
            if (input.PreparePlantPlacement(anchor, type))
            {
                ref TileSnapshot tile = ref input.Cell(x, y, true);
                ref readonly TileSnapshot support = ref input.Cell(x, y + 1);
                bool flat = support.HasTile && support.Slope == 0 && !support.HalfBlock;
                if (flat && type == TileID.JunglePlants && support.TileType == TileID.JungleGrass)
                    PlaceJunglePlant(anchor, ref tile);
                else if (flat && type == TileID.MushroomPlants && support.TileType == TileID.MushroomGrass)
                    PlaceMushroom(anchor, ref tile);
                if (tile.HasTile) input.FramePlantPlacementWithPots(x, y);
            }
        }

        void PlaceJunglePlant((int X, int Y) anchor, ref TileSnapshot tile)
        {
            bool deep = anchor.Y > rock || settings.Remix;
            // 深度只限制命中结果，不能提前跳过母本的随机判定。
            if (random.Next(16) == 0 && anchor.Y > surface)
            {
                tile.HasTile = true;
                tile.TileType = TileID.JungleThorns;
                input.FrameDecorationSquare(anchor.X, anchor.Y);
            }
            else if (random.Next(60) == 0 && deep)
            {
                tile.HasTile = true;
                tile.TileType = TileID.JunglePlants;
                tile.FrameX = 144;
            }
            else if (random.Next(230) == 0 && deep)
            {
                tile.HasTile = true;
                tile.TileType = TileID.JunglePlants;
                tile.FrameX = 162;
            }
            else if (random.Next(15) == 0)
            {
                tile.HasTile = true;
                tile.TileType = TileID.JunglePlants;
                tile.FrameX = (short)(random.Next(3) != 0 ? random.Next(2) * FrameSize + 108 : random.Next(13) * FrameSize + 180);
            }
            else
            {
                tile.HasTile = true;
                tile.TileType = TileID.JunglePlants;
                tile.FrameX = (short)(random.Next(6) * FrameSize);
            }
        }

        void PlaceMushroom((int X, int Y) anchor, ref TileSnapshot tile)
        {
            Point stem = anchor.Y > surface ? CatTail.PlaceCatTail(input, anchor) : new Point(-1, -1);
            if (stem.X >= 0 && stem.Y >= 0 && stem.X < settings.Width && stem.Y < settings.Height)
            {
                int growth = random.Next(14);
                for (int step = 0; step < growth; step++) CatTail.GrowCatTail(input, stem);
                input.FrameDecorationSquare(stem.X, stem.Y);
            }
            else
            {
                tile.HasTile = true;
                tile.TileType = TileID.MushroomPlants;
                tile.FrameX = (short)(random.Next(5) * FrameSize);
            }
        }
    }
}
