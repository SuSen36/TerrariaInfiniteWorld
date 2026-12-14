using System;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    // SolidTile2 还接受顶部实心的平台、金属锭和种植箱。
    internal static bool IsJunglePassSolid(ushort type) =>
        BatchField.IsJunglePassBlock(type) || type is 19 or 239 or 380 or 427 or (>= 435 and <= 439);

    internal sealed partial class BatchField
    {
        // 巨树阶段已将 192 从原版初建实心表中移除。
        internal static bool IsJunglePassBlock(ushort type) => type != 192 && SolidGenerationMaterial(type);

        internal bool SolidJungleCell(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            return tile.HasTile && !tile.Inactive && !tile.HalfBlock && tile.Slope == 0 && IsJunglePassBlock(tile.TileType);
        }

        // 原版 frameImportant 包含平台和回声家具在初始化循环中登记的类型。
        internal static bool IsJungleFrameImportant(ushort type) => type is
            (>= 3 and <= 5) or (>= 10 and <= 21) or 24 or (>= 26 and <= 29) or 31 or (>= 33 and <= 36) or 42 or 49 or
            50 or 55 or 61 or (>= 71 and <= 74) or (>= 77 and <= 79) or (>= 81 and <= 106) or 110 or 113 or 114 or 125 or
            126 or 128 or 129 or (>= 132 and <= 139) or (>= 141 and <= 144) or 149 or 165 or (>= 171 and <= 174) or
            178 or (>= 184 and <= 187) or 201 or 207 or 209 or 210 or 212 or (>= 215 and <= 220) or 227 or 228 or 231 or
            233 or (>= 235 and <= 247) or 254 or (>= 269 and <= 271) or (>= 275 and <= 283) or (>= 285 and <= 310) or
            314 or (>= 316 and <= 320) or 323 or 324 or 334 or 335 or (>= 337 and <= 339) or 349 or
            (>= 354 and <= 356) or (>= 358 and <= 364) or (>= 372 and <= 378) or 380 or (>= 386 and <= 395) or 405 or
            406 or (>= 410 and <= 414) or 419 or 420 or (>= 423 and <= 425) or (>= 427 and <= 429) or
            (>= 435 and <= 445) or (>= 452 and <= 457) or (>= 461 and <= 471) or 475 or 476 or 480 or
            (>= 484 and <= 491) or 493 or 494 or 497 or 499 or 505 or 506 or (>= 509 and <= 511) or
            (>= 518 and <= 527) or (>= 529 and <= 533) or 538 or (>= 542 and <= 545) or (>= 547 and <= 556) or
            (>= 558 and <= 560) or 564 or 565 or (>= 567 and <= 573) or (>= 579 and <= 617) or (>= 619 and <= 624) or
            (>= 629 and <= 632) or 634 or 637 or 639 or 640 or (>= 642 and <= 654) or (>= 656 and <= 658) or 660 or
            (>= 663 and <= 665);

    }

    internal partial class PassLayer
    {
        public void FrameJungleNeighbors(int x, int y)
        {
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++)
                    FrameJungleTile(col, row, col == x && row == y);
        }
    }

    internal abstract partial class RegionalTileField
    {
        protected internal void FrameJungleTile(int x, int y, bool reset = false)
        {
            if (x > 5 && y > 5 && x < _settings.Width - 5 && y < _settings.Height - 5)
            {
                TileSnapshot before = Cell(x, y);
                if (before.HasTile && BatchField.IsJungleFrameImportant(before.TileType) && before.LiquidAmount > 0 &&
                    !before.CheckingLiquid && !BatchField.BlocksQuickWater(before) && LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit)
                    QueueFrameLiquid(x, y);
                if (this is BatchField { IsSettlingLiquids: true } && before.HasTile && (before.TileType == 4 || _settings.StructureRules.IsPlatform(before.TileType)))
                    FrameHellNeighbor(x, y, 0);
                else if (before.HasTile && before.TileType == 26)
                {
                    if (!_destroyObject) CheckJungleAltar(x, y);
                }
                else if (before.HasTile && before.TileType is 165 or 187 or 484 or 485)
                {
                    Frame(x, y, reset);
                }
                else if (!before.HasTile || !BatchField.IsJungleFrameImportant(before.TileType))
                {
                    // 通用地形刷帧的递归会把门或火把的物件帧覆盖。每个邻格都须重新按类型分派。
                    int depth = _reframeDepth;
                    Edge merged = before.HasTile && !before.Inactive && before.TileType is 45 or 119 or 120 or 158 or 175 or 226
                        ? FrameJungleBrick(new Point(x, y), reset)
                        : before.HasTile && before.TileType is 57 or 58 or 633 or 75 or 76 ? FrameHellBrick(x, y, reset)
                        : Frame(x, y, reset, frameLiquidReaction: true, callerReframes: true);
                    _reframeDepth = depth;
                    TileSnapshot after = Cell(x, y);
                    if (before.HasTile && depth + 1 < FrameDepthLimit && before.FrameX >= 0 && before.FrameY >= 0 &&
                        before.FrameX != after.FrameX && before.FrameY != after.FrameY)
                    {
                        _reframeDepth++;
                        FrameJungleTile(x - 1, y);
                        FrameJungleTile(x + 1, y);
                        FrameJungleTile(x, y - 1);
                        FrameJungleTile(x, y + 1);
                        _reframeDepth = depth;
                        _mergeEdges = merged;
                    }
                }
            }
        }
        private Edge FrameJungleBrick(Point position, bool reset)
        {
            int x = position.X, y = position.Y;
            TileSnapshot tile = Cell(x, y);
            int material = tile.TileType;
            Span<int> neighbors = stackalloc int[8];
            for (int i = 0; i < neighbors.Length; i++)
            {
                Point step = Neighbors[i];
                TileSnapshot other = Cell(x + step.X, y + step.Y);
                int id = other.TileType switch { (>= 63 and <= 68) or 130 or 131 or 566 => 1, 668 => 0, _ => other.TileType };
                bool cut = i switch
                {
                    0 => other.Slope is 3 or 4 || tile.Slope is 1 or 2,
                    1 => other.Slope is 1 or 2 || tile.Slope is 3 or 4,
                    2 => other.Slope is 1 or 3 || tile.Slope is 2 or 4,
                    3 => other.Slope is 2 or 4 || tile.Slope is 1 or 3,
                    _ => false
                };
                int merged = !other.HasTile || cut ? -1 : Brick(id) ? material : id;
                if (merged >= 0 && merged is not (19 or 427 or (>= 435 and <= 439)) && (i == 0 && (other.HalfBlock || other.Slope is 1 or 2 || tile.Slope is 3 or 4) ||
                    i == 1 && (other.Slope is 3 or 4 || tile.Slope is 1 or 2))) merged = material;
                if (merged >= 0 && i is 2 or 3 && other.HalfBlock) merged = tile.HalfBlock ? material : other.TileType == material ? merged : -1;
                if ((i == 1 && other.HalfBlock) || tile.HalfBlock && (i == 0 || i is 2 or 3 && merged != material)) merged = -1;
                if (merged == 0) merged = material == 226 ? material : -2;
                neighbors[i] = merged;
            }
            byte variant = tile.TileFrameNumber;
            if (reset) Cell(x, y, true).TileFrameNumber = variant = (byte)_random.Next(0, 3);
            (int fx, int fy, Edge edges) = SelectFrame(neighbors, material, variant, ((x + y) & 1) != 0);
            if (fx != tile.FrameX || fy != tile.FrameY)
            {
                ref TileSnapshot framed = ref Cell(x, y, true);
                framed.FrameX = (short)fx;
                framed.FrameY = (short)fy;
            }
            return _mergeEdges = edges;

            // Initialize_TileAndNPCData 的 tileBrick 成员，母本先将这些邻块折成当前砖种再选帧。
            static bool Brick(int id) => id is 1 or 2 or 23 or 25 or 30 or (>= 37 and <= 39) or 41 or (>= 43 and <= 47) or
                53 or 54 or 57 or 59 or 60 or 70 or 75 or 76 or 109 or 112 or (>= 116 and <= 122) or 140 or 147 or 148 or
                (>= 150 and <= 164) or (>= 175 and <= 177) or (>= 179 and <= 183) or 188 or 190 or 191 or (>= 193 and <= 195) or
                (>= 198 and <= 200) or 202 or 203 or 206 or 208 or 225 or 226 or 229 or 234 or (>= 248 and <= 250) or 252 or 253 or
                (>= 255 and <= 268) or 273 or 274 or 311 or 315 or 321 or 322 or (>= 326 and <= 329) or (>= 345 and <= 348) or
                350 or 357 or 369 or 370 or 381 or 383 or 385 or 408 or 409 or (>= 415 and <= 418) or 458 or 459 or
                (>= 472 and <= 474) or (>= 477 and <= 479) or (>= 481 and <= 483) or 492 or 495 or 496 or 498 or
                (>= 500 and <= 503) or 507 or 508 or (>= 512 and <= 517) or (>= 534 and <= 537) or 539 or 540 or 562 or 563 or
                (>= 625 and <= 628) or 633 or 635 or 641 or 659 or 661 or 662 or 666 or 667 or (>= 669 and <= 692);
        }

        private void CheckJungleAltar(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int left = x - part.FrameX / 18 % 3;
            int top = y - part.FrameY % 36 / 18;
            int styleX = part.FrameX / 54 * 54;
            int styleY = part.FrameY / 36 * 36;
            bool invalid = false;
            for (int col = left; col < left + 3; col++)
            {
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    invalid |= !tile.HasTile || tile.TileType != 26 || tile.FrameX != styleX + (col - left) * 18 || tile.FrameY != styleY + (row - top) * 18;
                }
                TileSnapshot floor = Cell(col, top + 2);
                int frame = floor.FrameX / 18;
                bool platform = floor.TileType is 19 or 427 or (>= 435 and <= 439);
                bool solidTop = floor.TileType is 14 or 16 or 18 or 87 or 88 or 101 or 114 or 134 or (>= 275 and <= 281) or
                    285 or 286 or (>= 296 and <= 299) or 309 or 310 or 339 or 358 or 359 or (>= 361 and <= 364) or 376 or
                    (>= 391 and <= 394) or 405 or 413 or 414 or 469 or 532 or 533 or 538 or 542 or 544 or 550 or 551 or
                    (>= 553 and <= 556) or 558 or 559 or 582 or (>= 599 and <= 612) or 619 or 629 or 632 or 640 or (>= 643 and <= 645);
                invalid |= !floor.HasTile || floor.Inactive || floor.HalfBlock || floor.TileType is 138 or 484 or 664 or 665 ||
                    !(IsJunglePassSolid(floor.TileType) || solidTop) ||
                    floor.Slope is 1 or 2 && !(platform && frame is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
            }
            if (invalid)
            {
                _destroyObject = true;
                // Check3x2 的拆除循环包含支撑行，每次 KillTile 单独刷新九格。
                for (int col = left; col < left + 3; col++)
                    for (int row = top; row < top + 3; row++)
                    {
                        if (!Cell(col, row).HasTile || Cell(col, row).TileType != 26) continue;
                        ref TileSnapshot tile = ref Cell(col, row, true);
                        tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                        tile.TileType = tile.TileColor = tile.TileFrameNumber = 0;
                        tile.FrameX = tile.FrameY = -1;
                        for (int i = col - 1; i <= col + 1; i++)
                            for (int j = row - 1; j <= row + 1; j++) FrameJungleTile(i, j, i == col && j == row);
                    }
                _destroyObject = false;
                for (int col = left - 1; col < left + 4; col++)
                    for (int row = top - 1; row < top + 4; row++) FrameJungleTile(col, row);
            }
        }
    }
}
