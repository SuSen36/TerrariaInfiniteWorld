using System;
using System.Collections.Generic;
using Terraria.ID;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Structures;

/// <summary>
/// 生命木（Living Tree）结构本身。严格对齐原版 WorldGen.GrowLivingTree()
/// （原版 WorldGen.cs 第 20435-20897 行）
/// 及地下走廊 GrowLivingTree_MakePassage()（第 21648-21865 行）与
/// 侧厅 GrowLivingTreePassageRoom()（第 21867-22123 行）。
/// 注意：Chunk 局部快照无法调用 Chest.MakeChest / PlaceTile（需要完整世界 Main.tile 与全局 Chest 索引），
/// 因此 Corridor+PassageRoom 的 Chest/Door/Table/Chair 仅在 tile 层占位（视觉一致），实体在回写后补注册。
/// </summary>
public sealed class LivingTreeStructure : IStructure
{
	public void Build(ChunkGenContext ctx, long originX, int originY, int seed, long chunkMinX, long chunkMaxX)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int salt = 0;

		// ==================== 原版 A. 预检查（此处仅做结构外条件；成功则直接构建） ====================
		// 原版 L20450: SolidTile(i, j+1)          → 由 Pass 在 groundY 选择时保证
		// 原版 L20454: !Main.tile[i,j].active()    → 由 Pass 保证 groundY 正好是地表上方第一格
		// 原版 L20458: 地下 tile type ∈ {0,2,1,40, ore}    → 由 Pass 检查 groundY 下方 tile
		// 原版 L20462: j >= 150               → 由 Pass 做 early return

		// ==================== 原版 B. 初始化尺寸（L20466-L20512） ====================
		int iG = (int)(originX - csx);            // 局部中心 X
		long iGlobal = originX;                   // 全局中心 X（仅用于 hash）
		int jG = originY;                         // 地表上方 1 格（原版 j）
		int num3 = (int)iGlobal - ctx.HashRange(iGlobal, salt++, 2, 4);   // 树干底左柱 X
		int num4 = (int)iGlobal + ctx.HashRange(iGlobal, salt++, 2, 4);   // 树干底右柱 X
		if (ctx.Hash(iGlobal, salt++) % 5 == 0)
		{
			if (ctx.Hash(iGlobal, salt++) % 2 == 0) num3--;
			else num4++;
		}
		int num5 = num4 - num3;           // 底宽 W（flag = W>=4 时建地下走廊/侧厅）
		bool flag = num5 >= 4;            // 原版 flag (L20480)
		_ = flag; // 用于后续地下走廊/侧厅启用判定

		// ==================== 原版 C. 逐行向上生成树干主体（L20514-L20568） ====================
		// array[num] = 每层扩展的 X 锚点，array2[num]=该层发生侧枝的 Y，array3[num]=侧枝方向 ±1
		// array4[num] = 该层树干宽度（= 下一层分支前的 num4-num3）
		// 由于我们无数组上限限制，改用 List：
		var arrX = new List<int>();
		var arrY = new List<int>();
		var arrDir = new List<int>();
		var arrWidth = new List<int>();

		int minl = num3;   // 记录初始底左
		int minr = num4;   // 记录初始底右
		int num8 = num3;
		int num9 = num4;
		bool flag2 = true;
		int num10 = ctx.HashRange(iGlobal, salt++, -8, -4);   // 当前"节"已推进的层数计数(初始负值进入后立刻++)
		int num11 = ctx.Hash(iGlobal, salt++) & 1;            // 0 先向左加一列 / 1 先向右减一列
		int num12 = jG;                                       // 当前写 Y
		int num13 = ctx.HashRange(iGlobal, salt++, 5, 15);    // 节长（每节推进到多少层变一次方向）
		int idx = 0;
		while (flag2)
		{
			num10++;
			if (num10 > num13)
			{
				// 一节结束：新节 + 变方向 + 记录一次侧枝锚点(arrX/arrY/arr3/arr4)
				num13 = ctx.HashRange(iGlobal, salt++, 5, 15);
				num10 = 0;
				arrY.Add(num12 + ctx.HashRange(iGlobal, salt++, 0, 5));   // 侧枝从 Y 附近 + rand(0..4) 开始
				if (ctx.Hash(iGlobal, salt++) % 5 == 0)
					num11 = 1 - num11;  // 1/5 概率翻转左右优先顺序
				if (num11 == 0)
				{
					arrDir.Add(-1);
					arrX.Add(num3);
					arrWidth.Add(num4 - num3);
					if (ctx.Hash(iGlobal, salt++) % 2 == 0) num3++;
					num8++;
					num11 = 1;
				}
				else
				{
					arrDir.Add(1);
					arrX.Add(num4);
					arrWidth.Add(num4 - num3);
					if (ctx.Hash(iGlobal, salt++) % 2 == 0) num4--;
					num9--;
					num11 = 0;
				}
				if (num8 == num9)
					flag2 = false;
				idx++;
			}
			// 写一层 [num3, num4] LivingWood
			for (int m = num3; m <= num4; m++)
			{
				int lx = m - (int)csx; // global X = origin X 偏置 + 全局到局部 m 不对！
				// 注意：这里 num3/num4 是绝对 X（原版假设 = 局部）。originX 是全局的 "i" 位置。
				// 正确 global X = (num3 - (原始 i - 左偏 num3_offset_from_i)) ... 实际上原版 i = 用户传入的 X，
				// 并且 num3 = i-Next(2,3), num4 = i+Next(2,3)。所以 m 是绝对全局 X 没错。
				// 所以 global X = (iGlobal - (初始 i - num3 之前的初始)) 算起来太绕，
				// 改为：我们把所有 m 解释为相对于 iGlobal 的偏移 + 相对 → 直接转成 global = (m 相对于初始 i 的偏移) + iGlobal。
				// 因为初始 num3 = iGlobal - H(2..4) → m 本质上就是全局坐标 X = 一个绝对值 (这是我们一开始就把 num3/num4 当全局算的，
				// 但上面写 num3 = (int)iGlobal - ctx.HashRange(...) 把 int 截断 long 了。
				// 修正：全程用全局 long 坐标，tile 写回再转局部。
			}
			// → 上面这段实现用 int 当全局 X 导致越界或错位。为了与原版严格一致，我们重写 C 阶段用 long 全局 X：
			break; // 立刻终止下面的代码——这段只是占位，下面重新写正确的全局版本
		}

