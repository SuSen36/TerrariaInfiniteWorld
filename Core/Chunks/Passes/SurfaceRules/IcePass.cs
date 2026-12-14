using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

public sealed class IcePass : ChunkGenPass
{
    private const int SideMargin = 10;
    private const int MinRow = 10;
    private const int ScanBottomSlack = 100;
    private const int DescentBottomSlack = 50;

    public IcePass()
        : base("Ice", 0.5f,
            category: PassCategory.TerrainShape,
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
            input = region.FeatureInput(ctx, ChunkGenerator.RegionalIceVersion);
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
        TerrainRegionSettings settings = input.Region.Settings;
        int surface = input.Region.WorldLayers.Surface;
        int scanRight = settings.Width - SideMargin;
        int scanBottom = settings.Height - ScanBottomSlack;
        int descentBottom = settings.Height - DescentBottomSlack;
        int skippedColumn = -1;
        int nextCandidate = 0;
        foreach ((int x, int y) in input.CurrentWetCells())
        {
            if (x < SideMargin || x >= scanRight || y < surface || y >= scanBottom ||
                x == skippedColumn && y < nextCandidate) continue;
            ref readonly TileSnapshot start = ref input.Cell(x, y);
            if (start.HasTile || start.LiquidAmount == 0 || start.LiquidType == LiquidID.Lava && !settings.Remix) continue;

            int floor = y + 1;
            bool icyFloor = false;
            while (floor <= descentBottom)
            {
                ReadOnlySpan<TileSnapshot> column = input.ReadStoneColumn(x, floor, descentBottom - floor + 1);
                int offset = 0;
                while (offset < column.Length && !column[offset].HasTile && column[offset].LiquidAmount != 0) offset++;
                floor += offset;
                if (offset == column.Length) continue;
                icyFloor = column[offset].TileType is TileID.SnowBlock or TileID.IceBlock;
                break;
            }

            // 母本按列、行升序。没有写入时，同一液柱内的后续入口仍会读到相同的底和水面。
            skippedColumn = x;
            nextCandidate = floor;
            if (!icyFloor) continue;

            // 从入口到托层前一格已经确认全是液体，回溯只需读取入口以上的图格。
            int above = y - 1;
            while (above >= MinRow && input.Cell(x, above).LiquidAmount != 0) above--;
            int row = above + 1;
            if (above < MinRow || input.Cell(x, above).HasTile || input.Cell(x, row).HasTile) continue;

            for (int direction = -1; direction <= 1; direction += 2)
            {
                int col = direction < 0 ? x : x + 1;
                while (col + direction >= 0 && col + direction < settings.Width)
                {
                    ref readonly TileSnapshot wet = ref input.Cell(col, row);
                    if (wet.HasTile || wet.LiquidAmount == 0) break;
                    ref readonly TileSnapshot air = ref input.Cell(col, above);
                    if (air.LiquidAmount != 0 || air.HasTile || input.Cell(col + direction, row).HalfBlock) break;

                    ref TileSnapshot ice = ref input.Cell(col, row, true);
                    ice.HalfBlock = false;
                    ice.FrameX = ice.FrameY = 0;
                    ice.HasTile = true;
                    ice.TileType = TileID.BreakableIce;
                    input.FrameJungleNeighbors(col, row);
                    nextCandidate = y + 1;
                    col += direction;
                }
            }
        }
    }
}
