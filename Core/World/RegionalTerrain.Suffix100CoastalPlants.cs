using System;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateCoastalPlants()
        {
            PrepareCoastalFraming();
            LateDecorationCandidates candidates = _region._decorationCandidates ?? throw new InvalidOperationException("Missing coastal owner index.");
            int leftChance = _random.Next(3, 13), rightChance = _random.Next(3, 13);
            _random.Next(2, 6);
            _random.Next(2, 6);
            foreach ((GlobalTilePosition center, int width) in _region.OasisPositions)
            {
                int local = ChunkGeometry.FloorMod(center.X, _settings.Width), radius = (int)(width * 1.5);
                for (int x = local - radius; x <= local + radius; x++)
                for (int y = center.Y - OasisHeight; y <= center.Y + OasisHeight; y++)
                {
                    bool palm = false;
                    for (int col = Math.Max(0, x - 8); col <= Math.Min(_settings.Width - 1, x + 8) && !palm; col++)
                    for (int row = Math.Max(0, y - 8); row <= Math.Min(_settings.Height - 1, y + 8); row++)
                    {
                        if (!Cell(col, row).HasTile || Cell(col, row).TileType != 323) continue;
                        palm = true;
                        break;
                    }
                    if (_random.NextDouble() < (palm ? 0.13 : 1.0)) GrowPalmTree(x, y);
                    PlaceCoastalPlants(x, y);
                }
            }
            int endY = _settings.Remix ? _settings.Height - 50 : (int)Math.Ceiling(_region._worldSurface - 1.0);
            for (int zone = 0; zone < 3; zone++)
            {
                bool inland = zone == 1;
                int first = zone == 0 ? 5 : inland ? 400 : _settings.Width - BeachDistance;
                int last = zone == 0 ? BeachDistance : inland ? _settings.Width - 400 : _settings.Width - 5;
                int chance = zone == 0 ? leftChance : inland ? (_settings.Remix ? 2 : 8) : rightChance;
                for (int x = first; x < last; x++)
                {
                    bool selectSand = _random.Next(chance) == 0;
                    ulong[] sand = candidates.CoastalAt(x).Sand;
                    int next = 0;
                    bool stop = false;
                    for (int word = 0; word < sand.Length && word * 64 <= endY && !stop; word++)
                    {
                        ulong belowSand = sand[word] << 1;
                        if (word > 0) belowSand |= sand[word - 1] >> 63;
                        for (ulong bits = sand[word] & ~belowSand; bits != 0; bits &= bits - 1)
                        {
                            int ground = word * 64 + BitOperations.TrailingZeroCount(bits);
                            if (ground < 1 || ground > endY) continue;
                            if (selectSand)
                            {
                                if (ground >= endY || Cell(x, ground).TileType is not (53 or 112 or 234) || Cell(x, ground - 1).HasTile || Cell(x, ground - 1).WallType != 0) continue;
                                if (inland) GrowInlandPlant(x, ground);
                                else if (PlaceBeachObject(x, ground)) { stop = true; break; }
                            }
                            else
                            {
                                // PlaceOasisPlant 在读取支撑之前就抽取样式，包括所有跳过的空气行。
                                for (; next < ground - 1; next++) _random.Next(9);
                                PlaceCoastalPlants(x, ground - 1);
                                next = ground;
                            }
                        }
                    }
                    if (!selectSand) for (; next < endY; next++) _random.Next(9);
                }
            }
        }

        private void GrowInlandPlant(int x, int y)
        {
            bool cactus = false;
            if (_settings.Remix && y > _region._worldSurface)
            {
                if (CoastalSolid(x, y) && Cell(x, y + 1).TileType == 53 && Cell(x, y + 2).TileType == 53)
                {
                    GrowPalmTree(x, y);
                    cactus = !Cell(x, y - 1).HasTile && _random.Next(3) == 0;
                }
            }
            else if (HasCoastalWater((x, y), CoastalWaterCheck.Cactus))
            {
                if (_random.Next(4) == 0) GrowPalmTree(x, y);
            }
            else cactus = true;
            if (cactus)
            {
                GrowCoastalCactus(x, y);
                for (int n = 0; n < 150; n++) GrowCoastalCactus(_random.Next(x - 1, x + 2), _random.Next(y - 10, y + 2));
            }
        }

        private bool PlaceBeachObject(int x, int ground)
        {
            bool submerged = ground >= 4 && Cell(x, ground - 2).LiquidAmount == 255 && Cell(x, ground - 3).LiquidAmount == 255 && Cell(x, ground - 4).LiquidAmount == 255;
            bool selected = submerged || ground >= 2 && Cell(x, ground - 2).LiquidAmount == 0 && ground < _region._worldSurface;
            if (selected)
            {
                int y = ground - 1;
                ushort type = submerged && _random.Next(2) == 0 ? (ushort)81 : (ushort)324;
                int style = 0;
                if (type == 324)
                {
                    style = _random.Next(2);
                    if (_random.Next(10) == 0) style = 2;
                    if (_random.Next(10) == 0) style = 3;
                    if (_random.Next(50) == 0) style = 4;
                }
                TileSnapshot floor = Cell(x, ground);
                bool coralSupported = !Cell(x, y - 1).HasTile && floor.HasTile && LateSolid(floor.TileType) && !floor.HalfBlock && floor.Slope == 0;
                if ((type != 81 || coralSupported) && PreparePlantPlacement((x, y), type))
                {
                    if (type == 81)
                    {
                        ref TileSnapshot coral = ref Cell(x, y, true);
                        coral.FrameX = (short)(26 * _random.Next(6));
                        coral.HasTile = true;
                        coral.TileType = type;
                    }
                    else
                    {
                        if (CoastalSolid(x, ground))
                        {
                            ref TileSnapshot shell = ref Cell(x, y, true);
                            shell.HasTile = true;
                            shell.TileType = type;
                            shell.FrameX = (short)(22 * _random.Next(3));
                            shell.FrameY = (short)(22 * style);
                        }
                        FrameDecorationSquare(x, y);
                    }
                    if (Cell(x, y).HasTile)
                    {
                        if (_settings.StructureRules.BlocksWaterDrawing(type)) SquareWallFrame(x, y);
                        FrameDecorationSquare(x, y);
                    }
                }
            }
            return selected;
        }

        private void PlaceCoastalPlants(int x, int y)
        {
            TileSnapshot air = Cell(x, y), floor = Cell(x, y + 1);
            bool sand = TileID.Sets.Conversion.Sand[floor.TileType];
            bool shore = x <= BeachDistance || x >= _settings.Width - BeachDistance;
            if (!air.HasTile && air.WallType == 0 && air.LiquidAmount == 0 && floor.HasTile && !floor.Inactive && !floor.HalfBlock && floor.Slope is not (1 or 2) && sand && LateSolid(floor.TileType))
            {
                bool watered = HasCoastalWater((x, y), shore ? CoastalWaterCheck.Beach : CoastalWaterCheck.Oasis);
                if (watered != shore)
                {
                    ref TileSnapshot oat = ref Cell(x, y, true);
                    oat.HasTile = true;
                    oat.Slope = 0;
                    oat.HalfBlock = false;
                    oat.TileType = 529;
                    oat.FrameX = (short)(_random.Next(5) * 18);
                    oat.FrameY = 0;
                    if (_random.Next(2) == 0) oat.FrameX += 90;
                    if (_random.Next(2) == 0) oat.FrameX += 90;
                }
            }
            int style = _random.Next(9);
            bool allowed = !shore && y >= 5 && y <= _settings.Height - 5 && sand;
            for (int col = x - 1; col <= x + 1 && allowed; col++)
            {
                allowed = CoastalSolid(col, y + 1) && TileID.Sets.Conversion.Sand[Cell(col, y + 1).TileType];
                for (int row = y - 1; row <= y && allowed; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    allowed = (!tile.HasTile || tile.TileType == 529) && tile.LiquidAmount == 0;
                }
            }
            if (allowed && HasCoastalWater((x, y), CoastalWaterCheck.Oasis))
            {
                for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y; row++)
                {
                    ref TileSnapshot tile = ref Cell(col, row, true);
                    tile.HasTile = true;
                    tile.FrameX = (short)(54 * style + 18 * (col - x + 1));
                    tile.FrameY = (short)(18 * (row - y + 1));
                    tile.TileType = 530;
                }
            }
        }

        private enum CoastalWaterCheck { Cactus, Beach, Oasis }

        private bool HasCoastalWater((int X, int Y) center, CoastalWaterCheck check)
        {
            bool cactus = check == CoastalWaterCheck.Cactus;
            int radiusX = cactus ? 50 : check == CoastalWaterCheck.Beach ? 65 : 45;
            int radiusY = check == CoastalWaterCheck.Oasis ? 20 : 25;
            int first = Math.Max(0, center.Y - radiusY), last = Math.Min(_settings.Height - 1, center.Y + radiusY - (cactus ? 1 : 0));
            int right = Math.Min(_settings.Width - 1, center.X + radiusX - (cactus ? 1 : 0));
            int amount = 0, threshold = (cactus ? 26 : 20) * 255;
            LateDecorationCandidates candidates = _region._decorationCandidates!;
            for (int x = Math.Max(0, center.X - radiusX); x <= right && amount < threshold; x++)
            {
                ulong[] wet = candidates.CoastalAt(x).Wet;
                for (int word = first / 64; word <= last / 64; word++)
                {
                    ulong bits = wet[word];
                    if (word == first / 64) bits &= ulong.MaxValue << (first & 63);
                    if (word == last / 64) bits &= ulong.MaxValue >> (63 - (last & 63));
                    for (; bits != 0; bits &= bits - 1)
                    {
                        int y = word * 64 + BitOperations.TrailingZeroCount(bits);
                        if (cactus || !CoastalSolid(x, y)) amount += Cell(x, y).LiquidAmount;
                    }
                }
            }
            return amount >= threshold;
        }
    }
}
