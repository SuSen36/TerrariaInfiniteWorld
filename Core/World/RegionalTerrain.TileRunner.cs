using System;
using System.Collections.Generic;
using TerrariaInfiniteWorld.Core.Chunks.Passes.SurfaceRules;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed class RegionalTileRunner(TerrainRegionSettings settings, Random random, Action<int, int, bool>? carve = null, SandPatchesPass.SandPatchPlan? sand = null, bool continuousEdge = false)
    {
        private HashSet<(int X, int Y)>? _touched;
        internal HashSet<(int X, int Y)> Touched => _touched ??= new();

        internal void Run((int X, int Y) origin, (double Strength, int Steps, double SpeedX, double SpeedY) path, bool noYChange = false, bool mud = false, bool ash = false)
        {
            double strength = path.Strength;
            int steps = path.Steps;
            if (settings.Drunk)
            {
                strength *= 1.0 + random.Next(-80, 81) * 0.01;
                steps = (int)(steps * (1.0 + random.Next(-80, 81) * 0.01));
            }
            else if (settings.Remix) strength *= 1.0 + random.Next(-50, 51) * 0.01;
            else if (settings.Good && !ash)
            {
                strength *= 1.0 + random.Next(-80, 81) * 0.015;
                steps += random.Next(3);
            }
            double cx = origin.X, cy = origin.Y;
            double vx = random.Next(-10, 11) * 0.1, vy = random.Next(-10, 11) * 0.1;
            // 母本先采样速度，再覆盖传入的速度。
            if (path.SpeedX != 0 || path.SpeedY != 0) (vx, vy) = (path.SpeedX, path.SpeedY);
            bool lava = settings.Good && random.Next(4) == 0;
            int remaining = steps;
            while (strength > 0 && remaining > 0)
            {
                if (settings.Drunk && random.Next(30) == 0)
                {
                    cx += random.Next(-100, 101) * 0.05;
                    cy += random.Next(-100, 101) * 0.05;
                }
                double size = strength * ((double)remaining / steps);
                remaining--;
                // 普通灰烬柱竖直向下且半径只会缩小。越过底边后只剩每步一次水平速度抽样。
                if (ash && noYChange && !settings.Drunk && vy > 0 && strength <= 50 && cy - size * 0.5 >= settings.Height - 1)
                {
                    for (int step = 0; step <= remaining; step++) random.Next(-10, 11);
                    break;
                }
                int left = continuousEdge ? (int)Math.Floor(cx - size * 0.5) : Math.Max(1, (int)(cx - size * 0.5));
                int right = continuousEdge ? (int)Math.Floor(cx + size * 0.5) : Math.Min(settings.Width - 1, (int)(cx + size * 0.5));
                int top = Math.Max(1, (int)(cy - size * 0.5));
                int bottom = Math.Min(settings.Height - 1, (int)(cy + size * 0.5));
                // 酒醉世界的灰烬在此高度以上直接跳过，连逐格半径抽样也不消耗。
                if (ash && settings.Drunk) top = Math.Max(top, settings.Height - 300);
                if (sand != null)
                {
                    sand.Record((left, top, right, bottom), (cx, cy, strength));
                }
                else
                {
                    for (int col = left; col < right; col++)
                    {
                        if (lava && !continuousEdge && (col < BeachDistance + 50 || col >= settings.Width - BeachDistance - 50)) lava = false;
                        double distanceX = Math.Abs(col - cx);
                        for (int row = top; row < bottom; row++)
                        {
                            double limit = strength * 0.5 * (1.0 + random.Next(-10, 11) * 0.015);
                            if (distanceX + Math.Abs(row - cy) >= limit) continue;
                            if (carve == null) Touched.Add((col, row));
                            else carve(col, row, lava);
                        }
                    }
                }
                cx += vx;
                cy += vy;
                if (!settings.Drunk || random.Next(3) != 0)
                {
                    for (int threshold = 50; size > threshold; threshold += 50)
                    {
                        cx += vx;
                        cy += vy;
                        remaining--;
                        vy += random.Next(-10, 11) * 0.05;
                        vx += random.Next(-10, 11) * 0.05;
                    }
                }
                vx += random.Next(-10, 11) * 0.05;
                if (settings.Drunk) vx += random.Next(-10, 11) * 0.25;
                vx = Math.Clamp(vx, -1.0, 1.0);
                if (!noYChange) vy = Math.Clamp(vy + random.Next(-10, 11) * 0.05, -1.0, 1.0);
                else if (!mud && size < 3.0) vy = Math.Clamp(vy, -1.0, 1.0);
            }
        }
    }
}
