using System;
using System.Collections.Generic;
using System.Reflection;
using Terraria;
using Terraria.ID;
using Terraria.Utilities;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Segments;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Systems;

internal sealed class VanillaSegmentEvilWorldgenApplier
{
	private const int WorldEdgeMargin = 220;
	private const int SurfaceProbeMargin = 70;
	private const int SurfaceProbeDepth = 170;
	private const int MinimumAnchorWidth = 8;

	private static readonly FieldInfo? HeartCountField = typeof(WorldGen).GetField("heartCount", BindingFlags.NonPublic | BindingFlags.Static);

	private readonly ChunkGeometry _geometry;
	private readonly VanillaSegmentSettings _settings;
	private readonly IVanillaSegmentEvilProvider _evilProvider;
	private readonly int _worldSeed;

	public VanillaSegmentEvilWorldgenApplier(ChunkGeometry geometry, VanillaSegmentSettings settings, IVanillaSegmentEvilProvider evilProvider, int worldSeed)
	{
		_geometry = geometry;
		_settings = settings;
		_evilProvider = evilProvider;
		_worldSeed = worldSeed;
	}

	public bool TryApply(ActiveWindow window, IReadOnlyCollection<ChunkCoord> generatedChunks, ISet<ChunkCoord> chunksToSave)
	{
		if (generatedChunks.Count == 0)
		{
			return false;
		}

		bool applied = false;
		foreach (long segmentIndex in EnumerateGeneratedSegments(generatedChunks))
		{
			if (TryApplySegment(window, segmentIndex))
			{
				applied = true;
				AddSegmentChunksToSave(window, segmentIndex, chunksToSave);
			}
		}

		return applied;
	}

	private bool TryApplySegment(ActiveWindow window, long segmentIndex)
	{
		VanillaSegmentEvil sourceEvil = _evilProvider.GetSegmentEvil(0);
		VanillaSegmentEvil targetEvil = _evilProvider.GetSegmentEvil(segmentIndex);
		if (segmentIndex == 0 || sourceEvil == targetEvil)
		{
			return false;
		}

		if (!TryGetVisibleCoreRange(window, segmentIndex, out long left, out long right))
		{
			return false;
		}

		List<EvilAnchor> anchors = FindAnchors(window, left, right, targetEvil);
		if (anchors.Count == 0)
		{
			return false;
		}

		int seed = VanillaSegmentSeed.Derive(_worldSeed, segmentIndex);
		using WorldgenState state = new(seed, targetEvil == VanillaSegmentEvil.Crimson);
		foreach (EvilAnchor anchor in anchors)
		{
			int anchorSeed = VanillaSegmentSeed.Derive(seed, anchor.GlobalX);
			state.Reseed(anchorSeed);
			if (targetEvil == VanillaSegmentEvil.Crimson)
			{
				ResetCrimsonHearts();
				WorldGen.CrimStart(anchor.LocalX, Math.Max(10, (int)Main.worldSurface - 10));
			}
			else
			{
				WorldGen.ChasmRunner(anchor.LocalX, FindSurface(anchor.LocalX), WorldGen.genRand.Next(150) + 150, makeOrb: true);
			}
		}

		ResetCrimsonHearts();
		return true;
	}

	private IEnumerable<long> EnumerateGeneratedSegments(IReadOnlyCollection<ChunkCoord> generatedChunks)
	{
		HashSet<long> segments = new();
		foreach (ChunkCoord coord in generatedChunks)
		{
			long startX = _geometry.GetChunkStartX(coord);
			long endX = startX + _geometry.Width - 1L;
			segments.Add(GetSegmentIndex(startX));
			segments.Add(GetSegmentIndex(endX));
		}

		return segments;
	}

	private List<EvilAnchor> FindAnchors(ActiveWindow window, long left, long right, VanillaSegmentEvil targetEvil)
	{
		List<EvilAnchor> anchors = new();
		long rangeStart = 0L;
		long rangeEnd = 0L;
		bool inRange = false;

		for (long globalX = left; globalX <= right; globalX++)
		{
			int localX = window.ToLocalX(globalX);
			bool hasEvil = localX >= WorldEdgeMargin && localX < window.Width - WorldEdgeMargin && ColumnHasEvil(localX, targetEvil);
			if (hasEvil)
			{
				if (!inRange)
				{
					rangeStart = globalX;
					inRange = true;
				}

				rangeEnd = globalX;
			}
			else if (inRange)
			{
				AddAnchor(window, anchors, rangeStart, rangeEnd);
				inRange = false;
			}
		}

		if (inRange)
		{
			AddAnchor(window, anchors, rangeStart, rangeEnd);
		}

		return anchors;
	}

	private static void AddAnchor(ActiveWindow window, List<EvilAnchor> anchors, long rangeStart, long rangeEnd)
	{
		if (rangeEnd - rangeStart + 1L < MinimumAnchorWidth)
		{
			return;
		}

		long globalX = rangeStart + (rangeEnd - rangeStart) / 2L;
		int localX = Math.Clamp(window.ToLocalX(globalX), WorldEdgeMargin, window.Width - WorldEdgeMargin - 1);
		anchors.Add(new EvilAnchor(localX, window.ToGlobalX(localX)));
	}

