using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

internal interface ILateGrowthContext : IRegionalPassContext
{
    void FrameGenerationWall(int x, int y);
    void PlacePumpkin(int x, int superY);
    void GrowPumpkin(int i, int j, int type);
    void PlaceGroundPlant((int X, int Y) anchor, ushort num);
    bool DecorationSolid(int x, int y);
    void SpreadGrass(int i, int j, int dirt, int grass, bool repeat = true);
    bool PreparePlantPlacement((int X, int Y) anchor, ushort type);
    bool DecorationMaterialSolid(ushort type);
    void FrameDecorationSquare(int x, int y, bool resetFrame = true);
}

internal static class LateGrowth
{
    internal static void PlaceLateGrowth(this ILateGrowthContext input, (int X, int Y) at, ushort type, int style)
    {
        (int x, int y) = at;
        if (!input.PreparePlantPlacement(at, type)) return;
        int checks = type == 184 ? 2 : 1;
        for (int check = 0; check < checks; check++)
        {
            if (!Supports(x - 1, y, true, check) && !Supports(x + 1, y, true, check) && !Supports(x, y - 1, false, check) && !Supports(x, y + 1, false, check)) continue;
            ref TileSnapshot tile = ref input.Cell(x, y, true);
            tile.HasTile = true;
            tile.TileType = type;
            tile.FrameX = (short)(style * 18);
            tile.FrameY = (short)(input.Random.Next(3) * 18);
            input.FrameDecorationSquare(x, y);
        }
        if (input.Cell(x, y).HasTile) input.FrameDecorationSquare(x, y);

        bool Supports(int col, int row, bool side, int check)
        {
            ref readonly TileSnapshot support = ref input.Cell(col, row);
            bool material = type == 178 ? !side || !input.Region.Settings.DecorationRules.IsClosedDoor(support.TileType) : check == 0 ? input.Region.Settings.DecorationRules.Moss[support.TileType] : TileID.Sets.tileMossBrick[support.TileType];
            return support.HasTile && !support.Inactive && !support.HalfBlock && support.Slope == 0 && input.DecorationMaterialSolid(support.TileType) && material;
        }
    }
}
