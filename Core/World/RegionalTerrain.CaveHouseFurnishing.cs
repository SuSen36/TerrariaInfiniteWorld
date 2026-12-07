using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private static readonly int[] SmallHousePictures = [26, 28, 20, 21, 22, 24, 25, 33, 34, 35, 76, 77, 78, 79, 82];
        private static readonly int[] TallHousePictures = [0, 3, 5, 6, 14, 15, 19, 20, 21];
        private static readonly int[] WideHousePictures = [1, 30, 31, 32, 33, 34, 35, 36];
        private int _houseSharpeners, _houseExtractinators;
        internal int HouseBastStatues;

        private void FurnishCaveHouse(List<Rectangle> rooms, CaveHouseMaterial material, HouseStyle style, CaveHouseInput input)
        {
            bool desert = material == CaveHouseMaterial.Desert;
            if (desert && HouseBastStatues < input.BastLimit && PlaceTool(506, true)) HouseBastStatues++;
            Point[] choices = [new(desert ? 469 : 14, style.Table), new(16, 0), new(18, style.Bench), new(86, 0), new(87, style.Piano), new(94, 0), new(101, style.Bookcase)];
            foreach (Rectangle room in rooms)
            {
                int divisions = room.Width / 8, spacing = room.Width / (divisions + 1), phase = _random.Next(2);
                for (int i = 0; i < divisions; i++)
                {
                    int x = room.Left + (i + 1) * spacing;
                    if (i + phase == 0)
                    {
                        int group = _random.Next(4);
                        if (!desert && group == 3 && _random.Next(2) != 0) group = _random.Next(3);
                        int picture, variation;
                        if (group < 2) { picture = 240; variation = desert ? 63 + _random.Next(6) : SmallHousePictures[_random.Next(15)]; }
                        else if (group == 2)
                        {
                            picture = 245;
                            if (desert) variation = 7 + _random.Next(2);
                            else
                            {
                                int index = _random.Next(9);
                                if (index == 0 && _random.Next(3) != 0) index = _random.Next(9);
                                variation = TallHousePictures[index] + (index == 5 ? _random.Next(4) : 0);
                            }
                        }
                        else { picture = desert ? 242 : 246; variation = desert ? 37 + _random.Next(6) : WideHousePictures[_random.Next(8)]; }
                        PlaceHellDecor((x, room.Y + Math.Min(room.Height / 2, room.Height - 5)), (picture, variation, 0), true);
                    }
                    else if (i + phase == 1)
                    {
                        PlaceHellDecor((x, room.Y + 1), (34, _random.Next(6), 0), true);
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = 1; dy <= 3; dy++) Cell(x + dx, room.Y + dy, true).FrameX += 54;
                    }
                }
                for (int i = 0; i < divisions + 3; i++)
                {
                    int x = room.X + 1 + _random.Next(room.Width - 3), y = room.Bottom - 2;
                    switch (_random.Next(4))
                    {
                        case 0: PlaceStructurePile(x, y, _random.Next(31, 34), 1, 185); break;
                        case 1: PlaceHellDecor((x, y), (186, _random.Next(22, 26), 0), true); break;
                        case 2:
                            int index = _random.Next(2, input.Statues.Count);
                            PlaceRegionalStatue(new(x, y), input.Statues[index]);
                            if (input.Trapped.Contains(index)) PlaceStatuePlate(x, y);
                            break;
                        case 3:
                            Point item = choices[_random.Next(choices.Length)];
                            PlaceHellDecor((x, y), (item.X, item.Y, 0), true);
                            break;
                    }
                }
            }
            foreach (Rectangle room in rooms) AgeCaveHouseRoom(room, material, style);
            _random.NextDouble();
            bool placed = false;
            foreach (bool above in new[] { false, true })
            {
                foreach (Rectangle room in rooms)
                {
                    int y = above ? room.Top - 1 : room.Bottom - 1;
                    for (int i = 0; i < 10 && !placed; i++) placed = Chest(room.X + _random.Next(2, room.Width - 2), y);
                    for (int x = room.Left + 2; x <= room.Right - 2 && !placed; x++) placed = Chest(x, y);
                    if (placed) break;
                }
                if (placed) break;
            }
            for (int i = 0; i < 1000 && !placed; i++) placed = Chest(_random.Next(rooms[0].X - 30, rooms[0].X + 30), _random.Next(rooms[0].Y - 30, rooms[0].Y + 30));
            if (material == CaveHouseMaterial.Jungle && _houseSharpeners < _random.Next(2, 5) && PlaceTool(377, false)) _houseSharpeners++;
            if (desert && _houseExtractinators < _random.Next(2, 5) && PlaceTool(219, false)) _houseExtractinators++;

            bool Chest(int x, int y) => PlaceStructureChest(x, y, 0, y > _region._worldSurface ? style.Chest : 0, (ushort)(desert && y > _region._worldSurface ? 467 : 21));
            bool PlaceTool(int type, bool tryAbove)
            {
                bool placedTool = false;
                for (int band = 0; band <= (tryAbove ? 1 : 0) && !placedTool; band++)
                    foreach (Rectangle room in rooms)
                    {
                        int y = band == 1 ? room.Top - 1 : room.Bottom - 2;
                        if (type == 506 && band == 0 && _settings.Remix && y > _region._rockLayer) return false;
                        for (int attempt = 0; attempt < 10 + room.Width - 3 && !placedTool; attempt++)
                        {
                            int x = room.X + (attempt < 10 ? _random.Next(2, room.Width - 2) : attempt - 8);
                            PlaceHellDecor((x, y), (type, 0, 0), true);
                            placedTool = Cell(x, y).HasTile && (attempt >= 10 || Cell(x, y).TileType == type);
                        }
                        if (placedTool) break;
                    }
                return placedTool;
            }
        }
    }
}
