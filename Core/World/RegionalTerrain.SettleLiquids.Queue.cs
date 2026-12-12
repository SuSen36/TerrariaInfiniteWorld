using System;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        // 第50项关闭了137的实心判定；地牢只关闭本区域实际生成的裂砖类型。
        private bool IgnoresSettleSolid(ushort type) => _settleCapacity != 0 &&
            (type is 10 or 190 or 191 or 192 || type == 137 && _version == ChunkGenerator.RegionalSettleLiquidsVersion || (_settleCrackedType != 0 && type == _settleCrackedType));

        private bool BlocksInitialLiquid(TileSnapshot tile) => _version == ChunkGenerator.RegionalSettleLiquidsAgainVersion
            ? tile.HasTile && !tile.Inactive && tile.TileType is not (10 or 138 or 190 or 191 or 192 or 484 or 546) && _latePassSolid![tile.TileType] && !_settings.StructureRules.IsSolidTop(tile.TileType)
            : BlocksQuickWater(tile) && !IgnoresSettleSolid(tile.TileType);

        internal bool IsSettlingLiquids => _settleCapacity != 0;

        internal void ApplySettleDesertLava(int x, int y)
        {
            bool desert = false;
            for (int col = x - 3; !desert && col <= x + 3; col++)
            {
                for (int row = y - 3; row <= y + 3; row++)
                {
                    if (col < 0 || col >= _settings.Width || row < 0 || row >= _settings.Height) continue;
                    if (Cell(col, row).WallType is not (187 or 216)) continue;
                    desert = true;
                    break;
                }
            }
            if (desert)
            {
                for (int col = x - 3; col <= x + 3; col++)
                    for (int row = y - 3; row <= y + 3; row++)
                        if (Cell(col, row).LiquidKind != LiquidKind.Lava) Cell(col, row, true).LiquidKind = LiquidKind.Lava;
            }
        }

        private void RebuildSettleQueue()
        {
            _settleActive!.Clear();
            _settleBuffer!.Clear();
            Water.Clear();
            LiquidCount = 0;
            foreach ((int x, int y) in IndexedSettleColumns())
            {
                if (x < 1 || y < 1 || x >= _settings.Width - 1 || y >= _settings.Height - 1) continue;
                ref TileSnapshot current = ref Cell(x, y);
                if (current.CheckingLiquid) Cell(x, y, true).CheckingLiquid = false;
                if (current.LiquidAmount == 0)
                {
                    if (UsesSettleQueue) _settleColumns[x][y >> 6] &= ~(1UL << (y & 63));
                    continue;
                }
                if (BlocksInitialLiquid(current))
                {
                    ref TileSnapshot solid = ref Cell(x, y, true);
                    solid.LiquidAmount = 0;
                    if (solid.LiquidKind == LiquidKind.Water) solid.LiquidKind = LiquidKind.None;
                    continue;
                }
                if (current.HasTile && _settings.StructureRules.DiesInLiquid(current))
                {
                    if (UsesSettleQueue && current.TileType is 12 or 28 or 34) KillSettleTile(x, y);
                    else if (current.TileType is 51 or 484) BreakLiquidContactTile(x, y);
                    else BreakSettleObject(x, y);
                    AdoptSettleFrameEvents();
                }
                TileSnapshot below = Cell(x, y + 1);
                if (!BlocksInitialLiquid(below) && below.LiquidAmount < byte.MaxValue)
                {
                    if (below.LiquidAmount > 250) Cell(x, y + 1, true).LiquidAmount = byte.MaxValue;
                    else EnqueueSettleCell(x, y);
                }
                TileSnapshot left = Cell(x - 1, y), right = Cell(x + 1, y);
                bool uneven = !BlocksInitialLiquid(left) && left.LiquidAmount != current.LiquidAmount ||
                    !BlocksInitialLiquid(right) && right.LiquidAmount != current.LiquidAmount;
                if (uneven) EnqueueSettleCell(x, y);
                if (current.LiquidKind != LiquidKind.Lava) continue;
                foreach ((int dx, int dy) in LiquidNeighbors)
                {
                    TileSnapshot neighbor = Cell(x + dx, y + dy);
                    if (neighbor.LiquidAmount == 0 || neighbor.LiquidKind == LiquidKind.Lava) continue;
                    EnqueueSettleCell(x, y);
                    break;
                }
            }
        }

        internal void FrameSettlePlant(int x, int y, TileSnapshot part)
        {
            if (part.TileType == 233)
            {
                int width = part.FrameY < 36 ? 3 : 2;
                int baseY = width == 3 ? 0 : 36;
                int left = x - part.FrameX / 18 % width, top = y - (part.FrameY - baseY) / 18;
                int baseX = part.FrameX / (18 * width) * (18 * width);
                bool intact = true;
                for (int col = left; !_destroyingPile && col < left + width; col++)
                {
                    intact &= Cell(col, top + 2) is { HasTile: true, Inactive: false, TileType: 60, Slope: 0, HalfBlock: false };
                    for (int row = top; row < top + 2; row++)
                    {
                        TileSnapshot tile = Cell(col, row);
                        intact &= tile.HasTile && tile.TileType == 233 && tile.FrameX == baseX + 18 * (col - left) && tile.FrameY == baseY + 18 * (row - top);
                    }
                }
                if (!intact)
                {
                    _destroyingPile = true;
                    for (int col = left; col < left + width; col++)
                        for (int row = top; row < top + width; row++)
                            if (Cell(col, row) is { HasTile: true, TileType: 233 }) KillDecorationTile(col, row);
                    _destroyingPile = false;
                }
            }
            else
            {
                TileSnapshot lower = Cell(x, y + 1);
                int floor = lower is { HasTile: true, Inactive: false, Slope: 0, HalfBlock: false } ? lower.TileType : -1;
                bool valid = part.TileType switch
                {
                    3 or 73 => floor is 2 or 477 or 78 or 380 or 579, 24 => floor is 23 or 661,
                    61 or 74 => floor == 60, 71 => floor == 70, 110 or 113 => floor is 109 or 492,
                    201 => floor is 199 or 662, 637 => floor == 633, _ => true
                };
                if (!valid)
                {
                    ushort replacement = floor switch
                    {
                        23 or 661 => 24, 2 or 477 => (ushort)(part.TileType == 113 ? 73 : 3),
                        109 or 492 => (ushort)(part.TileType == 73 ? 113 : 110), 199 or 662 => 201,
                        60 => 61, 70 => 71, _ => part.TileType
                    };
                    if (replacement == part.TileType) KillDecorationTile(x, y);
                    else
                    {
                        ref TileSnapshot tile = ref Cell(x, y, true);
                        tile.TileType = replacement;
                        if ((part.TileType is 3 or 73 or 74 || replacement == 24) && tile.FrameX >= 162) tile.FrameX = 126;
                        int period = replacement == 61 ? 126 : replacement == 71 ? 72 : 0;
                        while (period > 0 && tile.FrameX > period) tile.FrameX -= (short)period;
                        if (part.TileType is 3 or 110 or 24 && part.FrameX == 144 || part.TileType == 201 && part.FrameX == 270)
                            tile.FrameX = replacement == 201 ? (short)270 : (short)144;
                    }
                }
            }
        }

        internal void FrameSettleDoor(int x, int y)
        {
            int top = y - Cell(x, y).FrameY % 54 / 18;
            TileSnapshot above = Cell(x, top - 1), below = Cell(x, top + 3);
            bool intact = BlocksInitialLiquid(above) && !above.HalfBlock && above.Slope == 0 && BlocksInitialLiquid(below) && !below.HalfBlock && below.Slope == 0;
            for (int row = top; row < top + 3; row++) intact &= Cell(x, row) is { HasTile: true, TileType: 10 };
            if (!intact && !_destroyingPile)
            {
                _destroyingPile = true;
                for (int row = top; row < top + 3; row++) KillDecorationTile(x, row);
                _destroyingPile = false;
            }
        }

        internal bool FrameSettlePot(int x, int y)
        {
            bool applies = _version is ChunkGenerator.RegionalVinesVersion or ChunkGenerator.RegionalSettleLiquidsAgainVersion or ChunkGenerator.RegionalMicroBiomesVersion;
            if (applies && !_destroyingPile)
            {
                TileSnapshot part = Cell(x, y);
                int left = x - part.FrameX / 18 % 2, top = y - part.FrameY / 18 % 2, style = part.FrameY / 36;
                bool valid = true;
                for (int col = left; col < left + 2; col++)
                {
                    TileSnapshot floor = Cell(col, top + 2);
                    valid &= floor.HasTile && !floor.Inactive && _latePassSolid![floor.TileType] && !floor.HalfBlock && floor.Slope == 0;
                    for (int row = top; row < top + 2; row++)
                    {
                        TileSnapshot tile = Cell(col, row);
                        valid &= tile.HasTile && tile.TileType == 28 && tile.FrameX / 18 % 2 == col - left && tile.FrameY == style * 36 + (row - top) * 18;
                    }
                }
                if (!valid)
                {
                    _destroyingPile = true;
                    for (int col = left; col < left + 2; col++)
                        for (int row = top; row < top + 2; row++)
                            if (Cell(col, row).TileType == 28) KillDecorationTile(col, row);
                    if (style is >= 25 and <= 30)
                    {
                        int first = style < 28 ? 217 : 315;
                        int end = style < 28 ? 220 : 317;
                        _random.Next(first, end);
                        _random.Next(first, end);
                    }
                    else if (style is >= 31 and <= 33)
                        for (int pieces = _random.Next(2, 5); pieces > 0; pieces--) _random.Next(6);
                    _destroyingPile = false;
                }
            }
            return applies;
        }

        private void BreakSettleObject(int x, int y)
        {
            TileSnapshot source = Cell(x, y);
            (int width, int height) = source.TileType switch
            {
                240 or 440 => (3, 3), 241 => (4, 3), 242 => (6, 4),
                42 => (1, 2), 91 or 93 => (1, 3), 245 => (2, 3), 246 => (3, 2), _ => (1, 1)
            };
            int left = x - source.FrameX / 18 % width;
            int top = y - source.FrameY / 18 % height;
            bool dismantling = false;
            RemovePart(x, y);

            void RemovePart(int col, int row)
            {
                ref TileSnapshot tile = ref Cell(col, row, true);
                // KillTile 为每个吊灯部件生成十次碎屑，每次都从 genRand 选择材质。
                if (tile.TileType is 34 or 42)
                    for (int dust = 0; dust < 10; dust++) _random.Next(2);
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.FrameX = tile.FrameY = -1;
                tile.TileType = tile.TileColor = tile.TileFrameNumber = 0;
                if (width == 1 && height == 1)
                {
                    FrameUnderworldReaction(col, row);
                    return;
                }
                for (int nx = col - 1; nx <= col + 1; nx++)
                {
                    for (int ny = row - 1; ny <= row + 1; ny++)
                    {
                        if (nx <= 5 || ny <= 5 || nx >= _settings.Width - 5 || ny >= _settings.Height - 5) continue;
                        TileSnapshot neighbor = Cell(nx, ny);
                        EnqueueSettleCell(nx, ny);
                        if (!neighbor.HasTile || !_settings.StructureRules.IsFrameImportant(neighbor.TileType))
                            Frame(nx, ny, frameLiquidReaction: true);
                        else if (!dismantling && neighbor.TileType == source.TileType && nx >= left && nx < left + width && ny >= top && ny < top + height)
                        {
                            // TileFrame先唤醒首个存活部件，再由该部件的支撑检查递归拆除整件。
                            dismantling = true;
                            for (int i = left; i < left + width; i++)
                                for (int j = top; j < top + height; j++)
                                    if (Cell(i, j).HasTile && Cell(i, j).TileType == source.TileType) RemovePart(i, j);
                        }
                        else if (neighbor.TileType is 165 or 187 or 484 or 485) Frame(nx, ny, frameLiquidReaction: true);
                    }
                }
            }
        }

        internal bool IsSecondLiquidSettlement => _version == ChunkGenerator.RegionalSettleLiquidsAgainVersion && IsSettlingLiquids;
        internal bool UsesSettleQueue => IsSecondLiquidSettlement && _settleActive != null;

        internal void FrameSettleFurniture(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            ushort type = part.TileType;
            int width = type == 34 ? 3 : 2, height = type == 16 ? 1 : width;
            int left = x - part.FrameX / 18 % width, top = y - part.FrameY / 18 % height;
            int baseX = part.FrameX / (18 * width) * (18 * width), baseY = part.FrameY / (18 * height) * (18 * height);
            if (!_destroyingPile)
            {
                bool intact = true;
                for (int col = left; col < left + width; col++)
                {
                    ref TileSnapshot floor = ref Cell(col, top + height);
                    if (type == 16)
                        intact &= floor.HasTile && !floor.Inactive && !floor.HalfBlock &&
                            (_latePassSolid![floor.TileType] || _settings.StructureRules.IsSolidTop(floor.TileType)) &&
                            (floor.Slope is not (1 or 2) || _settings.StructureRules.IsPlatform(floor.TileType) && floor.FrameX / 18 is >= 12 and <= 16 or >= 25 and <= 26);
                    for (int row = top; row < top + height; row++)
                    {
                        ref TileSnapshot tile = ref Cell(col, row);
                        intact &= tile.TileType == type && tile.FrameX == baseX + (col - left) * 18 &&
                            (type == 16 || tile.HasTile && tile.FrameY == baseY + (row - top) * 18);
                    }
                }
                if (type == 34)
                {
                    ref TileSnapshot anchor = ref Cell(left + 1, top - 1);
                    intact &= anchor.HasTile && !anchor.Inactive && DecorationMaterialSolid(anchor.TileType);
                }
                if (!intact)
                {
                    _destroyingPile = true;
                    for (int col = left; col < left + width; col++)
                        for (int row = top; row < top + height; row++)
                            if (Cell(col, row) is { HasTile: true } tile && tile.TileType == type) KillSettleTile(col, row);
                    _destroyingPile = false;
                    if (type == 16)
                        for (int col = left; col < left + width; col++) FrameDecorationSquare(col, top);
                }
            }
        }

        private void KillSettleTile(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            if (tile.HasTile)
            {
                if (tile.TileType == 34)
                    for (int dust = 0; dust < 10; dust++) _random.Next(2);
                Cell(x, y, true);
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.TileType = tile.TileFrameNumber = tile.TileColor = 0;
                tile.FrameX = tile.FrameY = -1;
                FrameDecorationSquare(x, y);
            }
        }

        internal void EnqueueSettleCell(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            if (x >= 5 && x < _settings.Width - 5 && y >= 5 && y < _settings.Height - 5 && !tile.CheckingLiquid && tile.LiquidAmount > 0 && !BlocksInitialLiquid(tile))
            {
                bool active = _settleActive!.Count < _settleCapacity - 1;
                if (active || _settleBuffer!.Count < BufferedLiquidLimit)
                {
                    ref TileSnapshot queued = ref Cell(x, y, true);
                    queued.CheckingLiquid = true;
                    if (active)
                    {
                        queued.SkipLiquid = false;
                        _settleActive.Add((x, y, 0));
                    }
                    else _settleBuffer!.Add((x, y));
                    IndexSettleColumn(x, y);
                    LiquidCount = _settleActive.Count + _settleBuffer!.Count;
                }
            }
        }

        private void AdoptSettleFrameEvents()
        {
            if (Water.Count != 0)
            {
                // Frame 的输出已按 chunk 分组；恢复实际发出顺序再加入活动队列。
                foreach ((int x, int y, _) in Water.Values.SelectMany(queue => queue).OrderBy(entry => entry.Order))
                {
                    Cell(x, y, true).CheckingLiquid = false;
                    EnqueueSettleCell(x, y);
                }
                Water.Clear();
            }
        }

        private void UpdateSettleCell(int index)
        {
            (int x, int y, int kill) = _settleActive![index];
            ref TileSnapshot source = ref Cell(x, y);
            int initial = source.LiquidAmount;
            if (!BlocksInitialLiquid(source) && y > _settings.Height - 200 && source.LiquidKind is LiquidKind.None or LiquidKind.Water && initial > 0)
                Cell(x, y, true).LiquidAmount -= (byte)Math.Min(2, initial);
            if (BlocksInitialLiquid(source) || source.LiquidAmount == 0) kill = 999;
            else
            {
                // 入队只改液体队列标记；反应可能改类型，但反应后会退出此循环。
                Span<LiquidKind> neighborKinds = stackalloc LiquidKind[LiquidNeighbors.Length];
                for (int reaction = 0; reaction < ReactiveLiquids.Length; reaction++)
                {
                    LiquidKind kind = ReactiveLiquids[reaction];
                    if (source.LiquidKind == kind)
                    {
                        MergeUnderworldAt((x, y), kind);
                        AdoptSettleFrameEvents();
                        break;
                    }
                    for (int neighbor = 0; neighbor < LiquidNeighbors.Length; neighbor++)
                    {
                        (int dx, int dy) = LiquidNeighbors[neighbor];
                        if (reaction == 0) neighborKinds[neighbor] = Cell(x + dx, y + dy).LiquidKind;
                        if (neighborKinds[neighbor] == kind) EnqueueSettleCell(x + dx, y + dy);
                    }
                }
                // 反应耗尽源格后，母本仍以液体类型0继续向下检查，即使移动量为零也会唤醒下格。
                LiquidKind flowKind = source.LiquidKind == LiquidKind.None ? LiquidKind.Water : source.LiquidKind;
                TileSnapshot below = Cell(x, y + 1);
                if (!BlocksInitialLiquid(below) && (below.LiquidAmount == 0 || below.LiquidKind == flowKind) && below.LiquidAmount < byte.MaxValue)
                {
                    int moved = Math.Min(byte.MaxValue - below.LiquidAmount, source.LiquidAmount);
                    bool topUp = moved == 1 && source.LiquidAmount == byte.MaxValue;
                    if (!topUp) Cell(x, y, true).LiquidAmount -= (byte)moved;
                    ref TileSnapshot dest = ref Cell(x, y + 1, true);
                    dest.LiquidAmount += (byte)moved;
                    dest.LiquidKind = dest.LiquidAmount == 0 && flowKind == LiquidKind.Water ? LiquidKind.None : flowKind;
                    IndexSettleColumn(x, y + 1);
                    EnqueueSettleCell(x, y + 1);
                    // 下格入队可能清位，因此两格都要在 AddWater 之后置位。
                    dest.SkipLiquid = true;
                    Cell(x, y, true).SkipLiquid = true;
                    if (source.LiquidAmount > 250) Cell(x, y, true).LiquidAmount = byte.MaxValue;
                    else if (!topUp) { EnqueueSettleCell(x - 1, y); EnqueueSettleCell(x + 1, y); }
                }
                if (source.LiquidAmount > 0) LevelSettleRow(x, y);
                int amount = source.LiquidAmount;
                if (amount == initial) kill++;
                else if (amount == 254 && initial == byte.MaxValue) { Cell(x, y, true).LiquidAmount = byte.MaxValue; kill++; }
                else { EnqueueSettleCell(x, y - 1); kill = 0; }
            }
            if (source.SkipLiquid) Cell(x, y, true).SkipLiquid = false;
            _settleActive[index] = (x, y, kill);
        }

        private void LevelSettleRow(int x, int y)
        {
            TileSnapshot source = Cell(x, y);
            Span<int> offsets = stackalloc int[6];
            int count = 0;
            for (int distance = 1; distance <= 3; distance++)
            {
                int prior = count;
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    int dx = sign * distance;
                    TileSnapshot other = Cell(x + dx, y);
                    if (BlocksInitialLiquid(other) || (other.LiquidAmount > 0 && other.LiquidKind != source.LiquidKind) ||
                        (distance > 1 && other.LiquidAmount == 0)) continue;
                    offsets[count++] = dx;
                }
                if (distance == 3 && count != 6) count = prior;
                if (count - prior != 2 || source.LiquidAmount > 250) break;
            }
            if (count != 0)
            {
                int total = source.LiquidAmount < 3 ? source.LiquidAmount - 1 : source.LiquidAmount;
                for (int i = 0; i < count; i++) total += Cell(x + offsets[i], y).LiquidAmount;
                byte target = (byte)Math.Round(total / (float)(count + 1));
                if (count == 2 && target == 254 && _random.Next(30) == 0) target = byte.MaxValue;
                bool changed = false;
                for (int i = 0; i < count; i++)
                {
                    int col = x + offsets[i];
                    TileSnapshot tile = Cell(col, y);
                    bool different = tile.LiquidAmount != target;
                    changed |= different;
                    LiquidKind kind = source.LiquidKind == LiquidKind.Water && target == 0 ? LiquidKind.None : source.LiquidKind;
                    if (tile.LiquidKind != kind || different)
                    {
                        tile.LiquidKind = kind;
                        tile.LiquidAmount = target;
                        Cell(col, y, true) = tile;
                        if (target > 0) IndexSettleColumn(col, y);
                    }
                    bool wake = count == 1 ? source.LiquidAmount != target : different || (count == 3 && source.LiquidAmount != target);
                    if (wake) EnqueueSettleCell(col, y);
                }
                if (count >= 4 && source.LiquidAmount != target)
                    for (int i = 0; i < count; i++) EnqueueSettleCell(x + offsets[i], y);
                if ((count < 4 || changed || Cell(x, y - 1).LiquidAmount == 0) && source.LiquidAmount != target)
                    Cell(x, y, true).LiquidAmount = target;
            }
        }

        private void DeleteSettleCell(int index, bool stuck)
        {
            (int x, int y, _) = _settleActive![index];
            TileSnapshot source = Cell(x, y), left = Cell(x - 1, y), right = Cell(x + 1, y), below = Cell(x, y + 1);
            bool flowing = !BlocksInitialLiquid(below) && below.LiquidAmount < byte.MaxValue;
            bool retry = source.LiquidAmount >= 20 && flowing && !stuck && !BlocksInitialLiquid(source);
            if (retry) _settleActive[index] = (x, y, 0);
            else
            {
                if (source.LiquidAmount < 2)
                {
                    Cell(x, y, true).LiquidAmount = 0;
                    foreach (int dx in SettleSideOffsets)
                    {
                        if (Cell(x + dx, y).LiquidAmount < 2) Cell(x + dx, y, true).LiquidAmount = 0;
                        else EnqueueSettleCell(x + dx, y);
                    }
                }
                else if (source.LiquidAmount < 20 && (flowing || !BlocksInitialLiquid(left) && left.LiquidAmount < source.LiquidAmount ||
                    !BlocksInitialLiquid(right) && right.LiquidAmount < source.LiquidAmount)) Cell(x, y, true).LiquidAmount = 0;
                source = Cell(x, y);
                if (source.LiquidAmount < 250 && Cell(x, y - 1).LiquidAmount > 0) EnqueueSettleCell(x, y - 1);
                if (source.LiquidAmount == 0) Cell(x, y, true).LiquidKind = LiquidKind.None;
                else
                {
                    if (right.LiquidAmount is > 0 and < 250 && !BlocksInitialLiquid(right) && right.LiquidAmount != source.LiquidAmount) EnqueueSettleCell(x + 1, y);
                    if (left.LiquidAmount is > 0 and < 250 && !BlocksInitialLiquid(left) && left.LiquidAmount != source.LiquidAmount) EnqueueSettleCell(x - 1, y);
                    if (source.LiquidKind is LiquidKind.Lava or LiquidKind.Honey or LiquidKind.Shimmer)
                    {
                        MergeUnderworldAt((x, y), source.LiquidKind);
                        if (source.LiquidKind == LiquidKind.Lava) ScorchSettleGrass(x, y);
                        AdoptSettleFrameEvents();
                    }
                }
                Cell(x, y, true).CheckingLiquid = false;
                _settleActive[index] = _settleActive[^1];
                _settleActive.RemoveAt(_settleActive.Count - 1);
                LiquidCount = _settleActive.Count + _settleBuffer!.Count;
                if (_version == ChunkGenerator.RegionalSettleLiquidsAgainVersion && Cell(x, y).TileType is 82 or 83 or 84) FrameMicroHerb(x, y);
            }
        }

        private static readonly int[] SettleSideOffsets = [-1, 1];

        private void ScorchSettleGrass(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
            {
                for (int row = y - 1; row <= y + 1; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    if (!tile.HasTile) continue;
                    ushort material = tile.TileType switch { 2 or 23 or 109 or 199 or 477 or 492 => 0, 60 or 70 or 661 or 662 => 59, _ => tile.TileType };
                    if (material == tile.TileType) continue;
                    Cell(col, row, true).TileType = material;
                    FrameUnderworldReaction(col, row);
                }
            }
        }
    }
}
