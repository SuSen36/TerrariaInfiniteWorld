using System;
using System.Collections.Generic;
using System.Reflection;
using Terraria;
using Terraria.ModLoader;
using Terraria.Utilities;
using Terraria.WorldBuilding;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.Worldgen;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 重定向世界生成提供者。在新 segment 范围内重新执行筛选后的原版 GenPass，
/// 使用 tile guard 保护可写区域外的图格不被修改。
/// </summary>
// TODO: 每次 TryGenerate 都调用 BuildPasses 重建 pass 列表，可缓存
public sealed class RedirectedWorldgenProvider : IRedirectedWorldgenProvider
{
	private static readonly MethodInfo? ResetPassMethod = typeof(GenPass).GetMethod("Reset", BindingFlags.Instance | BindingFlags.NonPublic);
	private static readonly FieldInfo? SkipFramingDuringGenField = typeof(WorldGen).GetField("skipFramingDuringGen", BindingFlags.Static | BindingFlags.NonPublic);

	private readonly RedirectedWorldgenPassPlanner _planner = new();

	public bool TryGenerate(RedirectedWorldgenContext context)
	{
		if (!_planner.HasCandidatePasses || context.GenerationRange.Width <= 0)
		{
			return false;
		}

		List<GenPass> passes = BuildPasses(out double totalWeight);
		passes.RemoveAll(pass => !_planner.ShouldRunInStrip(pass.Name));
		if (passes.Count == 0)
		{
			return false;
		}

		int seed = VanillaSegmentSeed.Derive(context.WorldSeed, context.SegmentIndex);
		using WorldgenState state = new(seed, context.TargetEvil == VanillaSegmentEvil.Crimson);
		RedirectedWorldgenTileGuard guard = new(context);
		GenerationProgress progress = new()
		{
			TotalWeight = totalWeight
		};

		WorldGenerator.CurrentGenerationProgress = progress;
		try
		{
			foreach (GenPass pass in passes)
			{
				RunPass(pass, context, state, guard, progress);
			}
		}
		finally
		{
			WorldGenerator.CurrentGenerationProgress = null;
		}

		return true;
	}

	public bool ShouldRunPass(string passName)
	{
		return _planner.ShouldRunInStrip(passName);
	}

	private static List<GenPass> BuildPasses(out double totalWeight)
	{
		EnsureWorldGenConfiguration();
		List<GenPass> passes = new();
		totalWeight = 0.0;
		foreach (GenPass pass in WorldGen.VanillaGenPasses.Values)
		{
			passes.Add(pass);
			totalWeight += pass.Weight;
		}

		SystemLoader.ModifyWorldGenTasks(passes, ref totalWeight);
		return passes;
	}

	private static void EnsureWorldGenConfiguration()
	{
		if (GenVars.configuration == null)
		{
			GenVars.configuration = WorldGenConfiguration.FromEmbeddedPath("Terraria.GameContent.WorldBuilding.Configuration.json");
			WorldGen.Hooks.ProcessWorldGenConfig(ref GenVars.configuration);
		}

		GenVars.structures ??= new StructureMap();
	}

	private static void RunPass(GenPass pass, RedirectedWorldgenContext context, WorldgenState state, RedirectedWorldgenTileGuard guard, GenerationProgress progress)
	{
		int passSeed = DerivePassSeed(context, pass.Name);
		ResetPassMethod?.Invoke(pass, null);
		state.Reseed(passSeed);
		guard.CaptureProtectedTiles();
		progress.Start(pass.Weight);
		try
		{
			pass.Apply(progress, GenVars.configuration.GetPassConfiguration(pass.Name));
		}
		finally
		{
			progress.End();
			guard.RestoreProtectedTiles();
		}
	}

