using System;
using System.Linq;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private readonly int _rockLow;
    private readonly Lazy<(ILookup<ChunkCoord, (int X, int Y)> Footprint, int[] RemixStart)> _dirtInRocks;

    private (ILookup<ChunkCoord, (int X, int Y)> Footprint, int[] RemixStart) BuildDirtInRocks()
    {
        Random random = new(_regionSeed);
        RegionalTileRunner runner = new(Settings, random);
        ChunkGeometry geometry = new();
        double count = (double)Settings.Width * Settings.Height * 0.005;
        for (int attempt = 0; attempt < count; attempt++)
        {
            int x = random.Next(Settings.Width);
            int y = random.Next(_rockLow, Settings.Height);
            runner.Run((x, y), (random.Next(2, 6), random.Next(2, 40), 0, 0));
        }
        BlendMaterialFootprintAtRegionEdges(runner.Touched, TileID.Dirt);
        // 颠倒世界各列的起始行使用最后一条轨迹之后的随机状态。
        int[] remixStart = Settings.Remix ? new int[Settings.Width] : Array.Empty<int>();
        for (int x = 0; x < remixStart.Length; x++) remixStart[x] = _worldSurface + random.Next(-1, 3);
        return (runner.Touched.ToLookup(point => geometry.GetChunkCoord(point.X, point.Y)), remixStart);
    }

    internal void ApplyDirtInRocks(ChunkGenContext ctx)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(start, ctx.ChunkStartY);
        (ILookup<ChunkCoord, (int X, int Y)> footprint, int[] remixStart) = _dirtInRocks.Value;
        foreach ((int column, int row) in footprint[owner])
        {
            int x = column - start;
            int y = ctx.LocalY(row);
            TileSnapshot tile = ctx.Chunk[x, y];
            // 此前缀只有泥、石、沙。母本写入底层 type，保护地表线以上的沙。
            if (tile.TileType == TileID.Stone || (tile.TileType == Sand && row >= _worldSurface))
            {
                tile.TileType = TileID.Dirt;
                ctx.Chunk[x, y] = tile;
            }
        }
        if (Settings.Remix) SwapRemixDirtAndStone(ctx, remixStart);
    }

    private void SwapRemixDirtAndStone(ChunkGenContext ctx, int[] remixStart)
    {
        int start = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        int bottom = Math.Min(ctx.Geometry.Height, ctx.LocalY(Settings.Height));
        for (int x = 0; x < ctx.Geometry.Width; x++)
        {
            int top = Math.Max(0, ctx.LocalY(remixStart[start + x]));
            for (int y = top; y < bottom; y++)
            {
                TileSnapshot tile = ctx.Chunk[x, y];
                if (!tile.HasTile || (tile.TileType != TileID.Dirt && tile.TileType != TileID.Stone)) continue;
                tile.TileType = tile.TileType == TileID.Dirt ? TileID.Stone : TileID.Dirt;
                ctx.Chunk[x, y] = tile;
            }
        }
    }
}
