using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private IMicroBiomeTileRules _microTiles = null!;

        private bool CanPlaceMicro(Rectangle area, int padding = 0, bool? chestOverride = null)
        {
            Rectangle search = Rectangle.Inflate(area, padding, padding);
            bool valid = area.Left >= 0 && area.Top >= 0 && area.Right < _settings.Width && area.Bottom < _settings.Height && search.Left >= 0 && search.Top >= 0 && search.Right <= _settings.Width && search.Bottom <= _settings.Height;
            foreach (Rectangle occupied in _microProtected)
                if (occupied.IntersectsWith(search)) { valid = false; break; }
            for (int x = search.Left; valid && x < search.Right; x++)
                for (int y = search.Top; valid && y < search.Bottom; y++)
                {
                    TileSnapshot tile = Cell(x, y);
                    if (!tile.HasTile) continue;
                    bool allowed = tile.TileType is 21 or 467 && chestOverride.HasValue ? chestOverride.Value : _microTiles.PlacementTiles[tile.TileType];
                    valid = allowed;
                }
            return valid;
        }

        private void RegisterMicroArea(Point origin, Rectangle area, int padding, bool protect)
        {
            Rectangle bounds = Rectangle.Inflate(area, padding, padding);
            Structures.Add(bounds);
            MicroStructures.Add((bounds, protect));
            if (protect) _microProtected.Add(bounds);
            Rectangle footprint = Rectangle.Union(bounds, Rectangle.Inflate(_structureBounds, 1, 1));
            PlacedStructures.Add((StructureType.Custom, origin.X, origin.Y, footprint));
        }

        private int MicroJungleItem()
        {
            int item = (JungleLootIndex % 4) switch { 0 => 211, 1 => 212, 2 => 213, _ => 964 };
            if (_random.Next(50) == 0) item = 753;
            else if (_random.Next(15) == 0) item = 2292;
            else if (_random.Next(20) == 0) item = 3017;
            JungleLootIndex++;
            return item;
        }

        private bool MicroSolidOrSloped(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            return tile.HasTile && !tile.Inactive && LateSolid(tile.TileType) && !_settings.StructureRules.IsSolidTop(tile.TileType);
        }

        private bool MicroSolidTile(int x, int y) => MicroSolidOrSloped(x, y) && !Cell(x, y).HalfBlock && Cell(x, y).Slope == 0;

        private bool SmoothCanPound(int x, int y)
        {
            TileSnapshot tile = Cell(x, y), above = Cell(x, y - 1);
            return !_settings.DecorationRules.IsClosedDoor(tile.TileType) && tile.TileType is not (48 or 137 or 138 or 232 or 380 or 387 or 388 or 476 or 484 or 664 or 665 or 190 or 30) &&
                (!above.HasTile || !_lateInput.BasicChest[above.TileType] && !_microTiles.HammerProtected[above.TileType] && above.TileType != 88) && SmoothCanKill(x, y);
        }

        private void MicroSetTile(int x, int y, ushort type, bool frame)
        {
            ref TileSnapshot tile = ref StructureTile(x, y);
            // Actions.SetTile 保留线、制动器和两种帧变体；液体的 SkipLiquid 位亦未列入 Clear 的掩码处理。
            tile = new TileSnapshot
            {
                HasTile = true,
                TileType = type,
                WireRed = tile.WireRed,
                WireGreen = tile.WireGreen,
                WireYellow = tile.WireYellow,
                WireBlue = tile.WireBlue,
                Actuator = tile.Actuator,
                Inactive = tile.Inactive,
                TileFrameNumber = tile.TileFrameNumber,
                WallFrameBits = (ushort)(tile.WallFrameBits & 3),
                SkipLiquid = tile.SkipLiquid
            };
            if (frame) MicroFrames(x, y, true);
        }

        private void MicroFrames(int x, int y, bool neighbors)
        {
            MicroFrame(x, y, true);
            if (neighbors)
            {
                MicroFrame(x + 1, y, true);
                MicroFrame(x - 1, y, true);
                MicroFrame(x, y + 1, true);
                MicroFrame(x, y - 1, true);
            }
        }

        private void MicroFrame(int x, int y, bool reset)
        {
            SmoothFrame(x, y, reset);
            if (Cell(x, y).HasTile && Cell(x, y).TileType == 314) FrameMicroRail(x, y);
        }

        internal bool FrameMicroDecoration(int x, int y, int material)
        {
            bool handled = _microTiles != null;
            if (handled)
            {
                switch (material)
                {
                    case 5: CheckTree(x, y); break;
                    case 28: handled = FrameSettlePot(x, y); break;
                    case 373 or 374 or 375 or 461:
                        TileSnapshot roof = Cell(x, y - 1);
                        if (!roof.HasTile || roof.Slope is 3 or 4 || !LateSolid(roof.TileType) || _settings.StructureRules.IsSolidTop(roof.TileType)) ExcavateMicroTrack(x, y);
                        break;
                    case 82 or 83 or 84: FrameMicroHerb(x, y); break;
                    case 12 or 639:
                        if (!_destroyingPile) FrameMicroCrystal(x, y);
                        break;
                    case TileID.Boulder:
                        if (!_destroyingPile) FrameMicroBoulder(x, y);
                        break;
                    case 233 or 444 or TileID.Campfire:
                        if (!_destroyingPile) FrameMicroFootprint(x, y);
                        break;
                    case 185 when Cell(x, y).FrameY == 18:
                        if (!_destroyingPile) FrameMicroGemPile(x, y);
                        break;
                    case 141:
                        if (!CoastalSupport(x, y + 1)) ExcavateMicroTrack(x, y);
                        break;
                    default: handled = false; break;
                }
            }
            return handled;
        }

        private void FrameMicroGemPile(int x, int y)
        {
            int left = x - Cell(x, y).FrameX / 18 % 2;
            TileSnapshot first = Cell(left, y), last = Cell(left + 1, y);
            bool valid = first.TileType == 185 && last.TileType == 185 && last.FrameX == first.FrameX + 18;
            if (first.FrameX is >= 1368 and <= 1458 && Cell(left, y + 1).TileType is not (2 or 477 or 492) && Cell(left + 1, y + 1).TileType is not (2 or 477 or 492))
            {
                Cell(left, y, true).FrameX -= 1368;
                Cell(left + 1, y, true).FrameX -= 1368;
            }
            int style = Cell(left, y).FrameX / 36 + (Cell(left, y).FrameY / 18 - 1) * 52;
            for (int col = left; col <= left + 1; col++)
            {
                TileSnapshot floor = Cell(col, y + 1);
                ushort type = floor.TileType;
                valid &= floor.HasTile && !floor.Inactive && !floor.HalfBlock && (LateSolid(type) || _settings.StructureRules.IsSolidTop(type)) &&
                    (floor.Slope is not (1 or 2) || TileID.Sets.Platforms[type] && floor.FrameX / 18 is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
                if (style is >= 25 and <= 30) valid &= TileID.Sets.Snow[type] || TileID.Sets.Conversion.Ice[type] || type is 162 or 224;
                if (style is (>= 41 and <= 46) or (>= 62 and <= 64)) valid &= TileID.Sets.Conversion.Sand[type] || TileID.Sets.Conversion.HardenedSand[type] || TileID.Sets.Conversion.Sandstone[type];
            }
            if (!valid)
            {
                int frame = Cell(left, y).HasTile ? Cell(left, y).FrameX : Cell(left + 1, y).FrameX;
                _destroyingPile = true;
                for (int col = left; col <= left + 1; col++)
                    if (Cell(col, y).TileType == 185) ExcavateMicroTrack(col, y);
                _destroyingPile = false;

                // 建图抑制掉落实体时，双格宝石堆仍会抽取掉落数量。
                if (frame is >= 684 and <= 898 && (frame - 684) % 36 <= 34) _random.Next(1, 4);
                for (int col = left - 1; col <= left + 2; col++)
                    for (int row = y - 1; row <= y + 1; row++) MicroFrame(col, row, row == y && (col == left || col == left + 1));
            }
        }
        private void FrameMicroCrystal(int x, int y)
        {
            TileSnapshot crystal = Cell(x, y);
            int left = crystal.FrameX is 0 or 36 ? x : x - 1;
            int top = crystal.FrameY == 0 ? y : y - 1;
            bool valid = true;
            for (int col = left; col < left + 2; col++)
            {
                valid &= CoastalSupport(col, top + 2);
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot part = Cell(col, row);
                    valid &= part.HasTile && !part.Inactive && part.TileType == crystal.TileType;
                }
            }
            if (!valid)
            {
                _destroyingPile = true;
                for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                        if (Cell(col, row).TileType == crystal.TileType) ExcavateMicroTrack(col, row);
                _destroyingPile = false;
            }
        }

        private void FrameMicroBoulder(int x, int y)
        {
            TileSnapshot boulder = Cell(x, y);
            int frameOffset = boulder.FrameX / 18;
            int styleX = frameOffset > 1 ? 36 : 0;
            int left = x - frameOffset + styleX / 18;
            int top = y - boulder.FrameY % 36 / 18;
            int styleY = boulder.FrameY / 36 * 36;
            bool intact = true, supported = false;
            for (int col = left; col < left + 2; col++)
            {
                ushort above = Cell(col, top - 1).TileType;
                supported |= CoastalSupport(col, top + 2) || _lateInput.BasicChest[above] ||
                    TileID.Sets.BasicDresser[above] || TileID.Sets.BasicChestFake[above] || above is 470 or 475;
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot part = Cell(col, row);
                    intact &= part.HasTile && part.TileType == TileID.Boulder &&
                        part.FrameX == styleX + (col - left) * 18 && part.FrameY == styleY + (row - top) * 18;
                }
            }
            if (!intact || !supported)
            {
                _destroyingPile = true;
                for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                        if (Cell(col, row).TileType == TileID.Boulder) ExcavateMicroTrack(col, row);
                _destroyingPile = false;
                for (int col = left - 1; col < left + 3; col++)
                    for (int row = top - 1; row < top + 3; row++) MicroFrame(col, row, false);
            }
        }

        private void FrameMicroFootprint(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            bool hive = tile.TileType == 444;
            bool campfire = tile.TileType == TileID.Campfire;
            int width = hive || !campfire && tile.FrameY >= 36 ? 2 : 3;
            int left = x - tile.FrameX / 18 % width, top = y - tile.FrameY / 18 % 2;
            int startX = tile.FrameX / (width * 18) * width * 18, startY = tile.FrameY / 36 * 36;
            bool valid = true, flooded = false;
            for (int col = left; col < left + width; col++)
            {
                valid &= campfire ? CoastalSupport(col, top + 2) : hive ? MicroSolidTile(col, top - 1) && _settings.StructureRules.AllowsAttachment(Cell(col, top - 1).TileType) :
                    MicroSolidTile(col, top + 2) && Cell(col, top + 2).TileType == 60;
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot part = Cell(col, row);
                    flooded |= part.LiquidAmount > 0;
                    valid &= part.HasTile && part.TileType == tile.TileType && part.FrameX == startX + (col - left) * 18 && part.FrameY == startY + (row - top) * 18;
                }
            }
            if (!valid || hive && flooded)
            {
                _destroyingPile = true;
                for (int col = left; col < left + width; col++)
                    for (int row = top; row < top + (width == 3 ? 3 : 2); row++)
                        if (Cell(col, row).HasTile && Cell(col, row).TileType == tile.TileType) ExcavateMicroTrack(col, row);
                _destroyingPile = false;
                if (campfire)
                    for (int col = left - 1; col < left + 4; col++)
                        for (int row = top - 1; row < top + 4; row++) MicroFrame(col, row, false);
                if (hive && !flooded)
                {
                    long globalX = checked(_geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0)) + left);
                    // 31×31 蜂巢在两列两行内测湿，下一行的液面需高于格内第 7.5 像素。
                    bool wet = false;
                    LiquidKind liquid = default;
                    for (int col = left; !wet && col < left + 2; col++)
                    for (int row = top; !wet && row < top + 2; row++)
                    {
                        TileSnapshot source = Cell(col, row);
                        if (source.LiquidAmount == 0 && source.HasTile && source.Slope != 0)
                        {
                            source = Cell(col, row - 1);
                            wet = source.LiquidAmount > 0;
                        }
                        else wet = source.LiquidAmount > (row == top ? 0 : 136);
                        liquid = source.LiquidKind;
                    }
                    MicroProjectiles.Add(new(new GlobalTilePosition(globalX, top), wet, liquid, true));
                }
            }
        }

        internal void FrameMicroHerb(int x, int y)
        {
            ref TileSnapshot herb = ref Cell(x, y, true);
            TileSnapshot ground = Cell(x, y + 1);
            herb.FrameY = 0;
            int style = herb.FrameX / 18;
            bool valid = ground.HasTile && !ground.Inactive && !ground.HalfBlock;
            if (valid)
            {
                valid = ground.TileType is 78 or 380 || style switch
                {
                    0 => ground.TileType is 109 or 2 or 477 or 492, 1 => ground.TileType == 60,
                    2 => ground.TileType is 0 or 59, 3 => ground.TileType is 661 or 662 or 199 or 203 or 23 or 25,
                    4 => ground.TileType is 53 or 116, 5 => ground.TileType is 57 or 633,
                    6 => ground.TileType is 147 or 161 or 163 or 164 or 200, _ => true
                };
                if (style == 5 && herb.TileType != 82 && herb.LiquidKind == LiquidKind.Lava) herb.TileType = (ushort)(herb.LiquidAmount > 16 ? 84 : 83);
                if (style is >= 0 and <= 6 && style != 5 && herb.LiquidKind == LiquidKind.Lava && herb.LiquidAmount > 0) valid = false;
            }
            if (!valid && _version == ChunkGenerator.RegionalSettleLiquidsAgainVersion) KillDecorationTile(x, y);
            else if (!valid) ExcavateMicroTrack(x, y);
        }

        private void MicroClearTile(int x, int y, bool neighbors = false)
        {
            ref TileSnapshot tile = ref StructureTile(x, y);
            tile.Slope = 0;
            tile.HasTile = tile.HalfBlock = tile.Inactive = false;
            if (neighbors)
            {
                MicroFrame(x + 1, y, false);
                MicroFrame(x - 1, y, false);
                MicroFrame(x, y + 1, false);
                MicroFrame(x, y - 1, false);
            }
        }

        private void MicroWall(int x, int y, ushort wall)
        {
            StructureTile(x, y).WallType = wall;
            SquareWallFrame(x, y);
            SquareWallFrame(x + 1, y);
            SquareWallFrame(x - 1, y);
            SquareWallFrame(x, y - 1);
            SquareWallFrame(x, y + 1);
        }

        private void PlaceMicroObject(int x, int y, ushort type, int style = 0)
        {
            TileSnapshot before = Cell(x, y);
            if (before.HasTile && (before.TileType == 488 || type != 411 && LateSolid(type))) return;
            if (_lateInput.ResetFrame[type] && (!before.HasTile || !_settings.StructureRules.IsFrameImportant(before.TileType)))
            {
                ref TileSnapshot anchor = ref Cell(x, y, true);
                anchor.HalfBlock = false;
                anchor.FrameX = anchor.FrameY = 0;
            }
            int width = type switch { 186 or 187 or 215 => 3, 138 or 411 => 2, _ => 1 };
            int left = width == 1 ? x : x - 1;
            int height = width == 1 ? 1 : 2;
            bool fits = true;
            for (int col = left; col < left + width; col++)
            {
                TileSnapshot ground = Cell(col, y + 1);
                if (type is not (332 or 73)) fits &= ground.HasTile && !ground.Inactive && (LateSolid(ground.TileType) && ground.Slope == 0 && !ground.HalfBlock || type is (138 or 411) && _settings.DecorationRules.Tables[ground.TileType]);
                for (int row = y - height + 1; row <= y; row++) fits &= !Cell(col, row).HasTile && (type != 215 || Cell(col, row).LiquidAmount == 0);
            }
            if (fits)
                for (int col = left; col < left + width; col++)
                    for (int row = y - height + 1; row <= y; row++)
                    {
                        ref TileSnapshot part = ref Cell(col, row, true);
                        part.HasTile = true;
                        part.TileType = type;
                        if (width > 1) part.FrameX = (short)(style * width * 18 + (col - left) * 18);
                        if (type is not (332 or 73)) part.FrameY = (short)((type == 135 ? style : row - y + height - 1) * 18);
                    }
            if (type is 135 or 186 or 187 or 215 or 141) FramePileSquare(x, y);
            if (Cell(x, y).HasTile)
            {
                if (_settings.StructureRules.BlocksWaterDrawing(Cell(x, y).TileType)) SquareWallFrame(x, y);
                FramePileSquare(x, y);
            }
        }
    }
}
