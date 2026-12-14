using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class LateDecorationCandidates
    {
        internal sealed class CoastalColumn(int height)
        {
            internal readonly ulong[] Sand = new ulong[(height + 63) / 64];
            internal readonly ulong[] Wet = new ulong[(height + 63) / 64];
            internal readonly ulong[] Active = new ulong[(height + 63) / 64];
            internal readonly ulong[] DryAir = new ulong[(height + 63) / 64];
            internal readonly ulong[] Cleanup = new ulong[(height + 63) / 64];
        }

        private CoastalColumn?[]? _coastalColumns;

        internal CoastalColumn CoastalAt(int x) => _coastalColumns?[x] ?? throw new InvalidOperationException("Missing production owner input for coastal cleanup.");

        internal void ObserveCoastalCleanup(long globalX, int y, in TileSnapshot tile)
        {
            int x = ChunkGeometry.FloorMod(globalX, _width);
            _coastalColumns ??= new CoastalColumn?[_width];
            CoastalColumn column = _coastalColumns[x] ??= new CoastalColumn(_height);
            int word = y / 64;
            ulong bit = 1UL << (y & 63);
            bool sand = tile.HasTile && TileID.Sets.Conversion.Sand[tile.TileType];
            bool special = tile.HasTile && (tile.Slope is 1 or 2 || tile.LiquidAmount > 0 && TileID.Sets.SlowlyDiesInWater[tile.TileType]) ||
                tile.TileType is 137 or 162 or 31 or 12 or 639 or 28 or 26 or 237 || TileID.Sets.BasicChest[tile.TileType] || tile.WallType is 13 or 14 or 87 && tile.LiquidAmount > 0;
            column.Wet[word] = (column.Wet[word] & ~bit) | (tile.LiquidAmount > 0 ? bit : 0);
            column.Sand[word] = (column.Sand[word] & ~bit) | (sand ? bit : 0);
            column.Active[word] = (column.Active[word] & ~bit) | (tile.HasTile ? bit : 0);
            column.DryAir[word] = (column.DryAir[word] & ~bit) | (!tile.HasTile && tile.LiquidAmount == 0 ? bit : 0);
            column.Cleanup[word] = (column.Cleanup[word] & ~bit) | (special ? bit : 0);
        }
    }

    internal abstract partial class RegionalTileField
    {
        protected internal HashSet<(int X, int Y)>? _cleanupTouched;
    }
}
