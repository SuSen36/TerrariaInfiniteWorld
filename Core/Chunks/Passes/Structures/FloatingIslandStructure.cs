using System;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.Persistence;
using static TerrariaInfiniteWorld.Core.Chunks.Passes.Structures.StructureUtils;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 浮空岛结构本身。纯方块放置。
/// 精确复刻原版 WorldGen.CloudIsland()（原版 WorldGen.cs 第 72257 行）
/// 阶段: 云体 → 表面矿脉 → 底部镂空 → 二次矿脉 → 墙壁 → 水池 → 顶部装饰
/// 所有循环变量使用全局坐标，写 tile 时再转局部。
/// </summary>
public sealed class FloatingIslandStructure : IStructure
{
	public void Build(ChunkGenContext ctx, long originX, int originY, int seed, long chunkMinX, long chunkMaxX)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		int salt = 0;

		bool InChunk(long gx) => IsInChunkX(gx, chunkMinX, chunkMaxX);

		// ============ Phase 1: 云体主体 ============
		// 对应原版 CloudIsland Line 72302-72413

		double num = ctx.HashRange(seed, salt++, 100, 150);
		double num2 = num; // 对应原版 Line 72303: double num2 = num;
		double num3 = ctx.HashRange(seed, salt++, 20, 30);
		long num4 = originX; // 最左边界（全局 X）
		long num5 = originX; // 最右边界（全局 X）
		int num6 = ctx.MaxTilesY; // 记录云体顶部的 Y，初值必须与横坐标无关。
		int num7 = originY; // 最下边界（全局 Y）

		double valX = originX;
		double valY = originY;
		double val2X = ctx.HashRange(seed, salt++, -20, 21) * 0.2;
		while (val2X > -2.0 && val2X < 2.0)
			val2X = ctx.HashRange(seed, salt++, -20, 21) * 0.2;
		double val2Y = ctx.HashRange(seed, salt++, -20, -10) * 0.02;

		while (num > 0.0 && num3 > 0.0)
		{
			num -= ctx.Hash(seed, salt++) % 4;
			num3 -= 1.0;

			long num8 = (long)(valX - num * 0.5);
			long num9 = (long)(valX + num * 0.5);
			int num10 = (int)(valY - num * 0.5);
			int num11 = (int)(valY + num * 0.5);

			// 对应原版 Line 72331-72346: 限制到世界边界（这里用 Chunk 边界+大值替代，后续转局部再clamp）
			// 无限世界无 maxTilesX/Y，所以跳过边界 clamp（不写当前 Chunk 外的 tile 由 InChunk + 局部边界保证）

			num2 = num * ctx.HashRange(seed, salt++, 80, 120) * 0.01;
			double num12 = valY + 1.0;

			for (long k = num8; k < num9; k++)
			{
				if (!InChunk(k))
					continue;

				if (ctx.Hash(seed, salt++) % 2 == 0)
					num12 += ctx.HashRange(seed, salt++, -1, 2);

				if (num12 < valY)
					num12 = valY;
				if (num12 > valY + 2.0)
					num12 = valY + 2.0;

				for (int l = num10; l < num11; l++)
				{
					if (!((double)l > num12))
						continue;

					double num13 = Math.Abs((double)k - valX);
					double num14 = Math.Abs((double)l - valY) * 3.0;
					if (Math.Sqrt(num13 * num13 + num14 * num14) < num2 * 0.4)
					{
						// 追踪边界（全局坐标）
						if (k < num4) num4 = k;
						if (k > num5) num5 = k;
						if (l < num6) num6 = l;
						if (l > num7) num7 = l;

						int lx = (int)(k - ctx.ChunkStartX);
						int ly = l - ctx.ChunkStartY;
						SetTile(ctx, lx, ly, TileID.Cloud);
					}
				}
			}

			valX += val2X;
			val2X += ctx.HashRange(seed, salt++, -20, 21) * 0.05;
			if (val2X > 1.0) val2X = 1.0;
			if (val2X < -1.0) val2X = -1.0;
			if (val2Y > 0.2) val2Y = -0.2;
			if (val2Y < -0.2) val2Y = -0.2;
		}

		// ============ Phase 2: 表面矿脉（Cloud / RainCloud） ============
		// 对应原版 CloudIsland Line 72414-72447

