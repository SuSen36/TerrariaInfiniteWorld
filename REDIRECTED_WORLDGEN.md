# 原版/模组重定向世界生成计划

## 目标

使用正常填充 Terraria 世界的同一套原版与模组世界生成流程来生成新的横向地形，同时保持无限世界活动窗口连续。该方案替代临时世界沙盒思路；后者会让每个 segment 独立生成，从而造成加载和 seam 问题。

## 方向

1. 保持固定大小的活动窗口和 `long` 全局 X 坐标。
2. 把每个进入活动窗口的未加载 strip 视为一个重定向生成范围。
3. 让原版和模组生成代码继续写入正常的 `Main.tile` 缓冲区，但暴露重定向后的坐标：
   - 本地 `Main.tile[x, y]` 写入仍限制在活动窗口内；
   - 全局 X 元数据跟踪 `windowOriginX + x`；
   - 对 `x < 250` 或 `x > Main.maxTilesX - 250` 这类世界边缘假设的检查，不再指向硬世界边界，而是重定向为当前全局范围的生物群系决策。
4. 保留 tModLoader 的 `ModifyWorldGenTasks` 管线以保持模组兼容，而不是重新实现地形规则。
5. 在窗口移动前，把已生成 strip 持久化到 sidecar chunk 存储。

## 实现草案

- 添加一个作用于暴露 strip 的重定向 provider，而不是生成独立世界。
- 添加小型生成上下文，包含 origin X、请求的 chunk 范围和生物群系边界策略。
- 为选定生成 pass 包装 guard，把破坏性写入限制到请求 strip 加重叠区。
- 把海滩/海洋这种“左/右世界边缘”特殊情况转换为由全局 X 驱动的普通生物群系范围决策。
- 保留现有 `OriginalWorldSegmentProvider` 作为回退，直到重定向 pass 被证明稳定。

## 首个已实现步骤

- `GlobalRange` 表示需要生成的暴露全局 X 范围。
- `RedirectedWorldgenContext` 携带活动窗口原点、尺寸、重叠、种子，以及本地/全局 X 转换辅助函数。
- `IRedirectedWorldgenProvider` 已接入 `InfiniteWorldSystem.Recenter`，在窗口原点移动前运行。
- `RedirectedWorldgenProvider` 目前只暴露安全入口和 pass planner；在逐 pass 的重定向图格写入实现前，chunk 恢复仍回退到 `OriginalWorldSegmentProvider`。
- `RedirectedWorldgenPassPlanner` 列出第一批适合 strip-safe 重定向生成的原版 pass 候选。

## 风险

- 原版 `WorldGen` 并不是完全坐标纯粹的；很多 pass 会读取全局 `Main.maxTilesX`、`GenVars`、结构和随机状态。
- 部分模组 pass 可能直接假设有限世界边缘。它们仍应运行，但当读取边缘专用常量时，可能需要兼容 shim。
- 该工作应逐个 pass 推进，先从地表地形和洞穴开始，再进入结构、箱子和图格实体。
