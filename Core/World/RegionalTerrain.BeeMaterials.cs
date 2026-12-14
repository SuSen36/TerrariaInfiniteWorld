using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal void ApplyBeeMaterials()
        {
            JungleField jungle = _region._jungle.Value;
            int width = _settings.Width, end = _settings.Height - BeeBottomMargin;
            jungle.BeeChoices(_geometry.GetChunkCoord(width - 1, 0));
            ulong[][] columns = new ulong[width][];
            for (int x = 0; x < width; x++) columns[x] = (ulong[])jungle.BeeMaterialColumns[x].Clone();

            // 源列在生成第19项时已记录。后续阶段只会在各自的 owner 足迹新增候选。
            foreach (RegionalTileField field in new RegionalTileField[] { _region._desert!, _region._islands!, _region._mushrooms! })
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in field.Changes)
                    foreach ((int index, _) in edits) Mark(owner, index);
            foreach (PassLayer? prior in _region._batch)
            {
                if (prior == null || prior._version >= _version) break;
                prior.CompleteOwners();
                foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in prior.Changes)
                    foreach ((int index, _) in edits) Mark(owner, index);
                if (prior._version == ChunkGenerator.RegionalCorruptionVersion)
                    foreach ((ChunkCoord owner, (int Index, TileSnapshot Tile)[] edits) in _region._evilSurface)
                        foreach ((int index, _) in edits) Mark(owner, index);
            }
            for (int x = 0; x < width; x++)
            {
                int next = 0;
                for (int word = 0; word < columns[x].Length; word++)
                {
                    for (ulong bits = columns[x][word]; bits != 0; bits &= bits - 1)
                    {
                        int y = word * 64 + BitOperations.TrailingZeroCount(bits);
                        if (_settings.Remix)
                        {
                            while (next < y) { SkipRemixCell(x, next); next++; }
                            next = y + 1;
                            if (SkipRemixCell(x, y)) continue;
                        }
                        ApplyBeeMaterial(x, y);
                    }
                }
                if (_settings.Remix)
                    while (next < end) { SkipRemixCell(x, next); next++; }
            }

            void Mark(ChunkCoord owner, int index)
            {
                int y = _geometry.GetChunkStartY(owner) + index % _geometry.Height;
                if (y < end)
                {
                    int x = checked((int)_geometry.GetChunkStartX(owner)) + index / _geometry.Height;
                    columns[x][y / 64] |= 1UL << (y & 63);
                }
            }
            bool SkipRemixCell(int x, int y) => x < width / 7 + _random.Next(3) || x >= width - width / 7 - _random.Next(3) ||
                y > (_region._worldSurface * 2.0 + _region._rockLayer) / 3.0 + _random.Next(3) && y < _settings.Height - 350 - _random.Next(3);
        }

        private void ApplyBeeMaterial(int x, int y)
        {
            TileSnapshot tile = Cell(x, y);
            ushort type = tile.TileType == 52 ? (ushort)62 : tile.TileType, wall = tile.WallType;
            byte color = tile.TileColor, wallColor = tile.WallColor;
            bool solid = tile.HasTile && !tile.Inactive && SolidGenerationMaterial(type) && type != 192 &&
                (_version == ChunkGenerator.RegionalSettleLiquidsVersion ? type != 137 : type != 190) &&
                (_version != ChunkGenerator.RegionalLifeCrystalsVersion || type is not (162 or 226) && (!_settings.Good || type != 56));
            if (_latePassSolid != null) solid = tile.HasTile && !tile.Inactive && _latePassSolid[type] && !_settings.StructureRules.IsSolidTop(type);
            if (_version == ChunkGenerator.RegionalQuickCleanupVersion) solid = tile.HasTile && !tile.Inactive && _lateInput.Solid[type] && !_settings.StructureRules.IsSolidTop(type);
            if ((solid || TileID.Sets.CrackedBricks[type]) && !TileID.Sets.Ore[type] && type is not (123 or 40))
            {
                if (type is 191 or 383 or 192 or 384)
                {
                    if (!_settings.Remix) type = type is 191 or 383 ? (ushort)383 : (ushort)384;
                }
                else if (type is >= 63 and <= 68) type = CrispyHoney;
                else if (type == 224) type = HoneyBlock;
                else if (type == Sand)
                {
                    if (x < BeachDistance + _random.Next(3) || x > _settings.Width - BeachDistance - _random.Next(3)) type = HoneyBlock;
                }
                else if (type is not (151 or 662 or 661 or 189 or 196 or 120 or 158 or 175 or 45 or 119 or 57 or 76 or 75 or 229 or 230 or 407 or 404) &&
                    (x <= BeachDistance - _random.Next(3) || x >= _settings.Width - BeachDistance + _random.Next(3) || type is not (397 or 396)) &&
                    type is not (10 or 203 or 25 or 137 or 138 or 141))
                {
                    if (type is 41 or 43 or 44 || TileID.Sets.CrackedBricks[type]) color = 14;
                    else if (type == 226) color = 15;
                    else if (type is not (202 or 70 or 48 or 232))
                    {
                        if (TileID.Sets.Conversion.Grass[type] || type == JungleGrassMaterial)
                            type = y > _region._holeLavaLine + _random.Next(-2, 3) + 2 ? MushroomGrass : JungleGrassMaterial;
                        else if (type is 0 or MudMaterial) type = MudMaterial;
                        else if (type != 633)
                        {
                            if (y > _region._holeLavaLine + _random.Next(-2, 3) + 2) type = CrispyHoney;
                            else if (!_settings.Remix || y > _region._worldSurface + _random.Next(-1, 2)) type = HiveMaterial;
                        }
                    }
                }
            }
            if (wall == 87) wallColor = 15;
            else if (wall is (>= 7 and <= 9) or (>= 94 and <= 99)) wallColor = 14;
            else if (wall == 63) wall = 64;
            else if (wall is not (0 or 2 or 3 or 10 or 13 or 14 or 15 or 21 or 23 or 24 or 34 or 42 or 62 or 64 or 73 or 82 or 83 or 187 or
                (>= 196 and <= 199) or (>= 204 and <= 207) or 216 or 244) && (!_settings.Remix || y > _region._worldSurface + _random.Next(-1, 2))) wall = HiveWall;
            if (type != tile.TileType || wall != tile.WallType || color != tile.TileColor || wallColor != tile.WallColor)
            {
                ref TileSnapshot target = ref Cell(x, y, true);
                target.TileType = type;
                target.WallType = wall;
                target.TileColor = color;
                target.WallColor = wallColor;
                if (_version == ChunkGenerator.RegionalQuickCleanupVersion)
                    _region._decorationCandidates!.Observe(x, y, target);
            }
            // 仅已有液体参与，地牢判定必须使用上面转换后的墙。
            if (tile.LiquidAmount > 0 && _settings.NotTheBees && y < _settings.Height - 180 && y <= _region._holeLavaLine + 2)
            {
                bool deepCoast = y > _region._rockLayer && (x < BeachDistance + 200 || x > _settings.Width - BeachDistance - 200);
                bool dungeonWall = wall is >= 7 and <= 9 or >= 94 and <= 99;
                ushort kind = deepCoast || dungeonWall ? (tile.LiquidType == LiquidID.Honey ? (ushort)LiquidID.Water : tile.LiquidType) : (ushort)LiquidID.Honey;
                if (kind != tile.LiquidType) Cell(x, y, true).LiquidType = kind;
            }
        }
    }
}
