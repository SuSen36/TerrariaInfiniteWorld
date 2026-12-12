using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal bool StructureNoTraps;
    internal int[] StructureHellChestItems = [];
    internal int StructureHellChestIndex;
    internal bool StructureShadowKeyGenerated;

    internal void ApplyStructureBatch(ChunkGenContext ctx, int version)
    {
        ApplyBatch(ctx, version);
        BatchField field = _batch[version - ChunkGenerator.RegionalMarbleVersion]!;
        int left = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord key = ctx.Geometry.GetChunkCoord(left, ctx.ChunkStartY);
        foreach ((StructureType type, int x, int y, Rectangle bounds) in field.PlacedStructures)
        {
            if (bounds.Right <= left || bounds.Left >= left + ctx.Geometry.Width || bounds.Bottom <= ctx.ChunkStartY || bounds.Top >= ctx.ChunkStartY + ctx.Geometry.Height) continue;
            long globalX = ctx.GlobalX(x - left);
            ChunkCoord owner = ctx.Geometry.GetChunkCoord(globalX, y);
            if (owner == ctx.Coord)
            {
                if (ctx.Chunk.StructureOrigins.Exists(origin => origin.Type == type && origin.OriginX == globalX && origin.OriginY == y)) continue;
                int width = 2 * Math.Max(x - bounds.Left, bounds.Right - x);
                int height = 2 * Math.Max(y - bounds.Top, bounds.Bottom - y);
                StructureOrigin origin = new(type, globalX, y, width, height, _regionSeed);
                ctx.Chunk.StructureOrigins.Add(origin);
                ctx.OriginRegistry.Register(origin, owner.X);
            }
            else if (!ctx.Chunk.StructureReferences.Exists(reference => reference.Type == type && reference.OriginX == globalX))
                ctx.Chunk.StructureReferences.Add(new StructureReference(type, owner.X, globalX));
        }
        if (field.StructureChests.TryGetValue(key, out List<(int X, int Y, byte[][] Items)>? entries))
            foreach ((int x, int y, byte[][] items) in entries)
            {
                long globalX = ctx.GlobalX(x - left);
                int existing = version is ChunkGenerator.RegionalMicroBiomesVersion or ChunkGenerator.RegionalFinalCleanupVersion && field.MicroUpdatedChests.Contains(new Point(x, y))
                    ? ctx.Chunk.Chests.FindIndex(chest => chest.GlobalX == globalX && chest.Y == y) : -1;
                if (existing >= 0)
                {
                    // 仅替换同一槽位的内容，保持原箱子的名称、坐标与后续遍历顺序。
                    string name = ctx.Chunk.Chests[existing].Name;
                    ctx.Chunk.Chests.RemoveAt(existing);
                    Settings.StructureRules.StoreChest(ctx.Chunk, (globalX, y), items);
                    StoredChest replacement = ctx.Chunk.Chests[^1];
                    replacement.Name = name;
                    ctx.Chunk.Chests.RemoveAt(ctx.Chunk.Chests.Count - 1);
                    ctx.Chunk.Chests.Insert(existing, replacement);
                }
                else Settings.StructureRules.StoreChest(ctx.Chunk, (globalX, y), items);
            }
    }

    private sealed partial class BatchField
    {
        internal readonly Dictionary<ChunkCoord, List<(int X, int Y, byte[][] Items)>> StructureChests = new();

        private bool PlaceStructureChest(int i, int j, int contain, int requestedStyle, ushort chestTileType = 21, bool nearCheck = false, bool trySlope = false)
        {
            int k = j;
            int leftSlope = -1, rightSlope = -1;
            for (; k < _settings.Height - 10; k++)
            {
                if (Cell(i, k).LiquidType == LiquidID.Shimmer) return false;
                leftSlope = rightSlope = -1;
                if (trySlope && Cell(i, k).HasTile && SolidGenerationMaterial(Cell(i, k).TileType))
                {
                    if (requestedStyle == 17)
                        for (int x = i - 30; x <= i + 30; x++)
                            for (int y = k - 30; y <= k + 30; y++)
                            {
                                if (x < 5 || y < 5 || x >= _settings.Width - 5 || y >= _settings.Height - 5) return false;
                                if (Cell(x, y).HasTile && Cell(x, y).TileType is 21 or 467) return false;
                            }
                    if (Cell(i - 1, k).Slope is 1 or 2) { leftSlope = Cell(i - 1, k).Slope; Cell(i - 1, k, true).Slope = 0; }
                    if (Cell(i, k).Slope is 1 or 2) { rightSlope = Cell(i, k).Slope; Cell(i, k, true).Slope = 0; }
                }
                if (_settings.Remix && i > _settings.Width * 0.37 && i < _settings.Width * 0.63 && k > _settings.Height - 250) return false;
                for (int x = i - 2; x <= i + 2; x++)
                    for (int y = k - 2; y <= k + 2; y++)
                    {
                        ref TileSnapshot tile = ref Cell(x, y);
                        if (tile.HasTile && (_settings.StructureRules.IsBoulder(tile.TileType) || tile.TileType is 26 or 237)) return false;
                    }
                if (TreeSolid(i, k)) break;
            }
            if (k >= _settings.Height - 10) return false;
            int style = requestedStyle >= 0 ? requestedStyle : contain > 0 || (_settings.Remix ? k < _settings.Height - 400 : k >= _region._worldSurface + 25) ? 1 : 0;
            if (chestTileType == 0) chestTileType = 21;
            bool desert = chestTileType == 467 && style == 10, snow = false, underworld = false;
            if (contain == 0 && k <= _settings.Height - 205 && k >= _region._worldSurface && i >= _settings.Width * 0.15 && i <= _settings.Width * 0.85 && (!_settings.Remix || k <= _region._rockLayer))
                for (int x = i - 15; x <= i + 15 && !desert; x++)
                    for (int y = k - 15; y <= k + 15; y++) desert |= Cell(x, y).WallType is 187 or 216;
            int goodChance = _settings.Anniversary ? 45 : 15;
            if (desert)
            {
                chestTileType = 467;
                style = 10;
                if (k <= (_region.DesertState.Bounds.Top * 3 + (_region.DesertState.Bounds.Bottom - 1) * 4) / 7)
                    contain = _random.Next(4) switch { 0 => 4056, 1 => 4055, 2 => 4262, _ => 4263 };
                else contain = _random.Next(3) switch { 0 => 4061, 1 => 4062, _ => 4276 };
                if (_settings.Good && _random.Next(goodChance) == 0) contain = 52;
            }
            else if (chestTileType == 21 && (style == 11 || contain == 0 && k >= _region._worldSurface + 25 && k <= _settings.Height - 205 && Cell(i, k).TileType is 147 or 161 or 162))
            {
                style = 11;
                snow = true;
                contain = _random.Next(6) switch { 0 => 670, 1 => 724, 2 => 950, 3 => _settings.Remix ? 725 : 1319, 4 => 987, _ => 1579 };
                if (_random.Next(20) == 0) contain = 997;
                if (_random.Next(50) == 0) contain = 669;
                if (_settings.Good && _random.Next(goodChance) == 0) contain = 52;
            }
            else if (contain == 0 && k > _settings.Height - 205)
            {
                underworld = true;
                style = 4;
                if (_region.StructureHellChestItems.Length == 0) throw new InvalidOperationException("Missing Reset underworld chest sequence.");
                contain = _region.StructureHellChestItems[_region.StructureHellChestIndex];
                if (_settings.Good && _random.Next(goodChance) == 0) contain = 52;
            }
            bool jungle = chestTileType == 21 && (requestedStyle == 10 || contain is 211 or 212 or 213 or 753);
            if (jungle) style = 10;
            bool water = chestTileType == 21 && style == 17;
            if ((jungle || water) && _settings.Good && _random.Next(goodChance) == 0) contain = 52;
            bool mushroom = chestTileType == 21 && style == 32;
            if (mushroom && _settings.Good && _random.Next(goodChance) == 0) contain = 52;
            bool livingWood = style == 12;
            if (livingWood && _settings.Good && _random.Next(goodChance) == 0) contain = 52;
            bool dungeon = chestTileType == 21 && style != 0 && k >= _region._worldSurface && _settings.StructureRules.IsDungeonWall(Cell(i, k).WallType);
            bool pyramid = chestTileType == 21 && contain is 848 or 857 or 934;
            bool sky = chestTileType == 21 && (style == 13 || contain is 159 or 65 or 158 or 2219);
            if (sky && _settings.Remix && !_settings.Good)
            {
                if (_settings.Crimson) style = 43;
                else
                {
                    chestTileType = 467;
                    style = 3;
                }
            }
            if (_region.StructureNoTraps && style == 1 && (!_settings.Remix || _random.Next(3) == 0))
            {
                style = 4;
                chestTileType = 467;
            }
            bool allowed = true;
            for (int x = i - 1; x <= i; x++)
            {
                if (!StructureSupport(x, k) || _settings.StructureRules.IsBoulder(Cell(x, k).TileType)) allowed = false;
                for (int y = k - 2; y < k; y++)
                    if (Cell(x, y).HasTile && !BreaksForChest(Cell(x, y).TileType) || Cell(x, y).LiquidAmount != 0 && Cell(x, y).LiquidType == LiquidID.Lava) allowed = false;
            }
            if (allowed && nearCheck)
                for (int x = Math.Max(0, i - 27); x < Math.Min(_settings.Width, i + 23) && allowed; x++)
                    for (int y = Math.Max(0, k - 10); y < Math.Min(_settings.Height, k + 6); y++)
                        if (Cell(x, y).HasTile && Cell(x, y).TileType is 21 or 467) { allowed = false; break; }
            if (!allowed)
            {
                if (leftSlope >= 0) Cell(i - 1, k, true).Slope = (byte)leftSlope;
                if (rightSlope >= 0) Cell(i, k, true).Slope = (byte)rightSlope;
                return false;
            }
            for (int x = i - 1; x <= i; x++)
                for (int y = k - 2; y < k; y++)
                    if (Cell(x, y).HasTile) ClearChestTile(x, y);
            for (int dx = 0; dx < 2; dx++)
                for (int dy = 0; dy < 2; dy++)
                {
                    ref TileSnapshot tile = ref Cell(i - 1 + dx, k - 2 + dy, true);
                    tile.HasTile = true;
                    tile.TileType = chestTileType;
                    tile.FrameX = (short)((style * 2 + dx) * 18);
                    tile.FrameY = (short)(dy * 18);
                }
            if (underworld) _region.StructureHellChestIndex = (_region.StructureHellChestIndex + 1) % _region.StructureHellChestItems.Length;
            IRegionalChestInventory items = _settings.StructureRules.CreateChestInventory(_random);
            int slot = 0;
            while (slot == 0)
            {
                bool shallow = (double)k < _region._worldSurface + 25.0;
                if (_settings.Remix)
                {
                    shallow = (double)k >= (_region._rockLayer + (double)((_settings.Height - 350) * 2)) / 3.0;
                }
                if ((style == 0 && shallow) || pyramid)
                {
                    if (contain > 0)
                    {
                        items[slot] = new RegionalChestItem(contain);
                        items.RollPrefix(slot);
                        slot++;
                        switch (contain)
                        {
                        case 848:
                            items[slot] = new RegionalChestItem(866);
                            slot++;
                            break;
                        case 832:
                            items[slot] = new RegionalChestItem(933);
                            slot++;
                            if (_random.Next(6) == 0)
                            {
                                int num11 = _random.Next(2);
                                switch (num11)
                                {
                                case 0:
                                    num11 = 4429;
                                    break;
                                case 1:
                                    num11 = 4427;
                                    break;
                                }
                                items[slot] = new RegionalChestItem(num11);
                                slot++;
                            }
                            break;
                        }
                        if (_settings.Anniversary && pyramid)
                        {
                            items[slot++] = new RegionalChestItem(848);
                            items[slot++] = new RegionalChestItem(866);
                        }
                    }
                    else
                    {
                        int num12 = _random.Next(10);
                        if (num12 == 0)
                        {
                            items[slot] = new RegionalChestItem(280);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 1)
                        {
                            items[slot] = new RegionalChestItem(281);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 2)
                        {
                            items[slot] = new RegionalChestItem(284);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 3)
                        {
                            items[slot] = new RegionalChestItem(285);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 4)
                        {
                            items[slot] = new RegionalChestItem(953);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 5)
                        {
                            items[slot] = new RegionalChestItem(946);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 6)
                        {
                            items[slot] = new RegionalChestItem(3068);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 7)
                        {
                            if (_settings.Remix)
                            {
                                items[slot] = new RegionalChestItem(517);
                                items.RollPrefix(slot);
                            }
                            else
                            {
                                items[slot] = new RegionalChestItem(3069);
                                items.RollPrefix(slot);
                            }
                        }
                        if (num12 == 8)
                        {
                            items[slot] = new RegionalChestItem(3084);
                            items.RollPrefix(slot);
                        }
                        if (num12 == 9)
                        {
                            items[slot] = new RegionalChestItem(4341);
                            items.RollPrefix(slot);
                        }
                        slot++;
                    }
                    if (_random.Next(6) == 0)
                    {
                        int stack = _random.Next(40, 76);
                        items[slot] = new RegionalChestItem(282);
                        items.Stack(slot) = stack;
                        slot++;
                    }
                    if (_random.Next(6) == 0)
                    {
                        int stack2 = _random.Next(150, 301);
                        items[slot] = new RegionalChestItem(279);
                        items.Stack(slot) = stack2;
                        slot++;
                    }
                    if (_random.Next(6) == 0)
                    {
                        items[slot] = new RegionalChestItem(3093);
                        items.Stack(slot) = 1;
                        if (_random.Next(5) == 0)
                        {
                            items.Stack(slot) += _random.Next(2);
                        }
                        if (_random.Next(10) == 0)
                        {
                            items.Stack(slot) += _random.Next(3);
                        }
                        slot++;
                    }
                    if (_random.Next(6) == 0)
                    {
                        items[slot] = new RegionalChestItem(4345);
                        items.Stack(slot) = 1;
                        if (_random.Next(5) == 0)
                        {
                            items.Stack(slot) += _random.Next(2);
                        }
                        if (_random.Next(10) == 0)
                        {
                            items.Stack(slot) += _random.Next(3);
                        }
                        slot++;
                    }
                    if (_random.Next(3) == 0)
                    {
                        items[slot] = new RegionalChestItem(168);
                        items.Stack(slot) = _random.Next(3, 6);
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num13 = _random.Next(2);
                        int stack3 = _random.Next(8) + 3;
                        if (num13 == 0)
                        {
                            items[slot] = new RegionalChestItem((_settings.Copper == 7 ? 20 : 703));
                        }
                        if (num13 == 1)
                        {
                            items[slot] = new RegionalChestItem((_settings.Iron == 6 ? 22 : 704));
                        }
                        items.Stack(slot) = stack3;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int stack4 = _random.Next(50, 101);
                        items[slot] = new RegionalChestItem(965);
                        items.Stack(slot) = stack4;
                        slot++;
                    }
                    if (_random.Next(3) != 0)
                    {
                        int num14 = _random.Next(2);
                        int stack5 = _random.Next(26) + 25;
                        if (num14 == 0)
                        {
                            items[slot] = new RegionalChestItem(40);
                        }
                        if (num14 == 1)
                        {
                            items[slot] = new RegionalChestItem(42);
                        }
                        items.Stack(slot) = stack5;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int stack6 = _random.Next(3) + 3;
                        items[slot] = new RegionalChestItem(28);
                        items.Stack(slot) = stack6;
                        slot++;
                    }
                    if (_random.Next(3) != 0)
                    {
                        items[slot] = new RegionalChestItem(2350);
                        items.Stack(slot) = _random.Next(3, 6);
                        slot++;
                    }
                    if (_random.Next(3) > 0)
                    {
                        int num15 = _random.Next(6);
                        int stack7 = _random.Next(1, 3);
                        if (num15 == 0)
                        {
                            items[slot] = new RegionalChestItem(292);
                        }
                        if (num15 == 1)
                        {
                            items[slot] = new RegionalChestItem(298);
                        }
                        if (num15 == 2)
                        {
                            items[slot] = new RegionalChestItem(299);
                        }
                        if (num15 == 3)
                        {
                            items[slot] = new RegionalChestItem(290);
                        }
                        if (num15 == 4)
                        {
                            items[slot] = new RegionalChestItem(2322);
                        }
                        if (num15 == 5)
                        {
                            items[slot] = new RegionalChestItem(2325);
                        }
                        items.Stack(slot) = stack7;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num16 = _random.Next(2);
                        int stack8 = _random.Next(11) + 10;
                        if (num16 == 0)
                        {
                            items[slot] = new RegionalChestItem(8);
                        }
                        if (num16 == 1)
                        {
                            items[slot] = new RegionalChestItem(31);
                        }
                        items.Stack(slot) = stack8;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        items[slot] = new RegionalChestItem(72);
                        items.Stack(slot) = _random.Next(10, 30);
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        items[slot] = new RegionalChestItem(9);
                        items.Stack(slot) = _random.Next(50, 100);
                        slot++;
                    }
                }
                else if ((!_settings.Remix && (double)k < _region._rockLayer) || (_settings.Remix && (double)k > _region._rockLayer && k < _settings.Height - 250))
                {
                    if (contain > 0)
                    {
                        if (contain == 832)
                        {
                            items[slot] = new RegionalChestItem(933);
                            slot++;
                        }
                        items[slot] = new RegionalChestItem(contain);
                        items.RollPrefix(slot);
                        slot++;
                        if (water)
                        {
                            if (_random.Next(2) == 0) items[slot++] = new RegionalChestItem(4425);
                            if (_random.Next(2) == 0) items[slot++] = new RegionalChestItem(4460);
                        }
                        if (sky && _random.Next(40) == 0)
                        {
                            items[slot++] = new RegionalChestItem(4978);
                        }
                        if (livingWood && _random.Next(10) == 0)
                        {
                            int num17 = _random.Next(2);
                            switch (num17)
                            {
                            case 0:
                                num17 = 4429;
                                break;
                            case 1:
                                num17 = 4427;
                                break;
                            }
                            items[slot] = new RegionalChestItem(num17);
                            slot++;
                        }
                        if (dungeon && (!_region.StructureShadowKeyGenerated || _random.Next(3) == 0))
                        {
                            _region.StructureShadowKeyGenerated = true;
                            items[slot] = new RegionalChestItem(329);
                            slot++;
                        }
                    }
                    else
                    {
                        switch (_random.Next(6))
                        {
                        case 0:
                            items[slot] = new RegionalChestItem(49);
                            items.RollPrefix(slot);
                            break;
                        case 1:
                            items[slot] = new RegionalChestItem(50);
                            items.RollPrefix(slot);
                            break;
                        case 2:
                            items[slot] = new RegionalChestItem(53);
                            items.RollPrefix(slot);
                            break;
                        case 3:
                            items[slot] = new RegionalChestItem(54);
                            items.RollPrefix(slot);
                            break;
                        case 4:
                            items[slot] = new RegionalChestItem(5011);
                            items.RollPrefix(slot);
                            break;
                        default:
                            items[slot] = new RegionalChestItem(975);
                            items.RollPrefix(slot);
                            break;
                        }
                        slot++;
                        if (_random.Next(20) == 0)
                        {
                            items[slot] = new RegionalChestItem(997);
                            items.RollPrefix(slot);
                            slot++;
                        }
                        else if (_random.Next(20) == 0)
                        {
                            items[slot] = new RegionalChestItem(930);
                            items.RollPrefix(slot);
                            slot++;
                            items[slot] = new RegionalChestItem(931);
                            items.Stack(slot) = _random.Next(26) + 25;
                            slot++;
                        }
                        if (mushroom && _random.Next(2) == 0) items[slot++] = new RegionalChestItem(4450);
                        if (mushroom && _random.Next(3) == 0)
                        {
                            items[slot++] = new RegionalChestItem(4779);
                            items[slot++] = new RegionalChestItem(4780);
                            items[slot++] = new RegionalChestItem(4781);
                        }
                    }
                    if (desert)
                    {
                        if (_random.Next(3) == 0)
                        {
                            items[slot] = new RegionalChestItem(4423);
                            items.Stack(slot) = _random.Next(10, 20);
                            slot++;
                        }
                    }
                    else if (_random.Next(3) == 0)
                    {
                        items[slot] = new RegionalChestItem(166);
                        items.Stack(slot) = _random.Next(10, 20);
                        slot++;
                    }
                    if (_random.Next(5) == 0)
                    {
                        items[slot] = new RegionalChestItem(52);
                        slot++;
                    }
                    if (_random.Next(3) == 0)
                    {
                        int stack9 = _random.Next(50, 101);
                        items[slot] = new RegionalChestItem(965);
                        items.Stack(slot) = stack9;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num18 = _random.Next(2);
                        int stack10 = _random.Next(10) + 5;
                        if (num18 == 0)
                        {
                            items[slot] = new RegionalChestItem((_settings.Iron == 6 ? 22 : 704));
                        }
                        if (num18 == 1)
                        {
                            items[slot] = new RegionalChestItem((_settings.Silver == 9 ? 21 : 705));
                        }
                        items.Stack(slot) = stack10;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num19 = _random.Next(2);
                        int stack11 = _random.Next(25) + 25;
                        if (num19 == 0)
                        {
                            items[slot] = new RegionalChestItem(40);
                        }
                        if (num19 == 1)
                        {
                            items[slot] = new RegionalChestItem(42);
                        }
                        items.Stack(slot) = stack11;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int stack12 = _random.Next(3) + 3;
                        items[slot] = new RegionalChestItem(28);
                        items.Stack(slot) = stack12;
                        slot++;
                    }
                    if (_random.Next(3) > 0)
                    {
                        int num20 = _random.Next(9);
                        int stack13 = _random.Next(1, 3);
                        if (num20 == 0)
                        {
                            items[slot] = new RegionalChestItem(289);
                        }
                        if (num20 == 1)
                        {
                            items[slot] = new RegionalChestItem(298);
                        }
                        if (num20 == 2)
                        {
                            items[slot] = new RegionalChestItem(299);
                        }
                        if (num20 == 3)
                        {
                            items[slot] = new RegionalChestItem(290);
                        }
                        if (num20 == 4)
                        {
                            items[slot] = new RegionalChestItem(303);
                        }
                        if (num20 == 5)
                        {
                            items[slot] = new RegionalChestItem(291);
                        }
                        if (num20 == 6)
                        {
                            items[slot] = new RegionalChestItem(304);
                        }
                        if (num20 == 7)
                        {
                            items[slot] = new RegionalChestItem(2322);
                        }
                        if (num20 == 8)
                        {
                            items[slot] = new RegionalChestItem(2329);
                        }
                        items.Stack(slot) = stack13;
                        slot++;
                    }
                    if (_random.Next(3) != 0)
                    {
                        int stack14 = _random.Next(2, 5);
                        items[slot] = new RegionalChestItem(2350);
                        items.Stack(slot) = stack14;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int stack15 = _random.Next(11) + 10;
                        if (style == 11)
                        {
                            items[slot] = new RegionalChestItem(974);
                        }
                        else
                        {
                            items[slot] = new RegionalChestItem(8);
                        }
                        items.Stack(slot) = stack15;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        items[slot] = new RegionalChestItem(72);
                        items.Stack(slot) = _random.Next(50, 90);
                        slot++;
                    }
                }
                else if (k < _settings.Height - 250 || (_settings.Remix && (requestedStyle == 7 || requestedStyle == 14)))
                {
                    if (contain > 0)
                    {
                        items[slot] = new RegionalChestItem(contain);
                        items.RollPrefix(slot);
                        slot++;
                        if (snow && _random.Next(5) == 0)
                        {
                            items[slot] = new RegionalChestItem(3199);
                            slot++;
                        }
                        if (desert)
                        {
                            if (_random.Next(7) == 0)
                            {
                                items[slot] = new RegionalChestItem(4346);
                                slot++;
                            }
                            if (_random.Next(15) == 0)
                            {
                                items[slot] = new RegionalChestItem(4066);
                                slot++;
                            }
                        }
                        if (jungle && _random.Next(6) == 0)
                        {
                            items[slot++] = new RegionalChestItem(3360);
                            items[slot++] = new RegionalChestItem(3361);
                        }
                        if (jungle && _random.Next(10) == 0) items[slot++] = new RegionalChestItem(4426);
                        if (water)
                        {
                            if (_random.Next(2) == 0) items[slot++] = new RegionalChestItem(4425);
                            if (_random.Next(2) == 0) items[slot++] = new RegionalChestItem(4460);
                        }
                        if (dungeon && (!_region.StructureShadowKeyGenerated || _random.Next(3) == 0))
                        {
                            _region.StructureShadowKeyGenerated = true;
                            items[slot] = new RegionalChestItem(329);
                            slot++;
                        }
                    }
                    else
                    {
                        int num21 = _random.Next(7);
                        bool flag14 = k > _region._holeLavaLine;
                        if (_settings.Remix)
                        {
                            flag14 = (double)k > _region._worldSurface && (double)k < _region._rockLayer;
                        }
                        int maxValue = 20;
                        if (_settings.Anniversary)
                        {
                            maxValue = 15;
                        }
                        if (_random.Next(maxValue) == 0 && flag14)
                        {
                            items[slot] = new RegionalChestItem(906);
                            items.RollPrefix(slot);
                        }
                        else if (_random.Next(15) == 0)
                        {
                            items[slot] = new RegionalChestItem(997);
                            items.RollPrefix(slot);
                        }
                        else
                        {
                            if (num21 == 0)
                            {
                                items[slot] = new RegionalChestItem(49);
                                items.RollPrefix(slot);
                            }
                            if (num21 == 1)
                            {
                                items[slot] = new RegionalChestItem(50);
                                items.RollPrefix(slot);
                            }
                            if (num21 == 2)
                            {
                                items[slot] = new RegionalChestItem(53);
                                items.RollPrefix(slot);
                            }
                            if (num21 == 3)
                            {
                                items[slot] = new RegionalChestItem(54);
                                items.RollPrefix(slot);
                            }
                            if (num21 == 4)
                            {
                                items[slot] = new RegionalChestItem(5011);
                                items.RollPrefix(slot);
                            }
                            if (num21 == 5)
                            {
                                items[slot] = new RegionalChestItem(975);
                                items.RollPrefix(slot);
                            }
                            if (num21 == 6)
                            {
                                items[slot] = new RegionalChestItem(930);
                                items.RollPrefix(slot);
                                slot++;
                                items[slot] = new RegionalChestItem(931);
                                items.Stack(slot) = _random.Next(26) + 25;
                            }
                        }
                        slot++;
                        if (mushroom && _random.Next(2) == 0) items[slot++] = new RegionalChestItem(4450);
                        else if (mushroom)
                        {
                            items[slot++] = new RegionalChestItem(4779);
                            items[slot++] = new RegionalChestItem(4780);
                            items[slot++] = new RegionalChestItem(4781);
                        }
                    }
                    if (_random.Next(5) == 0)
                    {
                        items[slot] = new RegionalChestItem(43);
                        slot++;
                    }
                    if (_random.Next(3) == 0)
                    {
                        items[slot] = new RegionalChestItem(167);
                        slot++;
                    }
                    if (_random.Next(4) == 0)
                    {
                        items[slot] = new RegionalChestItem(51);
                        items.Stack(slot) = _random.Next(26) + 25;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num22 = _random.Next(2);
                        int stack16 = _random.Next(8) + 3;
                        if (num22 == 0)
                        {
                            items[slot] = new RegionalChestItem((_settings.Gold == 8 ? 19 : 706));
                        }
                        if (num22 == 1)
                        {
                            items[slot] = new RegionalChestItem((_settings.Silver == 9 ? 21 : 705));
                        }
                        items.Stack(slot) = stack16;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num23 = _random.Next(2);
                        int stack17 = _random.Next(26) + 25;
                        if (num23 == 0)
                        {
                            items[slot] = new RegionalChestItem(41);
                        }
                        if (num23 == 1)
                        {
                            items[slot] = new RegionalChestItem(279);
                        }
                        items.Stack(slot) = stack17;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int stack18 = _random.Next(3) + 3;
                        items[slot] = new RegionalChestItem(188);
                        items.Stack(slot) = stack18;
                        slot++;
                    }
                    if (_random.Next(3) > 0)
                    {
                        int num24 = _random.Next(6);
                        int stack19 = _random.Next(1, 3);
                        if (num24 == 0)
                        {
                            items[slot] = new RegionalChestItem(296);
                        }
                        if (num24 == 1)
                        {
                            items[slot] = new RegionalChestItem(295);
                        }
                        if (num24 == 2)
                        {
                            items[slot] = new RegionalChestItem(299);
                        }
                        if (num24 == 3)
                        {
                            items[slot] = new RegionalChestItem(302);
                        }
                        if (num24 == 4)
                        {
                            items[slot] = new RegionalChestItem(303);
                        }
                        if (num24 == 5)
                        {
                            items[slot] = new RegionalChestItem(305);
                        }
                        items.Stack(slot) = stack19;
                        slot++;
                    }
                    if (_random.Next(3) > 1)
                    {
                        int num25 = _random.Next(6);
                        int stack20 = _random.Next(1, 3);
                        if (num25 == 0)
                        {
                            items[slot] = new RegionalChestItem(301);
                        }
                        if (num25 == 1)
                        {
                            items[slot] = new RegionalChestItem(297);
                        }
                        if (num25 == 2)
                        {
                            items[slot] = new RegionalChestItem(304);
                        }
                        if (num25 == 3)
                        {
                            items[slot] = new RegionalChestItem(2329);
                        }
                        if (num25 == 4)
                        {
                            items[slot] = new RegionalChestItem(2351);
                        }
                        if (num25 == 5)
                        {
                            items[slot] = new RegionalChestItem(2326);
                        }
                        items.Stack(slot) = stack20;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int stack21 = _random.Next(2, 5);
                        items[slot] = new RegionalChestItem(2350);
                        items.Stack(slot) = stack21;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num26 = _random.Next(2);
                        int stack22 = _random.Next(15) + 15;
                        if (num26 == 0)
                        {
                            if (style == 11)
                            {
                                items[slot] = new RegionalChestItem(974);
                            }
                            else
                            {
                                items[slot] = new RegionalChestItem(8);
                            }
                        }
                        if (num26 == 1)
                        {
                            items[slot] = new RegionalChestItem(282);
                        }
                        items.Stack(slot) = stack22;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        items[slot] = new RegionalChestItem(73);
                        items.Stack(slot) = _random.Next(1, 3);
                        slot++;
                    }
                }
                else
                {
                    if (contain > 0)
                    {
                        items[slot] = new RegionalChestItem(contain);
                        items.RollPrefix(slot);
                        slot++;
                        if (underworld && _random.Next(5) == 0)
                        {
                            items[slot] = new RegionalChestItem(5010);
                            slot++;
                        }
                        if (underworld && _random.Next(10) == 0)
                        {
                            items[slot] = new RegionalChestItem(4443);
                            slot++;
                        }
                        if (underworld && _random.Next(10) == 0)
                        {
                            items[slot] = new RegionalChestItem(4737);
                            slot++;
                        }
                        if (underworld && _random.Next(10) == 0)
                        {
                            items[slot] = new RegionalChestItem(4551);
                            slot++;
                        }
                    }
                    else
                    {
                        int num27 = _random.Next(4);
                        if (num27 == 0)
                        {
                            items[slot] = new RegionalChestItem(49);
                            items.RollPrefix(slot);
                        }
                        if (num27 == 1)
                        {
                            items[slot] = new RegionalChestItem(50);
                            items.RollPrefix(slot);
                        }
                        if (num27 == 2)
                        {
                            items[slot] = new RegionalChestItem(53);
                            items.RollPrefix(slot);
                        }
                        if (num27 == 3)
                        {
                            items[slot] = new RegionalChestItem(54);
                            items.RollPrefix(slot);
                        }
                        slot++;
                    }
                    if (_random.Next(3) == 0)
                    {
                        items[slot] = new RegionalChestItem(167);
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num28 = _random.Next(2);
                        int stack23 = _random.Next(15) + 15;
                        if (num28 == 0)
                        {
                            items[slot] = new RegionalChestItem(117);
                        }
                        if (num28 == 1)
                        {
                            items[slot] = new RegionalChestItem((_settings.Gold == 8 ? 19 : 706));
                        }
                        items.Stack(slot) = stack23;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num29 = _random.Next(2);
                        int stack24 = _random.Next(25) + 50;
                        if (num29 == 0)
                        {
                            items[slot] = new RegionalChestItem(265);
                        }
                        if (num29 == 1)
                        {
                            if (_settings.Silver == 168)
                            {
                                items[slot] = new RegionalChestItem(4915);
                            }
                            else
                            {
                                items[slot] = new RegionalChestItem(278);
                            }
                        }
                        items.Stack(slot) = stack24;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int stack25 = _random.Next(6) + 15;
                        items[slot] = new RegionalChestItem(227);
                        items.Stack(slot) = stack25;
                        slot++;
                    }
                    if (_random.Next(4) > 0)
                    {
                        int num30 = _random.Next(8);
                        int stack26 = _random.Next(1, 3);
                        if (num30 == 0)
                        {
                            items[slot] = new RegionalChestItem(296);
                        }
                        if (num30 == 1)
                        {
                            items[slot] = new RegionalChestItem(295);
                        }
                        if (num30 == 2)
                        {
                            items[slot] = new RegionalChestItem(293);
                        }
                        if (num30 == 3)
                        {
                            items[slot] = new RegionalChestItem(288);
                        }
                        if (num30 == 4)
                        {
                            items[slot] = new RegionalChestItem(294);
                        }
                        if (num30 == 5)
                        {
                            items[slot] = new RegionalChestItem(297);
                        }
                        if (num30 == 6)
                        {
                            items[slot] = new RegionalChestItem(304);
                        }
                        if (num30 == 7)
                        {
                            items[slot] = new RegionalChestItem(2323);
                        }
                        items.Stack(slot) = stack26;
                        slot++;
                    }
                    if (_random.Next(3) > 0)
                    {
                        int num31 = _random.Next(8);
                        int stack27 = _random.Next(1, 3);
                        if (num31 == 0)
                        {
                            items[slot] = new RegionalChestItem(305);
                        }
                        if (num31 == 1)
                        {
                            items[slot] = new RegionalChestItem(301);
                        }
                        if (num31 == 2)
                        {
                            items[slot] = new RegionalChestItem(302);
                        }
                        if (num31 == 3)
                        {
                            items[slot] = new RegionalChestItem(288);
                        }
                        if (num31 == 4)
                        {
                            items[slot] = new RegionalChestItem(300);
                        }
                        if (num31 == 5)
                        {
                            items[slot] = new RegionalChestItem(2351);
                        }
                        if (num31 == 6)
                        {
                            items[slot] = new RegionalChestItem(2348);
                        }
                        if (num31 == 7)
                        {
                            items[slot] = new RegionalChestItem(2345);
                        }
                        items.Stack(slot) = stack27;
                        slot++;
                    }
                    if (_random.Next(3) == 0)
                    {
                        int stack28 = _random.Next(1, 3);
                        if (_random.Next(2) == 0)
                        {
                            items[slot] = new RegionalChestItem(2350);
                        }
                        else
                        {
                            items[slot] = new RegionalChestItem(4870);
                        }
                        items.Stack(slot) = stack28;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        int num32 = _random.Next(2);
                        int stack29 = _random.Next(15) + 15;
                        if (num32 == 0)
                        {
                            items[slot] = new RegionalChestItem(8);
                        }
                        if (num32 == 1)
                        {
                            items[slot] = new RegionalChestItem(282);
                        }
                        items.Stack(slot) = stack29;
                        slot++;
                    }
                    if (_random.Next(2) == 0)
                    {
                        items[slot] = new RegionalChestItem(73);
                        items.Stack(slot) = _random.Next(2, 5);
                        slot++;
                    }
                }
                if (slot > 0 && chestTileType == 21)
                {
                    if (style == 10 && _random.Next(4) == 0)
                    {
                        items[slot] = new RegionalChestItem(2204);
                        slot++;
                    }
                    if (style == 11 && _random.Next(7) == 0)
                    {
                        items[slot] = new RegionalChestItem(2198);
                        slot++;
                    }
                    if (sky && _random.Next(3) == 0)
                    {
                        items[slot] = new RegionalChestItem(2197);
                        slot++;
                    }
                    if (sky)
                    {
                        int num33 = _random.Next(6);
                        if (num33 == 0)
                        {
                            items[slot] = new RegionalChestItem(5258);
                        }
                        if (num33 == 1)
                        {
                            items[slot] = new RegionalChestItem(5226);
                        }
                        if (num33 == 2)
                        {
                            items[slot] = new RegionalChestItem(5254);
                        }
                        if (num33 == 3)
                        {
                            items[slot] = new RegionalChestItem(5238);
                        }
                        if (num33 == 4)
                        {
                            items[slot] = new RegionalChestItem(5255);
                        }
                        if (num33 == 5)
                        {
                            items[slot] = new RegionalChestItem(5388);
                        }
                        slot++;
                    }
                    if (sky)
                    {
                        items[slot] = new RegionalChestItem(751);
                        items.Stack(slot) = _random.Next(50, 101);
                        slot++;
                    }
                    if (style == 16) items[slot++] = new RegionalChestItem(2195);
                    if (_settings.StructureRules.IsDungeonWall(Cell(i, k).WallType) && _random.Next(8) == 0)
                    {
                        items[slot] = new RegionalChestItem(2192);
                        slot++;
                    }
                    if (style is >= 23 and <= 27 && _random.Next(2) == 0)
                    {
                        items[slot] = new RegionalChestItem(5234);
                        slot++;
                    }
                    if (style == 16)
                    {
                        if (_random.Next(5) == 0) items[slot++] = new RegionalChestItem(2767);
                        else
                        {
                            items[slot] = new RegionalChestItem(2766);
                            items.Stack(slot++) = _random.Next(3, 8);
                        }
                    }
                }
                if (slot <= 0 || chestTileType != 467)
                {
                    continue;
                }
                if (sky && _random.Next(3) == 0)
                {
                    items[slot] = new RegionalChestItem(2197);
                    slot++;
                }
                if (sky)
                {
                    int num34 = _random.Next(5);
                    if (num34 == 0)
                    {
                        items[slot] = new RegionalChestItem(5258);
                    }
                    if (num34 == 1)
                    {
                        items[slot] = new RegionalChestItem(5226);
                    }
                    if (num34 == 2)
                    {
                        items[slot] = new RegionalChestItem(5254);
                    }
                    if (num34 == 3)
                    {
                        items[slot] = new RegionalChestItem(5238);
                    }
                    if (num34 == 4)
                    {
                        items[slot] = new RegionalChestItem(5255);
                    }
                    slot++;
                }
                if (sky)
                {
                    items[slot] = new RegionalChestItem(751);
                    items.Stack(slot) = _random.Next(50, 101);
                    slot++;
                }
                if (style == 13 && _random.Next(2) == 0)
                {
                    items[slot] = new RegionalChestItem(5234);
                    slot++;
                }
            }
            ChunkCoord owner = _geometry.GetChunkCoord(i - 1, k - 2);
            if (!StructureChests.TryGetValue(owner, out List<(int X, int Y, byte[][] Items)>? chests)) StructureChests.Add(owner, chests = new());
            chests.Add((i - 1, k - 2, items.CaptureItems()));
            StructureChestOrder.Add(chests[^1]);
            return true;
        }
    }
}
