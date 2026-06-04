using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.Tile_Entities;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI.Chat;
using Terraria.UI;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 自定义晶塔传送 UI。替代原版晶塔 UI，支持全局坐标的晶塔列表、
/// 分页显示和跨窗口传送。
/// </summary>
// TODO: 分页和布局使用硬编码像素偏移，可改为基于 UIElement 的自适应布局
public sealed class InfiniteWorldPylonUI : ModSystem
{
	private const int ItemsPerPage = 6;
	private const int PanelWidth = 420;
	private const int EntryHeight = 44;
	private const int PanelPadding = 12;
	private const int HeaderHeight = 40;
	private const int FooterHeight = 36;
	private const int BorderThickness = 2;

	private bool _visible;
	private int _currentPage;
	private List<StoredPylonEntry> _entries = new();
	private StoredPylonEntry _sourceEntry;
	private long _windowOriginX;
	private bool _escapeReleased = true;

	public bool IsVisible => _visible;

	internal void Open(List<StoredPylonEntry> entries, long windowOriginX, StoredPylonEntry sourceEntry)
	{
		_entries = entries;
		_sourceEntry = sourceEntry;
		_windowOriginX = windowOriginX;

		long playerGlobalX = windowOriginX + (long)(Main.LocalPlayer.position.X / 16f);
		int closestIndex = 0;
		long closestDist = long.MaxValue;
		for (int i = 0; i < _entries.Count; i++)
		{
			long dist = Math.Abs(_entries[i].GlobalX - playerGlobalX);
			if (dist < closestDist)
			{
				closestDist = dist;
				closestIndex = i;
			}
		}

		_currentPage = closestIndex / ItemsPerPage;
		_visible = true;
		_escapeReleased = false;
		SoundEngine.PlaySound(SoundID.MenuOpen);
	}

	public void Close()
	{
		if (!_visible)
		{
			return;
		}

		_visible = false;
		SoundEngine.PlaySound(SoundID.MenuClose);
	}

	private int TotalPages => Math.Max(1, (int)Math.Ceiling(_entries.Count / (double)ItemsPerPage));

	public override void ModifyInterfaceLayers(List<GameInterfaceLayer> layers)
	{
		if (!_visible)
		{
			return;
		}

		int inventoryIndex = layers.FindIndex(layer => layer.Name.Equals("Vanilla: Inventory"));
		if (inventoryIndex != -1)
		{
			layers.Insert(inventoryIndex + 1, new LegacyGameInterfaceLayer(
				"TerrariaInfiniteWorld: PylonUI",
				() =>
				{
					DrawUI(Main.spriteBatch);
					return true;
				},
				InterfaceScaleType.UI));
		}
	}

	public override void UpdateUI(GameTime gameTime)
	{
		if (!_visible)
		{
			return;
		}

		bool escapeDown = Main.keyState.IsKeyDown(Keys.Escape);
		if (escapeDown && _escapeReleased)
		{
			Close();
			return;
		}

		_escapeReleased = !escapeDown;
	}

