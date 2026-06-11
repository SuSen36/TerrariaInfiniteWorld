using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoMod.Cil;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.GameContent.UI.States;
using Terraria.IO;
using Terraria.Localization;
using Terraria.Map;
using Terraria.ModLoader;
using Terraria.UI;

namespace TerrariaInfiniteWorld.Systems;

public sealed class InfiniteWorldCreationSystem : ModSystem
{
	private const int InfiniteWorldSizeX = 6400;
	private const int InfiniteWorldSizeY = 2400;

	private static readonly ConstructorInfo? TilemapConstructor = typeof(Tilemap).GetConstructor(BindingFlags.NonPublic | BindingFlags.Instance, new[] { typeof(ushort), typeof(ushort) });

	private static GroupOptionButton<InfiniteWorldSizeId>[] _sizeButtons = Array.Empty<GroupOptionButton<InfiniteWorldSizeId>>();
	private static InfiniteWorldSizeId _sizeChoice = InfiniteWorldSizeId.Infinite;
	private static bool _limitsExtended;

	private static MethodInfo? _assignRandomWorldNameMethod;
	private static MethodInfo? _assignRandomWorldSeedMethod;
	private static MethodInfo? _updateInputFieldsMethod;
	private static MethodInfo? _updatePreviewPlateMethod;
	private static FieldInfo? _descriptionTextField;
	private static FieldInfo? _optionSizeField;
	private static FieldInfo? _optionDifficultyField;
	private static FieldInfo? _optionEvilField;

	internal static bool TryGetWorldSizeId(int worldWidth, int worldHeight, out InfiniteWorldSizeId sizeId)
	{
		if (worldWidth == WorldGen.WorldSizeSmallX && worldHeight == WorldGen.WorldSizeSmallY)
		{
			sizeId = InfiniteWorldSizeId.Small;
			return true;
		}

		if (worldWidth == WorldGen.WorldSizeMediumX && worldHeight == WorldGen.WorldSizeMediumY)
		{
			sizeId = InfiniteWorldSizeId.Medium;
			return true;
		}

		if (worldWidth == WorldGen.WorldSizeLargeX && worldHeight == WorldGen.WorldSizeLargeY)
		{
			sizeId = InfiniteWorldSizeId.Large;
			return true;
		}

		if (worldWidth == InfiniteWorldSizeX && worldHeight == InfiniteWorldSizeY)
		{
			sizeId = InfiniteWorldSizeId.Infinite;
			return true;
		}

		sizeId = default;
		return false;
	}

	internal static InfiniteWorldSizeId ResolveWorldSizeId(WorldFileData? worldFileData)
	{
		if (worldFileData != null)
		{
			if (worldFileData.TryGetHeaderData<InfiniteWorldSystem>(out var headerData)
				&& InfiniteWorldSystem.HasInfiniteWorldHeaderTag(headerData))
			{
				return InfiniteWorldSizeId.Infinite;
			}

			if (TryGetWorldSizeId(worldFileData.WorldSizeX, worldFileData.WorldSizeY, out InfiniteWorldSizeId fileSizeId))
			{
				return fileSizeId;
			}
		}

		if (TryGetWorldSizeId(Main.maxTilesX, Main.maxTilesY, out InfiniteWorldSizeId currentSizeId))
		{
			return currentSizeId;
		}

		return InfiniteWorldSizeId.Large;
	}

	internal static bool IsInfiniteWorld(WorldFileData? worldFileData)
	{
		return ResolveWorldSizeId(worldFileData) == InfiniteWorldSizeId.Infinite;
	}

	internal static bool IsInfiniteWorld(int worldWidth, int worldHeight)
	{
		return TryGetWorldSizeId(worldWidth, worldHeight, out InfiniteWorldSizeId sizeId)
			&& sizeId == InfiniteWorldSizeId.Infinite;
	}

