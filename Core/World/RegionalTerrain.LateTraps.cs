using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal readonly int[,] TrapDiagnostics = new int[4, 2];
        internal Point _trapShimmer;
        internal int _trapLava;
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
        internal void ClearTrapTile(int x,int y)
        {
            ref TileSnapshot tile=ref Cell(x,y,true);
            tile.HasTile=false;tile.HalfBlock=false;tile.Slope=0;tile.Inactive=false;
        }
        internal void KillTrapTile(int x,int y)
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
        internal void PlaceTrapObject(int x,int y,ushort type,int style)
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
    }
}
