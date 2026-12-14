using System;
using Terraria;
using Terraria.ID;
using TerrariaInfiniteWorld.Core.Biomes;
using TerrariaInfiniteWorld.Core.World;
using static TerrariaInfiniteWorld.Core.World.RegionalTerrain;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Features;

/// <summary>
/// 原版 "Planting Trees"（AddGenPasses 顺序 #75，WorldGen.cs L14985）中 AddTrees 的普通树部分。
/// 帧布局逐字移植 WorldGen.GrowTree（L22563-23042）：树干/枝/冠全部是 type=5 的多帧 tile。
/// 每棵树的随机序列只由锚点 globalX 派生，形态是纯函数；相邻 chunk 重放同一锚点得到同一棵树，
/// 各自只写入落在本 chunk 的帧，因此 ±2 列的跨 chunk 树枝/树冠无缝。
/// 原版 genRand 是全局顺序流，这里以每树独立计数器哈希替代，Next 调用次序与原版逐行一致。
/// </summary>
public sealed partial class PlantingTreesPass : ChunkGenPass
{
	private const int SourceChunkReach = 1;
	private const int TreeHalfWidth = 2;
	private const int SkipSalt3 = 6100;
	private const int SkipSalt4 = 6101;
	private const int TreeRngSaltBase = 7000;
	private const int PalmRngSaltBase = 8000;
	private const int PalmDensitySegmentWidth = 1024;
	private const int PalmRollSalt = 6210;
	private const int PalmDensitySalt = 6211;

	private readonly int _regionalVersion;

	public PlantingTreesPass() : this(0)
	{
	}

	internal PlantingTreesPass(int regionalVersion)
		: base("Planting Trees", 1.5f,
			category: PassCategory.SurfaceDecoration,
			readScope: regionalVersion > 0 ? PassReadScope.GlobalLogicalWorld : PassReadScope.TargetPlusLocalNeighbor,
			writeScope: regionalVersion > 0 ? PassWriteScope.TargetChunkOnly : PassWriteScope.ClippedFromSourceEvents,
			randomMode: regionalVersion > 0 ? PassRandomMode.CoordinateSeeded : PassRandomMode.SourceEventSeeded)
	{
	    _regionalVersion = regionalVersion;
	}

	public override void Apply(ChunkGenContext ctx)
	{
		RegionalTerrain region = ctx.Region;
		int version = _regionalVersion;
		BatchField layer;
		lock (region.GenerationLock)
		{
			layer = region.GenerationInput(ctx, version);
			if (!layer.Published)
			{
				GeneratePlantingTrees(layer);
				layer.Publish();
			}
		}
		layer.Project(ctx);
	}

	private void ApplyLegacy(ChunkGenContext ctx)
	{
		long centerChunk = ctx.Coord.X;
		long firstColumnX = (centerChunk - SourceChunkReach) * ctx.Geometry.Width;
		long lastColumnX = (centerChunk + SourceChunkReach + 1) * ctx.Geometry.Width;
		for (long globalX = firstColumnX; globalX < lastColumnX; globalX++)
		{
			// 原版 AddTrees 列尾：Next(3)==0 跳一列、Next(4)==0 再跳一列
			if (ctx.Hash(globalX, SkipSalt3) % 3 == 0)
			{
				globalX++;
			}

			if (ctx.Hash(globalX, SkipSalt4) % 4 == 0)
			{
				globalX++;
			}

			if (globalX >= lastColumnX)
			{
				break;
			}

			BiomeType biome = ctx.BiomeStream.GetBiome(globalX);
			if (biome == BiomeType.Beach || biome == BiomeType.Ocean)
			{
				if (ctx.IsInChunkX(globalX))
				{
					TryPlantPalmAtColumn(ctx, globalX);
				}
			}
			else
			{
				TryPlantAtColumn(ctx, globalX);
			}
		}
	}