	private static bool ColumnHasEvil(int localX, VanillaSegmentEvil targetEvil)
	{
		int top = Math.Clamp((int)Main.worldSurface - SurfaceProbeMargin, 10, Main.maxTilesY - 10);
		int bottom = Math.Clamp((int)Main.worldSurface + SurfaceProbeDepth, top, Main.maxTilesY - 10);
		for (int y = top; y <= bottom; y++)
		{
			Tile tile = Main.tile[localX, y];
			if (IsEvilTile(tile, targetEvil) || IsEvilWall(tile.WallType, targetEvil))
			{
				return true;
			}
		}

		return false;
	}

	private static int FindSurface(int localX)
	{
		int y = Math.Clamp((int)Main.worldSurface - SurfaceProbeMargin, 10, Main.maxTilesY - 10);
		while (y < Main.maxTilesY - 10 && !WorldGen.SolidTile(localX, y))
		{
			y++;
		}

		return y;
	}

	private bool TryGetVisibleCoreRange(ActiveWindow window, long segmentIndex, out long left, out long right)
	{
		long segmentLeft = segmentIndex * (long)_settings.CoreWidth;
		long segmentRight = segmentLeft + _settings.CoreWidth - 1L;
		if (segmentLeft < window.OriginX || segmentRight >= window.RightExclusive)
		{
			left = 0L;
			right = 0L;
			return false;
		}

		left = segmentLeft;
		right = segmentRight;
		return true;
	}

	private void AddSegmentChunksToSave(ActiveWindow window, long segmentIndex, ISet<ChunkCoord> chunksToSave)
	{
		if (!TryGetVisibleCoreRange(window, segmentIndex, out long left, out long right))
		{
			return;
		}

		ChunkCoord topLeft = _geometry.GetChunkCoord(left, 0);
		ChunkCoord bottomRight = _geometry.GetChunkCoord(right, window.Height - 1);
		for (long x = topLeft.X; x <= bottomRight.X; x++)
		{
			for (int y = topLeft.Y; y <= bottomRight.Y; y++)
			{
				chunksToSave.Add(new ChunkCoord(x, y));
			}
		}
	}

	private long GetSegmentIndex(long globalX)
	{
		return ChunkGeometry.FloorDiv(globalX, _settings.CoreWidth);
	}

	private static bool IsEvilTile(Tile tile, VanillaSegmentEvil evil)
	{
		if (!tile.HasTile)
		{
			return false;
		}

		return evil == VanillaSegmentEvil.Corruption
			? tile.TileType is TileID.Ebonstone or TileID.CorruptGrass or TileID.CorruptPlants or TileID.CorruptThorns or TileID.Ebonsand or TileID.EbonstoneBrick or TileID.Ebonwood or TileID.CorruptIce or TileID.CorruptHardenedSand or TileID.CorruptSandstone or TileID.LesionBlock or TileID.CorruptVines or TileID.CorruptJungleGrass
			: tile.TileType is TileID.Crimstone or TileID.CrimsonGrass or TileID.CrimsonPlants or TileID.CrimsonThorns or TileID.Crimsand or TileID.CrimstoneBrick or TileID.Shadewood or TileID.FleshIce or TileID.CrimsonHardenedSand or TileID.CrimsonSandstone or TileID.FleshBlock or TileID.CrimsonVines or TileID.CrimsonJungleGrass;
	}

	private static bool IsEvilWall(ushort type, VanillaSegmentEvil evil)
	{
		return evil == VanillaSegmentEvil.Corruption
			? type is WallID.EbonstoneUnsafe or WallID.CorruptGrassUnsafe or WallID.CorruptionUnsafe1 or WallID.CorruptionUnsafe2 or WallID.CorruptionUnsafe3 or WallID.CorruptionUnsafe4 or WallID.CorruptHardenedSand or WallID.CorruptSandstone
			: type is WallID.CrimstoneUnsafe or WallID.CrimsonGrassUnsafe or WallID.CrimsonUnsafe1 or WallID.CrimsonUnsafe2 or WallID.CrimsonUnsafe3 or WallID.CrimsonUnsafe4 or WallID.CrimsonHardenedSand or WallID.CrimsonSandstone;
	}

	private static void ResetCrimsonHearts()
	{
		HeartCountField?.SetValue(null, 0);
	}

	private readonly record struct EvilAnchor(int LocalX, long GlobalX);

	private sealed class WorldgenState : IDisposable
	{
		private readonly int _lastSeed;
		private readonly int _genRandSeed;
		private readonly UnifiedRandom? _genRand;
		private readonly bool _crimson;

		public WorldgenState(int seed, bool crimson)
		{
			_lastSeed = WorldGen._lastSeed;
			_genRandSeed = WorldGen._genRandSeed;
			_genRand = WorldGen._genRand;
			_crimson = WorldGen.crimson;
			WorldGen.crimson = crimson;
			Reseed(seed);
		}

		public void Reseed(int seed)
		{
			WorldGen._lastSeed = seed;
			WorldGen._genRandSeed = -2;
			WorldGen._genRand = null;
			_ = WorldGen.genRand;
		}

		public void Dispose()
		{
			WorldGen._lastSeed = _lastSeed;
			WorldGen._genRandSeed = _genRandSeed;
			WorldGen._genRand = _genRand;
			WorldGen.crimson = _crimson;
		}
	}
}
