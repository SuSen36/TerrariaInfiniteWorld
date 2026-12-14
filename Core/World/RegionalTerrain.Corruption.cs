using System;
using System.Collections.Generic;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal readonly Dictionary<ChunkCoord, (int Index, TileSnapshot Tile)[]> _evilSurface = new();

    internal void ApplyCorruptionSurface(ChunkGenContext ctx)
    {
        int left = ChunkGeometry.FloorMod(ctx.ChunkStartX, Settings.Width);
        ChunkCoord owner = ctx.Geometry.GetChunkCoord(left, ctx.ChunkStartY);
        if (_evilSurface.TryGetValue(owner, out (int Index, TileSnapshot Tile)[]? entries))
        {
            foreach ((int index, TileSnapshot tile) in entries)
                ctx.Chunk.SetTileWithoutDirty(index / ctx.Geometry.Height, index % ctx.Geometry.Height, tile);
        }
    }

    internal sealed partial class BatchField
    {


        internal readonly List<(int X, int Y)> _heartPositions = new();

        // 表层转换必须立即对下一列、祭坛和下一片邪恶区域可见。
        internal readonly Dictionary<ChunkCoord, HashSet<int>> _surfaceWrites = new();

        private int _grassSpread;

        internal void PlaceEvilWall(int x, int y, int type, bool mute)
        {
            if (x > 1 && y > 1 && x < _settings.Width - 2 && y < _settings.Height - 2 && Cell(x, y).WallType == 0)
            {
                Cell(x, y, true).WallType = (ushort)type;
                SquareWallFrame(x, y);
            }
        }

        internal bool IsTileNearby(int x, int y, int type, int distance)
        {
            int right = Math.Min(_settings.Width - 1, x + distance);
            int top = Math.Max(0, y - distance);
            int bottom = Math.Min(_settings.Height - 1, y + distance);
            bool found = false;
            for (int col = Math.Max(0, x - distance); !found && col <= right; col++)
            {
                int row = top;
                while (!found && row <= bottom)
                {
                    ReadOnlySpan<TileSnapshot> column = ReadStoneColumn(col, row, bottom - row + 1);
                    foreach (ref readonly TileSnapshot tile in column)
                    {
                        if (!tile.HasTile || tile.TileType != type) continue;
                        found = true;
                        break;
                    }
                    row += column.Length;
                }
            }
            return found;
        }

        public void SpreadGrass(int i, int j, int dirt, int grass, bool repeat = true)
        {
            if (i < 10 || j < 10 || i >= _settings.Width - 10 || j >= _settings.Height - 10) return;
            TileSnapshot seed = Cell(i,j);
            if (!seed.HasTile || seed.TileType != dirt) return;
            if (grass is 199 or 23)
            {
                if ((!_settings.Anniversary && i > _settings.Width * 0.45 && i <= _settings.Width * 0.55) || i < BeachDistance || i >= _settings.Width - BeachDistance) return;
            }
            else if (j >= _region._worldSurface && dirt == 0) return;
            bool sealedIn = true;
            for (int x=i-1; x<=i+1; x++)
            {
                for (int y=j-1; y<=j+1; y++)
                {
                    TileSnapshot neighbor = Cell(x,y);
                    if (!neighbor.HasTile || !SolidGenerationMaterial(neighbor.TileType)) sealedIn = false;
                    if (neighbor.LiquidAmount > 0 && neighbor.LiquidType == LiquidID.Lava) { sealedIn = true; break; }
                }
            }
            if (sealedIn || !TileID.Sets.CanBeClearedDuringGeneration[seed.TileType] || grass is (23 or 661 or 199 or 662) && Cell(i,j-1).TileType == 27) return;
            ref TileSnapshot target = ref Cell(i,j,true);
            target.TileType = (ushort)grass;
            if (_mossCandidates != null && (i, j).CompareTo(_mossCursor) > 0) _mossCandidates.Add((i, j));
            target.TileColor = 0;
            target.InvisibleBlock = false;
            target.FullbrightBlock = false;
            if (repeat && _grassSpread < 1000)
            {
                _grassSpread++;
                for (int x=i-1; x<=i+1; x++)
                    for (int y=j-1; y<=j+1; y++)
                        if (Cell(x,y).HasTile && Cell(x,y).TileType == dirt) SpreadGrass(x,y,dirt,grass);
                _grassSpread--;
            }
        }
    }
}