	private static void TryPlantAtColumn(ChunkGenContext ctx, long globalX)
	{
		int groundY = ResolveGroundY(ctx, globalX);
		if (groundY < 0)
		{
			return;
		}

		TreeRng rng = new(ctx, globalX, TreeRngSaltBase);
		ushort groundType = GroundType(ctx, globalX, groundY);
		if (groundType == TileID.Grass && rng.Next(20) == 0)
		{
			// 原版命中后走 GrowTreeWithSettings；此处该 Next(2) 不能省，它占位原版分支内的 rng 消耗
			rng.Next(2);
		}

		if (!CanGrowAt(ctx, globalX, groundY))
		{
			return;
		}

		int height = rng.Next(5, 17);
		int clearance = height + 4;
		if (groundType == TileID.JungleGrass)
		{
			clearance += 5;
		}

		if (!HasClearance(ctx, globalX, groundY, clearance))
		{
			return;
		}

		PlaceTree(ctx, ref rng, globalX, groundY, height);
	}

	private static int ResolveGroundY(ChunkGenContext ctx, long globalX)
	{
		if (ctx.IsInChunkX(globalX))
		{
			int localX = ctx.LocalX(globalX);
			int topY = ctx.TopNonAirY[localX];
			if (topY >= 0)
			{
				return topY;
			}
		}

		return ctx.TerrainProfile.GetSurfaceYInt(globalX);
	}

	private static ushort GroundType(ChunkGenContext ctx, long globalX, int groundY)
	{
		if (TryGetTile(ctx, globalX, groundY, out TileSnapshot tile))
		{
			return tile.HasTile ? tile.TileType : (ushort)0;
		}

		return BiomeGroundType(ctx.BiomeStream.GetBiome(globalX));
	}

	private static ushort BiomeGroundType(BiomeType biome)
	{
		return biome switch
		{
			BiomeType.Desert => TileID.Sand,
			BiomeType.Snow => TileID.SnowBlock,
			_ => TileID.Grass
		};
	}

	private static bool CanGrowAt(ChunkGenContext ctx, long globalX, int groundY)
	{
		if (HasLiquid(ctx, globalX - 1, groundY - 1) || HasLiquid(ctx, globalX, groundY - 1) || HasLiquid(ctx, globalX + 1, groundY - 1))
		{
			return false;
		}

		if (!IsFitGround(ctx, globalX, groundY))
		{
			return false;
		}

		if (WallAbove(ctx, globalX, groundY) != WallID.None)
		{
			return false;
		}

		return IsFitGround(ctx, globalX - 1, groundY) || IsFitGround(ctx, globalX + 1, groundY);
	}

	private static bool IsFitGround(ChunkGenContext ctx, long globalX, int y)
	{
		if (TryGetTile(ctx, globalX, y, out TileSnapshot tile))
		{
			return tile.HasTile && !tile.HalfBlock && tile.Slope == 0 && WorldGen.IsTileTypeFitForTree(tile.TileType);
		}

		int surfaceY = ctx.TerrainProfile.GetSurfaceYInt(globalX);
		return y == surfaceY && WorldGen.IsTileTypeFitForTree(BiomeGroundType(ctx.BiomeStream.GetBiome(globalX)));
	}

	private static bool HasLiquid(ChunkGenContext ctx, long globalX, int y)
	{
		if (TryGetTile(ctx, globalX, y, out TileSnapshot tile))
		{
			return tile.LiquidAmount > 0;
		}

		return false;
	}

	private static ushort WallAbove(ChunkGenContext ctx, long globalX, int groundY)
	{
		if (TryGetTile(ctx, globalX, groundY - 1, out TileSnapshot tile))
		{
			return tile.WallType;
		}

		return WallID.None;
	}

	private static bool HasClearance(ChunkGenContext ctx, long globalX, int groundY, int clearance)
	{
		return HasClearanceRect(ctx, globalX - TreeHalfWidth, globalX + TreeHalfWidth, groundY - clearance, groundY - 1);
	}

	private static bool HasClearanceRect(ChunkGenContext ctx, long x1, long x2, int y1, int y2)
	{
		for (long x = x1; x <= x2; x++)
		{
			for (int y = y1; y <= y2; y++)
			{
				if (!TryGetTile(ctx, x, y, out TileSnapshot tile))
				{
					continue;
				}

				if (tile.HasTile && tile.TileType != TileID.Vines)
				{
					return false;
				}
			}
		}

		return true;
	}