	public override void Load()
	{
		if (!TrySetWorldLimit(Main.maxTilesX, Main.maxTilesY))
		{
			Mod.Logger.Warn("Could not extend world creation limits for the Infinite world size option.");
			return;
		}

		_limitsExtended = true;
		On_UIWorldCreation.SetDefaultOptions += OnSetDefaultOptions;
		On_UIWorldCreation.AddWorldSizeOptions += OnAddWorldSizeOptions;
		On_UIWorldCreation.UpdateSliders += OnUpdateSliders;
		On_WorldFileData.SetWorldSize += OnSetWorldSize;
		On_WorldFileData.GetFullSeedText += OnGetFullSeedText;
		On_WorldGen.GetWorldSize += OnGetWorldSize;
		IL_UIWorldCreation.FinishCreatingWorld += ILFinishCreatingWorld;
	}

	public override void Unload()
	{
		if (_limitsExtended)
		{
			On_UIWorldCreation.SetDefaultOptions -= OnSetDefaultOptions;
			On_UIWorldCreation.AddWorldSizeOptions -= OnAddWorldSizeOptions;
			On_UIWorldCreation.UpdateSliders -= OnUpdateSliders;
			On_WorldFileData.SetWorldSize -= OnSetWorldSize;
			On_WorldFileData.GetFullSeedText -= OnGetFullSeedText;
			On_WorldGen.GetWorldSize -= OnGetWorldSize;
			IL_UIWorldCreation.FinishCreatingWorld -= ILFinishCreatingWorld;
			TrySetWorldLimit(Main.maxTilesX, Main.maxTilesY);
		}

		_sizeButtons = Array.Empty<GroupOptionButton<InfiniteWorldSizeId>>();
		_sizeChoice = InfiniteWorldSizeId.Infinite;
		_limitsExtended = false;
		_assignRandomWorldNameMethod = null;
		_assignRandomWorldSeedMethod = null;
		_updateInputFieldsMethod = null;
		_updatePreviewPlateMethod = null;
		_descriptionTextField = null;
		_optionSizeField = null;
		_optionDifficultyField = null;
		_optionEvilField = null;
	}

	private static bool TrySetWorldLimit(int worldWidth, int worldHeight)
	{
		if (TilemapConstructor == null)
		{
			return false;
		}

		int requestedWidth = Math.Max(worldWidth, Main.maxTilesX);
		int requestedHeight = Math.Max(worldHeight, Main.maxTilesY);
		int tileWidth = ((requestedWidth - 1) / Main.sectionWidth + 1) * Main.sectionWidth;
		int tileHeight = ((requestedHeight - 1) / Main.sectionHeight + 1) * Main.sectionHeight;
		if (Main.Map == null || Main.Map.MaxWidth < tileWidth || Main.Map.MaxHeight < tileHeight)
		{
			Main.Map = new WorldMap(tileWidth, tileHeight);
		}

		if (Main.tile.Width < tileWidth || Main.tile.Height < tileHeight)
		{
			Main.tile = (Tilemap)TilemapConstructor.Invoke(new object[]
			{
				(ushort)tileWidth,
				(ushort)tileHeight
			});
		}

		if (Main.instance != null)
		{
			int mapWidth = Math.Max(5, requestedWidth / Main.textureMaxWidth + 2);
			int mapHeight = Math.Max(3, requestedHeight / Main.textureMaxHeight + 2);
			if (Main.instance.mapTarget == null || Main.mapTargetX < mapWidth || Main.mapTargetY < mapHeight)
			{
				Main.mapTargetX = mapWidth;
				Main.mapTargetY = mapHeight;
				Main.instance.mapTarget = new RenderTarget2D[mapWidth, mapHeight];
				Main.initMap = new bool[mapWidth, mapHeight];
				Main.mapWasContentLost = new bool[mapWidth, mapHeight];
			}
		}

		return true;
	}

