using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using ReLogic.Utilities;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (GlobalTilePosition Entrance, GlobalTilePosition Routing, ushort CrackedType)? DungeonState { get; private set; }

    internal GlobalTilePosition ReplayDungeonEntrance(ChunkGenContext ctx, CancellationToken cancellationToken)
    {
        // 回放只在独立区域上执行，复用 Dungeon 的真实地形前态和入口计算。
        ApplyBatch(ctx, ChunkGenerator.RegionalLakesVersion, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        BatchField lakes = RequireBatch(ChunkGenerator.RegionalLakesVersion);
        BatchField dungeon = new(this, ctx, lakes, ChunkGenerator.RegionalDungeonVersion);
        dungeon.GenerateRemaining(ctx, dungeonEntranceOnly: true);
        return DungeonState?.Entrance ?? throw new InvalidOperationException("Dungeon replay did not produce an entrance.");
    }

    private sealed partial class BatchField
    {
        private const ushort DungeonTreeWood = TileID.LivingWood;
        private const ushort DungeonTreeWall = WallID.LivingWoodUnsafe;

        private int _dEnteranceX, _numDRooms, _numDDoors, _numDungeonPlatforms;
        private int _dungeonX, _dungeonY, _dMinX, _dMinY, _dMaxX, _dMaxY;
        private ushort _crackedType;
        private bool _dungeonLake, _dSurface;
        private double _dxStrength1, _dxStrength2, _dyStrength1, _dyStrength2;
        private Vector2D _lastDungeonHall;
        private int[] _dRoomX = [];
        private int[] _dRoomY = [];
        private int[] _dRoomT = [];
        private int[] _dRoomB = [];
        private int[] _dRoomL = [];
        private int[] _dRoomR = [];
        private bool[] _dRoomTreasure = [];
        private int[] _dRoomSize = [];
        private int[] _DDoorX = [];
        private int[] _DDoorY = [];
        private int[] _DDoorPos = [];
        private int[] _dungeonPlatformX = [];
        private int[] _dungeonPlatformY = [];
            private void GenerateDungeon(bool entranceOnly)
            {

                _dRoomX = new int[100];
                _dRoomY = new int[100];
                _dRoomT = new int[100];
                _dRoomB = new int[100];
                _dRoomL = new int[100];
                _dRoomR = new int[100];
                _dRoomTreasure = new bool[100];
                _dRoomSize = new int[100];
                _DDoorX = new int[500];
                _DDoorY = new int[500];
                _DDoorPos = new int[500];
                _dungeonPlatformX = new int[500];
                _dungeonPlatformY = new int[500];
                int dungeonLocation = _settings.DungeonLocation;
                if (dungeonLocation <= 0 || dungeonLocation >= _settings.Width) throw new InvalidOperationException("Dungeon requires Reset dungeonLocation.");
                int num = (int)((_region._worldSurface + _region._rockLayer) / 2.0) + _random.Next(-200, 200);
                int num2 = (int)((_region._worldSurface + _region._rockLayer) / 2.0) + 200;
                int i = num;
                bool flag = false;
                for (int j = 0; j < 10; j++)
                {
                    if (SolidCell(dungeonLocation, i + j))
                    {
                        flag = true;
                        break;
                    }
                }
                if (!flag)
                {
                    for (; i < num2 && !SolidCell(dungeonLocation, i + 10); i++)
                    {
                    }
                }
                if (_settings.Drunk)
                {
                    i = (int)_region._worldSurface + 70;
                }
                MakeDungeon(dungeonLocation, i, entranceOnly);
                if (entranceOnly) return;
                int left = dungeonLocation, right = left + 1, top = i, bottom = i + 1;
                for (int slot = 0; slot < _blocks.Length; slot++)
                {
                    if (_blocks[slot] is not JungleBlock block) continue;
                    ChunkCoord key = new(slot / _rows, slot % _rows);
                    int chunkX = checked((int)_geometry.GetChunkStartX(key)), chunkY = _geometry.GetChunkStartY(key);
                    foreach (int index in block.Modified)
                    {
                        int x = chunkX + index / _geometry.Height, y = chunkY + index % _geometry.Height;
                        left = Math.Min(left, x);
                        right = Math.Max(right, x + 1);
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y + 1);
                    }
                }
                Rectangle bounds = Rectangle.FromLTRB(left, top, right, bottom);
                Structures.Add(bounds);
                PlacedStructures.Add((StructureType.Dungeon, dungeonLocation, i, bounds));
            }
        private void MakeDungeon(int x, int y, bool entranceOnly)
        {
            _dEnteranceX = 0;
            _numDRooms = 0;
            _numDDoors = 0;
            _numDungeonPlatforms = 0;
            int num = _random.Next(3);
            _random.Next(3);
            if (_settings.Remix)
            {
                num = (_settings.Crimson ? 2 : 0);
            }
            ushort num2;
            int num3;
            switch (num)
            {
            case 0:
                num2 = 41;
                num3 = 7;
                _crackedType = 481;
                break;
            case 1:
                num2 = 43;
                num3 = 8;
                _crackedType = 482;
                break;
            default:
                num2 = 44;
                num3 = 9;
                _crackedType = 483;
                break;
            }

            _dungeonLake = true;
            _numDDoors = 0;
            _numDungeonPlatforms = 0;
            _numDRooms = 0;
            _dungeonX = x;
            _dungeonY = y;
            _dMinX = x;
            _dMaxX = x;
            _dMinY = y;
            _dMaxY = y;
            _dxStrength1 = _random.Next(25, 30);
            _dyStrength1 = _random.Next(20, 25);
            _dxStrength2 = _random.Next(35, 50);
            _dyStrength2 = _random.Next(10, 15);
            double num4 = _settings.Width / 60;
            num4 += (double)_random.Next(0, (int)(num4 / 3.0));

            int num6 = 5;
            DungeonRoom(_dungeonX, _dungeonY, num2, num3);
            while (num4 > 0.0)
            {
                if (_dungeonX < _dMinX)
                {
                    _dMinX = _dungeonX;
                }
                if (_dungeonX > _dMaxX)
                {
                    _dMaxX = _dungeonX;
                }
                if (_dungeonY > _dMaxY)
                {
                    _dMaxY = _dungeonY;
                }
                num4 -= 1.0;

                if (num6 > 0)
                {
                    num6--;
                }
                if ((num6 == 0) & (_random.Next(3) == 0))
                {
                    num6 = 5;
                    if (_random.Next(2) == 0)
                    {
                        int dungeonX = _dungeonX;
                        int dungeonY = _dungeonY;
                        DungeonHalls(_dungeonX, _dungeonY, num2, num3);
                        if (_random.Next(2) == 0)
                        {
                            DungeonHalls(_dungeonX, _dungeonY, num2, num3);
                        }
                        DungeonRoom(_dungeonX, _dungeonY, num2, num3);
                        _dungeonX = dungeonX;
                        _dungeonY = dungeonY;
                    }
                    else
                    {
                        DungeonRoom(_dungeonX, _dungeonY, num2, num3);
                    }
                }
                else
                {
                    DungeonHalls(_dungeonX, _dungeonY, num2, num3);
                }
            }
            DungeonRoom(_dungeonX, _dungeonY, num2, num3);
            int num7 = _dRoomX[0];
            int num8 = _dRoomY[0];
            for (int i = 0; i < _numDRooms; i++)
            {
                if (_dRoomY[i] < num8)
                {
                    num7 = _dRoomX[i];
                    num8 = _dRoomY[i];
                }
            }
            _dungeonX = num7;
            _dungeonY = num8;
            _dEnteranceX = num7;
            _dSurface = false;
            num6 = 5;
            if (_settings.Drunk)
            {
                _dSurface = true;
            }
            while (!_dSurface)
            {
                if (num6 > 0)
                {
                    num6--;
                }
                if (num6 == 0 && _random.Next(5) == 0 && (double)_dungeonY > _region._worldSurface + 100.0)
                {
                    num6 = 10;
                    int dungeonX2 = _dungeonX;
                    int dungeonY2 = _dungeonY;
                    DungeonHalls(_dungeonX, _dungeonY, num2, num3, forceX: true);
                    DungeonRoom(_dungeonX, _dungeonY, num2, num3);
                    _dungeonX = dungeonX2;
                    _dungeonY = dungeonY2;
                }
                DungeonStairs(_dungeonX, _dungeonY, num2, num3);
            }
            DungeonEnt(_dungeonX, _dungeonY, num2, num3);
            if (entranceOnly) return;

            int num9 = _settings.Width * 2;
            int num10;
            for (num10 = 0; num10 < num9; num10++)
            {
                int i2 = _random.Next(_dMinX, _dMaxX);
                int num11 = _dMinY;
                if ((double)num11 < _region._worldSurface)
                {
                    num11 = (int)_region._worldSurface;
                }
                int j = _random.Next(num11, _dMaxY);
                num10 = ((!DungeonPitTrap(i2, j, num2, num3)) ? (num10 + 1) : (num10 + 1500));
            }
            for (int k = 0; k < _numDRooms; k++)
            {
                for (int l = _dRoomL[k]; l <= _dRoomR[k]; l++)
                {
                    if (!Cell(l, _dRoomT[k] - 1).HasTile)
                    {
                        _dungeonPlatformX[_numDungeonPlatforms] = l;
                        _dungeonPlatformY[_numDungeonPlatforms] = _dRoomT[k] - 1;
                        _numDungeonPlatforms++;
                        break;
                    }
                }
                for (int m = _dRoomL[k]; m <= _dRoomR[k]; m++)
                {
                    if (!Cell(m, _dRoomB[k] + 1).HasTile)
                    {
                        _dungeonPlatformX[_numDungeonPlatforms] = m;
                        _dungeonPlatformY[_numDungeonPlatforms] = _dRoomB[k] + 1;
                        _numDungeonPlatforms++;
                        break;
                    }
                }
                for (int n = _dRoomT[k]; n <= _dRoomB[k]; n++)
                {
                    if (!Cell(_dRoomL[k] - 1, n).HasTile)
                    {
                        _DDoorX[_numDDoors] = _dRoomL[k] - 1;
                        _DDoorY[_numDDoors] = n;
                        _DDoorPos[_numDDoors] = -1;
                        _numDDoors++;
                        break;
                    }
                }
                for (int num12 = _dRoomT[k]; num12 <= _dRoomB[k]; num12++)
                {
                    if (!Cell(_dRoomR[k] + 1, num12).HasTile)
                    {
                        _DDoorX[_numDDoors] = _dRoomR[k] + 1;
                        _DDoorY[_numDDoors] = num12;
                        _DDoorPos[_numDDoors] = 1;
                        _numDDoors++;
                        break;
                    }
                }
            }

            int num13 = 0;
            int num14 = 1000;
            int num15 = 0;
            int num16 = _settings.Width / 100;
            if (_settings.Good)
            {
                num16 *= 3;
            }
            while (num15 < num16)
            {
                num13++;
                int num17 = _random.Next(_dMinX, _dMaxX);
                int num18 = _random.Next((int)_region._worldSurface + 25, _dMaxY);
                if (_settings.Drunk)
                {
                    num18 = _random.Next(_dungeonY + 25, _dMaxY);
                }
                int num19 = num17;
                if (Cell(num17, num18).WallType == num3 && !Cell(num17, num18).HasTile)
                {
                    int num20 = 1;
                    if (_random.Next(2) == 0)
                    {
                        num20 = -1;
                    }
                    for (; !Cell(num17, num18).HasTile; num18 += num20)
                    {
                    }
                    if (Cell(num17 - 1, num18).HasTile && Cell(num17 + 1, num18).HasTile && Cell(num17 - 1, num18).TileType != _crackedType && !Cell(num17 - 1, num18 - num20).HasTile && !Cell(num17 + 1, num18 - num20).HasTile)
                    {
                        num15++;
                        int num21 = _random.Next(5, 13);
                        while (Cell(num17 - 1, num18).HasTile && Cell(num17 - 1, num18).TileType != _crackedType && Cell(num17, num18 + num20).HasTile && Cell(num17, num18).HasTile && !Cell(num17, num18 - num20).HasTile && num21 > 0)
                        {
                            Cell(num17, num18, true).TileType = 48;
                            if (!Cell(num17 - 1, num18 - num20).HasTile && !Cell(num17 + 1, num18 - num20).HasTile)
                            {
                                Cell(num17, num18 - num20, true).Slope = 0;
                        Cell(num17, num18 - num20, true).HalfBlock = false;
                                Cell(num17, num18 - num20, true).TileType = 48;
                                Cell(num17, num18 - num20, true).HasTile = true;
                                Cell(num17, num18 - num20 * 2, true).Slope = 0;
                        Cell(num17, num18 - num20 * 2, true).HalfBlock = false;
                                Cell(num17, num18 - num20 * 2, true).TileType = 48;
                                Cell(num17, num18 - num20 * 2, true).HasTile = true;
                            }
                            num17--;
                            num21--;
                        }
                        num21 = _random.Next(5, 13);
                        num17 = num19 + 1;
                        while (Cell(num17 + 1, num18).HasTile && Cell(num17 + 1, num18).TileType != _crackedType && Cell(num17, num18 + num20).HasTile && Cell(num17, num18).HasTile && !Cell(num17, num18 - num20).HasTile && num21 > 0)
                        {
                            Cell(num17, num18, true).TileType = 48;
                            if (!Cell(num17 - 1, num18 - num20).HasTile && !Cell(num17 + 1, num18 - num20).HasTile)
                            {
                                Cell(num17, num18 - num20, true).Slope = 0;
                        Cell(num17, num18 - num20, true).HalfBlock = false;
                                Cell(num17, num18 - num20, true).TileType = 48;
                                Cell(num17, num18 - num20, true).HasTile = true;
                                Cell(num17, num18 - num20 * 2, true).Slope = 0;
                        Cell(num17, num18 - num20 * 2, true).HalfBlock = false;
                                Cell(num17, num18 - num20 * 2, true).TileType = 48;
                                Cell(num17, num18 - num20 * 2, true).HasTile = true;
                            }
                            num17++;
                            num21--;
                        }
                    }
                }
                if (num13 > num14)
                {
                    num13 = 0;
                    num15++;
                }
            }
            num13 = 0;
            num14 = 1000;
            num15 = 0;

            while (num15 < num16)
            {
                num13++;
                int num22 = _random.Next(_dMinX, _dMaxX);
                int num23 = _random.Next((int)_region._worldSurface + 25, _dMaxY);
                int num24 = num23;
                if (Cell(num22, num23).WallType == num3 && !Cell(num22, num23).HasTile)
                {
                    int num25 = 1;
                    if (_random.Next(2) == 0)
                    {
                        num25 = -1;
                    }
                    for (; num22 > 5 && num22 < _settings.Width - 5 && !Cell(num22, num23).HasTile; num22 += num25)
                    {
                    }
                    if (Cell(num22, num23 - 1).HasTile && Cell(num22, num23 + 1).HasTile && Cell(num22, num23 - 1).TileType != _crackedType && !Cell(num22 - num25, num23 - 1).HasTile && !Cell(num22 - num25, num23 + 1).HasTile)
                    {
                        num15++;
                        int num26 = _random.Next(5, 13);
                        while (Cell(num22, num23 - 1).HasTile && Cell(num22, num23 - 1).TileType != _crackedType && Cell(num22 + num25, num23).HasTile && Cell(num22, num23).HasTile && !Cell(num22 - num25, num23).HasTile && num26 > 0)
                        {
                            Cell(num22, num23, true).TileType = 48;
                            if (!Cell(num22 - num25, num23 - 1).HasTile && !Cell(num22 - num25, num23 + 1).HasTile)
                            {
                                Cell(num22 - num25, num23, true).TileType = 48;
                                Cell(num22 - num25, num23, true).HasTile = true;
                                Cell(num22 - num25, num23, true).Slope = 0;
                        Cell(num22 - num25, num23, true).HalfBlock = false;
                                Cell(num22 - num25 * 2, num23, true).TileType = 48;
                                Cell(num22 - num25 * 2, num23, true).HasTile = true;
                                Cell(num22 - num25 * 2, num23, true).Slope = 0;
                        Cell(num22 - num25 * 2, num23, true).HalfBlock = false;
                            }
                            num23--;
                            num26--;
                        }
                        num26 = _random.Next(5, 13);
                        num23 = num24 + 1;
                        while (Cell(num22, num23 + 1).HasTile && Cell(num22, num23 + 1).TileType != _crackedType && Cell(num22 + num25, num23).HasTile && Cell(num22, num23).HasTile && !Cell(num22 - num25, num23).HasTile && num26 > 0)
                        {
                            Cell(num22, num23, true).TileType = 48;
                            if (!Cell(num22 - num25, num23 - 1).HasTile && !Cell(num22 - num25, num23 + 1).HasTile)
                            {
                                Cell(num22 - num25, num23, true).TileType = 48;
                                Cell(num22 - num25, num23, true).HasTile = true;
                                Cell(num22 - num25, num23, true).Slope = 0;
                        Cell(num22 - num25, num23, true).HalfBlock = false;
                                Cell(num22 - num25 * 2, num23, true).TileType = 48;
                                Cell(num22 - num25 * 2, num23, true).HasTile = true;
                                Cell(num22 - num25 * 2, num23, true).Slope = 0;
                        Cell(num22 - num25 * 2, num23, true).HalfBlock = false;
                            }
                            num23++;
                            num26--;
                        }
                    }
                }
                if (num13 > num14)
                {
                    num13 = 0;
                    num15++;
                }
            }

            for (int num27 = 0; num27 < _numDDoors; num27++)
            {
                int num28 = _DDoorX[num27] - 10;
                int num29 = _DDoorX[num27] + 10;
                int num30 = 100;
                int num31 = 0;
                int num32 = 0;
                int num33 = 0;
                for (int num34 = num28; num34 < num29; num34++)
                {
                    bool flag = true;
                    int num35 = _DDoorY[num27];
                    while (num35 > 10 && !Cell(num34, num35).HasTile)
                    {
                        num35--;
                    }
                    if (!(Cell(num34, num35).TileType is 41 or 43 or 44))
                    {
                        flag = false;
                    }
                    num32 = num35;
                    for (num35 = _DDoorY[num27]; !Cell(num34, num35).HasTile; num35++)
                    {
                    }
                    if (!(Cell(num34, num35).TileType is 41 or 43 or 44))
                    {
                        flag = false;
                    }
                    num33 = num35;
                    if (num33 - num32 < 3)
                    {
                        continue;
                    }
                    int num36 = num34 - 20;
                    int num37 = num34 + 20;
                    int num38 = num33 - 10;
                    int num39 = num33 + 10;
                    for (int num40 = num36; num40 < num37; num40++)
                    {
                        for (int num41 = num38; num41 < num39; num41++)
                        {
                            if (Cell(num40, num41).HasTile && Cell(num40, num41).TileType == 10)
                            {
                                flag = false;
                                break;
                            }
                        }
                    }
                    if (flag)
                    {
                        for (int num42 = num33 - 3; num42 < num33; num42++)
                        {
                            for (int num43 = num34 - 3; num43 <= num34 + 3; num43++)
                            {
                                if (Cell(num43, num42).HasTile)
                                {
                                    flag = false;
                                    break;
                                }
                            }
                        }
                    }
                    if (flag && num33 - num32 < 20)
                    {
                        bool flag2 = false;
                        if (_DDoorPos[num27] == 0 && num33 - num32 < num30)
                        {
                            flag2 = true;
                        }
                        if (_DDoorPos[num27] == -1 && num34 > num31)
                        {
                            flag2 = true;
                        }
                        if (_DDoorPos[num27] == 1 && (num34 < num31 || num31 == 0))
                        {
                            flag2 = true;
                        }
                        if (flag2)
                        {
                            num31 = num34;
                            num30 = num33 - num32;
                        }
                    }
                }
                if (num30 >= 20)
                {
                    continue;
                }
                int num44 = num31;
                int num45 = _DDoorY[num27];
                int num46 = num45;
                for (; !Cell(num44, num45).HasTile; num45++)
                {
                    Cell(num44, num45, true).HasTile = false;
                }
                while (!Cell(num44, num46).HasTile)
                {
                    num46--;
                }
                num45--;
                num46++;
                for (int num47 = num46; num47 < num45 - 2; num47++)
                {
                    Cell(num44, num47, true).Slope = 0;
                        Cell(num44, num47, true).HalfBlock = false;
                    Cell(num44, num47, true).HasTile = true;
                    Cell(num44, num47, true).TileType = num2;
                    if (Cell(num44 - 1, num47).TileType == num2)
                    {
                        Cell(num44 - 1, num47, true).HasTile = false;
                        Cell(num44 - 1, num47, true) = default;
                        Cell(num44 - 1, num47, true).WallType = (ushort)num3;
                    }
                    if (Cell(num44 - 2, num47).TileType == num2)
                    {
                        Cell(num44 - 2, num47, true).HasTile = false;
                        Cell(num44 - 2, num47, true) = default;
                        Cell(num44 - 2, num47, true).WallType = (ushort)num3;
                    }
                    if (Cell(num44 + 1, num47).TileType == num2)
                    {
                        Cell(num44 + 1, num47, true).HasTile = false;
                        Cell(num44 + 1, num47, true) = default;
                        Cell(num44 + 1, num47, true).WallType = (ushort)num3;
                    }
                    if (Cell(num44 + 2, num47).TileType == num2)
                    {
                        Cell(num44 + 2, num47, true).HasTile = false;
                        Cell(num44 + 2, num47, true) = default;
                        Cell(num44 + 2, num47, true).WallType = (ushort)num3;
                    }
                }
                int style = 13;
                if (_random.Next(3) == 0)
                {
                    switch (num3)
                    {
                    case 7:
                        style = 16;
                        break;
                    case 8:
                        style = 17;
                        break;
                    case 9:
                        style = 18;
                        break;
                    }
                }
                PlaceFortObject(num44, num45, 10, style);
                num44--;
                int num48 = num45 - 3;
                while (!Cell(num44, num48).HasTile)
                {
                    num48--;
                }
                if (num45 - num48 < num45 - num46 + 5 && (Cell(num44, num48).TileType is 41 or 43 or 44))
                {
                    for (int num49 = num45 - 4 - _random.Next(3); num49 > num48; num49--)
                    {
                        Cell(num44, num49, true).Slope = 0;
                        Cell(num44, num49, true).HalfBlock = false;
                        Cell(num44, num49, true).HasTile = true;
                        Cell(num44, num49, true).TileType = num2;
                        if (Cell(num44 - 1, num49).TileType == num2)
                        {
                            Cell(num44 - 1, num49, true).HasTile = false;
                            Cell(num44 - 1, num49, true) = default;
                            Cell(num44 - 1, num49, true).WallType = (ushort)num3;
                        }
                        if (Cell(num44 - 2, num49).TileType == num2)
                        {
                            Cell(num44 - 2, num49, true).HasTile = false;
                            Cell(num44 - 2, num49, true) = default;
                            Cell(num44 - 2, num49, true).WallType = (ushort)num3;
                        }
                    }
                }
                num44 += 2;
                num48 = num45 - 3;
                while (!Cell(num44, num48).HasTile)
                {
                    num48--;
                }
                if (num45 - num48 < num45 - num46 + 5 && (Cell(num44, num48).TileType is 41 or 43 or 44))
                {
                    for (int num50 = num45 - 4 - _random.Next(3); num50 > num48; num50--)
                    {
                        Cell(num44, num50, true).HasTile = true;
                        Cell(num44, num50, true).Slope = 0;
                        Cell(num44, num50, true).HalfBlock = false;
                        Cell(num44, num50, true).TileType = num2;
                        if (Cell(num44 + 1, num50).TileType == num2)
                        {
                            Cell(num44 + 1, num50, true).HasTile = false;
                            Cell(num44 + 1, num50, true) = default;
                            Cell(num44 + 1, num50, true).WallType = (ushort)num3;
                        }
                        if (Cell(num44 + 2, num50).TileType == num2)
                        {
                            Cell(num44 + 2, num50, true).HasTile = false;
                            Cell(num44 + 2, num50, true) = default;
                            Cell(num44 + 2, num50, true).WallType = (ushort)num3;
                        }
                    }
                }
                num45++;
                num44--;
                for (int num51 = num45 - 8; num51 < num45; num51++)
                {
                    if (Cell(num44 + 2, num51).TileType == num2)
                    {
                        Cell(num44 + 2, num51, true).HasTile = false;
                        Cell(num44 + 2, num51, true) = default;
                        Cell(num44 + 2, num51, true).WallType = (ushort)num3;
                    }
                    if (Cell(num44 + 3, num51).TileType == num2)
                    {
                        Cell(num44 + 3, num51, true).HasTile = false;
                        Cell(num44 + 3, num51, true) = default;
                        Cell(num44 + 3, num51, true).WallType = (ushort)num3;
                    }
                    if (Cell(num44 - 2, num51).TileType == num2)
                    {
                        Cell(num44 - 2, num51, true).HasTile = false;
                        Cell(num44 - 2, num51, true) = default;
                        Cell(num44 - 2, num51, true).WallType = (ushort)num3;
                    }
                    if (Cell(num44 - 3, num51).TileType == num2)
                    {
                        Cell(num44 - 3, num51, true).HasTile = false;
                        Cell(num44 - 3, num51, true) = default;
                        Cell(num44 - 3, num51, true).WallType = (ushort)num3;
                    }
                }
                Cell(num44 - 1, num45, true).HasTile = true;
                Cell(num44 - 1, num45, true).TileType = num2;
                Cell(num44 - 1, num45, true).Slope = 0;
                        Cell(num44 - 1, num45, true).HalfBlock = false;
                Cell(num44 + 1, num45, true).HasTile = true;
                Cell(num44 + 1, num45, true).TileType = num2;
                Cell(num44 + 1, num45, true).Slope = 0;
                        Cell(num44 + 1, num45, true).HalfBlock = false;
            }
            int[] array = new int[3];
            switch (num3)
            {
            case 7:
                array[0] = 7;
                array[1] = 94;
                array[2] = 95;
                break;
            case 9:
                array[0] = 9;
                array[1] = 96;
                array[2] = 97;
                break;
            default:
                array[0] = 8;
                array[1] = 98;
                array[2] = 99;
                break;
            }
            for (int num52 = 0; num52 < 5; num52++)
            {
                for (int num53 = 0; num53 < 3; num53++)
                {
                    int num54 = _random.Next(40, 240);
                    int num55 = _random.Next(_dMinX, _dMaxX);
                    int num56 = _random.Next(_dMinY, _dMaxY);
                    int spreadExtent = (int)Math.Ceiling((double)num54 * 0.4);
                    for (int num57 = num55 - spreadExtent; num57 <= num55 + spreadExtent; num57++)
                    {
                        for (int num58 = num56 - spreadExtent; num58 <= num56 + spreadExtent; num58++)
                        {
                            if ((double)num58 > _region._worldSurface)
                            {
                                double num59 = Math.Abs(num55 - num57);
                                double num60 = Math.Abs(num56 - num58);
                                if (Math.Sqrt(num59 * num59 + num60 * num60) < (double)num54 * 0.4 && (Cell(num57, num58).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                                {
                                    SpreadDungeonWall(num57, num58, array[num53]);
                                }
                            }
                        }
                    }
                }
            }

            for (int num61 = 0; num61 < _numDungeonPlatforms; num61++)
            {
                int num62 = _dungeonPlatformX[num61];
                int num63 = _dungeonPlatformY[num61];
                int num64 = _settings.Width;
                int num65 = 10;
                if ((double)num63 < _region._worldSurface + 50.0)
                {
                    num65 = 20;
                }
                for (int num66 = num63 - 5; num66 <= num63 + 5; num66++)
                {
                    int num67 = num62;
                    int num68 = num62;
                    bool flag3 = false;
                    if (Cell(num67, num66).HasTile)
                    {
                        flag3 = true;
                    }
                    else
                    {
                        while (!Cell(num67, num66).HasTile)
                        {
                            num67--;
                            if (!(Cell(num67, num66).TileType is 41 or 43 or 44) || num67 == 0)
                            {
                                flag3 = true;
                                break;
                            }
                        }
                        while (!Cell(num68, num66).HasTile)
                        {
                            num68++;
                            if (!(Cell(num68, num66).TileType is 41 or 43 or 44) || num68 == _settings.Width - 1)
                            {
                                flag3 = true;
                                break;
                            }
                        }
                    }
                    if (flag3 || num68 - num67 > num65)
                    {
                        continue;
                    }
                    bool flag4 = true;
                    int num69 = num62 - num65 / 2 - 2;
                    int num70 = num62 + num65 / 2 + 2;
                    int num71 = num66 - 5;
                    int num72 = num66 + 5;
                    for (int num73 = num69; num73 <= num70; num73++)
                    {
                        for (int num74 = num71; num74 <= num72; num74++)
                        {
                            if (Cell(num73, num74).HasTile && Cell(num73, num74).TileType == 19)
                            {
                                flag4 = false;
                                break;
                            }
                        }
                    }
                    for (int num75 = num66 + 3; num75 >= num66 - 5; num75--)
                    {
                        if (Cell(num62, num75).HasTile)
                        {
                            flag4 = false;
                            break;
                        }
                    }
                    if (flag4)
                    {
                        num64 = num66;
                        break;
                    }
                }
                if (num64 <= num63 - 10 || num64 >= num63 + 10)
                {
                    continue;
                }
                int num76 = num62;
                int num77 = num64;
                int num78 = num62 + 1;
                while (!Cell(num76, num77).HasTile)
                {
                    Cell(num76, num77, true).HasTile = true;
                    Cell(num76, num77, true).TileType = 19;
                    Cell(num76, num77, true).Slope = 0;
                        Cell(num76, num77, true).HalfBlock = false;
                    switch (num3)
                    {
                    case 7:
                        Cell(num76, num77, true).FrameY = 108;
                        break;
                    case 8:
                        Cell(num76, num77, true).FrameY = 144;
                        break;
                    default:
                        Cell(num76, num77, true).FrameY = 126;
                        break;
                    }

                    FrameDungeonPlatform(num76, num77);
                    num76--;
                }
                for (; !Cell(num78, num77).HasTile; num78++)
                {
                    Cell(num78, num77, true).HasTile = true;
                    Cell(num78, num77, true).TileType = 19;
                    Cell(num78, num77, true).Slope = 0;
                        Cell(num78, num77, true).HalfBlock = false;
                    switch (num3)
                    {
                    case 7:
                        Cell(num78, num77, true).FrameY = 108;
                        break;
                    case 8:
                        Cell(num78, num77, true).FrameY = 144;
                        break;
                    default:
                        Cell(num78, num77, true).FrameY = 126;
                        break;
                    }
                    FrameDungeonPlatform(num78, num77);
                }
            }

            DecorateDungeon(num2, array);
            _region.PyramidDungeonX = _dungeonX;
        }
        private void DungeonStairs(int i, int j, ushort tileType, int wallType)
        {

            Vector2D zero = Vector2D.Zero;
            double num = _random.Next(5, 9);
            int num2 = 1;
            Vector2D val = new Vector2D
            {
                X = i,
                Y = j
            };
            int num3 = _random.Next(10, 30);
            num2 = ((i <= _dEnteranceX) ? 1 : (-1));
            if (i > _settings.Width - 400)
            {
                num2 = -1;
            }
            else if (i < 400)
            {
                num2 = 1;
            }
            zero.Y = -1.0;
            zero.X = num2;
            if (_random.Next(3) != 0)
            {
                zero.X *= 1.0 + (double)_random.Next(0, 200) * 0.01;
            }
            else if (_random.Next(3) == 0)
            {
                zero.X *= (double)_random.Next(50, 76) * 0.01;
            }
            else if (_random.Next(6) == 0)
            {
                zero.Y *= 2.0;
            }
            if (_dungeonX < _settings.Width / 2 && zero.X < 0.0 && zero.X < 0.5)
            {
                zero.X = -0.5;
            }
            if (_dungeonX > _settings.Width / 2 && zero.X > 0.0 && zero.X > 0.5)
            {
                zero.X = -0.5;
            }
            if (_settings.Drunk)
            {
                num2 *= -1;
                zero.X *= -1.0;
            }
            while (num3 > 0)
            {
                num3--;
                int num4 = (int)(val.X - num - 4.0 - (double)_random.Next(6));
                int num5 = (int)(val.X + num + 4.0 + (double)_random.Next(6));
                int num6 = (int)(val.Y - num - 4.0);
                int num7 = (int)(val.Y + num + 4.0 + (double)_random.Next(6));
                if (num4 < 0)
                {
                    num4 = 0;
                }
                if (num5 > _settings.Width)
                {
                    num5 = _settings.Width;
                }
                if (num6 < 0)
                {
                    num6 = 0;
                }
                if (num7 > _settings.Height)
                {
                    num7 = _settings.Height;
                }
                int num8 = 1;
                if (val.X > (double)(_settings.Width / 2))
                {
                    num8 = -1;
                }
                int num9 = (int)(val.X + _dxStrength1 * 0.6 * (double)num8 + _dxStrength2 * (double)num8);
                int num10 = (int)(_dyStrength2 * 0.5);
                if (val.Y < _region._worldSurface - 5.0 && Cell(num9, (int)(val.Y - num - 6.0 + (double)num10)).WallType == 0 && Cell(num9, (int)(val.Y - num - 7.0 + (double)num10)).WallType == 0 && Cell(num9, (int)(val.Y - num - 8.0 + (double)num10)).WallType == 0)
                {
                    _dSurface = true;
                    RunUnderworldRunner(num9, (int)(val.Y - num - 6.0 + (double)num10), _random.Next(25, 35), _random.Next(10, 20), -1, addTile: false, 0.0, -1.0);
                }
                for (int k = num4; k < num5; k++)
                {
                    for (int l = num6; l < num7; l++)
                    {
                        Cell(k, l, true).LiquidAmount = 0;
                        if (!(Cell(k, l).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                        {
                            Cell(k, l, true).WallType = 0;
                            Cell(k, l, true).HasTile = true;
                            Cell(k, l, true).TileType = tileType;
                        }
                    }
                }
                for (int m = num4 + 1; m < num5 - 1; m++)
                {
                    for (int n = num6 + 1; n < num7 - 1; n++)
                    {
                        Cell(m, n, true).WallType = (ushort)wallType;
                    }
                }
                int num11 = 0;
                if (_random.Next((int)num) == 0)
                {
                    num11 = _random.Next(1, 3);
                }
                num4 = (int)(val.X - num * 0.5 - (double)num11);
                num5 = (int)(val.X + num * 0.5 + (double)num11);
                num6 = (int)(val.Y - num * 0.5 - (double)num11);
                num7 = (int)(val.Y + num * 0.5 + (double)num11);
                if (num4 < 0)
                {
                    num4 = 0;
                }
                if (num5 > _settings.Width)
                {
                    num5 = _settings.Width;
                }
                if (num6 < 0)
                {
                    num6 = 0;
                }
                if (num7 > _settings.Height)
                {
                    num7 = _settings.Height;
                }
                for (int num12 = num4; num12 < num5; num12++)
                {
                    for (int num13 = num6; num13 < num7; num13++)
                    {
                        Cell(num12, num13, true).HasTile = false;
                        PlaceEvilWall(num12, num13, wallType, mute: true);
                    }
                }
                if (_dSurface)
                {
                    num3 = 0;
                }
                val += zero;
                if (val.Y < _region._worldSurface)
                {
                    zero.Y *= 0.98;
                }
            }
            _dungeonX = (int)val.X;
            _dungeonY = (int)val.Y;
        }

        private bool DungeonPitTrap(int i, int j, ushort tileType, int wallType)
        {
            int num = 30;
            int num2 = j;
            int num3 = num2;
            int num4 = _random.Next(8, 19);
            int num5 = _random.Next(19, 46);
            int num6 = num4 + _random.Next(6, 10);
            int num7 = num5 + _random.Next(6, 10);
            if (!(Cell(i, num2).WallType is >= 7 and <= 9 or >= 94 and <= 99))
            {
                return false;
            }
            if (Cell(i, num2).HasTile)
            {
                return false;
            }
            for (int k = num2; k < _settings.Height; k++)
            {
                if (k > _settings.Height - 300)
                {
                    return false;
                }
                if (Cell(i, k).HasTile && SolidCell(i, k))
                {
                    if (Cell(i, k).TileType == 48)
                    {
                        return false;
                    }
                    num2 = k;
                    break;
                }
            }
            if (!(Cell(i - num4, num2).WallType is >= 7 and <= 9 or >= 94 and <= 99) || !(Cell(i + num4, num2).WallType is >= 7 and <= 9 or >= 94 and <= 99))
            {
                return false;
            }
            bool flag = true;
            for (int l = num2; l < num2 + num; l++)
            {
                flag = true;
                for (int m = i - num4; m <= i + num4; m++)
                {
                    TileSnapshot tile = Cell(m, l);
                    if (tile.HasTile && (tile.TileType is 41 or 43 or 44))
                    {
                        flag = false;
                    }
                }
                if (flag)
                {
                    num2 = l;
                    break;
                }
            }
            for (int n = i - num4; n <= i + num4; n++)
            {
                for (int num8 = num2; num8 <= num2 + num5; num8++)
                {
                    TileSnapshot tile2 = Cell(n, num8);
                    if (tile2.HasTile && ((tile2.TileType is 41 or 43 or 44) || tile2.TileType == _crackedType))
                    {
                        return false;
                    }
                }
            }
            bool flag2 = false;
            if (_dungeonLake)
            {
                flag2 = true;
                _dungeonLake = false;
            }
            else if (_random.Next(8) == 0)
            {
                flag2 = true;
            }
            for (int num9 = i - num4; num9 <= i + num4; num9++)
            {
                for (int num10 = num3; num10 <= num2 + num5; num10++)
                {
                    if ((Cell(num9, num10).TileType is 41 or 43 or 44))
                    {
                        Cell(num9, num10, true).TileType = _crackedType;
                        Cell(num9, num10, true).WallType = (ushort)wallType;
                    }
                }
            }
            for (int num11 = i - num6; num11 <= i + num6; num11++)
            {
                for (int num12 = num3; num12 <= num2 + num7; num12++)
                {
                    SetRegionalLava((num11, num12), false);
                    Cell(num11, num12, true).LiquidAmount = 0;
                    if (!(Cell(num11, num12).WallType is >= 7 and <= 9 or >= 94 and <= 99) && Cell(num11, num12).TileType != _crackedType)
                    {
                        Cell(num11, num12, true).Slope = 0;
                        Cell(num11, num12, true).HalfBlock = false;
                        Cell(num11, num12, true).TileType = tileType;
                        Cell(num11, num12, true).HasTile = true;
                        if (num11 > i - num6 && num11 < i + num6 && num12 < num2 + num7)
                        {
                            Cell(num11, num12, true).WallType = (ushort)wallType;
                        }
                    }
                }
            }
            for (int num13 = i - num4; num13 <= i + num4; num13++)
            {
                for (int num14 = num3; num14 <= num2 + num5; num14++)
                {
                    if (Cell(num13, num14).TileType != _crackedType)
                    {
                        if (flag2)
                        {
                            Cell(num13, num14, true).LiquidAmount = byte.MaxValue;
                        }
                        if (num13 == i - num4 || num13 == i + num4 || num14 == num2 + num5)
                        {
                            Cell(num13, num14, true).TileType = 48;
                        }
                        else if ((num13 == i - num4 + 1 && num14 % 2 == 0) || (num13 == i + num4 - 1 && num14 % 2 == 0) || (num14 == num2 + num5 - 1 && num13 % 2 == 0))
                        {
                            Cell(num13, num14, true).TileType = 48;
                        }
                        else
                        {
                            Cell(num13, num14, true).HasTile = false;
                        }
                    }
                }
            }
            return true;
        }

        private void DungeonHalls(int i, int j, ushort tileType, int wallType, bool forceX = false)
        {

            Vector2D zero = Vector2D.Zero;
            double num = _random.Next(4, 6);
            double num2 = num;
            Vector2D zero2 = Vector2D.Zero;
            Vector2D zero3 = Vector2D.Zero;
            int num3 = 1;
            Vector2D val = new Vector2D
            {
                X = i,
                Y = j
            };
            int num4 = _random.Next(35, 80);
            bool flag = false;
            if (_random.Next(6) == 0)
            {
                flag = true;
            }
            if (forceX)
            {
                num4 += 20;
                _lastDungeonHall = Vector2D.Zero;
            }
            else if (_random.Next(5) == 0)
            {
                num *= 2.0;
                num4 /= 2;
            }
            bool flag2 = false;
            bool flag3 = false;
            bool flag4 = true;
            bool flag5 = false;
            while (!flag2)
            {
                flag5 = false;
                if (flag4 && !forceX)
                {
                    bool flag6 = true;
                    bool flag7 = true;
                    bool flag8 = true;
                    bool flag9 = true;
                    int num5 = num4;
                    bool flag10 = false;
                    for (int num6 = j; num6 > j - num5; num6--)
                    {
                        if (Cell(i, num6).WallType == wallType)
                        {
                            if (flag10)
                            {
                                flag6 = false;
                                break;
                            }
                        }
                        else
                        {
                            flag10 = true;
                        }
                    }
                    flag10 = false;
                    for (int k = j; k < j + num5; k++)
                    {
                        if (Cell(i, k).WallType == wallType)
                        {
                            if (flag10)
                            {
                                flag7 = false;
                                break;
                            }
                        }
                        else
                        {
                            flag10 = true;
                        }
                    }
                    flag10 = false;
                    for (int num7 = i; num7 > i - num5; num7--)
                    {
                        if (Cell(num7, j).WallType == wallType)
                        {
                            if (flag10)
                            {
                                flag8 = false;
                                break;
                            }
                        }
                        else
                        {
                            flag10 = true;
                        }
                    }
                    flag10 = false;
                    for (int l = i; l < i + num5; l++)
                    {
                        if (Cell(l, j).WallType == wallType)
                        {
                            if (flag10)
                            {
                                flag9 = false;
                                break;
                            }
                        }
                        else
                        {
                            flag10 = true;
                        }
                    }
                    if (!flag8 && !flag9 && !flag6 && !flag7)
                    {
                        num3 = ((_random.Next(2) != 0) ? 1 : (-1));
                        if (_random.Next(2) == 0)
                        {
                            flag5 = true;
                        }
                    }
                    else
                    {
                        int num8 = _random.Next(4);
                        do
                        {
                            num8 = _random.Next(4);
                        }
                        while (!(num8 == 0 && flag6) && !(num8 == 1 && flag7) && !(num8 == 2 && flag8) && !(num8 == 3 && flag9));
                        switch (num8)
                        {
                        case 0:
                            num3 = -1;
                            break;
                        case 1:
                            num3 = 1;
                            break;
                        default:
                            flag5 = true;
                            num3 = ((num8 != 2) ? 1 : (-1));
                            break;
                        }
                    }
                }
                else
                {
                    num3 = ((_random.Next(2) != 0) ? 1 : (-1));
                    if (_random.Next(2) == 0)
                    {
                        flag5 = true;
                    }
                }
                flag4 = false;
                if (forceX)
                {
                    flag5 = true;
                }
                if (flag5)
                {
                    zero2.Y = 0.0;
                    zero2.X = num3;
                    zero3.Y = 0.0;
                    zero3.X = -num3;
                    zero.Y = 0.0;
                    zero.X = num3;
                    if (_random.Next(3) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.Y = -0.2;
                        }
                        else
                        {
                            zero.Y = 0.2;
                        }
                    }
                }
                else
                {
                    num += 1.0;
                    zero.Y = num3;
                    zero.X = 0.0;
                    zero2.X = 0.0;
                    zero2.Y = num3;
                    zero3.X = 0.0;
                    zero3.Y = -num3;
                    if (_random.Next(3) != 0)
                    {
                        flag3 = true;
                        if (_random.Next(2) == 0)
                        {
                            zero.X = (double)_random.Next(10, 20) * 0.1;
                        }
                        else
                        {
                            zero.X = (double)(-_random.Next(10, 20)) * 0.1;
                        }
                    }
                    else if (_random.Next(2) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.X = (double)_random.Next(20, 40) * 0.01;
                        }
                        else
                        {
                            zero.X = (double)(-_random.Next(20, 40)) * 0.01;
                        }
                    }
                    else
                    {
                        num4 /= 2;
                    }
                }
                if (_lastDungeonHall != zero3)
                {
                    flag2 = true;
                }
            }
            int num9 = 0;
            bool flag11 = val.Y < _region._rockLayer + 100.0;
            if (_settings.Remix)
            {
                flag11 = val.Y < _region._worldSurface + 100.0;
            }
            if (!forceX)
            {
                if (val.X > (double)(_settings.Width - 200))
                {
                    num3 = -1;
                    zero2.Y = 0.0;
                    zero2.X = num3;
                    zero.Y = 0.0;
                    zero.X = num3;
                    if (_random.Next(3) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.Y = -0.2;
                        }
                        else
                        {
                            zero.Y = 0.2;
                        }
                    }
                }
                else if (val.X < 200.0)
                {
                    num3 = 1;
                    zero2.Y = 0.0;
                    zero2.X = num3;
                    zero.Y = 0.0;
                    zero.X = num3;
                    if (_random.Next(3) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.Y = -0.2;
                        }
                        else
                        {
                            zero.Y = 0.2;
                        }
                    }
                }
                else if (val.Y > (double)(_settings.Height - 300))
                {
                    num3 = -1;
                    num += 1.0;
                    zero.Y = num3;
                    zero.X = 0.0;
                    zero2.X = 0.0;
                    zero2.Y = num3;
                    if (_random.Next(2) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.X = (double)_random.Next(20, 50) * 0.01;
                        }
                        else
                        {
                            zero.X = (double)(-_random.Next(20, 50)) * 0.01;
                        }
                    }
                }
                else if (flag11)
                {
                    num3 = 1;
                    num += 1.0;
                    zero.Y = num3;
                    zero.X = 0.0;
                    zero2.X = 0.0;
                    zero2.Y = num3;
                    if (_random.Next(3) != 0)
                    {
                        flag3 = true;
                        if (_random.Next(2) == 0)
                        {
                            zero.X = (double)_random.Next(10, 20) * 0.1;
                        }
                        else
                        {
                            zero.X = (double)(-_random.Next(10, 20)) * 0.1;
                        }
                    }
                    else if (_random.Next(2) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.X = (double)_random.Next(20, 50) * 0.01;
                        }
                        else
                        {
                            zero.X = (double)_random.Next(20, 50) * 0.01;
                        }
                    }
                }
                else if (val.X < (double)(_settings.Width / 2) && val.X > (double)_settings.Width * 0.25)
                {
                    num3 = -1;
                    zero2.Y = 0.0;
                    zero2.X = num3;
                    zero.Y = 0.0;
                    zero.X = num3;
                    if (_random.Next(3) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.Y = -0.2;
                        }
                        else
                        {
                            zero.Y = 0.2;
                        }
                    }
                }
                else if (val.X > (double)(_settings.Width / 2) && val.X < (double)_settings.Width * 0.75)
                {
                    num3 = 1;
                    zero2.Y = 0.0;
                    zero2.X = num3;
                    zero.Y = 0.0;
                    zero.X = num3;
                    if (_random.Next(3) == 0)
                    {
                        if (_random.Next(2) == 0)
                        {
                            zero.Y = -0.2;
                        }
                        else
                        {
                            zero.Y = 0.2;
                        }
                    }
                }
            }
            if (zero2.Y == 0.0)
            {
                _DDoorX[_numDDoors] = (int)val.X;
                _DDoorY[_numDDoors] = (int)val.Y;
                _DDoorPos[_numDDoors] = 0;
                _numDDoors++;
            }
            else
            {
                _dungeonPlatformX[_numDungeonPlatforms] = (int)val.X;
                _dungeonPlatformY[_numDungeonPlatforms] = (int)val.Y;
                _numDungeonPlatforms++;
            }
            _lastDungeonHall = zero2;
            if (Math.Abs(zero.X) > Math.Abs(zero.Y) && _random.Next(3) != 0)
            {
                num = (int)(num2 * ((double)_random.Next(110, 150) * 0.01));
            }
            while (num4 > 0)
            {
                num9++;
                if (zero2.X > 0.0 && val.X > (double)(_settings.Width - 100))
                {
                    num4 = 0;
                }
                else if (zero2.X < 0.0 && val.X < 100.0)
                {
                    num4 = 0;
                }
                else if (zero2.Y > 0.0 && val.Y > (double)(_settings.Height - 100))
                {
                    num4 = 0;
                }
                else if (_settings.Remix && zero2.Y < 0.0 && val.Y < (_region._rockLayer + _region._worldSurface) / 2.0)
                {
                    num4 = 0;
                }
                else if (!_settings.Remix && zero2.Y < 0.0 && val.Y < _region._rockLayer + 50.0)
                {
                    num4 = 0;
                }
                num4--;
                int num10 = (int)(val.X - num - 4.0 - (double)_random.Next(6));
                int num11 = (int)(val.X + num + 4.0 + (double)_random.Next(6));
                int num12 = (int)(val.Y - num - 4.0 - (double)_random.Next(6));
                int num13 = (int)(val.Y + num + 4.0 + (double)_random.Next(6));
                if (num10 < 0)
                {
                    num10 = 0;
                }
                if (num11 > _settings.Width)
                {
                    num11 = _settings.Width;
                }
                if (num12 < 0)
                {
                    num12 = 0;
                }
                if (num13 > _settings.Height)
                {
                    num13 = _settings.Height;
                }
                for (int m = num10; m < num11; m++)
                {
                    for (int n = num12; n < num13; n++)
                    {
                        if (m < _dMinX)
                        {
                            _dMinX = m;
                        }
                        if (m > _dMaxX)
                        {
                            _dMaxX = m;
                        }
                        if (n > _dMaxY)
                        {
                            _dMaxY = n;
                        }
                        Cell(m, n, true).LiquidAmount = 0;
                        if (!(Cell(m, n).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                        {
                            Cell(m, n, true).HasTile = true;
                            Cell(m, n, true).TileType = tileType;
                            Cell(m, n, true).Slope = 0;
                        Cell(m, n, true).HalfBlock = false;
                        }
                    }
                }
                for (int num14 = num10 + 1; num14 < num11 - 1; num14++)
                {
                    for (int num15 = num12 + 1; num15 < num13 - 1; num15++)
                    {
                        Cell(num14, num15, true).WallType = (ushort)wallType;
                    }
                }
                int num16 = 0;
                if (zero.Y == 0.0 && _random.Next((int)num + 1) == 0)
                {
                    num16 = _random.Next(1, 3);
                }
                else if (zero.X == 0.0 && _random.Next((int)num - 1) == 0)
                {
                    num16 = _random.Next(1, 3);
                }
                else if (_random.Next((int)num * 3) == 0)
                {
                    num16 = _random.Next(1, 3);
                }
                num10 = (int)(val.X - num * 0.5 - (double)num16);
                num11 = (int)(val.X + num * 0.5 + (double)num16);
                num12 = (int)(val.Y - num * 0.5 - (double)num16);
                num13 = (int)(val.Y + num * 0.5 + (double)num16);
                if (num10 < 0)
                {
                    num10 = 0;
                }
                if (num11 > _settings.Width)
                {
                    num11 = _settings.Width;
                }
                if (num12 < 0)
                {
                    num12 = 0;
                }
                if (num13 > _settings.Height)
                {
                    num13 = _settings.Height;
                }
                for (int num17 = num10; num17 < num11; num17++)
                {
                    for (int num18 = num12; num18 < num13; num18++)
                    {
                        Cell(num17, num18, true).Slope = 0;
                        Cell(num17, num18, true).HalfBlock = false;
                        if (flag)
                        {
                            if (Cell(num17, num18).HasTile || Cell(num17, num18).WallType != wallType)
                            {
                                Cell(num17, num18, true).HasTile = true;
                                Cell(num17, num18, true).TileType = _crackedType;
                            }
                        }
                        else
                        {
                            Cell(num17, num18, true).HasTile = false;
                        }
                        Cell(num17, num18, true).Slope = 0;
                        Cell(num17, num18, true).HalfBlock = false;
                        Cell(num17, num18, true).WallType = (ushort)wallType;
                    }
                }
                val += zero;
                if (flag3 && num9 > _random.Next(10, 20))
                {
                    num9 = 0;
                    zero.X *= -1.0;
                }
            }
            _dungeonX = (int)val.X;
            _dungeonY = (int)val.Y;
            if (zero2.Y == 0.0)
            {
                _DDoorX[_numDDoors] = (int)val.X;
                _DDoorY[_numDDoors] = (int)val.Y;
                _DDoorPos[_numDDoors] = 0;
                _numDDoors++;
            }
            else
            {
                _dungeonPlatformX[_numDungeonPlatforms] = (int)val.X;
                _dungeonPlatformY[_numDungeonPlatforms] = (int)val.Y;
                _numDungeonPlatforms++;
            }
        }

        private void DungeonRoom(int i, int j, ushort tileType, int wallType)
        {

            double num = _random.Next(15, 30);
            Vector2D val = new Vector2D
            {
                X = (double)_random.Next(-10, 11) * 0.1,
                Y = (double)_random.Next(-10, 11) * 0.1
            };
            Vector2D val2 = new Vector2D
            {
                X = i,
                Y = (double)j - num / 2.0
            };
            int num2 = _random.Next(10, 20);
            double num3 = val2.X;
            double num4 = val2.X;
            double num5 = val2.Y;
            double num6 = val2.Y;
            while (num2 > 0)
            {
                num2--;
                int num7 = (int)(val2.X - num * 0.8 - 5.0);
                int num8 = (int)(val2.X + num * 0.8 + 5.0);
                int num9 = (int)(val2.Y - num * 0.8 - 5.0);
                int num10 = (int)(val2.Y + num * 0.8 + 5.0);
                if (num7 < 0)
                {
                    num7 = 0;
                }
                if (num8 > _settings.Width)
                {
                    num8 = _settings.Width;
                }
                if (num9 < 0)
                {
                    num9 = 0;
                }
                if (num10 > _settings.Height)
                {
                    num10 = _settings.Height;
                }
                for (int k = num7; k < num8; k++)
                {
                    for (int l = num9; l < num10; l++)
                    {
                        if (k < _dMinX)
                        {
                            _dMinX = k;
                        }
                        if (k > _dMaxX)
                        {
                            _dMaxX = k;
                        }
                        if (l > _dMaxY)
                        {
                            _dMaxY = l;
                        }
                        Cell(k, l, true).LiquidAmount = 0;
                        if (!(Cell(k, l).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                        {
                            Cell(k, l, true).Slope = 0;
                        Cell(k, l, true).HalfBlock = false;
                            Cell(k, l, true).HasTile = true;
                            Cell(k, l, true).TileType = tileType;
                        }
                    }
                }
                for (int m = num7 + 1; m < num8 - 1; m++)
                {
                    for (int n = num9 + 1; n < num10 - 1; n++)
                    {
                        Cell(m, n, true).WallType = (ushort)wallType;
                    }
                }
                num7 = (int)(val2.X - num * 0.5);
                num8 = (int)(val2.X + num * 0.5);
                num9 = (int)(val2.Y - num * 0.5);
                num10 = (int)(val2.Y + num * 0.5);
                if (num7 < 0)
                {
                    num7 = 0;
                }
                if (num8 > _settings.Width)
                {
                    num8 = _settings.Width;
                }
                if (num9 < 0)
                {
                    num9 = 0;
                }
                if (num10 > _settings.Height)
                {
                    num10 = _settings.Height;
                }
                if ((double)num7 < num3)
                {
                    num3 = num7;
                }
                if ((double)num8 > num4)
                {
                    num4 = num8;
                }
                if ((double)num9 < num5)
                {
                    num5 = num9;
                }
                if ((double)num10 > num6)
                {
                    num6 = num10;
                }
                for (int num11 = num7; num11 < num8; num11++)
                {
                    for (int num12 = num9; num12 < num10; num12++)
                    {
                        Cell(num11, num12, true).HasTile = false;
                        Cell(num11, num12, true).WallType = (ushort)wallType;
                    }
                }
                val2 += val;
                val.X += (double)_random.Next(-10, 11) * 0.05;
                val.Y += (double)_random.Next(-10, 11) * 0.05;
                if (val.X > 1.0)
                {
                    val.X = 1.0;
                }
                if (val.X < -1.0)
                {
                    val.X = -1.0;
                }
                if (val.Y > 1.0)
                {
                    val.Y = 1.0;
                }
                if (val.Y < -1.0)
                {
                    val.Y = -1.0;
                }
            }
            _dRoomX[_numDRooms] = (int)val2.X;
            _dRoomY[_numDRooms] = (int)val2.Y;
            _dRoomSize[_numDRooms] = (int)num;
            _dRoomL[_numDRooms] = (int)num3;
            _dRoomR[_numDRooms] = (int)num4;
            _dRoomT[_numDRooms] = (int)num5;
            _dRoomB[_numDRooms] = (int)num6;
            _dRoomTreasure[_numDRooms] = false;
            _numDRooms++;
        }

        private void DungeonEnt(int i, int j, ushort tileType, int wallType)
        {

            int num = 60;
            for (int k = i - num; k < i + num; k++)
            {
                for (int l = j - num; l < j + num; l++)
                {
                    if ((k >= 0 && l >= 0 && k < _settings.Width && l < _settings.Height))
                    {
                        Cell(k, l, true).LiquidAmount = 0;
                        SetRegionalLava((k, l), false);
                        Cell(k, l, true).Slope = 0;
                        Cell(k, l, true).HalfBlock = false;
                    }
                }
            }
            double dxStrength = _dxStrength1;
            double dyStrength = _dyStrength1;
            Vector2D val = new Vector2D
            {
                X = i,
                Y = (double)j - dyStrength / 2.0
            };
            _dMinY = (int)val.Y;
            int num2 = 1;
            if (i > _settings.Width / 2)
            {
                num2 = -1;
            }
            if (_settings.Drunk || _settings.Good)
            {
                num2 *= -1;
            }
            int num3 = (int)(val.X - dxStrength * 0.6 - (double)_random.Next(2, 5));
            int num4 = (int)(val.X + dxStrength * 0.6 + (double)_random.Next(2, 5));
            int num5 = (int)(val.Y - dyStrength * 0.6 - (double)_random.Next(2, 5));
            int num6 = (int)(val.Y + dyStrength * 0.6 + (double)_random.Next(8, 16));
            if (num3 < 0)
            {
                num3 = 0;
            }
            if (num4 > _settings.Width)
            {
                num4 = _settings.Width;
            }
            if (num5 < 0)
            {
                num5 = 0;
            }
            if (num6 > _settings.Height)
            {
                num6 = _settings.Height;
            }
            for (int m = num3; m < num4; m++)
            {
                for (int n = num5; n < num6; n++)
                {
                    Cell(m, n, true).LiquidAmount = 0;
                    if (Cell(m, n).WallType != wallType)
                    {
                        Cell(m, n, true).WallType = 0;
                        if (m > num3 + 1 && m < num4 - 2 && n > num5 + 1 && n < num6 - 2)
                        {
                            Cell(m, n, true).WallType = (ushort)wallType;
                        }
                        Cell(m, n, true).HasTile = true;
                        Cell(m, n, true).TileType = tileType;
                        Cell(m, n, true).Slope = 0;
                        Cell(m, n, true).HalfBlock = false;
                    }
                }
            }
            int num7 = num3;
            int num8 = num3 + 5 + _random.Next(4);
            int num9 = num5 - 3 - _random.Next(3);
            int num10 = num5;
            for (int num11 = num7; num11 < num8; num11++)
            {
                for (int num12 = num9; num12 < num10; num12++)
                {
                    Cell(num11, num12, true).LiquidAmount = 0;
                    if (Cell(num11, num12).WallType != wallType)
                    {
                        Cell(num11, num12, true).HasTile = true;
                        Cell(num11, num12, true).TileType = tileType;
                        Cell(num11, num12, true).Slope = 0;
                        Cell(num11, num12, true).HalfBlock = false;
                    }
                }
            }
            num7 = num4 - 5 - _random.Next(4);
            num8 = num4;
            num9 = num5 - 3 - _random.Next(3);
            num10 = num5;
            for (int num13 = num7; num13 < num8; num13++)
            {
                for (int num14 = num9; num14 < num10; num14++)
                {
                    Cell(num13, num14, true).LiquidAmount = 0;
                    if (Cell(num13, num14).WallType != wallType)
                    {
                        Cell(num13, num14, true).HasTile = true;
                        Cell(num13, num14, true).TileType = tileType;
                        Cell(num13, num14, true).Slope = 0;
                        Cell(num13, num14, true).HalfBlock = false;
                    }
                }
            }
            int num15 = 1 + _random.Next(2);
            int num16 = 2 + _random.Next(4);
            int num17 = 0;
            for (int num18 = num3; num18 < num4; num18++)
            {
                for (int num19 = num5 - num15; num19 < num5; num19++)
                {
                    Cell(num18, num19, true).LiquidAmount = 0;
                    if (Cell(num18, num19).WallType != wallType)
                    {
                        Cell(num18, num19, true).HasTile = true;
                        Cell(num18, num19, true).TileType = tileType;
                        Cell(num18, num19, true).Slope = 0;
                        Cell(num18, num19, true).HalfBlock = false;
                    }
                }
                num17++;
                if (num17 >= num16)
                {
                    num18 += num16;
                    num17 = 0;
                }
            }
            for (int num20 = num3; num20 < num4; num20++)
            {
                for (int num21 = num6; (double)num21 < _region._worldSurface; num21++)
                {
                    Cell(num20, num21, true).LiquidAmount = 0;
                    if (!(Cell(num20, num21).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                    {
                        Cell(num20, num21, true).HasTile = true;
                        Cell(num20, num21, true).TileType = tileType;
                    }
                    if (num20 > num3 && num20 < num4 - 1)
                    {
                        Cell(num20, num21, true).WallType = (ushort)wallType;
                    }
                    Cell(num20, num21, true).Slope = 0;
                        Cell(num20, num21, true).HalfBlock = false;
                }
            }
            num3 = (int)(val.X - dxStrength * 0.6);
            num4 = (int)(val.X + dxStrength * 0.6);
            num5 = (int)(val.Y - dyStrength * 0.6);
            num6 = (int)(val.Y + dyStrength * 0.6);
            if (num3 < 0)
            {
                num3 = 0;
            }
            if (num4 > _settings.Width)
            {
                num4 = _settings.Width;
            }
            if (num5 < 0)
            {
                num5 = 0;
            }
            if (num6 > _settings.Height)
            {
                num6 = _settings.Height;
            }
            for (int num22 = num3; num22 < num4; num22++)
            {
                for (int num23 = num5; num23 < num6; num23++)
                {
                    Cell(num22, num23, true).LiquidAmount = 0;
                    Cell(num22, num23, true).WallType = (ushort)wallType;
                    Cell(num22, num23, true).Slope = 0;
                        Cell(num22, num23, true).HalfBlock = false;
                }
            }
            num3 = (int)(val.X - dxStrength * 0.6 - 1.0);
            num4 = (int)(val.X + dxStrength * 0.6 + 1.0);
            num5 = (int)(val.Y - dyStrength * 0.6 - 1.0);
            num6 = (int)(val.Y + dyStrength * 0.6 + 1.0);
            if (num3 < 0)
            {
                num3 = 0;
            }
            if (num4 > _settings.Width)
            {
                num4 = _settings.Width;
            }
            if (num5 < 0)
            {
                num5 = 0;
            }
            if (num6 > _settings.Height)
            {
                num6 = _settings.Height;
            }
            if (_settings.Drunk)
            {
                num3 -= 4;
            }
            for (int num24 = num3; num24 < num4; num24++)
            {
                for (int num25 = num5; num25 < num6; num25++)
                {
                    Cell(num24, num25, true).LiquidAmount = 0;
                    Cell(num24, num25, true).WallType = (ushort)wallType;
                    Cell(num24, num25, true).Slope = 0;
                        Cell(num24, num25, true).HalfBlock = false;
                }
            }
            num3 = (int)(val.X - dxStrength * 0.5);
            num4 = (int)(val.X + dxStrength * 0.5);
            num5 = (int)(val.Y - dyStrength * 0.5);
            num6 = (int)(val.Y + dyStrength * 0.5);
            if (num3 < 0)
            {
                num3 = 0;
            }
            if (num4 > _settings.Width)
            {
                num4 = _settings.Width;
            }
            if (num5 < 0)
            {
                num5 = 0;
            }
            if (num6 > _settings.Height)
            {
                num6 = _settings.Height;
            }
            for (int num26 = num3; num26 < num4; num26++)
            {
                for (int num27 = num5; num27 < num6; num27++)
                {
                    Cell(num26, num27, true).LiquidAmount = 0;
                    Cell(num26, num27, true).HasTile = false;
                    Cell(num26, num27, true).WallType = (ushort)wallType;
                }
            }
            int num28 = (int)val.X;
            int num29 = num6;
            for (int num30 = 0; num30 < 20; num30++)
            {
                num28 = (int)val.X - num30;
                if (!Cell(num28, num29).HasTile && (Cell(num28, num29).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                {
                    _dungeonPlatformX[_numDungeonPlatforms] = num28;
                    _dungeonPlatformY[_numDungeonPlatforms] = num29;
                    _numDungeonPlatforms++;
                    break;
                }
                num28 = (int)val.X + num30;
                if (!Cell(num28, num29).HasTile && (Cell(num28, num29).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                {
                    _dungeonPlatformX[_numDungeonPlatforms] = num28;
                    _dungeonPlatformY[_numDungeonPlatforms] = num29;
                    _numDungeonPlatforms++;
                    break;
                }
            }
            val.X += dxStrength * 0.6 * (double)num2;
            val.Y += dyStrength * 0.5;
            dxStrength = _dxStrength2;
            dyStrength = _dyStrength2;
            val.X += dxStrength * 0.55 * (double)num2;
            val.Y -= dyStrength * 0.5;
            num3 = (int)(val.X - dxStrength * 0.6 - (double)_random.Next(1, 3));
            num4 = (int)(val.X + dxStrength * 0.6 + (double)_random.Next(1, 3));
            num5 = (int)(val.Y - dyStrength * 0.6 - (double)_random.Next(1, 3));
            num6 = (int)(val.Y + dyStrength * 0.6 + (double)_random.Next(6, 16));
            if (num3 < 0)
            {
                num3 = 0;
            }
            if (num4 > _settings.Width)
            {
                num4 = _settings.Width;
            }
            if (num5 < 0)
            {
                num5 = 0;
            }
            if (num6 > _settings.Height)
            {
                num6 = _settings.Height;
            }
            for (int num31 = num3; num31 < num4; num31++)
            {
                for (int num32 = num5; num32 < num6; num32++)
                {
                    Cell(num31, num32, true).LiquidAmount = 0;
                    if (Cell(num31, num32).WallType == wallType)
                    {
                        continue;
                    }
                    bool flag = true;
                    if (num2 < 0)
                    {
                        if ((double)num31 < val.X - dxStrength * 0.5)
                        {
                            flag = false;
                        }
                    }
                    else if ((double)num31 > val.X + dxStrength * 0.5 - 1.0)
                    {
                        flag = false;
                    }
                    if (flag)
                    {
                        Cell(num31, num32, true).WallType = 0;
                        Cell(num31, num32, true).HasTile = true;
                        Cell(num31, num32, true).TileType = tileType;
                        Cell(num31, num32, true).Slope = 0;
                        Cell(num31, num32, true).HalfBlock = false;
                    }
                }
            }
            for (int num33 = num3; num33 < num4; num33++)
            {
                for (int num34 = num6; (double)num34 < _region._worldSurface; num34++)
                {
                    Cell(num33, num34, true).LiquidAmount = 0;
                    if (!(Cell(num33, num34).WallType is >= 7 and <= 9 or >= 94 and <= 99))
                    {
                        Cell(num33, num34, true).HasTile = true;
                        Cell(num33, num34, true).TileType = tileType;
                    }
                    Cell(num33, num34, true).WallType = (ushort)wallType;
                    Cell(num33, num34, true).Slope = 0;
                        Cell(num33, num34, true).HalfBlock = false;
                }
            }
            num3 = (int)(val.X - dxStrength * 0.5);
            num4 = (int)(val.X + dxStrength * 0.5);
            num7 = num3;
            if (num2 < 0)
            {
                num7++;
            }
            num8 = num7 + 5 + _random.Next(4);
            num9 = num5 - 3 - _random.Next(3);
            num10 = num5;
            for (int num35 = num7; num35 < num8; num35++)
            {
                for (int num36 = num9; num36 < num10; num36++)
                {
                    Cell(num35, num36, true).LiquidAmount = 0;
                    if (Cell(num35, num36).WallType != wallType)
                    {
                        Cell(num35, num36, true).HasTile = true;
                        Cell(num35, num36, true).TileType = tileType;
                        Cell(num35, num36, true).Slope = 0;
                        Cell(num35, num36, true).HalfBlock = false;
                    }
                }
            }
            num7 = num4 - 5 - _random.Next(4);
            num8 = num4;
            num9 = num5 - 3 - _random.Next(3);
            num10 = num5;
            for (int num37 = num7; num37 < num8; num37++)
            {
                for (int num38 = num9; num38 < num10; num38++)
                {
                    Cell(num37, num38, true).LiquidAmount = 0;
                    if (Cell(num37, num38).WallType != wallType)
                    {
                        Cell(num37, num38, true).HasTile = true;
                        Cell(num37, num38, true).TileType = tileType;
                        Cell(num37, num38, true).Slope = 0;
                        Cell(num37, num38, true).HalfBlock = false;
                    }
                }
            }
            num15 = 1 + _random.Next(2);
            num16 = 2 + _random.Next(4);
            num17 = 0;
            if (num2 < 0)
            {
                num4++;
            }
            for (int num39 = num3 + 1; num39 < num4 - 1; num39++)
            {
                for (int num40 = num5 - num15; num40 < num5; num40++)
                {
                    Cell(num39, num40, true).LiquidAmount = 0;
                    if (Cell(num39, num40).WallType != wallType)
                    {
                        Cell(num39, num40, true).HasTile = true;
                        Cell(num39, num40, true).TileType = tileType;
                        Cell(num39, num40, true).Slope = 0;
                        Cell(num39, num40, true).HalfBlock = false;
                    }
                }
                num17++;
                if (num17 >= num16)
                {
                    num39 += num16;
                    num17 = 0;
                }
            }
            if (!_settings.Drunk)
            {
                num3 = (int)(val.X - dxStrength * 0.6);
                num4 = (int)(val.X + dxStrength * 0.6);
                num5 = (int)(val.Y - dyStrength * 0.6);
                num6 = (int)(val.Y + dyStrength * 0.6);
                if (num3 < 0)
                {
                    num3 = 0;
                }
                if (num4 > _settings.Width)
                {
                    num4 = _settings.Width;
                }
                if (num5 < 0)
                {
                    num5 = 0;
                }
                if (num6 > _settings.Height)
                {
                    num6 = _settings.Height;
                }
                for (int num41 = num3; num41 < num4; num41++)
                {
                    for (int num42 = num5; num42 < num6; num42++)
                    {
                        Cell(num41, num42, true).LiquidAmount = 0;
                        Cell(num41, num42, true).WallType = 0;
                    }
                }
            }
            num3 = (int)(val.X - dxStrength * 0.5);
            num4 = (int)(val.X + dxStrength * 0.5);
            num5 = (int)(val.Y - dyStrength * 0.5);
            num6 = (int)(val.Y + dyStrength * 0.5);
            if (num3 < 0)
            {
                num3 = 0;
            }
            if (num4 > _settings.Width)
            {
                num4 = _settings.Width;
            }
            if (num5 < 0)
            {
                num5 = 0;
            }
            if (num6 > _settings.Height)
            {
                num6 = _settings.Height;
            }
            for (int num43 = num3; num43 < num4; num43++)
            {
                for (int num44 = num5; num44 < num6; num44++)
                {
                    Cell(num43, num44, true).LiquidAmount = 0;
                    Cell(num43, num44, true).HasTile = false;
                    Cell(num43, num44, true).WallType = 0;
                }
            }
            long regionStart = _geometry.GetChunkStartX(new ChunkCoord(_firstChunk, 0));
            _region.DungeonState = (new GlobalTilePosition(checked(regionStart + (int)val.X), num6),
                new GlobalTilePosition(checked(regionStart + _dungeonX), _dungeonY), _crackedType);
            if (_settings.Drunk)
            {
                // 树和通道消耗地牢的同一条随机流，必须先于入口砌墙及装饰。
                int treeY = (int)_region._worldSurface;
                const int minTreeY = 50;
                while (treeY > minTreeY)
                {
                    int clear = 0;
                    for (; clear < 5; clear++)
                    {
                        ref TileSnapshot tile = ref Cell(_dungeonX, treeY - clear);
                        if (tile.HasTile || tile.WallType != 0) break;
                    }
                    if (clear == 5) break;
                    treeY--;
                }
                if (treeY > minTreeY) GrowDungeonTree(_dungeonX, treeY);
            }
            else
            {
                int num47 = 100;
                if (num2 == 1)
                {
                    int num48 = 0;
                    for (int num49 = num4; num49 < num4 + num47; num49++)
                    {
                        num48++;
                        for (int num50 = num6 + num48; num50 < num6 + num47; num50++)
                        {
                            Cell(num49, num50, true).LiquidAmount = 0;
                            Cell(num49, num50 - 1, true).LiquidAmount = 0;
                            Cell(num49, num50 - 2, true).LiquidAmount = 0;
                            Cell(num49, num50 - 3, true).LiquidAmount = 0;
                            if (!(Cell(num49, num50).WallType is >= 7 and <= 9 or >= 94 and <= 99) && Cell(num49, num50).WallType != 3 && Cell(num49, num50).WallType != 83)
                            {
                                Cell(num49, num50, true).HasTile = true;
                                Cell(num49, num50, true).TileType = tileType;
                                Cell(num49, num50, true).Slope = 0;
                        Cell(num49, num50, true).HalfBlock = false;
                            }
                        }
                    }
                }
                else
                {
                    int num51 = 0;
                    for (int num52 = num3; num52 > num3 - num47; num52--)
                    {
                        num51++;
                        for (int num53 = num6 + num51; num53 < num6 + num47; num53++)
                        {
                            Cell(num52, num53, true).LiquidAmount = 0;
                            Cell(num52, num53 - 1, true).LiquidAmount = 0;
                            Cell(num52, num53 - 2, true).LiquidAmount = 0;
                            Cell(num52, num53 - 3, true).LiquidAmount = 0;
                            if (!(Cell(num52, num53).WallType is >= 7 and <= 9 or >= 94 and <= 99) && Cell(num52, num53).WallType != 3 && Cell(num52, num53).WallType != 83)
                            {
                                Cell(num52, num53, true).HasTile = true;
                                Cell(num52, num53, true).TileType = tileType;
                                Cell(num52, num53, true).Slope = 0;
                        Cell(num52, num53, true).HalfBlock = false;
                            }
                        }
                    }
                }
            }
            num15 = 1 + _random.Next(2);
            num16 = 2 + _random.Next(4);
            num17 = 0;
            num3 = (int)(val.X - dxStrength * 0.5);
            num4 = (int)(val.X + dxStrength * 0.5);
            if (_settings.Drunk)
            {
                if (num2 == 1)
                {
                    num4--;
                    num3--;
                }
                else
                {
                    num3++;
                    num4++;
                }
            }
            else
            {
                num3 += 2;
                num4 -= 2;
            }
            for (int num54 = num3; num54 < num4; num54++)
            {
                for (int num55 = num5; num55 < num6 + 1; num55++)
                {
                    PlaceEvilWall(num54, num55, wallType, mute: true);
                }
                if (!_settings.Drunk)
                {
                    num17++;
                    if (num17 >= num16)
                    {
                        num54 += num16 * 2;
                        num17 = 0;
                    }
                }
            }
            if (_settings.Drunk)
            {
                num3 = (int)(val.X - dxStrength * 0.5);
                num4 = (int)(val.X + dxStrength * 0.5);
                if (num2 == 1)
                {
                    num3 = num4 - 3;
                }
                else
                {
                    num4 = num3 + 3;
                }
                for (int num56 = num3; num56 < num4; num56++)
                {
                    for (int num57 = num5; num57 < num6 + 1; num57++)
                    {
                        Cell(num56, num57, true).HasTile = true;
                        Cell(num56, num57, true).TileType = tileType;
                        Cell(num56, num57, true).Slope = 0;
                        Cell(num56, num57, true).HalfBlock = false;
                    }
                }
            }
            val.X -= dxStrength * 0.6 * (double)num2;
            val.Y += dyStrength * 0.5;
            dxStrength = 15.0;
            dyStrength = 3.0;
            val.Y -= dyStrength * 0.5;
            num3 = (int)(val.X - dxStrength * 0.5);
            num4 = (int)(val.X + dxStrength * 0.5);
            num5 = (int)(val.Y - dyStrength * 0.5);
            num6 = (int)(val.Y + dyStrength * 0.5);
            if (num3 < 0)
            {
                num3 = 0;
            }
            if (num4 > _settings.Width)
            {
                num4 = _settings.Width;
            }
            if (num5 < 0)
            {
                num5 = 0;
            }
            if (num6 > _settings.Height)
            {
                num6 = _settings.Height;
            }
            for (int num58 = num3; num58 < num4; num58++)
            {
                for (int num59 = num5; num59 < num6; num59++)
                {
                    Cell(num58, num59, true).HasTile = false;
                }
            }
            if (num2 < 0)
            {
                val.X -= 1.0;
            }
            PlaceFortObject((int)val.X, (int)val.Y + 1, 10, 13);
        }

        private void GrowDungeonTree(int x, int groundY)
        {
            const byte paint = 28;
            const ushort leaves = 192;
            int left = x - _random.Next(2, 3);
            int right = x + _random.Next(2, 3);
            if (_random.Next(5) == 0)
            {
                if (_random.Next(2) == 0) left--;
                else right++;
            }
            int width = right - left;
            (int Left, int Right) trunk = (left, right);
            Span<(int X, int Y, int Direction, int Width)> branches = stackalloc (int, int, int, int)[width];
            (int X, int Y, bool Round)[] crowns = new (int, int, bool)[2000];
            int crownCount = 0;
            int gap = _random.Next(-8, -4);
            int side = _random.Next(2);
            int y = groundY;
            int spacing = _random.Next(5, 15);
            _treePassageOpen = true;
            int branchCount = 0;
            while (branchCount < width)
            {
                gap++;
                if (gap > spacing)
                {
                    spacing = _random.Next(5, 15);
                    gap = 0;
                    int branchY = y + _random.Next(5);
                    if (_random.Next(5) == 0) side = 1 - side;
                    int direction = side == 0 ? -1 : 1;
                    branches[branchCount++] = (side == 0 ? left : right, branchY, direction, right - left);
                    bool narrow = _random.Next(2) == 0;
                    if (narrow && side == 0) left++;
                    else if (narrow) right--;
                    side = 1 - side;
                }
                for (int col = left; col <= right; col++)
                {
                    ref TileSnapshot wood = ref Cell(col, y, true);
                    wood.TileType = DungeonTreeWood;
                    wood.HasTile = true;
                    wood.HalfBlock = false;
                    wood.Slope = 0;
                    wood.TileColor = paint;
                }
                y--;
            }

            for (int index = 0; index < branchCount - 1; index++)
            {
                (int bx, int by, int direction, int branchWidth) = branches[index];
                bx += direction;
                int length = (int)(branchWidth * (1.0 + _random.Next(20, 30) * 0.1));
                ref TileSnapshot baseWood = ref Cell(bx, by + 1, true);
                baseWood.TileType = DungeonTreeWood;
                baseWood.HasTile = true;
                baseWood.HalfBlock = false;
                baseWood.TileColor = paint;
                int fork = _random.Next(3, 5);
                while (length > 0)
                {
                    length--;
                    ref TileSnapshot wood = ref Cell(bx, by, true);
                    wood.TileType = DungeonTreeWood;
                    wood.HasTile = true;
                    wood.HalfBlock = false;
                    wood.TileColor = paint;
                    wood.Slope = 0;
                    if (_random.Next(10) == 0) by += _random.Next(2) != 0 ? 1 : -1;
                    else bx += direction;
                    if (fork > 0) fork--;
                    else if (_random.Next(2) == 0)
                    {
                        fork = _random.Next(2, 5);
                        int tipY = by + (_random.Next(2) == 0 ? -1 : 1);
                        ref TileSnapshot joint = ref Cell(bx, by, true);
                        joint.TileType = DungeonTreeWood;
                        joint.HasTile = true;
                        joint.HalfBlock = false;
                        joint.TileColor = paint;
                        joint.Slope = 0;
                        ref TileSnapshot tip = ref Cell(bx, tipY, true);
                        tip.TileType = DungeonTreeWood;
                        tip.HasTile = true;
                        tip.HalfBlock = false;
                        tip.TileColor = paint;
                        crowns[crownCount++] = (bx, by, false);
                    }
                    if (length == 0) crowns[crownCount++] = (bx, by, false);
                }
            }

            int topX = (left + right) / 2;
            int height = _random.Next(width * 3, width * 5);
            int leftGap = 0, rightGap = 0;
            for (; height > 0; height--, y--)
            {
                ref TileSnapshot top = ref Cell(topX, y, true);
                top.TileType = DungeonTreeWood;
                top.HasTile = true;
                top.HalfBlock = false;
                top.TileColor = paint;
                if (leftGap > 0) leftGap--;
                if (rightGap > 0) rightGap--;
                for (int direction = -1; direction <= 1; direction += 2)
                {
                    if ((direction < 0 ? leftGap : rightGap) != 0 || _random.Next(2) != 0) continue;
                    int bx = topX, by = y;
                    int length = _random.Next(width, width * 3);
                    if (direction < 0) leftGap = _random.Next(3, 5);
                    else rightGap = _random.Next(3, 5);
                    int fork = 0;
                    while (length > 0)
                    {
                        length--;
                        bx += direction;
                        ref TileSnapshot wood = ref Cell(bx, by, true);
                        wood.TileType = DungeonTreeWood;
                        wood.HasTile = true;
                        wood.HalfBlock = false;
                        wood.TileColor = paint;
                        if (length == 0) crowns[crownCount++] = (bx, by, true);
                        if (_random.Next(5) == 0)
                        {
                            by += _random.Next(2) != 0 ? 1 : -1;
                            ref TileSnapshot bend = ref Cell(bx, by, true);
                            bend.TileType = DungeonTreeWood;
                            bend.HasTile = true;
                            bend.HalfBlock = false;
                            bend.TileColor = paint;
                        }
                        if (fork > 0) fork--;
                        else if (_random.Next(3) == 0)
                        {
                            fork = _random.Next(2, 4);
                            int tipY = by + (_random.Next(2) != 0 ? 1 : -1);
                            ref TileSnapshot tip = ref Cell(bx, tipY, true);
                            tip.TileType = DungeonTreeWood;
                            tip.HasTile = true;
                            tip.HalfBlock = false;
                            tip.TileColor = paint;
                            crowns[crownCount++] = (bx, tipY, true);
                            crowns[crownCount++] = (bx + _random.Next(-5, 6), tipY + _random.Next(-5, 6), true);
                        }
                    }
                }
                crowns[crownCount++] = (topX, y, false);
                if (_random.Next(4) == 0)
                {
                    topX += _random.Next(2) != 0 ? 1 : -1;
                    ref TileSnapshot bend = ref Cell(topX, y, true);
                    bend.TileType = DungeonTreeWood;
                    bend.HasTile = true;
                    bend.HalfBlock = false;
                    bend.TileColor = paint;
                }
            }

            // 地下树根保留原格的颜色，且不穿过已有生命木墙。
            int center = (trunk.Left + trunk.Right) / 2;
            for (int col = trunk.Left; col <= trunk.Right; col++)
            {
                int depth = _random.Next(1, 6);
                int rootY = groundY + 1;
                while (depth > 0)
                {
                    if (TreeSolid(col, rootY)) depth--;
                    ref TileSnapshot root = ref Cell(col, rootY, true);
                    root.TileType = DungeonTreeWood;
                    root.HasTile = true;
                    root.HalfBlock = false;
                    root.Slope = 0;
                    rootY++;
                }
                int roots = _random.Next(2, width + 1);
                for (int index = 0; index < roots; index++)
                {
                    int rx = col, ry = rootY;
                    int direction = Math.Sign(col - center);
                    int dx = direction, dy = 1;
                    int length = _random.Next((int)(width * 3.5), width * 6);
                    while (length > 0)
                    {
                        length--;
                        rx += dx;
                        for (int step = 0; step < 2; step++)
                        {
                            if (step == 1) ry += dy;
                            if (Cell(rx, ry).WallType == DungeonTreeWall) continue;
                            ref TileSnapshot root = ref Cell(rx, ry, true);
                            root.TileType = DungeonTreeWood;
                            root.HasTile = true;
                            root.HalfBlock = false;
                            root.Slope = 0;
                        }
                        if (!Cell(rx, ry + 1).HasTile)
                        {
                            dx = 0;
                            dy = 1;
                        }
                        if (_random.Next(3) == 0) dx = direction == 0 ? _random.Next(-1, 2) : dx == 0 ? direction : 0;
                        if (_random.Next(3) == 0) dy = 1 - dy;
                    }
                }
            }

            for (int index = 0; !_settings.Remix && index < crownCount; index++)
            {
                (int cx, int cy, bool round) = crowns[index];
                int radius = (int)(_random.Next(5, 8) * (1.0 + width * 0.05));
                if (round) radius = _random.Next(6, 12) + width;
                double stretch = 2.0 - _random.Next(5) * 0.1;
                double limit = radius * 0.9;
                for (int col = cx - radius * 2; col <= cx + radius * 2; col++)
                {
                    for (int row = cy - radius * 2; row <= cy + radius * 2; row++)
                    {
                        int dx = cx - col, dy = cy - row;
                        if (round ? dx * dx + dy * dy >= limit * limit : Math.Abs(dx) + Math.Abs(dy) * stretch >= radius) continue;
                        if (Cell(col, row).TileType == DungeonTreeWood) continue;
                        ref TileSnapshot leaf = ref Cell(col, row, true);
                        leaf.TileType = leaves;
                        leaf.HasTile = true;
                        leaf.HalfBlock = false;
                        leaf.TileColor = paint;
                    }
                }
            }
            GrowDungeonTree_MakePassage(groundY, trunk);
            _treePassageOpen = false;
        }

        private void GrowDungeonTree_MakePassage(int groundY, (int Left, int Right) trunk)
        {
            const int woodStyle = 23, dungeonStyle = 12;
            int left = trunk.Left, right = trunk.Right;
            int rows = 0;
            bool firstPlatform = true;
            // 母本仍抽取一次间距，地牢通道本身不生成密室。
            _random.Next(5, 16);
            for (int y = groundY - 5; y <= _dungeonY - 5; y++)
            {
                int center = (left + right) / 2;
                int edge = y > groundY && right - left <= 4 ? 2 : 1;
                for (int x = left - edge; x <= right + edge; x++)
                {
                    ref TileSnapshot tile = ref Cell(x, y);
                    if (x < center - 1 || x > center + 1)
                    {
                        bool protectedTile = tile.TileType is 15 or 304 or 21 or 10 || Cell(x - 1, y).TileType == 10 || Cell(x + 1, y).TileType == 10;
                        if (!protectedTile && !_settings.StructureRules.IsDungeonWall(tile.WallType))
                        {
                            ref TileSnapshot wood = ref Cell(x, y, true);
                            wood.TileType = DungeonTreeWood;
                            wood.HasTile = true;
                            wood.HalfBlock = false;
                        }
                        if (!protectedTile && Cell(x - 1, y).TileType == 40) Cell(x - 1, y, true).TileType = 0;
                        if (!protectedTile && Cell(x + 1, y).TileType == 40) Cell(x + 1, y, true).TileType = 0;
                        if (y <= groundY && y > groundY - 4 && x > left - edge && x < right + edge)
                            Cell(x, y, true).WallType = DungeonTreeWall;
                        continue;
                    }
                    if (y <= groundY - 4) continue;
                    if (tile.TileType is not (19 or 15 or 304 or 21 or 10) && Cell(x, y - 1).TileType is not (15 or 304 or 21 or 10) && Cell(x, y + 1).TileType != 10)
                        Cell(x, y, true).HasTile = false;
                    if (!_settings.StructureRules.IsDungeonWall(tile.WallType)) Cell(x, y, true).WallType = DungeonTreeWall;
                    for (int neighbor = x - 1; neighbor <= x + 1; neighbor += 2)
                    {
                        ushort wall = Cell(neighbor, y).WallType;
                        if (!_settings.StructureRules.IsDungeonWall(wall) && (wall != 0 || y >= _region._worldSurface))
                            Cell(neighbor, y, true).WallType = DungeonTreeWall;
                    }
                    if (y == groundY)
                    {
                        Cell(x, y + 1, true).HasTile = false;
                        PlaceStructureObject(x, y + 1, 19, woodStyle);
                    }
                }

                rows++;
                if (rows < 6) continue;
                rows = 0;
                int shift = _random.Next(3);
                if (firstPlatform) shift = 2;
                else if (shift == 0) shift = -1;
                if (shift == -1 && Cell(left - 5, y).WallType == DungeonTreeWall) shift = 1;
                else if (shift == 1 && Cell(right + 5, y).WallType == DungeonTreeWall) shift = -1;
                if (shift != 2)
                {
                    left += shift;
                    right += shift;
                    continue;
                }
                firstPlatform = false;
                bool atDungeon = _settings.StructureRules.IsDungeonWall(Cell(left, y + 1).WallType)
                    || _settings.StructureRules.IsDungeonWall(Cell(left + 1, y + 1).WallType)
                    || _settings.StructureRules.IsDungeonWall(Cell(left + 2, y + 1).WallType);
                if (!TreeSolid(left - 1, y + 1) && !TreeSolid(right + 1, y + 1) && atDungeon) continue;
                for (int x = center - 1; x <= center + 1; x++)
                {
                    ref TileSnapshot platform = ref Cell(x, y + 1, true);
                    platform.HasTile = false;
                    platform.HalfBlock = false;
                    platform.Slope = 0;
                    PlaceStructureObject(x, y + 1, 19, atDungeon ? dungeonStyle : woodStyle);
                }
            }
            for (int x = trunk.Left; x <= trunk.Right; x++)
            {
                for (int y = groundY - 3; y <= groundY; y++)
                {
                    ref TileSnapshot tile = ref Cell(x, y, true);
                    tile.HasTile = false;
                    if (!_settings.StructureRules.IsDungeonWall(tile.WallType)) tile.WallType = DungeonTreeWall;
                }
            }
        }

        private void SpreadDungeonWall(int x, int y, int wallType)
        {
            Queue<(int X, int Y)> frontier = new();
            HashSet<(int X, int Y)> visited = new();
            frontier.Enqueue((x,y));
            while (frontier.TryDequeue(out (int X,int Y) point))
            {
                (int col, int row) = point;
                if (!visited.Add(point) || col < 1 || row < 1 || col >= _settings.Width - 1 || row >= _settings.Height - 1) continue;
                TileSnapshot tile = Cell(col,row);
                if (!SolidCell(col,row) && tile.WallType != wallType && tile.WallType is not (0 or 244))
                {
                    Cell(col,row,true).WallType = (ushort)wallType;
                    foreach ((int dx, int dy) in LiquidNeighbors) frontier.Enqueue((col+dx,row+dy));
                }
                else if (tile.HasTile) Cell(col,row,true).WallType = (ushort)wallType;
            }
        }
    }
}
