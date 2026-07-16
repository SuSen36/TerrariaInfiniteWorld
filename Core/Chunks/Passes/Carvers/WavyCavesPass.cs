using System;
using Terraria;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Chunks.Passes.Carvers;

/// <summary>
/// Vanilla "Wavy Caves" (order #6).
/// 仅在 dontStarveWorldGen 模式下执行。
/// 原版逻辑：按 maxTilesX^2 比例生成 num2 个 WavyCaverer，
/// startX 均匀分布在 [80, maxTilesX-80]，Y 随机选取并避免与上一个太近，
/// 每个 caverer 沿水平方向前进，Y 以正弦波 + 漂移方式波动，每步清除一列垂直方块。
///
/// 无限世界适配（与 SurfaceCavesPass 对齐）：
/// - 原版 startX 均匀分布 → 分段随机候选（原版 Surface Caves 也是随机 X，此适配统计等价）
/// - 原版方向 startX > maxTilesX/2 → startX > 0（原点为界，caverer 向原点方向收敛）
/// - 原版密度 35*(maxTilesX/4200)^2 → 固定密度 35/4200（取 4200 宽度等效值，与 SurfaceCavesPass 一致）
/// - WavyCaverer 内部使用 DeterministicRandom 替代 genRand，直接操作 chunk 内 tile
/// </summary>
public sealed class WavyCavesPass : ChunkGenPass
{
	private const int HorizontalInfluenceMargin = 512;
	private const int CandidateSegmentWidth = 1024;
	private const int MaxCandidateRerolls = 64;

	public WavyCavesPass() : base("Wavy Caves", 0.5f)
	{
	}

