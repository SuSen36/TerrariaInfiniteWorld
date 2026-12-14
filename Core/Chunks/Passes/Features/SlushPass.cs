using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>按雪区逐行范围与相邻植被转换泥、淤泥与石块。</summary>
public sealed class SlushPass : ChunkGenPass
{
    private const int GrowthRadius = 3;

    public SlushPass()
        : base("Slush", 0.5f,
            category: PassCategory.TerrainShape,
            readScope: PassReadScope.GlobalLogicalWorld,
            writeScope: PassWriteScope.TargetChunkOnly,
            randomMode: PassRandomMode.CoordinateSeeded)
    {
    }

    public override void Apply(ChunkGenContext ctx)
    {
        RegionalTerrain.RegionalSnow snow = ctx.Region.Snow;
        int left = ctx.RegionStartX;
        int top = ctx.ChunkStartY;
        int width = ctx.Geometry.Width, height = ctx.Geometry.Height;
        TileSnapshot[] tiles = ctx.Chunk.GenerationTiles;
        for (int y = Math.Max(top, snow.Top); y < Math.Min(top + height, snow.Bottom); y++)
        {
            (int first, int end) = snow.Row(y);
            for (int x = Math.Max(first, left); x < Math.Min(end, left + width); x++)
            {
                int index = (y - top) * width + x - left;
                ushort type = tiles[index].TileType;
                // 母本也转换未激活格的底层类型。雪泥和冰不会改变植被判定。
                if (type == TileID.Stone) tiles[index].TileType = TileID.IceBlock;
                else if (type == TileID.Silt || type == TileID.Mud && !HasGrowth(x, y)) tiles[index].TileType = TileID.Slush;
            }
        }

        bool HasGrowth(int x, int y)
        {
            bool found = false;
            TerrainRegionSettings settings = ctx.Region.Settings;
            for (int col = Math.Max(0, x - GrowthRadius); !found && col <= Math.Min(settings.Width - 1, x + GrowthRadius); col++)
            {
                for (int row = Math.Max(0, y - GrowthRadius); row <= Math.Min(settings.Height - 1, y + GrowthRadius); row++)
                {
                    int dx = col - left, dy = row - top;
                    ushort type = (uint)dx < width && (uint)dy < height
                        ? tiles[dy * width + dx].TileType
                        : ctx.Region.ReadSlushBorder(ctx, (col, row));
                    found = type is TileID.JungleGrass or TileID.MushroomGrass or TileID.MushroomPlants or TileID.MushroomTrees;
                    if (found) break;
                }
            }
            return found;
        }
    }

    internal static ushort[] CaptureBorder(TileSnapshot[] tiles, ChunkGeometry geometry)
    {
        ushort[] border = new ushort[tiles.Length];
        for (int x = 0; x < geometry.Width; x++)
        {
            int start = x * geometry.Height;
            bool outside = x < GrowthRadius || x >= geometry.Width - GrowthRadius;
            int end = outside ? geometry.Height : GrowthRadius;
            for (int y = 0; y < end; y++) border[start + y] = tiles[start + y].TileType;
            if (outside) continue;
            for (int y = geometry.Height - GrowthRadius; y < geometry.Height; y++) border[start + y] = tiles[start + y].TileType;
        }
        return border;
    }

    // 只在后续生成读取尚未交接的雪区块时补该块。植被读取可以跨边，转换不跨边。
    internal static void ApplyOwner(IRegionalPassContext input, ChunkCoord owner)
    {
        TerrainRegionSettings settings = input.Region.Settings;
        RegionalTerrain.RegionalSnow snow = input.Region.Snow;
        int start = checked((int)input.Geometry.GetChunkStartX(owner));
        int top = input.Geometry.GetChunkStartY(owner);
        for (int y = Math.Max(top, snow.Top); y < Math.Min(top + input.Geometry.Height, snow.Bottom); y++)
        {
            (int left, int right) = snow.Row(y);
            for (int x = Math.Max(start, left); x < Math.Min(right, start + input.Geometry.Width); x++)
            {
                ushort type = input.Cell(x, y).TileType;
                if (type == TileID.Stone) input.Cell(x, y, true).TileType = TileID.IceBlock;
                else if (type == TileID.Silt || type == TileID.Mud && !HasSlushGrowth(x, y)) input.Cell(x, y, true).TileType = TileID.Slush;
            }
        }

        bool HasSlushGrowth(int x, int y)
        {
            int colStart = Math.Max(0, x - GrowthRadius);
            int colEnd = Math.Min(settings.Width - 1, x + GrowthRadius);
            int rowStart = Math.Max(0, y - GrowthRadius);
            int rowEnd = Math.Min(settings.Height - 1, y + GrowthRadius);
            bool found = false;
            for (int col = colStart; !found && col <= colEnd; col++)
            {
                for (int row = rowStart; row <= rowEnd; row++)
                {
                    ushort type = input.Cell(col, row).TileType;
                    found = type is TileID.JungleGrass or TileID.MushroomGrass or TileID.MushroomPlants or TileID.MushroomTrees;
                    if (found) break;
                }
            }
            return found;
        }
    }
}
