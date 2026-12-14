using System;
using System.Threading;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

namespace TerrariaInfiniteWorld.Core.World;

internal sealed partial class RegionalTerrain
{
    internal (GlobalTilePosition Entrance, GlobalTilePosition Routing, ushort CrackedType)? DungeonState { get; set; }

    internal GlobalTilePosition ReplayDungeonEntrance(ChunkGenContext ctx, CancellationToken cancellationToken)
    {
        // 回放只在独立区域上执行，复用 Dungeon 的真实地形前态和入口计算。
        ApplyBatch(ctx, ChunkGenerator.RegionalLakesVersion, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        BatchField lakes = RequireBatch(ChunkGenerator.RegionalLakesVersion);
        BatchField dungeon = new(this, ctx, lakes, ChunkGenerator.RegionalDungeonVersion);
        new DungeonPass.Generation(dungeon).GenerateDungeon(entranceOnly: true);
        return DungeonState?.Entrance ?? throw new InvalidOperationException("Dungeon replay did not produce an entrance.");
    }

    internal sealed partial class BatchField
    {
        internal ushort _crackedType;
    }
}
