using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal IEnumerable<(long X, int Y)> InitialChestOrder
    {
        get
        {
            foreach (BatchField field in _batch.OfType<BatchField>())
            {
                foreach ((int x, int y, _) in field.StructureChestOrder) yield return (x, y);
            }
        }
    }

    internal IReadOnlyList<(Rectangle Bounds, bool Protected)> InitialMicroStructures =>
        RequireBatch(ChunkGenerator.RegionalMicroBiomesVersion).MicroStructures;

    internal sealed partial class BatchField
    {
        internal readonly List<(int X, int Y, byte[][] Items)> StructureChestOrder = new();
        internal readonly HashSet<Point> MicroUpdatedChests = new();
        internal readonly List<(Rectangle Bounds, bool Protected)> MicroStructures = new();
    }
}
