using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly record struct MicroProjectile(GlobalTilePosition Tile, bool Wet, ushort Liquid, bool Hive = false);
    internal IReadOnlyList<MicroProjectile> InitialMicroProjectiles => _batch[ChunkGenerator.RegionalMicroBiomesVersion - ChunkGenerator.RegionalMarbleVersion]!.MicroProjectiles;
    internal int PublishedMicroProjectiles { get; set; }

    private sealed partial class BatchField
    {
        private sealed class MicroTracks(BatchField field)
        {
            private readonly Dictionary<Point, List<Point>> _trackCells = new();

            private bool TrackNearby(int x, int y)
            {
                for (int cx = Math.Max(0, x - 30) >> 5; cx <= (x + 30) >> 5; cx++)
                {
                    for (int cy = Math.Max(0, y - 30) >> 5; cy <= (y + 30) >> 5; cy++)
                    {
                        Point key = new(cx, cy);
                        if (!_trackCells.TryGetValue(key, out List<Point>? tracks))
                        {
                            tracks = new();
                            for (int col = cx * 32; col < Math.Min(cx * 32 + 32, field._settings.Width); col++)
                                for (int row = cy * 32; row < Math.Min(cy * 32 + 32, field._settings.Height); row++)
                                    if (IsMinecartTrack(col, row)) tracks.Add(new Point(col, row));
                            _trackCells.Add(key, tracks);
                        }
                        foreach (Point track in tracks)
                            if (Math.Abs(track.X - x) <= 30 && Math.Abs(track.Y - y) <= 30 && IsMinecartTrack(track.X, track.Y)) return true;
                    }
                }
                return false;
            }

            private enum TrackPlacementState
            {
                Available,
                Obstructed,
                Invalid
            }

            private enum TrackSlope : sbyte
            {
                Up = -1,
                Straight,
                Down
            }

            private enum TrackMode : byte
            {
                Normal,
                Tunnel
            }
            private struct TrackHistory(int x, int y, TrackSlope slope)
            {
                public int X = x;

                public int Y = y;

                public TrackSlope Slope = slope;

                public TrackMode Mode = TrackMode.Normal;
            }

            private static readonly ushort[] InvalidWalls = new ushort[20]
            {
                7, 94, 95, 8, 98, 99, 9, 96, 97, 3,
                83, 68, 62, 78, 87, 86, 42, 74, 27, 149
            };

            private static readonly ushort[] InvalidTiles = new ushort[24]
            {
                383, 384, 15, 304, 30, 321, 245, 246, 240, 241,
                242, 16, 34, 158, 377, 94, 10, 19, 86, 219,
                484, 190, 664, 665
            };

            private readonly TrackHistory[] _history = new TrackHistory[4096];

            private readonly TrackHistory[] _rewriteHistory = new TrackHistory[25];

            private int _xDirection;

            private int _length;

            private int playerHeight = 6;

            public bool Place(Point origin, int minLength, int maxLength)
            {
                if (!FindSuitableOrigin(ref origin))
                {
                    return false;
                }
                CreateTrackStart(origin);
                if (!FindPath(minLength, maxLength))
                {
                    return false;
                }
                PlacePath();
                return true;
            }

            private void PlacePath()
            {
                bool[] array = new bool[_length];
                for (int i = 0; i < _length; i++)
                {
                    if (field._random.Next(7) == 0)
                    {
                        playerHeight = field._random.Next(5, 9);
                    }
                    for (int j = 0; j < playerHeight; j++)
                    {
                        if (field.Cell(_history[i].X, _history[i].Y - j - 1).WallType == 244)
                        {
                            field.Cell(_history[i].X, _history[i].Y - j - 1, true).WallType = 0;
                        }
                        if (field.Cell(_history[i].X, _history[i].Y - j).WallType == 244)
                        {
                            field.Cell(_history[i].X, _history[i].Y - j, true).WallType = 0;
                        }
                        if (field.Cell(_history[i].X, _history[i].Y - j + 1).WallType == 244)
                        {
                            field.Cell(_history[i].X, _history[i].Y - j + 1, true).WallType = 0;
                        }
                        if (field.Cell(_history[i].X, _history[i].Y - j).TileType == 135)
                        {
                            array[i] = true;
                        }
                        field.ExcavateMicroTrack(_history[i].X, _history[i].Y - j);
                    }
                }
                for (int k = 0; k < _length; k++)
                {
                    if (field._random.Next(7) == 0)
                    {
                        playerHeight = field._random.Next(5, 9);
                    }
                    TrackHistory trackHistory = _history[k];
                    field.SmoothMicroTrackGround(trackHistory.X, trackHistory.Y + 1);
                    field.SmoothMicroTrackGround(trackHistory.X, trackHistory.Y - playerHeight);
                    bool wire = field.Cell(trackHistory.X, trackHistory.Y).WireRed;
                    if (array[k] && k < _length && k > 0 && _history[k - 1].Y == trackHistory.Y && _history[k + 1].Y == trackHistory.Y)
                    {
                        field.Cell(trackHistory.X, trackHistory.Y, true) = new TileSnapshot { HasTile = true, TileType = 314, FrameX = 20, FrameY = -1 };
                        for (int col = trackHistory.X - 1; col <= trackHistory.X + 1; col++)
                            for (int row = trackHistory.Y - 1; row <= trackHistory.Y + 1; row++) field.MicroFrame(col, row, col == trackHistory.X && row == trackHistory.Y);
                    }
                    else
                    {
                        field.Cell(trackHistory.X, trackHistory.Y, true) = new TileSnapshot { HasTile = true, TileType = 314, WallType = field.Cell(trackHistory.X, trackHistory.Y).WallType };
                    }
                    field.Cell(trackHistory.X, trackHistory.Y, true).WireRed = wire;
                    Point key = new(trackHistory.X >> 5, trackHistory.Y >> 5);
                    if (_trackCells.TryGetValue(key, out List<Point>? cached)) cached.Add(new Point(trackHistory.X, trackHistory.Y));
                    if (k == 0)
                    {
                        continue;
                    }
                    for (int l = 0; l < 8; l++)
                    {
                        field.MicroFrames(_history[k - 1].X, _history[k - 1].Y - l, true);
                    }
                    if (k == _length - 1)
                    {
                        for (int m = 0; m < playerHeight; m++)
                        {
                            field.MicroFrames(trackHistory.X, trackHistory.Y - m, true);
                        }
                    }
                }
            }

            private void CreateTrackStart(Point origin)
            {
                _xDirection = ((origin.X <= field._settings.Width / 2) ? 1 : (-1));
                _length = 1;
                for (int i = 0; i < _history.Length; i++)
                {
                    _history[i] = new TrackHistory(origin.X + i * _xDirection, origin.Y + i, TrackSlope.Down);
                }
            }

            private bool FindPath(int minLength, int maxLength)
            {
                int length = _length;
                while (_length < _history.Length - 100)
                {
                    TrackSlope slope = ((_history[_length - 1].Slope != TrackSlope.Up) ? TrackSlope.Down : TrackSlope.Straight);
                    AppendToHistory(slope);
                    TrackPlacementState trackPlacementState = TryRewriteHistoryToAvoidTiles();
                    if (trackPlacementState == TrackPlacementState.Invalid)
                    {
                        break;
                    }
                    length = _length;
                    TrackPlacementState trackPlacementState2 = trackPlacementState;
                    while (trackPlacementState2 != TrackPlacementState.Available)
                    {
                        trackPlacementState2 = CreateTunnel();
                        if (trackPlacementState2 == TrackPlacementState.Invalid)
                        {
                            break;
                        }
                        length = _length;
                    }
                    if (_length >= maxLength)
                    {
                        break;
                    }
                }
                _length = Math.Min(maxLength, length);
                if (_length < minLength)
                {
                    return false;
                }
                SmoothTrack();
                return GetHistorySegmentPlacementState(0, _length) != TrackPlacementState.Invalid;
            }

            private TrackPlacementState CreateTunnel()
            {
                TrackSlope trackSlope = TrackSlope.Straight;
                int num = 10;
                TrackPlacementState trackPlacementState = TrackPlacementState.Invalid;
                int x = _history[_length - 1].X;
                int y = _history[_length - 1].Y;
                for (TrackSlope trackSlope2 = TrackSlope.Up; trackSlope2 <= TrackSlope.Down; trackSlope2++)
                {
                    TrackPlacementState trackPlacementState2 = TrackPlacementState.Invalid;
                    for (int i = 1; i < num; i++)
                    {
                        trackPlacementState2 = CalculateStateForLocation(x + i * _xDirection, y + i * (int)trackSlope2);
                        switch (trackPlacementState2)
                        {
                            default:
                                trackSlope = trackSlope2;
                                num = i;
                                trackPlacementState = trackPlacementState2;
                                break;
                            case TrackPlacementState.Obstructed:
                                continue;
                            case TrackPlacementState.Invalid:
                                break;
                        }
                        break;
                    }
                    if (trackPlacementState != TrackPlacementState.Available && trackPlacementState2 == TrackPlacementState.Obstructed && (trackPlacementState != TrackPlacementState.Obstructed || trackSlope != TrackSlope.Straight))
                    {
                        trackSlope = trackSlope2;
                        num = 10;
                        trackPlacementState = trackPlacementState2;
                    }
                }
                if (_length == 0 || !CanSlopesTouch(_history[_length - 1].Slope, trackSlope))
                {
                    RewriteSlopeDirection(_length - 1, TrackSlope.Straight);
                }
                _history[_length - 1].Mode = TrackMode.Tunnel;
                for (int j = 1; j < num; j++)
                {
                    AppendToHistory(trackSlope, TrackMode.Tunnel);
                }
                return trackPlacementState;
            }

            private void AppendToHistory(TrackSlope slope, TrackMode mode = TrackMode.Normal)
            {
                _history[_length] = new TrackHistory(_history[_length - 1].X + _xDirection, (int)_history[_length - 1].Y + (int)slope, slope);
                _history[_length].Mode = mode;
                _length++;
            }

            private TrackPlacementState TryRewriteHistoryToAvoidTiles()
            {
                int num = _length - 1;
                int num2 = Math.Min(_length, _rewriteHistory.Length);
                for (int i = 0; i < num2; i++)
                {
                    _rewriteHistory[i] = _history[num - i];
                }
                while (num >= _length - num2)
                {
                    if (_history[num].Slope == TrackSlope.Down)
                    {
                        TrackPlacementState historySegmentPlacementState = GetHistorySegmentPlacementState(num, _length - num);
                        if (historySegmentPlacementState == TrackPlacementState.Available)
                        {
                            return historySegmentPlacementState;
                        }
                        RewriteSlopeDirection(num, TrackSlope.Straight);
                    }
                    num--;
                }
                if (GetHistorySegmentPlacementState(num + 1, _length - (num + 1)) == TrackPlacementState.Available)
                {
                    return TrackPlacementState.Available;
                }
                for (num = _length - 1; num >= _length - num2 + 1; num--)
                {
                    if (_history[num].Slope == TrackSlope.Straight)
                    {
                        TrackPlacementState historySegmentPlacementState2 = GetHistorySegmentPlacementState(_length - num2, num2);
                        if (historySegmentPlacementState2 == TrackPlacementState.Available)
                        {
                            return historySegmentPlacementState2;
                        }
                        RewriteSlopeDirection(num, TrackSlope.Up);
                    }
                }
                for (int j = 0; j < num2; j++)
                {
                    _history[_length - 1 - j] = _rewriteHistory[j];
                }
                RewriteSlopeDirection(_length - 1, TrackSlope.Straight);
                return GetHistorySegmentPlacementState(num + 1, _length - (num + 1));
            }

            private void RewriteSlopeDirection(int index, TrackSlope slope)
            {
                int num = slope - _history[index].Slope;
                _history[index].Slope = slope;
                for (int i = index; i < _length; i++)
                {
                    _history[i].Y += num;
                }
            }

            private TrackPlacementState GetHistorySegmentPlacementState(int startIndex, int length)
            {
                TrackPlacementState result = TrackPlacementState.Available;
                for (int i = startIndex; i < startIndex + length; i++)
                {
                    TrackPlacementState trackPlacementState = CalculateStateForLocation(_history[i].X, _history[i].Y);
                    switch (trackPlacementState)
                    {
                        case TrackPlacementState.Invalid:
                            return trackPlacementState;
                        case TrackPlacementState.Obstructed:
                            if (_history[i].Mode != TrackMode.Tunnel)
                            {
                                result = trackPlacementState;
                            }
                            break;
                    }
                }
                return result;
            }

            private void SmoothTrack()
            {
                int num = _length - 1;
                bool flag = false;
                for (int num2 = _length - 1; num2 >= 0; num2--)
                {
                    if (flag)
                    {
                        num = Math.Min(num2 + 15, num);
                        if (_history[num2].Y >= _history[num].Y)
                        {
                            for (int i = num2 + 1; _history[i].Y > _history[num2].Y; i++)
                            {
                                _history[i].Y = _history[num2].Y;
                                _history[i].Slope = TrackSlope.Straight;
                            }
                            if (_history[num2].Y == _history[num].Y)
                            {
                                flag = false;
                            }
                        }
                    }
                    else if (_history[num2].Y > _history[num].Y)
                    {
                        flag = true;
                    }
                    else
                    {
                        num = num2;
                    }
                }
            }

            private static bool CanSlopesTouch(TrackSlope leftSlope, TrackSlope rightSlope)
            {
                if (leftSlope != rightSlope && leftSlope != TrackSlope.Straight)
                {
                    return rightSlope == TrackSlope.Straight;
                }
                return true;
            }

            private bool FindSuitableOrigin(ref Point origin)
            {
                TrackPlacementState trackPlacementState;
                while ((trackPlacementState = CalculateStateForLocation(origin.X, origin.Y)) != TrackPlacementState.Obstructed)
                {
                    origin.Y++;
                    if (trackPlacementState == TrackPlacementState.Invalid)
                    {
                        return false;
                    }
                }
                origin.Y--;
                return CalculateStateForLocation(origin.X, origin.Y) == TrackPlacementState.Available;
            }

            private TrackPlacementState CalculateStateForLocation(int x, int y)
            {
                for (int i = 0; i < 6; i++)
                {
                    if (IsLocationInvalid(x, y - i))
                    {
                        return TrackPlacementState.Invalid;
                    }
                }
                for (int j = 0; j < 6; j++)
                {
                    if (IsMinecartTrack(x, y + j))
                    {
                        return TrackPlacementState.Invalid;
                    }
                }
                for (int k = 0; k < 6; k++)
                {
                    if (field.MicroSolidTile(x, y - k))
                    {
                        return TrackPlacementState.Obstructed;
                    }
                }
                if (TrackNearby(x, y))
                {
                    return TrackPlacementState.Invalid;
                }
                return TrackPlacementState.Available;
            }

            private bool IsMinecartTrack(int x, int y)
            {
                if (field.Cell(x, y).HasTile)
                {
                    return field.Cell(x, y).TileType == 314;
                }
                return false;
            }

            private bool IsLocationInvalid(int x, int y)
            {
                if (y > field._settings.Height - 200 || x < 5 || y < (int)field._region._worldSurface || x > field._settings.Width - 5)
                {
                    return true;
                }
                if (Math.Abs((double)x - field._lateInput.Shimmer.X) < (double)(150 / 2) && Math.Abs((double)y - field._lateInput.Shimmer.Y) < (double)(150 / 2))
                {
                    return true;
                }
                if (field.OceanDepths(x, y))
                {
                    return true;
                }
                ushort wall = field.Cell(x, y).WallType;
                for (int i = 0; i < InvalidWalls.Length; i++)
                {
                    if (wall == InvalidWalls[i] && (!field._settings.NotTheBees || wall != 108))
                    {
                        return true;
                    }
                }
                ushort type = field.Cell(x, y).TileType;
                for (int j = 0; j < InvalidTiles.Length; j++)
                {
                    if (type == InvalidTiles[j])
                    {
                        return true;
                    }
                }
                for (int k = -1; k <= 1; k++)
                {
                    if (field.Cell(x + k, y).HasTile && (field.Cell(x + k, y).TileType == 314 || !field._microTiles.PlacementTiles[field.Cell(x + k, y).TileType]) && (!field._settings.NotTheBees || field.Cell(x + k, y).TileType != 225))
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        internal readonly List<MicroProjectile> MicroProjectiles = new();
        private bool _microBreakingFossil;

        private void ExcavateMicroTrack(int x, int y)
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

        private void SmoothMicroTrackGround(int x, int y)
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
