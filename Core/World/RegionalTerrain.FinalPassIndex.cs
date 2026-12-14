using System;
using System.Collections.Generic;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal FinalPassIndex FinalIndex => _finalPassIndex ?? throw new InvalidOperationException("Missing final pass index.");

    internal enum FinalMask { Water, Seaweed, Ice, Evil, Active, Shimmer, Sapling, Wire, Cleanup, ShimmerTree, Typed, GemGround, Wall, Special, Convertible, AnyLiquid, Dirt, Cloud }

    internal sealed class FinalPassIndex
    {
        private readonly int _width, _stride;
        private readonly bool _special;
        private readonly ulong[][] _bits;
        private readonly uint _enabledLayers;
        private readonly ulong[] _occupied;
        private long _lastColumnX;
        private int _lastColumnOffset;

        internal FinalPassIndex(int width, int height, bool special = false)
        {
            _width = width;
            _special = special;
            _stride = (height + 63) / 64;
            _bits = new ulong[Enum.GetValues<FinalMask>().Length][];
            int layers = special ? _bits.Length : (int)FinalMask.Special;
            _enabledLayers = (1U << layers) - 1;
            int words = checked(width * _stride);
            _occupied = new ulong[words];
            for (int layer = 0; layer < _bits.Length; layer++)
                _bits[layer] = layer < layers ? new ulong[words] : Array.Empty<ulong>();
        }

        internal void Observe(long globalX, int y, TileSnapshot tile)
        {
            if (globalX != _lastColumnX)
            {
                _lastColumnOffset = ChunkGeometry.FloorMod(globalX, _width) * _stride;
                _lastColumnX = globalX;
            }
            int word = _lastColumnOffset + y / 64;
            ulong bit = 1UL << (y & 63);
            uint matches = 0;
            ushort type = tile.TileType;
            if (_special)
            {
                Set(FinalMask.Special, type is 20 or 109 or 147 or 477 or 492 or 633 or 661 or 662 or 2 or 5 or 12 or 19 or 23 or 25 or 41 or 43 or 44 or 52 or 53 or 57 or 58 or 59 or 60 or 62 or 70 or 71 or 105 or 137 or 138 or 151 or 187 or 189 or 190 or 191 or 192 or 196 or 199 or 202 or 203 or 226 or 323 or 375 or 382 or 396 or 397 or 460 or 467 or 481 or 482 or 483 or 518 or 519 or 528 or 571 or 578 or 596 or 616 or 637 or 7 or 166 or 6 or 167 or 40 or 123 or 56 or 230 or 229 or 659 or 82 or 83 or 84 ||
                    tile.WallType is 7 or 8 or 9 or >= 94 and <= 99 or 34 or 73 or 74 or 80 or 82 or 86 or 87 or 178 or 180 or 187 or 216 or 244);
                Set(FinalMask.Convertible, type is 1 or 2 or 23 or 25 or 199 or 203 or 109 or 117 or 60 or 661 or 662 or 477 or 492 or 161 or 163 or 164 or 200 or 53 or 112 or 116 or 234 or 397 or 398 or 399 or 402 or 396 or 400 or 401 or 403 or 32 or 352 or 69 or 655 or 179 or 180 or 181 or 182 or 183 or 381 or 534 or 536 or 539 or 625 or 627 || tile.WallType != 0);
                Set(FinalMask.AnyLiquid, tile.LiquidAmount != 0 || tile.LiquidType is (ushort)LiquidID.Honey or (ushort)LiquidID.Lava or (ushort)LiquidID.Shimmer);
                Set(FinalMask.Dirt, tile.HasTile && type == 0);
                Set(FinalMask.Cloud, tile.HasTile && type is (189 or 196 or 460));
            }
            Set(FinalMask.Wall, tile.WallType != 0);
            Set(FinalMask.Water, tile.LiquidAmount > 0);
            Set(FinalMask.Seaweed, type is 53 or 549);
            Set(FinalMask.Ice, type is 147 or 161);
            Set(FinalMask.Evil, type is 25 or 203);
            Set(FinalMask.Active, tile.HasTile);
            Set(FinalMask.Shimmer, tile.LiquidType == LiquidID.Shimmer);
            Set(FinalMask.Typed, type != 0);
            Set(FinalMask.GemGround, tile.HasTile && type is (1 or 25 or 117 or 203 or 182 or 180 or 179 or 381 or 183 or 181 or 534 or 536 or 539 or 625 or 627));
            Set(FinalMask.Sapling, type == 590);
            Set(FinalMask.Wire, tile.WireRed);
            Set(FinalMask.ShimmerTree, type == 5 && tile.HasTile && tile.LiquidType == LiquidID.Shimmer && tile.LiquidAmount > 0);
            Set(FinalMask.Cleanup, type is 5 or 10 or 11 or 26 or 28 or 72 or 137 or 165 or 187 or 323 or 485 or 596 or 616 or 634 or >= 583 and <= 589 ||
                tile.HasTile && type is (53 or 112 or 234 or 224 or 123 or 138 or 484 or 664 or 665 or 314 or 332) ||
                (tile.WallType is 7 or 8 or 9 or >= 94 and <= 99) && (tile.LiquidType == LiquidID.Lava || tile.HasTile && type == 56) ||
                tile.WallType is (187 or 216) && tile.LiquidAmount > 0 || tile.LiquidAmount is > 0 and < 255);

            ref ulong occupied = ref _occupied[word];
            // 同一个入口也接收后续 edit 和特殊种子刷新，已有候选必须能整行清零。
            if ((occupied & bit) != 0)
            {
                for (uint layers = _enabledLayers & ~matches; layers != 0; layers &= layers - 1)
                {
                    ref ulong entry = ref _bits[BitOperations.TrailingZeroCount(layers)][word];
                    if ((entry & bit) != 0) entry &= ~bit;
                }
                if (matches == 0) occupied &= ~bit;
            }
            else if (matches != 0) occupied |= bit;

            for (uint layers = matches; layers != 0; layers &= layers - 1)
                _bits[BitOperations.TrailingZeroCount(layers)][word] |= bit;

            void Set(FinalMask layer, bool present) => matches |= present ? 1U << (int)layer : 0;
        }

        internal ReadOnlySpan<ulong> Column(FinalMask layer, int x) => _bits[(int)layer].AsSpan(x * _stride, _stride);

        internal bool Has(FinalMask layer, int x, int y) => (_bits[(int)layer][x * _stride + y / 64] & (1UL << (y & 63))) != 0;

        internal IEnumerable<int> Rows(FinalMask layer, int x, int top, int end, bool reverse = false)
        {
            ulong[] column = _bits[(int)layer];
            int offset = x * _stride;
            for (int step = 0; top < end && step <= (end - 1) / 64 - top / 64; step++)
            {
                int word = reverse ? (end - 1) / 64 - step : top / 64 + step;
                ulong remaining = ulong.MaxValue;
                ulong bits = column[offset + word];
                if (layer == FinalMask.Wall) bits &= ~((bits >> 1) | (word + 1 < _stride ? column[offset + word + 1] << 63 : 0));
                while (bits != 0)
                {
                    int index = reverse ? 63 - BitOperations.LeadingZeroCount(bits) : BitOperations.TrailingZeroCount(bits);
                    remaining &= reverse ? (1UL << index) - 1 : ulong.MaxValue << index << 1;
                    int y = word * 64 + index;
                    if (y >= top && y < end) yield return y;
                    bits = column[offset + word];
                    if (layer == FinalMask.Wall) bits &= ~((bits >> 1) | (word + 1 < _stride ? column[offset + word + 1] << 63 : 0));
                    bits &= remaining;
                }
            }
        }
    }
}
