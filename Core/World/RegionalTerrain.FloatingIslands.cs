using System;
using System.Collections.Generic;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Persistence;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private IslandField? _islands;

    internal void ApplyFloatingIslands(ChunkGenContext ctx, bool houses, Action<StructureOrigin, int>? buildHouse = null)
    {
        IslandField field;
        lock (_desertLock)
        {
            _desert ??= new DesertField(this, ctx);
            field = _islands ??= new IslandField(this, ctx, _desert);
        }
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord key = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        if (!houses && field.Edits.TryGetValue(key, out JungleBlock? block))
        {
            foreach (int index in block.Modified)
                ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, block.Tiles[index]);
        }
        if (!houses && field.Water.TryGetValue(key, out List<(int X, int Y, int Order)>? queue))
        {
            foreach ((int x, int y, int order) in queue)
            {
                long global = ctx.GlobalX(x - start);
                if (order < ActiveLiquidLimit) ctx.Chunk.Liquids.Add(new StoredLiquid { GlobalX = global, Y = y, InitialWaveOrder = order });
                else ctx.Chunk.LiquidBuffers.Add(new StoredLiquidBuffer { GlobalX = global, Y = y, InitialWaveOrder = order });
            }
        }
        foreach ((StructureOrigin local, int floor) in field.Islands)
        {
            if (!local.IntersectsX(start, ctx.Geometry.Width) || ctx.ChunkStartY >= local.OriginY + local.Height / 2 ||
                ctx.ChunkStartY + ctx.Geometry.Height <= local.OriginY - local.Height / 2) continue;
            long center = ctx.GlobalX((int)local.OriginX - start);
            ChunkCoord owner = ctx.Geometry.GetChunkCoord(center, local.OriginY);
            StructureOrigin origin = new(local.Type, center, local.OriginY, local.Width, local.Height, local.SeedHash, local.IsSkyLake, local.IslandStyle);
            if (houses)
            {
                if (!origin.IsSkyLake) buildHouse!(origin, floor);
            }
            else if (owner == ctx.Coord)
            {
                ctx.Chunk.StructureOrigins.Add(origin);
                ctx.OriginRegistry.Register(origin, owner.X);
            }
            else ctx.Chunk.StructureReferences.Add(new StructureReference(origin.Type, owner.X, center));
        }
    }

    private sealed partial class IslandField : RegionalTileField
    {
        internal readonly List<(StructureOrigin Origin, int Floor)> Islands = new();
        private int _minX, _maxX, _minY, _maxY;

        internal IslandField(RegionalTerrain region, ChunkGenContext ctx, DesertField desert) : base(region, ctx)
        {
            _previous = desert;
            LiquidCount = desert.LiquidCount;
            int width = _settings.Width, middle = width / 2;
            int islands = (int)(width * 0.0008), lakes = 1 + (width > 6000 ? 1 : 0) + (width > 8000 ? 1 : 0);
            for (int slot = 0; slot < islands + lakes; slot++)
            {
                for (int attempt = 1; attempt < width; attempt++)
                {
                    int x;
                    do x = _random.Next((int)(width * 0.1), (int)(width * 0.9));
                    while (Math.Abs(x - middle) < 150);
                    if (Islands.Any(island => Math.Abs(x - island.Origin.OriginX) < 180)) continue;
                    int ground = 200;
                    while (ground < region._worldSurface && !Cell(x, ground).HasTile) ground++;
                    if (ground >= region._worldSurface) continue;
                    int y = Math.Min(_random.Next(90, ground - 100), region._surfaceLow - 50);
                    _minX = _maxX = x;
                    _minY = _maxY = y;
                    bool lake = Islands.Count >= islands;
                    int style = 0;
                    if (lake) CloudLake(x, y);
                    else
                    {
                        if (_settings.Drunk && !_settings.Remix) style = _random.Next(2) == 0 ? 3 : 1;
                        else if (_settings.Drunk && _settings.Remix) style = (_settings.CrimsonLeft ? x < middle : x > middle) ? 5 : 4;
                        else if (_settings.Good || _settings.Remix) style = _settings.Crimson ? 5 : 4;
                        else if (_settings.Anniversary) style = 6;
                        CloudIsland(x, y, style);
                    }
                    long global = ctx.Geometry.GetChunkStartX(new ChunkCoord(_firstChunk + x / _geometry.Width, 0)) + _geometry.GetLocalX(x);
                    int dir = (ctx.Hash(global, 0) & 1) == 0 ? 1 : -1;
                    int scan = x + (ctx.HashRange(global, 1, 7, 12) + 2) * dir;
                    int floor = Math.Max(0, y - 15);
                    while (floor < y + 30 && !Cell(scan, floor).HasTile) floor++;
                    int rx = Math.Max(Math.Max(x - _minX, _maxX - x) + 2, lake ? 0 : 65);
                    int ry = Math.Max(Math.Max(y - _minY, _maxY - y) + 2, lake ? 0 : 75);
                    // v30 保留原起点存储格式，种子低四位记录湖标志和样式，再五位记录母本登记序。
                    int layoutKey = (region._regionSeed & ~511) | (Islands.Count << 4) | (style << 1) | (lake ? 1 : 0);
                    Islands.Add((new StructureOrigin(StructureType.FloatingIsland, x, y, 2 * rx, 2 * ry, layoutKey, lake, style), floor == y + 30 ? y : floor - 1));
                    break;
                }
            }
            FinishEdits();
        }

        private void SquareTileFrame(int x, int y)
        {
            _minX = Math.Min(_minX, x);
            _maxX = Math.Max(_maxX, x);
            _minY = Math.Min(_minY, y);
            _maxY = Math.Max(_maxY, y);
            for (int col = x - 1; col <= x + 1; col++)
                for (int row = y - 1; row <= y + 1; row++) Frame(col, row, col == x && row == y);
        }

        private bool WillWaterPlacedHereStayPut(int x, int y)
        {
            return Supports(Cell(x, y + 1)) && Supports(Cell(x - 1, y)) && Supports(Cell(x + 1, y));
            static bool Supports(TileSnapshot tile) => tile.LiquidAmount == byte.MaxValue || tile.HasTile && tile.TileType is not (165 or 187 or 484 or 485);
        }

        private void FillWater(int x, int y)
        {
            ref TileSnapshot tile = ref Cell(x, y, true);
            tile.LiquidAmount = byte.MaxValue;
            if (tile.LiquidKind == LiquidKind.None) tile.LiquidKind = LiquidKind.Water;
        }
    }
}
