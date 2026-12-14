using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using LatePassIndex = TerrariaInfiniteWorld.Core.World.RegionalTerrain.LatePassIndex;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class MudWallsInJunglePass : ChunkGenPass
{
    private const ushort DirtWall = 2;
    private const ushort MudWall = 59;
    private const ushort JungleWall = 15;

    public MudWallsInJunglePass()
        : base("Muds Walls In Jungle", 0.5f,
            category: PassCategory.BiomeMaterial,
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
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalJungleMudWallsVersion);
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

    internal static void Generate(IRegionalPassContext input)
    {
        const int BorderMargin = 5;
        const int CoinFlipDepth = 2;
        const int RandomizedDepth = 3;

        RegionalTerrain region = input.Region;
        LatePassIndex latePass = region.LateIndex;
        int width = region.Settings.Width;
        int rightBorder = width - BorderMargin;
        int end = region.WorldLayers.Surface + LatePassIndex.JungleWallSurfaceDepth;
        int min = 0;
        int max = 0;
        bool foundLeft = false;
        long origin = input.RegionOriginX;
        foreach ((long globalX, ulong[]?[] groups) in latePass.Columns)
        {
            int x = ChunkGeometry.FloorMod(globalX, width);
            if (x < BorderMargin || x > rightBorder) continue;
            foreach (int y in LatePassIndex.Rows(groups[LatePassIndex.JungleGrassGroup]))
            {
                if (y >= end) break;
                if (input.Cell(x, y) is not { HasTile: true, TileType: TileID.JungleGrass }) continue;
                if (!foundLeft && x < rightBorder)
                {
                    min = x;
                    foundLeft = true;
                }
                if (x > BorderMargin) max = x;
                break;
            }
        }
        region.InitialLateJungleBounds = (checked(origin + min), checked(origin + max));
        Random random = input.Random;
        for (int x = min; x <= max; x++)
        {
            if (x >= min + RandomizedDepth && x <= max - RandomizedDepth)
            {
                if (latePass.Columns.TryGetValue(checked(origin + x), out ulong[]?[]? groups))
                    foreach (int y in LatePassIndex.Rows(groups[LatePassIndex.MudGroup]))
                        input.Cell(x, y, true).WallType = JungleWall;
            }
            else
            {
                // 边缘列的随机判定先于墙体读取，即使没有可转换的墙也要抽样。
                for (int y = 0; y < end; y++)
                {
                    if ((x < min + CoinFlipDepth || x > max - CoinFlipDepth) && random.Next(2) == 0) continue;
                    if (random.Next(3) != 0 && input.Cell(x, y).WallType is DirtWall or MudWall)
                        input.Cell(x, y, true).WallType = JungleWall;
                }
            }
        }
    }

}
