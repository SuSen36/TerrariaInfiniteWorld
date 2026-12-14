using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly Lazy<JungleField> _jungle;
    internal int JungleExit => _jungle.Value.Exit;

    internal void ApplyJungle(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        JungleField field = _jungle.Value;
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        if (field.Edits.TryGetValue(owner, out JungleBlock? block))
        {
            foreach (int index in block.Modified)
            {
                int x = index / ChunkGeometry.DefaultHeight, y = index % ChunkGeometry.DefaultHeight;
                TileSnapshot tile = block.Tiles[index];
                ctx.Chunk.SetTileWithoutDirty(x, y, tile);
                if (tile.TileType == 59 || tile.WallType is 64 or 15) ctx.BiomeMap[x, y] = BiomeType.Jungle;
            }
        }
        foreach ((int x, int y, int order) in field.Queues[owner])
        {
            long global = ctx.GlobalX(x - start);
            if (order < ActiveLiquidLimit) ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = global, Y = y, InitialWaveOrder = order });
            else ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = global, Y = y, InitialWaveOrder = order });
        }
    }

    internal sealed class JungleBlock
    {
        internal readonly TileSnapshot[] Tiles = new TileSnapshot[ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight];
        internal readonly BitArray Dirty = new(ChunkGeometry.DefaultWidth * ChunkGeometry.DefaultHeight);
        internal readonly List<int> Modified = new();
    }

    internal sealed partial class JungleField
    {
        private readonly RegionalTerrain _region;
        private readonly TerrainRegionSettings _settings;
        private readonly Random _random;
        private readonly ChunkGeometry _geometry = new();
        private readonly int _rows;
        private readonly JungleBlock?[] _blocks;
        private readonly int[] _wallStart;
        private readonly SurfaceTileReader _mountains;
        private readonly List<(int X, int Y, int Order)> _water = new();
        private readonly int _previousWater;
        private readonly double _worldScale;
        private bool _mudWall;
        internal int Exit;
        internal readonly Dictionary<ChunkCoord, JungleBlock> Edits = new();
        internal readonly ILookup<ChunkCoord, (int X, int Y, int Order)> Queues;

        internal JungleField(RegionalTerrain region)
        {
            _region = region;
            _settings = region.Settings;
            _rows = (_settings.Height + _geometry.Height - 1) / _geometry.Height;
            _blocks = new JungleBlock?[(_settings.Width / _geometry.Width) * _rows];
            _wallStart = new int[_settings.Width];
            Array.Fill(_wallStart, -1);
            _mountains = new(region, includeMountains: true);
            _previousWater = _settings.DontStarve ? region._waveEffects.Value.Water.Sum(g => g.Count()) : 0;
            _random = new(region._regionSeed);
            _worldScale = _settings.Width / 4200.0 * 1.5;
            Generate();
            Queues = _water.ToLookup(e => _geometry.GetChunkCoord(e.X, e.Y));
            for (int i = 0; i < _blocks.Length; i++)
                if (_blocks[i] is JungleBlock block && block.Modified.Count > 0) Edits.Add(new ChunkCoord(i / _rows, i % _rows), block);
        }

        private JungleBlock Load(int x, int y)
        {
            ChunkCoord key = _geometry.GetChunkCoord(x, y);
            JungleBlock block = new();
            WaveCell[] cells = _region.LoadSurfaceCaveChunk(key);
            int left = x - x % _geometry.Width, top = y - y % _geometry.Height;
            Func<int, int, bool> active = (col, row) => _mountains.Read(col, row).Active;
            for (int col = left; col < left + _geometry.Width; col++)
            {
                int limit = _region._worldSurface + Math.Min(DirtWallBackgroundsPass.MaxDirtWallDepth, _region.DirtWallDepths.Value[col] + 1);
                if (_wallStart[col] < 0 && top < limit && col > 0 && col < _settings.Width - 1)
                {
                    _wallStart[col] = limit;
                    for (int row = 1; row < limit; row++)
                    {
                        if (!DirtWallBackgroundsPass.HasDirtWallRoof((col, row), active)) continue;
                        _wallStart[col] = row;
                        break;
                    }
                }
                int index = (col - left) * _geometry.Height;
                int end = Math.Min(top + _geometry.Height, _settings.Height);
                for (int row = top; row < end; row++, index++)
                {
                    ref WaveCell cell = ref cells[index];
                    _region.DecodeSurfaceCaveTile(ref cell, (col, row));
                    ref TileSnapshot tile = ref block.Tiles[index];
                    tile = cell.Tile;
                    if (_wallStart[col] >= 0 && row >= _wallStart[col] && row < limit && tile.WallType != 15) tile.WallType = 2;
                    if (!_region.Snow.WritesMaterial(col, row)) continue;
                    tile.TileType = tile.TileType switch { 0 or 2 or 23 or 40 or 53 => 147, 1 => 161, _ => tile.TileType };
                    if (tile.WallType == 2) tile.WallType = 40;
                }
            }
            if (_settings.DontStarve)
            {
                foreach (WaveEdit edit in _region._waveEffects.Value.Tiles[key])
                {
                    ref TileSnapshot tile = ref block.Tiles[SurfaceCellIndex(edit.X, edit.Y)];
                    if (edit.Killed)
                    {
                        tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                        tile.TileType = _region.Snow.WritesMaterial(edit.X, edit.Y) ? (ushort)147 : (ushort)0;
                        tile.Slope = tile.TileColor = 0;
                    }
                    tile.FrameX = edit.FrameX;
                    tile.FrameY = edit.FrameY;
                }
                foreach ((int col, int row, _, _) in _region._waveEffects.Value.Water[key]) block.Tiles[SurfaceCellIndex(col, row)].CheckingLiquid = true;
            }
            foreach ((int col, int row) in _region._grass.Value[key])
            {
                ref TileSnapshot tile = ref block.Tiles[SurfaceCellIndex(col, row)];
                tile.HasTile = true;
                tile.TileType = 2;
            }
            return block;
        }

        private ref TileSnapshot Cell(int x, int y, bool write = false)
        {
            int slot = x / ChunkGeometry.DefaultWidth * _rows + y / ChunkGeometry.DefaultHeight;
            JungleBlock block = _blocks[slot] ??= Load(x, y);
            int index = SurfaceCellIndex(x, y);
            if (write && !block.Dirty[index])
            {
                block.Dirty[index] = true;
                block.Modified.Add(index);
            }
            return ref block.Tiles[index];
        }

        private void Generate()
        {
            double worldScale = _worldScale;
            (int X, int Y) val = (_settings.Jungle, (_settings.Height + _region._rockLayer) / 2);
            int x = val.X;
            int y = val.Y;
            (int X, int Y) zero = default;
            ApplyRandomMovement(ref x, ref y, 100, 100);
            zero.X += x;
            zero.Y += y;
            PlaceFirstPassMud(x, y, 3);
            PlaceGemsAt(x, y, 63, 2);
            ApplyRandomMovement(ref x, ref y, 250, 150);
            zero.X += x;
            zero.Y += y;
            PlaceFirstPassMud(x, y, 0);
            PlaceGemsAt(x, y, 65, 2);
            int oldX = x;
            int oldY = y;
            ApplyRandomMovement(ref x, ref y, 400, 150);
            zero.X += x;
            zero.Y += y;
            PlaceFirstPassMud(x, y, -3);
            PlaceGemsAt(x, y, 67, 2);
            x = zero.X / 3;
            y = zero.Y / 3;
            int num = _random.Next((int)(400.0 * worldScale), (int)(600.0 * worldScale));
            int num2 = (int)(25.0 * worldScale);
            x = Math.Clamp(x, _settings.LeftBeach + num / 2 + num2, _settings.RightBeach - num / 2 - num2);
            _mudWall = true;
            Run(x, y, num, 10000, 59, 0.0, -20.0, noYChange: true);
            GenerateTunnelToSurface(x, y);
            _mudWall = false;
            GenerateHolesInMudWalls();
            GenerateFinishingTouches( oldX, oldY);
        }

        private void PlaceGemsAt(int x, int y, ushort baseGem, int gemVariants)
        {
            for (int i = 0; (double)i < 6.0 * _worldScale; i++)
            {
                Run(x + _random.Next(-(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), y + _random.Next(-(int)(125.0 * _worldScale), (int)(125.0 * _worldScale)), _random.Next(3, 7), _random.Next(3, 8), _random.Next(baseGem, baseGem + gemVariants));
            }
        }

        private void PlaceFirstPassMud(int x, int y, int xSpeedScale)
        {
            _mudWall = true;
            Run(x, y, _random.Next((int)(250.0 * _worldScale), (int)(500.0 * _worldScale)), _random.Next(50, 150), 59, _settings.DungeonSide * xSpeedScale);
            _mudWall = false;
        }

        private void ApplyRandomMovement(ref int x, ref int y, int xRange, int yRange)
        {
            x += _random.Next((int)((double)(-xRange) * _worldScale), 1 + (int)((double)xRange * _worldScale));
            y += _random.Next((int)((double)(-yRange) * _worldScale), 1 + (int)((double)yRange * _worldScale));
            y = Math.Clamp(y, (int)_region._rockLayer, _settings.Height);
        }

        private void GenerateTunnelToSurface(int i, int j)
        {
            double num = _random.Next(5, 11);
            (double X, double Y) val = (i, j);
            (double X, double Y) val2 = ((double)_random.Next(-10, 11) * 0.1, (double)_random.Next(10, 20) * 0.1);
            int num2 = 0;
            bool flag = true;
            while (flag)
            {
                if (val.Y < _region._worldSurface)
                {
                    if (_settings.Drunk)
                    {
                        flag = false;
                    }
                    int value = (int)val.X;
                    int value2 = (int)val.Y;
                    value = Math.Clamp(value, 10, _settings.Width - 10);
                    value2 = Math.Clamp(value2, 10, _settings.Height - 10);
                    if (value2 < 5)
                    {
                        value2 = 5;
                    }
                    if (Cell(value, value2).WallType == 0 && !Cell(value, value2).HasTile && Cell(value, value2 - 3).WallType == 0 && !Cell(value, value2 - 3).HasTile && Cell(value, value2 - 1).WallType == 0 && !Cell(value, value2 - 1).HasTile && Cell(value, value2 - 4).WallType == 0 && !Cell(value, value2 - 4).HasTile && Cell(value, value2 - 2).WallType == 0 && !Cell(value, value2 - 2).HasTile && Cell(value, value2 - 5).WallType == 0 && !Cell(value, value2 - 5).HasTile)
                    {
                        flag = false;
                    }
                }
                Exit = (int)val.X;
                num += (double)_random.Next(-20, 21) * 0.1;
                if (num < 5.0)
                {
                    num = 5.0;
                }
                if (num > 10.0)
                {
                    num = 10.0;
                }
                int value3 = (int)(val.X - num * 0.5);
                int value4 = (int)(val.X + num * 0.5);
                int value5 = (int)(val.Y - num * 0.5);
                int value6 = (int)(val.Y + num * 0.5);
                int num3 = Math.Clamp(value3, 10, _settings.Width - 10);
                value4 = Math.Clamp(value4, 10, _settings.Width - 10);
                value5 = Math.Clamp(value5, 10, _settings.Height - 10);
                value6 = Math.Clamp(value6, 10, _settings.Height - 10);
                for (int k = num3; k < value4; k++)
                {
                    for (int l = value5; l < value6; l++)
                    {
                        if (Math.Abs((double)k - val.X) + Math.Abs((double)l - val.Y) < num * 0.5 * (1.0 + (double)_random.Next(-10, 11) * 0.015))
                        {
                            Kill(k, l);
                        }
                    }
                }
                num2++;
                if (num2 > 10 && _random.Next(50) < num2)
                {
                    num2 = 0;
                    int num4 = -2;
                    if (_random.Next(2) == 0)
                    {
                        num4 = 2;
                    }
                    Run((int)val.X, (int)val.Y, _random.Next(3, 20), _random.Next(10, 100), -1, num4);
                }
                val.X += val2.X;
                val.Y += val2.Y;
                val2.Y += (double)_random.Next(-10, 11) * 0.01;
                if (val2.Y > 0.0)
                {
                    val2.Y = 0.0;
                }
                if (val2.Y < -2.0)
                {
                    val2.Y = -2.0;
                }
                val2.X += (double)_random.Next(-10, 11) * 0.1;
                if (val.X < (double)(i - 200))
                {
                    val2.X += (double)_random.Next(5, 21) * 0.1;
                }
                if (val.X > (double)(i + 200))
                {
                    val2.X -= (double)_random.Next(5, 21) * 0.1;
                }
                if (val2.X > 1.5)
                {
                    val2.X = 1.5;
                }
                if (val2.X < -1.5)
                {
                    val2.X = -1.5;
                }
            }
        }

        private void GenerateHolesInMudWalls()
        {
            for (int i = 0; i < _settings.Width / 4; i++)
            {
                int num = _random.Next(20, _settings.Width - 20);
                int num2 = _random.Next((int)_region.Surface[^1] + 10, (_settings.Height - 200));
                while (!HasMud(num, num2, wall: true))
                {
                    num = _random.Next(20, _settings.Width - 20);
                    num2 = _random.Next((int)_region.Surface[^1] + 10, (_settings.Height - 200));
                }
                RemoveWallPatch(num, num2);
            }
        }

        private void GenerateFinishingTouches(int oldX, int oldY)
        {
            int num = oldX;
            int num2 = oldY;
            double worldScale = _worldScale;
            for (int i = 0; (double)i <= 20.0 * worldScale; i++)
            {
                num += _random.Next((int)(-5.0 * worldScale), (int)(6.0 * worldScale));
                num2 += _random.Next((int)(-5.0 * worldScale), (int)(6.0 * worldScale));
                Run(num, num2, _random.Next(40, 100), _random.Next(300, 500), 59);
            }
            for (int j = 0; (double)j <= 10.0 * worldScale; j++)
            {
                num = oldX + _random.Next((int)(-600.0 * worldScale), (int)(600.0 * worldScale));
                num2 = oldY + _random.Next((int)(-200.0 * worldScale), (int)(200.0 * worldScale));
                while (num < 1 || num >= _settings.Width - 1 || num2 < 1 || num2 >= _settings.Height - 1 || !HasMud(num, num2, wall: false))
                {
                    num = oldX + _random.Next((int)(-600.0 * worldScale), (int)(600.0 * worldScale));
                    num2 = oldY + _random.Next((int)(-200.0 * worldScale), (int)(200.0 * worldScale));
                }
                for (int k = 0; (double)k < 8.0 * worldScale; k++)
                {
                    num += _random.Next(-30, 31);
                    num2 += _random.Next(-30, 31);
                    int type = -1;
                    if (_random.Next(7) == 0)
                    {
                        type = -2;
                    }
                    Run(num, num2, _random.Next(10, 20), _random.Next(30, 70), type);
                }
            }
            for (int l = 0; (double)l <= 300.0 * worldScale; l++)
            {
                num = oldX + _random.Next((int)(-600.0 * worldScale), (int)(600.0 * worldScale));
                num2 = oldY + _random.Next((int)(-200.0 * worldScale), (int)(200.0 * worldScale));
                while (num < 1 || num >= _settings.Width - 1 || num2 < 1 || num2 >= _settings.Height - 1 || !HasMud(num, num2, wall: false))
                {
                    num = oldX + _random.Next((int)(-600.0 * worldScale), (int)(600.0 * worldScale));
                    num2 = oldY + _random.Next((int)(-200.0 * worldScale), (int)(200.0 * worldScale));
                }
                Run(num, num2, _random.Next(4, 10), _random.Next(5, 30), 1);
                if (_random.Next(4) == 0)
                {
                    int type2 = _random.Next(63, 69);
                    Run(num + _random.Next(-1, 2), num2 + _random.Next(-1, 2), _random.Next(3, 7), _random.Next(4, 8), type2);
                }
            }
        }

        private void Run(int i, int j, double strength, int steps, int type, double speedX = 0, double speedY = 0, bool noYChange = false)
        {
            if (!_mudWall && _settings.Drunk)
            {
                strength *= 1.0 + _random.Next(-80, 81) * 0.01;
                steps = (int)(steps * (1.0 + _random.Next(-80, 81) * 0.01));
            }
            else if (!_mudWall && _settings.Remix) strength *= 1.0 + _random.Next(-50, 51) * 0.01;
            else if (!_mudWall && _settings.Good)
            {
                strength *= 1.0 + _random.Next(-80, 81) * 0.015;
                steps += _random.Next(3);
            }
            double cx = i, cy = j;
            double vx = _random.Next(-10, 11) * 0.1, vy = _random.Next(-10, 11) * 0.1;
            // 母本先采样速度，再覆盖传入的速度。
            if (speedX != 0 || speedY != 0) (vx, vy) = (speedX, speedY);
            bool lava = _settings.Good && _random.Next(4) == 0;
            int remaining = steps;
            while (strength > 0 && remaining > 0)
            {
                if (_settings.Drunk && _random.Next(30) == 0)
                {
                    cx += _random.Next(-100, 101) * 0.05;
                    cy += _random.Next(-100, 101) * 0.05;
                }
                if (cy < 0 && type == 59) remaining = 0;
                double size = strength * ((double)remaining / steps);
                remaining--;
                int left = Math.Max(1, (int)(cx - size * 0.5));
                int right = Math.Min(_settings.Width - 1, (int)(cx + size * 0.5));
                int top = Math.Max(1, (int)(cy - size * 0.5));
                int bottom = Math.Min(_settings.Height - 1, (int)(cy + size * 0.5));
                for (int col = left; col < right; col++)
                {
                    double distanceX = Math.Abs(col - cx);
                    if (lava && (col < BeachDistance + 50 || col >= _settings.Width - BeachDistance - 50)) lava = false;
                    for (int row = top; row < bottom; row++)
                    {
                        double limit = strength * 0.5 * (1.0 + _random.Next(-10, 11) * 0.015);
                        double distance = distanceX + Math.Abs(row - cy);
                        if (distance >= limit) continue;
                        if (_mudWall && row > _region._worldSurface && Cell(col, row - 1).WallType != 2 && row < _settings.Height - 210 - _random.Next(3) &&
                            distance < strength * 0.45 * (1.0 + _random.Next(-10, 11) * 0.01))
                        {
                            bool deep = row > _region._holeLavaLine - _random.Next(0, 4) - 50;
                            ushort other = deep ? (ushort)64 : (ushort)15;
                            if (Cell(col, row - 1).WallType != other && Cell(col, row + 1).WallType != other && Cell(col - 1, row).WallType != other && Cell(col + 1, row).WallType != other &&
                                Cell(col, row).WallType == 0 && col > 1 && row > 1 && col < _settings.Width - 2 && row < _settings.Height - 2)
                                PlaceWall(col, row, deep ? (ushort)15 : (ushort)64);
                        }
                        ref TileSnapshot tile = ref Cell(col, row, true);
                        if (type < 0)
                        {
                            if (tile.TileType == Sand) continue;
                            if (type == -2 && tile.HasTile && (row < _region._holeWaterLine || row > _region._holeLavaLine))
                            {
                                bool hot = row > _region._holeLavaLine && (!_settings.Remix || (row < _region._rockLayer - 80 || row > _settings.Height - 350) &&
                                    (row > (_region._worldSurface + _region._rockLayer) / 2.0 + 40 || col >= BeachDistance && col <= _settings.Width - BeachDistance));
                                tile.LiquidAmount = byte.MaxValue;
                                tile.LiquidType = (ushort)(lava || hot ? LiquidID.Lava : LiquidID.Water);
                            }
                            tile.HasTile = false;
                        }
                        else
                        {
                            bool resist = type is >= 63 and <= 68 && tile.TileType != 1 || tile.TileType == 147 ||
                                tile.TileType == Sand && row < _region._worldSurface && type != 59 ||
                                tile.TileType == 1 && type == 59 && row < _region._worldSurface + _random.Next(-50, 50);
                            if (!resist) tile.TileType = (ushort)type;
                            if (type == 59 && row > _region._holeWaterLine && tile.LiquidAmount > 0)
                            {
                                tile.LiquidAmount = 0;
                                tile.LiquidType = (ushort)LiquidID.Water;
                            }
                        }
                    }
                }
                cx += vx;
                cy += vy;
                if (!_settings.Drunk || _random.Next(3) != 0)
                {
                    for (int threshold = 50; threshold <= 900 && size > threshold; threshold += threshold < 300 ? 50 : 100)
                    {
                        cx += vx;
                        cy += vy;
                        remaining--;
                        vy += _random.Next(-10, 11) * 0.05;
                        vx += _random.Next(-10, 11) * 0.05;
                    }
                }
                vx += _random.Next(-10, 11) * 0.05;
                if (_settings.Drunk) vx += _random.Next(-10, 11) * 0.25;
                vx = Math.Clamp(vx, -1.0, 1.0);
                if (!noYChange) vy = Math.Clamp(vy + _random.Next(-10, 11) * 0.05, -1.0, 1.0);
                else if (type != 59 && size < 3.0) vy = Math.Clamp(vy, -1.0, 1.0);
                if (type == 59 && !noYChange)
                {
                    vy = Math.Clamp(vy, -0.5, 0.5);
                    if (cy < _region._rockLayer + 100.0) vy = 1.0;
                    if (cy > _settings.Height - 300) vy = -1.0;
                }
            }
        }
        private void RemoveWallPatch(int i, int j)
        {
            double num = _random.Next(8, 21);
            double num2 = _random.Next(8, 33);
            double num3 = num2;
            (double X, double Y) val = (i, j);
            (double X, double Y) val2 = ((double)_random.Next(-10, 11) * 0.1, (double)_random.Next(-10, 11) * 0.1);
            while (num > 0.0 && num3 > 0.0)
            {
                double num4 = num * (num3 / num2);
                num3 -= 1.0;
                int num5 = (int)(val.X - num4 * 0.5);
                int num6 = (int)(val.X + num4 * 0.5);
                int num7 = (int)(val.Y - num4 * 0.5);
                int num8 = (int)(val.Y + num4 * 0.5);
                if (num5 < 0)
                {
                    num5 = 0;
                }
                if (num6 > _settings.Width)
                {
                    num6 = _settings.Width;
                }
                if (num7 < 0)
                {
                    num7 = 0;
                }
                if (num8 > _settings.Height)
                {
                    num8 = _settings.Height;
                }
                for (int k = num5; k < num6; k++)
                {
                    for (int l = num7; l < num8; l++)
                    {
                        if (Math.Abs((double)k - val.X) + Math.Abs((double)l - val.Y) < num * 0.5 * (1.0 + (double)_random.Next(-10, 11) * 0.015) && (double)l > _region._worldSurface)
                        {
                            if (Cell(k, l).WallType != 0) Cell(k, l, true).WallType = 0;
                        }
                    }
                }
                val.X += val2.X;
                val.Y += val2.Y;
                val2.X += (double)_random.Next(-10, 11) * 0.05;
                if (val2.X > 1.0)
                {
                    val2.X = 1.0;
                }
                if (val2.X < -1.0)
                {
                    val2.X = -1.0;
                }
                val2.Y += (double)_random.Next(-10, 11) * 0.05;
                if (val2.Y > 1.0)
                {
                    val2.Y = 1.0;
                }
                if (val2.Y < -1.0)
                {
                    val2.Y = -1.0;
                }
            }
        }

        private static readonly ushort[] WallFrames =
        [
            228, 233, 238, 411,
            216, 221, 226, 403,
            48, 113, 178, 371,
            260, 269, 278, 399,
            36, 101, 166, 359,
            256, 265, 274, 395,
            280, 285, 290, 407,
            132, 137, 142, 335,
            24, 29, 34, 347,
            20, 85, 150, 343,
            196, 205, 214, 391,
            16, 81, 146, 339,
            192, 201, 210, 387,
            0, 65, 130, 323,
            4, 9, 14, 327,
            68, 73, 78, 331,
            88, 93, 98, 351,
            152, 157, 162, 355,
            40, 105, 170, 363,
            44, 109, 174, 367,
        ];
        private static readonly int[,] CenterFrames = { { 2, 0, 0 }, { 0, 1, 4 }, { 0, 3, 0 } };

        private bool HasMud(int x, int y, bool wall)
        {
            JungleBlock? block = _blocks[x / ChunkGeometry.DefaultWidth * _rows + y / ChunkGeometry.DefaultHeight];
            bool result = false;
            if (block != null)
            {
                TileSnapshot tile = block.Tiles[SurfaceCellIndex(x, y)];
                result = wall ? tile.WallType is 64 or 15 : tile.TileType == 59;
            }
            return result;
        }

        private void PlaceWall(int x, int y, ushort wall)
        {
            Cell(x, y, true).WallType = wall;
            for (int col = x - 1; col <= x + 1; col++)
            {
                for (int row = y - 1; row <= y + 1; row++)
                {
                    ref TileSnapshot tile = ref Cell(col, row);
                    if (tile.WallType == 0) continue;
                    int mask = (Cell(col, row - 1).WallType > 0 ? 1 : 0) | (Cell(col - 1, row).WallType > 0 ? 2 : 0) |
                        (Cell(col + 1, row).WallType > 0 ? 4 : 0) | (Cell(col, row + 1).WallType > 0 ? 8 : 0);
                    if (mask == 15) mask += CenterFrames[col % 3, row % 3];
                    int variant = col == x && row == y ? _random.Next(3) : tile.WallFrameBits & 3;
                    ushort bits = WallFrames[mask * 4 + variant];
                    if (tile.WallFrameBits != bits) Cell(col, row, true).WallFrameBits = bits;
                }
            }
        }

        private void Kill(int x, int y)
        {
            if (Cell(x, y).HasTile)
            {
                ref TileSnapshot tile = ref Cell(x, y, true);
                tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                tile.TileType = tile.Slope = tile.TileColor = 0;
                tile.FrameX = tile.FrameY = -1;
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++) Frame(col, row, 0);
            }
        }
        private Edge Frame(int x, int y, int depth)
        {
            if (x <= 5 || y <= 5 || x >= _settings.Width - 5 || y >= _settings.Height - 5) return Edge.None;
            ref TileSnapshot tile = ref Cell(x, y);
            if (!tile.HasTile)
            {
                if (tile.LiquidAmount > 0 && !tile.CheckingLiquid && (_previousWater + _water.Count) < ActiveLiquidLimit + BufferedLiquidLimit)
                {
                    Cell(x, y, true).CheckingLiquid = true;
                    _water.Add((x, y, _previousWater + _water.Count));
                }
                return Edge.None;
            }
            short previousX = tile.FrameX, previousY = tile.FrameY;
            int material = tile.TileType is >= 63 and <= 68 ? 1 : tile.TileType;
            byte slope = tile.Slope;
            bool half = tile.HalfBlock;
            int up = Neighbor(x, y - 1, Edge.Down, slope is 1 or 2);
            int down = Neighbor(x, y + 1, Edge.Up, slope is 3 or 4);
            int left = Neighbor(x - 1, y, Edge.Right, slope is 2 or 4);
            int right = Neighbor(x + 1, y, Edge.Left, slope is 1 or 3);
            (short fx, short fy, Edge merged) = WaveFrame(up, down, left, right,
                Neighbor(x - 1, y - 1, Edge.None, false), Neighbor(x + 1, y - 1, Edge.None, false),
                Neighbor(x - 1, y + 1, Edge.None, false), Neighbor(x + 1, y + 1, Edge.None, false));
            tile.FrameX = fx;
            tile.FrameY = fy;
            if (previousX != fx || previousY != fy) Cell(x, y, true);
            if (depth + 1 < FrameDepthLimit && previousX >= 0 && previousY >= 0 && previousX != fx && previousY != fy)
            {
                Frame(x - 1, y, depth + 1);
                Frame(x + 1, y, depth + 1);
                Frame(x, y - 1, depth + 1);
                Frame(x, y + 1, depth + 1);
            }
            return merged;

            int Neighbor(int col, int row, Edge toward, bool blocked)
            {
                TileSnapshot adjacent = Cell(col, row);
                bool hidden = toward switch { Edge.Down => adjacent.Slope is 3 or 4, Edge.Up => adjacent.Slope is 1 or 2,
                    Edge.Right => adjacent.Slope is 1 or 3, Edge.Left => adjacent.Slope is 2 or 4, _ => false };
                int kind = Air;
                bool horizontal = toward is Edge.Left or Edge.Right;
                int neighbor = adjacent.TileType is >= 63 and <= 68 ? 1 : adjacent.TileType;
                bool sameMaterial = neighbor == material || material is 1 or 2 or Sand or 59 or 147 or 161 && neighbor is 1 or 2 or Sand or 59 or 147 or 161 &&
                    !(material == 147 && neighbor == 161 || material == 161 && neighbor == 147);
                bool hiddenHalf = toward == Edge.Down && half || toward == Edge.Up && adjacent.HalfBlock ||
                    horizontal && (half && !adjacent.HalfBlock && !sameMaterial || !half && adjacent.HalfBlock && adjacent.TileType != material);
                if (!blocked && !hidden && !hiddenHalf && adjacent.HasTile)
                {
                    bool joinedSlope = toward == Edge.Down && (slope is 3 or 4 || adjacent.Slope is 1 or 2) ||
                        toward == Edge.Up && (slope is 1 or 2 || adjacent.Slope is 3 or 4);
                    bool joinedHalf = toward == Edge.Down && adjacent.HalfBlock || toward is Edge.Left or Edge.Right && half && adjacent.HalfBlock;
                    if (sameMaterial || joinedSlope || joinedHalf) kind = Same;
                    else if (material == 0 && neighbor == 59 || material is 1 or Sand or 40 && neighbor == 0) kind = DirtMerge;
                    else if (material == 0 && neighbor is 1 or Sand or 40 or 147 || material == 59 && neighbor == 0 && y < _region._rockLayer)
                    {
                        if (toward == Edge.None || (Frame(col, row, depth) & toward) != 0) kind = Same;
                    }
                    else if (material == 59 && neighbor == 0 && toward != Edge.None || material == 0 && neighbor == 2) kind = Same;
                }
                return kind;
            }
        }
    }
}
