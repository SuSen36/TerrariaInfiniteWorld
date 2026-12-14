using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using static TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules.OceanSandPass;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal partial class PassLayer
    {
        public (int Top, int Bottom)[] FindFallingRows(bool sandOnly)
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
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in field.Changes)
                    foreach ((int index, TileSnapshot tile) in edits)
                        if (materials[tile.TileType]) IncludeIndex(owner, index);
            }
            for (int version = ChunkGenerator.RegionalMarbleVersion; version < _version; version++)
            {
                // 矿脉只写矿石类型，不会增加沙或下落材料。实际读格时仍会应用矿脉。
                if (version == ChunkGenerator.RegionalShiniesVersion) continue;
                PassLayer prior = _region._batch[version - ChunkGenerator.RegionalMarbleVersion]!;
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
