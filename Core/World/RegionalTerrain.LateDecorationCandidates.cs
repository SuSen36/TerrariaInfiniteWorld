using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    // 在前序 owner 写入图格时更新；同一坐标的后写覆盖先写。区域发布后只读。
    internal sealed partial class LateDecorationCandidates
    {
        private readonly SortedDictionary<long, Column> _columns = new();
        private long _cachedGlobalX;
        private Column? _cachedColumn;
        private readonly ulong[][]? _remixTargets;
        internal ReadOnlySpan<ulong> RemixColumn(int x) => _remixTargets![x];
        private readonly long _region;
        private readonly int _width, _height, _surface;
        private readonly double _high;
        private readonly IRegionalStructureAdapter _rules;

        private sealed class Column(int height, int surface)
        {
            internal readonly ulong[] Jungle = new ulong[(height+63)/64];
            internal readonly ulong[] Settlement = new ulong[(height+63)/64];
            internal readonly ulong[] Materials = new ulong[(surface+64)/64];
            internal readonly ulong[] Active = new ulong[(surface+64)/64];
            internal readonly ulong[] AirWall = new ulong[(surface+64)/64];
        }

        internal LateDecorationCandidates(TerrainRegionSettings settings, long region, int surface, double high)
        {
            if (settings.Remix) _remixTargets = new ulong[settings.Width][];
            _rules = settings.StructureRules;
            _region = region;
            _width = settings.Width;
            _height = settings.Height;
            _surface = surface;
            _high = high;
        }

        internal void Observe(long globalX, int y, in TileSnapshot tile)
        {
            if (ChunkGeometry.FloorDiv(globalX, _width) != _region || (uint)y >= (uint)_height) throw new ArgumentOutOfRangeException();
            if (_remixTargets != null)
            {
                int x = ChunkGeometry.FloorMod(globalX, _width);
                ushort type = tile.TileType, wall = tile.WallType;
                bool target = tile.TileColor != 0 || tile.WallColor != 0 || type == 2 || tile.HasTile && (type is 0 or 40 || _rules.IsOre(type) || _rules is IRegionalDecorationRules rules && rules.Moss[type] || TileID.Sets.Conversion.Stone[type] || TileID.Sets.Conversion.JungleGrass[type] || TileID.Sets.Conversion.Grass[type] || TileID.Sets.Conversion.Ice[type] || TileID.Sets.Conversion.Sand[type] || TileID.Sets.Conversion.HardenedSand[type] || TileID.Sets.Conversion.Sandstone[type] || TileID.Sets.Conversion.Thorn[type]) || wall > 0 && (WallID.Sets.Conversion.Grass[wall] || WallID.Sets.Conversion.Stone[wall] || WallID.Sets.Conversion.HardenedSand[wall] || WallID.Sets.Conversion.Sandstone[wall] || WallID.Sets.Conversion.NewWall1[wall] || WallID.Sets.Conversion.NewWall2[wall] || WallID.Sets.Conversion.NewWall3[wall] || WallID.Sets.Conversion.NewWall4[wall]);
                if (target || _remixTargets[x] != null)
                {
                    ulong[] words = _remixTargets[x] ??= new ulong[(_height + 63) / 64];
                    ulong mask = 1UL << (y & 63);
                    words[y / 64] = target ? words[y / 64] | mask : words[y / 64] & ~mask;
                }
            }
            bool jungle = tile.HasTile && tile.TileType == 60 && y >= _surface-1 && y < _height-350;
            bool settlement = tile.WallType is 187 or 216 || tile.Slope != 0 || tile.HalfBlock || (y<_surface && tile.HasTile && tile.TileType==53);
            Column? column;
            if (_cachedColumn != null && _cachedGlobalX == globalX)
            {
                column = _cachedColumn;
            }
            else
            {
                _columns.TryGetValue(globalX, out column);
            }
            if (column == null)
            {
                if (!jungle && !settlement && (y>_surface || (!tile.HasTile && tile.WallType==0))) return;
                column = new Column(_height,_surface);
                _columns.Add(globalX,column);
            }
            _cachedGlobalX = globalX;
            _cachedColumn = column;
            int word=y/64;
            ulong bit=1UL<<(y&63);
            column.Jungle[word] = (column.Jungle[word] & ~bit) | (jungle ? bit : 0);
            column.Settlement[word] = (column.Settlement[word] & ~bit) | (settlement ? bit : 0);
            if (y<=_surface)
            {
                bool material = tile.HasTile && (tile.TileType is 0 or 1 or 40 or 60 || _rules.IsOre(tile.TileType));
                column.Materials[word]=(column.Materials[word]&~bit)|(material?bit:0);
                column.Active[word]=(column.Active[word]&~bit)|(tile.HasTile?bit:0);
                column.AirWall[word]=(column.AirWall[word]&~bit)|(!tile.HasTile && tile.WallType!=0?bit:0);
            }
        }

        internal IEnumerable<Point> Ordered(int boundary)
        {
            foreach ((long global, Column column) in _columns)
            {
                int x = ChunkGeometry.FloorMod(global,_width);
                if (boundary==75 && (x<50 || x>=_width-50)) continue;
                ulong[] words=boundary switch {70=>column.Jungle,72=>column.Settlement,75=>column.Materials,_=>throw new ArgumentOutOfRangeException(nameof(boundary))};
                for (int word=0;word<words.Length;word++)
                    for(ulong bits=words[word];bits!=0;bits&=bits-1)
                    {
                        int y=word*64+BitOperations.TrailingZeroCount(bits);
                        if(boundary!=75 || y>=50) yield return new Point(x,y);
                    }
            }
        }

        internal IEnumerable<Point> ExposedSurface()
        {
            foreach ((long global, Column column) in _columns)
            {
                int x=ChunkGeometry.FloorMod(global,_width);
                if(x<10 || x>=_width-10) continue;
                bool open=true, done=false;
                for(int w=0;w<column.Active.Length && !done;w++)
                {
                    ulong active=column.Active[w], walls=column.AirWall[w];
                    if((active|walls)==0){open=true;continue;}
                    for(int offset=0;offset<64;offset++)
                    {
                        int y=64*w+offset;
                        if(y>=_surface-1){done=true;break;}
                        ulong mask=1UL<<offset;
                        if((active&mask)!=0)
                        {
                            if(open) yield return new Point(x,y);
                            if(y>_high){done=true;break;}
                            open=false;
                        }
                        else if((walls&mask)==0) open=true;
                    }
                }
            }
        }
    }
}