	private static int DerivePassSeed(RedirectedWorldgenContext context, string passName)
	{
		unchecked
		{
			int hash = 17;
			foreach (char c in passName)
			{
				hash = hash * 31 + c;
			}

			long key = ((long)hash << 32) ^ context.SegmentIndex;
			return VanillaSegmentSeed.Derive(context.WorldSeed, key);
		}
	}

	private sealed class RedirectedWorldgenTileGuard
	{
		private readonly RedirectedWorldgenContext _context;
		private TileSnapshot[,]? _leftTiles;
		private TileSnapshot[,]? _rightTiles;

		public RedirectedWorldgenTileGuard(RedirectedWorldgenContext context)
		{
			_context = context;
		}

		public void CaptureProtectedTiles()
		{
			_leftTiles = CaptureColumns(0, _context.WritableLeftLocalX - 1);
			_rightTiles = CaptureColumns(_context.WritableRightLocalX + 1, _context.WindowWidth - 1);
		}

		public void RestoreProtectedTiles()
		{
			RestoreColumns(0, _leftTiles);
			RestoreColumns(_context.WritableRightLocalX + 1, _rightTiles);
			_leftTiles = null;
			_rightTiles = null;
		}

		private TileSnapshot[,]? CaptureColumns(int left, int right)
		{
			if (left > right)
			{
				return null;
			}

			TileSnapshot[,] tiles = new TileSnapshot[right - left + 1, _context.WorldHeight];
			for (int x = left; x <= right; x++)
			{
				for (int y = 0; y < _context.WorldHeight; y++)
				{
					tiles[x - left, y] = TileSnapshotAdapter.Capture(Main.tile[x, y]);
				}
			}

			return tiles;
		}

		private static void RestoreColumns(int left, TileSnapshot[,]? tiles)
		{
			if (tiles == null)
			{
				return;
			}

			int width = tiles.GetLength(0);
			int height = tiles.GetLength(1);
			for (int x = 0; x < width; x++)
			{
				for (int y = 0; y < height; y++)
				{
					TileSnapshotAdapter.Apply(Main.tile[left + x, y], tiles[x, y]);
				}
			}
		}
	}

	private sealed class WorldgenState : IDisposable
	{
		private readonly int _lastSeed;
		private readonly int _genRandSeed;
		private readonly UnifiedRandom? _genRand;
		private readonly UnifiedRandom? _mainRand;
		private readonly bool _crimson;
		private readonly bool _generatingWorld;
		private readonly bool _noTileActions;
		private readonly bool _skipFramingDuringGen;

		public WorldgenState(int seed, bool crimson)
		{
			_lastSeed = WorldGen._lastSeed;
			_genRandSeed = WorldGen._genRandSeed;
			_genRand = WorldGen._genRand;
			_mainRand = Main.rand;
			_crimson = WorldGen.crimson;
			_generatingWorld = WorldGen.generatingWorld;
			_noTileActions = WorldGen.noTileActions;
			_skipFramingDuringGen = (bool?)SkipFramingDuringGenField?.GetValue(null) ?? false;
			WorldGen.crimson = crimson;
			WorldGen.generatingWorld = true;
			WorldGen.noTileActions = true;
			SkipFramingDuringGenField?.SetValue(null, true);
			Reseed(seed);
		}

		public void Reseed(int seed)
		{
			WorldGen._lastSeed = seed;
			WorldGen._genRandSeed = -2;
			WorldGen._genRand = null;
			_ = WorldGen.genRand;
			Main.rand = new UnifiedRandom(seed);
		}

		public void Dispose()
		{
			WorldGen._lastSeed = _lastSeed;
			WorldGen._genRandSeed = _genRandSeed;
			WorldGen._genRand = _genRand;
			Main.rand = _mainRand;
			WorldGen.crimson = _crimson;
			WorldGen.generatingWorld = _generatingWorld;
			WorldGen.noTileActions = _noTileActions;
			SkipFramingDuringGenField?.SetValue(null, _skipFramingDuringGen);
		}
	}
}
