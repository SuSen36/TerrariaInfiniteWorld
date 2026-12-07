using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal readonly List<(StructureType Type, int X, int Y, Rectangle Bounds)> PlacedStructures = new();
        private Rectangle _structureBounds;

        private ref TileSnapshot StructureTile(int x, int y)
        {
            if (!_structureBounds.Contains(x, y))
            {
                int left = Math.Min(x, _structureBounds.Left), top = Math.Min(y, _structureBounds.Top);
                int right = Math.Max(x + 1, _structureBounds.Right), bottom = Math.Max(y + 1, _structureBounds.Bottom);
                _structureBounds = Rectangle.FromLTRB(left, top, right, bottom);
            }
            return ref Cell(x, y, true);
        }

        private bool TreeSolid(int x, int y) => SolidCell(x, y) && (!_placingCaveHouses || !NonSolidAtCaveStage(Cell(x, y).TileType)) && (!_treePassageOpen || Cell(x, y).TileType != 48);

        private bool StructureSupport(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            bool crackedDungeonBrick = _version == ChunkGenerator.RegionalDungeonVersion && _crackedType != 0 && tile.TileType == _crackedType;
            bool solid = !crackedDungeonBrick && (!_placingCaveHouses || !NonSolidAtCaveStage(tile.TileType)) && (SolidGenerationMaterial(tile.TileType) || _settings.StructureRules.IsPlatform(tile.TileType));
            return tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0 && solid && (!_treePassageOpen || tile.TileType != 48);
        }

        private bool NearbyChestExclusion(int x, int y)
        {
            bool blocked = false;
            for (int col = x - 20; col <= x + 20 && !blocked; col++)
                for (int row = y - 20; row <= y + 20; row++)
                {
                    ref TileSnapshot tile = ref Cell(col, row);
                    if (!tile.HasTile || tile.TileType is not (53 or 147 or 59)) continue;
                    blocked = true;
                    break;
                }
            return blocked;
        }

        private void FrameStructureNeighbors(int x, int y)
        {
            FramingStructureObjects = true;
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++) Frame(col, row, col == x && row == y);
            FramingStructureObjects = false;
        }

        private void PlaceStructureObject(int x, int y, ushort type, int style = 0)
        {
            ref TileSnapshot anchor = ref Cell(x, y);
            if (!anchor.HasTile && TileID.Sets.ResetsHalfBrickPlacementAttempt[type])
            {
                ref TileSnapshot placed = ref StructureTile(x, y);
                placed.HalfBlock = false;
                placed.FrameX = placed.FrameY = 0;
            }
            if (anchor.HasTile) return;
            int width = type is 187 or 304 ? 3 : 1;
            int height = type switch { 10 or 91 or 304 => 3, 15 or 187 => 2, 19 => 1, _ => throw new ArgumentOutOfRangeException(nameof(type)) };
            int left = width == 3 ? x - 1 : x;
            int top = type == 91 ? y : y - height + 1;
            if (type == TileID.ClosedDoor && (Cell(x, y - 1).HasTile || Cell(x, y - 2).HasTile || !StructureSupport(x, y - 3)))
            {
                if (Cell(x, y + 1).HasTile || Cell(x, y + 2).HasTile || !StructureSupport(x, y + 3)) return;
                top = y;
            }
            bool valid = true;
            for (int col = left; col < left + width; col++)
            {
                for (int row = top; row < top + height; row++) valid &= !Cell(col, row).HasTile;
                if (type != 19 && type != 91) valid &= StructureSupport(col, top + height);
                if (type is 10 or 91) valid &= StructureSupport(col, top - 1);
            }
            if (valid)
            {
                for (int col = left; col < left + width; col++)
                    for (int row = top; row < top + height; row++)
                    {
                        ref TileSnapshot tile = ref StructureTile(col, row);
                        tile.HasTile = true;
                        tile.TileType = type;
                        if (type != 19)
                            tile.FrameX = (short)(type switch { 10 => style / 36 * 54 + _random.Next(3) * 18, 91 => style * 18, 187 => style * 54 + (col - left) * 18, _ => (col - left) * 18 });
                        tile.FrameY = (short)((row - top) * 18 + (type switch { 10 => style % 36 * 54, 15 => style * 40, 19 => style * 18, _ => 0 }));
                    }
            }
            if (type != 19) FrameStructureNeighbors(x, y);
            if (Cell(x, y).HasTile)
            {
                if (_settings.StructureRules.BlocksWaterDrawing(type)) SquareWallFrame(x, y);
                FrameStructureNeighbors(x, y);
            }
        }

        private void PlaceStructurePile(int x, int y, int style, int rowStyle, ushort type)
        {
            int width = rowStyle == 1 ? 2 : 1;
            bool valid = Cell(x, y).LiquidKind != LiquidKind.Lava;
            for (int col = x; col < x + width; col++) valid &= !Cell(col, y).HasTile && StructureSupport(col, y + 1);
            if (valid)
                for (int offset = 0; offset < width; offset++)
                {
                    ref TileSnapshot tile = ref StructureTile(x + offset, y);
                    tile.HasTile = true;
                    tile.TileType = type;
                    tile.FrameX = (short)((style * width + offset) * 18);
                    tile.FrameY = (short)(rowStyle * 18);
                }
        }

        private void PlaceStructurePot(int x, int y, ushort type, int style)
        {
            bool valid = !(_settings.Remix && x > _settings.Width * 0.48 && x < _settings.Width * 0.52 && y > _settings.Height - 220);
            for (int col = x; col < x + 2; col++)
                valid &= !Cell(col, y - 1).HasTile && !Cell(col, y).HasTile && StructureSupport(col, y + 1);
            if (valid)
            {
                int frame = _random.Next(3) * 36;
                for (int dx = 0; dx < 2; dx++)
                    for (int dy = 0; dy < 2; dy++)
                    {
                        ref TileSnapshot tile = ref StructureTile(x + dx, y - 1 + dy);
                        tile.HasTile = true;
                        tile.TileType = type;
                        tile.FrameX = (short)(frame + dx * 18);
                        tile.FrameY = (short)(style * 36 + dy * 18);
                        tile.HalfBlock = false;
                    }
            }
        }
    }
}
