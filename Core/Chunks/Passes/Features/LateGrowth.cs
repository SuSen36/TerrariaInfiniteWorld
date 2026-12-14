using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

internal interface ILateGrowthContext : IRegionalPassContext
{
    bool DestroyingPile { get; set; }
    ReadOnlySpan<bool> GrowthSolidity { get; }
    bool GrowTree(int i, int y);
    void FramePlantPlacementWithPots(int x, int y);
    void FrameHellNeighbor(int x, int y, int depth, bool reset = false, bool underworld = false);
    void KillDecorationTile(int x, int y);
    void PlaceTight(int x, int y, bool spiders = false);
    void FrameDecorationTile(int x, int y, bool reset = false);
    void PrepareCoastalFraming();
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
    internal static void CopyAshTreeColor(ref TileSnapshot target, TileSnapshot source)
    {
        target.TileColor = source.TileColor;
        target.FullbrightBlock = source.FullbrightBlock;
        target.InvisibleBlock = source.InvisibleBlock;
    }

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

    internal static void FrameSmallPile(ILateGrowthContext input, (int X, int Y) at)
    {
        (int x, int y) = at;
        TileSnapshot part = input.Cell(x, y);
        bool wide = part.FrameY == 18;
        int left = wide ? x - part.FrameX / 18 % 2 : x;
        int right = wide ? left + 1 : left;
        if (!wide || !input.DestroyingPile)
        {
            TileSnapshot first = input.Cell(left, y), last = input.Cell(right, y);
            bool valid = !wide || first.TileType == 185 && last.TileType == 185 && last.FrameX == first.FrameX + 18;
            if (wide && first.FrameX is >= 1368 and <= 1458 && input.Cell(left, y + 1).TileType is not (2 or 477 or 492) && input.Cell(right, y + 1).TileType is not (2 or 477 or 492))
            {
                input.Cell(left, y, true).FrameX -= 1368;
                input.Cell(right, y, true).FrameX -= 1368;
            }
            int style = wide ? input.Cell(left, y).FrameX / 36 + (input.Cell(left, y).FrameY / 18 - 1) * 52 : first.FrameX / 18;
            bool snow = wide ? style is >= 25 and <= 30 : style is >= 36 and <= 47;
            bool sand = wide ? style is (>= 41 and <= 46) or (>= 62 and <= 64) : style is (>= 54 and <= 59) or (>= 73 and <= 76);
            for (int col = left; col <= right; col++)
            {
                TileSnapshot floor = input.Cell(col, y + 1);
                ushort type = floor.TileType;
                valid &= floor.HasTile && !floor.Inactive && !floor.HalfBlock && (input.GrowthSolidity[type] || input.Region.Settings.StructureRules.IsSolidTop(type)) &&
                    (floor.Slope is not (1 or 2) || TileID.Sets.Platforms[type] && floor.FrameX / 18 is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
                if (snow) valid &= TileID.Sets.Snow[type] || TileID.Sets.Conversion.Ice[type] || type is 162 or 224;
                if (sand) valid &= TileID.Sets.Conversion.Sand[type] || TileID.Sets.Conversion.HardenedSand[type] || TileID.Sets.Conversion.Sandstone[type];
            }
            if (!valid && wide)
            {
                input.DestroyingPile = true;
                for (int col = left; col <= right; col++)
                    if (input.Cell(col, y).TileType == 185) input.KillDecorationTile(col, y);
                input.DestroyingPile = false;
                input.FrameDecorationSquare(left, y);
                input.FrameDecorationSquare(right, y);
            }
            else if (!valid) input.KillDecorationTile(x, y);
        }
    }
}
