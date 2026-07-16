using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.Map;
using Terraria.ModLoader;
using TerrariaInfiniteWorld.Core.World;

namespace TerrariaInfiniteWorld.Core.Systems;

public sealed class InfiniteWorldDebugMapLayer : ModMapLayer
{
	private static readonly Color ChunkColor = Color.White;

	public override void Draw(ref MapOverlayDrawContext context, ref string text)
	{
		if (!InfiniteWorldDebugOverlaySystem.ShouldDrawOverlay())
		{
			return;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryGetDebugViewSnapshot(out var window, out var activeChunks, out int chunkWidth, out int chunkHeight, out int recenterThresholdTiles))
		{
			return;
		}

		Texture2D pixel = TextureAssets.MagicPixel.Value;
		float lineThickness = context.MapScale > 1f ? context.MapScale : 1f;
		int leftThresholdLocalX = recenterThresholdTiles;
		int rightThresholdLocalX = window.Width - recenterThresholdTiles;
		Color thresholdColor = new(255, 215, 0, 220);
		HashSet<int> verticalBoundaries = [];
		HashSet<int> horizontalBoundaries = [];

		for (int i = 0; i < activeChunks.Length; i++)
		{
			ChunkCoord coord = activeChunks[i];
			long globalStartX = coord.X * chunkWidth;
			int localStartX = window.ToLocalX(globalStartX);
			int localStartY = coord.Y * chunkHeight;
			int localEndX = localStartX + chunkWidth;
			int localEndY = localStartY + chunkHeight;
			int clippedLeft = Math.Max(0, localStartX);
			int clippedTop = Math.Max(0, localStartY);
			int clippedRight = Math.Min(window.Width, localEndX);
			int clippedBottom = Math.Min(window.Height, localEndY);
			if (clippedLeft >= clippedRight || clippedTop >= clippedBottom)
			{
				continue;
			}

			verticalBoundaries.Add(clippedLeft);
			verticalBoundaries.Add(clippedRight);
			horizontalBoundaries.Add(clippedTop);
			horizontalBoundaries.Add(clippedBottom);
		}

		List<int> sortedVerticalBoundaries = new(verticalBoundaries);
		List<int> sortedHorizontalBoundaries = new(horizontalBoundaries);
		sortedVerticalBoundaries.Sort();
		sortedHorizontalBoundaries.Sort();

		float mappedTop = (0f - context.MapPosition.Y) * context.MapScale + context.MapOffset.Y;
		float mappedBottom = (window.Height - context.MapPosition.Y) * context.MapScale + context.MapOffset.Y;
		float mappedLeft = (0f - context.MapPosition.X) * context.MapScale + context.MapOffset.X;
		float mappedRight = (window.Width - context.MapPosition.X) * context.MapScale + context.MapOffset.X;
		int fullPixelTop = (int)Math.Floor(Math.Min(mappedTop, mappedBottom));
		int fullPixelBottom = (int)Math.Ceiling(Math.Max(mappedTop, mappedBottom));
		int fullPixelLeft = (int)Math.Floor(Math.Min(mappedLeft, mappedRight));
		int fullPixelRight = (int)Math.Ceiling(Math.Max(mappedLeft, mappedRight));
		if (fullPixelBottom <= fullPixelTop || fullPixelRight <= fullPixelLeft)
		{
			return;
		}

		foreach (int boundaryX in sortedVerticalBoundaries)
		{
			Color color = (boundaryX == leftThresholdLocalX || boundaryX == rightThresholdLocalX) ? thresholdColor : ChunkColor;
			float centerX = (boundaryX - context.MapPosition.X) * context.MapScale + context.MapOffset.X;
			float lineLeft = centerX - lineThickness * 0.5f;
			float lineRight = centerX + lineThickness * 0.5f;
			int pixelLeft = (int)Math.Floor(lineLeft);
			int pixelRight = (int)Math.Ceiling(lineRight);
			int drawLeft = pixelLeft;
			int drawRight = pixelRight;
			int drawTop = fullPixelTop;
			int drawBottom = fullPixelBottom;
			if (context.ClippingRectangle.HasValue)
			{
				Rectangle clippingRectangle = context.ClippingRectangle.Value;
				drawLeft = Math.Max(drawLeft, clippingRectangle.Left);
				drawRight = Math.Min(drawRight, clippingRectangle.Right);
				drawTop = Math.Max(drawTop, clippingRectangle.Top);
				drawBottom = Math.Min(drawBottom, clippingRectangle.Bottom);
			}

			for (int pixelX = drawLeft; pixelX < drawRight; pixelX++)
			{
				float coverage = Math.Min(lineRight, pixelX + 1f) - Math.Max(lineLeft, pixelX);
				if (coverage <= 0f)
				{
					continue;
				}

				for (int pixelY = drawTop; pixelY < drawBottom; pixelY++)
				{
					float heightCoverage = Math.Min(Math.Max(mappedTop, mappedBottom), pixelY + 1f) - Math.Max(Math.Min(mappedTop, mappedBottom), pixelY);
					if (heightCoverage <= 0f)
					{
						continue;
					}

					Main.spriteBatch.Draw(pixel, new Rectangle(pixelX, pixelY, 1, 1), color * (coverage * heightCoverage));
				}
			}
		}

		foreach (int boundaryY in sortedHorizontalBoundaries)
		{
			float centerY = (boundaryY - context.MapPosition.Y) * context.MapScale + context.MapOffset.Y;
			float lineTop = centerY - lineThickness * 0.5f;
			float lineBottom = centerY + lineThickness * 0.5f;
			int pixelTop = (int)Math.Floor(lineTop);
			int pixelBottom = (int)Math.Ceiling(lineBottom);
			int drawLeft = fullPixelLeft;
			int drawRight = fullPixelRight;
			int drawTop = pixelTop;
			int drawBottom = pixelBottom;
			if (context.ClippingRectangle.HasValue)
			{
				Rectangle clippingRectangle = context.ClippingRectangle.Value;
				drawLeft = Math.Max(drawLeft, clippingRectangle.Left);
				drawRight = Math.Min(drawRight, clippingRectangle.Right);
				drawTop = Math.Max(drawTop, clippingRectangle.Top);
				drawBottom = Math.Min(drawBottom, clippingRectangle.Bottom);
			}

			for (int pixelY = drawTop; pixelY < drawBottom; pixelY++)
			{
				float coverage = Math.Min(lineBottom, pixelY + 1f) - Math.Max(lineTop, pixelY);
				if (coverage <= 0f)
				{
					continue;
				}

				for (int pixelX = drawLeft; pixelX < drawRight; pixelX++)
				{
					float widthCoverage = Math.Min(Math.Max(mappedLeft, mappedRight), pixelX + 1f) - Math.Max(Math.Min(mappedLeft, mappedRight), pixelX);
					if (widthCoverage <= 0f)
					{
						continue;
					}

					Main.spriteBatch.Draw(pixel, new Rectangle(pixelX, pixelY, 1, 1), ChunkColor * (coverage * widthCoverage));
				}
			}
		}
	}
}
