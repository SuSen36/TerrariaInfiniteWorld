using System;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class BatchField
    {
        internal static SmoothFrameMaterials CreateSmoothFrameMaterials(TerrainRegionSettings settings)
        {
            SmoothFrameMaterials tables = new();
            for (ushort type = 0; type < TileID.Count; type++)
            {
                tables.Brick[type] = settings.StructureRules.IsBrick(type);
                tables.Moss[type] = type is >= 179 and <= 183 or 381 or 534 or 536 or 539 or 625 or 627;
                tables.Pile[type] = type is >= 330 and <= 333;
                tables.Rope[type] = type is 213 or 214 or 353 or 365 or 366 or 449 or 450 or 451 or 504;
                tables.Blend[type] = type == 357;
                tables.Solid[type] = type != 137 && (SolidGenerationMaterial(type) || TileID.Sets.Platforms[type]);
                tables.Stone[type] = type is >= 63 and <= 68 or 130 or 131 or 566;
                tables.DirtMerge[type] = settings.StructureRules.MergesWithDirt(type);
            }
            return tables;
        }
    }

    internal sealed class SmoothFrameMaterials
    {
        internal readonly bool[] Brick = new bool[TileID.Count], Moss = new bool[TileID.Count], Pile = new bool[TileID.Count], Rope = new bool[TileID.Count];
        internal readonly bool[] Blend = new bool[TileID.Count], Solid = new bool[TileID.Count], Stone = new bool[TileID.Count], DirtMerge = new bool[TileID.Count];
    }

    internal abstract partial class RegionalTileField
    {
        private const int SmoothLanternHeight = 2, SmoothLanternFrameStep = 18, SmoothLanternDustSamples = 10;

        private void FrameSmoothLantern(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int top = y - part.FrameY / SmoothLanternFrameStep % SmoothLanternHeight;
            int frameY = part.FrameY / (SmoothLanternFrameStep * SmoothLanternHeight) * SmoothLanternFrameStep * SmoothLanternHeight;
            TileSnapshot upper = Cell(x, top), lower = Cell(x, top + 1), ceiling = Cell(x, top - 1);
            bool intact = upper.TileType == TileID.HangingLanterns && lower.TileType == TileID.HangingLanterns &&
                upper.FrameY == frameY && lower.FrameY == frameY + SmoothLanternFrameStep;
            bool supported = ceiling.HasTile && (TileID.Sets.Platforms[ceiling.TileType] || ceiling.TileType == TileID.PlanterBox ||
                !ceiling.Inactive && _smoothFrameTables!.Solid[ceiling.TileType] && !_settings.StructureRules.IsSolidTop(ceiling.TileType));
            if (!_destroyObject && (!intact || !supported))
            {
                _destroyObject = true;
                for (int row = top; row < top + SmoothLanternHeight; row++)
                {
                    ref TileSnapshot tile = ref Cell(x, row);
                    if (!tile.HasTile || tile.TileType != TileID.HangingLanterns) continue;
                    // Check1x2Top按上、下部件拆除；专服每格仍消耗十次碎屑材质随机数。
                    for (int dust = 0; dust < SmoothLanternDustSamples; dust++) _random.Next(2);
                    Cell(x, row, true);
                    tile.HasTile = tile.HalfBlock = tile.Inactive = tile.InvisibleBlock = tile.FullbrightBlock = false;
                    tile.TileType = tile.TileColor = tile.TileFrameNumber = 0;
                    tile.FrameX = tile.FrameY = -1;
                    for (int col = x - 1; col <= x + 1; col++)
                        for (int neighborY = row - 1; neighborY <= row + 1; neighborY++)
                            SmoothFrame(col, neighborY, col == x && neighborY == row);
                }
                _destroyObject = false;
            }
        }

        private Edge _smoothFrameMerge;
        private Edge _smoothMerge
        {
            get => _smoothFrameMerge;
            set { _smoothFrameMerge = value; LastMaterialMerge = value; }
        }
        private int _smoothDepth;
        protected internal SmoothFrameMaterials? _smoothFrameTables;
        private int[][]? _smoothNeighbors;

        // 递归的材料合并查询独立于四邻重帧的 25 层限制。每层借用自己的八邻域。
        private int _smoothFrameLevel;

        protected internal void SmoothFrame(int i, int j, bool reset = false)
        {
            if (i <= 5 || j <= 5 || i >= _settings.Width - 5 || j >= _settings.Height - 5) return;
            ref TileSnapshot tile = ref Cell(i, j);
            int material = tile.TileType;
            SmoothFrameMaterials tables = _smoothFrameTables ??= BatchField.CreateSmoothFrameMaterials(_settings);
            bool[] brick = tables.Brick, moss = tables.Moss, pile = tables.Pile, rope = tables.Rope;
            bool[] blend = tables.Blend, solid = tables.Solid, stone = tables.Stone, dirtMerge = tables.DirtMerge;
            if (tile.LiquidAmount > 0 && !tile.CheckingLiquid && (!tile.HasTile || tile.Inactive || material == 546 || !solid[material] || TileID.Sets.Platforms[material]) && LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit)
            {
                if (this is BatchField active && active.UsesSettleQueue) active.EnqueueSettleCell(i, j);
                else
                {
                    if (LiquidCount < ActiveLiquidLimit) Cell(i, j, true).SkipLiquid = false;
                    QueueFrameLiquid(i, j);
                }
            }
            if (tile.HasTile && this is BatchField micro && micro.FrameMicroDecoration(i, j, material)) return;
            if (tile.HasTile && this is BatchField { _latePassSolid: not null } latePass && material is 165 or 178 or 184 or 185 or 186 or 187)
            {
                latePass.FrameLateDecoration(i, j, material);
                return;
            }
            if (tile.HasTile && this is BatchField { IsSecondLiquidSettlement: true } settle && material is 3 or 24 or 61 or 71 or 73 or 74 or 110 or 113 or 201 or 233 or 637)
            {
                settle.FrameSettlePlant(i, j, tile);
                return;
            }
            if (tile.HasTile && this is BatchField { IsSecondLiquidSettlement: true } furniture && material is 12 or 16 or 34)
            {
                furniture.FrameSettleFurniture(i, j);
                return;
            }
            if (tile.HasTile && this is BatchField { UsesSettleQueue: true } herbs && material is 82 or 83 or 84)
            {
                herbs.FrameMicroHerb(i, j);
                return;
            }
            if (tile.HasTile && this is BatchField { UsesSettleQueue: true } doors && material == 10)
            {
                doors.FrameSettleDoor(i, j);
                return;
            }
            if (tile.HasTile && material == 28 && this is BatchField pot && pot.FrameSettlePot(i, j)) return;
            if (tile.HasTile && this is BatchField coastal && coastal.FrameCoastalObject(i, j)) return;
            if (!tile.HasTile || _settings.StructureRules.IsFrameImportant((ushort)material))
            {
                if (tile.HasTile && material == TileID.HangingLanterns) FrameSmoothLantern(i, j);
                else if (tile.HasTile && this is BatchField { FramingPiles: true } piles) piles.FramePileObject(i, j);
                else if (tile.HasTile && material is 484 or 485 && this is BatchField batch) batch.CheckUnderworldDesertObject(i, j);
                else FrameJungleTile(i, j, reset);
                return;
            }
            if (stone[material]) material = 1;
            int oldX = tile.FrameX, oldY = tile.FrameY;
            _smoothNeighbors ??= new int[FrameDepthLimit * 4][];
            if (_smoothFrameLevel >= _smoothNeighbors.Length) Array.Resize(ref _smoothNeighbors, _smoothNeighbors.Length * 2);
            int[] neighbors = _smoothNeighbors[_smoothFrameLevel++] ??= new int[8];
            Array.Fill(neighbors, -1);
            TileSnapshot above = Cell(i, j - 1);
            TileSnapshot below = Cell(i, j + 1);
            TileSnapshot leftTile = Cell(i - 1, j);
            TileSnapshot rightTile = Cell(i + 1, j);
            TileSnapshot lowerLeft = Cell(i - 1, j + 1);
            TileSnapshot lowerRight = Cell(i + 1, j + 1);
            TileSnapshot upperLeft = Cell(i - 1, j - 1);
            TileSnapshot upperRight = Cell(i + 1, j - 1);
            if (leftTile.HasTile)
            {
                neighbors[2] = (stone[leftTile.TileType] ? 1 : leftTile.TileType);
                if (leftTile.Slope == 1 || leftTile.Slope == 3)
                {
                    neighbors[2] = -1;
                }
            }
            if (rightTile.HasTile)
            {
                neighbors[3] = (stone[rightTile.TileType] ? 1 : rightTile.TileType);
                if (rightTile.Slope == 2 || rightTile.Slope == 4)
                {
                    neighbors[3] = -1;
                }
            }
            if (above.HasTile)
            {
                neighbors[0] = (stone[above.TileType] ? 1 : above.TileType);
                if (above.Slope == 3 || above.Slope == 4)
                {
                    neighbors[0] = -1;
                }
            }
            if (below.HasTile)
            {
                neighbors[1] = (stone[below.TileType] ? 1 : below.TileType);
                if (below.Slope == 1 || below.Slope == 2)
                {
                    neighbors[1] = -1;
                }
            }
            if (upperLeft.HasTile)
            {
                neighbors[4] = (stone[upperLeft.TileType] ? 1 : upperLeft.TileType);
            }
            if (upperRight.HasTile)
            {
                neighbors[5] = (stone[upperRight.TileType] ? 1 : upperRight.TileType);
            }
            if (lowerLeft.HasTile)
            {
                neighbors[6] = (stone[lowerLeft.TileType] ? 1 : lowerLeft.TileType);
            }
            if (lowerRight.HasTile)
            {
                neighbors[7] = (stone[lowerRight.TileType] ? 1 : lowerRight.TileType);
            }
            if (tile.Slope == 2)
            {
                neighbors[0] = -1;
                neighbors[2] = -1;
            }
            if (tile.Slope == 1)
            {
                neighbors[0] = -1;
                neighbors[3] = -1;
            }
            if (tile.Slope == 4)
            {
                neighbors[1] = -1;
                neighbors[2] = -1;
            }
            if (tile.Slope == 3)
            {
                neighbors[1] = -1;
                neighbors[3] = -1;
            }
            if (material == 668)
            {
                material = 0;
            }
            MergeSet(0, TileID.Sets.Dirt);
            if (TileID.Sets.Snow[material])
            {
                MergeSet(material, brick, TileID.Sets.Ices);
            }
            else if (!TileID.Sets.Ices[material])
            {
                if (material == 162)
                {
                    MergeSet(material, brick, TileID.Sets.IcesSnow);
                }
                else if (brick[material])
                {
                    int brickType = material;
                    if (!TileID.Sets.GrassSpecial[material])
                    {
                        if (brickType == 633)
                        {
                            MergeSet(material, brick, TileID.Sets.Ash);
                        }
                        else
                        {
                            MergeSet(material, brick);
                        }
                    }
                    else
                    {
                        MergeSet(material, brick, TileID.Sets.Mud);
                    }
                }
                else if (pile[material])
                {
                    MergeSet(material, pile);
                }
            }
            else
            {
                MergeSet(material, brick, TileID.Sets.Snow);
            }
            if ((TileID.Sets.Stone[material] || moss[material]) && neighbors[1] == 165)
            {
                if (below.FrameY == 72)
                {
                    neighbors[1] = material;
                }
                else if (below.FrameY == 0)
                {
                    neighbors[1] = material;
                }
            }
            if ((TileID.Sets.Stone[material] || moss[material]) && neighbors[0] == 165)
            {
                if (above.FrameY == 90)
                {
                    neighbors[0] = material;
                }
                else if (above.FrameY == 54)
                {
                    neighbors[0] = material;
                }
            }
            if (material == 225)
            {
                if (neighbors[1] == 165)
                {
                    neighbors[1] = material;
                }
                if (neighbors[0] == 165)
                {
                    neighbors[0] = material;
                }
            }
            if ((TileID.Sets.Ices[material] || material == 147) && neighbors[1] == 165)
            {
                neighbors[1] = material;
            }
            if ((tile.Slope == 1 || tile.Slope == 2) && neighbors[1] > -1 && !TileID.Sets.Platforms[neighbors[1]])
            {
                neighbors[1] = material;
            }
            if (neighbors[0] > -1 && (above.Slope == 1 || above.Slope == 2) && !TileID.Sets.Platforms[neighbors[0]])
            {
                neighbors[0] = material;
            }
            if ((tile.Slope == 3 || tile.Slope == 4) && neighbors[0] > -1 && !TileID.Sets.Platforms[neighbors[0]])
            {
                neighbors[0] = material;
            }
            if (neighbors[1] > -1 && (below.Slope == 3 || below.Slope == 4) && !TileID.Sets.Platforms[neighbors[1]])
            {
                neighbors[1] = material;
            }
            if (material == 124)
            {
                if (neighbors[0] > -1 && solid[neighbors[0]] && !TileID.Sets.Platforms[neighbors[0]])
                {
                    neighbors[0] = material;
                }
                if (neighbors[1] > -1 && solid[neighbors[1]] && !TileID.Sets.Platforms[neighbors[1]])
                {
                    neighbors[1] = material;
                }
            }
            if (neighbors[0] > -1 && above.HalfBlock && !TileID.Sets.Platforms[neighbors[0]])
            {
                neighbors[0] = material;
            }
            if (neighbors[2] > -1 && leftTile.HalfBlock)
            {
                if (tile.HalfBlock)
                {
                    neighbors[2] = material;
                }
                else if (leftTile.TileType != material)
                {
                    neighbors[2] = -1;
                }
            }
            if (neighbors[3] > -1 && rightTile.HalfBlock)
            {
                if (tile.HalfBlock)
                {
                    neighbors[3] = material;
                }
                else if (rightTile.TileType != material)
                {
                    neighbors[3] = -1;
                }
            }
            if (tile.HalfBlock)
            {
                if (neighbors[2] != material)
                {
                    neighbors[2] = -1;
                }
                if (neighbors[3] != material)
                {
                    neighbors[3] = -1;
                }
                neighbors[0] = -1;
            }
            if (below.HalfBlock)
            {
                neighbors[1] = -1;
            }
            int variant = tile.TileFrameNumber;
            if (reset)
            {
                variant = _random.Next(3);
                Cell(i, j, true).TileFrameNumber = (byte)variant;
            }
            _smoothMerge = Edge.None;
            if (!rope[material] && TileID.Sets.BlockMergesWithMergeAllBlock[material])
            {
                MergeSet(material, blend);
            }
            if (blend[material])
            {
                MergeSet(material, TileID.Sets.BlockMergesWithMergeAllBlock);
            }
            if (TileID.Sets.ForcedDirtMerging[material])
            {
                MergeSet(material, TileID.Sets.Dirt);
            }

            if (TileID.Sets.Dirt[material])
            {
                // TestMerge 会递归重帧，必须按上、下、左、右依次读回合并结果。
                for (int side = 0; side < 4; side++)
                    if (neighbors[side] >= 0 && (dirtMerge[neighbors[side]] || TileID.Sets.Snow[neighbors[side]])) TestNeighbor(side);
                MergeSet(material, TileID.Sets.Conversion.MergesWithDirtInASpecialWay);
                for (int corner = 4; corner < 8; corner++)
                    if (neighbors[corner] >= 0 && dirtMerge[neighbors[corner]]) neighbors[corner] = material;
                MergeSet(0, TileID.Sets.Dirt);
                MergeSet(-2, TileID.Sets.Mud);
                Merge(0, 191);
                MergeSet(material, TileID.Sets.ForcedDirtMerging);
            }
            else if (rope[material])
            {
                if (material != 504 && neighbors[0] != material && (above.HasTile && rope[above.TileType]))
                {
                    neighbors[0] = material;
                }
                if (neighbors[1] != material && (below.HasTile && rope[below.TileType]))
                {
                    neighbors[1] = material;
                }
                if (material != 504 && neighbors[0] > -1 && solid[neighbors[0]] && !TileID.Sets.Platforms[neighbors[0]])
                {
                    neighbors[0] = material;
                }
                if (neighbors[1] > -1 && solid[neighbors[1]])
                {
                    neighbors[1] = material;
                }
                if (material != 504 && neighbors[0] != material)
                {
                    if (neighbors[2] > -1 && solid[neighbors[2]])
                    {
                        neighbors[2] = material;
                    }
                    if (neighbors[3] > -1 && solid[neighbors[3]])
                    {
                        neighbors[3] = material;
                    }
                }
            }
            else
            {
                switch (material)
                {
                case 53:
                    Test(397);
                    Test(396);
                    break;
                case 234:
                    Test(399);
                    Test(401);
                    break;
                case 112:
                    Test(398);
                    Test(400);
                    break;
                case 116:
                    Test(402);
                    Test(403);
                    break;
                }
            }
            if (dirtMerge[material])
            {
                MergeSet(-2, TileID.Sets.Dirt);
                if (material == 1)
                {
                    if ((double)j > _region._rockLayer)
                    {
                        TestSet(TileID.Sets.Mud);
                    }
                    TestSet(TileID.Sets.Ash);
                }
            }
            else
            {
                if (!TileID.Sets.HellSpecial[material])
                {
                    if (material == 57)
                    {
                        Merge(-2, 1);
                        Merge(material, 633);
                        TestSet(TileID.Sets.HellSpecial);
                    }
                    else if (!TileID.Sets.Mud[material])
                    {
                        switch (material)
                        {
                        case 211:
                            Merge(59, 60, sidesOnly: true);
                            MergeSet(-2, TileID.Sets.Mud);
                            break;
                        case 225:
                        case 226:
                            MergeSet(-2, TileID.Sets.Mud);
                            break;
                        case 60:
                            Merge(59, 211, sidesOnly: true);
                            break;
                        case 189:
                            TestSet(TileID.Sets.MergesWithClouds);
                            break;
                        case 196:
                            Merge(-2, 189);
                            Merge(material, 460);
                            break;
                        case 460:
                            Merge(-2, 189);
                            Merge(material, 196);
                            break;
                        default:
                            if (TileID.Sets.Snow[material])
                            {
                                TestSet(TileID.Sets.IcesSlush);
                            }
                            else if (!TileID.Sets.IcesSlush[material])
                            {
                                switch (material)
                                {
                                case 162:
                                    MergeSet(-2, TileID.Sets.IcesSnow);
                                    break;
                                case 32:
                                    if (neighbors[1] == 23)
                                    {
                                        neighbors[1] = material;
                                    }
                                    break;
                                case 352:
                                    if (neighbors[1] == 199)
                                    {
                                        neighbors[1] = material;
                                    }
                                    break;
                                case 69:
                                    if (neighbors[1] == 60)
                                    {
                                        neighbors[1] = material;
                                    }
                                    break;
                                case 655:
                                    if (neighbors[1] == 60)
                                    {
                                        neighbors[1] = material;
                                    }
                                    break;
                                case 51:
                                    for (int k = 0; k < neighbors.Length; k++)
                                        if (neighbors[k] >= 0 && _settings.StructureRules.AllowsAttachment((ushort)neighbors[k])) neighbors[k] = material;
                                    break;
                                case 192:
                                    Test(191);
                                    break;
                                case 191:
                                    Merge(-2, 192);
                                    MergeSet(material, TileID.Sets.Dirt);
                                    break;
                                case 384:
                                    Test(383);
                                    break;
                                case 383:
                                    Merge(-2, 384);
                                    MergeSet(material, TileID.Sets.Mud);
                                    break;
                                case 407:
                                    Merge(-2, 404);
                                    break;
                                case 404:
                                    Merge(-2, 396);
                                    Test(407);
                                    break;
                                case 397:
                                    Merge(-2, 53);
                                    Test(396);
                                    break;
                                case 396:
                                    Merge(-2, 397);
                                    Merge(-2, 53);
                                    Test(404);
                                    break;
                                case 398:
                                    Merge(-2, 112);
                                    Test(400);
                                    break;
                                case 400:
                                    Merge(-2, 398);
                                    Merge(-2, 112);
                                    break;
                                case 399:
                                    Merge(-2, 234);
                                    Test(401);
                                    break;
                                case 401:
                                    Merge(-2, 399);
                                    Merge(-2, 234);
                                    break;
                                case 402:
                                    Merge(-2, 116);
                                    Test(403);
                                    break;
                                case 403:
                                    Merge(-2, 402);
                                    Merge(-2, 116);
                                    break;
                                }
                            }
                            else
                            {
                                Merge(-2, 147);
                            }
                            break;
                        }
                    }
                    else
                    {
                        if ((double)j > _region._rockLayer)
                        {
                            Merge(-2, 1);
                        }
                        MergeSet(material, TileID.Sets.GrassSpecial);
                        TestSet(TileID.Sets.JungleSpecial);
                        if ((double)j < _region._rockLayer)
                        {
                            TestSet(TileID.Sets.Dirt);
                        }
                        else
                        {
                            MergeSet(material, TileID.Sets.Dirt, sidesOnly: true);
                        }
                    }
                }
                else
                {
                    MergeSet(-2, TileID.Sets.Ash);
                }
            }
            if (material == 0)
            {
                MergeSet(material, moss);
                MergeSet(material, TileID.Sets.tileMossBrick);
            }
            else if (moss[material] || TileID.Sets.tileMossBrick[material])
            {
                MergeSet(material, TileID.Sets.Dirt);
            }
            else if (stone[material] || material == 1)
            {
                MergeSet(material, moss);
            }
            else if (material == 38)
            {
                MergeSet(material, TileID.Sets.tileMossBrick);
            }
            if (TileID.Sets.Conversion.Grass[material])
            {
                MergeSet(material, TileID.Sets.Ore);
            }
            else if (TileID.Sets.Ore[material])
            {
                MergeSet(material, TileID.Sets.Conversion.Grass);
            }
            if (material >= 0 && TileID.Sets.Mud[material])
            {
                MergeSet(material, TileID.Sets.OreMergesWithMud);
            }
            else if (TileID.Sets.OreMergesWithMud[material])
            {
                MergeSet(material, TileID.Sets.Mud);
            }

            bool grass = TileID.Sets.Grass[material] || TileID.Sets.GrassSpecial[material] || moss[material] || TileID.Sets.NeedsGrassFraming[material] || TileID.Sets.tileMossBrick[material];
            int atlas = material;
            if (grass)
            {
                int substrate = TileID.Sets.GrassSpecial[material] ? 59 : moss[material] ? 1 : TileID.Sets.tileMossBrick[material] ? 38 : TileID.Sets.NeedsGrassFramingDirt[material];
                if (material is 2 or 477) Merge(substrate, 23);
                if (material == 23) Merge(substrate, 2);
                atlas = 2;
                for (int k = 0; k < neighbors.Length; k++)
                    neighbors[k] = neighbors[k] == material ? atlas : neighbors[k] == substrate ? 0 : neighbors[k] >= 0 && solid[neighbors[k]] ? int.MaxValue : -1;
            }
            else if (material == 51)
                for (int k = 0; k < neighbors.Length; k++)
                    if (neighbors[k] >= 0 && _settings.StructureRules.AllowsAttachment((ushort)neighbors[k])) neighbors[k] = material;
            (int fx, int fy, Edge edges) = SelectFrame(neighbors, atlas, variant, ((i + j) & 1) != 0);
            _smoothMerge |= edges;
            if (oldX != fx || oldY != fy)
            {
                Cell(i, j, true);
                tile.FrameX = (short)fx;
                tile.FrameY = (short)fy;
            }
            bool convertedVine = this is BatchField { _latePassSolid: not null } vineField && TileID.Sets.IsVine[material] && VinesPass.FrameVineSupport(vineField, (i, j));
            if (!convertedVine && oldX >= 0 && oldY >= 0 && oldX != tile.FrameX && oldY != tile.FrameY && _smoothDepth + 1 < FrameDepthLimit)
            {
                Edge saved = _smoothMerge;
                _smoothDepth++;
                SmoothFrame(i - 1, j);
                SmoothFrame(i + 1, j);
                SmoothFrame(i, j - 1);
                SmoothFrame(i, j + 1);
                _smoothDepth--;
                _smoothMerge = saved;
            }
            _smoothFrameLevel--;

            void Merge(int to, int from, bool sidesOnly = false)
            {
                for (int k = 0; k < (sidesOnly ? 4 : 8); k++)
                    if (neighbors[k] == from) neighbors[k] = to;
            }
            void MergeSet(int to, bool[] from, bool[]? except = null, bool sidesOnly = false)
            {
                for (int k = 0; k < (sidesOnly ? 4 : 8); k++)
                    if (neighbors[k] >= 0 && from[neighbors[k]] && (except == null || !except[neighbors[k]])) neighbors[k] = to;
            }
            void Test(int from)
            {
                for (int k = 0; k < neighbors.Length; k++) if (neighbors[k] == from) TestNeighbor(k);
            }
            void TestSet(bool[] from)
            {
                for (int k = 0; k < neighbors.Length; k++) if (neighbors[k] >= 0 && from[neighbors[k]]) TestNeighbor(k);
            }
            void TestNeighbor(int k)
            {
                if (k < 4) SmoothFrame(i + (k == 2 ? -1 : k == 3 ? 1 : 0), j + (k == 0 ? -1 : k == 1 ? 1 : 0));
                Edge opposite = k switch { 0 => Edge.Down, 1 => Edge.Up, 2 => Edge.Right, _ => Edge.Left };
                if (k >= 4 || (_smoothMerge & opposite) != 0) neighbors[k] = material;
            }
        }
    }
}
