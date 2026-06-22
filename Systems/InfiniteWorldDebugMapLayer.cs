using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.Map;
using Terraria.ModLoader;

namespace TerrariaInfiniteWorld.Systems;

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
		int chunkThickness = Math.Max(1, (int)Math.Ceiling(context.MapScale));
		int leftThresholdLocalX = recenterThresholdTiles;
		int rightThresholdLocalX = window.Width - recenterThresholdTiles;
		Color thresholdColor = new(255, 215, 0, 220);

		for (int i = 0; i < activeChunks.Length; i++)
		{
			Core.World.ChunkCoord coord = activeChunks[i];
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

			Color leftColor = (localStartX == leftThresholdLocalX || localStartX == rightThresholdLocalX) ? thresholdColor : ChunkColor;
			Color rightColor = (localEndX == leftThresholdLocalX || localEndX == rightThresholdLocalX) ? thresholdColor : ChunkColor;
			DrawMapRectangle(ref context, pixel, new Rectangle(clippedLeft, clippedTop, clippedRight - clippedLeft, clippedBottom - clippedTop), ChunkColor, leftColor, rightColor, chunkThickness);
		}
	}

	private static void DrawMapRectangle(ref MapOverlayDrawContext context, Texture2D pixel, Rectangle tileBounds, Color horizontalColor, Color leftColor, Color rightColor, int thickness)
	{
		if (tileBounds.Width <= 0 || tileBounds.Height <= 0)
		{
			return;
		}

		Vector2 topLeft = (new Vector2(tileBounds.Left, tileBounds.Top) - context.MapPosition) * context.MapScale + context.MapOffset;
		Vector2 bottomRight = (new Vector2(tileBounds.Right, tileBounds.Bottom) - context.MapPosition) * context.MapScale + context.MapOffset;
		int left = (int)Math.Floor(topLeft.X);
		int top = (int)Math.Floor(topLeft.Y);
		int right = (int)Math.Ceiling(bottomRight.X);
		int bottom = (int)Math.Ceiling(bottomRight.Y);
		int width = right - left;
		int height = bottom - top;
		if (width <= 0 || height <= 0)
		{
			return;
		}

		Rectangle screenBounds = new(left, top, width, height);
		if (context.ClippingRectangle.HasValue)
		{
			Rectangle clippedBounds = Rectangle.Intersect(screenBounds, context.ClippingRectangle.Value);
			if (clippedBounds.Width <= 0 || clippedBounds.Height <= 0)
			{
				return;
			}

			screenBounds = clippedBounds;
		}

		Main.spriteBatch.Draw(pixel, new Rectangle(screenBounds.Left, screenBounds.Top, screenBounds.Width, thickness), horizontalColor);
		Main.spriteBatch.Draw(pixel, new Rectangle(screenBounds.Left, screenBounds.Top, thickness, screenBounds.Height), leftColor);
		Main.spriteBatch.Draw(pixel, new Rectangle(screenBounds.Left, screenBounds.Bottom - thickness, screenBounds.Width, thickness), horizontalColor);
		Main.spriteBatch.Draw(pixel, new Rectangle(screenBounds.Right - thickness, screenBounds.Top, thickness, screenBounds.Height), rightColor);
	}
}
