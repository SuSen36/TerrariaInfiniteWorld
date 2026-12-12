using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Terraria;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

public sealed partial class InfiniteWorldSystem
{
	private const string DungeonEntrancesKey = "dungeonEntrances";
	private DungeonEntranceIndex? _dungeonEntrances;
	private readonly HashSet<long> _requestedDungeonRegions = new();
	private CancellationTokenSource? _dungeonRecoveryCancellation;
	private Task<GlobalTilePosition?>? _dungeonRecovery;

	private void FinishDungeonRecovery()
	{
		if (_dungeonRecovery is { IsCompleted: true } recovery)
		{
			_dungeonRecovery = null;
			if (recovery.IsFaulted)
				Mod.Logger.Warn($"Could not recover the saved region's dungeon entrance: {recovery.Exception!.GetBaseException().Message}");
			ReconcileDungeonOldMan();
		}
	}

	private void ReadDungeonEntrances(TagCompound tag)
	{
		_dungeonEntrances = new(Main.maxTilesX, Main.maxTilesY);
		_visitedDungeonEntrances.Clear();
		if (tag.ContainsKey(DungeonEntrancesKey))
		{
			foreach (TagCompound entry in tag.GetList<TagCompound>(DungeonEntrancesKey))
			{
				GlobalTilePosition position = new(entry.GetLong("x"), entry.GetInt("y"));
				if (!entry.ContainsKey("x") || !entry.ContainsKey("y") || !_dungeonEntrances.Restore(position))
					Mod.Logger.Warn($"Ignoring invalid or conflicting dungeon entrance {position}.");
				else if (entry.GetBool("visited"))
					_visitedDungeonEntrances.Add(position);
			}
		}
		else if (Main.dungeonX > 0 && Main.dungeonX < Main.maxTilesX && Main.dungeonY > 0 && Main.dungeonY < Main.maxTilesY)
		{
			// 旧版只在建图时写入 .wld 的地牢坐标，即使保存时窗口已移到远区。
			ActiveWindow initial = CreateActiveWindow(0L, Main.maxTilesX, Main.maxTilesY);
			GlobalTilePosition initialEntrance = new(initial.ToGlobalX(Main.dungeonX), Main.dungeonY);
			_dungeonEntrances.Restore(initialEntrance);
			_visitedDungeonEntrances.Add(initialEntrance);
		}
	}

	private int CollectVisibleDungeonEntrances(List<GlobalTilePosition> visible)
	{
		visible.Clear();
		if (_window is ActiveWindow window && _dungeonEntrances != null && !UsesRemoteWindowState)
		{
			long? previousRegion = null;
			foreach (long? column in window.Columns)
			{
				if (!column.HasValue) continue;
				ChunkCoord top = new(column.Value, 0);
				long columnStart = _geometry.GetChunkStartX(top);
				long region = ChunkGeometry.FloorDiv(columnStart, window.Width);
				if (region == previousRegion) continue;
				previousRegion = region;
				if (_dungeonEntrances.TryGet(columnStart, out GlobalTilePosition known))
				{
					if (window.ContainsGlobal(known.X, known.Y) && !visible.Contains(known) && IsChunkGenerated(_geometry.GetChunkCoord(known.X, known.Y)))
						visible.Add(known);
				}
				else if (_terrainVersion >= ChunkGenerator.RegionalDungeonVersion && _generator is ChunkGenerator generator &&
					_dungeonRecovery == null && IsChunkGenerated(top) && _requestedDungeonRegions.Add(region))
				{
					_dungeonRecoveryCancellation ??= new();
					_dungeonRecovery = generator.RecoverDungeonEntranceAsync(columnStart, _dungeonRecoveryCancellation.Token);
				}
			}
		}
		return visible.Count;
	}
}
