using System;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.WorldInitialization;

// 仅记录母本的候选和随机尝试次数。出生点及 NPC 的投影由 WorldInitialization 完成。
public sealed class SpawnPointPass : ChunkGenPass
{
    private const int InitialRadius = 5;
    private const int AnniversarySpawnBeachInset = 15;

    public SpawnPointPass()
        : base("Spawn Point", 0.2f,
            category: PassCategory.WorldInitialization,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        if (ctx.ChunkStartX >= 0 && ctx.ChunkStartX < ctx.TerrainProfile.Regions!.Width)
        {
            RegionalTerrain region = ctx.Region;
            lock (region.GenerationLock)
            {
                ILateGrowthContext input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalSpawnPointVersion);
                if (!input.Published)
                {
                    Generate(input);
                    input.Publish();
                }
            }
        }
    }

    internal static void Generate(ILateGrowthContext input)
    {
        RegionalTerrain region = input.Region;
        TerrainRegionSettings settings = region.Settings;
        Random random = input.Random;
        int center = settings.Width / 2;
        if (settings.Anniversary && !settings.Remix)
        {
            int beach = settings.BeachBordersWidth + AnniversarySpawnBeachInset;
            center = random.Next(2) == 0 ? beach : settings.Width - beach;
        }
        int radius = InitialRadius;
        int x = 0, y = 0;
        do
        {
            int candidate = center + random.Next(-radius, radius + 1);
            for (int row = 0; row < settings.Height;)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(candidate, row, settings.Height - row);
                int offset = 0;
                while (offset < column.Length && !column[offset].HasTile) offset++;
                row += offset;
                if (offset == column.Length) continue;
                x = candidate;
                y = row;
                break;
            }
            radius++;
        } while (y > region.WorldLayers.Surface || input.Cell(x, y - 1).LiquidAmount > 0);
        if (settings.Remix)
        {
            int row = settings.Height - 10;
            while (input.DecorationSolid(x, row)) row--;
            y = row + 1;
        }
        region.SpawnAttempts = radius - InitialRadius;
        region.SpawnCandidate = new GlobalTilePosition(checked(input.RegionOriginX + x), y);
    }
}
