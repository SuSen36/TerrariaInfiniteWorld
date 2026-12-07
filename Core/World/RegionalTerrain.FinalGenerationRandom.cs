using System;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    private FinalGenerationRandom? _exitRandom;
    internal int FinalSeed => _regionSeed;
    internal long FinalGenerationSamples => (_exitRandom ?? throw new InvalidOperationException("Missing final world generation random state.")).Samples;

    // 母本每项重置两条流。记录最后一项的原始抽数，初窗发布时即可还原独立的引擎状态。
    private sealed class FinalGenerationRandom(int seed) : Random(seed)
    {
        internal long Samples { get; private set; }

        public override int Next()
        {
            int value = base.Next();
            Samples++;
            return value;
        }

        public override int Next(int maxValue)
        {
            int value = base.Next(maxValue);
            Samples++;
            return value;
        }

        public override int Next(int minValue, int maxValue)
        {
            int value = base.Next(minValue, maxValue);
            Samples += (long)maxValue - minValue > int.MaxValue ? 2 : 1;
            return value;
        }

        public override double NextDouble()
        {
            double value = base.NextDouble();
            Samples++;
            return value;
        }

        public override void NextBytes(byte[] buffer)
        {
            base.NextBytes(buffer);
            Samples += buffer.Length;
        }
    }
}
