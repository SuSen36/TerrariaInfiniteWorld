using System;
using System.Collections.Generic;
using System.Drawing;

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

    private sealed partial class BatchField
    {
        private LateDecorationInputs _lateInput = null!;

        internal void GenerateLateDecoration(int boundary, LateDecorationInputs input)
        {
            _lateInput = input;
            _lateSolid = (bool[])input.Solid.Clone();
            if (boundary == 72) SettleDecorationOwners(input.Candidates, input.Clearable);
            switch (boundary)
            {
                case 70: GenerateUndergroundTrees(input.Candidates); break;
                case 71:
                    SkyIslandHouseCount = input.HouseCount;
                    foreach ((Point origin, int style, bool lake) in input.Islands)
                        if (!lake) BuildIslandHouse(origin.X, origin.Y, style);
                    break;
                case 72: break; // 清理责任在上游结算，保留母本观察边界。
                case 73:
                    _lateSolid[130] = _lateSolid[137] = true;
                    GenerateLatePots(input.Low, input.High, input.StarMultiplier);
                    break;
                case 74: FurnishHellforges(); break;
                case 75: SpreadSurfaceGrass(input.Candidates, input.Exposed, input.JungleMin, input.JungleMax); break;
                case 76:
                    _lateCopper = input.Copper;
                    _lateIron = input.Iron;
                    GenerateOrePatches(input.Low, input.Surface, input.OreCapacity);
                    break;
                case 77: GenerateFallenLog(input.RockLow); break;
                case 78:
                    _trapShimmer = input.Shimmer;
                    _trapLava = input.LavaLine;
                    _caveCrackedBrick = input.CrackedBrick;
                    GenerateRegionalTraps(input.StarMultiplier);
                    break;
                case 79: GeneratePiles(input.Moss); break;
                default: throw new ArgumentOutOfRangeException(nameof(boundary));
            }
        }
    }
}