	public override void Apply(ChunkGenContext ctx)
	{
		if (!WorldGen.dontStarveWorldGen)
		{
			return;
		}

		long replayMinX = ctx.ChunkStartX - HorizontalInfluenceMargin;
		long replayMaxX = ctx.ChunkStartX + ctx.Geometry.Width + HorizontalInfluenceMargin;
		// 原版: num6 = genRand.Next((int)Main.worldSurface + 100, Main.UnderworldLayer - 100)
		// Main.UnderworldLayer = maxTilesY - 200
		int yMin = (int)ctx.WorldSurfaceBase + 100;
		int yMax = ctx.MaxTilesY - 200 - 100;
		if (yMax <= yMin)
		{
			return;
		}

		// 原版: num2 = (int)(35.0 * (maxTilesX / 4200.0)^2)
		// 无限世界: 固定密度，取 maxTilesX=4200 时的等效值。
		// 原版 4200 宽度时 num2=35，密度 = 35/4200 ≈ 0.00833
		// 与 SurfaceCavesPass 一致，取最小标准世界宽度的等效密度
		// remixWorldGen 时原版 num2 /= 3
		const double BaseDensity = 35.0 / 4200.0;
		double density = WorldGen.remixWorldGen ? BaseDensity / 3.0 : BaseDensity;

		long minSegment = ChunkGeometry.FloorDiv(replayMinX, CandidateSegmentWidth);
		long maxSegment = ChunkGeometry.FloorDiv(replayMaxX - 1, CandidateSegmentWidth);

		for (long segmentIndex = minSegment; segmentIndex <= maxSegment; segmentIndex++)
		{
			long segmentStartX = segmentIndex * CandidateSegmentWidth;
			DeterministicRandom rng = new(ctx.Hash(segmentIndex, 600));

			// 计算本段尝试次数（与 SurfaceCavesPass.GetAttemptCount 一致）
			double exactAttempts = CandidateSegmentWidth * density;
			int attempts = (int)exactAttempts;
			double fractional = exactAttempts - attempts;
			if (fractional > 0.0 && ctx.Hash(segmentIndex, 601) / (double)int.MaxValue < fractional)
			{
				attempts++;
			}

			// 原版: num3=prevY, num4=80 (Y 最小间距)
			int prevY = 0;
			for (int attempt = 0; attempt < attempts; attempt++)
			{
				long globalX = 0;
				bool found = false;
				for (int reroll = 0; reroll < MaxCandidateRerolls; reroll++)
				{
					globalX = segmentStartX + rng.NextInt(CandidateSegmentWidth);
					if (globalX < replayMinX || globalX >= replayMaxX)
					{
						continue;
					}

					found = true;
					break;
				}

				if (!found)
				{
					continue;
				}

				// 原版: Y 避免与上一个 caverer 太近 (|y - prevY| >= 80)
				int startY = rng.NextInt(yMin, yMax);
				for (int yReroll = 0; yReroll < 100; yReroll++)
				{
					if (Math.Abs(startY - prevY) >= 80)
					{
						break;
					}

					startY = rng.NextInt(yMin, yMax);
				}

				prevY = startY;

				// 原版: startX = 80 + (maxTilesX - 160) * (i / (num2 - 1))，均匀分布
				// 无限世界: 分段随机候选（与 SurfaceCavesPass 对齐，统计等价于随机 X 选取）
				double waveStrengthScalar = 12.0 + rng.NextInt(3, 6);
				double wavePercentScalar = 0.25 + rng.NextDouble();
				int steps = rng.NextInt(300, 500);
				int type = -1;

				// === 移植原版 WorldGen.WavyCaverer (SRC 1.4.4.9 WorldGen.cs:70749) ===
				// 原版: flag = startX > maxTilesX / 2; val.X += (!flag ? 1 : -1)
				// 即右半侧向左、左半侧向右，都朝世界中心收敛
				// 无限世界: 以原点(0)为界，正X向左、负X向右，朝原点收敛
				bool goLeft = globalX > 0;
				// 原版变量名对照: num=minRadius, num2=maxRadius, num3=radiusStep
				int minRadius = 2 + rng.NextInt(2);
				int maxRadius = 15 + rng.NextInt(11);
				int radiusStep = 1 + rng.NextInt(2);
				int rampSteps = (int)Math.Ceiling((double)maxRadius / radiusStep);
				// 原版: num5=amplitude, num6=frequency, num7=drift
				double amplitude = 1.0;
				double frequency = 1.0;
				int drift = (int)(-1.0 + rng.NextDouble() * 3.0);
				// 原版: num8=currentRadius, num9=waveCounter
				int currentRadius = minRadius;
				int waveCounter = 0;

				double x = globalX;
				double y = startY;

				for (int i = 0; i < steps; i++)
				{
					// 原版: flag2 = i < num4 (rampUp), flag3 = i >= steps - num4 (rampDown)
					bool inRampUp = i < rampSteps;
					bool inRampDown = i >= steps - rampSteps;

					// 原版: val.X += ((!flag) ? 1 : (-1))
					x += goLeft ? -1.0 : 1.0;

					if (!inRampUp && !inRampDown)
					{
						// 原版: num9++; num5=clamp(amplitude+...); num6=clamp(frequency+...)
						waveCounter++;
						amplitude = Math.Min(2.0, Math.Max(0.5, amplitude + (-0.5 + rng.NextDouble()) * 0.25));
						frequency = Math.Min(1.1, Math.Max(0.9, frequency + (-0.5 + rng.NextDouble()) * 0.02));
					}

					// 原版: num10 = sin(num9 * 0.1 * num6 * wavePercentScalar) * num5 * waveStrengthScalar
					double sinOffset = Math.Sin(waveCounter * 0.1 * frequency * wavePercentScalar) * amplitude * waveStrengthScalar;
					// 原版: val.Y = startY + num10 + num9 * num7
					y = startY + sinOffset + waveCounter * drift;

					// 原版: num11 = num8; then adjust num8
					int prevRadius = currentRadius;
					if (inRampUp)
					{
						currentRadius = Math.Min(maxRadius, currentRadius + radiusStep);
					}
					else if (inRampDown)
					{
						currentRadius = Math.Max(minRadius, currentRadius - radiusStep);
					}

					// 原版: val.Y -= (num11 + num8) / 4
					y -= (prevRadius + currentRadius) / 4.0;

					// 原版: for j=0..num8, KillTile/PlaceTile at (val.X, val.Y+j)
					int tileX = (int)x;
					int tileYStart = (int)y;

					for (int j = 0; j < currentRadius; j++)
					{
						int tileY = tileYStart + j;
						// 原版: InWorld(num12, num13, 20) → Y 边界 20
						if (tileY < 20 || tileY >= ctx.MaxTilesY - 20)
						{
							continue;
						}

						if (tileX < ctx.ChunkStartX || tileX >= ctx.ChunkStartX + ctx.Geometry.Width)
						{
							continue;
						}

						int localX = (int)(tileX - ctx.ChunkStartX);
						int localY = tileY - ctx.ChunkStartY;
						if (localY < 0 || localY >= ctx.Geometry.Height)
						{
							continue;
						}

						TileSnapshot tile = ctx.Chunk[localX, localY];
						if (type >= 0)
						{
							tile.HasTile = true;
							tile.TileType = (ushort)type;
						}
						else
						{
							tile.HasTile = false;
						}

						ctx.Chunk.SetTileWithoutDirty(localX, localY, tile);
					}
				}
			}
		}
	}

	private struct DeterministicRandom
	{
		private uint _state;

		public DeterministicRandom(int seed)
		{
			_state = (uint)seed + 0x9E3779B9u;
			if (_state == 0)
			{
				_state = 1;
			}
		}

		public int NextInt(int maxExclusive)
		{
			if (maxExclusive <= 0)
			{
				return 0;
			}

			return (int)(NextUInt() % (uint)maxExclusive);
		}

		public int NextInt(int minInclusive, int maxExclusive)
		{
			if (maxExclusive <= minInclusive)
			{
				return minInclusive;
			}

			return minInclusive + NextInt(maxExclusive - minInclusive);
		}

		public double NextDouble()
		{
			return NextUInt() / (double)uint.MaxValue;
		}

		private uint NextUInt()
		{
			uint x = _state;
			x ^= x << 13;
			x ^= x >> 17;
			x ^= x << 5;
			_state = x;
			return x;
		}
	}
}
