using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        private void GenerateStatues(IReadOnlyList<Point> statues, IReadOnlySet<int> trapped, ushort crackedBrick, double starMultiplier = 1.0)
        {
            LateCaveFraming = true;
            _caveCrackedBrick = crackedBrick;
            int count = (int)(statues.Count * 2 * (_settings.Width / 4200.0));
            if (_region.StructureNoTraps) count = count * 15 / (_settings.NotTheBees || _settings.Anniversary ? 5 : 1);
            count = (int)(count * starMultiplier);
            int index = 0;
            for (int eventIndex = 0; eventIndex < count; eventIndex++)
            {
                if (index == statues.Count) index = 0;
                Point statue = statues[index];
                for (int failed = 0; failed < 10000;)
                {
                    int x = _random.Next(20, _settings.Width - 20);
                    int y = _random.Next((_region._worldSurface * 2 + _region._rockLayer) / 3, _settings.Height - 300);
                    if (_settings.Remix) _random.Next(_region._worldSurface, _settings.Height - 400);
                    if (OceanDepths(x, y)) continue;
                    while (y < _settings.Height && !Cell(x, y).HasTile) y++;
                    if (y == _settings.Height) continue;
                    y--;
                    if (Cell(x, y).LiquidType != LiquidID.Shimmer) PlaceRegionalStatue(new Point(x, y), statue);
                    if (!Cell(x, y).HasTile || Cell(x, y).TileType != statue.X) { failed++; continue; }
                    if (trapped.Contains(index)) PlaceStatuePlate(x, y);
                    index++;
                    break;
                }
            }
        }

        private void PlaceRegionalStatue(Point anchor, Point statue)
        {
            int x = anchor.X, y = anchor.Y;
            ref TileSnapshot source = ref Cell(x, y);
            if (!source.HasTile || !_settings.StructureRules.IsFrameImportant(source.TileType))
            {
                Cell(x, y, true);
                source.HalfBlock = false;
                source.FrameX = source.FrameY = 0;
            }
            bool fits = true;
            for (int col = x; col <= x + 1; col++)
            {
                fits &= Cell(col, y + 1).TileType != _caveCrackedBrick && StructureSupport(col, y + 1) && Cell(col, y + 1).TileType is not (162 or 190 or 192 or 225) && (_caveTempleSolid || Cell(col, y + 1).TileType != 226) && (!_caveTempleSolid || _caveWoodSolid || Cell(col, y + 1).TileType != 232);
                for (int row = y - 2; row <= y; row++) fits &= !Cell(col, row).HasTile;
            }
            if (fits)
                for (int col = 0; col < 2; col++)
                    for (int row = 0; row < 3; row++)
                    {
                        ref TileSnapshot tile = ref Cell(x + col, y - 2 + row, true);
                        tile.HasTile = true;
                        tile.TileType = (ushort)statue.X;
                        tile.FrameX = (short)(statue.Y % 55 * 36 + col * 18);
                        tile.FrameY = (short)(statue.Y / 55 * 54 + row * 18);
                    }
            FrameStructureNeighbors(x, y);
            if (source.HasTile)
            {
                if (_settings.StructureRules.BlocksWaterDrawing(source.TileType)) SquareWallFrame(x, y);
                FrameStructureNeighbors(x, y);
            }
        }

        private void PlaceStatuePlate(int x, int y)
        {
            bool placed = false;
            for (int col = x - 10; col <= x + 10 && !placed; col++)
                for (int row = y - 10; row <= y + 10; row++)
                {
                    if (Cell(col, row).HasTile || !StructureSupport(col, row + 1) || Cell(col, row + 1).TileType == _caveCrackedBrick || Cell(col, row + 1).TileType is 162 or 190 or 192 or 225 or 226) continue;
                    ref TileSnapshot plate = ref Cell(col, row, true);
                    plate.HasTile = true;
                    plate.TileType = 135;
                    plate.HalfBlock = false;
                    plate.FrameX = plate.FrameY = 0;
                    FrameStructureNeighbors(col, row);
                    if (_settings.StructureRules.BlocksWaterDrawing(135)) SquareWallFrame(col, row);
                    FrameStructureNeighbors(col, row);
                    for (int wire = Math.Min(x, col); wire <= Math.Max(x, col); wire++) Cell(wire, y, true).WireRed = true;
                    for (int wire = Math.Min(y, row); wire <= Math.Max(y, row); wire++) Cell(col, wire, true).WireRed = true;
                    placed = true;
                    break;
                }
        }
    }
}
