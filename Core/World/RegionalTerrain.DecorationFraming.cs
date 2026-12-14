using System;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        private static readonly byte[,] WallPhlebasVariants = { { 1, 3, 1 }, { 0, 2, 0 }, { 1, 1, 3 }, { 0, 0, 2 } };

        public void FrameGenerationWall(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
            {
                for (int row = y - 1; row <= y + 1; row++)
                {
                    if (col <= 0 || col >= _settings.Width - 1 || row <= 0 || row >= _settings.Height - 1) continue;
                    ref TileSnapshot t = ref Cell(col, row);
                    if (t.WallType == 0)
                    {
                        if (t.WallColor == 0 && !t.FullbrightWall && !t.InvisibleWall) continue;
                        Cell(col, row, true).WallColor = 0;
                        t.FullbrightWall = t.InvisibleWall = false;
                        continue;
                    }
                    int mask = (Connects(col, row - 1) ? 1 : 0) | (Connects(col - 1, row) ? 2 : 0) |
                        (Connects(col + 1, row) ? 4 : 0) | (Connects(col, row + 1) ? 8 : 0);
                    int variant = t.WallFrameBits & 3;
                    if (t.WallType is 146 or 147 or 167 or 179) variant = WallPhlebasVariants[row % 4, col % 3];
                    else if (t.WallType is 185 or 224 or 274 or (>= 323 and <= 330)) variant = (col & 1) + 2 * (row & 1);
                    else if (col == x && row == y)
                    {
                        variant = _random.Next(3);
                        if (t.WallType == 21 && _random.Next(2) == 0) variant = 2;
                    }
                    ushort bits = JungleField.DesertWallFrame(mask, col, row, variant);
                    if (t.WallFrameBits != bits) Cell(col, row, true).WallFrameBits = bits;
                }
            }

            bool Connects(int col, int row)
            {
                ref TileSnapshot near = ref Cell(col, row);
                return !near.InvisibleWall && (near.WallType != 0 || near.HasTile && near.TileType == 54);
            }
        }

        internal void FrameLateDecoration(int x, int y, int material)
        {
            if (material == 165) CheckTight(x, y);
            else if (material == 178) FrameDecorationGem(x, y);
            else if (material == 184) FrameLateMoss(x, y);
            else if (material == 185) LateGrowth.FrameSmallPile(this, (x, y));
            else if (!_destroyingPile) CheckLargePile(x, y);
        }

        private void FrameLateMoss(int x, int y)
        {
            int variant = _random.Next(3) * 18;
            for (int side = 0; side <= 4; side++)
            {
                if (side == 4) { KillDecorationTile(x, y); break; }
                TileSnapshot support = side switch { 0 => Cell(x, y + 1), 1 => Cell(x, y - 1), 2 => Cell(x - 1, y), _ => Cell(x + 1, y) };
                if (!support.HasTile || side == 0 && (support.HalfBlock || support.Slope is 1 or 2) || side == 1 && support.Slope is 3 or 4) continue;
                int color = support.TileType switch { 179 or 512 => 0, 180 or 513 => 1, 181 or 514 => 2, 182 or 515 => 3, 183 or 516 => 4, 381 or 517 => 5, 534 or 535 => 6, 536 or 537 => 7, 539 or 540 => 8, 625 or 626 => 9, 627 or 628 => 10, _ => -1 };
                if (color < 0) continue;
                ref TileSnapshot moss = ref Cell(x, y, true);
                moss.FrameX = (short)(22 * color);
                if (moss.FrameY < side * 54 || moss.FrameY > side * 54 + 36) moss.FrameY = (short)(side * 54 + variant);
                break;
            }
        }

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

        internal bool[]? _latePassSolid;
        public bool DestroyingPile { get => _destroyingPile; set => _destroyingPile = value; }
        public ReadOnlySpan<bool> GrowthSolidity => _latePassSolid;

        public bool DecorationSolid(int x, int y)
        {
            ref readonly TileSnapshot tile = ref Cell(x, y);
            return DecorationMaterialSolid(tile.TileType) && tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0;
        }

        public bool DecorationMaterialSolid(ushort type)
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

    internal abstract partial class RegionalTileField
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
