using System;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private sealed partial class BatchField
    {
        internal (int X, int Y) LeftShellStart { get; private set; }
        internal (int X, int Y) RightShellStart { get; private set; }

        private void GenerateBeaches(ChunkGenContext ctx)
        {
            long region = _region.RegionIndex;
            OceanEdges? reference = region != 0 && _settings.ColumnMode == TerrainColumnMode.LegacyRegional ? ctx.TerrainProfile.ReadInitialOceanEdges(ctx) : null;
            OceanEdge leftEdge = default, rightEdge = default;
            int floridaSide = _random.Next(4) == 0 ? _random.Next(2) : -1;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                int length = _random.Next(220, 260);
                if (_settings.DungeonSide == (left ? 1 : -1)) length = 275;
                int start = left ? Math.Min(length, _settings.LeftBeach - 50) - 1 :
                    Math.Max(_settings.Width - length, _settings.RightBeach + 50);
                int floor = 0;
                while (floor < _settings.Height && !Cell(start, floor).HasTile) floor++;
                if (floor == _settings.Height) throw new InvalidOperationException($"Beach start column {start} has no floor.");
                int seaLevel = floor + _random.Next(1, 5);
                int shellX = 0, count = 0;
                double depth = 1.0;
                int span = left ? start : _settings.Width - 1 - start;
                (double Depth, int Bed)[] columns = new (double, int)[span + 1];
                for (int offset = 0; offset <= span; offset++)
                {
                    int x = left ? start - offset : start + offset;
                    if (left ? x > 30 : x < _settings.Width - 30)
                    {
                        count++;
                        double scale = count switch
                        {
                            < 3 => 0.2, < 6 => 0.15, < 9 => 0.1, < 15 => 0.07, < 50 => 0.05,
                            < 75 => 0.04, < 100 => 0.03, < 125 => 0.02, < 150 => 0.01,
                            < 175 => 0.005, < 200 => 0.001, < 230 => 0.01, < 235 => 0.05,
                            < 240 => 0.1, < 245 => 0.05, < 255 => 0.01, _ => 0.0
                        };
                        if (side == floridaSide) scale = count switch
                        {
                            < 3 => 0.001, < 6 => 0.002, < 9 => 0.004, < 15 => 0.007, < 50 => 0.01,
                            < 75 => 0.014, < 100 => 0.019, < 125 => 0.027, < 150 => 0.038,
                            < 175 => 0.052, < 200 => 0.08, < 230 => 0.12, < 235 => 0.16,
                            < 240 => 0.27, < 245 => 0.43, < 255 => 0.6, _ => 0.0
                        };
                        if (count < 255) depth += _random.Next(10, 20) * scale;
                    }
                    else depth += 1.0;
                    columns[offset] = (depth, _random.Next(15, 20));
                }
                double nativeEdge = seaLevel + depth * 0.75 - 3.0;
                OceanEdge own = new(seaLevel, (int)Math.Ceiling(nativeEdge));
                // 偶数接缝共用初始左岸标高，奇数接缝共用右岸标高。岸线、洞穴与沙帽仍由本区域的随机序列生成。
                OceanEdge edge = reference == null ? own : ((region & 1) == side ? reference.Left : reference.Right);
                if (_settings.ColumnMode == TerrainColumnMode.Continuous)
                {
                    long shoreX = unchecked((left ? region : region + 1) * (long)_settings.Width);
                    double water = ctx.TerrainProfile.SampleContinuousLayers(shoreX).Surface;
                    int edgeX = left ? 0 : _settings.Width - 1;
                    edge = new OceanEdge((int)water, (int)Math.Ceiling(_region.SampleOceanBed(edgeX).Floor));
                }
                if (left) leftEdge = edge;
                else rightEdge = edge;
                int rise = Math.Max(0, seaLevel - edge.WaterY);
                int crest = Math.Min(span / 2, rise);
                for (int offset = 0; offset <= span; offset++)
                {
                    int x = left ? start - offset : start + offset;
                    (depth, int bed) = columns[offset];
                    double airBottom = seaLevel + depth * 0.75 - 3.0;
                    double scanBottom = seaLevel + depth + bed;
                    if (edge != own)
                    {
                        // 较高的海面在岸内先抬出干沙脊，再沿原海床曲线过渡到公共深度。
                        double t = (double)(offset - crest) / Math.Max(1, span - crest);
                        t = Math.Clamp(t, 0.0, 1.0);
                        double blend = t * t * (3.0 - 2.0 * t);
                        double shift = (edge.SandY - own.SandY) * blend;
                        double crestBottom = seaLevel + columns[crest].Depth * 0.75 - 3.0;
                        if (crest > 0) shift += (edge.WaterY - 1 - crestBottom) * Math.Min(1.0, (double)offset / crest) * (1.0 - blend);
                        airBottom += shift;
                        scanBottom = Math.Max(scanBottom, scanBottom + shift);
                        if (offset == span) airBottom = edge.SandY;
                    }
                    int jointDistance = span - offset;
                    int jointWidth = Math.Min(OceanJoinWidth, span - crest);
                    if (_settings.ColumnMode == TerrainColumnMode.Continuous && jointDistance < jointWidth)
                    {
                        // 接缝附近完全沿用同一段全局海床，向岸边才逐渐接回本岸剖面。
                        int sharedWidth = jointWidth / 3;
                        double t = (double)Math.Max(0, jointDistance - sharedWidth) / (jointWidth - sharedWidth);
                        double nativeWeight = t * t * (3.0 - 2.0 * t);
                        (double floorY, double baseY) = _region.SampleOceanBed(x);
                        airBottom = floorY + (airBottom - floorY) * nativeWeight;
                        scanBottom = baseY + (scanBottom - baseY) * nativeWeight;
                    }
                    bool seawards = crest == 0 || offset >= crest;
                    int yEnd = Math.Min(_settings.Height, (int)Math.Ceiling(scanBottom));
                    for (int y = 0; y < yEnd; y++)
                    {
                        ref TileSnapshot tile = ref Cell(x, y);
                        TileSnapshot result = tile;
                        result.WallType = 0;
                        if (y < airBottom)
                        {
                            result.HasTile = false;
                            if (y >= edge.WaterY && seawards)
                            {
                                result.LiquidAmount = y == edge.WaterY ? (byte)127 : byte.MaxValue;
                                if (result.LiquidKind == LiquidKind.None || (y > edge.WaterY && result.LiquidKind == LiquidKind.Lava))
                                    result.LiquidKind = LiquidKind.Water;
                                if (y == edge.WaterY && shellX == 0) shellX = x;
                            }
                            else if (edge != own && offset != 0)
                            {
                                result.LiquidAmount = 0;
                            }
                        }
                        else if (y > seaLevel || edge != own)
                        {
                            result.TileType = 53;
                            result.HasTile = true;
                            if (edge != own) result.LiquidAmount = 0;
                        }
                        if (result.WallType != tile.WallType || result.HasTile != tile.HasTile || result.TileType != tile.TileType ||
                            result.LiquidAmount != tile.LiquidAmount || result.LiquidKind != tile.LiquidKind) Cell(x, y, true) = result;
                    }
                }
                if (left) LeftShellStart = (shellX, floor);
                else RightShellStart = (shellX, floor);
            }
            _region.BeachEdges = new OceanEdges(leftEdge, rightEdge);
            if (region == 0 && _settings.ColumnMode == TerrainColumnMode.LegacyRegional) ctx.TerrainProfile.InitialOceanEdges = _region.BeachEdges;
        }
    }
}
