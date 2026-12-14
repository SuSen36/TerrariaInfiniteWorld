using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal (int X, int Y) LeftShellStart { get; set; }
        internal (int X, int Y) RightShellStart { get; set; }

        internal List<(int X, int Y)> OceanCaveTreasure { get; } = new();

        internal int JungleLootIndex { get; set; }

        private static bool BreaksForChest(ushort type) => type is 3 or 24 or 28 or 32 or 51 or 52 or 61 or 62 or 69 or 71 or 73 or 74 or 81 or 82 or 83 or 84 or 110 or 113 or 115 or 165 or 184 or 185 or 186 or 187 or 201 or 205 or 227 or 231 or 233 or 236 or 254 or 324 or 352 or 382 or 444 or 454 or 485 or 518 or 519 or 528 or 529 or 530 or 549 or 624 or 636 or 637 or 638 or 655;

        internal void ClearChestTile(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            if (tile.HasTile && SmoothCanKill(x, y))
            {
                Cell(x, y, true);
                ushort type = tile.TileType;
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.FrameX = tile.FrameY = -1;
                tile.Slope = tile.TileColor = tile.TileFrameNumber = 0;
                if (_settings.StructureRules.BlocksWaterDrawing(type)) SquareWallFrame(x, y);
                tile.TileType = 0;
                FrameStructureNeighbors(x, y);
            }
        }
    }
}
