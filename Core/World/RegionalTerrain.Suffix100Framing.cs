using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal interface ICoastalPlantRules
{
    bool CanGrowCactus(ushort type);
    bool SaplingStyle(int soil, ref int type, ref int style);
}

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private bool _coastalFrameEnabled, _breakingCoastalObject;

        private void PrepareCoastalFraming()
        {
            BatchField piles = _region._batch[ChunkGenerator.RegionalPilesVersion - ChunkGenerator.RegionalMarbleVersion]!;
            _lateInput = piles._lateInput;
            _lateSolid = (bool[])piles._lateSolid.Clone();
            for (int prior = ChunkGenerator.RegionalPilesVersion + 1; prior < _version; prior++)
                foreach ((ushort type, bool solid) in _region.SolidityChanges(prior)) _lateSolid[type] = solid;
            _smoothFrameTables = CreateSmoothFrameMaterials(_settings);
            Array.Copy(_lateSolid, _smoothFrameTables.Solid, _smoothFrameTables.Solid.Length);
            _coastalFrameEnabled = true;
        }

        private bool CoastalSolid(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            return tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0 && LateSolid(tile.TileType) && !_settings.StructureRules.IsSolidTop(tile.TileType);
        }

        internal bool FrameCoastalObject(int x, int y)
        {
            bool handled = _coastalFrameEnabled;
            if (handled)
            {
                ushort type = Cell(x, y).TileType;
                switch (type)
                {
                    case 80:
                        FrameCoastalCactus(x, y);
                        break;
                    case 81:
                        TileSnapshot baseTile = Cell(x, y + 1);
                        if (Cell(x, y - 1).HasTile || !baseTile.HasTile || !LateSolid(baseTile.TileType) || baseTile.HalfBlock || baseTile.Slope is 1 or 2) KillCoastalDecoration(x, y);
                        break;
                    case 324:
                    case 529:
                        if (!CoastalSupport(x, y + 1) || type == 529 && !TileID.Sets.Conversion.Sand[Cell(x, y + 1).TileType]) KillCoastalDecoration(x, y);
                        break;
                    case 27:
                    case 237:
                    case 530:
                        if (!_breakingCoastalObject) CheckCoastalFootprint(x, y);
                        break;
                    case 20:
                    case 590:
                    case 595:
                    case 615:
                        if (!_breakingCoastalObject) CheckCoastalSapling(x, y);
                        break;
                    case 3: case 24: case 61: case 71: case 73: case 74: case 110: case 113: case 201: case 637:
                        CheckCoastalGroundPlant(x, y);
                        break;
                    case 227:
                        TileSnapshot dye = Cell(x, y);
                        bool anchored = (dye.FrameX / 34) switch
                        {
                            7 => CoastalSolid(x, y - 1),
                            6 => Cell(x, y + 1).HasTile && !Cell(x, y + 1).Inactive && Cell(x, y + 1).TileType == 80,
                            _ => CoastalSolid(x, y + 1)
                        };
                        if (!anchored) KillCoastalDecoration(x, y);
                        break;
                    default:
                        handled = false;
                        break;
                }
            }
            return handled;
        }

        private bool CoastalSupport(int x, int y)
        {
            TileSnapshot ground = Cell(x, y);
            int frame = ground.FrameX / 18;
            bool platform = _settings.StructureRules.IsPlatform(ground.TileType) && frame is >= 0 and <= 7 or >= 12 and <= 16 or >= 25 and <= 26;
            return ground.HasTile && !ground.Inactive && !ground.HalfBlock && (ground.Slope is not (1 or 2) || platform) && (LateSolid(ground.TileType) || _settings.StructureRules.IsSolidTop(ground.TileType));
        }

        private void CheckCoastalFootprint(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            bool flower = tile.TileType == 27, altar = tile.TileType == 237;
            int width = flower ? 2 : 3, height = flower ? 4 : 2;
            int left = x - tile.FrameX / 18 % width, top = y - tile.FrameY / 18 % height;
            int startX = tile.FrameX / (18 * width) * (18 * width);
            int startY = altar ? tile.FrameY / 36 * 36 : 0;
            bool intact = true;
            for (int col = left; col < left + width; col++)
            {
                for (int row = top; row < top + height; row++)
                {
                    TileSnapshot part = Cell(col, row);
                    bool validX = flower ? part.FrameX / 18 % 2 == col - left : part.FrameX == startX + 18 * (col - left);
                    intact &= part.HasTile && (!flower || !part.Inactive) && part.TileType == tile.TileType && validX && part.FrameY == startY + 18 * (row - top);
                }
                ushort ground = Cell(col, top + height).TileType;
                intact &= altar ? CoastalSupport(col, top + height) : CoastalSolid(col, top + height) && (flower ? _settings.DecorationRules.SupportsPumpkin(27, ground) : TileID.Sets.Conversion.Sand[ground]);
            }
            if (!intact)
            {
                _breakingCoastalObject = true;
                for (int col = left; col < left + width; col++)
                for (int row = top; row < top + height + (altar ? 1 : 0); row++)
                    if (Cell(col, row).HasTile && Cell(col, row).TileType == tile.TileType) KillCoastalDecoration(col, row);
                _breakingCoastalObject = false;
                if (!flower)
                {
                    for (int col = left - 1; col <= left + width; col++)
                    for (int row = top - 1; row <= top + height + (altar ? 1 : 0); row++) FrameDecorationTile(col, row);
                }
            }
        }

        private void CheckCoastalSapling(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int top = part.FrameY % 40 == 18 ? y - 1 : y, styleY = part.FrameY / 40;
            TileSnapshot upper = Cell(x, top), lower = Cell(x, top + 1), floor = Cell(x, top + 2);
            bool intact = upper.TileType == part.TileType && lower.TileType == part.TileType && upper.FrameY == 40 * styleY && lower.FrameY == 40 * styleY + 18;
            intact &= CoastalSupport(x, top + 2) || _settings.StructureRules.IsPlatform(floor.TileType);
            if (_settings.DecorationRules.TreeSaplings[upper.TileType])
            {
                int sapling = 20;
                int style = floor.TileType switch { 2 or 477 => 0, 147 => 1, 60 => 2, 23 or 661 => 3, 199 or 662 => 4, 109 or 492 => 5, 53 => 6, 116 => 7, 234 => 8, 112 => 9, 633 => 10, _ => -1 };
                if (style < 0 && !((ICoastalPlantRules)_settings.StructureRules).SaplingStyle(floor.TileType, ref sapling, ref style)) intact = false;
                if (intact && (upper.TileType != sapling || upper.FrameX / 54 != style))
                {
                    short frame = (short)(style * 54 + _random.Next(3) * 18);
                    for (int row = top; row <= top + 1; row++)
                    {
                        ref TileSnapshot tile = ref Cell(x, row, true);
                        tile.TileType = (ushort)sapling;
                        tile.FrameX = frame;
                    }
                }
            }
            if (!intact)
            {
                _breakingCoastalObject = true;
                for (int row = top; row <= top + 1; row++)
                    if (Cell(x, row).HasTile && Cell(x, row).TileType == part.TileType) KillCoastalDecoration(x, row);
                _breakingCoastalObject = false;
            }
        }

        private void CheckCoastalGroundPlant(int x, int y)
        {
            TileSnapshot tile = Cell(x, y), below = Cell(x, y + 1);
            int ground = below.HasTile && !below.Inactive && !below.HalfBlock && below.Slope == 0 ? below.TileType : -1;
            bool valid = tile.TileType switch
            {
                3 or 73 => ground is 2 or 477 or 78 or 380 or 579,
                24 => ground is 23 or 661,
                61 or 74 => ground == 60,
                71 => ground == 70,
                110 or 113 => ground is 109 or 492,
                201 => ground is 199 or 662,
                _ => ground == 633
            };
            if (!valid)
            {
                bool special = tile.TileType is 3 or 110 or 24 && tile.FrameX == 144 || tile.TileType == 201 && tile.FrameX == 270;
                ref TileSnapshot plant = ref Cell(x, y, true);
                if (tile.TileType is 3 or 73 or 74 && plant.FrameX >= 162) plant.FrameX = 126;
                int replacement = ground switch { 23 or 661 => 24, 2 or 477 => tile.TileType == 113 ? 73 : 3, 109 or 492 => tile.TileType == 73 ? 113 : 110, 199 or 662 => 201, 60 => 61, 70 => 71, _ => tile.TileType };
                if (ground is 23 or 661 && plant.FrameX >= 162) plant.FrameX = 126;
                if (ground == 60) while (plant.FrameX > 126) plant.FrameX -= 126;
                if (ground == 70) while (plant.FrameX > 72) plant.FrameX -= 72;
                if (replacement == tile.TileType) KillCoastalDecoration(x, y);
                else
                {
                    plant.TileType = (ushort)replacement;
                    if (special) plant.FrameX = (short)(replacement == 201 ? 270 : 144);
                }
            }
        }

        private void KillCoastalDecoration(int x, int y)
        {
            TileSnapshot before = Cell(x, y), below = Cell(x, y + 1);
            bool lockedDoor = below.HasTile && below.TileType == 10 && below.FrameY is >= 594 and <= 646 && below.FrameX < 54;
            if (before.HasTile && !lockedDoor)
            {
                if (before.TileType is 24 or 27) for (int dust = 0; dust < 10; dust++) _random.Next(2);
                ref TileSnapshot tile = ref Cell(x, y, true);
                tile.HasTile = tile.HalfBlock = false;
                tile.FrameX = tile.FrameY = -1;
                tile.TileColor = tile.TileFrameNumber = 0;
                tile.InvisibleBlock = tile.FullbrightBlock = false;
                if (_settings.StructureRules.BlocksWaterDrawing(before.TileType)) SquareWallFrame(x, y);
                tile.TileType = 0;
                tile.Inactive = false;
                FrameDecorationSquare(x, y);
            }
        }
    }
}
