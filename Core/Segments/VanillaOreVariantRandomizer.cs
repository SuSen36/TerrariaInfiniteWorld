using Terraria.ID;
using TerrariaInfiniteWorld.Core.Chunks;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Segments;

/// <summary>
/// Re-rolls vanilla ore alternates per global cell so copied template terrain does not repeat exactly.
/// </summary>
public sealed class VanillaOreVariantRandomizer
{
	private const int OreCellWidth = 64;
	private const int OreCellHeight = 48;

	private readonly int _worldSeed;

	public VanillaOreVariantRandomizer(int worldSeed)
	{
		_worldSeed = worldSeed;
	}

	public TileSnapshot Convert(TileSnapshot tile, long globalX, int y)
	{
		if (!tile.HasTile || !TryGetOrePair(tile.TileType, out ushort firstVariant, out ushort secondVariant, out int tier))
		{
			return tile;
		}

		tile.TileType = ChooseSecondVariant(globalX, y, tier) ? secondVariant : firstVariant;
		return tile;
	}

	private bool ChooseSecondVariant(long globalX, int y, int tier)
	{
		long cellX = ChunkGeometry.FloorDiv(globalX, OreCellWidth);
		int cellY = y / OreCellHeight;

		unchecked
		{
			long value = _worldSeed;
			value ^= cellX * -7046029254386353131L;
			value ^= (long)cellY * -4658895280553007687L;
			value ^= (long)tier * -7723592293110705685L;
			value = (value ^ (value >> 30)) * -4658895280553007687L;
			value = (value ^ (value >> 27)) * -7723592293110705685L;
			value ^= value >> 31;
			return (value & 1L) != 0;
		}
	}

	private static bool TryGetOrePair(ushort type, out ushort firstVariant, out ushort secondVariant, out int tier)
	{
		switch (type)
		{
			case TileID.Copper:
			case TileID.Tin:
				firstVariant = TileID.Copper;
				secondVariant = TileID.Tin;
				tier = 0;
				return true;
			case TileID.Iron:
			case TileID.Lead:
				firstVariant = TileID.Iron;
				secondVariant = TileID.Lead;
				tier = 1;
				return true;
			case TileID.Silver:
			case TileID.Tungsten:
				firstVariant = TileID.Silver;
				secondVariant = TileID.Tungsten;
				tier = 2;
				return true;
			case TileID.Gold:
			case TileID.Platinum:
				firstVariant = TileID.Gold;
				secondVariant = TileID.Platinum;
				tier = 3;
				return true;
			case TileID.Cobalt:
			case TileID.Palladium:
				firstVariant = TileID.Cobalt;
				secondVariant = TileID.Palladium;
				tier = 4;
				return true;
			case TileID.Mythril:
			case TileID.Orichalcum:
				firstVariant = TileID.Mythril;
				secondVariant = TileID.Orichalcum;
				tier = 5;
				return true;
			case TileID.Adamantite:
			case TileID.Titanium:
				firstVariant = TileID.Adamantite;
				secondVariant = TileID.Titanium;
				tier = 6;
				return true;
			default:
				firstVariant = 0;
				secondVariant = 0;
				tier = 0;
				return false;
		}
	}
}
