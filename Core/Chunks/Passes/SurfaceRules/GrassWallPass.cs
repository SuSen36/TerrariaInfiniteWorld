using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class GrassWallPass : ChunkGenPass
{
    internal const int DirtCountLimit = 3500;
    private const int WallSpreadLimit = 5000;
    private const int CountMargin = 50;
    private const int DecorationMargin = 5;
    private const int SurfaceInset = 10;
    private const int CardinalLinkCount = 4;
    private static readonly (int X, int Y)[] DirtLinks =
    {
        (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1), (-2, 0), (2, 0)
    };

    public GrassWallPass()
        : base("Grass Wall", 0.5f,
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
            input = (ILateGrowthContext)region.FeatureInput(ctx, ChunkGenerator.RegionalGrassWallVersion);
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
        int surface = region.WorldLayers.Surface;
        int countRight = settings.Width - CountMargin, countBottom = surface - SurfaceInset;
        int decorationRight = settings.Width - DecorationMargin, decorationBottom = surface - 1;
        int floodRight = settings.Width - 1, floodBottom = settings.Height - 1;
        Stack<(int X, int Y)> frontier = new();
        Queue<(int X, int Y)> pending = new();
        HashSet<(int X, int Y)> visited = new();
        int count = region.CaveCounts.Count;

        for (int x = CountMargin; x < countRight; x++)
        for (int y = 0; y < countBottom; y++)
        {
            // 首轮对所有位置取随机数，候选筛选必须在抽样之后。
            if (random.Next(4) != 0) continue;
            ref readonly TileSnapshot tile = ref input.Cell(x, y);
            if (!tile.HasTile || tile.TileType != TileID.Grass || tile.WallType is not (2 or 63)) continue;

            bool exposed = false;
            (int X, int Y) start = (-1, -1);
            for (int col = x - 1; col <= x + 1; col++)
            for (int row = y - 1; row <= y + 1; row++)
            {
                ushort wall = input.Cell(col, row).WallType;
                if (wall is not (0 or 2 or 15) || input.DecorationSolid(col, row)) continue;
                if (wall == 0) exposed = true;
                else start = (col, row);
            }
            if (!exposed || start.X < 0) continue;

            count = CountDirt(start);
            if (count < DirtCountLimit)
            {
                ushort wall = (ushort)(settings.DontStarve && random.Next(3) != 0 ? 62 : 63);
                SpreadWall(start, wall);
            }
        }

        for (int x = DecorationMargin; x < decorationRight; x++)
        for (int y = SurfaceInset; y < decorationBottom; y++)
        {
            ref readonly TileSnapshot tile = ref input.Cell(x, y);
            if (tile.WallType == 63 && random.Next(10) == 0) input.Cell(x, y, true).WallType = 65;
            if (!tile.HasTile || tile.TileType != TileID.Dirt) continue;

            bool grassy = false;
            for (int col = x - 1; col <= x + 1 && !grassy; col++)
            for (int row = y - 1; row <= y + 1; row++)
            {
                if (input.Cell(col, row).WallType is not (63 or 65)) continue;
                grassy = true;
                break;
            }
            if (grassy) input.SpreadGrass(x, y, TileID.Dirt, TileID.Grass);
        }
        region.GrassWallCount = (count, DirtCountLimit);

        int CountDirt((int X, int Y) start)
        {
            frontier.Clear();
            visited.Clear();
            frontier.Push(start);
            int dirtCount = 0;
            while (dirtCount < DirtCountLimit && frontier.TryPop(out (int X, int Y) next))
            {
                (int x, int y) = next;
                if (x <= 1 || x >= floodRight || y <= 1 || y >= floodBottom)
                {
                    dirtCount = DirtCountLimit;
                    break;
                }
                // 深度优先在出栈时登记，保留先遇到禁区还是计数上限的原顺序。
                if (!visited.Add(next)) continue;
                ref readonly TileSnapshot tile = ref input.Cell(x, y);
                if (tile.HasTile && tile.TileType is 147 or 161 || tile.WallType is 244 or 83 or 3 or 187 or 216)
                {
                    dirtCount = DirtCountLimit;
                    break;
                }
                if (tile.WallType is not (2 or 59) || input.DecorationSolid(x, y)) continue;

                dirtCount++;
                for (int i = DirtLinks.Length - 1; i >= 0; i--)
                    frontier.Push((x + DirtLinks[i].X, y + DirtLinks[i].Y));
            }
            return dirtCount;
        }

        void SpreadWall((int X, int Y) start, ushort wall)
        {
            bool stopsAtAir = settings.DecorationRules.WallSpreadStopsAtAir[wall];
            int linkCount = stopsAtAir ? DirtLinks.Length : CardinalLinkCount;
            pending.Clear();
            visited.Clear();
            if (start.X >= 1 && start.X < floodRight && start.Y >= 1 && start.Y < floodBottom)
            {
                visited.Add(start);
                pending.Enqueue(start);
            }
            int spreadCount = 0;
            while (pending.TryDequeue(out (int X, int Y) next))
            {
                (int x, int y) = next;
                ushort currentWall = input.Cell(x, y).WallType;
                if (currentWall == wall || settings.DecorationRules.ProtectedWalls[currentWall]) continue;
                if (!input.DecorationSolid(x, y))
                {
                    if (stopsAtAir && currentWall == 0 || ++spreadCount >= WallSpreadLimit) continue;
                    // 广度优先只保留每格首次入队的位置，限额内的写入顺序不变。
                    for (int i = 0; i < linkCount; i++)
                    {
                        (int col, int row) = (x + DirtLinks[i].X, y + DirtLinks[i].Y);
                        if (col < 1 || col >= floodRight || row < 1 || row >= floodBottom || !visited.Add((col, row))) continue;
                        pending.Enqueue((col, row));
                    }
                }
                input.Cell(x, y, true).WallType = wall;
            }
        }
    }
}