	private void DrawUI(SpriteBatch spriteBatch)
	{
		GetPageRange(out int startIndex, out int count);
		int panelHeight = HeaderHeight + count * EntryHeight + FooterHeight + PanelPadding * 2;
		int panelX = (Main.screenWidth - PanelWidth) / 2;
		int panelY = (Main.screenHeight - panelHeight) / 2;

		DrawPanel(spriteBatch, panelX, panelY, PanelWidth, panelHeight);

		string title = _entries.Count > 0
			? $"Teleport Pylons ({_entries.Count})"
			: "No Pylons Found";
		Vector2 titleSize = FontAssets.DeathText.Value.MeasureString(title) * 0.5f;
		Vector2 titlePos = new(panelX + PanelWidth / 2f - titleSize.X / 2f, panelY + PanelPadding + 2);
		ChatManager.DrawColorCodedString(spriteBatch, FontAssets.DeathText.Value, title, titlePos, Color.White, 0f, Vector2.Zero, new Vector2(0.5f));

		Texture2D pylonTexture = TextureAssets.Extra[ExtrasID.PylonMapIcons].Value;
		int frameWidth = pylonTexture.Width / 9;
		int entryY = panelY + PanelPadding + HeaderHeight;

		for (int i = 0; i < count; i++)
		{
			StoredPylonEntry entry = _entries[startIndex + i];
			Rectangle entryRect = new(panelX + PanelPadding, entryY, PanelWidth - PanelPadding * 2, EntryHeight - 2);
			bool hovered = entryRect.Contains(Main.mouseX, Main.mouseY);

			Color bgColor = hovered ? new Color(60, 60, 100, 200) : new Color(40, 40, 60, 180);
			DrawFilledRect(spriteBatch, entryRect, bgColor);

			int frameIndex = Math.Min((int)entry.PylonType, 8);
			Rectangle sourceRect = new(frameIndex * frameWidth, 0, frameWidth, pylonTexture.Height);
			float iconScale = Math.Min(32f / frameWidth, 32f / pylonTexture.Height);
			Vector2 iconPos = new(entryRect.X + 8, entryRect.Y + entryRect.Height / 2f - pylonTexture.Height * iconScale / 2f);
			spriteBatch.Draw(pylonTexture, iconPos, sourceRect, Color.White, 0f, Vector2.Zero, iconScale, SpriteEffects.None, 0f);

			string pylonName = GetPylonName(entry.PylonType);
			string coords = $"({entry.GlobalX}, {entry.Y})";
			string displayText = $"{pylonName}  {coords}";
			Vector2 textPos = new(entryRect.X + 46, entryRect.Y + entryRect.Height / 2f - 10f);
			DrawText(spriteBatch, displayText, textPos, hovered ? Color.Yellow : Color.White);

			if (hovered && Main.mouseLeft && Main.mouseLeftRelease)
			{
				Main.mouseLeftRelease = false;
				OnPylonSelected(entry);
				return;
			}

			entryY += EntryHeight;
		}

		DrawPageNavigation(spriteBatch, panelX, entryY + 4);
		Main.LocalPlayer.mouseInterface = true;
	}

	private void DrawPageNavigation(SpriteBatch spriteBatch, int panelX, int footerY)
	{
		if (TotalPages <= 1)
		{
			string singlePageText = _entries.Count > 0 ? $"1 / 1" : "";
			if (singlePageText.Length > 0)
			{
				Vector2 singleSize = FontAssets.MouseText.Value.MeasureString(singlePageText);
				Vector2 singlePos = new(panelX + PanelWidth / 2f - singleSize.X / 2f, footerY);
				DrawText(spriteBatch, singlePageText, singlePos, Color.Gray);
			}

			return;
		}

		string leftArrow = "<";
		string rightArrow = ">";
		string pageText = $" {_currentPage + 1} / {TotalPages} ";

		Vector2 leftSize = FontAssets.MouseText.Value.MeasureString(leftArrow);
		Vector2 pageSize = FontAssets.MouseText.Value.MeasureString(pageText);
		Vector2 rightSize = FontAssets.MouseText.Value.MeasureString(rightArrow);

		float totalWidth = leftSize.X + pageSize.X + rightSize.X;
		float startX = panelX + PanelWidth / 2f - totalWidth / 2f;

		Rectangle leftRect = new((int)startX - 4, footerY - 2, (int)leftSize.X + 8, (int)leftSize.Y + 4);
		bool canGoLeft = _currentPage > 0;
		bool leftHovered = canGoLeft && leftRect.Contains(Main.mouseX, Main.mouseY);
		Color leftColor = leftHovered ? Color.Yellow : (canGoLeft ? Color.White : Color.DarkGray);
		DrawText(spriteBatch, leftArrow, new Vector2(startX, footerY), leftColor);

		Vector2 pagePos = new(startX + leftSize.X, footerY);
		DrawText(spriteBatch, pageText, pagePos, Color.White);

		float rightX = startX + leftSize.X + pageSize.X;
		Rectangle rightRect = new((int)rightX - 4, footerY - 2, (int)rightSize.X + 8, (int)rightSize.Y + 4);
		bool canGoRight = _currentPage < TotalPages - 1;
		bool rightHovered = canGoRight && rightRect.Contains(Main.mouseX, Main.mouseY);
		Color rightColor = rightHovered ? Color.Yellow : (canGoRight ? Color.White : Color.DarkGray);
		DrawText(spriteBatch, rightArrow, new Vector2(rightX, footerY), rightColor);

		if (leftHovered && Main.mouseLeft && Main.mouseLeftRelease)
		{
			Main.mouseLeftRelease = false;
			_currentPage--;
			SoundEngine.PlaySound(SoundID.MenuTick);
		}

		if (rightHovered && Main.mouseLeft && Main.mouseLeftRelease)
		{
			Main.mouseLeftRelease = false;
			_currentPage++;
			SoundEngine.PlaySound(SoundID.MenuTick);
		}
	}