		int num17_outer; // 对应原版 Line 72415: 外循环增量中使用本轮的 num17
		long num15 = num4;
		num15 += ctx.Hash(seed, salt++) % 5;
		while (num15 < num5)
		{
			int num16 = num7;
			// 原版 Line 72419-72422: 只在 (num15, num16) 没 active tile 时 num16--。
			// 与当前实现差别：原版没有 num15<num5 的外循环重复检查，也没有 num31<num6 的回退
			while (num16 >= num6)
			{
				if (!InChunk(num15))
					break;

				int lx15 = (int)(num15 - ctx.ChunkStartX);
				int ly16 = num16 - ctx.ChunkStartY;
				if (lx15 < 0 || lx15 >= w || ly16 < 0 || ly16 >= h || !ctx.Chunk[lx15, ly16].HasTile)
				{
					num16--;
					continue;
				}
				break;
			}
			if (num16 < num6)
			{
				// 没有找到 tile，按原版外循环增量推进
				num17_outer = ctx.HashRange(seed, salt++, 4, 8);
				num15 += ctx.HashRange(seed, salt++, num17_outer, (int)(num17_outer * 1.5));
				continue;
			}
			if (num15 >= num5)
				break;

			num16 += ctx.HashRange(seed, salt++, -3, 4);
			int num17 = ctx.HashRange(seed, salt++, 4, 8);
			int num18 = ctx.Hash(seed, salt++) % 4 == 0 ? TileID.RainCloud : TileID.Cloud;

			for (long m = num15 - num17; m <= num15 + num17; m++)
			{
				int lxm = (int)(m - ctx.ChunkStartX);
				if (lxm < 0 || lxm >= w)
					continue;
				for (int n = num16 - num17; n <= num16 + num17; n++)
				{
					// 原版 Line 72434: if (n > num6) — 严格大于 num6（只在云体顶部以下区域绘制矿脉）
					if (!(n > num6))
						continue;
					int lyn = n - ctx.ChunkStartY;
					if (lyn < 0 || lyn >= h)
						continue;

					double num19 = Math.Abs(m - num15);
					double num20 = Math.Abs(n - num16) * 2;
					if (Math.Sqrt(num19 * num19 + num20 * num20) < (double)(num17 + ctx.Hash(seed, salt++) % 2))
					{
						// 原版 Line 72440: active=true; type=num18; 可能覆盖其他类型（包括 RainCloud）
						SetTile(ctx, lxm, lyn, (ushort)num18);
					}
				}
			}
			num15 += ctx.HashRange(seed, salt++, num17, (int)(num17 * 1.5));
		}

		// ============ Phase 3: 底部镂空 ============
		// 对应原版 CloudIsland Line 72448-72531

		num = ctx.HashRange(seed, salt++, 80, 95);
		num2 = num; // 原版 Line 72449: num2 = num;
		num3 = ctx.HashRange(seed, salt++, 10, 15);
		valX = originX;
		valY = num6;
		val2X = ctx.HashRange(seed, salt++, -20, 21) * 0.2;
		while (val2X > -2.0 && val2X < 2.0)
			val2X = ctx.HashRange(seed, salt++, -20, 21) * 0.2;
		val2Y = ctx.HashRange(seed, salt++, -20, -10) * 0.02;

		while (num > 0.0 && num3 > 0.0)
		{
			num -= ctx.Hash(seed, salt++) % 4;
			num3 -= 1.0;

			long num21 = (long)(valX - num * 0.5);
			long num22 = (long)(valX + num * 0.5);
			int num23 = num6 - 1;
			int num24 = (int)(valY + num * 0.5);

			num2 = num * ctx.HashRange(seed, salt++, 80, 120) * 0.01;
			double num25 = valY + 1.0;

			for (long num26 = num21; num26 < num22; num26++)
			{
				if (!InChunk(num26))
					continue;

				if (ctx.Hash(seed, salt++) % 2 == 0)
					num25 += ctx.HashRange(seed, salt++, -1, 2);

				if (num25 < valY) num25 = valY;
				if (num25 > valY + 2.0) num25 = valY + 2.0;

				for (int num27 = num23; num27 < num24; num27++)
				{
					if (!((double)num27 > num25))
						continue;

					double num28 = Math.Abs((double)num26 - valX);
					double num29 = Math.Abs((double)num27 - valY) * 3.0;
					if (Math.Sqrt(num28 * num28 + num29 * num29) < num2 * 0.4)
					{
						int lx = (int)(num26 - ctx.ChunkStartX);
						int ly = num27 - ctx.ChunkStartY;
						if (lx < 0 || lx >= w || ly < 0 || ly >= h)
							continue;
						var tile = ctx.Chunk[lx, ly];
						if (tile.TileType == TileID.Cloud)
						{
							tile.TileType = 0; // 仅清空类型，保留 HasTile = true（对应原版只设 type=0，不移除 active）
							ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
						}
					}
				}
			}

			valX += val2X;
			val2X += ctx.HashRange(seed, salt++, -20, 21) * 0.05;
			if (val2X > 1.0) val2X = 1.0;
			if (val2X < -1.0) val2X = -1.0;
			if (val2Y > 0.2) val2Y = -0.2;
			if (val2Y < -0.2) val2Y = -0.2;
		}

		// ============ Phase 4: 二次表面矿脉（只补 Phase 3 镂空出来的 type=0 区域） ============
		// 对应原版 CloudIsland Line 72532-72570

