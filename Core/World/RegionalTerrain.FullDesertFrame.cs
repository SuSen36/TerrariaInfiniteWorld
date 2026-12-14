using System;
using System.Collections.Generic;
using System.Drawing;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal sealed partial class DesertField
    {
        private void Cleanup()
        {
            Rectangle area = Rectangle.Inflate(Hive, HiveMargin, HiveMargin);
            for (int x = Math.Max(1, area.Left); x < Math.Min(_settings.Width - 1, area.Right); x++)
                for (int y = Math.Max(1, area.Top); y < Math.Min(_settings.Height - 1, area.Bottom); y++)
                {
                    SquareWallFrame(x, y);
                    Frame(x, y, true);
                    Frame(x + 1, y, true);
                    Frame(x - 1, y, true);
                    Frame(x, y + 1, true);
                    Frame(x, y - 1, true);
                }
        }

    }

    internal abstract partial class RegionalTileField
    {
        private static readonly Point[] Neighbors = { new(0,-1), new(0,1), new(-1,0), new(1,0), new(-1,-1), new(1,-1), new(-1,1), new(1,1) };
        private static readonly Edge[] Opposite = { Edge.Down, Edge.Up, Edge.Right, Edge.Left };
        private static readonly byte[,] CaveHouseMarbleFrameVariants =
        {
            { 1, 3, 1 },
            { 0, 2, 0 },
            { 1, 1, 3 },
            { 0, 0, 2 }
        };
        internal readonly Dictionary<ChunkCoord, List<(int X, int Y, int Order)>> Water = new();
        internal int LiquidCount { get; set; }
        private int _reframeDepth;
        protected Edge? LastMaterialMerge;
        private Edge _frameMerge;
        private Edge _mergeEdges
        {
            get => _frameMerge;
            set { _frameMerge = value; LastMaterialMerge = value; }
        }
        protected bool _destroyObject;
        public bool FramingStructureObjects { get; set; }
        protected internal bool LateCaveFraming;

        protected internal Edge Frame(int x, int y, bool reset = false, bool frameLiquidReaction = false, bool callerReframes = false)
        {
            frameLiquidReaction |= FramingStructureObjects || LateCaveFraming;
            Edge merged = _mergeEdges;
            if (x > 5 && x < _settings.Width - 5 && y > 5 && y < _settings.Height - 5)
            {
                ref TileSnapshot tile = ref Cell(x,y);
                if (!tile.HasTile && (tile.HalfBlock || tile.Slope != 0 || tile.TileColor != 0 || tile.InvisibleBlock || tile.FullbrightBlock))
                {
                    Cell(x,y,true);
                    tile.HalfBlock = tile.InvisibleBlock = tile.FullbrightBlock = false;
                    tile.Slope = tile.TileColor = 0;
                }
                if (tile.LiquidAmount > 0 && !tile.CheckingLiquid && (!tile.HasTile || tile.Inactive || tile.TileType is 165 or 187 or 484 or 485 || frameLiquidReaction && (!BatchField.BlocksQuickWater(tile) || LateCaveFraming && this is BatchField late && late.NonSolidAtCaveStage(tile.TileType))) && LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit)
                {
                    QueueFrameLiquid(x, y);
                }
                if (this is BatchField { FramingCaveHouses: true } house && !_destroyObject && tile.HasTile && (tile.TileType is 10 or 14 or TileID.WorkBenches or 34 or 86 or 87 or 101 or 105 or 186 or 377 or 469 or 506 || tile.TileType == 185 && tile.FrameY == 18 || tile.TileType == TileID.Anvils && _settings.ColumnMode == TerrainColumnMode.VanillaReference))
                    FrameHouseFurniture(x, y, house);
                else if (LateCaveFraming && !_destroyObject && tile.HasTile && tile.TileType is 12 or 639 && this is BatchField crystalField)
                    FrameCaveCrystal(x, y, crystalField);
                else if (tile.HasTile && tile.TileType == 178 && this is BatchField { FrameCaveGems: true } gems) gems.FrameExposedGem(x, y);
                else if (tile.HasTile && tile.TileType == 165 && this is BatchField field) field.CheckStoneDecoration(x,y);
                else if (tile.HasTile && tile.TileType == 187 && !_destroyObject) CheckDesertPile(x, y);
                else if (frameLiquidReaction && tile.HasTile && tile.TileType is 484 or 485 && this is BatchField underworld) underworld.CheckUnderworldDesertObject(x, y);
                else if ((FramingStructureObjects || LateCaveFraming) && tile.HasTile && _settings.StructureRules.IsPlatform(tile.TileType)) FrameHellPlatform(x, y);
                else if (tile.HasTile && tile.TileType is not (165 or 187 or 484 or 485) &&
                    (!(FramingStructureObjects || LateCaveFraming) || !_settings.StructureRules.IsFrameImportant(tile.TileType))) merged = FrameMaterial(x, y, reset, frameLiquidReaction, callerReframes);
            }
            return merged;
        }

        private void FrameCaveCrystal(int x, int y, BatchField field)
        {
            TileSnapshot part = Cell(x, y);
            int left = part.FrameX is 0 or 36 ? x : x - 1;
            int top = part.FrameY == 0 ? y : y - 1;
            bool valid = true;
            for (int col = left; col < left + 2; col++)
            {
                TileSnapshot floor = Cell(col, top + 2);
                bool platform = _settings.StructureRules.IsPlatform(floor.TileType);
                int frame = floor.FrameX / 18;
                valid &= floor.HasTile && !floor.Inactive && !floor.HalfBlock && (field.IsCaveFrameSupport(floor.TileType) || platform || floor.TileType is 239 or 380 or 427) &&
                    (floor.Slope is not (1 or 2) || platform && frame is (>= 0 and <= 7) or (>= 12 and <= 16) or 25 or 26);
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot piece = Cell(col, row);
                    valid &= piece.HasTile && !piece.Inactive && piece.TileType == part.TileType;
                }
            }
            if (!valid)
            {
                _destroyObject = true;
                for (int col = left; col < left + 2; col++)
                    for (int row = top; row < top + 2; row++)
                    {
                        ref TileSnapshot piece = ref Cell(col, row);
                        if (!piece.HasTile || piece.TileType != part.TileType) continue;
                        Cell(col, row, true);
                        piece.HasTile = piece.Inactive = piece.HalfBlock = piece.InvisibleBlock = piece.FullbrightBlock = false;
                        piece.TileType = piece.TileFrameNumber = piece.TileColor = 0;
                        piece.FrameX = piece.FrameY = -1;
                        if (_settings.StructureRules.BlocksWaterDrawing(part.TileType)) SquareWallFrame(col, row);
                        for (int i = col - 1; i <= col + 1; i++)
                            for (int j = row - 1; j <= row + 1; j++) Frame(i, j, i == col && j == row);
                    }
                _destroyObject = false;
            }
        }

        public bool HasLiquidCapacity => LiquidCount < ActiveLiquidLimit + BufferedLiquidLimit;

        public void QueueFrameLiquid(int x, int y)
        {
            Cell(x, y, true).CheckingLiquid = true;
            ChunkCoord owner = _geometry.GetChunkCoord(x, y);
            if (!Water.TryGetValue(owner, out List<(int X, int Y, int Order)>? queue))
            {
                queue = new();
                Water.Add(owner, queue);
            }
            queue.Add((x, y, LiquidCount++));
        }

        private void CheckDesertPile(int x, int y)
        {
            TileSnapshot part = Cell(x, y);
            int baseFrame = part.FrameX / 54 * 54;
            int left = x - part.FrameX % 54 / 18;
            int top = y - part.FrameY % 36 / 18;
            bool invalid = false;
            for (int col = left; col < left + 3; col++)
            {
                TileSnapshot floor = Cell(col, top + 2);
                invalid |= !floor.HasTile || floor.Inactive || floor.HalfBlock || floor.Slope is 1 or 2 ||
                    (baseFrame / 54 is >= 29 and <= 34
                        ? floor.TileType is not (53 or 112 or 116 or 234 or 396 or 397 or 398 or 399 or 400 or 401 or 402 or 403)
                        : !IsJunglePassSolid(floor.TileType) && floor.TileType != TileID.LeafBlock);
                for (int row = top; row < top + 2; row++)
                {
                    TileSnapshot tile = Cell(col, row);
                    invalid |= !tile.HasTile || tile.TileType != 187 || tile.FrameX != baseFrame + (col - left) * 18 || tile.FrameY != (row - top) * 18;
                }
            }
            if (invalid)
            {
                _destroyObject = true;
                for (int col = left; col < left + 3; col++)
                    for (int row = top; row < top + 3; row++)
                    {
                        if (!Cell(col, row).HasTile || Cell(col, row).TileType != 187) continue;
                        ref TileSnapshot tile = ref Cell(col, row, true);
                        tile.HasTile = tile.HalfBlock = tile.InvisibleBlock = tile.FullbrightBlock = tile.Inactive = false;
                        tile.FrameX = tile.FrameY = -1;
                        tile.TileType = tile.TileColor = tile.TileFrameNumber = 0;
                        for (int i = col - 1; i <= col + 1; i++)
                            for (int j = row - 1; j <= row + 1; j++) Frame(i, j, i == col && j == row);
                    }
                _destroyObject = false;
                for (int col = left - 1; col < left + 4; col++)
                    for (int row = top - 1; row < top + 4; row++) Frame(col, row);
            }
        }

        private Edge FrameMaterial(int x, int y, bool reset, bool frameLiquidReaction, bool callerReframes)
        {
            ref TileSnapshot tile = ref Cell(x,y);
            int material = StoneType(tile.TileType);
            short oldX = tile.FrameX, oldY = tile.FrameY;
            Span<int> n = stackalloc int[8];
            for (int i = 0; i < n.Length; i++)
            {
                Point step = Neighbors[i];
                ref TileSnapshot near = ref Cell(x + step.X, y + step.Y);
                int id = near.HasTile ? StoneType(near.TileType) : -1;
                if (id >= 0)
                {
                    bool cut = i switch { 0 => near.Slope is 3 or 4 || tile.Slope is 1 or 2, 1 => near.Slope is 1 or 2 || tile.Slope is 3 or 4,
                        2 => near.Slope is 1 or 3 || tile.Slope is 2 or 4, 3 => near.Slope is 2 or 4 || tile.Slope is 1 or 3, _ => false };
                    if (cut) id = -1;
                    else if ((Brick(material) || material == TileID.BreakableIce) && Brick(id) &&
                        !(material == TileID.BreakableIce && TileID.Sets.IcesSnow[id]) &&
                        !(TileID.Sets.Snow[material] && TileID.Sets.Ices[id] || TileID.Sets.Ices[material] && TileID.Sets.Snow[id]) &&
                        (material is not (60 or 70) || id != 59)) id = material;
                    if (id == 165 && (material == 225 && i < 2 || (material == 1 && (i == 0 && near.FrameY is 90 or 54 || i == 1 && near.FrameY is 72 or 0)) || material is 147 or 161 && i == 1)) id = material;
                    if (id >= 0 && (!LateCaveFraming || !TileID.Sets.Platforms[id]) && (i == 1 && (tile.Slope is 1 or 2 || near.Slope is 3 or 4) || i == 0 && (tile.Slope is 3 or 4 || near.Slope is 1 or 2 || near.HalfBlock))) id = material;
                    if (id >= 0 && i is 2 or 3 && near.HalfBlock) id = tile.HalfBlock ? material : near.TileType != material ? -1 : id;
                }
                if (LateCaveFraming && material == TileID.WoodenBeam && i < 2 && id >= 0 && this is BatchField beamField && beamField.IsCaveFrameSupport((ushort)id)) id = material;
                if (tile.HalfBlock && (i == 0 || i is 2 or 3 && id != material) || i == 1 && near.HalfBlock) id = -1;
                n[i] = id;
            }
            _mergeEdges = Edge.None;
            if (reset) Cell(x,y,true).TileFrameNumber = (byte)_random.Next(3);
            bool caveHouseMarble = material is TileID.MarbleBlock or TileID.Marble &&
                _settings.ColumnMode == TerrainColumnMode.VanillaReference && this is BatchField { FramingCaveHouses: true };
            if (caveHouseMarble && material == TileID.MarbleBlock)
            {
                for (int i = 0; i < n.Length; i++)
                    if (n[i] >= 0 && TileID.Sets.BlockMergesWithMergeAllBlock[n[i]]) n[i] = material;
            }
            else if (caveHouseMarble) n.Replace(TileID.MarbleBlock, TileID.Marble);
            if (material == 0)
            {
                for (int i = 0; i < 8; i++)
                {
                    if (MergesDirt(n[i]) || n[i] == 147 && i < 4)
                    {
                        if (i >= 4 || (Frame(x + Neighbors[i].X, y + Neighbors[i].Y, frameLiquidReaction: frameLiquidReaction) & Opposite[i]) != 0) n[i] = 0;
                    }
                    if (n[i] == 2) n[i] = 0;
                    if (n[i] == 59) n[i] = -2;
                }
            }
            if (material == TileID.Dirt) n.Replace(TileID.LivingWood, TileID.Dirt);
            else if (material == TileID.LivingWood) { n.Replace(TileID.LeafBlock, -2); n.Replace(TileID.Dirt, TileID.LivingWood); }
            else if (material == TileID.LeafBlock) TestMerge(n, TileID.LivingWood);
            if (material == 53) { TestMerge(n, 397); TestMerge(n, 396); }
            if (MergesDirt(material))
            {
                n.Replace(0, -2);
                if (material == 1 && y > _region._rockLayer) TestMerge(n, 59);
            }
            else if (material == 189)
            {
                for (int i = 0; i < n.Length; i++)
                    if (n[i] is 196 or 460 && (i >= 4 || (Frame(x + Neighbors[i].X, y + Neighbors[i].Y, frameLiquidReaction: frameLiquidReaction) & Opposite[i]) != 0)) n[i] = material;
            }
            else if (material is 196 or 460) { n.Replace(189, -2); n.Replace(material == 196 ? 460 : 196, material); }
            else if (material == 397) { n.Replace(53,-2); TestMerge(n,396); }
            else if (material == 396) { n.Replace(397,-2); n.Replace(53,-2); TestMerge(n,404); }
            else if (material == 404) n.Replace(396,-2);
            else if (material == TileID.SnowBlock)
            {
                for (int i = 0; i < n.Length; i++)
                {
                    if (n[i] < 0 || !TileID.Sets.IcesSlush[n[i]]) continue;
                    if (i >= 4 || (Frame(x + Neighbors[i].X, y + Neighbors[i].Y, frameLiquidReaction: frameLiquidReaction) & Opposite[i]) != 0) n[i] = material;
                }
            }
            else if (TileID.Sets.IcesSlush[material]) n.Replace(TileID.SnowBlock, -2);
            else if (material == TileID.BreakableIce)
            {
                for (int i = 0; i < n.Length; i++)
                    if (n[i] >= 0 && TileID.Sets.IcesSnow[n[i]]) n[i] = -2;
            }
            else if (material == 59)
            {
                if (y > _region._rockLayer) n.Replace(1,-2);
                n.Replace(60,59); n.Replace(70,59);
                for (int i=0; i<8; i++)
                {
                    if (n[i] is 211 or 225 && (i >= 4 || (Frame(x + Neighbors[i].X,y + Neighbors[i].Y, frameLiquidReaction: frameLiquidReaction) & Opposite[i]) != 0)) n[i] = 59;
                }
                if (y < _region._rockLayer) TestMerge(n,0);
                else n[..4].Replace(0,59);
            }
            else if (material is 211 or 225)
            {
                if (material == 211) n[..4].Replace(60,59);
                n.Replace(59,-2);
            }
            else if (material == 60) n[..4].Replace(211,59);
            if (frameLiquidReaction)
            {
                for (int i = 0; i < n.Length; i++)
                {
                    int id = n[i];
                    if (id < 0) continue;
                    if (material is TileID.Grass or TileID.JungleGrass or TileID.MushroomGrass && id != material && !IsJunglePassSolid((ushort)id)) n[i] = -1;
                    if (material == TileID.Cobweb && _settings.StructureRules.AllowsAttachment((ushort)id) ||
                        TileID.Sets.Conversion.Grass[material] && TileID.Sets.Ore[id] || TileID.Sets.Ore[material] && TileID.Sets.Conversion.Grass[id] ||
                        TileID.Sets.Mud[material] && TileID.Sets.OreMergesWithMud[id] || TileID.Sets.OreMergesWithMud[material] && TileID.Sets.Mud[id]) n[i] = material;
                }
            }
            if (material == 211) n.Replace(2,211);
            if (material == 2) n.Replace(211,2);
            for (int i=0; i<n.Length; i++) if (n[i] is 165 or 187 or 484 or 485) n[i] = -1;
            const int LargeFrameRowOffset = 90;
            // 坐标变体只选择图集帧，保留 reset 抽样写入的 TileFrameNumber。
            bool marbleBlock = caveHouseMarble && material == TileID.MarbleBlock;
            int variant = marbleBlock ? CaveHouseMarbleFrameVariants[y % 4, x % 3] : tile.TileFrameNumber;
            bool fourthMarbleFrame = marbleBlock && variant == 3;
            if (fourthMarbleFrame) variant = 2;
            (int fx,int fy,Edge edges) = LateFrameRules == null ? SelectFrame(n,material,variant,((x+y)&1)!=0) : SelectLateFrame(n,material,variant,((x+y)&1)!=0);
            if (fourthMarbleFrame) fy += LargeFrameRowOffset;
            edges |= _mergeEdges;
            _mergeEdges = edges;
            if (fx != oldX || fy != oldY)
            {
                Cell(x,y,true);
                tile.FrameX = (short)fx;
                tile.FrameY = (short)fy;
                if (!callerReframes && fx != oldX && fy != oldY && oldX >= 0 && oldY >= 0)
                {
                    if (++_reframeDepth < FrameDepthLimit)
                    {
                        if (frameLiquidReaction && !LateCaveFraming)
                        {
                            FrameJungleTile(x - 1, y);
                            FrameJungleTile(x + 1, y);
                            FrameJungleTile(x, y - 1);
                            FrameJungleTile(x, y + 1);
                        }
                        else
                        {
                            Frame(x - 1, y);
                            Frame(x + 1, y);
                            Frame(x, y - 1);
                            Frame(x, y + 1);
                        }
                    }
                    _reframeDepth--;
                }
            }
            _mergeEdges = edges;
            return edges;

            int StoneType(int type) => type is >= 63 and <= 68 || LateFrameRules != null && type is 130 or 131 or 566 ? 1 : type;
            bool Brick(int type) => frameLiquidReaction ? _settings.StructureRules.IsBrick((ushort)type) : type is 1 or 2 or 53 or 59 or 60 or 70 or 147 or 161 or 225 or 229;
            bool MergesDirt(int type) => frameLiquidReaction
                ? type >= 0 && _settings.StructureRules.MergesWithDirt((ushort)type)
                : type is 1 or 40 or 53 or 229 or 230 or 367 or 368;
            void TestMerge(Span<int> tiles,int type)
            {
                for (int i=0; i<tiles.Length; i++)
                {
                    if (tiles[i] != type) continue;
                    if (i >= 4 || (Frame(x + Neighbors[i].X, y + Neighbors[i].Y, frameLiquidReaction: frameLiquidReaction) & Opposite[i]) != 0) tiles[i] = material;
                }
            }
        }
    }
}
