using TerrariaInfiniteWorld.Core.Worldgen;

namespace TerrariaInfiniteWorld.Systems;

public sealed class RedirectedWorldgenProvider : IRedirectedWorldgenProvider
{
	private readonly RedirectedWorldgenPassPlanner _planner = new();

	public bool TryGenerate(RedirectedWorldgenContext context)
	{
		return _planner.HasCandidatePasses && context.GenerationRange.Width > 0;
	}

	public bool ShouldRunPass(string passName)
	{
		return _planner.ShouldRunInStrip(passName);
	}
}
