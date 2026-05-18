using System;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldWallOfFlesh : GlobalNPC
{
	public const int MaxMovementTiles = 6000;

	private bool _hasSpawnPosition;
	private long _spawnGlobalTileX;
	private bool _wasActiveBeforeAI;

	public override bool InstancePerEntity => true;

	public override bool AppliesToEntity(NPC entity, bool lateInstantiation)
	{
		return entity.type == NPCID.WallofFlesh;
	}

	public override bool PreAI(NPC npc)
	{
		InfiniteWorldSystem? system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system == null || !system.TryGetWindowOrigin(out long originX))
		{
			return true;
		}

		int localTileX = (int)(npc.Center.X / 16f);
		long globalTileX = originX + localTileX;

		if (!_hasSpawnPosition)
		{
			_spawnGlobalTileX = globalTileX;
			_hasSpawnPosition = true;
		}

		_wasActiveBeforeAI = npc.active;

		long distanceTiles = Math.Abs(globalTileX - _spawnGlobalTileX);
		if (distanceTiles >= MaxMovementTiles)
		{
			KillWallOfFlesh(npc);
			return false;
		}

		return true;
	}

	public override void PostAI(NPC npc)
	{
		if (!_hasSpawnPosition)
		{
			return;
		}

		if (_wasActiveBeforeAI && !npc.active)
		{
			npc.active = true;
		}
	}

	private static void KillWallOfFlesh(NPC npc)
	{
		npc.life = 0;

		if (Main.netMode != NetmodeID.MultiplayerClient)
		{
			npc.checkDead();
		}

		for (int i = 0; i < Main.maxPlayers; i++)
		{
			Player player = Main.player[i];
			if (player.active && !player.dead && player.position.Y > Main.UnderworldLayer * 16)
			{
				player.AddBuff(BuffID.Horrified, 600);
				player.KillMe(PlayerDeathReason.ByOther(12), 1000.0, 0);
			}
		}

		npc.active = false;

		if (Main.netMode != NetmodeID.MultiplayerClient)
		{
			NetMessage.SendData(MessageID.DamageNPC, -1, -1, null, npc.whoAmI, -1f);
		}
	}
}
