using Terraria;
using Terraria.Utilities;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

public sealed partial class RegionalStructureAdapter
{
    internal static void PublishFinalRandom(RegionalTerrain region)
    {
        UnifiedRandom generation = new(region.FinalSeed);
        long count = region.FinalGenerationSamples;
        for (long draw = 0; draw < count; draw++) generation.Next();
        UnifiedRandom main = new(region.FinalSeed);
        for (int draw = 0; draw < region.FinalMainRandomSamples; draw++) main.Next(6, 11);
        WorldGen._genRand = generation;
        Main.rand = main;
    }
}
