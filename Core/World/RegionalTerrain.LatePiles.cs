using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal bool FramingPiles { get; set; }
        private bool _destroyingPile;

        internal void FramePileSquare(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                    SmoothFrame(col, row, col == x && row == y);
        }

        private void CheckLargePile(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int style = part.FrameX / 54;
            int left = x - part.FrameX % 54 / 18;
            int top = y - part.FrameY % 36 / 18;
            int height = part.TileType == 14 && style == 25 ? 1 : 2;
            bool valid = true;
            bool grass = false;
            for (int col = left; col < left + 3; col++)
            {
                TileSnapshot ground = Cell(col, top + height);
                ushort floor = ground.TileType;
                valid &= PileFloor(ground);
                grass |= floor is 2 or 477 or 492;
                valid &= (part.TileType, style) switch
                {
                    (186, >= 26 and <= 31) => TileID.Sets.Snow[floor] || TileID.Sets.Conversion.Ice[floor] || floor is 162 or 224,
                    (186, >= 32 and <= 34) => TileID.Sets.Mud[floor] || floor == 70,
                    (187, <= 5) => TileID.Sets.Mud[floor] || floor is 60 or 226,
                    (187, >= 6 and <= 8) => floor is 57 or 58 or 75 or 76,
                    (187, >= 29 and <= 34) => TileID.Sets.Conversion.Sand[floor] || TileID.Sets.Conversion.HardenedSand[floor] || TileID.Sets.Conversion.Sandstone[floor],
                    _ => true
                };
                for (int row = top; row < top + height; row++)
                {
                    TileSnapshot other = Cell(col, row);
                    valid &= other.HasTile && other.TileType == part.TileType && other.FrameX == style * 54 + (col - left) * 18 && other.FrameY == (row - top) * 18 + part.FrameY / 36 * 36;
                }
            }
            if (!_destroyingPile && part.TileType == 187 && style is >= 14 and <= 16 && !grass)
                for (int col = left; col < left + 3; col++)
                    for (int row = top; row < top + 2; row++)
                    {
                        ref TileSnapshot other = ref Cell(col, row, true);
                        other.FrameX -= 378;
                        other.TileType = 186;
                    }
            if (!_destroyingPile && !valid)
            {
                _destroyingPile = true;
                for (int col = left; col < left + 3; col++)
                    for (int row = top; row < top + 3; row++)
                    {
                        TileSnapshot old = Cell(col, row);
                        if (!old.HasTile || old.TileType != part.TileType) continue;
                        KillPileNeighbor(col, row);
                    }
                if (_version == ChunkGenerator.RegionalSettleLiquidsAgainVersion && part.TileType == 186 && part.FrameX is >= 864 and <= 1170)
                {
                    // Check3x2 在建图期仍计算钱币堆掉落的数量。
                    if (part.FrameX <= 954)
                    {
                        for (int amount = 20; amount <= 40; amount += 10) _random.Next(amount, 100);
                        for (int amount = 20; amount <= 40; amount += 10)
                            if (_random.Next(3) != 0) _random.Next(amount, 100);
                        for (int chance = 2; chance <= 5; chance++)
                            for (int amount = 20; amount <= 40; amount += 10)
                                if (_random.Next(chance) == 0) _random.Next(amount, 100);
                    }
                    else
                    {
                        int scale = part.FrameX <= 1062 ? 10 : 1;
                        int limit = scale == 10 ? 100 : 7;
                        _random.Next(scale, limit);
                        for (int chance = 2; chance <= 5; chance++)
                            if (_random.Next(chance) == 0) _random.Next(chance * scale, limit);
                    }
                }
                _destroyingPile = false;
                for (int col = left - 1; col < left + 4; col++)
                    for (int row = top - 1; row < top + 4; row++) SmoothFrame(col, row);
            }
        }

        private bool PileFloor(TileSnapshot ground) => ground.HasTile && !ground.Inactive && !ground.HalfBlock &&
            ((_latePassSolid?[ground.TileType] ?? LateSolid(ground.TileType)) || _settings.StructureRules.IsSolidTop(ground.TileType)) &&
            (ground.Slope is not (1 or 2) || TileID.Sets.Platforms[ground.TileType] && ground.FrameX / 18 is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);

        internal void KillPileNeighbor(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y, true);
            tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
            tile.TileType = tile.TileFrameNumber = tile.TileColor = tile.Slope = 0;
            tile.FrameX = tile.FrameY = -1;
            FramePileSquare(x, y);
        }

        internal void FramePileObject(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int type = part.TileType;
            if (type is 14 or 186 or 187 && !_destroyingPile) CheckLargePile(x, y);
            else if (type == 178) FrameExposedGem(x, y);
            else if (type == 165) CheckStoneDecoration(x, y);
            else if (type is 484 or 485 && !_destroyingPile) CheckUnderworldDesertObject(x, y);
            else if (type == 135 && !PileFloor(Cell(x, y + 1))) KillPileNeighbor(x, y);
            else if (type == 19) FrameHellNeighbor(x, y, 0);
            else if (type == 443 && !_destroyingPile) FramePileGeyser(x, y);
            else if (type == 15 && !_destroyingPile)
            {
                int styleY = part.FrameY / 40 * 40, top = part.FrameY % 40 == 18 ? y - 1 : y;
                TileSnapshot upper = Cell(x, top), lower = Cell(x, top + 1), floor = Cell(x, top + 2);
                bool intact = upper.TileType == type && lower.TileType == type && upper.FrameY == styleY && lower.FrameY == styleY + 18;
                if (!intact || !PileFloor(floor) && !_settings.StructureRules.IsPlatform(floor.TileType))
                {
                    _destroyingPile = true;
                    if (upper.HasTile && upper.TileType == type) KillPileNeighbor(x, top);
                    if (lower.HasTile && lower.TileType == type) KillPileNeighbor(x, top + 1);
                    _destroyingPile = false;
                }
            }
            else if (type is 12 or 639 && !_destroyingPile)
            {
                int left = part.FrameX is 0 or 36 ? x : x - 1, top = part.FrameY == 0 ? y : y - 1;
                bool intact = PileFloor(Cell(left, top + 2)) && PileFloor(Cell(left + 1, top + 2));
                for (int index = 0; intact && index < 4; index++)
                {
                    TileSnapshot cell = Cell(left + index / 2, top + index % 2);
                    intact = cell.HasTile && !cell.Inactive && cell.TileType == type;
                }
                if (!intact)
                {
                    _destroyingPile = true;
                    for (int index = 0; index < 4; index++)
                    {
                        int col = left + index / 2, row = top + index % 2;
                        TileSnapshot cell = Cell(col, row);
                        if (cell.HasTile && cell.TileType == type) KillPileNeighbor(col, row);
                    }
                    _destroyingPile = false;
                }
            }
            else if (type is 240 or 440 && !_destroyingPile)
            {
                int left = x - part.FrameX / 18 % 3, top = y - part.FrameY / 18 % 3;
                int frameX = part.FrameX / 54 * 54, frameY = part.FrameY / 54 * 54;
                bool intact = true;
                for (int dx = 0; dx < 3 && intact; dx++)
                    for (int dy = 0; dy < 3 && intact; dy++)
                    {
                        TileSnapshot cell = Cell(left + dx, top + dy);
                        intact = cell.HasTile && cell.TileType == type && cell.WallType != 0 &&
                            cell.FrameX == frameX + dx * 18 && cell.FrameY == frameY + dy * 18;
                    }
                if (!intact)
                {
                    _destroyingPile = true;
                    for (int index = 0; index < 9; index++)
                    {
                        int col = left + index / 3, row = top + index % 3;
                        TileSnapshot cell = Cell(col, row);
                        if (cell.HasTile && cell.TileType == type) KillPileNeighbor(col, row);
                    }
                    _destroyingPile = false;
                }
            }
            else if (type is 10 or 28 or 105 && !_destroyingPile)
            {
                int width = type == 10 ? 1 : 2;
                int height = type == 28 ? 2 : 3;
                int left = x - part.FrameX / 18 % width;
                int top = y - Cell(left, y).FrameY / 18 % height;
                short referenceX = Cell(left, y).FrameX;
                int referenceY = Cell(left, y).FrameY / (height * 18) * height * 18;
                bool valid = type != 10 || LateSupport(left, top - 1) && !_settings.StructureRules.IsSolidTop(Cell(left, top - 1).TileType);
                for (int col = left; col < left + width; col++)
                {
                    TileSnapshot ground = Cell(col, top + height);
                    valid &= type == 105 ? PileFloor(ground) : LateSupport(col, top + height) && (type != 10 || !_settings.StructureRules.IsSolidTop(ground.TileType));
                    for (int row = top; row < top + height; row++)
                    {
                        TileSnapshot cell = Cell(col, row);
                        valid &= cell.HasTile && cell.TileType == type && (type == 10 || cell.FrameY == referenceY + (row - top) * 18 &&
                            (type == 28 ? cell.FrameX / 18 % 2 == col - left : cell.FrameX == referenceX + (col - left) * 18));
                    }
                }
                if (!valid)
                {
                    _destroyingPile = true;
                    for (int k = 0; k < width * height; k++)
                    {
                        int col = left + (type == 105 ? k % width : k / height);
                        int row = top + (type == 105 ? k / width : k % height);
                        TileSnapshot cell = Cell(col, row);
                        if (cell.HasTile && (type == 10 || cell.TileType == type)) KillPileNeighbor(col, row);
                    }
                    _destroyingPile = false;
                }
            }
        }

        private void FramePileGeyser(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int style = part.FrameX / 36;
            int left = x - part.FrameX / 18 % 2;
            bool intact = true, floor = true, ceiling = true;
            for (int col = left; col < left + 2; col++)
            {
                TileSnapshot cell = Cell(col, y), below = Cell(col, y + 1), above = Cell(col, y - 1);
                intact &= cell.HasTile && cell.TileType == 443 && cell.FrameY == 0 && cell.FrameX == style * 36 + (col - left) * 18;
                bool flat = LateSolid(below.TileType) && !_settings.StructureRules.IsSolidTop(below.TileType);
                int variant = below.FrameX / 18;
                bool top = TileID.Sets.Platforms[below.TileType] ? !below.HalfBlock && variant is >= 0 and <= 7 || variant is >= 12 and <= 16 or 25 or 26 : LateSolid(below.TileType) && _settings.StructureRules.IsSolidTop(below.TileType);
                floor &= below.HasTile && !below.Inactive && (flat && (!below.HalfBlock && below.Slope == 0 && _settings.StructureRules.AllowsAttachment(below.TileType) || below.Slope is 3 or 4) || top);
                ceiling &= above.HasTile && !above.Inactive && !TileID.Sets.NotReallySolid[above.TileType] && above.Slope is not (3 or 4) &&
                    (LateSolid(above.TileType) && !_settings.StructureRules.IsSolidTop(above.TileType) || above.HalfBlock || above.Slope is 1 or 2);
            }
            if (intact && (floor || ceiling))
            {
                int frame = floor ? style / 2 * 36 : (style - 2) / 2 * 36 + 72;
                for (int col = left; col < left + 2; col++) Cell(col, y, true).FrameX = (short)(frame + (col - left) * 18);
            }
            else
            {
                _destroyingPile = true;
                for (int col = left; col < left + 2; col++)
                    if (Cell(col, y).HasTile && Cell(col, y).TileType == 443) KillPileNeighbor(col, y);
                _destroyingPile = false;
                for (int col = left - 1; col <= left + 2; col++)
                    for (int row = y - 1; row <= y + 1; row++) SmoothFrame(col, row);
            }
        }
    }
}