	private static void OnSetDefaultOptions(On_UIWorldCreation.orig_SetDefaultOptions orig, UIWorldCreation self)
	{
		AssignRandomWorldName(self);
		AssignRandomWorldSeed(self);
		UpdateInputFields(self);

		_sizeChoice = InfiniteWorldSizeId.Infinite;
		SetWorldCreationField(self, ref _optionSizeField, "_optionSize", 2);
		SetWorldCreationField(self, ref _optionDifficultyField, "_optionDifficulty", Main.ActivePlayerFileData.Player.difficulty == 3 ? 3 : 0);
		SetWorldCreationField(self, ref _optionEvilField, "_optionEvil", 0);

		foreach (GroupOptionButton<InfiniteWorldSizeId> button in _sizeButtons)
		{
			button.SetCurrentOption(_sizeChoice);
		}

		Array? difficultyButtons = typeof(UIWorldCreation).GetField("_difficultyButtons", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(self) as Array;
		if (difficultyButtons != null)
		{
			int difficultyChoice = Main.ActivePlayerFileData.Player.difficulty == 3 ? 3 : 0;
			foreach (object? button in difficultyButtons)
			{
				if (button == null)
				{
					continue;
				}

				button.GetType().GetMethod("SetCurrentOption", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(
					button,
					new[] { Enum.ToObject(button.GetType().GenericTypeArguments[0], difficultyChoice) });
			}
		}

		Array? evilButtons = typeof(UIWorldCreation).GetField("_evilButtons", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(self) as Array;
		if (evilButtons != null)
		{
			foreach (object? button in evilButtons)
			{
				if (button == null)
				{
					continue;
				}

				button.GetType().GetMethod("SetCurrentOption", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(
					button,
					new[] { Enum.ToObject(button.GetType().GenericTypeArguments[0], 0) });
			}
		}

		UpdatePreviewPlate(self);
	}

	private static void OnAddWorldSizeOptions(On_UIWorldCreation.orig_AddWorldSizeOptions orig, UIWorldCreation self, UIElement container, float accumulatedHeight, UIElement.MouseEvent clickEvent, string tagGroup, float usableWidthPercent)
	{
		TerrariaInfiniteWorld mod = ModContent.GetInstance<TerrariaInfiniteWorld>();
		InfiniteWorldSizeId[] sizes =
		{
			InfiniteWorldSizeId.Small,
			InfiniteWorldSizeId.Medium,
			InfiniteWorldSizeId.Large,
			InfiniteWorldSizeId.Infinite
		};
		LocalizedText[] titles =
		{
			Lang.menu[92],
			Lang.menu[93],
			Lang.menu[94],
			Language.GetOrRegister(mod.GetLocalizationKey("UI.WorldSizeInfinite"), () => "Infinite")
		};
		LocalizedText[] descriptions =
		{
			Language.GetText("UI.WorldDescriptionSizeSmall"),
			Language.GetText("UI.WorldDescriptionSizeMedium"),
			Language.GetText("UI.WorldDescriptionSizeLarge"),
			Language.GetOrRegister(mod.GetLocalizationKey("UI.WorldDescriptionSizeInfinite"), () => "Built for endless exploration and limitless resources.")
		};
		Color[] colors =
		{
			Color.Cyan,
			Color.Lerp(Color.Cyan, Color.LimeGreen, 0.5f),
			Color.LimeGreen,
			Color.Gold
		};
		string[] icons =
		{
			"Images/UI/WorldCreation/IconSizeSmall",
			"Images/UI/WorldCreation/IconSizeMedium",
			"Images/UI/WorldCreation/IconSizeLarge",
			"Images/UI/WorldCreation/IconSizeLarge"
		};

		_sizeButtons = new GroupOptionButton<InfiniteWorldSizeId>[sizes.Length];
		for (int i = 0; i < _sizeButtons.Length; i++)
		{
			GroupOptionButton<InfiniteWorldSizeId> button = new(sizes[i], titles[i], descriptions[i], colors[i], icons[i], 1f, 1f, 16f)
			{
				Width = StyleDimension.FromPixelsAndPercent(-1 * (_sizeButtons.Length - 1), 1f / _sizeButtons.Length * usableWidthPercent),
				Left = StyleDimension.FromPercent(1f - usableWidthPercent),
				HAlign = (float)i / (_sizeButtons.Length - 1)
			};
			button.Top.Set(accumulatedHeight, 0f);
			button.SetSnapPoint(tagGroup, i);
			button.OnLeftMouseDown += (_, element) => ClickSizeOption(self, element);
			button.OnMouseOver += (_, element) => ShowOptionDescription(self, element);
			button.OnMouseOut += (_, _) => ClearOptionDescription(self);
			container.Append(button);
			_sizeButtons[i] = button;
		}
	}

	private static void OnUpdateSliders(On_UIWorldCreation.orig_UpdateSliders orig, UIWorldCreation self)
	{
		foreach (GroupOptionButton<InfiniteWorldSizeId> button in _sizeButtons)
		{
			button.SetCurrentOption(_sizeChoice);
		}

		Array? difficultyButtons = typeof(UIWorldCreation).GetField("_difficultyButtons", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(self) as Array;
		if (difficultyButtons != null)
		{
			foreach (object? button in difficultyButtons)
			{
				if (button == null)
				{
					continue;
				}

				FieldInfo? choiceField = button.GetType().GetField("_optionDifficulty", BindingFlags.Instance | BindingFlags.NonPublic);
				if (choiceField == null)
				{
					continue;
				}

				button.GetType().GetMethod("SetCurrentOption", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(
					button,
					new[] { Enum.ToObject(button.GetType().GenericTypeArguments[0], choiceField.GetValue(button) ?? 0) });
			}
		}

		Array? evilButtons = typeof(UIWorldCreation).GetField("_evilButtons", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(self) as Array;
		if (evilButtons != null)
		{
			foreach (object? button in evilButtons)
			{
				if (button == null)
				{
					continue;
				}

				FieldInfo? choiceField = button.GetType().GetField("_optionEvil", BindingFlags.Instance | BindingFlags.NonPublic);
				if (choiceField == null)
				{
					continue;
				}

				button.GetType().GetMethod("SetCurrentOption", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.Invoke(
					button,
					new[] { Enum.ToObject(button.GetType().GenericTypeArguments[0], choiceField.GetValue(button) ?? 0) });
			}
		}
	}

	private static void OnSetWorldSize(On_WorldFileData.orig_SetWorldSize orig, WorldFileData self, int x, int y)
	{
		TrySetWorldLimit(x, y);
		if (IsInfiniteWorld(x, y))
		{
			TerrariaInfiniteWorld mod = ModContent.GetInstance<TerrariaInfiniteWorld>();
			self._worldSizeName = Language.GetOrRegister(mod.GetLocalizationKey("UI.WorldSizeInfinite"), () => "Infinite");
			return;
		}

		orig(self, x, y);
	}

	private static int OnGetWorldSize(On_WorldGen.orig_GetWorldSize orig)
	{
		if (IsInfiniteWorld(Main.maxTilesX, Main.maxTilesY))
		{
			return 3;
		}

		return orig();
	}

	private static string OnGetFullSeedText(On_WorldFileData.orig_GetFullSeedText orig, WorldFileData self, bool allowCropping)
	{
		if (!IsInfiniteWorld(self.WorldSizeX, self.WorldSizeY))
		{
			return orig(self, allowCropping);
		}

		int sizeValue = 4;
		int evilValue = self.HasCorruption ? 1 : self.HasCrimson ? 2 : 0;
		int difficultyValue = self.GameMode + 1;
		string seedText = self.SeedText;
		if (allowCropping)
		{
			seedText = Terraria.GameContent.FontAssets.MouseText.Value.CreateCroppedText(seedText, 340f);
		}

		return $"{sizeValue}.{difficultyValue}.{evilValue}.{seedText}";
	}

	private static void ILFinishCreatingWorld(ILContext il)
	{
		TerrariaInfiniteWorld mod = ModContent.GetInstance<TerrariaInfiniteWorld>();
		ILCursor cursor = new(il);
		if (!cursor.TryGotoNext(MoveType.After, instruction => instruction.MatchCallOrCallvirt(typeof(WorldGen), nameof(WorldGen.setWorldSize))))
		{
			mod.Logger.Error("Failed to find WorldGen.setWorldSize in UIWorldCreation.FinishCreatingWorld.");
			return;
		}

		cursor.EmitDelegate(() =>
		{
			if (_sizeChoice != InfiniteWorldSizeId.Infinite)
			{
				return;
			}

			Main.maxTilesX = InfiniteWorldSizeX;
			Main.maxTilesY = InfiniteWorldSizeY;
			TrySetWorldLimit(Main.maxTilesX, Main.maxTilesY);
			WorldGen.setWorldSize();
		});
	}

	private static void AssignRandomWorldName(UIWorldCreation self)
	{
		_assignRandomWorldNameMethod ??= typeof(UIWorldCreation).GetMethod("AssignRandomWorldName", BindingFlags.Instance | BindingFlags.NonPublic);
		_assignRandomWorldNameMethod?.Invoke(self, Array.Empty<object>());
	}

	private static void AssignRandomWorldSeed(UIWorldCreation self)
	{
		_assignRandomWorldSeedMethod ??= typeof(UIWorldCreation).GetMethod("AssignRandomWorldSeed", BindingFlags.Instance | BindingFlags.NonPublic);
		_assignRandomWorldSeedMethod?.Invoke(self, Array.Empty<object>());
	}

	private static void UpdateInputFields(UIWorldCreation self)
	{
		_updateInputFieldsMethod ??= typeof(UIWorldCreation).GetMethod("UpdateInputFields", BindingFlags.Instance | BindingFlags.NonPublic);
		_updateInputFieldsMethod?.Invoke(self, Array.Empty<object>());
	}

	private static void ClearOptionDescription(UIWorldCreation self)
	{
		_descriptionTextField ??= typeof(UIWorldCreation).GetField("_descriptionText", BindingFlags.Instance | BindingFlags.NonPublic);
		(_descriptionTextField?.GetValue(self) as UIText)?.SetText(Language.GetText("UI.WorldDescriptionDefault"));
	}

	private static void UpdatePreviewPlate(UIWorldCreation self)
	{
		_updatePreviewPlateMethod ??= typeof(UIWorldCreation).GetMethod("UpdatePreviewPlate", BindingFlags.Instance | BindingFlags.NonPublic);
		_updatePreviewPlateMethod?.Invoke(self, Array.Empty<object>());
	}

	private static void ClickSizeOption(UIWorldCreation self, UIElement listeningElement)
	{
		if (listeningElement is not GroupOptionButton<InfiniteWorldSizeId> button)
		{
			return;
		}

		SetWorldCreationField(self, ref _optionSizeField, "_optionSize", Math.Min((int)button.OptionValue, 2));
		_sizeChoice = button.OptionValue;
		foreach (GroupOptionButton<InfiniteWorldSizeId> sizeButton in _sizeButtons)
		{
			sizeButton.SetCurrentOption(button.OptionValue);
		}

		UpdatePreviewPlate(self);
	}

	private static void ShowOptionDescription(UIWorldCreation self, UIElement listeningElement)
	{
		LocalizedText? text = (listeningElement as GroupOptionButton<InfiniteWorldSizeId>)?.Description;
		if (text == null)
		{
			return;
		}

		_descriptionTextField ??= typeof(UIWorldCreation).GetField("_descriptionText", BindingFlags.Instance | BindingFlags.NonPublic);
		(_descriptionTextField?.GetValue(self) as UIText)?.SetText(text);
	}

	private static void SetWorldCreationField(UIWorldCreation self, ref FieldInfo? field, string fieldName, int value)
	{
		field ??= typeof(UIWorldCreation).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		if (field == null)
		{
			return;
		}

		field.SetValue(self, Enum.ToObject(field.FieldType, value));
	}
}
