using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 第29项蛛网。v37按区域重放洞顶、贴壁选址与填充。
/// </summary>
public sealed class WebsPass : ChunkGenPass
{
    public WebsPass()
        : base("Webs", 0.5f,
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
            IRegionalPassContext input = region.FeatureInput(ctx, ChunkGenerator.RegionalWebsVersion);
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
        IReadOnlyList<(int X, int Y)> anchors = input.Region.WebAnchors;
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        int width = settings.Width, height = settings.Height;
        int count = (int)((double)width * height * 0.0006);
        RegionalTerrain.RegionalTileRunner runner = new(settings, random, (x, y, _) =>
        {
            ref TileSnapshot tile = ref input.Cell(x, y);
            bool replace = !tile.HasTile && ShiniesPass.CanReplace(tile.TileType, (TileID.Cobweb, y < input.Region.WorldLayers.Surface));
            // addTile 独立于类型替换，即便保护材料也要激活、排液。
            if (!tile.HasTile || tile.LiquidAmount != 0 || tile.LiquidType == LiquidID.Lava)
            {
                ref TileSnapshot edited = ref input.Cell(x, y, true);
                if (replace) edited.TileType = TileID.Cobweb;
                edited.HasTile = true;
                edited.LiquidAmount = 0;
                if (edited.LiquidType == LiquidID.Lava) edited.LiquidType = (ushort)LiquidID.Water;
            }
        });
        for (int attempt = 0; attempt < count; attempt++)
        {
            // 即使前几个候选取自山洞锚点，母本仍先消耗两次选址抽样。
            int x = random.Next(20, width - 20);
            int y = random.Next((int)input.Region.TerrainPassLayers.SurfaceHigh, height - 20);
            if (attempt < anchors.Count) (x, y) = anchors[attempt];
            if (input.Cell(x, y).HasTile || (y <= input.Region.WorldLayers.Surface && input.Cell(x, y).WallType == 0)) continue;

            while (!input.Cell(x, y).HasTile && y > (int)input.Region.TerrainPassLayers.SurfaceLow) y--;
            y++;
            int direction = random.Next(2) == 0 ? -1 : 1;
            while (!input.Cell(x, y).HasTile && x > 10 && x < width - 10) x += direction;
            x -= direction;
            if (y <= input.Region.WorldLayers.Surface && input.Cell(x, y).WallType == 0) continue;

            int strength = random.Next(4, 11), steps = random.Next(2, 4);
            runner.Run((x, y), (strength, steps, direction, -1.0));
        }
    }
}
