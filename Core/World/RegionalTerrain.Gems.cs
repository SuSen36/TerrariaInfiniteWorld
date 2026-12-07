using System;
using System.Drawing;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateGems()
        {
            ushort gem = TileID.Sapphire;
            RegionalTileRunner runner = new(_settings, _random, (x, y, _) =>
            {
                // 六种宝石均有 tileStone 标志，只有底层类型为石的格子可被替换，包括未激活格。
                if (Cell(x, y).TileType == TileID.Stone) Cell(x, y, true).TileType = gem;
            });
            for (gem = TileID.Sapphire; gem <= TileID.Diamond; gem++)
            {
                double factor = gem switch
                {
                    TileID.Sapphire => 0.3, TileID.Ruby => 0.1, TileID.Emerald => 0.25,
                    TileID.Topaz => 0.45, TileID.Amethyst => 0.5, TileID.Diamond => 0.05,
                    _ => throw new InvalidOperationException()
                };
                double count = _settings.Width * factor * 0.2;
                for (int attempt = 0; attempt < count; attempt++)
                {
                    int x, y;
                    do
                    {
                        x = _random.Next(_settings.Width);
                        y = _random.Next(_region._worldSurface, _settings.Height);
                    } while (Cell(x, y).TileType != TileID.Stone);
                    runner.Run((x, y), (_random.Next(2, 6), _random.Next(3, 7), 0, 0));
                }
            }

            (int Top, int Bottom)[] rows = FindFallingRows(sandOnly: true);
            Rectangle desert = _region.DesertState.Underground;
            for (int step = 1; step >= -1; step -= 2)
            {
                int start = step == 1 ? 5 : _settings.Width - 5;
                int stop = _settings.Width - start;
                for (int x = start; x != stop; x += step)
                {
                    if (x > desert.Left && x < desert.Right) continue;
                    int next = x + step;
                    int bottom = Math.Min(_settings.Height - 11, rows[x].Bottom);
                    for (int y = Math.Max(10, rows[x].Top); y <= bottom; y++)
                    {
                        TileSnapshot top = Cell(x, y), support = Cell(x, y + 1);
                        if (!top.HasTile || !support.HasTile || !TileID.Sets.Conversion.Sand[top.TileType] || !TileID.Sets.Conversion.Sand[support.TileType]) continue;
                        if (Cell(next, y).HasTile || Cell(next, y + 1).HasTile) continue;
                        int floor = y + 2;
                        while (floor < _settings.Height && !Cell(next, floor).HasTile) floor++;
                        if (floor == _settings.Height) continue;
                        int target = floor - 1;
                        Cell(x, y, true).HasTile = false;
                        ref TileSnapshot landed = ref Cell(next, target, true);
                        landed.HasTile = true;
                        landed.TileType = top.TileType;
                        rows[next].Top = Math.Min(rows[next].Top, target);
                        rows[next].Bottom = Math.Max(rows[next].Bottom, target);
                    }
                }
            }
        }

        private (int Top, int Bottom)[] FindFallingRows(bool sandOnly)
        {
            (int Top, int Bottom)[] rows = new (int, int)[_settings.Width];
            Array.Fill(rows, (_settings.Height, -1));
            // 前序未激活的材料也可在后继阶段被激活；候选区间仅按底层类型收集，写前复读实格。
            foreach (OceanOwner owner in _region._ocean.Value.Owners.Values)
                foreach ((int x, int top, int end) in owner.Columns)
                {
                    Include(x, top);
                    Include(x, end - 1);
                }
            _region._sandPatches.Value.IncludeColumnLimits(rows);
            foreach ((int x, (int top, int bottom)) in _region._dunes.Value.SandRows)
            {
                Include(x, top);
                Include(x, bottom);
            }
            bool[] materials = sandOnly ? TileID.Sets.Conversion.Sand : TileID.Sets.Falling;
            foreach (RegionalTileField field in new RegionalTileField[] { _region._desert!, _region._islands!, _region._mushrooms! })
            {
                foreach ((ChunkCoord owner, JungleBlock block) in field.Edits)
                    foreach (int index in block.Modified)
                        if (materials[block.Tiles[index].TileType]) IncludeIndex(owner, index);
            }
            for (int version = ChunkGenerator.RegionalMarbleVersion; version < _version; version++)
            {
                BatchField prior = _region._batch[version - ChunkGenerator.RegionalMarbleVersion]!;
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] changes) in prior.Changes)
                    foreach ((int index, TileSnapshot tile) in changes)
                        if (materials[tile.TileType]) IncludeIndex(owner, index);
            }
            return rows;

            void IncludeIndex(ChunkCoord owner, int index)
            {
                Include(checked((int)_geometry.GetChunkStartX(owner)) + index / _geometry.Height,
                        _geometry.GetChunkStartY(owner) + index % _geometry.Height);
            }
            void Include(int x, int y)
            {
                rows[x].Top = Math.Min(rows[x].Top, y);
                rows[x].Bottom = Math.Max(rows[x].Bottom, y);
            }
        }
    }
}
