namespace TerrariaInfiniteWorld.Core.Config;

/// <summary>
/// 无限世界内部配置参数（非用户可见）。
/// 控制窗口重新居中阈值、位移量、动态边界和自动保存间隔。
/// </summary>
public sealed class InfiniteWorldConfig
{
    /// <summary>玩家接近窗口边缘多少图格时触发重新居中。</summary>
    public int RecenterThresholdTiles { get; init; } = 800;

    /// <summary>重新居中时窗口水平位移量（图格）。</summary>
    public int RecenterShiftTiles { get; init; } = 2000;

    /// <summary>动态边界额外预留图格数。</summary>
    public int DynamicBoundaryPaddingTiles { get; init; } = 800;

    /// <summary>自动保存间隔（游戏 tick，60 tick/秒）。</summary>
    public int AutosaveIntervalTicks { get; init; } = 3600;
}