	private void GetPageRange(out int startIndex, out int count)
	{
		startIndex = _currentPage * ItemsPerPage;
		count = Math.Min(ItemsPerPage, _entries.Count - startIndex);
		if (count < 0)
		{
			count = 0;
		}
	}

	private void OnPylonSelected(StoredPylonEntry entry)
	{
		Close();

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (system == null || !system.TryGetWindowOrigin(out long originX))
		{
			return;
		}

		bool inView = entry.GlobalX >= originX && entry.GlobalX < originX + Main.maxTilesX;
		if (inView)
		{
			int localX = (int)(entry.GlobalX - originX);
			TeleportPylonInfo info = new()
			{
				PositionInTiles = new Point16(localX, entry.Y),
				TypeOfPylon = entry.PylonType
			};
			Main.PylonSystem.RequestTeleportation(info, Main.LocalPlayer);
		}
		else
		{
			system.RequestPylonTeleport(Main.LocalPlayer, _sourceEntry, entry);
		}
	}

	private static string GetPylonName(TeleportPylonType type)
	{
		int itemType = TETeleportationPylon.GetPylonItemTypeFromTileStyle((int)type);
		return Lang.GetItemNameValue(itemType);
	}

	private static void DrawPanel(SpriteBatch spriteBatch, int x, int y, int width, int height)
	{
		DrawFilledRect(spriteBatch, new Rectangle(x, y, width, height), new Color(20, 20, 40, 220));
		DrawRectBorder(spriteBatch, new Rectangle(x, y, width, height), new Color(100, 100, 180, 255));
	}

	private static void DrawFilledRect(SpriteBatch spriteBatch, Rectangle rect, Color color)
	{
		spriteBatch.Draw(TextureAssets.MagicPixel.Value, rect, color);
	}

	private static void DrawText(SpriteBatch spriteBatch, string text, Vector2 position, Color color)
	{
		ChatManager.DrawColorCodedString(spriteBatch, FontAssets.MouseText.Value, text, position, color, 0f, Vector2.Zero, Vector2.One);
	}

	private static void DrawRectBorder(SpriteBatch spriteBatch, Rectangle rect, Color color)
	{
		spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X, rect.Y, rect.Width, BorderThickness), color);
		spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X, rect.Bottom - BorderThickness, rect.Width, BorderThickness), color);
		spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.X, rect.Y, BorderThickness, rect.Height), color);
		spriteBatch.Draw(TextureAssets.MagicPixel.Value, new Rectangle(rect.Right - BorderThickness, rect.Y, BorderThickness, rect.Height), color);
	}

	public override void ClearWorld()
	{
		_visible = false;
		_currentPage = 0;
		_entries.Clear();
		_sourceEntry = default;
		_windowOriginX = 0L;
		_escapeReleased = true;
	}
}
