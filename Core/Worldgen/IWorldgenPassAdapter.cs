using Terraria.IO;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Worldgen;

public interface IWorldgenPassAdapter
{
	string PassName { get; }

	void Apply(ActiveWindow window, GenerationProgress progress, GameConfiguration configuration);
}