		long num30 = num4;
		num30 += ctx.Hash(seed, salt++) % 5;
		while (num30 < num5)
		{
			int num31 = num7;
			// 原版 Line 72537: while ((!active || type!=0) && num30<num5) — num31<num6 回退写在循环体内
			while (num31 >= num6 && num30 < num5)
			{
				if (!InChunk(num30))
					break;
				int lx30 = (int)(num30 - ctx.ChunkStartX);
				int ly31 = num31 - ctx.ChunkStartY;
				if (lx30 < 0 || lx30 >= w || ly31 < 0 || ly31 >= h
					|| (!ctx.Chunk[lx30, ly31].HasTile || ctx.Chunk[lx30, ly31].TileType != 0))
				{
					num31--;
					if (num31 < num6)
					{
						num31 = num7;
						num30 += ctx.HashRange(seed, salt++, 1, 4);
					}
					continue;
				}
				break;
			}
			if (num30 >= num5)
				break;
			if (num31 < num6)
				continue; // 对应原版 Line 72546-72548: if (num30>=num5) continue;

			num31 += ctx.Hash(seed, salt++) % 4; // 原版 Line 72550: Next(0, 4) = Next(4)
			int num32 = ctx.HashRange(seed, salt++, 2, 5);
			ushort num33 = TileID.Cloud; // 原版 Line 72552: int num33 = 189;（ushort 以匹配 SetTile 类型）

			for (long num34 = num30 - num32; num34 <= num30 + num32; num34++)
			{
				int lx34 = (int)(num34 - ctx.ChunkStartX);
				if (lx34 < 0 || lx34 >= w)
					continue;
				for (int num35 = num31 - num32; num35 <= num31 + num32; num35++)
				{
					// 原版 Line 72557: if (num35 > num6) — 只在顶部以下
					if (!(num35 > num6))
						continue;
					int ly35 = num35 - ctx.ChunkStartY;
					if (ly35 < 0 || ly35 >= h)
						continue;

					double num36 = Math.Abs(num34 - num30);
					double num37 = Math.Abs(num35 - num31) * 2;
					if (Math.Sqrt(num36 * num36 + num37 * num37) < (double)num32)
					{
						// 原版 Line 72563: type = num33（不设 active=true，因为 Phase 3 只清 type，HasTile 仍为 true）
						SetTile(ctx, lx34, ly35, num33);
					}
				}
			}
			num30 += ctx.HashRange(seed, salt++, num32, (int)(num32 * 1.5));
		}

		// ============ Phase 5: 内部墙壁（完全封闭区域） ============
		// 对应原版 CloudIsland Line 72571-72592

		for (long num38 = num4 - 20; num38 <= num5 + 20; num38++)
		{
			int lx = (int)(num38 - ctx.ChunkStartX);
			if (lx < 0 || lx >= w)
				continue;
			for (int num39 = num6 - 20; num39 <= num7 + 20; num39++)
			{
				int ly = num39 - ctx.ChunkStartY;
				if (ly < 0 || ly >= h)
					continue;

				// 检查 8 邻域是否都有实心方块（原版：active()）
				bool flag = true;
				for (long num40 = num38 - 1; num40 <= num38 + 1 && flag; num40++)
				{
					for (int num41 = num39 - 1; num41 <= num39 + 1 && flag; num41++)
					{
						int nx = (int)(num40 - ctx.ChunkStartX);
						int ny = num41 - ctx.ChunkStartY;
						if (nx < 0 || nx >= w || ny < 0 || ny >= h || !ctx.Chunk[nx, ny].HasTile)
							flag = false;
					}
				}
				if (flag)
				{
					SetWall(ctx, lx, ly, WallID.Cloud);
				}
			}
		}

		// ============ Phase 6: 顶部水池 ============
		// 对应原版 CloudIsland Line 72593-72637

