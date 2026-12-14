using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly record struct MicroProjectile(GlobalTilePosition Tile, bool Wet, ushort Liquid, bool Hive = false);
    internal IReadOnlyList<MicroProjectile> InitialMicroProjectiles => RequireBatch(ChunkGenerator.RegionalMicroBiomesVersion).MicroProjectiles;
    internal int PublishedMicroProjectiles { get; set; }

    internal sealed partial class BatchField
    {

        internal readonly List<MicroProjectile> MicroProjectiles = new();
        private bool _microBreakingFossil;

        internal void ExcavateMicroTrack(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y);
            if (!tile.HasTile) return;
            if (tile.TileType == 57 ? _microTiles.BlocksAshRemoval(Cell(x, y - 1)) : !SmoothCanKill(x, y)) return;
            TileSnapshot below = Cell(x, y + 1);
            if (below.HasTile && below.TileType == 10 && below.FrameY is >= 594 and <= 646 && below.FrameX < 54) return;
            ushort type = tile.TileType;
            // 仅重放 KillTile_MakeTileDust 中使用 genRand 的材质判定。其他碎屑属性由客户端随机源产生。
            int choices = type switch
            {
                >= 583 and <= 589 or 634 => 10,
                633 => 6,
                641 or 370 or 171 or 2 or 477 or 204 or 478 or 243 or 244 or 109 or 492 or 58 or 76 or 77 or 684 or 37 or 32 or 23 or 24 or 661 or 25 or 27 or 34 or 42 => 2,
                31 or 35 when tile.FrameX < 36 => 2,
                231 or 238 or 352 or 385 => 3,
                254 when tile.FrameX >= 72 => tile.FrameX < 108 ? 3 : tile.FrameX < 144 ? 2 : 4,
                >= 275 and <= 282 or 285 or 286 or >= 288 and <= 299 or 309 or 310 or >= 316 and <= 318 or 339 or
                >= 358 and <= 364 or >= 391 and <= 394 or 413 or 414 or 505 or >= 521 and <= 527 or 532 or 533 or
                538 or >= 542 and <= 544 or 550 or 551 or >= 553 and <= 556 or 558 or 559 or >= 568 and <= 570 or
                580 or 582 or >= 598 and <= 612 or 619 or 620 or 629 or 632 or 640 or >= 643 and <= 645 => 3,
                _ => 0
            };
            if (choices != 0)
                for (int particle = 0; particle < (type == 231 ? 6 : 10); particle++)
                {
                    _random.Next(choices);
                    if (type == 634) _random.Next(12);
                }
            if (type == 404 && !_microBreakingFossil)
            {
                _microBreakingFossil = true;
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++)
                    {
                        if (col == x && row == y || !Cell(col, row).HasTile || Cell(col, row).TileType != 404) continue;
                        int chance = !MicroSolidTile(col, row + 1) || col == x && row == y - 1 ? 4 : 15;
                        if (_random.Next(chance) == 0) ExcavateMicroTrack(col, row);
                    }
                _microBreakingFossil = false;
            }
            if (_settings.Good && type == 57)
            {
                ReadOnlySpan<(int X, int Y)> offsets = [(-1,0), (1,0), (0,-1), (0,1), (-1,-1), (1,-1), (-1,1), (1,1)];
                foreach ((int dx, int dy) in offsets)
                {
                    int col = x + dx, row = y + dy;
                    if (!Cell(col, row).HasTile || _random.Next(2) != 0 || Cell(col, row).TileType != 57 || MicroSolidTile(col, row + 1)) continue;
                    ExcavateMicroTrack(col, row);
                    // 10×10 灰烬弹的湿碰撞盒只覆盖源格，底边位于格内第 11 像素。
                    TileSnapshot source = Cell(col, row);
                    bool wet = source.LiquidAmount > 80;
                    if (source.LiquidAmount == 0 && source.HasTile && source.Slope != 0)
                    {
                        source = Cell(col, row - 1);
                        wet = source.LiquidAmount > 0;
                    }
                    long globalX = checked(_geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0)) + col);
                    MicroProjectiles.Add(new(new GlobalTilePosition(globalX, row), wet, source.LiquidType));
                }
            }
            if (type == 51 && tile.WallType == 62) _random.Next(4);
            Cell(x, y, true);
            tile.HasTile = tile.HalfBlock = tile.InvisibleBlock = tile.FullbrightBlock = false;
            tile.FrameX = tile.FrameY = -1;
            tile.TileColor = tile.TileFrameNumber = 0;
            if (type == 58 && y > _settings.Height - 200 || type == 230 && _settings.Good && _random.Next(2) == 0)
            {
                tile.LiquidType = (ushort)LiquidID.Lava;
                tile.LiquidAmount = 128;
            }
            if (_settings.StructureRules.BlocksWaterDrawing(type)) SquareWallFrame(x, y);
            tile.TileType = 0;
            tile.Inactive = false;
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++) MicroFrame(col, row, col == x && row == y);
        }

        private static readonly (int Left, int Right, int Type)[] MicroRailFrames = [
            (-1, -1, 0), (1, 1, 0), (-1, 1, 0), (1, -1, 0), (2, 1, 0), (1, 2, 0), (1, 0, 0), (0, 1, 0), (0, 2, 0), (2, 0, 0), (2, -1, 0), (-1, 2, 0), (0, -1, 0), (-1, 0, 0), (-1, 1, 0), (1, -1, 0), (2, -1, 0), (-1, 2, 0), (0, -1, 0), (-1, 0, 0), (-1, -1, 1), (1, 1, 1), (-1, 1, 1), (1, -1, 1), (-1, 1, 0), (1, -1, 0), (2, -1, 0), (-1, 2, 0), (0, -1, 0), (-1, 0, 0), (1, 1, 2), (1, 1, 2), (0, 2, 2), (2, 0, 2), (0, 2, 2), (2, 0, 2)
        ];

        private void FrameMicroRail(int x, int y)
        {
            ref TileSnapshot rail = ref Cell(x, y);
            int mask = 0;
            for (int offset = -1; offset <= 1; offset++)
            {
                if (Cell(x - 1, y + offset).TileType == 314) mask |= 1 << (offset + 1);
                if (Cell(x + 1, y + offset).TileType == 314) mask |= 1 << (offset + 4);
            }
            int type = (uint)rail.FrameX < MicroRailFrames.Length ? MicroRailFrames[rail.FrameX].Type : 0;
            int end = -1, through = -1, back = -1;
            for (int frame = 0; frame < MicroRailFrames.Length; frame++)
            {
                (int left, int right, int kind) = MicroRailFrames[frame];
                int required = (left < 0 ? 0 : 1 << left) | (right < 0 ? 0 : 8 << right);
                if ((mask & (mask - 1)) == 0 ? mask != required : required == 0 || (mask & required) != required) continue;
                if (frame == rail.FrameY) back = frame;
                if (kind != type) continue;
                if (left >= 0 && right >= 0) { if (through < 0 || rail.FrameX == frame) through = frame; }
                else if (end < 0 || rail.FrameX == frame) end = frame;
            }
            if (through < 0 && type != 0 && end != rail.FrameX) return;
            Cell(x, y, true);
            rail.FrameX = (short)(through >= 0 ? through : Math.Max(0, end));
            rail.FrameY = (short)(through >= 0 ? back : -1);
        }

        internal void SmoothMicroTrackGround(int x, int y)
        {
            Smooth(x + 1, y); Smooth(x - 1, y); Smooth(x, y + 1); Smooth(x, y - 1); Smooth(x, y);
            void Smooth(int col, int row)
            {
                ref TileSnapshot tile = ref Cell(col, row);
                if (MicroSolidOrSloped(col, row) && SmoothCanPound(col, row))
                {
                    bool above = Cell(col, row - 1).HasTile && !Cell(col, row - 1).Inactive;
                    int mask = (above ? 8 : 0) | (MicroSolidOrSloped(col, row + 1) ? 4 : 0) | (MicroSolidOrSloped(col - 1, row) ? 2 : 0) | (MicroSolidOrSloped(col + 1, row) ? 1 : 0);
                    if (mask is not (10 or 9) || MicroSolidOrSloped(col, row - 1))
                    {
                        byte slope = mask switch { 10 => 3, 9 => 4, 6 => 1, 5 => 2, _ => 0 };
                        if (tile.Slope != slope || tile.HalfBlock != (mask == 4))
                        {
                            Cell(col, row, true);
                            tile.Slope = slope;
                            tile.HalfBlock = mask == 4;
                        }
                    }
                }
            }
        }
    }
}
