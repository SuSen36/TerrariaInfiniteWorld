using System;
using System.Collections.Generic;
using System.Drawing;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private const int CaveHouseOriginMargin = 10;
        private const int CaveHouseScanRadius = 25;
        private bool _placingCaveHouses;
        internal bool FramingCaveHouses => _placingCaveHouses;

        internal sealed record CaveHouseInput(IReadOnlyList<Rectangle> Protected, Rectangle DesertHive, IReadOnlyList<Point> Statues, IReadOnlySet<int> Trapped, ushort CrackedBrick, int BastCount, int BastLimit);

        private void ScatterBuriedChests(CaveHouseInput input, double starMultiplier = 1.0)
        {
            // 四次范围抽样在任何尝试之前完成。上下限相同的沙漠房屋数也消耗一次抽样。
            _placingCaveHouses = true;
            LateCaveFraming = true;
            _caveCrackedBrick = input.CrackedBrick;
            _caveIceSolid = _caveTempleSolid = _caveHiveSolid = _caveWoodSolid = true;
            HouseBastStatues = input.BastCount;
            double areaScale = (double)_settings.Width * _settings.Height / 5040000.0;
            double widthScale = _settings.Width / 4200.0;
            int houses = _random.Next((int)(35 * areaScale), (int)(40 * areaScale) + 1);
            int hell = _random.Next((int)(10 * widthScale), (int)(15 * widthScale) + 1);
            int caves = _random.Next((int)(35 * areaScale), (int)(40 * areaScale) + 1);
            int desertHouses = _random.Next((int)(2 * areaScale), (int)(2 * areaScale) + 1);
            caves = (int)(caves * starMultiplier);
            for (int band = 0; band < 2; band++)
            {
                int remaining = band == 0 ? caves : hell;
                int failures = 10000;
                while (remaining > 0 && failures > 0)
                {
                    int x = _random.Next(20, _settings.Width - 20);
                    int y;
                    if (band == 0)
                    {
                        y = _random.Next((int)((_region._surfaceHigh + 20.0 + _region._rockLayer) / 2), _settings.Height - 230);
                        if (_settings.Remix) y = _random.Next(_region._worldSurface, _settings.Height - 400);
                    }
                    else y = _random.Next(_settings.Height - 200, _settings.Height - 50);
                    ushort wall = Cell(x, y).WallType;
                    if (!_settings.StructureRules.IsDungeonWall(wall) && (band == 1 || wall != 87 && !OceanDepths(x, y)) && PlaceStructureChest(x, y, 0, -1)) remaining--;
                    else failures--;
                }
            }
            Rectangle hive = input.DesertHive;
            hive = Rectangle.FromLTRB(hive.Left, Math.Max(hive.Top, _region._worldSurface + 26), hive.Right, hive.Bottom);
            List<Rectangle> occupied = new(input.Protected);
            for (int band = 0; band < 2; band++)
            {
                int left = band == 0 ? houses : desertHouses;
                for (int failures = 0; left > 0 && failures < 10000;)
                {
                    int x = band == 0 ? _random.Next(80, _settings.Width - 80) : _random.Next(hive.Left, hive.Right);
                    int y = band == 0 ? _random.Next((int)(_region._surfaceHigh + 20), _settings.Height - 230) : _random.Next(hive.Top, hive.Bottom);
                    if (band == 0 && _settings.Remix) y = _random.Next(_region._worldSurface, _settings.Height - 400);
                    // 母本 CaveHouseBiome.Place 在扫描前以 InWorld(origin, 10) 拒绝候选；hive 本身不裁剪。
                    bool free = (band != 0 || !OceanDepths(x, y)) &&
                        x >= CaveHouseOriginMargin && x < _settings.Width - CaveHouseOriginMargin &&
                        y >= CaveHouseOriginMargin && y < _settings.Height - CaveHouseOriginMargin;
                    for (int col = x - CaveHouseScanRadius; free && col <= x + CaveHouseScanRadius; col++)
                        for (int row = y - CaveHouseScanRadius; row <= y + CaveHouseScanRadius; row++)
                        {
                            // 母本直接读取已清空的 8401×2401 底层图；逻辑世界外的只读光环不映射到 chunk。
                            TileSnapshot tile = (uint)col < (uint)_settings.Width && (uint)row < (uint)_settings.Height
                                ? Cell(col, row) : default;
                            if (tile.WireRed || tile.TileType is 21 or 467) { free = false; break; }
                        }
                    if (!free) { failures++; continue; }
                    List<Rectangle> rooms = FindCaveHouseRooms(new(x, y));
                    CaveHouseMaterial material = SelectCaveHouseMaterial(rooms);
                    if (!CaveHouseFits(rooms, occupied, material)) { failures++; continue; }
                    rooms.Sort((a, b) => a.Top.CompareTo(b.Top));
                    HouseStyle style = HouseStyles[(int)material];
                    if (material == CaveHouseMaterial.Wood && _settings.Anniversary && _random.Next(_settings.Good ? 7 : 2) == 0) style = style with { Tile = 160, Wall = 44 };
                    BuildCaveHouseShell(rooms, style);
                    foreach (Rectangle room in rooms)
                    {
                        Rectangle bounds = Rectangle.Inflate(room, 8, 8);
                        occupied.Add(bounds);
                    }
                    FurnishCaveHouse(rooms, material, style, input);
                    if (material == CaveHouseMaterial.Wood && _settings.Anniversary && (style.Tile != 160 || _random.Next(2) != 0))
                        foreach (Rectangle room in rooms)
                            for (int col = room.Left; col < room.Right; col++)
                                for (int row = room.Top; row < room.Bottom; row++)
                                {
                                    int color = (col % 52 + row % 52) % 26;
                                    ref TileSnapshot tile = ref Cell(col, row, true);
                                    tile.TileColor = tile.WallColor = (byte)(12 + Math.Clamp(color > 12 ? 24 - color : color, 1, 12));
                                }
                    left--;
                }
            }
        }
    }
}
