using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

public sealed class OasisPass : ChunkGenPass
{
    internal const int OasisHeight = 20;
    private const int MaxOases = 20;
    private const int ColumnsPerOasis = 2100;
    private const int Margin = RegionalTerrain.BeachDistance + 300;
    private const int SearchTop = 100;
    private const int SurfaceClearance = 10;
    private const long MinSpacing = 350;
    private const int ScanPadding = 50;
    private const int MaxDrop = 20;
    private const int BankDepth = 5;
    private const int SupportReach = 50;
    private const double HorizontalScale = 0.7;
    private const double VerticalScale = 1.35;

    public OasisPass()
        : base("Oasis", 0.5f,
            category: PassCategory.SurfaceDecoration,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.VanillaSequential)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain region = ctx.Region;
        IRegionalPassContext input;
        lock (region.GenerationLock)
        {
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalOasisVersion);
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
        RegionalTerrain region = input.Region;
        TerrainRegionSettings settings = region.Settings;
        if (settings.NotTheBees) return;

        Random random = input.Random;
        int count = settings.Width / ColumnsPerOasis + random.Next(2);
        int surface = region.WorldLayers.Surface;
        int lastY = surface - SurfaceClearance;
        for (int i = 0; i < count && settings.Width > 2 * Margin && surface > SearchTop; i++)
        for (int attempt = 0; attempt < settings.Width * 2; attempt++)
        {
            int x = random.Next(Margin, settings.Width - Margin);
            int startY = random.Next(SearchTop, surface);
            int y = startY;
            // 只下探到允许落点的最后一行。起点本身必须无块且无墙。
            while (y <= lastY)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(x, y, lastY - y + 1);
                int offset = 0;
                while (offset < column.Length && !column[offset].HasTile && column[offset].WallType == 0) offset++;
                y += offset;
                if (offset < column.Length) break;
            }
            if (y == startY || y > lastY || input.Cell(x, y).TileType != TileID.Sand) continue;

            // 已登记的中心是下沉后的水面，当前候选仍取下沉前的沙面。
            bool blocked = false;
            foreach ((GlobalTilePosition center, int _) in region.OasisPositions)
            {
                long dx = x - ChunkGeometry.FloorMod(center.X, settings.Width);
                long dy = y - center.Y;
                if (dx * dx + dy * dy >= MinSpacing * MinSpacing) continue;
                blocked = true;
                break;
            }
            if (blocked) continue;

            int width = random.Next(45, 61);
            for (int col = x - width - ScanPadding; col <= x + width + ScanPadding && !blocked; col++)
            {
                int row = y - OasisHeight;
                int end = y + OasisHeight + 4;
                bool inner = Math.Abs(col - x) < width;
                while (row <= end && !blocked)
                {
                    ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(col, row, end - row + 1);
                    foreach (ref readonly TileSnapshot tile in column)
                    {
                        blocked = tile.HasTile
                            ? tile.TileType != TileID.Sand && IsOasisSolid(tile.TileType)
                            : inner && Math.Abs(row - y) < OasisHeight / 2 && (tile.LiquidAmount > 0 || tile.WallType > 0);
                        if (blocked) break;
                        row++;
                    }
                }
            }
            if (blocked) continue;

