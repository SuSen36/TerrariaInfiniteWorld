using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal void FrameDecorationGem(int x, int y)
        {
            int variant = _random.Next(3) * 18;
            TileSnapshot above = Cell(x, y - 1), below = Cell(x, y + 1), left = Cell(x - 1, y), right = Cell(x + 1, y);
            int start = -1;
            if (Attached(below) && !below.HalfBlock && below.Slope is not (1 or 2)) start = 0;
            else if (Attached(left) && !left.HalfBlock && left.Slope is not (1 or 3) && !_settings.DecorationRules.IsClosedDoor(left.TileType)) start = 108;
            else if (Attached(right) && !right.HalfBlock && right.Slope is not (2 or 4) && !_settings.DecorationRules.IsClosedDoor(right.TileType)) start = 162;
            else if (Attached(above) && above.Slope is not (3 or 4)) start = 54;
            int frame = Cell(x, y).FrameY;
            if (start < 0) KillDecorationTile(x, y);
            else if (frame < start || frame > start + 36) Cell(x, y, true).FrameY = (short)(start + variant);

            bool Attached(TileSnapshot tile) => tile.HasTile && !tile.Inactive && DecorationMaterialSolid(tile.TileType);
        }

        private bool DecorationMaterialSolid(ushort type)
        {
            if (_latePassSolid != null) return _latePassSolid[type] && !_settings.StructureRules.IsSolidTop(type);
            bool solid = type switch
            {
                190 or 192 or 225 => true,
                162 or 229 or 232 => false,
                56 when _settings.Good => false,
                _ => SolidGenerationMaterial(type)
            };
            return solid && (_region.DungeonState is not { } dungeon || type != dungeon.CrackedType);
        }

        private void FrameDecorationGeyser(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int style = part.FrameX / 36;
            int left = x - part.FrameX / 18 % 2;
            bool intact = true, floor = true, ceiling = true;
            for (int col = left; col <= left + 1; col++)
            {
                TileSnapshot segment = Cell(col, y), lower = Cell(col, y + 1), upper = Cell(col, y - 1);
                intact &= segment.HasTile && segment.TileType == 443 && segment.FrameX == style * 36 + (col - left) * 18 && segment.FrameY == 0;
                floor &= lower.HasTile && !lower.Inactive && (DecorationMaterialSolid(lower.TileType) && (!lower.HalfBlock && lower.Slope == 0 && _settings.StructureRules.AllowsAttachment(lower.TileType) || lower.Slope is 3 or 4) || _settings.DecorationRules.Platforms[lower.TileType] && ((!lower.HalfBlock && lower.FrameX / 18 <= 7) || lower.FrameX / 18 is >= 12 and <= 16 or >= 25 and <= 26) || _settings.DecorationRules.SolidTops[lower.TileType] && !_settings.DecorationRules.Platforms[lower.TileType]);
                ceiling &= upper.HasTile && !upper.Inactive && upper.Slope is not (3 or 4) && !_settings.DecorationRules.NotReallySolid[upper.TileType] && (DecorationMaterialSolid(upper.TileType) || upper.HalfBlock || upper.Slope is 1 or 2);
            }
            if (intact && (floor || ceiling))
            {
                int frame = floor ? style / 2 * 36 : (style - 2) / 2 * 36 + 72;
                for (int col = left; col <= left + 1; col++) Cell(col, y, true).FrameX = (short)(frame + (col - left) * 18);
            }
            else
            {
                for (int col = left; col <= left + 1; col++)
                    if (Cell(col, y).HasTile && Cell(col, y).TileType == 443) KillDecorationTile(col, y);
            }
        }
    }

    private abstract partial class RegionalTileField
    {
        protected void FrameDecorationMaterial(int x, int y, bool reset)
        {
            if (_smoothFrameTables == null)
            {
                _smoothFrameTables = BatchField.CreateSmoothFrameMaterials(_settings);
                _smoothFrameTables.Solid[137] = true;
                _smoothFrameTables.Solid[162] = _smoothFrameTables.Solid[229] = _smoothFrameTables.Solid[232] = false;
                if (_settings.Good) _smoothFrameTables.Solid[56] = false;
                if (_region.DungeonState is { } dungeon) _smoothFrameTables.Solid[dungeon.CrackedType] = false;
                if (this is BatchField { _latePassSolid: { } table }) Array.Copy(table, _smoothFrameTables.Solid, Math.Min(table.Length, _smoothFrameTables.Solid.Length));
            }
            SmoothFrame(x, y, reset);
        }
    }
}