	private static void PlaceTree(ChunkGenContext ctx, ref TreeRng rng, long i, int j, int height)
	{
		bool branchBlockedLeft = false;
		bool branchBlockedRight = false;
		for (int k = j - height; k < j; k++)
		{
			PlaceTreeTile(ctx, i, k, 0, 0);
			// 原版每节先 frameNumber(Next(3))；快照不存该字段，但 Next 调用必须消耗以保持后续序列对齐
			rng.Next(3);
			int trunkVariant = rng.Next(3);
			int piece = rng.Next(10);
			if (k == j - 1 || k == j - height)
			{
				piece = 0;
			}

			while (((piece == 5 || piece == 7) && branchBlockedLeft) || ((piece == 6 || piece == 7) && branchBlockedRight))
			{
				piece = rng.Next(10);
			}

			branchBlockedLeft = false;
			branchBlockedRight = false;
			if (piece == 5 || piece == 7)
			{
				branchBlockedLeft = true;
			}

			if (piece == 6 || piece == 7)
			{
				branchBlockedRight = true;
			}

			switch (piece)
			{
				case 1:
					PlaceTreeTile(ctx, i, k, 0, 66 + trunkVariant * 22);
					break;
				case 2:
					PlaceTreeTile(ctx, i, k, 22, trunkVariant * 22);
					break;
				case 3:
					PlaceTreeTile(ctx, i, k, 44, 66 + trunkVariant * 22);
					break;
				case 4:
					PlaceTreeTile(ctx, i, k, 22, 66 + trunkVariant * 22);
					break;
			}

			if (piece == 5 || piece == 7)
			{
				int variant = rng.Next(3);
				if (rng.Next(3) < 2)
				{
					PlaceTreeTile(ctx, i - 1, k, 44, 198 + variant * 22);
				}
				else
				{
					PlaceTreeTile(ctx, i - 1, k, 66, variant * 22);
				}
			}

			if (piece == 6 || piece == 7)
			{
				int variant = rng.Next(3);
				if (rng.Next(3) < 2)
				{
					PlaceTreeTile(ctx, i + 1, k, 66, 198 + variant * 22);
				}
				else
				{
					PlaceTreeTile(ctx, i + 1, k, 88, 66 + variant * 22);
				}
			}
		}

		int crownStyle = rng.Next(3);
		if (!IsFitGround(ctx, i - 1, j))
		{
			if (crownStyle == 0)
			{
				crownStyle = 2;
			}

			if (crownStyle == 1)
			{
				crownStyle = 3;
			}
		}

		if (!IsFitGround(ctx, i + 1, j))
		{
			if (crownStyle == 0)
			{
				crownStyle = 1;
			}

			if (crownStyle == 2)
			{
				crownStyle = 3;
			}
		}

		if (IsFitGround(ctx, i - 1, j) && !IsFitGround(ctx, i + 1, j))
		{
			crownStyle = 2;
		}

		if (IsFitGround(ctx, i + 1, j) && !IsFitGround(ctx, i - 1, j))
		{
			crownStyle = 1;
		}

		if (crownStyle == 0 || crownStyle == 1)
		{
			int variant = rng.Next(3);
			PlaceTreeTile(ctx, i + 1, j - 1, 22, 132 + variant * 22);
		}

		if (crownStyle == 0 || crownStyle == 2)
		{
			int variant = rng.Next(3);
			PlaceTreeTile(ctx, i - 1, j - 1, 44, 132 + variant * 22);
		}

		int crownVariant = rng.Next(3);
		int trunkTopFrameX;
		switch (crownStyle)
		{
			case 0:
				trunkTopFrameX = 88;
				break;
			case 1:
				trunkTopFrameX = 0;
				break;
			default:
				trunkTopFrameX = 66;
				break;
		}

		PlaceTreeTile(ctx, i, j - 1, trunkTopFrameX, 132 + crownVariant * 22);
		if (rng.Next(13) != 0)
		{
			int topVariant = rng.Next(3);
			PlaceTreeTile(ctx, i, j - height, 22, 198 + topVariant * 22);
		}
		else
		{
			int topVariant = rng.Next(3);
			PlaceTreeTile(ctx, i, j - height, 0, 198 + topVariant * 22);
		}
	}