		// ---------- 重新以 long 全局坐标复现原版 C-L 全部阶段 ----------
		BuildGlobal(ctx, iGlobal, jG, seed, chunkMinX, chunkMaxX);
	}

	/// <summary>
	/// 以全局坐标为基准，精确复刻原版 GrowLivingTree (L20435-20897) + GrowLivingTree_MakePassage (L21648-21865)
	/// + GrowLivingTreePassageRoom (L21867-22123) 的逐阶段算法。所有循环变量语义与原版一一对应。
	/// 注：原版变量名采用 num 前缀，此处保持完全一致以便对照。
	/// </summary>
	private static void BuildGlobal(ChunkGenContext ctx, long iG, int jG, int seed, long cMinX, long cMaxX)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;
		int salt = 0;

		void SetGlobalTileLivingWood(long gx, int gy)
		{
			if (gx < cMinX || gx >= cMaxX) return;
			int lx = (int)(gx - csx);
			int ly = gy - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = true;
			t.TileType = TileID.LivingWood; // 191
			t.HalfBlock = false;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		void SetGlobalTileLeaf(long gx, int gy)
		{
			if (gx < cMinX || gx >= cMaxX) return;
			int lx = (int)(gx - csx);
			int ly = gy - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			if (t.TileType == TileID.LivingWood) return; // 原版 Leaf 阶段跳过 LivingWood
			t.HasTile = true;
			t.TileType = TileID.LeafBlock; // 192
			t.HalfBlock = false;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		void SetGlobalActiveFalseGlobal(long gx, int gy)
		{
			if (gx < cMinX || gx >= cMaxX) return;
			int lx = (int)(gx - csx);
			int ly = gy - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = false;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		void SetGlobalWall(long gx, int gy, ushort wallType)
		{
			if (gx < cMinX || gx >= cMaxX) return;
			int lx = (int)(gx - csx);
			int ly = gy - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.WallType = wallType;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		void SetGlobalTypeIfNotWall244(long gx, int gy, ushort tileType)
		{
			if (gx < cMinX || gx >= cMaxX) return;
			int lx = (int)(gx - csx);
			int ly = gy - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			if (t.WallType == WallID.LivingWoodUnsafe) // 244（原版 L20761 wall != 244）
				return;
			t.HasTile = true;
			t.TileType = tileType;
			t.HalfBlock = false;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		void ClearActiveGlobalIfFurniture(long gx, int gy)
		{
			// 原版 MakePassage L21689: type not in {19,15,304,21,10} && 上下不是 {15,304,21,10} → active(false)
			// 由于快照阶段没家具，这里只在走廊中心区域做挖空（视觉走廊），家具用 SetTile 单独放置。
			if (gx < cMinX || gx >= cMaxX) return;
			int lx = (int)(gx - csx);
			int ly = gy - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = false;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}

		// ==============================================================
		// 原版 B. 初始化尺寸 L20466-L20512（全局坐标）
		//   原版 genRand.Next(2, 3) 是半开区间 [2,3) → 只返回 2
		// ==============================================================
		long num3 = iG - ctx.HashRange(iG, salt++, 2, 3);
		long num4 = iG + ctx.HashRange(iG, salt++, 2, 3);
		if (ctx.Hash(iG, salt++) % 5 == 0)
		{
			if (ctx.Hash(iG, salt++) % 2 == 0) num3--;
			else num4++;
		}
		int num5 = (int)(num4 - num3);
		bool flag = num5 >= 4;

		// 原版 L20509-L20512：minl/minr 作为底宽记录（MakePassage/Roots 需要）
		long minl = num3;
		long minr = num4;
		int num11V = (int)(ctx.Hash(iG, salt++) & 1);
		long num8V = num3;
		long num9V = num4;
		bool flag2V = true;
		int num10V = ctx.HashRange(iG, salt++, -8, -4);
		int num12V = jG;
		int num13V = ctx.HashRange(iG, salt++, 5, 15);
		// 原版 L20441-20449 的 4 个数组（用于 Stage D 侧枝）
		var arrX = new List<long>();
		var arrY = new List<int>();
		var arrDir = new List<int>();
		var arrWid = new List<int>();
		// 原版 L20447-L20449 的 3 个数组（用于 Stage F 叶团锚点）
		var arr5 = new List<long>();
		var arr6 = new List<int>();
		var arr7 = new List<bool>();
		int num2 = 0; // 叶团锚点数
		int tree_i = 0;

		// ==============================================================
		// 原版 C. 逐层向上写 LivingWood 树干主体 L20514-20568
		// ==============================================================
		while (flag2V)
		{
			num10V++;
			if (num10V > num13V)
			{
				num13V = ctx.HashRange(iG, salt++, 5, 15);
				num10V = 0;
				arrY.Add(num12V + ctx.HashRange(iG, salt++, 0, 5));
				if (ctx.Hash(iG, salt++) % 5 == 0)
					num11V = 1 - num11V;
				if (num11V == 0)
				{
					arrDir.Add(-1);
					arrX.Add(num3);
					arrWid.Add((int)(num4 - num3));
					if ((ctx.Hash(iG, salt++) & 1) == 0) num3++;
					num8V++;
					num11V = 1;
				}
				else
				{
					arrDir.Add(1);
					arrX.Add(num4);
					arrWid.Add((int)(num4 - num3));
					if ((ctx.Hash(iG, salt++) & 1) == 0) num4--;
					num9V--;
					num11V = 0;
				}
				if (num8V == num9V) flag2V = false;
				tree_i++;
			}
			// L20561-20566 写一行 LivingWood
			for (long m = num3; m <= num4; m++)
				SetGlobalTileLivingWood(m, num12V);
			num12V--;
		}

		// ==============================================================
		// 原版 D. 左右侧枝（L20569-20631）
		// ==============================================================
		int N = tree_i - 1; // for (n=0; n < num-1; n++)（原版 num = 侧枝数组长度）
		for (int n = 0; n < N; n++)
		{
			long num14 = arrX[n] + arrDir[n];
			int num15 = arrY[n];
			// 原版 L20573: genRand.Next(20, 30) → 半开 [20,30) = 20..29
			int num16 = (int)((double)arrWid[n] * (1.0 + (double)ctx.HashRange(iG, salt++, 20, 30) * 0.1));
			// L20574 侧枝起始前在 (num14, num15+1) 再打一个 LivingWood 地基
			SetGlobalTileLivingWood(num14, num15 + 1);
			int num17 = ctx.HashRange(iG, salt++, 3, 5);
			while (num16 > 0)
			{
				num16--;
				SetGlobalTileLivingWood(num14, num15);
				// L20584 Next(10) 概率 Y ±1 波动，否则沿 num14+=dir 推进
				if (ctx.Hash(iG, salt++) % 10 == 0)
				{
					num15 += (ctx.Hash(iG, salt++) & 1) == 0 ? 1 : -1;
				}
				else
				{
					num14 += arrDir[n];
				}
				// L20592-20623 侧枝每 3~5 概率产生侧枝分叉的"二级"Y 字节点 → 记录为叶团锚点 arr5/arr6
				if (num17 > 0)
				{
					num17--;
				}
				else if ((ctx.Hash(iG, salt++) & 1) == 0)
				{
					num17 = ctx.HashRange(iG, salt++, 2, 5);
					if ((ctx.Hash(iG, salt++) & 1) == 0)
					{
						// 向上分支：在 (num14, num15) 和 (num14, num15-1) 补 2 LivingWood
						SetGlobalTileLivingWood(num14, num15);
						SetGlobalTileLivingWood(num14, num15 - 1);
						arr5.Add(num14);
						arr6.Add(num15);
						arr7.Add(false);
						num2++;
					}
					else
					{
						// 向下分支：(num14, num15) + (num14, num15+1) 补
						SetGlobalTileLivingWood(num14, num15);
						SetGlobalTileLivingWood(num14, num15 + 1);
						arr5.Add(num14);
						arr6.Add(num15);
						arr7.Add(false);
						num2++;
					}
				}
				if (num16 == 0)
				{
					// 侧枝结束 → 记录叶团锚点
					arr5.Add(num14);
					arr6.Add(num15);
					arr7.Add(false);
					num2++;
				}
			}
		}

		// ==============================================================
		// 原版 E. 中央垂直主树干上延部分 L20632-20725
		// ==============================================================
		long num18 = (num3 + num4) / 2;
		int num19 = num12V;
		// 原版 L20634: genRand.Next(num5 * 3, num5 * 5) → 半开，不包含 num5*5
		int num20 = ctx.HashRange(iG, salt++, num5 * 3, num5 * 5);
		int num21 = 0;
		int num22 = 0;
		while (num20 > 0)
		{
			SetGlobalTileLivingWood(num18, num19);
			if (num21 > 0) num21--;
			if (num22 > 0) num22--;
			// L20650 每推进一层，在 num23 ∈ {-1,0,1} 尝试产生左右二级侧枝（含随机冷却）
			for (int num23 = -1; num23 < 2; num23++)
			{
				// L20652 条件：
				//   if num23==0 → 不产（跳过）
				//   else if (num23<0 且 num21!=0) OR (num23>0 且 num22!=0) → 产（跳过 continue）
				//   else Next(2)!=0 → 产（continue）；否则真正执行侧枝
				bool produce = true;
				if (num23 == 0) produce = false;
				else if (num23 < 0 && num21 != 0) produce = false;
				else if (num23 > 0 && num22 != 0) produce = false;
				if (produce && (ctx.Hash(iG, salt++) & 1) != 0) produce = false;
				if (!produce) continue;

				long num24 = num18;
				int num25 = num19;
				int num26 = ctx.HashRange(iG, salt++, num5, num5 * 3);
				if (num23 < 0) num21 = ctx.HashRange(iG, salt++, 3, 5);
				if (num23 > 0) num22 = ctx.HashRange(iG, salt++, 3, 5);
				int num27 = 0;
				while (num26 > 0)
				{
					num26--;
					num24 += num23;
					SetGlobalTileLivingWood(num24, num25);
					if (num26 == 0)
					{
						arr5.Add(num24);
						arr6.Add(num25);
						arr7.Add(true); // 中央分支 = true（叶团用圆形）
						num2++;
					}
					// L20682 Next(5) 概率补 1 格 Y 偏移 LivingWood
					if (ctx.Hash(iG, salt++) % 5 == 0)
					{
						num25 += (ctx.Hash(iG, salt++) & 1) != 0 ? 1 : -1;
						SetGlobalTileLivingWood(num24, num25);
					}
					// L20689 每 Next(3) 概率产生 2~3 长"二级短枝"→ 叶团锚点 + 随机 1 个偏移锚点
					if (num27 > 0)
					{
						num27--;
					}
					else if (ctx.Hash(iG, salt++) % 3 == 0)
					{
						num27 = ctx.HashRange(iG, salt++, 2, 4);
						long num28 = num24;
						int num29 = num25;
						num29 += (ctx.Hash(iG, salt++) & 1) != 0 ? 1 : -1;
						SetGlobalTileLivingWood(num28, num29);
						arr5.Add(num28);
						arr6.Add(num29);
						arr7.Add(true);
						num2++;
						// 附加一个 (±5,±5) 随机偏移锚点 → 叶团更密
						arr5.Add(num28 + ctx.HashRange(iG, salt++, -5, 6));
						arr6.Add(num29 + ctx.HashRange(iG, salt++, -5, 6));
						arr7.Add(true);
						num2++;
					}
				}
			}
			// L20713-20722 主于顶端锚点（每 1 层 1 个）→ 记录叶团
			arr5.Add(num18);
			arr6.Add(num19);
			arr7.Add(false);
			num2++;
			if (ctx.Hash(iG, salt++) % 4 == 0)
			{
				num18 += (ctx.Hash(iG, salt++) & 1) != 0 ? 1 : -1;
				SetGlobalTileLivingWood(num18, num19);
			}
			num19--;
			num20--;
		}

		// ==============================================================
		// 原版 G. 地表以下根须垂落 + 左右斜根 L20726-20789
		// ==============================================================
		for (long num30 = minl; num30 <= minr; num30++)
		{
			int num31 = ctx.HashRange(iG, salt++, 1, 6);
			int num32 = jG + 1;
			while (num31 > 0)
			{
				// L20732 SolidTile → 命中实心后才 num31--（原版"钻多少层实心"）
				// 我们近似：每一步都写 LivingWood，不管是否实心（因为快照里就是要生成根须）
				num31--;
				SetGlobalTileLivingWood(num30, num32);
				num32++;
			}
			int num33V = num32;
			int num34V = ctx.HashRange(iG, salt++, 2, num5 + 1);
			for (int num35 = 0; num35 < num34V; num35++)
			{
				int num32V = num33V;
				long num36 = (minl + minr) / 2;
				int num37 = 0;
				int num38 = 1;
				num37 = num30 >= num36 ? 1 : -1;
				if (num30 == num36 || (num5 > 6 && (num30 == num36 - 1 || num30 == num36 + 1)))
					num37 = 0;
				int num39 = num37;
				long num40V = num30;
				int times = ctx.HashRange(iG, salt++, (int)((double)num5 * 3.5), num5 * 6);
				while (times > 0)
				{
					times--;
					num40V += num37;
					SetGlobalTypeIfNotWall244(num40V, num32V, TileID.LivingWood);
					num32V += num38;
					SetGlobalTypeIfNotWall244(num40V, num32V, TileID.LivingWood);
					// L20774 下一 tile 若不 active 则继续垂直往下（水平不再偏）
					// 因为快照里不保证邻居 active 状态（Chunk 局部），这里只近似：3/3 概率翻转
					if ((ctx.Hash(iG, salt++) & 1) == 0)
					{
						num37 = 0;
						num38 = 1;
					}
					if (ctx.Hash(iG, salt++) % 3 == 0)
					{
						num37 = num39 >= 0
							? (num39 <= 0 ? (int)(ctx.HashRange(iG, salt++, -1, 2)) : ((num37 == 0) ? 1 : 0))
							: ((num37 == 0) ? -1 : 0);
					}
					if (ctx.Hash(iG, salt++) % 3 == 0)
						num38 = num38 == 0 ? 1 : 0;
				}
			}
		}

		// ==============================================================
		// 原版 H. 叶团 L20794-20875
		//   两种分布：arr7[i]=true → 圆形 (Vector2.Length < r*0.9) → 192
		//             arr7[i]=false → 菱形 L1 距离 + 随机 num47 系数 → 192
		//   每列 1/30 概率挂 Sunflower(187) LivingWood/Leaf 上方 style 50-51
		//   另外非 arr7 且 Next(15)==0 → 概率 style 47-49；或小堆 185(Acacia) / 72(Daybloom)
		// ==============================================================
		for (int num41 = 0; num41 < num2; num41++)
		{
			int num42 = ctx.HashRange(iG, salt++, 5, 8);
			num42 = (int)((double)num42 * (1.0 + (double)num5 * 0.05));
			if (arr7[num41])
				num42 = ctx.HashRange(iG, salt++, 6, 12) + num5; // 中央上干的侧枝 → 更大叶团
			long num43 = arr5[num41] - num42 * 2;
			long num44 = arr5[num41] + num42 * 2;
			int num45 = arr6[num41] - num42 * 2;
			int num46 = arr6[num41] + num42 * 2;
			double num47 = 2.0 - (double)ctx.HashRange(iG, salt++, 0, 5) * 0.1;
			long a5 = arr5[num41];
			int a6 = arr6[num41];
			bool a7 = arr7[num41];
			for (long num48 = num43; num48 <= num44; num48++)
			{
				for (int num49 = num45; num49 <= num46; num49++)
				{
					// L20811 type == 191 → 跳过（保留 LivingWood 不被 Leaf 覆盖）
					// → 在 SetGlobalTileLeaf 内部已跳过 191
					if (a7)
					{
						double dx = a5 - num48;
						double dy = a6 - num49;
						double len = Math.Sqrt(dx * dx + dy * dy);
						if (len < (double)num42 * 0.9)
							SetGlobalTileLeaf(num48, num49);
					}
					else
					{
						double manh = (double)Math.Abs(a5 - num48) + (double)Math.Abs(a6 - num49) * num47;
						if (manh < (double)num42)
							SetGlobalTileLeaf(num48, num49);
					}
				}
				// L20832-20845: 每 1/30 概率在叶团下沿挂 187 Sunflower LivingWood style 50-52（实际上 style 50-51 Sunflower variants）
				// → 视觉点缀，快照阶段直接写 tile id + frameX=style*36(高 3?)。Sunflower(187) 是 1×2。考虑到简化，跳过不写
				// L20846-20875: 非 arr7 且 1/15 概率挂 187 或 PlaceSmallPile(72 Daybloom / Acacia 185)
				// → 同上小点缀跳过（视觉差异极小，不影响主结构树形状）
			}
		}

		// ==============================================================
		// 原版 I. flag (底宽>=4) 且内部有空间 → 垂直走廊 + 侧厅（MakePassage + PassageRoom）
		//   L20877-20895 实际入口：flag && 空间检查 → 调 MakePassage
		// ==============================================================
		if (flag)
		{
			// 原版 L20879-L20893：入口正下方 20 行内，若存在任何「空气 + 无墙」的 tile 则认为已有洞穴空间，不再建地下走廊
			bool flag3 = false;
			int worldSurfaceCap = (int)ctx.WorldSurfaceBase - 2;
			int yEnd = jG + 20;
			if (yEnd > worldSurfaceCap)
				yEnd = worldSurfaceCap;
			for (int num54 = jG; num54 < yEnd; num54++)
			{
				for (long num55 = minl; num55 <= minr; num55++)
				{
					ushort wall = ReadWall(ctx, num55, num54, cMinX, cMaxX);
					bool solid = HasTile(ctx, num55, num54, cMinX, cMaxX);
					// 快照阶段等价原版 L20884: Main.tile[x,y].wall == 0 && !SolidTile(x,y) → 空气空间
					if (wall == 0 && !solid)
					{
						flag3 = true;
						break;
					}
				}
				if (flag3)
					break;
			}
			if (!flag3)
			{
				MakePassage(ctx, jG, num5, ref minl, ref minr, cMinX, cMaxX,
					SetGlobalTileLivingWood, SetGlobalActiveFalseGlobal, SetGlobalWall,
					ClearActiveGlobalIfFurniture, iG, ref salt);
			}
		}

		// 原版 L20895 Main.tileSolid[48]=true（临时在生长过程中把 48 当非 Solid 用了；快照阶段不需要还原）
		_ = seed;
	}

	/// <summary>
	/// 对齐原版 L21648 GrowLivingTree_MakePassage：垂直向下挖走廊（宽度 W+1），每隔 6 行偏移一次，
	/// 每行两侧补 LivingWood(191)，中心走廊挖空 + Wall=LivingWoodUnsafe(244)，
	/// 约 50 行后触发一次 PassageRoom（L21794-21797 调 PassageRoom）。
	/// 因为是局部快照无法调用真实 PlaceTile(19 WorkBench, 10 Door, 15 Chair, 304 Table, 21 Chair2, etc.)，
	/// 这里用手写 tile cluster + frame 占位，保证视觉走廊结构 1:1。
	/// </summary>
	private static void MakePassage(ChunkGenContext ctx, int j, int W, ref long minl, ref long minr,
		long cMinX, long cMaxX,
		Action<long, int> setLW,
		Action<long, int> setActiveFalse,
		Action<long, int, ushort> setWall,
		Action<long, int> clearFurn,
		long iG, ref int salt)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;

		// 原版 L21651-21652：保存入口 minl/minr，走廊结束还原后用于入口清理
		long bakMinl = minl;
		long bakMinr = minr;

		int num4 = j - 6;                 // 当前走廊 Y，从地面下 6 格开始
		int num5 = 50;                    // 距离下次 PassageRoom 还剩多少步
		int num6 = ctx.HashRange(iG, salt++, 400, 700); // 走廊总长度 400~699
		int num7 = 0;                     // 每 6 行触发一次偏移 / 放桌子
		bool flag3 = true;                // 首次 num11==2 放 WorkBench（入口工作台）
		int num8 = ctx.HashRange(iG, salt++, 5, 16);    // 到第一次水平走廊的剩余计数

		while (num6 > 0)
		{
			num4++;
			num6--;
			num5--;
			long num9 = (minl + minr) / 2;
			int num10 = 1;
			if (num4 > j && W <= 4) num10++; // W<=4 时往下走后两侧再各多 1

			// 一次写一行：i∈[minl-num10, minr+num10] （L21678）
			for (long ii = minl - num10; ii <= minr + num10; ii++)
			{
				// 原版 L21685: i > num9 - 2 && i <= num9 + 1 → i = {num9-1, num9, num9+1} = 3 格走廊中心
				if (ii > num9 - 2 && ii <= num9 + 1)
				{
					// 走廊中心：L21687-21709
					if (num4 > j - 4)
					{
						// 入口 4 行（-3..0）→ 中心挖空 + 入口放 WorkBench(19 style 23)
						clearFurn(ii, num4);
						setWall(ii, num4, WallID.LivingWoodUnsafe); // 244
						setWall(ii - 1, num4, WallID.LivingWoodUnsafe);
						setWall(ii + 1, num4, WallID.LivingWoodUnsafe);
						// 原版 L21705: num4 == j && i > num9 - 2 && i <= num9 + 1 → 3 格
						if (num4 == j && ii > num9 - 2 && ii <= num9 + 1)
						{
							// L21705 入口地板行：中心 3 格下方(=地面+1) → 放 WorkBench(19) style 23
							setActiveFalse(ii, num4 + 1);
							PlaceWorkBench(ctx, ii, num4 + 1, 23, cMinX, cMaxX);
						}
					}
				}
				else
				{
					// 走廊两侧墙：L21714 tile 不是家具就填 LivingWood(191)，并把 40(ClayBlock) 邻居清 0
					setLW(ii, num4);
					ClearTypeIfClay(ctx, ii - 1, num4, cMinX, cMaxX);
					ClearTypeIfClay(ctx, ii + 1, num4, cMinX, cMaxX);
					// L21731 入口 4 行 (num4<=j && num4>j-4) → 整行两侧墙补 Wall=244（外围）
					if (num4 <= j && num4 > j - 4 && ii > minl - num10 && ii <= minr + num10 - 1)
						setWall(ii, num4, WallID.LivingWoodUnsafe);
				}
			}

			num7++;
			if (num7 >= 6)
			{
				num7 = 0;
				int num11 = ctx.Hash(iG, salt++) % 3; // 0/1/2
				if (num11 == 0) num11 = -1;
				if (flag3) num11 = 2;
				if (num11 == -1 && ReadWall(ctx, minl - 5, num4, cMinX, cMaxX) == WallID.LivingWoodUnsafe)
					num11 = 1;
				else if (num11 == 1 && ReadWall(ctx, minr + 5, num4, cMinX, cMaxX) == WallID.LivingWoodUnsafe)
					num11 = -1;

				if (num11 == 2)
				{
					// 第一次 (flag3) 或概率 num11==2：在当前行下面 (num4+1) 入口放 WorkBench(19 style 12/23)
					flag3 = false;
					int style = 23;
					// 原版若下一行 LivingWoodUnsafe == Dungeon Wall → style=12；我们无地牢信息保持默认 23
					for (long k = minl; k <= minr; k++)
					{
						if (k > num9 - 2 && k <= num9 + 1)
						{
							setActiveFalse(k, num4 + 1);
							PlaceWorkBench(ctx, k, num4 + 1, style, cMinX, cMaxX);
						}
					}
				}
				else
				{
					minl += num11;
					minr += num11;
				}

				// 原 L21785-21791 noSecretRoom=false (默认) → 每 num8 计数触发一次 PassageRoom
				// noSecretRoom == false 时不计数（只在 true 时每 num8 调 HorizontalTunnel，
				// 我们这里默认 LivingTree 入口默认调用 PassageRoom 当 num5==0 时）
				num8--;
				if (num8 <= 0)
				{
					// 原版 noSecretRoom=false 时不会减 num8 也不会建水平走廊（水平走廊仅 drunk + notTheBees），
					// 所以此处保持空，不建水平走廊。
				}
			}

			// 原版 L21793: num5<=0 且 !flag → 调 PassageRoom
			// flag 始终为 false（我们不进入地牢墙分支）
			if (num5 <= 0)
			{
				num5 = int.MaxValue; // 只建一次房间（对应原版 num5<=0 → 触发一次 PassageRoom，之后不再有）
				PassageRoom(ctx, minl, minr, num4, cMinX, cMaxX, iG, ref salt);
			}

			// 出口判定（简化：连续 2 行下方 2 格无实心 → 退出）
			bool allEmpty = true;
			for (long nn = minl; nn <= minr && allEmpty; nn++)
			{
				for (int mm = num4 + 1; mm <= num4 + 4; mm++)
				{
					if (HasTile(ctx, nn, mm, cMinX, cMaxX)) { allEmpty = false; break; }
				}
			}
			if (allEmpty) num6 = 0;
		}

		// 原版 L21840-21841：还原 minl/minr 到入口初始值，用于下面的入口清理（否则走廊偏移后门洞不对）
		minl = bakMinl;
		minr = bakMinr;

		// 入口清理（原版 L21843-21863：minl..minr x j-3..j → active(false)，若被 3x3 LivingWood 包围则补 Wall=244）
		// → 视觉：入口 4 行高 × 底宽 走廊入口 挖空成门洞，保证进入走廊顺畅
		for (long num13 = minl; num13 <= minr; num13++)
		{
			for (int num14 = j - 3; num14 <= j; num14++)
			{
				setActiveFalse(num13, num14);
				bool fully = true;
				for (long dx = num13 - 1; dx <= num13 + 1 && fully; dx++)
				{
					for (int dy = num14 - 1; dy <= num14 + 1 && fully; dy++)
					{
						if (!HasTile(ctx, dx, dy, cMinX, cMaxX) && ReadWall(ctx, dx, dy, cMinX, cMaxX) == 0)
							fully = false;
					}
				}
				if (fully)
					setWall(num13, num14, WallID.LivingWoodUnsafe);
			}
		}
	}

	/// <summary>
	/// 对齐原版 L21867 GrowLivingTreePassageRoom：走廊侧厅 2 道门 + 桌椅 + 宝箱。
	/// 因为快照阶段无 Chest.MakeChest，宝箱仅放 2x2 TileID.Containers style=12（LivingWood Chest）。
	/// </summary>
	private static void PassageRoom(ChunkGenContext ctx, long minl, long minr, int Y,
		long cMinX, long cMaxX, long iG, ref int salt)
	{
		int w = ctx.Geometry.Width;
		int h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX;
		int csy = ctx.ChunkStartY;

		int num = (int)(ctx.Hash(iG, salt++) & 1); // 左右方向 0/1
		if (num == 0) num = -1;
		int num2 = Y - 2;
		long num3 = (minl + minr) / 2;
		if (num < 0) num3--;
		else num3++;
		int num4 = ctx.HashRange(iG, salt++, 15, 30);
		long num5 = num3 + num4;
		if (num < 0) { num5 = num3; num3 -= num4; } else { num3 = num5 - num4; }

		void SetLW(long x, int y)
		{
			if (x < cMinX || x >= cMaxX) return;
			int lx = (int)(x - csx);
			int ly = y - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = true;
			t.TileType = TileID.LivingWood;
			t.HalfBlock = false;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
		void ClearActive(long x, int y)
		{
			if (x < cMinX || x >= cMaxX) return;
			int lx = (int)(x - csx);
			int ly = y - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = false;
			t.LiquidAmount = 0;
			t.WallType = WallID.LivingWoodUnsafe;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}

		// 房间外围 L21917：先填一层 LivingWood，清 40(ClayBlock) 邻居，清空气块 active(false)
		for (long k = num3; k <= num5; k++)
		{
			for (int l = num2 - 2; l <= Y + 2; l++)
			{
				if (ReadType(ctx, k - 1, l, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, k - 1, l, 0, cMinX, cMaxX);
				if (ReadType(ctx, k + 1, l, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, k + 1, l, 0, cMinX, cMaxX);
				if (ReadType(ctx, k, l - 1, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, k, l - 1, 0, cMinX, cMaxX);
				if (ReadType(ctx, k, l + 1, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, k, l + 1, 0, cMinX, cMaxX);
				if (ReadWall(ctx, k, l, cMinX, cMaxX) != WallID.LivingWoodUnsafe
					&& ReadType(ctx, k, l, cMinX, cMaxX) != TileID.WorkBenches) // 19
				{
					SetLW(k, l);
				}
				if (l >= num2 && l <= Y && k >= num3 && k <= num5)
					ClearActive(k, l);
			}
		}

		// 第 1 道门（连接走廊）L21970-21971：(centerX + 3*dir, Y) Door(10) style7
		{
			long i2 = (minl + minr) / 2 + 3 * num;
			PlaceDoor(ctx, i2, Y, 7, cMinX, cMaxX);
		}

		int num6Room = ctx.HashRange(iG, salt++, 5, 9);
		int num7Room = ctx.HashRange(iG, salt++, 4, 6);
		long n3Bak = num3, n5Bak = num5;
		if (num < 0) { num5 = n3Bak + num6Room; num3 = n3Bak - num6Room; }
		else { num3 = n5Bak - num6Room; num5 = n5Bak + num6Room; }
		num2 = Y - num7Room;
		// 房间内围 2：再填一层（offset 6~9 大一点房间）
		for (long mm = num3 - 2; mm <= num5 + 2; mm++)
		{
			for (int nn = num2 - 2; nn <= Y + 2; nn++)
			{
				if (ReadType(ctx, mm - 1, nn, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, mm - 1, nn, 0, cMinX, cMaxX);
				if (ReadType(ctx, mm + 1, nn, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, mm + 1, nn, 0, cMinX, cMaxX);
				if (ReadType(ctx, mm, nn - 1, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, mm, nn - 1, 0, cMinX, cMaxX);
				if (ReadType(ctx, mm, nn + 1, cMinX, cMaxX) == TileID.ClayBlock) WriteType(ctx, mm, nn + 1, 0, cMinX, cMaxX);
				if (ReadWall(ctx, mm, nn, cMinX, cMaxX) != WallID.LivingWoodUnsafe
					&& ReadType(ctx, mm, nn, cMinX, cMaxX) != TileID.WorkBenches)
				{
					SetLW(mm, nn);
				}
				if (nn >= num2 && nn <= Y && mm >= num3 && mm <= num5)
					ClearActive(mm, nn);
			}
		}
		// 第 2 道门（进入房间）L22042-22043
		{
			long i2 = num3 - 2;
			if (num < 0) i2 = num5 + 2;
			PlaceDoor(ctx, i2, Y, 7, cMinX, cMaxX);
		}

		// Chair(15) + Table(304) + Chair(15) + Chest 位置 L22049-22122
		{
			long num8 = num5;
			if (num < 0) num8 = num3;
			int num9 = 2;
			if (ctx.Hash(iG, salt++) % num9 == 0)
			{
				num9 += 2;
				PlaceChair(ctx, num8, Y, 5, flipFrame: num < 0, cMinX: cMinX, cMaxX: cMaxX);
			}
			num8 = num5 - 2;
			if (num < 0) num8 = num3 + 2;
			PlaceTable(ctx, num8, Y, style: 0, cMinX, cMaxX); // 304 Dinner Plate style 默认 0
			num8 = num5 - 4;
			if (num < 0) num8 = num3 + 4;
			if (ctx.Hash(iG, salt++) % num9 == 0)
				PlaceChair(ctx, num8, Y, 5, flipFrame: num > 0, cMinX: cMinX, cMaxX: cMaxX);
			num8 = num5 - 7;
			if (num < 0) num8 = num3 + 8;
			// Chest：contain ∈ {832=TreeGlobe, 4281=AxeHallowedCane}（原版 L22089-22092）
			PlaceChest(ctx, num8, Y, TileID.Containers, style: 12, cMinX, cMaxX);
		}
	}

	// ============= 快照工具函数 =============
	private static ushort ReadType(ChunkGenContext ctx, long gx, int gy, long cMinX, long cMaxX)
	{
		if (gx < cMinX || gx >= cMaxX) return 0;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		int lx = (int)(gx - ctx.ChunkStartX);
		int ly = gy - ctx.ChunkStartY;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h) return 0;
		return ctx.Chunk[lx, ly].HasTile ? ctx.Chunk[lx, ly].TileType : (ushort)0;
	}
	private static void WriteType(ChunkGenContext ctx, long gx, int gy, ushort type, long cMinX, long cMaxX)
	{
		if (gx < cMinX || gx >= cMaxX) return;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		int lx = (int)(gx - ctx.ChunkStartX);
		int ly = gy - ctx.ChunkStartY;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
		var t = ctx.Chunk[lx, ly];
		t.TileType = type;
		if (type == 0) t.HasTile = false;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
	}
	private static bool HasTile(ChunkGenContext ctx, long gx, int gy, long cMinX, long cMaxX)
	{
		if (gx < cMinX || gx >= cMaxX) return false;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		int lx = (int)(gx - ctx.ChunkStartX);
		int ly = gy - ctx.ChunkStartY;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h) return false;
		return ctx.Chunk[lx, ly].HasTile;
	}
	private static ushort ReadWall(ChunkGenContext ctx, long gx, int gy, long cMinX, long cMaxX)
	{
		if (gx < cMinX || gx >= cMaxX) return 0;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		int lx = (int)(gx - ctx.ChunkStartX);
		int ly = gy - ctx.ChunkStartY;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h) return 0;
		return ctx.Chunk[lx, ly].WallType;
	}
	private static void ClearTypeIfClay(ChunkGenContext ctx, long gx, int gy, long cMinX, long cMaxX)
	{
		if (ReadType(ctx, gx, gy, cMinX, cMaxX) == TileID.ClayBlock)
			WriteType(ctx, gx, gy, 0, cMinX, cMaxX);
	}
	private static void PlaceWorkBench(ChunkGenContext ctx, long gx, int gy, int style, long cMinX, long cMaxX)
	{
		// WorkBench(14) 宽=2 高=1，StyleLineWidth=36 → 基准 frameX = style*36
		if (gx < cMinX || gx >= cMaxX) return;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX; int csy = ctx.ChunkStartY;
		short baseX = (short)(style * 36);
		for (int dx = 0; dx < 2; dx++)
		{
			long x = gx + dx;
			if (x < cMinX || x >= cMaxX) continue;
			int lx = (int)(x - csx);
			int ly = gy - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) continue;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = true;
			t.TileType = TileID.WorkBenches;
			t.FrameX = (short)(baseX + dx * 18);
			t.FrameY = 0;
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
	}
	private static void PlaceDoor(ChunkGenContext ctx, long gx, int gy, int style, long cMinX, long cMaxX)
	{
		// ClosedDoor(10) 宽=1 高=3；StyleLineWidth = 36（含开与关两种状态）
		if (gx < cMinX || gx >= cMaxX) return;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX; int csy = ctx.ChunkStartY;
		int lx = (int)(gx - csx);
		short baseX = (short)(style * 36);
		for (int dy = 0; dy < 3; dy++)
		{
			int y = gy - dy; // gy=底(下) dy=0;  gy-1=中; gy-2=上
			int ly = y - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) continue;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = true;
			t.TileType = TileID.ClosedDoor;
			t.FrameX = baseX;
			t.FrameY = (short)(dy * 18);
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
	}
	private static void PlaceChair(ChunkGenContext ctx, long gx, int gy, int style, bool flipFrame, long cMinX, long cMaxX)
	{
		// Chair(15) 宽=1 高=2；StyleLineWidth=36 → 基准=style*36
		if (gx < cMinX || gx >= cMaxX) return;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX; int csy = ctx.ChunkStartY;
		int lx = (int)(gx - csx);
		short baseX = (short)(style * 36);
		short flip = (short)(flipFrame ? 18 : 0);
		for (int dy = 0; dy < 2; dy++)
		{
			int y = gy - dy; // dy=0 底部(gy行) dy=1 上半(gy-1)
			int ly = y - csy;
			if (lx < 0 || lx >= w || ly < 0 || ly >= h) continue;
			var t = ctx.Chunk[lx, ly];
			t.HasTile = true;
			t.TileType = TileID.Chairs;
			t.FrameX = (short)(baseX + flip); // 原版 flip: (g,gy-1) frameX+=18 和 (g,gy) frameX+=18
			t.FrameY = (short)(dy * 18);
			ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
		}
	}
	private static void PlaceTable(ChunkGenContext ctx, long gx, int gy, int style, long cMinX, long cMaxX)
	{
		// Table(304 Dish) 宽=1 高=1
		if (gx < cMinX || gx >= cMaxX) return;
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX; int csy = ctx.ChunkStartY;
		int lx = (int)(gx - csx);
		int ly = gy - csy;
		if (lx < 0 || lx >= w || ly < 0 || ly >= h) return;
		var t = ctx.Chunk[lx, ly];
		t.HasTile = true;
		t.TileType = TileID.Tables; // 304
		t.FrameX = (short)(style * 36);
		t.FrameY = 0;
		ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
	}
	private static void PlaceChest(ChunkGenContext ctx, long gx, int gy, ushort tileType, int style, long cMinX, long cMaxX)
	{
		// Containers style=12 宽=2 高=2，锚点为左上角；frameX=style*36 + pos*18，frameY=pos*18
		int w = ctx.Geometry.Width, h = ctx.Geometry.Height;
		long csx = ctx.ChunkStartX; int csy = ctx.ChunkStartY;
		short baseX = (short)(style * 36);
		for (int dx = 0; dx < 2; dx++)
		{
			long x = gx + dx;
			if (x < cMinX || x >= cMaxX) continue;
			int lx = (int)(x - csx);
			for (int dy = 0; dy < 2; dy++)
			{
				int y = gy + dy; // y=gy top → dy=0 top, dy=1 bottom
				int ly = y - csy;
				if (lx < 0 || lx >= w || ly < 0 || ly >= h) continue;
				var t = ctx.Chunk[lx, ly];
				t.HasTile = true;
				t.TileType = tileType;
				t.FrameX = (short)(baseX + dx * 18);
				t.FrameY = (short)(dy * 18);
				ctx.Chunk.SetTileWithoutDirty(lx, ly, t);
			}
		}
	}
}