		for (long num42 = num4; num42 <= num5; num42++)
		{
			if (!InChunk(num42))
				continue;
			int lx42 = (int)(num42 - ctx.ChunkStartX);
			if (lx42 < 0 || lx42 >= w)
				continue;

			// 原版 Line 72596: 从 num6-10 向下找第一个 (x, y+1).active()==true 的位置
			int num43;
			for (num43 = num6 - 10; num43 < num7; num43++)
			{
				int ny = num43 + 1;
				int lny = ny - ctx.ChunkStartY;
				if (lny < 0 || lny >= h)
					continue;
				if (ctx.Chunk[lx42, lny].HasTile)
					break;
			}
			if (num43 >= num7)
				continue;
			{
				int lyBelow = num43 + 1;
				int llyBelow = lyBelow - ctx.ChunkStartY;
				if (llyBelow < 0 || llyBelow >= h || ctx.Chunk[lx42, llyBelow].TileType != TileID.Cloud)
					continue;
			}

			int ly43 = num43 - ctx.ChunkStartY;

			// --- 大水池分支（genRand.Next(10) == 0）---
			// 原版 Line 72603
			if (ctx.Hash(seed, salt++) % 10 == 0)
			{
				int num44 = ctx.HashRange(seed, salt++, 1, 3);
				for (long num45 = num42 - num44; num45 <= num42 + num44; num45++)
				{
					if (!InChunk(num45))
						continue;
					int px = (int)(num45 - ctx.ChunkStartX);
					if (px < 0 || px >= w)
						continue;

					// 第一层 y = num43
					int lyA = ly43;
					if (lyA >= 0 && lyA < h && ctx.Chunk[px, lyA].TileType == TileID.Cloud
						&& WillWaterStay(ctx, num45, num43))
					{
						RemoveTileForWater(ctx, px, lyA);
					}
					// 第二层 y = num43 + 1
					int lyB = ly43 + 1;
					if (lyB >= 0 && lyB < h && ctx.Chunk[px, lyB].TileType == TileID.Cloud
						&& WillWaterStay(ctx, num45, num43 + 1))
					{
						RemoveTileForWater(ctx, px, lyB);
					}
					// 第三层 y = num43 + 2，对应原版 Line 72622:
					//   if (num45 > num42 - num44 && num45 < num42 + 2 ...)
					//   注意：num45 是 long，num42 是 long，范围严格是开区间左 (num42-num44, num42+2)
					if (num45 > num42 - num44 && num45 < num42 + 2)
					{
						int lyC = ly43 + 2;
						if (lyC >= 0 && lyC < h && ctx.Chunk[px, lyC].TileType == TileID.Cloud
							&& WillWaterStay(ctx, num45, num43 + 2))
						{
							RemoveTileForWater(ctx, px, lyC);
						}
					}
				}
			}

			// --- 单格水池分支 ---
			// 原版 Line 72631-72634: if Next(5)==0 && WillWater(...) → liquid=255（不设 active=false）
			if (ctx.Hash(seed, salt++) % 5 == 0 && WillWaterStay(ctx, num42, num43))
			{
				if (ly43 >= 0 && ly43 < h)
				{
					var tile = ctx.Chunk[lx42, ly43];
					tile.LiquidAmount = 255;
					tile.LiquidKind = LiquidKind.Water;
					ctx.Chunk.SetTileWithoutDirty(lx42, ly43, tile);
				}
			}

			// --- 每列收尾：无条件 lava=false （原版 Line 72635）
			if (ly43 >= 0 && ly43 < h)
			{
				var tile = ctx.Chunk[lx42, ly43];
				if (tile.LiquidKind == LiquidKind.Lava)
					tile.LiquidKind = LiquidKind.Water;
				ctx.Chunk.SetTileWithoutDirty(lx42, ly43, tile);
			}
		}

		// ============ Phase 7: 顶部装饰（Cloud / RainCloud 团块 + 装饰水池） ============
		// 对应原版 CloudIsland Line 72638-72676

