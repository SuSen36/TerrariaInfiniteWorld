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
        private readonly record struct Magma(double Pressure, double Resistance, bool Active);
        private const int MagmaWidth = 200;
        private static readonly double Diagonal = 1.0 / Math.Sqrt(2.0);

        private void PlaceGranite(Point center)
        {
            int originX = center.X - MagmaWidth / 2, originY = center.Y - MagmaWidth / 2;
            Magma[] source = new Magma[MagmaWidth * MagmaWidth];
            Magma[] target = new Magma[source.Length];
            for (int x = 0; x < MagmaWidth; x++)
            {
                for (int y = 0; y < MagmaWidth;)
                {
                    ReadOnlySpan<TileSnapshot> run = ReadStoneColumn(originX + x, originY + y, MagmaWidth - y);
                    foreach (ref readonly TileSnapshot tile in run)
                        source[x * MagmaWidth + y++] = new Magma(0, StoneSolid(in tile) ? 4 : 1, false);
                }
            }
            source.CopyTo(target,0);
            int left = MagmaWidth / 2, right = left, top = left, bottom = left;
            for (int iteration = 0; iteration < 300; iteration++)
            {
                for (int x = left; x <= right; x++)
                    for (int y = top; y <= bottom; y++)
                    {
                        int index = x * MagmaWidth + y;
                        Magma current = source[index];
                        if (!current.Active) continue;
                        if (current.Pressure > 0.01)
                        {
                            for (int i = -1; i <= 1; i++)
                                for (int j = -1; j <= 1; j++)
                                {
                                    if (i == 0 && j == 0) continue;
                                    int adjacent = index + i * MagmaWidth + j;
                                    ref readonly Magma near = ref source[adjacent];
                                    if (near.Active) continue;
                                    if (i < 0) left = Math.Clamp(x+i, 1, left);
                                    else right = Math.Clamp(x+i, right, MagmaWidth-2);
                                    if (j < 0) top = Math.Clamp(y+j, 1, top);
                                    else bottom = Math.Clamp(y+j, bottom, MagmaWidth-2);
                                    target[adjacent] = near with { Active = true };
                                }
                        }
                        int west = index - MagmaWidth, east = index + MagmaWidth;
                        double nw = source[west-1].Pressure, w = source[west].Pressure, sw = source[west+1].Pressure;
                        double n = source[index-1].Pressure, s = source[index+1].Pressure;
                        double ne = source[east-1].Pressure, e = source[east].Pressure, se = source[east+1].Pressure;
                        // 保持母本按列累加的顺序。只有压力超过阻力时才会用到流速。
                        double pressure = (nw + w + sw + n + s + ne + e + se) / 8.0;
                        if (pressure > current.Resistance)
                        {
                            double nwDiagonal = nw * Diagonal, swDiagonal = sw * Diagonal;
                            double neDiagonal = ne * Diagonal, seDiagonal = se * Diagonal;
                            double vx = -nwDiagonal - w - swDiagonal + neDiagonal + e + seDiagonal;
                            double vy = -nwDiagonal + swDiagonal - n + s - neDiagonal + seDiagonal;
                            double flow = Math.Sqrt(vx * vx + vy * vy) / 8.0;
                            double next = Math.Max(0.0, Math.Max(pressure - flow - current.Pressure, 0.0) + flow + current.Pressure * 0.875 - current.Resistance);
                            target[index] = new Magma(next, Math.Max(0.0, current.Resistance - next * 0.02), true);
                        }
                    }
                if (iteration < 2) target[MagmaWidth / 2 * MagmaWidth + MagmaWidth / 2] = new Magma(25,0,true);
                (source, target) = (target, source);
            }
            bool lava = center.Y > _region._holeLavaLine - 30;
            for (int x = center.X - 50; lava && x < center.X + 50; x++)
                for (int y = center.Y - 50; y < center.Y + 50; y++)
                {
                    ref TileSnapshot tile = ref Cell(x,y);
                    if (!(tile.HasTile && tile.TileType is 147 or 161 or 162 or 163 or 200)) continue;
                    lava = false;
                    break;
                }
            ushort wall = _settings.Drunk ? (ushort)178 : (ushort)180;
            Span<double> waves = stackalloc double[MagmaWidth];
            for (int j = top; j <= bottom; j++) waves[j] = Math.Sin((originY + j) * 0.4) * 0.7 + 1.2;
            for (int i = left; i <= right; i++)
                for (int j = top; j <= bottom; j++)
                {
                    Magma magma = source[i*MagmaWidth+j];
                    if (!magma.Active) continue;
                    int x = originX + i, y = originY + j;
                    ref TileSnapshot tile = ref Cell(x,y,true);
                    double attenuation = 0.2 + 0.5 / Math.Sqrt(Math.Max(0.0, magma.Pressure - magma.Resistance));
                    if (Math.Max(1.0 - Math.Max(0.0, waves[j] * attenuation), magma.Pressure / 15.0) > 0.35 + (StoneSolid(in tile) ? 0.0 : 0.5))
                    {
                        ResetStone(ref tile, _settings.Drunk ? (ushort)367 : (ushort)368);
                        tile.WallType = wall;
                    }
                    else if (magma.Resistance < 0.01)
                    {
                        tile.Slope = 0;
                        tile.HalfBlock = tile.HasTile = tile.Inactive = false;
                        tile.WallType = wall;
                    }
                    if (tile.LiquidAmount > 0 && lava) tile.LiquidType = (ushort)LiquidID.Lava;
                }
            List<Point> isolated = new();
            for (int i = left; i <= right; i++)
                for (int j = top; j <= bottom; j++)
                {
                    int x = originX + i, y = originY + j;
                    if (!source[i*MagmaWidth+j].Active || !StoneSolid(x,y)) continue;
                    int neighbors = 0;
                    for (int col=x-1; col<=x+1; col++)
                        for (int row=y-1; row<=y+1; row++) if (StoneSolid(col,row)) neighbors++;
                    if (neighbors < 3) isolated.Add(new Point(x,y));
                }
            foreach (Point point in isolated)
            {
                int x = point.X, y = point.Y;
                ref TileSnapshot tile = ref Cell(x,y,true);
                tile.Slope = 0;
                tile.HalfBlock = tile.HasTile = tile.Inactive = false;
                Frame(x+1,y); Frame(x-1,y); Frame(x,y+1); Frame(x,y-1);
                tile.WallType = wall;
            }
            ulong fast = unchecked((ulong)_fileSeed) ^ FastSeed(65440);
            for (int i = left; i <= right; i++)
                for (int j = top; j <= bottom; j++)
                {
                    if (!source[i*MagmaWidth+j].Active) continue;
                    int x = i + originX, y = j + originY;
                    Frame(x,y,true);
                    SquareWallFrame(x,y);
                    ulong state = fast ^ FastSeed((ulong)(x + 2654435769u + ((long)y << 6)) + ((ulong)y >> 2));
                    if (Next(8) == 0 && Cell(x,y).HasTile)
                    {
                        if (!Cell(x,y+1).HasTile) PlaceStoneDecoration(x,y+1,Next(2) == 0,Next(3));
                        if (!Cell(x,y-1).HasTile) PlaceStoneDecoration(x,y-1,Next(2) == 0,Next(3));
                    }
                    if (Next(2) == 0) SmoothStone(x,y);

                    int Next(int maximum)
                    {
                        int bits, value;
                        do
                        {
                            state = FastSeed(state);
                            bits = (int)(state >> 17);
                            value = (maximum & -maximum) == maximum ? (int)((long)maximum * bits >> 31) : bits % maximum;
                        } while (maximum == 3 && unchecked(bits - value + 2) < 0);
                        return value;
                    }
                }
            Structures.Add(new Rectangle(originX + left, originY + top, right-left+1, bottom-top+1));
        }
    }
}