	private static void TryPlantPalmAtColumn(ChunkGenContext ctx, long globalX)
	{
		// 原版密度 num/num2 由 AddTrees 对左右海滩各取一次（0.1~0.45）；无限世界按 1024 列段派生，避免逐 chunk 跳变
		long segment = globalX / PalmDensitySegmentWidth;
		double density = 0.1 + (ctx.Hash(segment, PalmDensitySalt) % 100000) / 100000.0 * 0.35;
		if (ctx.Hash(globalX, PalmRollSalt) % 100000 >= (int)(density * 100000))
		{
			return;
		}

		int groundY = ResolveGroundY(ctx, globalX);
		if (groundY < 0 || !TryGetTile(ctx, globalX, groundY, out TileSnapshot ground))
		{
			return;
		}

		if (!ground.HasTile || ground.HalfBlock || ground.Slope != 0)
		{
			return;
		}

		if (ground.TileType != TileID.Sand && ground.TileType != TileID.Ebonsand && ground.TileType != TileID.Pearlsand && ground.TileType != TileID.Crimsand)
		{
			return;
		}

		if (WallAbove(ctx, globalX, groundY) != WallID.None || HasLiquid(ctx, globalX, groundY - 1))
		{
			return;
		}

		if (!HasClearanceRect(ctx, globalX, globalX, groundY - 2, groundY - 1))
		{
			return;
		}

		if (!HasClearanceRect(ctx, globalX - 1, globalX + 1, groundY - 30, groundY - 3))
		{
			return;
		}

		TreeRng rng = new(ctx, globalX, PalmRngSaltBase);
		int height = rng.Next(10, 21);
		int bend = rng.Next(-8, 9) * 2;
		int frameY = 0;
		for (int j = 0; j < height; j++)
		{
			int y = groundY - 1 - j;
			if (j == 0)
			{
				PlaceTreeTile(ctx, globalX, y, 66, 0, TileID.PalmTree);
				continue;
			}

			if (j == height - 1)
			{
				PlaceTreeTile(ctx, globalX, y, 22 * rng.Next(4, 7), frameY, TileID.PalmTree);
				continue;
			}

			if (frameY != bend)
			{
				double ratio = (double)j / height;
				if (ratio >= 0.25)
				{
					bool gate = ratio >= 0.5 || rng.Next(13) != 0;
					gate = gate && (ratio >= 0.7 || rng.Next(9) != 0);
					gate = gate && ratio < 0.95;
					if (gate)
					{
						rng.Next(5);
					}

					frameY += Math.Sign(bend) * 2;
				}
			}

			PlaceTreeTile(ctx, globalX, y, 22 * rng.Next(0, 3), frameY, TileID.PalmTree);
		}
	}

	private static void PlaceTreeTile(ChunkGenContext ctx, long globalX, int globalY, int frameX, int frameY, ushort tileType = TileID.Trees)
	{
		if (!ctx.IsInChunk(globalX, globalY))
		{
			return;
		}

		int localX = ctx.LocalX(globalX);
		int localY = ctx.LocalY(globalY);
		TileSnapshot tile = ctx.Chunk[localX, localY];
		tile.HasTile = true;
		tile.TileType = tileType;
		tile.FrameX = (short)frameX;
		tile.FrameY = (short)frameY;
		ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
	}

	private static bool TryGetTile(ChunkGenContext ctx, long globalX, int globalY, out TileSnapshot tile)
	{
		if (ctx.IsInChunk(globalX, globalY))
		{
			tile = ctx.Chunk[ctx.LocalX(globalX), ctx.LocalY(globalY)];
			return true;
		}

		tile = default;
		return false;
	}

	private struct TreeRng
	{
		private readonly ChunkGenContext _ctx;
		private readonly long _globalX;
		private readonly int _saltBase;
		private int _counter;

		public TreeRng(ChunkGenContext ctx, long globalX, int saltBase)
		{
			_ctx = ctx;
			_globalX = globalX;
			_saltBase = saltBase;
			_counter = 0;
		}

		public int Next(int maxExclusive)
		{
			if (maxExclusive <= 1)
			{
				if (maxExclusive == 1)
				{
					_counter++;
				}

				return 0;
			}

			int value = _ctx.Hash(_globalX, _saltBase + _counter) % maxExclusive;
			_counter++;
			return value;
		}

		public int Next(int minInclusive, int maxExclusive)
		{
			if (maxExclusive <= minInclusive)
			{
				return minInclusive;
			}

			return minInclusive + Next(maxExclusive - minInclusive);
		}
	}
}
