using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

public interface IFinalChestPrefixes
{
    byte[] ImproveWorldgenPrefixes(byte[] itemTag, Random random);
}

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void ChangeFinalChestItems(int variant)
        {
            List<Point> order = new();
            Dictionary<Point, byte[][]> contents = new();
            foreach (BatchField? stage in _region._batch)
            {
                if (stage == null || stage == this) break;
                foreach ((int x, int y, byte[][] items) in stage.StructureChestOrder)
                {
                    Point p = new(x, y);
                    if (contents.TryAdd(p, items)) order.Add(p);
                }
                foreach (List<(int X, int Y, byte[][] Items)> entries in stage.StructureChests.Values)
                    foreach ((int x, int y, byte[][] items) in entries) contents[new Point(x, y)] = items;
            }
            foreach (Point p in order)
            {
                ChunkCoord owner = _geometry.GetChunkCoord(p.X, p.Y);
                if (!StructureChests.TryGetValue(owner, out List<(int X, int Y, byte[][] Items)>? entries)) entries = new();
                int slot = entries.FindIndex(item => item.X == p.X && item.Y == p.Y);
                byte[][] original = slot >= 0 ? entries[slot].Items : contents[p];
                byte[][]? updated = null;
                switch (variant)
                {
                    case 0: AddItem(20, 5346); break;
                    case 1:
                        IFinalChestPrefixes adapter = (IFinalChestPrefixes)_settings.StructureRules;
                        for (int i = 0; i < original.Length; i++)
                        {
                            if (original[i].Length == 0) continue;
                            byte[] improved = adapter.ImproveWorldgenPrefixes(original[i], _random);
                            if (original[i].AsSpan().SequenceEqual(improved)) continue;
                            updated ??= (byte[][])original.Clone();
                            updated[i] = improved;
                        }
                        break;
                    case 2: AddItem(15, 5001); AddItem(30, 678); break;
                    case 3: AddItem(10, 678); break;
                }
                if (updated == null) continue;
                StructureChests[owner] = entries;
                if (slot >= 0) entries[slot] = (p.X, p.Y, updated);
                else entries.Add((p.X, p.Y, updated));
                MicroUpdatedChests.Add(p);

                void AddItem(int chance, int type)
                {
                    if (_random.Next(chance) != 0 || original.Length <= 1 || original[1].Length == 0) return;
                    byte[][] slots = updated ?? original;
                    int empty = Array.FindIndex(slots, 1, item => item.Length == 0);
                    if (empty < 0) return;
                    IRegionalChestInventory addition = _settings.StructureRules.CreateChestInventory(_random);
                    addition[empty] = new RegionalChestItem(type);
                    updated ??= (byte[][])original.Clone();
                    updated[empty] = addition.CaptureItems()[empty];
                }
            }
        }
    }
}
