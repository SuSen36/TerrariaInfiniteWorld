using System;
using System.Collections.Generic;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal interface ICleanupChestReader
{
    int ReadVanillaItem(byte[] payload);
}

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateTileCleanup()
        {
            PrepareCoastalFraming();
            LateDecorationCandidates candidates = _region._decorationCandidates ?? throw new InvalidOperationException("Missing cleanup owner index.");
            Dictionary<(int, int), int> styles = new();
            ICleanupChestReader reader = (ICleanupChestReader)_settings.StructureRules;
            foreach (BatchField? prior in _region._batch)
            {
                if (prior == null) break;
                foreach (List<(int X, int Y, byte[][] Items)> owner in prior.StructureChests.Values)
                foreach ((int x, int y, byte[][] items) in owner)
                {
                    int style = reader.ReadVanillaItem(items[0]) switch { 1156 => 23, 1571 => 24, 1569 => 25, 1260 => 26, 1572 => 27, _ => -1 };
                    if (style >= 0) styles.TryAdd((x, y), style);
                }
            }
            long start = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            _cleanupTouched = new();
            for (int x = 40; x < _settings.Width - 40; x++)
            {
                LateDecorationCandidates.CoastalColumn column = candidates.CoastalAt(x);
                int y = 40, end = _settings.Height - 40;
                while (y < end)
                {
                    int word = y / 64, offset = y & 63, count = Math.Min(64 - offset, end - y);
                    ulong above = column.Active[word] << 1;
                    if (word > 0) above |= column.Active[word - 1] >> 63;
                    ulong eligible = (column.Cleanup[word] | column.DryAir[word] & above) >> offset;
                    int skip = Math.Min(count, BitOperations.TrailingZeroCount(eligible));
                    ulong skippedAir = column.DryAir[word] >> offset;
                    if (skip < 64) skippedAir &= (1UL << skip) - 1;
                    // 母本先抽 Next(3)，再检查上方支撑。无候选的干空气仍占用随机序列。
                    for (int n = BitOperations.PopCount(skippedAir); n > 0; n--) _random.Next(3);
                    y += skip;
                    if (skip == count) continue;
                    CleanupAt(x, y++);
                    foreach ((int col, int row) in _cleanupTouched)
                        candidates.ObserveCoastalCleanup(checked(start + col), row, in Cell(col, row));
                    _cleanupTouched.Clear();
                }
            }
            _cleanupTouched = null;

            void CleanupAt(int x, int y)
            {
                ref TileSnapshot tile = ref Cell(x, y);
                if (tile.HasTile && (tile.Slope == 2 && Cell(x + 1, y).HalfBlock || tile.Slope == 1 && Cell(x - 1, y).HalfBlock))
                {
                    Cell(x, y, true).Slope = 0;
                    tile.HalfBlock = true;
                }
                if (tile.HasTile && tile.LiquidAmount > 0 && TileID.Sets.SlowlyDiesInWater[tile.TileType]) KillCoastalDecoration(x, y);
                if (!tile.HasTile && tile.LiquidAmount == 0 && _random.Next(3) != 0 && CoastalSolid(x, y - 1)) PlaceCleanupDrip(x, y);
                if (tile.TileType == 137 && tile.FrameY / 18 is <= 2 or 5)
                {
                    int side = x + (tile.FrameX >= 18 ? 1 : -1);
                    if (Cell(side, y).HalfBlock || Cell(side, y).Slope != 0) Cell(side, y, true).HasTile = false;
                }
                else if (tile.TileType == 162 && Cell(x, y + 1).LiquidAmount == 0 && SmoothCanKill(x, y))
                {
                    TileSnapshot above = Cell(x, y - 1);
                    if (!above.HasTile || !TileID.Sets.BasicChest[above.TileType] && !TileID.Sets.BasicDresser[above.TileType]) Cell(x, y, true).HasTile = false;
                }
                if (tile.WallType is 13 or 14 && tile.LiquidAmount > 0) Cell(x, y, true).LiquidAmount = 0;
                ushort type = tile.TileType;
                bool chest = TileID.Sets.BasicChest[type];
                if (chest || type is 31 or 12 or 639 or 28)
                {
                    int frameCol = tile.FrameX / 18, frameRow = tile.FrameY / 18;
                    int left = x - frameCol % 2, top = y - (chest ? frameRow : frameRow % 2);
                    int styleX = frameCol / 2, styleY = chest ? 0 : frameRow / 2;
                    if (type == 31 && !_settings.BothEvils) styleX = (_settings.Drunk ? tile.WallType == 83 : _settings.Crimson) ? 1 : 0;
                    else if (chest && styles.TryGetValue((left, top), out int style)) styleX = style;
                    for (int dx = 0; dx < 2; dx++)
                    {
                        for (int dy = 0; dy < 2; dy++)
                        {
                            ref TileSnapshot part = ref Cell(left + dx, top + dy, true);
                            part.HasTile = true;
                            part.Slope = 0;
                            part.HalfBlock = false;
                            part.TileType = type;
                            part.FrameX = (short)(dx * 18 + styleX * 36);
                            part.FrameY = (short)(dy * 18 + styleY * 36);
                        }
                        if (type == 31) continue;
                        // 连续世界的接缝是可玩的地形，支撑应归属物件所在列。
                        bool continuous = _settings.ColumnMode == TerrainColumnMode.Continuous;
                        if (_settings.ColumnMode == TerrainColumnMode.LegacyRegional && _region.BeachEdges is OceanEdges coast && y + 2 < coast.Left.SandY) continue;
                        ref TileSnapshot support = ref Cell(continuous ? left + dx : dx, continuous ? top + 2 : y + 2, true);
                        if (!support.HasTile)
                        {
                            support.HasTile = true;
                            if (!LateSolid(support.TileType) || _settings.StructureRules.IsSolidTop(support.TileType)) support.TileType = 0;
                        }
                        support.HalfBlock = false;
                        support.Slope = 0;
                    }
                }
                if (tile.TileType == 26) CleanupEvilAltar(x, y);
                if (tile.TileType == 237 && Cell(x, y + 1).TileType == 232) Cell(x, y + 1, true).TileType = 226;
                if (tile.WallType == 87 && tile.LiquidAmount > 0) Cell(x, y, true).LiquidAmount = 0;
            }
        }

        private void PlaceCleanupDrip(int x, int y)
        {
            ushort type = 0;
            int reach = _random.Next(15, 21);
            for (int d = 2; d <= reach; d++)
            {
                TileSnapshot source = Cell(x, y - d);
                if (source.LiquidAmount < 128 || source.LiquidKind == LiquidKind.Shimmer || _random.Next(d) > 1) continue;
                type = Cell(x, y).WallType == 86 || source.LiquidKind == LiquidKind.Honey ? (ushort)375 : source.LiquidKind == LiquidKind.Lava ? (ushort)374 : (ushort)373;
                break;
            }
            if (type == 0)
            {
                reach = _random.Next(3, 11);
                for (int d = 1; d <= reach; d++)
                {
                    TileSnapshot source = Cell(x, y + d);
                    if (source.LiquidAmount < 200 || source.LiquidKind == LiquidKind.Shimmer || _random.Next(d * 3) > 1) continue;
                    type = source.LiquidKind == LiquidKind.Honey ? (ushort)375 : source.LiquidKind == LiquidKind.Lava ? (ushort)374 : (ushort)373;
                    break;
                }
            }
            if (type == 0 && _random.Next(4) == 0)
            {
                ushort support = Cell(x, y - 1).TileType;
                if (TileID.Sets.Conversion.Sandstone[support] || TileID.Sets.Conversion.HardenedSand[support]) type = 461;
            }
            if (type > 0)
            {
                ref TileSnapshot drip = ref Cell(x, y, true);
                drip.HasTile = true;
                drip.TileType = type;
                drip.FrameX = drip.FrameY = 0;
            }
        }

        private void CleanupEvilAltar(int x, int y)
        {
            TileSnapshot altar = Cell(x, y);
            int left = x - (altar.FrameX / 18 % 3), top = y - altar.FrameY / 18;
            int style = _settings.BothEvils ? altar.FrameX / 54 : (_settings.Drunk ? altar.WallType == 83 : _settings.Crimson) ? 1 : 0;
            for (int dx = 0; dx < 3; dx++)
            {
                for (int dy = 0; dy < 2; dy++)
                {
                    ref TileSnapshot part = ref Cell(left + dx, top + dy, true);
                    part.HasTile = true;
                    part.Slope = 0;
                    part.HalfBlock = false;
                    part.TileType = 26;
                    part.FrameX = (short)(dx * 18 + 54 * style);
                    part.FrameY = (short)(dy * 18);
                }
                ref TileSnapshot support = ref Cell(left + dx, top + 2, true);
                bool unsuitable = !LateSolid(support.TileType) || _settings.StructureRules.IsSolidTop(support.TileType);
                if (!support.HasTile || unsuitable)
                {
                    support.HasTile = true;
                    if (!_settings.StructureRules.IsPlatform(support.TileType))
                    {
                        if (support.TileType == 484) support.TileType = 397;
                        else if (unsuitable || _settings.StructureRules.IsBoulder(support.TileType)) support.TileType = 0;
                    }
                }
                support.Slope = 0;
                support.HalfBlock = false;
                if (Cell(left + dx, top + 3).TileType == 28 && Cell(left + dx, top + 3).FrameY % 36 >= 18)
                {
                    ref TileSnapshot pot = ref Cell(left + dx, top + 3, true);
                    pot.TileType = 0;
                    pot.HasTile = false;
                }
            }
            for (int row = top; row <= top + 2; row++)
            {
                ref TileSnapshot west = ref Cell(left - 1, row);
                ref TileSnapshot east = ref Cell(left + 3, row);
                if (west.TileType is 28 or 12 or 639 && west.FrameX % 36 < 18)
                {
                    Cell(left - 1, row, true).TileType = 0;
                    west.HasTile = false;
                }
                if ((east.TileType is 28 or 12 || west.TileType == 639) && east.FrameX % 36 >= 18)
                {
                    Cell(left + 3, row, true).TileType = 0;
                    east.HasTile = false;
                }
            }
        }
    }
}
