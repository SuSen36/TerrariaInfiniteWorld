using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal readonly int[,] TrapDiagnostics = new int[4, 2];
        private Point _trapShimmer;
        private int _trapLava;
        private bool _breakingTrapObject;
        private bool _shatteringTrapFossils;

        private void FrameTrapNeighbors(int x, int y)
        {
            LateDecorationInputs? previousRules = LateFrameRules;
            bool previousMode = FramingStructureObjects;
            LateFrameRules = _lateInput;
            FramingStructureObjects = true;
            bool vanillaReference = _settings.ColumnMode == TerrainColumnMode.VanillaReference;
            for (int col=x-1;col<=x+1;col++)
                for (int row=y-1;row<=y+1;row++)
                {
                    Frame(col, row, col == x && row == y);
                    TileSnapshot part=Cell(col,row);
                    if (!part.HasTile) continue;
                    if (vanillaReference && part.TileType == TileID.PressurePlates)
                    {
                        if (!TrapSolidTop(col, row + 1)) KillTrapTile(col, row);
                        continue;
                    }
                    bool altar = vanillaReference && part.TileType == TileID.DemonAltar;
                    if (_breakingTrapObject || !altar && part.TileType is not (12 or 28 or 105 or 138 or 664)) continue;
                    int width = altar ? 3 : 2;
                    int height=part.TileType==105?3:2;
                    int left=col-(part.FrameX/18%width), top=row-(part.FrameY/18%height);
                    bool valid=true;
                    for(int dx=0;dx<width;dx++)
                    {
                        if (altar) valid &= TrapSolidTop(left + dx, top + height) && !TileID.Sets.Boulders[Cell(left + dx, top + height).TileType];
                        else if (!TileID.Sets.Boulders[part.TileType]) valid &= LateSupport(left+dx, top+height);
                        for(int dy=0;dy<height;dy++)
                        {
                            TileSnapshot tile=Cell(left+dx,top+dy);
                            valid &= tile.HasTile && tile.TileType==part.TileType && tile.FrameX/18%width==dx && tile.FrameY/18%height==dy;
                        }
                    }
                    if (TileID.Sets.Boulders[part.TileType])
                    {
                        bool supported = false;
                        for (int dx = 0; dx < 2; dx++)
                        {
                            TileSnapshot below = Cell(left+dx, top+2);
                            ushort above = Cell(left+dx, top-1).TileType;
                            supported |= below.HasTile && !below.Inactive && LateSolid(below.TileType) && !below.HalfBlock && below.Slope is not (1 or 2) || _lateInput.BasicChest[above] || TileID.Sets.BasicDresser[above] || TileID.Sets.BasicChestFake[above] || above is 470 or 475;
                        }
                        valid &= supported;
                    }
                    if(valid) continue;
                    _breakingTrapObject=true;
                    for(int dx=0;dx<width;dx++)
                        for(int dy=0;dy<height;dy++)
                        {
                            TileSnapshot tile=Cell(left+dx,top+dy);
                            if(tile.HasTile && tile.TileType==part.TileType) KillTrapTile(left+dx,top+dy);
                        }
                    _breakingTrapObject=false;
                    if (TileID.Sets.Boulders[part.TileType])
                        for (int dx=-1;dx<=2;dx++) for (int dy=-1;dy<=2;dy++) Frame(left+dx,top+dy);
                    if(part.TileType==28)
                    {
                        int style=part.FrameY/36;
                        if(style is >=25 and <=30){_random.Next(3);_random.Next(3);}
                        if(style is >=31 and <=33){int pieces=_random.Next(2,5);for(int i=0;i<pieces;i++) _random.Next(6);}
                    }
                }
            FramingStructureObjects = previousMode;
            LateFrameRules = previousRules;
        }
        private bool TrapSolidTop(int x, int y)
        {
            TileSnapshot floor = Cell(x, y);
            bool supported = floor.HasTile && !floor.Inactive && !floor.HalfBlock &&
                (LateSolid(floor.TileType) || _settings.StructureRules.IsSolidTop(floor.TileType));
            if (supported && floor.Slope is 1 or 2)
            {
                int frame = floor.FrameX / 18;
                supported = _settings.StructureRules.IsPlatform(floor.TileType) && frame is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26;
            }
            return supported;
        }
        private void ClearTrapTile(int x,int y)
        {
            ref TileSnapshot tile=ref Cell(x,y,true);
            tile.HasTile=false;tile.HalfBlock=false;tile.Slope=0;tile.Inactive=false;
        }
        private void KillTrapTile(int x,int y)
        {
            TileSnapshot current = Cell(x,y);
            TileSnapshot above = Cell(x,y-1);
            bool protectedSupport = current.HasTile && LateSolid(current.TileType) && above.HasTile && above.TileType != current.TileType && (TileID.Sets.PreventsTileRemovalIfOnTopOfIt[above.TileType] || above.TileType == 77 || _lateInput.BasicChest[above.TileType]);
            if (protectedSupport && TileID.Sets.IsATreeTrunk[above.TileType]) protectedSupport = !(above.FrameX == 66 && above.FrameY is >= 0 and <= 44 || above.FrameX == 88 && above.FrameY is >= 66 and <= 110 || above.FrameY >= 198);
            if (_settings.ColumnMode == TerrainColumnMode.VanillaReference && current.HasTile && current.TileType == TileID.DesertFossil && !_shatteringTrapFossils)
            {
                _shatteringTrapFossils = true;
                for (int col = x - 1; col <= x + 1; col++)
                    for (int row = y - 1; row <= y + 1; row++)
                    {
                        TileSnapshot fossil = Cell(col, row);
                        if (col == x && row == y || !fossil.HasTile || fossil.TileType != TileID.DesertFossil) continue;
                        TileSnapshot floor = Cell(col, row + 1);
                        bool solid = floor.HasTile && !floor.Inactive && !floor.HalfBlock && floor.Slope == 0 &&
                            LateSolid(floor.TileType) && !_settings.StructureRules.IsSolidTop(floor.TileType);
                        int chance = !solid || col == x && row == y - 1 && !protectedSupport ? 4 : 15;
                        if (_random.Next(chance) == 0) KillTrapTile(col, row);
                    }
                _shatteringTrapFossils = false;
            }
            if(current.HasTile && !protectedSupport)
            {
                // 每一颗碎屑均由建图 RNG 选择材质，专服也会消耗。
                if (current.TileType == 25 || current.TileType == 31 && current.FrameX < 36)
                    for (int particle = 0; particle < 10; particle++) _random.Next(2);
                ref TileSnapshot tile=ref Cell(x,y,true);tile.HasTile=tile.HalfBlock=tile.Inactive=false;
                if (_settings.StructureRules.BlocksWaterDrawing(tile.TileType)) SquareWallFrame(x,y);tile.TileType=0;tile.TileColor=0;tile.TileFrameNumber=0;tile.FrameX=tile.FrameY=-1;tile.FullbrightBlock=tile.InvisibleBlock=false;
                FrameTrapNeighbors(x,y);
            }
        }
        private void PlaceTrapObject(int x,int y,ushort type,int style)
        {
            ref TileSnapshot anchor = ref Cell(x, y);
            if (type is 130 or 138 or 664 && anchor.HasTile && LateSolid(type)) return;
            if (_lateInput.ResetFrame[type] && (!anchor.HasTile || !_settings.StructureRules.IsFrameImportant(anchor.TileType)))
            {
                Cell(x,y,true); anchor.HalfBlock = false; anchor.FrameX = anchor.FrameY = 0;
            }
            if(type is 138 or 664 or 654)
            {
                for (int col = x - 1; col <= x; col++)
                {
                    TileSnapshot floor = Cell(col, y + 1);
                    if (!LateSupport(col, y + 1) && !(type == 654 && floor.HasTile && !floor.Inactive && _settings.DecorationRules.Tables[floor.TileType])) return;
                }
                for(int col=x-1;col<=x;col++)
                    for(int row=y-1;row<=y;row++) if(Cell(col,row).HasTile) return;
                for(int col=x-1;col<=x;col++)for(int row=y-1;row<=y;row++)
                {ref TileSnapshot segment=ref Cell(col,row,true);segment.HasTile=true;segment.TileType=type;segment.FrameX=(short)((col-x+1)*18);segment.FrameY=(short)((row-y+1)*18);}
            }
            else
            {
                if(type==135 && (!LateSupport(x,y+1)||Cell(x,y).HasTile)) return;
                ref TileSnapshot tile=ref Cell(x,y,true);tile.HasTile=true;tile.TileType=type;tile.FrameX=0;tile.FrameY=(short)(18*style);
            }
            if(type==135)FrameTrapNeighbors(x,y);
            FrameTrapNeighbors(x,y);
        }
        private void GenerateRegionalTraps(double starMultiplier)
        {

                if (!_settings.NotTheBees || _settings.NoTraps || _settings.Remix)
                {

                    double num = (double)_settings.Width * 0.05;
                    if (_settings.NoTraps)
                    {
                        num = ((!_settings.Anniversary && !_settings.NotTheBees) ? (num * 100.0) : (num * 5.0));
                    }
                    else if (_settings.Good)
                    {
                        num *= 1.5;
                    }
                    num *= starMultiplier;
                    for (int i = 0; (double)i < num; i++)
                    {
                        for (int j = 0; j < 1150; j++)
                        {
                            if (_settings.NoTraps)
                            {
                                int num2 = _random.Next(50, _settings.Width - 50);
                                int num3 = _random.Next(50, _settings.Height - 50);
                                if (_settings.Remix)
                                {
                                    num3 = _random.Next(50, _settings.Height - 210);
                                }
                                if (((double)num3 > _region._worldSurface || Cell(num2, num3).WallType > 0) && PlaceRegionalTrap(num2, num3))
                                {
                                    break;
                                }
                            }
                            else
                            {
                                int num4 = _random.Next(200, _settings.Width - 200);
                                int num5 = _random.Next((int)_region._worldSurface, _settings.Height - 210);
                                while (OceanDepths(num4, num5))
                                {
                                    num4 = _random.Next(200, _settings.Width - 200);
                                    num5 = _random.Next((int)_region._worldSurface, _settings.Height - 210);
                                }
                                if (Cell(num4, num5).WallType == 0 && PlaceRegionalTrap(num4, num5))
                                {
                                    break;
                                }
                            }
                        }
                    }
                    if (_settings.NoTraps)
                    {
                        double barrels = (_settings.Remix ? _settings.Width / 3 : _settings.Width * 3) * starMultiplier;
                        for (int attempt = 0; attempt < barrels; attempt++)
                        {
                            int x = _random.Next(50, _settings.Width - 50);
                            int y = _settings.Remix ? _random.Next(_region._worldSurface, (_settings.Height - 350 + _region._rockLayer) / 2) : _random.Next(_region._rockLayer, _settings.Height - 200);
                            if (!Cell(x, y).HasTile)
                            {
                                do { y++; } while (y <= _settings.Height - 350 && !Cell(x, y).HasTile);
                                if (y > _settings.Height - 350) continue;
                            }
                            if (Cell(x, y - 1).LiquidKind != LiquidKind.Shimmer) PlaceTrapObject(x, y - 1, 654, 0);
                        }
                    }
                    num = (double)_settings.Width * 0.003;
                    if (_settings.NoTraps)
                    {
                        num *= 5.0;
                    }
                    else if (_settings.Good)
                    {
                        num *= 1.5;
                    }
                    for (int l = 0; (double)l < num; l++)
                    {
                        for (int m = 0; m < 20000; m++)
                        {
                            int num6 = _random.Next((int)((double)_settings.Width * 0.15), (int)((double)_settings.Width * 0.85));
                            int num7 = _random.Next((int)_region._worldSurface + 20, _settings.Height - 210);
                            if (Cell(num6, num7).WallType == 187 && PlaceSandTrap(num6, num7))
                            {
                                break;
                            }
                        }
                    }
                    if (_settings.NoTraps) _lateSolid[138] = true;
                }
        }
        private bool PlaceRegionalTrap(int x2, int y2, int type = -1)
        {


            int num = y2;
            if ((double)(x2-_trapShimmer.X)*(x2-_trapShimmer.X)+(double)(y2-_trapShimmer.Y)*(y2-_trapShimmer.Y) < 10000.0)
            {
                return false;
            }
            bool flag = false;
            bool flag2 = false;
            if (_settings.NoTraps)
            {
                _lateSolid[138] = false;
            }
            while (!LateSolidTile(x2, num))
            {
                num++;
                if (num > _settings.Height - 10)
                {
                    return false;
                }
                if (num >= _settings.Height - 300)
                {
                    flag2 = true;
                }
            }
            if (_settings.NoTraps)
            {
                _lateSolid[138] = true;
            }
            num--;
            if (!_settings.NoTraps && IsTileNearby(x2, num, 70, 20))
            {
                return false;
            }
            (int X,int Y) at = (x2,num);
            if (Cell(at.X, at.Y).WallType == 87)
            {
                return false;
            }
            at = (x2, num);
            if (Cell(at.X, at.Y).LiquidAmount > 0)
            {
                at = (x2, num);
                if (Cell(at.X, at.Y).LiquidKind == LiquidKind.Lava)
                {
                    flag = true;
                }
            }
            if (_settings.Remix)
            {
                if (type == -1 && _random.Next(20) == 0)
                {
                    type = 2;
                }
                else if (type == -1 && (double)num < _region._rockLayer - 30.0 && _random.Next(3) != 0)
                {
                    type = 3;
                }
                else if (type == -1)
                {
                    type = _random.Next(2);
                }
            }
            else if (type == -1 && _random.Next(20) == 0)
            {
                type = 2;
            }
            else if (type == -1 && num > _trapLava + 30 && _random.Next(6) != 0)
            {
                type = 3;
            }
            else if (type == -1)
            {
                type = _random.Next(2);
            }
            if (!(x2 >= 3 && x2 < _settings.Width-3 && num >= 3 && num < _settings.Height-3))
            {
                return false;
            }
            if (flag && type != 3)
            {
                return false;
            }
            if (flag2 && type != 3)
            {
                return false;
            }
            at = (x2, num);
            if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
            {
                at = (x2 - 1, num);
                if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                {
                    at = (x2 + 1, num);
                    if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                    {
                        at = (x2, num - 1);
                        if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                        {
                            at = (x2 - 1, num - 1);
                            if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                            {
                                at = (x2 + 1, num - 1);
                                if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                                {
                                    at = (x2, num - 2);
                                    if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                                    {
                                        at = (x2 - 1, num - 2);
                                        if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                                        {
                                            at = (x2 + 1, num - 2);
                                            if (!(Cell(at.X, at.Y).HasTile && !Cell(at.X, at.Y).Inactive))
                                            {
                                                at = (x2, num + 1);
                                                if (Cell(at.X, at.Y).TileType == 48)
                                                {
                                                    return false;
                                                }
                                                at = (x2, num + 1);
                                                if (Cell(at.X, at.Y).TileType == 232)
                                                {
                                                    return false;
                                                }
                                                if (type == 1)
                                                {
                                                    for (int i = x2 - 3; i <= x2 + 3; i++)
                                                    {
                                                        for (int j = num - 3; j <= num + 3; j++)
                                                        {
                                                            at = (i, j);
                                                            if (Cell(at.X, at.Y).TileType != 147)
                                                            {
                                                                at = (i, j);
                                                                if (Cell(at.X, at.Y).TileType != 161)
                                                                {
                                                                    continue;
                                                                }
                                                            }
                                                            type = 0;
                                                        }
                                                    }
                                                }
                                                if (_settings.NoTraps)
                                                {
                                                    _lateSolid[138] = false;
                                                }
                                                int num10;
                                                int num23;
                                                int num9;
                                                bool flag6;
                                                bool flag3;
                                                int num26;
                                                int num22;
                                                int num27;
                                                int num28;
                                                switch (type)
                                                {
                                                case 0:
                                                {
                                                    num22 = x2;
                                                    num10 = num;
                                                    num10 -= _random.Next(3);
                                                    while (!LateSolidTile(num22, num10))
                                                    {

                                                        at = (num22, num10);
                                                        if ((Cell(at.X, at.Y).TileType == _caveCrackedBrick))
                                                        {
                                                            break;
                                                        }
                                                        num22--;
                                                        if (num22 < 0)
                                                        {
                                                            return false;
                                                        }
                                                    }
                                                    num23 = num22;
                                                    num22 = x2;
                                                    while (!LateSolidTile(num22, num10))
                                                    {

                                                        at = (num22, num10);
                                                        if ((Cell(at.X, at.Y).TileType == _caveCrackedBrick))
                                                        {
                                                            break;
                                                        }
                                                        num22++;
                                                        if (num22 > _settings.Width)
                                                        {
                                                            return false;
                                                        }
                                                    }
                                                    num9 = num22;
                                                    int num24 = x2 - num23;
                                                    int num25 = num9 - x2;
                                                    flag6 = false;
                                                    flag3 = false;
                                                    if (num24 > 5 && num24 < 50)
                                                    {
                                                        flag6 = true;
                                                    }
                                                    if (num25 > 5 && num25 < 50)
                                                    {
                                                        flag3 = true;
                                                    }
                                                    if (flag6 && !LateSolidTile(num23, num10 + 1))
                                                    {
                                                        flag6 = false;
                                                    }
                                                    if (flag3 && !LateSolidTile(num9, num10 + 1))
                                                    {
                                                        flag3 = false;
                                                    }
                                                    if (flag6)
                                                    {
                                                        at = (num23, num10);
                                                        if (Cell(at.X, at.Y).TileType != 10)
                                                        {
                                                            at = (num23, num10);
                                                            if (Cell(at.X, at.Y).TileType != 48)
                                                            {
                                                                at = (num23, num10 + 1);
                                                                if (Cell(at.X, at.Y).TileType != 10)
                                                                {
                                                                    at = (num23, num10 + 1);
                                                                    if (Cell(at.X, at.Y).TileType != 48)
                                                                    {
                                                                        goto IL_04cc;
                                                                    }
                                                                }
                                                            }
                                                        }
                                                        flag6 = false;
                                                    }
                                                    goto IL_04cc;
                                                }
                                                case 1:
                                                {
                                                    if (_settings.NoTraps)
                                                    {
                                                        _lateSolid[138] = true;
                                                    }
                                                    int num11 = x2;
                                                    int num12 = num - 8;
                                                    num11 += _random.Next(-1, 2);
                                                    if (_settings.NoTraps)
                                                    {
                                                        if (IsTileNearby(num11, num12, 138, 6))
                                                        {
                                                            return false;
                                                        }
                                                        if (IsTileNearby(num11, num12, 664, 6))
                                                        {
                                                            return false;
                                                        }
                                                    }
                                                    else
                                                    {
                                                        if (IsTileNearby(num11, num12, 138, 10))
                                                        {
                                                            return false;
                                                        }
                                                        if (IsTileNearby(num11, num12, 664, 10))
                                                        {
                                                            return false;
                                                        }
                                                        if (IsTileNearby(num11, num12, 665, 10))
                                                        {
                                                            return false;
                                                        }
                                                    }
                                                    bool flag4 = true;
                                                    while (flag4)
                                                    {
                                                        bool flag5 = true;
                                                        int num13 = 0;
                                                        for (int num14 = num11 - 2; num14 <= num11 + 3; num14++)
                                                        {
                                                            for (int num15 = num12; num15 <= num12 + 3; num15++)
                                                            {
                                                                if (!LateSolidTile(num14, num15))
                                                                {
                                                                    flag5 = false;
                                                                }
                                                                at = (num14, num15);
                                                                if (!Cell(at.X, at.Y).HasTile)
                                                                {
                                                                    continue;
                                                                }
                                                                at = (num14, num15);
                                                                if (Cell(at.X, at.Y).TileType == 226)
                                                                {
                                                                    TrapDiagnostics[type, 0]++;
                                                                    return false;
                                                                }
                                                                at = (num14, num15);
                                                                if (Cell(at.X, at.Y).TileType != 0)
                                                                {
                                                                    at = (num14, num15);
                                                                    if (Cell(at.X, at.Y).TileType != 1)
                                                                    {
                                                                        at = (num14, num15);
                                                                        if (Cell(at.X, at.Y).TileType != 59)
                                                                        {
                                                                            continue;
                                                                        }
                                                                    }
                                                                }
                                                                num13++;
                                                            }
                                                        }
                                                        num12--;
                                                        if ((double)num12 < _region._worldSurface)
                                                        {
                                                            TrapDiagnostics[type, 0]++;
                                                            return false;
                                                        }
                                                        if (flag5 && num13 > 2)
                                                        {
                                                            flag4 = false;
                                                        }
                                                    }
                                                    if (num - num12 <= 5 || num - num12 >= 40)
                                                    {
                                                        TrapDiagnostics[type, 0]++;
                                                        return false;
                                                    }
                                                    for (int num16 = num11; num16 <= num11 + 1; num16++)
                                                    {
                                                        for (int num17 = num12; num17 <= num; num17++)
                                                        {
                                                            KillTrapTile(num16, num17);
                                                        }
                                                    }
                                                    for (int num18 = num11 - 2; num18 <= num11 + 3; num18++)
                                                    {
                                                        for (int num19 = num12 - 2; num19 <= num12 + 3; num19++)
                                                        {
                                                            if (LateSolidTile(num18, num19))
                                                            {
                                                                at = (num18, num19);
                                                                Cell(at.X, at.Y, true).TileType = 1;
                                                            }
                                                        }
                                                    }
                                                    if (IsTileNearby(num11, num12, 21, 4) || IsTileNearby(num11, num12, 467, 4))
                                                    {
                                                        TrapDiagnostics[type, 0]++;
                                                        return false;
                                                    }
                                                    PlaceTrapObject(x2,num,135,7);
                                                    PlaceTrapObject(num11,num12 + 2,130,0);
                                                    PlaceTrapObject(num11 + 1,num12 + 2,130,0);
                                                    if ((_settings.Anniversary || _settings.NoTraps) && _random.Next(3) == 0)
                                                    {
                                                        PlaceTrapObject(num11 + 1,num12 + 1,664,0);
                                                    }
                                                    else
                                                    {
                                                        PlaceTrapObject(num11 + 1,num12 + 1,138,0);
                                                    }
                                                    num12 += 2;
                                                    at = (num11, num12);
                                                    Cell(at.X, at.Y,true).WireRed = true;
                                                    at = (num11 + 1, num12);
                                                    Cell(at.X, at.Y,true).WireRed = true;
                                                    num12++;
                                                    PlaceTrapObject(num11,num12,130,0);
                                                    PlaceTrapObject(num11 + 1,num12,130,0);
                                                    at = (num11, num12);
                                                    Cell(at.X, at.Y,true).WireRed = true;
                                                    at = (num11 + 1, num12);
                                                    Cell(at.X, at.Y,true).WireRed = true;
                                                    PlaceTrapObject(num11,num12 + 1,130,0);
                                                    PlaceTrapObject(num11 + 1,num12 + 1,130,0);
                                                    at = (num11, num12 + 1);
                                                    Cell(at.X, at.Y,true).WireRed = true;
                                                    at = (num11 + 1, num12 + 1);
                                                    Cell(at.X, at.Y,true).WireRed = true;
                                                    int num20 = x2;
                                                    int num21 = num;
                                                    while (num20 != num11 || num21 != num12)
                                                    {
                                                        at = (num20, num21);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                        if (num20 > num11)
                                                        {
                                                            num20--;
                                                        }
                                                        if (num20 < num11)
                                                        {
                                                            num20++;
                                                        }
                                                        at = (num20, num21);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                        if (num21 > num12)
                                                        {
                                                            num21--;
                                                        }
                                                        if (num21 < num12)
                                                        {
                                                            num21++;
                                                        }
                                                        at = (num20, num21);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                    }
                                                    TrapDiagnostics[type, 1]++;
                                                    return true;
                                                }
                                                case 2:
                                                {
                                                    int num3 = _random.Next(4, 7);
                                                    int num4 = x2;
                                                    num4 += _random.Next(-1, 2);
                                                    int num5 = num;
                                                    for (int m = 0; m < num3; m++)
                                                    {
                                                        num5++;
                                                        if (!LateSolidTile(num4, num5))
                                                        {
                                                            TrapDiagnostics[type, 0]++;
                                                            return false;
                                                        }
                                                    }
                                                    for (int n = num4 - 2; n <= num4 + 2; n++)
                                                    {
                                                        for (int num6 = num5 - 2; num6 <= num5 + 2; num6++)
                                                        {
                                                            if (!LateSolidTile(n, num6))
                                                            {
                                                                return false;
                                                            }
                                                        }
                                                    }
                                                    KillTrapTile(num4, num5);
                                                    at = (num4, num5);
                                                    Cell(at.X, at.Y, true).HasTile = true;
                                                    at = (num4, num5);
                                                    Cell(at.X, at.Y, true).TileType = 141;
                                                    at = (num4, num5);
                                                    Cell(at.X, at.Y, true).FrameX = 0;
                                                    at = (num4, num5);
                                                    Cell(at.X, at.Y, true).FrameY = (short)(18 * _random.Next(2));
                                                    PlaceTrapObject(x2,num,135,_random.Next(2, 4));
                                                    int num7 = x2;
                                                    int num8 = num;
                                                    while (num7 != num4 || num8 != num5)
                                                    {
                                                        at = (num7, num8);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                        if (num7 > num4)
                                                        {
                                                            num7--;
                                                        }
                                                        if (num7 < num4)
                                                        {
                                                            num7++;
                                                        }
                                                        at = (num7, num8);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                        if (num8 > num5)
                                                        {
                                                            num8--;
                                                        }
                                                        if (num8 < num5)
                                                        {
                                                            num8++;
                                                        }
                                                        at = (num7, num8);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                    }
                                                    TrapDiagnostics[type, 1]++;
                                                    break;
                                                }
                                                case 3:
                                                    {
                                                        at = (x2 + 1, num);
                                                        if (Cell(at.X, at.Y).HasTile)
                                                        {
                                                            return false;
                                                        }
                                                        at = (x2, num);
                                                        if (Cell(at.X, at.Y).LiquidAmount > 0)
                                                        {
                                                            at = (x2, num);
                                                            if (Cell(at.X, at.Y).LiquidKind != LiquidKind.Lava)
                                                            {
                                                                return false;
                                                            }
                                                        }
                                                        if (_settings.NoTraps && (_settings.Anniversary || _settings.NotTheBees))
                                                        {
                                                            if (_random.Next(3) != 0)
                                                            {
                                                                return false;
                                                            }
                                                            if (IsTileNearby(x2, num, 443, 30))
                                                            {
                                                                return false;
                                                            }
                                                        }
                                                        for (int k = x2; k <= x2 + 1; k++)
                                                        {
                                                            int j2 = num + 1;
                                                            if (!LateSolidTile(k, j2))
                                                            {
                                                                return false;
                                                            }
                                                        }
                                                        int num2 = _random.Next(2);
                                                        for (int l = 0; l < 2; l++)
                                                        {
                                                            at = (x2 + l, num);
                                                            Cell(at.X, at.Y, true).HasTile = true;
                                                            at = (x2 + l, num);
                                                            Cell(at.X, at.Y, true).TileType = 443;
                                                            at = (x2 + l, num);
                                                            Cell(at.X, at.Y, true).FrameX = (short)(18 * l + 36 * num2);
                                                            at = (x2 + l, num);
                                                            Cell(at.X, at.Y, true).FrameY = 0;
                                                        }
                                                        return true;
                                                    }
                                                    IL_04cc:
                                                    if (flag3)
                                                    {
                                                        at = (num9, num10);
                                                        if (Cell(at.X, at.Y).TileType != 10)
                                                        {
                                                            at = (num9, num10);
                                                            if (Cell(at.X, at.Y).TileType != 48)
                                                            {
                                                                at = (num9, num10 + 1);
                                                                if (Cell(at.X, at.Y).TileType != 10)
                                                                {
                                                                    at = (num9, num10 + 1);
                                                                    if (Cell(at.X, at.Y).TileType != 48)
                                                                    {
                                                                        goto IL_0543;
                                                                    }
                                                                }
                                                            }
                                                        }
                                                        flag3 = false;
                                                    }
                                                    goto IL_0543;
                                                    IL_0543:
                                                    num26 = 0;
                                                    if (flag6 && flag3)
                                                    {
                                                        num26 = 1;
                                                        num22 = num23;
                                                        if (_random.Next(2) == 0)
                                                        {
                                                            num22 = num9;
                                                            num26 = -1;
                                                        }
                                                    }
                                                    else if (flag3)
                                                    {
                                                        num22 = num9;
                                                        num26 = -1;
                                                    }
                                                    else
                                                    {
                                                        if (!flag6)
                                                        {
                                                            TrapDiagnostics[type, 0]++;
                                                            return false;
                                                        }
                                                        num22 = num23;
                                                        num26 = 1;
                                                    }
                                                    at = (num22, num10);
                                                    if (Cell(at.X, at.Y).TileType == 190)
                                                    {
                                                        TrapDiagnostics[type, 0]++;
                                                        return false;
                                                    }
                                                    at = (x2, num);
                                                    if (Cell(at.X, at.Y).WallType > 0)
                                                    {
                                                        PlaceTrapObject(x2,num,135,2);
                                                    }
                                                    else
                                                    {
                                                        PlaceTrapObject(x2,num,135,_random.Next(2, 4));
                                                    }
                                                    KillTrapTile(num22, num10);
                                                    PlaceTrapObject(num22,num10,137,0);
                                                    if (num26 == 1)
                                                    {
                                                        at = (num22, num10);
                                                        Cell(at.X, at.Y, true).FrameX += 18;
                                                    }
                                                    num27 = x2;
                                                    num28 = num;
                                                    while (num27 != num22 || num28 != num10)
                                                    {
                                                        at = (num27, num28);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                        if (num27 > num22)
                                                        {
                                                            num27--;
                                                        }
                                                        if (num27 < num22)
                                                        {
                                                            num27++;
                                                        }
                                                        at = (num27, num28);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                        if (num28 > num10)
                                                        {
                                                            num28--;
                                                        }
                                                        if (num28 < num10)
                                                        {
                                                            num28++;
                                                        }
                                                        at = (num27, num28);
                                                        Cell(at.X, at.Y,true).WireRed = true;
                                                    }
                                                    TrapDiagnostics[type, 1]++;
                                                    return true;
                                                }
                                                if (_settings.NoTraps)
                                                {
                                                    _lateSolid[138] = true;
                                                }
                                                return false;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return false;
        }
        private bool PlaceSandTrap(int i, int j)
        {
            int num = 6;
            int num2 = 4;
            int num3 = 25;
            int k;
            for (k = j; !Cell(i, k).HasTile && k < (_settings.Height - 200); k++)
            {
            }
            if (!LateSolid(Cell(i, k).TileType) || Cell(i, k).HalfBlock || Cell(i, k).Slope is 1 or 2)
            {
                return false;
            }
            if ((Cell(i, k).TileType != 53 && Cell(i, k).TileType != 397 && Cell(i, k).TileType != 396) || (Cell(i, k).WallType != 216 && Cell(i, k).WallType != 187))
            {
                return false;
            }
            k--;
            int num4 = -1;
            int num5 = _random.Next(6, 12);
            int num6 = _random.Next(6, 14);
            for (int l = i - num3; l <= i + num3; l++)
            {
                for (int m = k - num3; m < k + num3; m++)
                {
                    if (Cell(l, m).WireRed)
                    {
                        return false;
                    }
                    if (_lateInput.BasicChest[Cell(l, m).TileType])
                    {
                        return false;
                    }
                    if (_lateInput.Paintings[Cell(l, m).TileType])
                    {
                        return false;
                    }
                    if (Cell(l, m).TileType == 10)
                    {
                        return false;
                    }
                    if (Cell(l, m).TileType == 19)
                    {
                        return false;
                    }
                    if (Cell(l, m).TileType == 15)
                    {
                        return false;
                    }
                    if (Cell(l, m).TileType == 219)
                    {
                        return false;
                    }
                }
            }
            for (int n = i - 2; n <= i + 2; n++)
            {
                for (int num7 = k + 1; num7 <= k + 3; num7++)
                {
                    if (!Cell(n, num7).HasTile || !LateSolid(Cell(n, num7).TileType))
                    {
                        return false;
                    }
                }
            }
            if (Cell(i, k + 1).TileType == 162)
            {
                return false;
            }
            for (int num8 = k; num8 > k - 30; num8--)
            {
                if (Cell(i, num8).HasTile)
                {
                    if (Cell(i, num8).TileType == 396)
                    {
                        num4 = num8;
                        break;
                    }
                    return false;
                }
            }
            if (num4 <= -1)
            {
                return false;
            }
            if (k - num4 < num6 + num2)
            {
                return false;
            }
            int num9 = 0;
            int y = (k + num4) / 2;
            for (int num10 = i - num5; num10 <= i + num5; num10++)
            {
                if (Cell(num10, y).HasTile && LateSolid(Cell(num10, y).TileType))
                {
                    return false;
                }
                for (int num11 = num4 - num6; num11 <= num4; num11++)
                {
                    if (Cell(num10, num11).HasTile)
                    {
                        if (_settings.StructureRules.IsOre(Cell(num10, num11).TileType) || Cell(num10, num11).TileType == 404)
                        {
                            return false;
                        }
                        if (LateSolid(Cell(num10, num11).TileType))
                        {
                            num9++;
                        }
                    }
                }
            }
            double num12 = (double)((num5 * 2 + 1) * (num6 + 1)) * 0.75;
            if ((double)num9 < num12)
            {
                return false;
            }
            for (int num13 = i - num5 - 1; num13 <= i + num5 + 1; num13++)
            {
                for (int num14 = num4 - num6; num14 <= num4; num14++)
                {
                    bool flag = false;
                    if (Cell(num13, num14).HasTile && LateSolid(Cell(num13, num14).TileType))
                    {
                        flag = true;
                    }
                    if (num14 == num4)
                    {
                        Cell(num13, num14, true).Slope = 0;
                        Cell(num13, num14, true).HalfBlock = false;
                        if (!flag)
                        {
                            Cell(num13, num14, true).HasTile = true;
                            Cell(num13, num14, true).TileType = 396;
                        }
                    }
                    else if (num14 == num4 - num6)
                    {
                        ClearTrapTile(num13, num14);
                        Cell(num13, num14, true).HasTile = true;
                        if (flag && Cell(num13, num14 - 1).HasTile && LateSolid(Cell(num13, num14 - 1).TileType))
                        {
                            Cell(num13, num14, true).TileType = 397;
                        }
                        else
                        {
                            Cell(num13, num14, true).TileType = 396;
                        }
                    }
                    else if (num13 == i - num5 - 1 || num13 == i + num5 + 1)
                    {
                        if (!flag)
                        {
                            ClearTrapTile(num13, num14);
                            Cell(num13, num14, true).HasTile = true;
                            Cell(num13, num14, true).TileType = 396;
                        }
                        else
                        {
                            Cell(num13, num14, true).Slope = 0;
                            Cell(num13, num14, true).HalfBlock = false;
                        }
                    }
                    else
                    {
                        ClearTrapTile(num13, num14);
                        Cell(num13, num14, true).HasTile = true;
                        Cell(num13, num14, true).TileType = 53;
                    }
                }
            }
            for (int num15 = (int)((double)num4 - (double)num6 * 0.666); (double)num15 <= (double)num4 - (double)num6 * 0.333; num15++)
            {
                if ((double)num15 < (double)num4 - (double)num6 * 0.4)
                {
                    if (Cell(i - num5 - 2, num15).Slope is 3 or 4)
                    {
                        Cell(i - num5 - 2, num15, true).Slope = 0;
                    }
                }
                else if ((double)num15 > (double)num4 - (double)num6 * 0.6)
                {
                    if (Cell(i - num5 - 2, num15).Slope is 1 or 2)
                    {
                        Cell(i - num5 - 2, num15, true).Slope = 0;
                    }
                    Cell(i - num5 - 2, num15, true).HalfBlock = false;
                }
                else
                {
                    Cell(i - num5 - 2, num15, true).HalfBlock = false;
                    Cell(i - num5 - 2, num15, true).Slope = 0;
                }
                if (!Cell(i - num5 - 2, num15).HasTile || !LateSolid(Cell(i - num5 - 2, num15).TileType))
                {
                    Cell(i - num5 - 2, num15, true).HasTile = true;
                    Cell(i - num5 - 2, num15, true).TileType = 396;
                }
                if (!Cell(i + num5 + 2, num15).HasTile || !LateSolid(Cell(i + num5 + 2, num15).TileType))
                {
                    Cell(i + num5 + 2, num15, true).HasTile = true;
                    Cell(i + num5 + 2, num15, true).TileType = 396;
                }
            }
            for (int num16 = num4 - num6; num16 <= num4; num16++)
            {
                Cell(i - num5 - 2, num16, true).Slope = 0;
                Cell(i - num5 - 2, num16, true).HalfBlock = false;
                Cell(i - num5 - 1, num16, true).Slope = 0;
                Cell(i - num5 - 1, num16, true).HalfBlock = false;
                Cell(i - num5 + 1, num16, true).Slope = 0;
                Cell(i - num5 + 1, num16, true).HalfBlock = false;
                Cell(i - num5 + 2, num16, true).Slope = 0;
                Cell(i - num5 + 2, num16, true).HalfBlock = false;
            }
            for (int num17 = i - num5 - 1; num17 < i + num5 + 1; num17++)
            {
                int y2 = k - num6 - 1;
                if (Cell(num17, y2).Slope is 3 or 4)
                {
                    Cell(num17, y2, true).Slope = 0;
                }
                Cell(num17, y2, true).HalfBlock = false;
            }
            KillTrapTile(i - 2, k);
            KillTrapTile(i - 1, k);
            KillTrapTile(i + 1, k);
            KillTrapTile(i + 2, k);
            PlaceTrapObject(i,k,135,7);
            for (int num18 = i - num5; num18 <= i + num5; num18++)
            {
                int num19 = k;
                if ((double)num18 < (double)i - (double)num5 * 0.8 || (double)num18 > (double)i + (double)num5 * 0.8)
                {
                    num19 = k - 3;
                }
                else if ((double)num18 < (double)i - (double)num5 * 0.6 || (double)num18 > (double)i + (double)num5 * 0.6)
                {
                    num19 = k - 2;
                }
                else if ((double)num18 < (double)i - (double)num5 * 0.4 || (double)num18 > (double)i + (double)num5 * 0.4)
                {
                    num19 = k - 1;
                }
                for (int num20 = num4; num20 <= k; num20++)
                {
                    if (num18 == i && num20 <= k)
                    {
                        Cell(i, num20,true).WireRed = true;
                    }
                    if (Cell(num18, num20).HasTile && LateSolid(Cell(num18, num20).TileType))
                    {
                        if (num20 < num4 + num - 4)
                        {
                            Cell(num18, num20,true).Actuator = true;
                            Cell(num18, num20,true).WireRed = true;
                        }
                        else if (num20 < num19)
                        {
                            KillTrapTile(num18, num20);
                        }
                    }
                }
            }
            return true;
        }
    }
}
