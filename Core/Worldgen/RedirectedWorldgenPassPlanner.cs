using System.Collections.Generic;

namespace TerrariaInfiniteWorld.Core.Worldgen;

public sealed class RedirectedWorldgenPassPlanner
{
	private static readonly HashSet<string> StripSafeVanillaPasses = new()
	{
		"Reset",
		"Terrain",
		"Tunnels",
		"Mount Caves",
		"Dirt Wall Backgrounds",
		"Rocks In Dirt",
		"Dirt In Rocks",
		"Clay",
		"Small Holes",
		"Dirt Layer Caves",
		"Rock Layer Caves",
		"Surface Caves",
		"Grass"
	};

	public bool ShouldRunInStrip(string passName)
	{
		return StripSafeVanillaPasses.Contains(passName);
	}

	public bool HasCandidatePasses => StripSafeVanillaPasses.Count > 0;
}
