using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class MudCavesToGrassPass : ChunkGenPass
{
    internal const int ClumpLimit = 20;
    internal const byte SolidCell = 1, LavaCell = 2;
    private const int ScanMargin = 10, CounterMargin = 5;
    private const byte VisitedCell = 4, LargeCell = 8, ClearedCell = 16;

    public MudCavesToGrassPass(bool regional = false)
        : base("Mud Caves To Grass", 0.8f,
            category: regional ? PassCategory.TerrainShape : PassCategory.BiomeMaterial,
            readScope: regional ? PassReadScope.TargetPlusLocalNeighbor : PassReadScope.TargetChunkOnly,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: regional ? PassRandomMode.CoordinateSeeded : PassRandomMode.DeterministicHashApproximation)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        Apply((ctx.Region, ctx.Geometry, ctx.RegionOwner), (ctx.Chunk.GenerationTiles, 1, ctx.Geometry.Width));
    }

    internal static void Apply((RegionalTerrain Region, ChunkGeometry Geometry, ChunkCoord Owner) area,
        (TileSnapshot[] Tiles, int XStride, int YStride) output)
    {
        RegionalTerrain region = area.Region;
        ChunkGeometry geometry = area.Geometry;
        int ownerX = checked((int)geometry.GetChunkStartX(area.Owner)), ownerY = geometry.GetChunkStartY(area.Owner);
        int width = geometry.Width, height = geometry.Height;
        int worldWidth = region.Settings.Width, worldHeight = region.Settings.Height;
        bool bees = region.Settings.NotTheBees;
        (int firstRow, int endRow) = bees ? (0, height) : FindActiveRows((width, height), (output.Tiles, output.YStride));
        if (firstRow == endRow) return;

        // 20格邻带足以判定相连的小分量。蜂蜜种子还会改写空格的墙和液体。
        int left = Math.Max(0, ownerX - ClumpLimit), top = Math.Max(0, ownerY + firstRow - ClumpLimit);
        int right = Math.Min(worldWidth, ownerX + width + ClumpLimit);
        int bottom = Math.Min(worldHeight, ownerY + endRow + ClumpLimit);
        int stride = bottom - top + 2;
        byte[] input = new byte[(right - left + 2) * stride];
        Span<int> honeyEnds = bees ? stackalloc int[right - left] : Span<int>.Empty;
        int beeEnd = worldHeight - BeeBottomMargin;
        if (bees)
        {
            int inlandEnd = Math.Min(beeEnd, region.TerrainPassLayers.Lava + 3);
            int coastEnd = Math.Min(inlandEnd, region.WorldLayers.Rock + 1);
            for (int x = left; x < right; x++)
                honeyEnds[x - left] = x >= BeeHoneyCoast && x <= worldWidth - BeeHoneyCoast ? inlandEnd : coastEnd;
        }
        byte[]? choices = region.CopyMudGrassInput((geometry, area.Owner, left, top, right, bottom, input, stride), honeyEnds);
        MarkSmallClumps((input, stride, left, top, right, bottom), (worldWidth, worldHeight));

        int firstY = ownerY + firstRow, endY = Math.Min(ownerY + endRow, worldHeight);
        int grassTop = Math.Max(firstY, ScanMargin), grassBottom = Math.Min(endY, worldHeight - ScanMargin);
        int inputColumn = (ownerX - left + 1) * stride + firstY - top + 1;
        int outputColumn = firstRow * output.YStride;
        int choiceColumn = firstRow;
        for (int x = ownerX; x < ownerX + width; x++, inputColumn += stride, outputColumn += output.XStride, choiceColumn += height)
        {
            int cell = inputColumn, destination = outputColumn, choiceIndex = choiceColumn;
            bool grassColumn = x >= ScanMargin && x < worldWidth - ScanMargin;
            int honeyEnd = bees ? honeyEnds[x - left] : 0;
            for (int y = firstY; y < endY; y++, cell++, destination += output.YStride, choiceIndex++)
            {
                ref TileSnapshot tile = ref output.Tiles[destination];
                byte choice = choices != null && y < beeEnd ? choices[choiceIndex] : BeeSkip;
                if ((choice & BeeSkip) == 0)
                {
                    if (tile.HasTile && !tile.Inactive)
                    {
                        tile.TileType = tile.TileType switch
                        {
                            TileID.Dirt or TileID.Mud => TileID.Mud,
                            TileID.Grass => (choice & BeeDeep) != 0 ? MushroomGrass : TileID.JungleGrass,
                            >= 63 and <= 68 => CrispyHoney,
                            TileID.Sand when (choice & BeeSand) != 0 => HoneyBlock,
                            _ when (choice & BeeDeep) != 0 => CrispyHoney,
                            _ when (choice & BeeHive) != 0 => HiveMaterial,
                            _ => tile.TileType
                        };
                    }
                    if ((choice & BeeWall) != 0) tile.WallType = HiveWall;
                    if (y < honeyEnd && tile.LiquidAmount > 0) tile.LiquidType = (ushort)LiquidID.Honey;
                }

                if (grassColumn && y >= grassTop && y < grassBottom && tile.HasTile && tile.TileType == TileID.Mud && Exposed((input, stride), cell))
                {
                    tile.TileType = TileID.JungleGrass;
                    tile.TileColor = 0;
                    tile.InvisibleBlock = tile.FullbrightBlock = false;
                }
                // 草化后的类型和涂层仍留在被清掉的格中。暴露判定始终读取清块前的实心位。
                if ((input[cell] & ClearedCell) != 0) tile.HasTile = false;
            }
        }
    }

    private static (int First, int End) FindActiveRows((int Width, int Height) size, (TileSnapshot[] Tiles, int YStride) input)
    {
        int first = size.Height, end = size.Height;
        if (input.YStride == size.Width)
        {
            int from = 0, to = input.Tiles.Length - 1;
            while (from <= to && !input.Tiles[from].HasTile) from++;
            while (to >= from && !input.Tiles[to].HasTile) to--;
            if (from <= to) (first, end) = (from / size.Width, to / size.Width + 1);
        }
        else
        {
            end = 0;
            for (int x = 0, column = 0; x < size.Width && (first != 0 || end != size.Height); x++, column += size.Height)
            {
                int y = 0;
                while (y < first && !input.Tiles[column + y].HasTile) y++;
                first = y;

                y = size.Height - 1;
                while (y >= end && y >= first && !input.Tiles[column + y].HasTile) y--;
                if (y >= end && y >= first) end = y + 1;
            }
            if (end == 0) end = first;
        }
        return (first, end);
    }

    private static bool Exposed((byte[] Cells, int Stride) input, int center)
    {
        bool exposed = false;
        for (int column = center - input.Stride; column <= center + input.Stride; column += input.Stride)
        {
            byte above = input.Cells[column - 1], middle = input.Cells[column], below = input.Cells[column + 1];
            // 熔岩只否决当前列及之前的暴露，右侧仍可重新判定为空。
            if (((above | middle | below) & LavaCell) != 0) exposed = false;
            else if (((above & middle & below) & SolidCell) == 0) exposed = true;
        }
        return exposed;
    }

    private static void MarkSmallClumps((byte[] Cells, int Stride, int Left, int Top, int Right, int Bottom) input,
        (int Width, int Height) world)
    {
        // 小于20格的四连通分量至多延伸18格。从合格列段末端计数与从段首等价。
        Span<int> component = stackalloc int[ClumpLimit];
        ReadOnlySpan<int> offsets = stackalloc int[] { -input.Stride, input.Stride, -1, 1 };
        bool checkMargin = input.Left < CounterMargin || input.Right - 1 > world.Width - CounterMargin ||
            input.Top < CounterMargin || input.Bottom - 1 > world.Height - CounterMargin;
        int startY = Math.Max(input.Top, ScanMargin), endY = Math.Min(input.Bottom, world.Height - ScanMargin - 1);
        int startX = Math.Max(input.Left, ScanMargin), endX = Math.Min(input.Right, world.Width - ScanMargin);
        int column = (startX - input.Left + 1) * input.Stride + startY - input.Top + 1;
        for (int x = startX; x < endX; x++, column += input.Stride)
        {
            for (int cell = column, end = column + endY - startY; cell < end; cell++)
            {
                if ((input.Cells[cell] & ~LavaCell) != SolidCell) continue;
                if ((input.Cells[cell + 1] & SolidCell) != 0) continue;

                component[0] = cell;
                input.Cells[cell] |= VisitedCell;
                bool large = false;
                int count = 1;
                for (int i = 0; i < count && count < ClumpLimit && !large; i++)
                {
                    foreach (int offset in offsets)
                    {
                        int next = component[i] + offset;
                        byte flags = input.Cells[next];
                        if ((flags & (SolidCell | VisitedCell | ClearedCell)) != SolidCell) continue;
                        if (checkMargin)
                        {
                            int nextX = input.Left + next / input.Stride - 1;
                            int nextY = input.Top + next % input.Stride - 1;
                            if (nextX < CounterMargin || nextX > world.Width - CounterMargin ||
                                nextY < CounterMargin || nextY > world.Height - CounterMargin) continue;
                        }
                        if ((flags & LargeCell) != 0)
                        {
                            large = true;
                            break;
                        }
                        input.Cells[next] = (byte)(flags | VisitedCell);
                        component[count++] = next;
                        if (count == ClumpLimit) break;
                    }
                }
                byte result = large || count == ClumpLimit ? LargeCell : ClearedCell;
                for (int i = 0; i < count; i++)
                {
                    ref byte flags = ref input.Cells[component[i]];
                    flags = (byte)((flags & ~VisitedCell) | result);
                }
            }
        }
    }
}