		int num46 = ctx.Hash(seed, salt++) % 4;
		for (int num47 = 0; num47 <= num46; num47++)
		{
			long num48 = (long)ctx.HashRange(seed, salt++, (int)(num4 - 5), (int)(num5 + 5));
			int num49 = num6 - ctx.HashRange(seed, salt++, 20, 40);
			int num50 = ctx.HashRange(seed, salt++, 4, 8);
			int num51 = ctx.Hash(seed, salt++) % 2 == 0 ? TileID.RainCloud : TileID.Cloud;

			for (long num52 = num48 - num50; num52 <= num48 + num50; num52++)
			{
				if (!InChunk(num52))
					continue;
				int lx = (int)(num52 - ctx.ChunkStartX);
				if (lx < 0 || lx >= w)
					continue;
				for (int num53 = num49 - num50; num53 <= num49 + num50; num53++)
				{
					int ly = num53 - ctx.ChunkStartY;
					if (ly < 0 || ly >= h)
						continue;

					double num54 = Math.Abs(num52 - num48);
					double num55 = Math.Abs(num53 - num49) * 2;
					if (Math.Sqrt(num54 * num54 + num55 * num55) < (double)(num50 + ctx.HashRange(seed, salt++, -1, 2)))
					{
						SetTile(ctx, lx, ly, (ushort)num51);
					}
				}
			}

			// 装饰团块顶部的水池
			// 原版 Line 72663-72674
			for (long num56 = num48 - num50 + 2; num56 <= num48 + num50 - 2; num56++)
			{
				if (!InChunk(num56))
					continue;
				int lx56 = (int)(num56 - ctx.ChunkStartX);
				if (lx56 < 0 || lx56 >= w)
					continue;

				// 原版 Line 72665-72668: 从 (num49 - num50) 向下找第一个 active tile
				int num57;
				for (num57 = num49 - num50; num57 < ctx.ChunkStartY + h; num57++)
				{
					int ly = num57 - ctx.ChunkStartY;
					if (ly < 0 || ly >= h)
						continue;
					if (ctx.Chunk[lx56, ly].HasTile)
						break;
				}
				if (num57 < ctx.ChunkStartY + h && WillWaterStay(ctx, num56, num57))
				{
					int ly57 = num57 - ctx.ChunkStartY;
					if (ly57 >= 0 && ly57 < h)
						RemoveTileForWater(ctx, lx56, ly57);
				}
			}
		}
	}

	/// <summary>
	/// 对应原版 WillWaterPlacedHereStayPut（原版 WorldGen.cs 第 72679 行）。
	/// 检查放置的水是否会留在原地：
	///   下方/左/右 = (active &amp;&amp; tileSolid &amp;&amp; !tileSolidTop) 或 liquid==byte.MaxValue
	/// 参数使用全局坐标 (gx, gy)，读取 Chunk 数据时再转局部。
	/// </summary>
	private static bool WillWaterStay(ChunkGenContext ctx, long gx, int gy)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;

		// 下方 (gx, gy+1)
		bool below = false;
		{
			int nx = (int)(gx - csx);
			int ny = (gy + 1) - csy;
			if (nx >= 0 && nx < w && ny >= 0 && ny < h)
			{
				var t = ctx.Chunk[nx, ny];
				bool solid = t.HasTile && Main.tileSolid[t.TileType] && !Main.tileSolidTop[t.TileType];
				bool fullLiquid = t.LiquidAmount == 255;
				below = solid || fullLiquid;
			}
		}

		// 左方 (gx-1, gy)
		bool left = false;
		{
			int nx = (int)(gx - 1 - csx);
			int ny = gy - csy;
			if (nx >= 0 && nx < w && ny >= 0 && ny < h)
			{
				var t = ctx.Chunk[nx, ny];
				bool solid = t.HasTile && Main.tileSolid[t.TileType] && !Main.tileSolidTop[t.TileType];
				bool fullLiquid = t.LiquidAmount == 255;
				left = solid || fullLiquid;
			}
		}

		// 右方 (gx+1, gy)
		bool right = false;
		{
			int nx = (int)(gx + 1 - csx);
			int ny = gy - csy;
			if (nx >= 0 && nx < w && ny >= 0 && ny < h)
			{
				var t = ctx.Chunk[nx, ny];
				bool solid = t.HasTile && Main.tileSolid[t.TileType] && !Main.tileSolidTop[t.TileType];
				bool fullLiquid = t.LiquidAmount == 255;
				right = solid || fullLiquid;
			}
		}

		return below && left && right;
	}

	/// <summary>
	/// 移除方块并注满水。
	/// 对应原版 Line 72610-72612: active=false, liquid=byte.MaxValue, lava=false。
	/// </summary>
	private static void RemoveTileForWater(ChunkGenContext ctx, int lx, int ly)
	{
		var tile = ctx.Chunk[lx, ly];
		tile.HasTile = false;
		tile.TileType = 0;
		tile.LiquidAmount = 255;
		tile.LiquidKind = LiquidKind.Water;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, tile);
	}

	private static readonly int[] OrderedSkyLoot = { ItemID.ShinyRedBalloon, ItemID.Starfury, ItemID.LuckyHorseshoe, ItemID.CelestialMagnet };
	private static int[] VanillaSkyLoot => new int[] { ItemID.Starfury, ItemID.RedRyder, ItemID.BreakerBlade, ItemID.Flamarang };

	/// <summary>
	/// 空岛房屋构建。对应原版 WorldGen.IslandHouse() (Line 73420-73734)。
	/// 输入：originX/Y = 空岛中心（原版 CloudIsland 的 i/j）。
	/// 房屋"落地 Y"通过在 originX + (width+2)*dir 列向下扫描 Cloud tile 命中来确定。
	/// </summary>
	public void BuildHouse(ChunkGenContext ctx, long originX, int originY, int seed, long chunkMinX, long chunkMaxX, int islandStyle, int? sharedFloor = null)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;

		// ---------- 原版 Line 73437-73449: 随机方向 + 尺寸 ----------
		int salt = 0;
		int dir = (ctx.Hash(originX, salt++) & 1) == 0 ? 1 : -1;
		int num2 = ctx.HashRange(originX, salt++, 7, 12);
		int num3 = ctx.HashRange(originX, salt++, 5, 7);

		// ---------- 原版 Line 73448-73458: 在 X = i + (width+2)*dir 列从上到下找第一个 active tile ----------
		long scanX = originX + (num2 + 2) * dir;
		int floorY = sharedFloor ?? -1;
		int scanStart = Math.Max(originY - 15, 0);
		int scanEnd = originY + 30;
		for (int k = scanStart; !sharedFloor.HasValue && k < scanEnd; k++)
		{
			if (TryReadActive(ctx, scanX, k, out bool active) && active)
			{
				floorY = k - 1;
				break;
			}
		}
		if (floorY < 0)
		{
			int approxRadius = ctx.HashRange(originX, salt++, 100, 150);
			floorY = originY + (int)(approxRadius * 0.4);
		}

		long iG = originX;
		int jG = floorY;

		// ---------- 原版 Line 73460-73500: 填外壳 Skyware Block (202) ----------
		long num4 = iG - num2 - 1;
		long num5 = iG + num2 + 1;
		int num6 = jG - num3 - 1;
		int num7 = jG + 2;

		for (long l = num4; l <= num5; l++)
		{
			if (l < chunkMinX || l >= chunkMaxX) continue;
			int lx = (int)(l - csx);
			if (lx < 0 || lx >= w) continue;
			for (int m = num6 - 1; m < num7 + 1; m++)
			{
				if (m == num6 - 1 && (l == num4 || l == num5))
					continue;
				int ly = m - csy;
				if (ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.HasTile = true;
				t.TileType = TileID.Sunplate;
				t.LiquidAmount = 0;
				t.LiquidKind = LiquidKind.Water;
				t.WallType = 0;
				t.HalfBlock = false;
				t.Slope = 0;
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}

		// ---------- 原版 Line 73501-73537: 挖内空间 + Skyware Wall(82) ----------
		long num4B = iG - num2;
		long num5B = iG + num2;
		int num6B = jG - num3;
		int num7B = jG + 1;

		for (long n = num4B; n <= num5B; n++)
		{
			if (n < chunkMinX || n >= chunkMaxX) continue;
			int lx = (int)(n - csx);
			if (lx < 0 || lx >= w) continue;
			for (int num8 = num6B; num8 < num7B; num8++)
			{
				if (num8 == num6B && (n == num4B || n == num5B))
					continue;
				int ly = num8 - csy;
				if (ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				if (t.WallType == 0)
				{
					t.HasTile = false;
					t.TileType = 0;
					t.WallType = WallID.DiscWall;
					ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
				}
			}
		}

		// ---------- 原版 Line 73538-73563: 开门洞 + 放门 ----------
		long num9 = iG + (num2 + 1) * dir;
		int num10 = jG;
		for (long num11 = num9 - 2; num11 <= num9 + 2; num11++)
		{
			if (num11 < chunkMinX || num11 >= chunkMaxX) continue;
			int lx = (int)(num11 - csx);
			if (lx < 0 || lx >= w) continue;
			for (int dy = 0; dy < 3; dy++)
			{
				int yy = num10 - dy;
				int ly = yy - csy;
				if (ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.HasTile = false;
				t.TileType = 0;
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}
		{
			long gx = num9;
			int gy = num10;
			if (gx >= chunkMinX && gx < chunkMaxX)
			{
				int lx = (int)(gx - csx);
				const int doorStyle = 9;
				short baseFrameX = (short)(doorStyle * 36);
				for (int dy = 0; dy < 3; dy++)
				{
					int yy = gy - dy;
					int ly = yy - csy;
					if (ly < 0 || ly >= h) continue;
					var t = ctx.Chunk[lx, ly];
					t.HasTile = true;
					t.TileType = TileID.ClosedDoor;
					t.FrameX = baseFrameX;
					t.FrameY = (short)(dy * 18);
					ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
				}
			}
		}

		// ---------- 原版 Line 73564-73579: 补反方向的侧柱 ----------
		long num9B = iG + (num2 + 1) * (-dir) - dir;
		if (num9B >= chunkMinX && num9B < chunkMaxX)
		{
			int lx = (int)(num9B - csx);
			if (lx >= 0 && lx < w)
			{
				for (int num12 = num6B; num12 <= num7B + 1; num12++)
				{
					int ly = num12 - csy;
					if (ly < 0 || ly >= h) continue;
					var t = ctx.Chunk[lx, ly];
					t.HasTile = true;
					t.TileType = TileID.Sunplate;
					t.LiquidAmount = 0;
					t.LiquidKind = LiquidKind.Water;
					t.WallType = 0;
					t.HalfBlock = false;
					t.Slope = 0;
					ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
				}
			}
		}

		// ---------- 原版 Line 73580-73608: 宝箱 + 天空战利品 ----------
		int lootRoll = ctx.Hash(originX, salt++) & 3;
		int ordinal = (seed >> 4) & 31;
		int chestItem = sharedFloor.HasValue ? OrderedSkyLoot[ordinal < OrderedSkyLoot.Length ? ordinal : lootRoll] : VanillaSkyLoot[lootRoll];
		long chestX = iG;
		int chestY = num10 - 3;
		int chestStyle = sharedFloor.HasValue && ctx.TerrainProfile.Regions!.Good ? 2 : 13;
		PlaceChest(ctx, chestX, chestY, TileID.Containers, chestStyle, chestItem, chunkMinX, chunkMaxX);

		// ---------- 原版 Line 73609-73635: islandStyle > 0 → 在空岛附近尝试放喷泉 ----------
		if (islandStyle > 0)
		{
			int attempts = 0;
			const int maxAttempts = 1000;
			while (attempts < maxAttempts)
			{
				attempts++;
				int offsetX = (int)ctx.HashRange(originX, salt++, 0, 101) - 50;
				int offsetY = (int)ctx.HashRange(originX, salt++, 0, 21);
				long fx = originX + offsetX;
				int fy = num10 + offsetY;
				if (!HasTile(ctx, fx, fy, chunkMinX, chunkMaxX))
				{
					PlaceFountain2x3(ctx, fx, fy, TileID.WaterFountain, islandStyle, chunkMinX, chunkMaxX);
					break;
				}
			}
		}

		// ---------- 原版 Line 73637-73663: 背景壁画 (Painting, wall=21) ----------
		long num17 = (sharedFloor.HasValue ? iG : (int)iG) - num2 / 2 + 1;
		long num18 = (sharedFloor.HasValue ? iG : (int)iG) + num2 / 2 - 1;
		int num19 = (num2 > 10) ? 2 : 1;
		int num20 = (num6B + num7B) / 2 - 1;

		for (long num21 = num17 - num19; num21 <= num17 + num19; num21++)
		{
			if (num21 < chunkMinX || num21 >= chunkMaxX) continue;
			int lx = (int)(num21 - csx);
			if (lx < 0 || lx >= w) continue;
			for (int num22 = num20 - 1; num22 <= num20 + 1; num22++)
			{
				int ly = num22 - csy;
				if (ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.WallType = WallID.Glass;
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}
		for (long num23 = num18 - num19; num23 <= num18 + num19; num23++)
		{
			if (num23 < chunkMinX || num23 >= chunkMaxX) continue;
			int lx = (int)(num23 - csx);
			if (lx < 0 || lx >= w) continue;
			for (int num24 = num20 - 1; num24 <= num20 + 1; num24++)
			{
				int ly = num24 - csy;
				if (ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.WallType = WallID.Glass;
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}

		// ---------- 原版 Line 73664-73709: Work Bench + 两把椅子 + 火把 ----------
		long num25 = iG + (num2 / 2 + 1) * (-dir);
		int tableY = num7B - 1;
		PlaceTableChair(ctx, num25, tableY, placeTable: true, tableStyle: 7, chairStyle: 10, chunkMinX, chunkMaxX);

		PlaceTorch(ctx, num4B + 1, num6B, ctx.HashRange(originX, salt++, 7, 10), chunkMinX, chunkMaxX);
		PlaceTorch(ctx, num5B - 1, num6B, ctx.HashRange(originX, salt++, 7, 10), chunkMinX, chunkMaxX);
		long torchX = (dir > 0) ? num4B : num5B;
		PlaceTorch(ctx, torchX, num6B + 1, ctx.HashRange(originX, salt++, 7, 10), chunkMinX, chunkMaxX);

		// ---------- 原版 Line 73710-73733: islandStyle==1 (Desert) → 空岛附近种 3~5 棵棕榈树 ----------
		if (islandStyle == 1)
		{
			int palmsRemaining = (int)ctx.HashRange(originX, salt++, 3, 6);
			int attempts = 0;
			const int maxAttempts = 1000;
			while (palmsRemaining > 0 && attempts < maxAttempts)
			{
				attempts++;
				int offsetX = (int)ctx.HashRange(originX, salt++, 0, 101) - 50;
				int offsetY = (int)ctx.HashRange(originX, salt++, 0, 31) - 10;
				long px = originX + offsetX;
				int py = num10 + offsetY;
				if (!HasTile(ctx, px, py, chunkMinX, chunkMaxX))
				{
					PlaceSimplifiedPalmTree(ctx, px, py + 1, chunkMinX, chunkMaxX);
					palmsRemaining--;
				}
			}
		}
	}

	private static bool TryReadActive(ChunkGenContext ctx, long gx, int gy, out bool active)
	{
		active = false;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int lx = (int)(gx - csx);
		int ly = gy - csy;
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h)
			return false;
		active = ctx.Chunk[lx, ly].HasTile;
		return true;
	}

	private static void PlaceChest(ChunkGenContext ctx, long gx, int gy, ushort tileType, int style, int itemId,
		long chunkMinX, long chunkMaxX)
	{
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;

		for (int dx = 0; dx < 2; dx++)
		{
			long x = gx + dx;
			if (x < chunkMinX || x >= chunkMaxX) continue;
			int lx = (int)(x - csx);
			if (lx < 0 || lx >= w) continue;
			for (int dy = 0; dy < 2; dy++)
			{
				int y = gy + dy;
				int ly = y - csy;
				if (ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.HasTile = true;
				t.TileType = tileType;
				t.FrameX = (short)(style * 36 + dx * 18);
				t.FrameY = (short)(dy * 18);
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}
		if (ctx.Chunk.GeneratorVersion >= ChunkGenerator.RegionalFloatingIslandsVersion && ctx.Geometry.GetChunkCoord(gx, gy) == ctx.Coord &&
			!ctx.Chunk.Chests.Exists(chest => chest.GlobalX == gx && chest.Y == gy))
		{
			StoredItem reward = new() { Tag = ItemIO.Save(new Item(itemId)) };
			ctx.Chunk.Chests.Add(new StoredChest { GlobalX = gx, Y = gy, Items = new[] { reward } });
		}
	}

	private static void PlaceTableChair(ChunkGenContext ctx, long gx, int gy,
		bool placeTable, int tableStyle, int chairStyle,
		long chunkMinX, long chunkMaxX)
	{
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		void SetOneTile(long x, int y, ushort type, int styleIdx, int frameXInStyle, int frameYInStyle)
		{
			if (x < chunkMinX || x >= chunkMaxX) return;
			int lx = (int)(x - csx);
			int ly = y - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = true;
			t.TileType = type;
			t.FrameX = (short)(styleIdx * 36 + frameXInStyle * 18);
			t.FrameY = (short)(frameYInStyle * 18);
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		void AddFrameX(long x, int y, short delta)
		{
			if (x < chunkMinX || x >= chunkMaxX) return;
			int lx = (int)(x - csx);
			int ly = y - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.FrameX = (short)(t.FrameX + delta);
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}

		if (placeTable)
		{
			// 原版 IslandHouse L74118: PlaceTile(..., 14, ..., 7) — tile type 14 = Tables，非 WorkBenches(18)
			SetOneTile(gx, gy, TileID.Tables, tableStyle, 0, 0);
			SetOneTile(gx + 1, gy, TileID.Tables, tableStyle, 1, 0);
		}
		SetOneTile(gx - 2, gy, TileID.Chairs, chairStyle, 0, 0);
		SetOneTile(gx - 2, gy - 1, TileID.Chairs, chairStyle, 0, 1);
		SetOneTile(gx + 2, gy, TileID.Chairs, chairStyle, 0, 0);
		SetOneTile(gx + 2, gy - 1, TileID.Chairs, chairStyle, 0, 1);
		AddFrameX(gx - 2, gy, 18);
		AddFrameX(gx - 2, gy - 1, 18);
	}

	private static void PlaceTorch(ChunkGenContext ctx, long gx, int gy, int style,
		long chunkMinX, long chunkMaxX)
	{
		if (gx < chunkMinX || gx >= chunkMaxX) return;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		int lx = (int)(gx - csx);
		int ly = gy - csy;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
		var t = ctx.Chunk[lx, ly];
		t.HasTile = true;
		// 原版 IslandHouse L74130: PlaceTile(..., 91, ..., Next(7,10)) — tile 91 = Banners（原版数值严格对齐）
		t.TileType = TileID.Banners;
		t.FrameX = (short)(style * 18);
		t.FrameY = 0;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
	}

	private static bool HasTile(ChunkGenContext ctx, long gx, int gy, long chunkMinX, long chunkMaxX)
	{
		if (gx < chunkMinX || gx >= chunkMaxX) return true;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		int lx = (int)(gx - csx);
		int ly = gy - csy;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h) return true;
		return ctx.Chunk[lx, ly].HasTile;
	}

	/// <summary>
	/// 对应原版 Place2xX (WorldGen.cs L36234)。type=207 时 num3=4，即 2 宽 × 4 高 WaterFountain 多 tile 占位。
	/// TileObject data: WaterFountain(207) width=2, Place2xX 分支 type==207 → num3=4 → 高度 4 行。
	/// </summary>
	private static void PlaceFountain2x3(ChunkGenContext ctx, long gx, int gy, ushort tileType, int style,
		long chunkMinX, long chunkMaxX)
	{
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		short baseFrameX = (short)(style * 36);
		for (int dx = 0; dx < 2; dx++)
		{
			long x = gx + dx;
			if (x < chunkMinX || x >= chunkMaxX) continue;
			int lx = (int)(x - csx);
			if (lx < 0 || lx >= w) continue;
			for (int dy = 0; dy < 4; dy++) // Place2xX: type==207 → num3=4 行高
			{
				int y = gy + dy;
				int ly = y - csy;
				if (ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.HasTile = true;
				t.TileType = tileType;
				t.FrameX = (short)(baseFrameX + dx * 18);
				t.FrameY = (short)(dy * 18);
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}
	}

	private static void PlaceSimplifiedPalmTree(ChunkGenContext ctx, long gx, int gy,
		long chunkMinX, long chunkMaxX)
	{
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		const int trunkHeight = 7;
		// 原版 GrowPalmTree L20097+ 全树统一写 tile.type = 323 (PalmTree)，树干/树冠通过 frame 区分，不再拆 PalmWood / PalmTreeLeaves
		for (int dy = 0; dy < trunkHeight; dy++)
		{
			int y = gy - dy;
			if (gx < chunkMinX || gx >= chunkMaxX) continue;
			int lx = (int)(gx - csx);
			int ly = y - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) continue;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = true;
			t.TileType = TileID.PalmTree;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		int canopyCenterY = gy - trunkHeight;
		for (int dx = -2; dx <= 2; dx++)
		{
			int rowHalfHeight = (Math.Abs(dx) == 2) ? 0 : 1;
			for (int dy = -rowHalfHeight; dy <= rowHalfHeight; dy++)
			{
				long x = gx + dx;
				int y = canopyCenterY + dy;
				if (x < chunkMinX || x >= chunkMaxX) continue;
				int lx = (int)(x - csx);
				int ly = y - csy;
				if (lx < 0 || lx >= w || ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.HasTile = true;
				t.TileType = TileID.PalmTree;
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}
	}
}
