namespace TerrariaInfiniteWorld.Core.Chunks;

/// <summary>
/// chunk 生成步骤的抽象基类。设计参考原版 <c>Terraria.WorldBuilding.GenPass</c>，
/// 每个 pass 代表地形生成流水线中的一个独立步骤。
/// <para/>
/// 其他模组可以创建 <see cref="ChunkGenPass"/> 子类，
/// 通过 <c>ModifyChunkGenTasks</c> 钩子将自定义步骤插入生成流水线。
/// </summary>
public abstract class ChunkGenPass
{
	/// <summary>步骤名称，用于查找和排序。</summary>
	public string Name { get; }

	/// <summary>步骤权重，用于进度条计算（与原版 GenPass.Weight 一致）。</summary>
	public double Weight { get; }

	/// <summary>是否启用。禁用的步骤在执行时会被跳过。</summary>
	public bool Enabled { get; private set; } = true;

	/// <summary>
	/// 是否为世界级 pass。世界级 pass 放置跨 chunk 的大型特征（沙漠、浮空岛等），
	/// 原版只执行一次，在无限世界中需要通过特征注册表 + chunk 过滤执行。
	/// </summary>
	public bool IsWorldScope { get; }

	protected ChunkGenPass(string name, double weight, bool isWorldScope = false)
	{
		Name = name;
		Weight = weight;
		IsWorldScope = isWorldScope;
	}

	/// <summary>子类实现具体的生成逻辑。</summary>
	protected internal abstract void ApplyPass(ChunkGenContext context);

	/// <summary>执行此步骤。</summary>
	public void Apply(ChunkGenContext context)
	{
		ApplyPass(context);
	}

	/// <summary>禁用此步骤。</summary>
	public void Disable()
	{
		Enabled = false;
	}

	internal void Reset()
	{
		Enabled = true;
	}
}