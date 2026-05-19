using System;
using System.Collections.Generic;
using Terraria.ModLoader.IO;
using TerrariaInfiniteWorld.Core.World;
using TerrariaInfiniteWorld.Core.WorldFeatures;

namespace TerrariaInfiniteWorld.Systems;

/// <summary>
/// 全局世界特征的 TagCompound 序列化/反序列化。
/// 将 <see cref="GlobalWorldFeatureSet"/> 保存到 tModLoader 世界存档的自定义数据中。
/// </summary>
// TODO: 读取时对每个字段做 ContainsKey 检查较冗余，可封装为扩展方法简化代码
internal static class GlobalWorldFeaturePersistence
{
	private const string FeaturesKey = "globalWorldFeatures";

	public static GlobalWorldFeatureSet Load(TagCompound tag)
	{
		GlobalWorldFeatureSet set = new();
		if (!tag.ContainsKey(FeaturesKey))
		{
			return set;
		}

		List<GlobalWorldFeature> features = new();
		foreach (TagCompound featureTag in tag.GetList<TagCompound>(FeaturesKey))
		{
			features.Add(ReadFeature(featureTag));
		}

		set.ReplaceAll(features);
		return set;
	}

	public static void Save(TagCompound tag, GlobalWorldFeatureSet set)
	{
		List<TagCompound> features = new();
		foreach (GlobalWorldFeature feature in set.Features)
		{
			features.Add(WriteFeature(feature));
		}

		tag[FeaturesKey] = features;
	}

	private static TagCompound WriteFeature(GlobalWorldFeature feature)
	{
		return new TagCompound
		{
			["id"] = feature.Id,
			["sourceMod"] = feature.SourceMod,
			["featureKey"] = feature.FeatureKey,
			["kind"] = feature.Kind.ToString(),
			["globalLeft"] = feature.GlobalRange.LeftInclusive,
			["globalRight"] = feature.GlobalRange.RightInclusive,
			["sourceLeft"] = feature.SourceRange.LeftInclusive,
			["sourceRight"] = feature.SourceRange.RightInclusive,
			["minY"] = feature.MinY,
			["maxY"] = feature.MaxY,
			["anchorX"] = feature.AnchorX,
			["anchorY"] = feature.AnchorY,
			["side"] = feature.Side.ToString(),
			["status"] = feature.Status.ToString(),
			["variant"] = feature.Variant,
			["data"] = feature.Data,
			["isSourceIsolated"] = feature.IsSourceIsolated,
			["requiresFirstView"] = feature.RequiresFirstView
		};
	}

	private static GlobalWorldFeature ReadFeature(TagCompound tag)
	{
		GlobalWorldFeatureKind kind = ParseEnum(tag, "kind", GlobalWorldFeatureKind.Custom);
		GlobalWorldFeatureSide side = ParseEnum(tag, "side", GlobalWorldFeatureSide.None);
		GlobalWorldFeatureStatus status = ParseEnum(tag, "status", GlobalWorldFeatureStatus.Reserved);
		long globalLeft = tag.GetLong("globalLeft");
		long globalRight = tag.GetLong("globalRight");
		long sourceLeft = tag.ContainsKey("sourceLeft") ? tag.GetLong("sourceLeft") : globalLeft;
		long sourceRight = tag.ContainsKey("sourceRight") ? tag.GetLong("sourceRight") : globalRight;
		return new GlobalWorldFeature
		{
			Id = tag.ContainsKey("id") ? tag.GetString("id") : string.Empty,
			SourceMod = tag.ContainsKey("sourceMod") ? tag.GetString("sourceMod") : "Terraria",
			FeatureKey = tag.ContainsKey("featureKey") ? tag.GetString("featureKey") : string.Empty,
			Kind = kind,
			GlobalRange = new GlobalRange(globalLeft, globalRight),
			SourceRange = new GlobalRange(sourceLeft, sourceRight),
			MinY = tag.ContainsKey("minY") ? tag.GetInt("minY") : 0,
			MaxY = tag.ContainsKey("maxY") ? tag.GetInt("maxY") : 0,
			AnchorX = tag.ContainsKey("anchorX") ? tag.GetLong("anchorX") : globalLeft,
			AnchorY = tag.ContainsKey("anchorY") ? tag.GetInt("anchorY") : 0,
			Side = side,
			Status = status,
			Variant = tag.ContainsKey("variant") ? tag.GetString("variant") : string.Empty,
			Data = tag.ContainsKey("data") ? tag.GetString("data") : string.Empty,
			IsSourceIsolated = tag.GetBool("isSourceIsolated"),
			RequiresFirstView = tag.GetBool("requiresFirstView")
		};
	}

	private static T ParseEnum<T>(TagCompound tag, string key, T fallback) where T : struct
	{
		if (!tag.ContainsKey(key))
		{
			return fallback;
		}

		return Enum.TryParse(tag.GetString(key), ignoreCase: false, out T value) ? value : fallback;
	}
}
