using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldPlayer : ModPlayer
{
	private const string HasPositionKey = "hasInfiniteWorldPosition";
	private const string GlobalPixelXKey = "infiniteWorldGlobalPixelX";
	private const string PixelYKey = "infiniteWorldPixelY";
	private bool _hasSavedPosition;
	private double _savedGlobalPixelX;
	private float _savedPixelY;
	private bool _restoredPosition;

	public override void Initialize()
	{
		_hasSavedPosition = false;
		_savedGlobalPixelX = 0d;
		_savedPixelY = 0f;
		_restoredPosition = false;
	}

	public override void SaveData(TagCompound tag)
	{
		if (Player.whoAmI != Main.myPlayer)
		{
			return;
		}

		if (TryUpdateSavedPosition())
		{
			tag[HasPositionKey] = true;
			tag[GlobalPixelXKey] = _savedGlobalPixelX;
			tag[PixelYKey] = _savedPixelY;
		}
	}

	public override void LoadData(TagCompound tag)
	{
		_hasSavedPosition = tag.ContainsKey(HasPositionKey) && tag.GetBool(HasPositionKey)
			&& tag.TryGet(GlobalPixelXKey, out _savedGlobalPixelX)
			&& tag.TryGet(PixelYKey, out _savedPixelY);
		_restoredPosition = false;
	}

	public override void OnEnterWorld()
	{
		if (Player.whoAmI != Main.myPlayer)
		{
			return;
		}

		RestoreSavedPosition();
	}

	public override void PostUpdate()
	{
		if (Player.whoAmI != Main.myPlayer)
		{
			return;
		}

		if (!_restoredPosition)
		{
			RestoreSavedPosition();
		}

		TryUpdateSavedPosition();
	}

	private bool TryUpdateSavedPosition()
	{
		if (!_restoredPosition && _hasSavedPosition)
		{
			return true;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryCapturePlayerPosition(Player, out double globalPixelX, out float pixelY))
		{
			return _hasSavedPosition;
		}

		_savedGlobalPixelX = globalPixelX;
		_savedPixelY = pixelY;
		_hasSavedPosition = true;
		return true;
	}

	private void RestoreSavedPosition()
	{
		if (!_hasSavedPosition)
		{
			_restoredPosition = true;
			return;
		}

		InfiniteWorldSystem system = ModContent.GetInstance<InfiniteWorldSystem>();
		if (!system.TryRestorePlayerPosition(Player, _savedGlobalPixelX, _savedPixelY))
		{
			return;
		}

		Main.screenPosition = Player.Center - new Vector2(Main.screenWidth / 2f, Main.screenHeight / 2f);
		_restoredPosition = true;
	}
}
