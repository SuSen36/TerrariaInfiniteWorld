using System;
using System.Collections.Generic;
using Terraria;
using Terraria.IO;
using Terraria.ModLoader;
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
	private readonly WorldGenConfiguration _configuration;
	private readonly int _seed;

	public MacroWorldgenHost(IReadOnlyList<GenPass> passes, int seed)
	{
		_passes = passes;
		_seed = seed;
		WorldGenConfiguration configuration = WorldGenConfiguration.FromEmbeddedPath("Terraria.GameContent.WorldBuilding.Configuration.json");
		WorldGen.Hooks.ProcessWorldGenConfig(ref configuration);
		_configuration = configuration;
		_adapters = new Dictionary<string, IWorldgenPassAdapter>(StringComparer.Ordinal)
		{
			["Terrain"] = new TerrainPass(seed)
		};
	}

	public bool CanGenerate => _passes.Count > 0;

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
			throw new InvalidOperationException("No world-generation passes are available for runtime macro generation.");
		}

		GenVars.configuration = _configuration;
		WorldGen._genRand = new UnifiedRandom(_seed);
		Main.rand = new UnifiedRandom(_seed);
		GenVars.structures = new StructureMap();
		GenVars.desertHiveHigh = Main.maxTilesY;
		GenVars.desertHiveLow = 0;
		GenVars.desertHiveLeft = Main.maxTilesX;
		GenVars.desertHiveRight = 0;
		GenVars.worldSurfaceLow = 0.0;
		GenVars.worldSurface = 0.0;
		GenVars.worldSurfaceHigh = 0.0;
		GenVars.rockLayerLow = 0.0;
		GenVars.rockLayer = 0.0;
		GenVars.rockLayerHigh = 0.0;
		GenVars.copper = 7;
		GenVars.iron = 6;
		GenVars.silver = 9;
		GenVars.gold = 8;
		GenVars.dungeonSide = 0;
		GenVars.jungleHut = (ushort)WorldGen.genRand.Next(5);
		GenVars.shellStartXLeft = 0;
		GenVars.shellStartYLeft = 0;
		GenVars.shellStartXRight = 0;
		GenVars.shellStartYRight = 0;
		GenVars.PyrX = null;
		GenVars.PyrY = null;
		GenVars.numPyr = 0;
		GenVars.jungleMinX = -1;
		GenVars.jungleMaxX = -1;
		GenVars.snowMinX = new int[Main.maxTilesY];
		GenVars.snowMaxX = new int[Main.maxTilesY];
		GenVars.snowTop = 0;
		GenVars.snowBottom = 0;
		GenVars.skyLakes = 1;
		if (Main.maxTilesX > 8000)
		{
			GenVars.skyLakes++;
		}

		if (Main.maxTilesX > 6000)
		{
			GenVars.skyLakes++;
		}

		GenVars.beachBordersWidth = 275;
		GenVars.beachSandRandomCenter = GenVars.beachBordersWidth + 5 + 40;
		GenVars.beachSandRandomWidthRange = 20;
		GenVars.beachSandDungeonExtraWidth = 40;
		GenVars.beachSandJungleExtraWidth = 20;
		GenVars.oceanWaterStartRandomMin = 220;
		GenVars.oceanWaterStartRandomMax = GenVars.oceanWaterStartRandomMin + 40;
		GenVars.oceanWaterForcedJungleLength = 275;
		GenVars.leftBeachEnd = 0;
		GenVars.rightBeachStart = 0;
		GenVars.evilBiomeBeachAvoidance = GenVars.beachSandRandomCenter + 60;
		GenVars.evilBiomeAvoidanceMidFixer = 50;
		GenVars.lakesBeachAvoidance = GenVars.beachSandRandomCenter + 20;
		GenVars.smallHolesBeachAvoidance = GenVars.beachSandRandomCenter + 20;
		GenVars.surfaceCavesBeachAvoidance = GenVars.beachSandRandomCenter + 20;
		GenVars.surfaceCavesBeachAvoidance2 = GenVars.beachSandRandomCenter + 20;
		GenVars.jungleOriginX = 0;
		GenVars.snowOriginLeft = 0;
		GenVars.snowOriginRight = 0;
		GenVars.logX = -1;
		GenVars.logY = -1;
		GenVars.dungeonLocation = 0;
		SystemLoader.PreWorldGen();

		GenerationProgress progress = new();
		foreach (GenPass pass in _passes)
		{
			if (!pass.Enabled || ShouldSkipAtRuntime(pass.Name))
			{
				continue;
			}

			WorldGen._genRand = new UnifiedRandom(_seed);
			Main.rand = new UnifiedRandom(_seed);
			GameConfiguration configuration = _configuration.GetPassConfiguration(pass.Name);
			#region debug-point D:runtime-pass-name
			ModContent.GetInstance<TerrariaInfiniteWorld>().Logger.Info($"[DEBUG] runtime-generation-stall pass={pass.Name}");
			#endregion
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
