using System;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按石材拒绝采样生成六种宝石，再按两个方向结算相邻列的沙。</summary>
public sealed class GemsPass : ChunkGenPass
{
    public GemsPass()
        : base("Gems", 1.0f,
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
            IRegionalPassContext input = region.FeatureInput(ctx, ChunkGenerator.RegionalGemsVersion);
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
        (int Top, int Bottom)[] rows = input.FindFallingRows(sandOnly: true);
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        ushort gem = TileID.Sapphire;
        RegionalTerrain.RegionalTileRunner runner = new(settings, random, (x, y, _) =>
        {
            // 六种宝石均有 tileStone 标志，只有底层类型为石的格子可被替换，包括未激活格。
            if (input.Cell(x, y).TileType == TileID.Stone) input.Cell(x, y, true).TileType = gem;
        });
        for (gem = TileID.Sapphire; gem <= TileID.Diamond; gem++)
        {
            double factor = gem switch
            {
                TileID.Sapphire => 0.3, TileID.Ruby => 0.1, TileID.Emerald => 0.25,
                TileID.Topaz => 0.45, TileID.Amethyst => 0.5, TileID.Diamond => 0.05,
                _ => throw new InvalidOperationException()
            };
            double count = settings.Width * factor * 0.2;
            for (int attempt = 0; attempt < count; attempt++)
            {
                int x, y;
                do
                {
                    x = random.Next(settings.Width);
                    y = random.Next(input.Region.WorldLayers.Surface, settings.Height);
                } while (input.Cell(x, y).TileType != TileID.Stone);
                runner.Run((x, y), (random.Next(2, 6), random.Next(3, 7), 0, 0));
            }
        }

        Rectangle desert = input.Region.DesertState.Underground;
        for (int step = 1; step >= -1; step -= 2)
        {
            int start = step == 1 ? 5 : settings.Width - 5;
            int stop = settings.Width - start;
            for (int x = start; x != stop; x += step)
            {
                if (x > desert.Left && x < desert.Right) continue;
                int next = x + step;
                int bottom = Math.Min(settings.Height - 11, rows[x].Bottom);
                for (int y = Math.Max(10, rows[x].Top); y <= bottom; y++)
                {
                    TileSnapshot top = input.Cell(x, y), support = input.Cell(x, y + 1);
                    if (!top.HasTile || !support.HasTile || !TileID.Sets.Conversion.Sand[top.TileType] || !TileID.Sets.Conversion.Sand[support.TileType]) continue;
                    if (input.Cell(next, y).HasTile || input.Cell(next, y + 1).HasTile) continue;
                    int floor = y + 2;
                    while (floor < settings.Height && !input.Cell(next, floor).HasTile) floor++;
                    if (floor == settings.Height) continue;
                    int target = floor - 1;
                    input.Cell(x, y, true).HasTile = false;
                    ref TileSnapshot landed = ref input.Cell(next, target, true);
                    landed.HasTile = true;
                    landed.TileType = top.TileType;
                    rows[next].Top = Math.Min(rows[next].Top, target);
                    rows[next].Bottom = Math.Max(rows[next].Bottom, target);
                }
            }
        }
    }
}
