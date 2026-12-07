using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;

namespace TerrariaInfiniteWorld.Core.Systems;

/// <summary>
/// Terraria.Tile ↔ TileSnapshot 双向转换适配器。
/// 处理液体类型映射和人体模型容器帧修正。
/// </summary>
internal static class TileSnapshotAdapter
{
	public static TileSnapshot Capture(Tile tile)
	{
		short frameX = tile.TileFrameX;
		if (ShouldUseVanillaContainerFrame(tile))
		{
			frameX %= 100;
		}

		return new TileSnapshot
		{
			HasTile = tile.HasTile,
			CheckingLiquid = tile.CheckingLiquid,
			SkipLiquid = tile.SkipLiquid,
			TileType = tile.TileType,
			WallType = tile.WallType,
			WallFrameBits = (ushort)(tile.WallFrameNumber | (tile.WallFrameX / 36 << 2) | (tile.WallFrameY / 36 << 6)),
			FrameX = frameX,
			TileFrameNumber = (byte)tile.TileFrameNumber,
			FrameY = tile.TileFrameY,
			TileColor = tile.TileColor,
			WallColor = tile.WallColor,
			LiquidAmount = tile.LiquidAmount,
			LiquidKind = GetLiquidKind(tile),
			Slope = (byte)tile.Slope,
			HalfBlock = tile.IsHalfBlock,
			WireRed = tile.RedWire,
			WireBlue = tile.BlueWire,
			WireGreen = tile.GreenWire,
			WireYellow = tile.YellowWire,
			Actuator = tile.HasActuator,
			Inactive = tile.IsActuated,
			InvisibleBlock = tile.IsTileInvisible,
			InvisibleWall = tile.IsWallInvisible,
			FullbrightBlock = tile.IsTileFullbright,
			FullbrightWall = tile.IsWallFullbright
		};
	}

	public static void Apply(Tile tile, TileSnapshot snapshot)
	{
		tile.ClearEverything();
		tile.HasTile = snapshot.HasTile;
		tile.CheckingLiquid = snapshot.CheckingLiquid;
		tile.SkipLiquid = snapshot.SkipLiquid;
		tile.TileType = snapshot.TileType;
		tile.WallType = snapshot.WallType;
		tile.WallFrameNumber = snapshot.WallFrameBits & 3;
		tile.WallFrameX = ((snapshot.WallFrameBits >> 2) & 15) * 36;
		tile.WallFrameY = ((snapshot.WallFrameBits >> 6) & 7) * 36;
		tile.TileFrameNumber = snapshot.TileFrameNumber;
		tile.TileFrameX = snapshot.FrameX;
		tile.TileFrameY = snapshot.FrameY;
		tile.TileColor = snapshot.TileColor;
		tile.WallColor = snapshot.WallColor;
		tile.LiquidAmount = snapshot.LiquidAmount;
		ApplyLiquidKind(tile, snapshot.LiquidKind);
		tile.BlockType = snapshot.HalfBlock ? BlockType.HalfBlock : (snapshot.Slope != 0 ? (BlockType)(snapshot.Slope + 1) : BlockType.Solid);
		tile.RedWire = snapshot.WireRed;
		tile.BlueWire = snapshot.WireBlue;
		tile.GreenWire = snapshot.WireGreen;
		tile.YellowWire = snapshot.WireYellow;
		tile.HasActuator = snapshot.Actuator;
		tile.IsActuated = snapshot.Inactive;
		tile.IsTileInvisible = snapshot.InvisibleBlock;
		tile.IsWallInvisible = snapshot.InvisibleWall;
		tile.IsTileFullbright = snapshot.FullbrightBlock;
		tile.IsWallFullbright = snapshot.FullbrightWall;
	}

	public static LiquidKind GetLiquidKind(Tile tile)
	{
		if (tile.LiquidAmount == 0 && tile.LiquidType == LiquidID.Water)
		{
			return LiquidKind.None;
		}

		return tile.LiquidType switch
		{
			LiquidID.Lava => LiquidKind.Lava,
			LiquidID.Honey => LiquidKind.Honey,
			LiquidID.Shimmer => LiquidKind.Shimmer,
			_ => LiquidKind.Water
		};
	}

	private static void ApplyLiquidKind(Tile tile, LiquidKind liquidKind)
	{
		tile.LiquidType = liquidKind switch
		{
			LiquidKind.Lava => LiquidID.Lava,
			LiquidKind.Honey => LiquidID.Honey,
			LiquidKind.Shimmer => LiquidID.Shimmer,
			_ => LiquidID.Water
		};
	}

	private static bool ShouldUseVanillaContainerFrame(Tile tile)
	{
		if (!tile.HasTile || (tile.TileType != TileID.Mannequin && tile.TileType != TileID.Womannequin))
		{
			return false;
		}

		int slot = tile.TileFrameX / 100;
		int position = tile.TileFrameY / 18;
		return HasModArmor(slot, position);
	}

	private static bool HasModArmor(int slot, int position)
	{
		return position switch
		{
			0 => slot >= ArmorIDs.Head.Count,
			1 => slot >= ArmorIDs.Body.Count,
			2 => slot >= ArmorIDs.Legs.Count,
			_ => false
		};
	}
}
