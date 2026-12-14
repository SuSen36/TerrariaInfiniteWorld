using System;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal abstract partial class RegionalTileField
    {
        protected LateDecorationInputs? LateFrameRules;

        private (int, int, Edge) SelectLateFrame(Span<int> neighbors, int material, int variant, bool odd)
        {
            bool moss = LateFrameRules!.Moss[material];
            bool mossBrick = TileID.Sets.tileMossBrick[material];
            bool grassFrame = moss || mossBrick || TileID.Sets.Grass[material] || TileID.Sets.GrassSpecial[material] || TileID.Sets.NeedsGrassFraming[material];
            int substrate = moss ? 1 : mossBrick ? 38 : TileID.Sets.GrassSpecial[material] ? 59 : TileID.Sets.NeedsGrassFramingDirt[material];
            for (int i = 0; i < neighbors.Length; i++)
            {
                int id = neighbors[i];
                if (id < 0) continue;
                if (material == 0 && (LateFrameRules.Moss[id] || TileID.Sets.tileMossBrick[id]) || material == 1 && LateFrameRules.Moss[id] || material == 38 && TileID.Sets.tileMossBrick[id] || (moss || mossBrick) && TileID.Sets.Dirt[id]) neighbors[i] = material;
                else if (grassFrame && id != material && !LateFrameRules.Solid[id]) neighbors[i] = -1;
                else if (material is 2 or 477 && id == 23 || material == 23 && id == 2) neighbors[i] = substrate;
            }
            return SelectFrame(neighbors, material, variant, odd, grassFrame ? substrate : null);
        }
    }
}