            // 母本在下移后才判断是否超过上限，因此两岸始终悬空时可下移21格。
            int originalY = y;
            while (y - originalY <= MaxDrop && (!input.Cell(x - width, y + BankDepth).HasTile ||
                input.Cell(x - width, y + BankDepth).WallType != 0 || !input.Cell(x + width, y + BankDepth).HasTile ||
                input.Cell(x + width, y + BankDepth).WallType != 0)) y++;
            CarveOasis((x, y), width);
            if (region.OasisPositions.Count < MaxOases)
                region.OasisPositions.Add((new GlobalTilePosition(checked(input.RegionOriginX + x), y), width));
            break;
        }

        void CarveOasis((int X, int Y) center, int width)
        {
            int radius = width / 2;
            int right = Math.Min(settings.Width, center.X + width * 3);
            int top = Math.Max(0, center.Y - OasisHeight * 4);
            int bottom = Math.Min(settings.Height, center.Y + OasisHeight * 3);
            for (int x = Math.Max(0, center.X - width * 3); x < right; x++)
            {
                double dx = Math.Abs(x - center.X) * HorizontalScale;
                double factor = (1.0 - (double)Math.Abs(x - center.X) / (right - center.X)) * 2.3;
                factor *= factor;
                factor *= factor;
                for (int y = top; y < bottom; y++)
                {
                    double dy = Math.Abs(y - center.Y) * VerticalScale;
                    // 包围盒中的每格都抽一次半径，包括完全不写入的格子。
                    double limit = radius * (0.53 + random.NextDouble() * 0.04);
                    TileSnapshot tile = input.Cell(x, y);
                    if (dx * dx + dy * dy < limit * limit)
                    {
                        if (y == center.Y + 1) tile.LiquidAmount = 127;
                        else if (y > center.Y + 1) tile.LiquidAmount = byte.MaxValue;
                        if (tile.LiquidType == LiquidID.Lava) tile.LiquidType = (ushort)LiquidID.Water;
                        tile.HasTile = false;
                    }
                    else if (y < center.Y && dx < limit + Math.Abs(y - center.Y) * 3 * factor && tile.TileType == TileID.Sand)
                        tile.HasTile = false;
                    else if (y >= center.Y && dx < limit + Math.Abs(y - center.Y) * factor && tile.WallType == 0)
                    {
                        if (!tile.HasTile || tile.TileType == TileID.Traps || !RegionalTerrain.SolidGenerationMaterial(tile.TileType))
                            tile.TileType = TileID.Sand;
                        tile.HasTile = true;
                        tile.Slope = 0;
                        tile.HalfBlock = false;
                    }
                    else continue;
                    input.Cell(x, y, true) = tile;
                }
            }

            double outerLimit = radius * 0.5700000000000001;
            for (int x = center.X - width * 2; x < center.X + width * 2; x++)
            {
                double dx = Math.Abs(x - center.X) * HorizontalScale;
                for (int y = center.Y + OasisHeight * 2; y >= center.Y; y--)
                {
                    double dy = Math.Abs(y - center.Y) * VerticalScale;
                    if (dx * dx + dy * dy <= outerLimit * outerLimit) continue;
                    ref readonly TileSnapshot gap = ref input.Cell(x, y);
                    if (gap.HasTile || gap.WallType != 0) continue;
                    int rightEdge = SupportEdge((x, y), 1);
                    if (rightEdge < 0) continue;
                    int leftEdge = SupportEdge((x, y), -1);
                    if (leftEdge < 0) continue;
                    int lift = 0;
                    for (int col = leftEdge + 1; col < rightEdge; col++)
                    {
                        if (rightEdge - leftEdge > 5 && random.Next(5) == 0) lift = random.Next(5, 10);
                        ref TileSnapshot baseTile = ref input.Cell(col, y, true);
                        baseTile.HasTile = true;
                        baseTile.TileType = TileID.Sand;
                        if (lift <= 0) continue;
                        lift--;
                        ref TileSnapshot cap = ref input.Cell(col, y - 1, true);
                        cap.HasTile = true;
                        cap.TileType = TileID.Sand;
                    }
                }
            }
        }

        int SupportEdge((int X, int Y) start, int direction)
        {
            int edge = -1;
            for (int step = 0; step <= SupportReach; step++)
            {
                int x = start.X + step * direction;
                ref readonly TileSnapshot ground = ref input.Cell(x, start.Y + 1);
                if (!ground.HasTile || !IsOasisSolid(ground.TileType)) break;
                ref readonly TileSnapshot tile = ref input.Cell(x, start.Y);
                if (tile.WallType != 0) break;
                if (!tile.HasTile) continue;
                if (IsOasisSolid(tile.TileType)) edge = x;
                break;
            }
            return edge;
        }
    }

    private static bool IsOasisSolid(ushort type)
    {
        // 丛林宝箱阶段关闭了机关砖。遮挡和支撑还要计入仅顶部实心的图格。
        return type switch
        {
            TileID.Traps => false,
            TileID.Platforms or TileID.MetalBars or TileID.PlanterBox => true,
            TileID.TeamBlockRedPlatform => true,
            >= TileID.TeamBlockGreenPlatform and <= TileID.TeamBlockWhitePlatform => true,
            _ => RegionalTerrain.SolidGenerationMaterial(type)
        };
    }
}
