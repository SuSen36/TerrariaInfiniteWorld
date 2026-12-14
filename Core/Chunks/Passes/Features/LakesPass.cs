using System;
using System.Collections.Generic;
using System.Drawing;
using ReLogic.Utilities;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class LakesPass : ChunkGenPass
{
    private const int LakeCapacity = 50;
    private const int BeachAvoidance = 340;
    private const int LakeSpacing = 150;
    private const int CaveSpacing = 100;
    private const int SurfaceOffset = 20;
    private const int EvilStoneRadius = 50;
    private const int BankOffset = 20;
    private const int MaxBankDrop = 10;
    private const int SurfaceClearance = 50;
    private const int Headroom = 20;
    private const int BasinRadius = 60;
    private const int BasinSide = BasinRadius * 2 + 1;
    private const int BasinArea = BasinSide * BasinSide;
    private const double SolidThreshold = BasinArea * 0.8;
    private const int DesertMargin = 8;
    private const double BoostFactor = 1.3;
    private const double RadiusFloor = 3.0;
    private const int OpeningOffset = 5;

    public LakesPass()
        : base("Lakes", 1.5f,
            category: PassCategory.TerrainShape,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalLakesVersion);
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
        RegionalTerrain region = input.Region;
        TerrainRegionSettings settings = region.Settings;
        Random random = input.Random;
        long regionStart = input.RegionOriginX;
        List<long> lakeXs = new();
        IReadOnlyList<int> tunnelCenters = region.TunnelCenters;
        if (settings.TunnelCapacity > 0 && settings.Width * 0.0015 >= 1 && tunnelCenters.Count == 0)
            throw new InvalidOperationException("Lakes requires the tunnel centers recorded by Tunnels.");

        IReadOnlyList<(int X, int Y)> caves = region.WebAnchors;
        int surface = region.WorldLayers.Surface;
        int searchTop = region.SurfaceLow - SurfaceOffset;
        Rectangle desert = region.DesertState.Underground;
        double scale = settings.Width / 4200.0;
        int lakeCount = random.Next((int)(scale * 3.0), (int)(scale * 6.0));
        for (int lake = 0; lake < lakeCount && lakeXs.Count < LakeCapacity - 1; lake++)
        for (int attempt = 0; attempt < settings.Width / 4; attempt++)
        {
            // 周年世界仍消耗第一次海滩范围抽样，再用第二次结果覆盖。
            int x = random.Next(BeachAvoidance, settings.Width - BeachAvoidance);
            if (settings.Anniversary && !settings.Remix)
                x = random.Next((int)(settings.Width * 0.15), (int)(settings.Width * 0.85));
            else
            {
                while (x > settings.Width * 0.45 && x < settings.Width * 0.55)
                    x = random.Next(BeachAvoidance, settings.Width - BeachAvoidance);
            }

            long globalX = checked(regionStart + x);
            bool blocked = false;
            for (int index = 0; !blocked && index < lakeXs.Count; index++)
                blocked = Math.Abs(globalX - lakeXs[index]) < LakeSpacing;
            for (int index = 0; !blocked && index < caves.Count; index++)
                blocked = Math.Abs(x - caves[index].X) < CaveSpacing;
            for (int index = 0; !blocked && index < tunnelCenters.Count; index++)
                blocked = Math.Abs(x - tunnelCenters[index]) < CaveSpacing;
            if (blocked) continue;

            int ground = searchTop;
            while (!blocked && !input.Cell(x, ground).HasTile)
            {
                ground++;
                blocked = ground >= surface || input.Cell(x, ground).WallType != 0;
            }
            if (blocked || input.Cell(x, ground).TileType == TileID.Sand) continue;

            int bottom = ground + EvilStoneRadius;
            for (int col = x - EvilStoneRadius; !blocked && col <= x + EvilStoneRadius; col++)
            for (int row = ground - EvilStoneRadius; !blocked && row <= bottom;)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(col, row, bottom - row + 1);
                for (int offset = 0; !blocked && offset < column.Length; offset++)
                    blocked = column[offset].TileType is TileID.Crimstone or TileID.Ebonstone;
                row += column.Length;
            }
            if (blocked) continue;

            // 母本仅在向下移动后检查地表余量，初始行两岸已实心时仍可通过。
            int waterY = ground;
            while (!blocked && (!SolidCell(input.Cell(x - BankOffset, waterY)) || !SolidCell(input.Cell(x + BankOffset, waterY))))
            {
                waterY++;
                blocked = waterY - ground > MaxBankDrop || waterY > surface - SurfaceClearance;
            }
            if (blocked || desert.IntersectsWith(new Rectangle(x - DesertMargin, waterY - DesertMargin, DesertMargin * 2, DesertMargin * 2))) continue;

            for (int col = x - BasinRadius; !blocked && col <= x + BasinRadius; col++)
            {
                ref readonly TileSnapshot overhead = ref input.Cell(col, waterY - Headroom);
                blocked = overhead.HasTile || overhead.WallType != 0;
            }
            if (blocked) continue;

            // 每次只读到当前区块底边。已达标或余下全实心也无法达标时停止借块。
            int solid = 0, remaining = BasinArea;
            int end = waterY + BasinSide;
            for (int col = x - BasinRadius; !blocked && solid < SolidThreshold && col <= x + BasinRadius; col++)
            for (int row = waterY; !blocked && solid < SolidThreshold && row < end;)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(col, row, end - row);
                foreach (ref readonly TileSnapshot tile in column)
                    if (SolidCell(tile)) solid++;
                remaining -= column.Length;
                blocked = solid + remaining < SolidThreshold;
                row += column.Length;
            }
            if (solid < SolidThreshold) continue;

            SonOfLakinater(input, (x, waterY));
            lakeXs.Add(globalX);
            break;
        }
        region.LakeXs = lakeXs.AsReadOnly();

        static bool SolidCell(in TileSnapshot tile) => tile.HasTile && !tile.Inactive && !tile.HalfBlock &&
            tile.Slope == 0 && RegionalTerrain.SolidGenerationMaterial(tile.TileType);
    }

    private static void SonOfLakinater(ILateGrowthContext input, (int X, int Y) origin)
    {
        (int lakeX, int waterY) = origin;
        TerrainRegionSettings settings = input.Region.Settings;
        Random random = input.Random;
        bool lava = settings.Good && random.Next(3) == 0;
        double radius = random.Next(15, 31);
        double steps = random.Next(30, 61);
        if (random.Next(5) == 0)
        {
            radius *= BoostFactor;
            steps *= BoostFactor;
        }
        if (settings.Drunk)
        {
            radius *= BoostFactor;
            steps *= BoostFactor;
        }

        Vector2D center = new() { X = lakeX, Y = waterY };
        double drift = random.NextDouble() * 0.002;
        Vector2D velocity = default;
        if (random.Next(4) != 0)
            velocity.X = random.Next(-15, 16) * 0.01;
        else
        {
            velocity.X = random.Next(-50, 51) * 0.01;
            drift = random.NextDouble() * 0.004 + 0.001;
        }
        velocity.Y = random.Next(101) * 0.01;
        double totalSteps = steps;
        int openingY = waterY + OpeningOffset;
        int searchTop = input.Region.SurfaceLow - SurfaceOffset;
        while (radius > RadiusFloor && steps > 0.0)
        {
            radius -= random.Next(11) * 0.1;
            steps -= 1.0;
            int left = Math.Max(0, (int)(center.X - radius * 4.0));
            int right = Math.Min(settings.Width, (int)(center.X + radius * 4.0));
            int top = Math.Max(0, (int)(center.Y - radius * 3.0));
            int bottom = Math.Min(settings.Height, (int)(center.Y + radius * 2.0));
            double fraction = steps / totalSteps;
            double innerRadius = radius * 0.4;
            bool firstStep = steps == totalSteps - 1.0;
            for (int x = left; x < right; x++)
            {
                double dx = Math.Abs(x - center.X);
                double horizontal = dx * 0.6;
                horizontal += (dx * 0.3 - horizontal) * fraction;
                bool canSeal = dx * 0.8 < radius;
                if (!firstStep && !canSeal && horizontal >= innerRadius) continue;

                double openingX = 0.0, flare = 0.0;
                if (firstStep)
                {
                    openingX = Math.Abs(x - lakeX) * 0.7;
                    flare = 1.0 - (double)Math.Abs(x - lakeX) / (right - lakeX);
                    flare *= 2.3;
                    flare *= flare;
                    flare *= flare;
                }
                for (int y = top; y < bottom; y++)
                {
                    double dy = Math.Abs(y - center.Y);
                    double vertical = dy * 1.4;
                    vertical += (dy * 5.0 - vertical) * fraction;
                    double distance = Math.Sqrt(horizontal * horizontal + vertical * vertical);
                    bool interior = distance < innerRadius;
                    if (!interior && y > waterY + 1 && distance < radius)
                    {
                        if (canSeal && input.Cell(x, y) is { LiquidAmount: 0, WallType: > 0 } &&
                            input.Cell(x - 1, y).WallType > 0 && input.Cell(x + 1, y).WallType > 0 && input.Cell(x, y + 1).WallType > 0)
                            input.Cell(x, y, true).HasTile = true;
                        continue;
                    }
                    if (!interior && (!firstStep || y >= waterY || y <= searchTop ||
                        openingX >= innerRadius + Math.Abs(y - openingY) * 0.5 * flare || TileID.Sets.Clouds[input.Cell(x, y).TileType])) continue;

                    bool fill = y >= waterY && (y > waterY + 1 || WillWaterPlacedHereStayPut(x, y));
                    ref TileSnapshot carved = ref input.Cell(x, y, true);
                    if (fill)
                    {
                        carved.LiquidAmount = byte.MaxValue;
                        if (lava) carved.LiquidType = (ushort)LiquidID.Lava;
                        else if (carved.LiquidType == LiquidID.Lava) carved.LiquidType = (ushort)LiquidID.Water;
                    }
                    carved.HasTile = false;
                    if (carved.TileType is not (TileID.Mud or TileID.JungleGrass)) continue;
                    input.SpreadGrass(x - 1, y, TileID.Mud, TileID.JungleGrass);
                    input.SpreadGrass(x + 1, y, TileID.Mud, TileID.JungleGrass);
                    input.SpreadGrass(x, y + 1, TileID.Mud, TileID.JungleGrass);
                }
            }
            center += velocity;
            velocity.X += random.Next(-100, 101) * drift;
            velocity.Y += random.Next(-100, 101) * 0.01;
            velocity.X = Math.Clamp(velocity.X, -1.0, 1.0);
            velocity.Y = Math.Max(Math.Min(velocity.Y, 1.0), 0.5 * (1.0 - fraction));
        }

        bool WillWaterPlacedHereStayPut(int x, int y)
        {
            ref readonly TileSnapshot below = ref input.Cell(x, y + 1);
            bool supported = below.LiquidAmount == byte.MaxValue || below.HasTile && RegionalTerrain.SolidGenerationMaterial(below.TileType);
            if (supported)
            {
                ref readonly TileSnapshot left = ref input.Cell(x - 1, y);
                supported = left.LiquidAmount == byte.MaxValue || left.HasTile && RegionalTerrain.SolidGenerationMaterial(left.TileType);
            }
            if (supported)
            {
                ref readonly TileSnapshot right = ref input.Cell(x + 1, y);
                supported = right.LiquidAmount == byte.MaxValue || right.HasTile && RegionalTerrain.SolidGenerationMaterial(right.TileType);
            }
            return supported;
        }
    }
}
