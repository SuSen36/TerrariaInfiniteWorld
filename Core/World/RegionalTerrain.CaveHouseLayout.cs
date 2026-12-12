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
        private enum CaveHouseMaterial { Wood, Jungle, Mushroom, Ice, Desert, Granite, Marble }

        private List<Rectangle> FindCaveHouseRooms(Point origin)
        {
            List<Rectangle> rooms = new(3);
            int floor = origin.Y;
            while (floor < origin.Y + 200 && floor < _settings.Height && !HouseSearchSolid(origin.X, floor)) floor++;
            if (floor > origin.Y && floor < origin.Y + 200 && floor < _settings.Height)
            {
                Rectangle main = MeasureRoom(origin.X, floor);
                Rectangle upper = MeasureRoom(main.X + main.Width / 2, main.Y + 1);
                Rectangle lower = MeasureRoom(main.X + main.Width / 2, main.Bottom + 10);
                lower.Y = main.Bottom - 1;
                double upperFill = SolidFraction(upper), lowerFill = SolidFraction(lower);
                main.Y += 3;
                upper.Y += 3;
                lower.Y += 3;
                if (_random.NextDouble() > upperFill + 0.2) rooms.Add(upper);
                rooms.Add(main);
                if (_random.NextDouble() > lowerFill + 0.2) rooms.Add(lower);
                if (rooms.Exists(room => room.Bottom > _settings.Height - 220)) rooms.Clear();
            }
            return rooms;

            Rectangle MeasureRoom(int x, int y)
            {
                int left = x, right = x;
                while (left > x - 25 && !HouseSearchSolid(left, y)) left--;
                while (right < x + 25 && !HouseSearchSolid(right, y)) right++;
                int width = Math.Clamp(right - left, 15, 30);
                int topLeft = y, topRight = y;
                while (topLeft > y - 10 && !HouseSearchSolid(left, topLeft)) topLeft--;
                while (topRight > y - 10 && !HouseSearchSolid(right, topRight)) topRight--;
                int height = Math.Clamp(y - Math.Min(topLeft, topRight), 8, 12);
                return new Rectangle(x - left > right - x ? left : right - width, y - height, width, height);
            }

            double SolidFraction(Rectangle area)
            {
                int count = 0;
                for (int x = area.Left; x < area.Right; x++)
                    for (int y = area.Top; y < area.Bottom; y++)
                    {
                        TileSnapshot tile = Cell(x, y);
                        if (tile.HasTile && !tile.Inactive && SolidGenerationMaterial(tile.TileType) && tile.TileType != _caveCrackedBrick && tile.TileType is not (190 or 192)) count++;
                    }
                return (double)count / (area.Width * area.Height);
            }
        }

        private bool HouseSearchSolid(int x, int y)
        {
            bool solid = false;
            if (x >= 10 && x < _settings.Width - 10 && y >= 10 && y < _settings.Height - 10)
            {
                TileSnapshot tile = Cell(x, y);
                solid = tile.HasTile && tile.TileType != _caveCrackedBrick && tile.TileType is not (190 or 192) &&
                    (SolidGenerationMaterial(tile.TileType) || _settings.StructureRules.IsPlatform(tile.TileType) || tile.TileType is 239 or 380 or 427);
            }
            return solid;
        }

        private CaveHouseMaterial SelectCaveHouseMaterial(List<Rectangle> rooms)
        {
            Span<int> scores = stackalloc int[7];
            foreach (Rectangle room in rooms)
                for (int x = room.Left - 10; x < room.Right + 10; x++)
                    for (int y = room.Top - 10; y < room.Bottom + 10; y++)
                    {
                        TileSnapshot tile = Cell(x, y);
                        if (!tile.HasTile) continue;
                        switch (tile.TileType)
                        {
                            case 0: case 1: scores[0]++; break;
                            case 59: scores[1]++; scores[2]++; break;
                            case 60: scores[1] += 10; break;
                            case 70: scores[2] += 10; break;
                            case 147: case 161: scores[3]++; break;
                            case 397: case 396: case 53: scores[4]++; break;
                            case 368: scores[5]++; break;
                            case 367: scores[6]++; break;
                        }
                    }
            int best = 0;
            for (int i = 1; i < scores.Length; i++) if (scores[i] > scores[best]) best = i;
            return (CaveHouseMaterial)best;
        }

        private bool CaveHouseFits(List<Rectangle> rooms, IReadOnlyList<Rectangle> protectedAreas, CaveHouseMaterial material)
        {
            bool allowed = rooms.Count != 0;
            foreach (Rectangle room in rooms)
            {
                Rectangle padded = Rectangle.Inflate(room, 5, 5);
                if (padded.Left < 0 || padded.Top < 0 || padded.Right > _settings.Width || padded.Bottom > _settings.Height) { allowed = false; break; }
                foreach (Rectangle occupied in protectedAreas) if (padded.IntersectsWith(occupied)) { allowed = false; break; }
                for (int x = padded.Left; allowed && x < padded.Right; x++)
                    for (int y = padded.Top; y < padded.Bottom; y++)
                    {
                        TileSnapshot tile = Cell(x, y);
                        if (material != CaveHouseMaterial.Granite && x >= room.Left - 2 && x < room.Right + 2 && y >= room.Top - 2 && y < room.Bottom + 2 && tile.LiquidType == LiquidID.Lava && tile.LiquidAmount != 0) { allowed = false; break; }
                        if (tile.HasTile && (tile.TileType is 41 or 43 or 44 or 226 or 203 or 112 or 25 or 151 or 21 or 467 || !_settings.NotTheBees && tile.TileType == 225)) { allowed = false; break; }
                    }
                if (!allowed) break;
            }
            return allowed;
        }
    }
}
