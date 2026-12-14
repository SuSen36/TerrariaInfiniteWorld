using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        public void FrameLateWall(int x, int y)
        {
            TileSnapshot tile = Cell(x,y);
            if (tile.WallType != 0)
            {
                int mask = (Cell(x,y-1).WallType != 0 ? 1 : 0) | (Cell(x-1,y).WallType != 0 ? 2 : 0) |
                    (Cell(x+1,y).WallType != 0 ? 4 : 0) | (Cell(x,y+1).WallType != 0 ? 8 : 0);
                ushort bits = JungleField.DesertWallFrame(mask,x,y,tile.WallFrameBits & 3);
                if (tile.WallFrameBits != bits) Cell(x,y,true).WallFrameBits = bits;
            }
        }

        internal bool[] _lateSolid = Array.Empty<bool>();
        private void FrameLatePlacement(int x, int y, ushort placing)
        {
            if (FramingPiles) { FramePileSquare(x, y); return; }
            if (placing != 77) { FrameStructureNeighbors(x,y); return; }
            for (int col=x-1;col<=x+1;col++)
                for(int row=y-1;row<=y+1;row++)
                {
                    TileSnapshot tile=Cell(col,row);
                    if(tile.LiquidAmount>0 && !tile.CheckingLiquid && (!tile.HasTile || tile.Inactive || !LateSolid(tile.TileType) || tile.TileType==546 || _settings.StructureRules.IsPlatform(tile.TileType)) && LiquidCount<ActiveLiquidLimit+BufferedLiquidLimit) QueueFrameLiquid(col,row);
                    FrameHellNeighbor(col,row,0,col==x && row==y,underworld:true);
                }
        }
        internal bool LateSupport(int x,int y)
        {
            TileSnapshot tile=Cell(x,y);
            bool supportedSlope = tile.Slope == 0 || FramingPiles && _settings.StructureRules.IsPlatform(tile.TileType) && tile.Slope is 1 or 2;
            return tile.HasTile && !tile.Inactive && supportedSlope && !tile.HalfBlock && LateSolid(tile.TileType);
        }
        internal bool LateSolid(ushort type) => _lateSolid[type];
        public void PlaceLateObject(int x, int y, ushort type, int style = 0)
        {
            if (type is 10 or 15 or 91) { PlaceStructureObject(x, y, type, style); return; }
            if (x < 5 || x > _settings.Width - 5 || y < 5 || y > _settings.Height - 5 || !FramingPiles && (x == _settings.Width - 5 || y == _settings.Height - 5)) return;
            ref TileSnapshot anchor = ref Cell(x,y);
            if (_lateInput.ResetFrame[type] && (!anchor.HasTile || !_settings.StructureRules.IsFrameImportant(anchor.TileType)))
            {
                Cell(x,y,true); anchor.FrameX = anchor.FrameY = 0; anchor.HalfBlock = false;
            }
            if (anchor.HasTile && LateSolid(type)) return;
            int width = 3;
            int height = 2;
            int left = x-1, top = y-height+1;
            bool fits = true;
            for (int col=left;col<left+width;col++)
            {
                fits &= LateSupport(col, y + 1);
                for (int row=top;row<=y;row++) fits &= !Cell(col,row).HasTile;
            }
            if (fits)
                for (int col=left;col<left+width;col++)
                    for (int row=top;row<=y;row++)
                    {
                        ref TileSnapshot tile=ref Cell(col,row,true);
                        tile.HasTile=true; tile.TileType=type; tile.FrameX=(short)(style*54+(col-left)*18); tile.FrameY=(short)((row-top)*18);
                    }
            if(type!=488) FrameLatePlacement(x,y,type);
            if (anchor.HasTile)
            {
                if (_settings.StructureRules.BlocksWaterDrawing(anchor.TileType)) SquareWallFrame(x,y);
                FrameLatePlacement(x,y,type);
            }
        }
    }
}
