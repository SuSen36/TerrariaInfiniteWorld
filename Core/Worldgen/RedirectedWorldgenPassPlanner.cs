namespace TerrariaInfiniteWorld.Core.Worldgen;

public sealed class RedirectedWorldgenPassPlanner
{
	public bool ShouldRunInStrip(string passName)
	{
		return !string.IsNullOrWhiteSpace(passName);
	}

	public bool HasCandidatePasses => true;
}
