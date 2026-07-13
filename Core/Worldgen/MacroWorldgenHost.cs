using System;
using System.Collections.Generic;
using Terraria;
using Terraria.IO;
using Terraria.Utilities;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.Worldgen.Passes;

namespace TerrariaInfiniteWorld.Core.Worldgen;

/// <summary>
/// Runs captured vanilla generation passes against the current finite Main.tile macro window.
/// No WorldGen coordinate redirection is installed; vanilla passes therefore observe local window coordinates.
/// </summary>
public sealed class MacroWorldgenHost
{
	private readonly IReadOnlyList<GenPass> _passes;
	private readonly Dictionary<string, IWorldgenPassAdapter> _adapters;
	private readonly int _seed;

	public MacroWorldgenHost(IReadOnlyList<GenPass> passes, int seed)
	{
		_passes = passes;
		_seed = seed;
		_adapters = new Dictionary<string, IWorldgenPassAdapter>(StringComparer.Ordinal)
		{
			["Terrain"] = new TerrainPass(seed)
		};
	}

	public bool CanGenerate => _passes.Count > 0 && GenVars.configuration != null;

	public bool TryApplyAdapter(string passName, ActiveWindow window, GenerationProgress progress, GameConfiguration configuration)
	{
		if (!_adapters.TryGetValue(passName, out IWorldgenPassAdapter? adapter))
		{
			return false;
		}

		adapter.Apply(window, progress, configuration);
		return true;
	}

	public void Generate(ActiveWindow window)
	{
		if (!CanGenerate)
		{
			throw new InvalidOperationException("Vanilla world-generation task configuration is unavailable for runtime macro generation.");
		}

		GenerationProgress progress = new();
		foreach (GenPass pass in _passes)
		{
			if (!pass.Enabled || ShouldSkipAtRuntime(pass.Name))
			{
				continue;
			}

			WorldGen._genRand = new UnifiedRandom(_seed);
			Main.rand = new UnifiedRandom(_seed);
			GameConfiguration configuration = GenVars.configuration.GetPassConfiguration(pass.Name);
			if (_adapters.TryGetValue(pass.Name, out IWorldgenPassAdapter? adapter))
			{
				adapter.Apply(window, progress, configuration);
			}
			else
			{
				pass.Apply(progress, configuration);
			}
		}
	}

	private static bool ShouldSkipAtRuntime(string passName)
	{
		return passName == "Spawn Point" || passName == "Guide";
	}
}
