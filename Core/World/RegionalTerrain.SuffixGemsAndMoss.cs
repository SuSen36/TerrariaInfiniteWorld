using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateIceGems()
        {
            RegionalSnow snow = _region.Snow;
            for (int attempt = 0; attempt < _settings.Width * 0.25; attempt++)
            {
                int y = _random.Next(snow.GemMinY, snow.GemEndY);
                (int left, int right) = snow.Row(y);
                int x = _random.Next(left, right);
                if (Cell(x, y) is not { HasTile: true, TileType: 147 or 161 or 162 or 224 }) continue;
                int minX = x - _random.Next(1, 4), maxX = x + _random.Next(1, 4);
                int minY = y - _random.Next(1, 4), maxY = y + _random.Next(1, 4);
                int roll = _random.Next(12);
                int style = roll switch { < 3 => 0, < 6 => 1, < 8 => 2, < 10 => 3, 10 => 4, _ => 5 };
                for (int col = minX; col < maxX; col++)
                for (int row = minY; row < maxY; row++)
                    if (!Cell(col, row).HasTile) PlaceSuffixGrowth((col, row), 178, style);
            }
        }

        private void GenerateRandomGems()
        {
            for (int attempt = 0; attempt < _settings.Width; attempt++)
            {
                int x = _random.Next(20, _settings.Width - 20), y = _random.Next(_region._rockLayer, _settings.Height - 300);
                TileSnapshot tile = Cell(x, y);
                if (tile.HasTile || tile.LiquidKind == LiquidKind.Lava || tile.WallType == 27 || _settings.StructureRules.IsDungeonWall(tile.WallType)) continue;
                int roll = _random.Next(12);
                PlaceSuffixGrowth((x, y), 178, roll switch { < 3 => 0, < 6 => 1, < 8 => 2, < 10 => 3, 10 => 4, _ => 5 });
            }
            for (int attempt = 0; attempt < _settings.Width; attempt++)
            {
                int x = _random.Next(20, _settings.Width - 20), y = _random.Next(_region._worldSurface, _settings.Height - 300);
                TileSnapshot tile = Cell(x, y);
                if (tile.HasTile || tile.LiquidKind == LiquidKind.Lava || tile.WallType is not (216 or 187)) continue;
                int minX = x - _random.Next(1, 4), maxX = x + _random.Next(1, 4);
                int minY = y - _random.Next(1, 4), maxY = y + _random.Next(1, 4);
                for (int col = minX; col < maxX; col++)
                for (int row = minY; row < maxY; row++)
                    if (!Cell(col, row).HasTile) PlaceSuffixGrowth((col, row), 178, 6);
            }
        }

        private void GenerateMossGrass()
        {
            foreach ((long globalX, ulong[]?[] groups) in _region._suffixCandidates!.Columns)
            {
                int x = ChunkGeometry.FloorMod(globalX, _settings.Width);
                foreach (int y in SuffixCandidates.Rows(groups[6]))
                {
                    if (!InsideDecorationRegion(x, y, 5) || !Cell(x, y).HasTile) continue;
                    if (!Cell(x - 1, y).HasTile) PlaceSuffixGrowth((x - 1, y), 184, 0);
                    if (!Cell(x + 1, y).HasTile) PlaceSuffixGrowth((x + 1, y), 184, 0);
                    if (!Cell(x, y - 1).HasTile) PlaceSuffixGrowth((x, y - 1), 184, 0);
                    if (!Cell(x, y + 1).HasTile) PlaceSuffixGrowth((x, y + 1), 184, 0);
                }
            }
        }

        private void PlaceSuffixGrowth((int X, int Y) at, ushort type, int style)
        {
            (int x, int y) = at;
            if (!PreparePlantPlacement(at, type)) return;
            int checks = type == 184 ? 2 : 1;
            for (int check = 0; check < checks; check++)
            {
                if (!Supports(x - 1, y, true, check) && !Supports(x + 1, y, true, check) && !Supports(x, y - 1, false, check) && !Supports(x, y + 1, false, check)) continue;
                ref TileSnapshot tile = ref Cell(x, y, true);
                tile.HasTile = true;
                tile.TileType = type;
                tile.FrameX = (short)(style * 18);
                tile.FrameY = (short)(_random.Next(3) * 18);
                FrameDecorationSquare(x, y);
            }
            if (Cell(x, y).HasTile) FrameDecorationSquare(x, y);

            bool Supports(int col, int row, bool side, int check)
            {
                TileSnapshot support = Cell(col, row);
                bool material = type == 178 ? !side || !_settings.DecorationRules.IsClosedDoor(support.TileType) : check == 0 ? _settings.DecorationRules.Moss[support.TileType] : TileID.Sets.tileMossBrick[support.TileType];
                return support.HasTile && !support.Inactive && !support.HalfBlock && support.Slope == 0 && DecorationMaterialSolid(support.TileType) && material;
            }
        }

        internal void FrameSuffixDecoration(int x, int y, int material)
        {
            if (material == 165) CheckTight(x, y);
            else if (material == 178) FrameDecorationGem(x, y);
            else if (material == 184) FrameSuffixMoss(x, y);
            else if (material == 185) FrameSmallPile(x, y);
            else if (!_destroyingPile) CheckLargePile(x, y);
        }

        private void FrameSuffixMoss(int x, int y)
        {
            int variant = _random.Next(3) * 18;
            for (int side = 0; side <= 4; side++)
            {
                if (side == 4) { KillDecorationTile(x, y); break; }
                TileSnapshot support = side switch { 0 => Cell(x, y + 1), 1 => Cell(x, y - 1), 2 => Cell(x - 1, y), _ => Cell(x + 1, y) };
                if (!support.HasTile || side == 0 && (support.HalfBlock || support.Slope is 1 or 2) || side == 1 && support.Slope is 3 or 4) continue;
                int color = support.TileType switch { 179 or 512 => 0, 180 or 513 => 1, 181 or 514 => 2, 182 or 515 => 3, 183 or 516 => 4, 381 or 517 => 5, 534 or 535 => 6, 536 or 537 => 7, 539 or 540 => 8, 625 or 626 => 9, 627 or 628 => 10, _ => -1 };
                if (color < 0) continue;
                ref TileSnapshot moss = ref Cell(x, y, true);
                moss.FrameX = (short)(22 * color);
                if (moss.FrameY < side * 54 || moss.FrameY > side * 54 + 36) moss.FrameY = (short)(side * 54 + variant);
                break;
            }
        }
    }
}
