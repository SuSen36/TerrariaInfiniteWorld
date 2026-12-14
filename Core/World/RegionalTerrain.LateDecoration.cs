using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed class LateDecorationInputs
    {
        internal required IReadOnlyList<bool> CrimsonTiles;
        internal required IReadOnlyList<bool> CorruptTiles;
        internal required IReadOnlyList<bool> ResetFrame;
        internal required IReadOnlyList<bool> Grass;
        internal required IReadOnlyList<bool> Clouds;
        internal required IReadOnlyList<bool> Sand;
        internal required IReadOnlyList<bool> BasicChest;
        internal required IReadOnlyList<bool> Paintings;
        internal required IReadOnlyList<bool> Clearable;
        internal required bool[] Solid;
        internal required IReadOnlyList<bool> Moss;
        internal required IEnumerable<Point> Candidates;
        internal required IEnumerable<Point> Exposed;
        internal required IReadOnlyList<(Point Origin, int Style, bool Lake)> Islands;
        internal double Low, High, Surface, RockLow, StarMultiplier = 1;
        internal int JungleMin, JungleMax, Copper, Iron, OreCapacity, LavaLine, HouseCount;
        internal ushort CrackedBrick;
        internal Point Shimmer;
    }

    internal sealed partial class BatchField
    {
        internal (int X,int Y) LateLog = (-1,-1);

        internal int SkyIslandHouseCount;

        internal LateDecorationInputs _lateInput = null!;

        private void PrepareLateDecoration(int version)
        {
            int boundary = 70 + version - ChunkGenerator.RegionalJungleTreesVersion;
            IRegionalDecorationRules rules = _settings.DecorationRules;
            bool[] solids = (bool[])_settings.ResetSolidity.Clone();
            solids[484] = false;
            for (int earlier = ChunkGenerator.RegionalJungleChestsVersion; earlier < version; earlier++)
                foreach ((ushort type, bool solid) in _region.SolidityChanges(earlier)) solids[type] = solid;
            LateDecorationCandidates candidates = _region._decorationCandidates!;
            _lateInput = new LateDecorationInputs
            {
                CrimsonTiles = rules.CrimsonTiles,
                CorruptTiles = rules.CorruptTiles,
                ResetFrame = rules.ResetFrame,
                Grass = rules.Grass,
                Clouds = rules.Clouds,
                Sand = rules.Sand,
                BasicChest = rules.BasicChest,
                Paintings = rules.Paintings,
                Clearable = rules.Clearable,
                Moss = rules.Moss,
                Solid = solids, Candidates = boundary is 70 or 72 or 75 ? candidates.Ordered(boundary) : Array.Empty<Point>(),
                Exposed = boundary == 75 ? candidates.ExposedSurface() : Array.Empty<Point>(),
                Islands = boundary == 71 ? _region._islands!.Islands.Select(item =>
                    (new Point(ChunkGeometry.FloorMod(item.Origin.OriginX, _settings.Width), item.Origin.OriginY),
                        item.Origin.IslandStyle, item.Origin.IsSkyLake)).ToArray() : [],
                HouseCount = 0, Low = _region._decorationSurfaceLow, High = _region._holeSurfaceHigh, Surface = _region.Surface[^1], RockLow = _region._decorationRockLow,
                JungleMin = _settings.JungleMinX, JungleMax = _settings.JungleMaxX, Copper = _settings.Copper, Iron = _settings.Iron,
                OreCapacity = _settings.OrePatchCapacity, LavaLine = _region._holeLavaLine, CrackedBrick = _region.DungeonState!.Value.CrackedType,
                Shimmer = _region.RequireBatch(ChunkGenerator.RegionalShimmerVersion).ShimmerCenter!.Value,
                StarMultiplier = _settings.StarGameMultiplier
            };
            _lateSolid = (bool[])solids.Clone();
        }
    }
}
