# 开发计划

## 已实现基础

- tModLoader 模组骨架。
- 用于确定性 chunk 坐标的 chunk 模型。
- 与 Terraria section 对齐的 200x150 chunk 几何。
- 带原子文件写入的二进制 chunk 序列化器。
- 按 32x32 chunk region 分组的 sidecar chunk 存储。
- 原版风格持久世界对象的 chunk sidecar 数据：箱子物品/名称、告示牌文本、图格实体、加权压力板、已保存 NPC/城镇 NPC、地图探索、液体更新队列、模组图格/墙身份，以及人体模型装备、物品展示框等 tModLoader 容器扩展。物品、NPC、图格实体、地图、模组方块和容器 payload 通过 tModLoader 风格 tag 保存，从而在不为每个模组硬编码字段的情况下保留模组数据。
- 原版 segment 生成器架构，包含安全核心宽度、重叠边距、provider 缓存和相邻 segment 预取 hook。
- `ModSystem` 集成：
  - 在 tModLoader 世界数据中保存 `originX`；
  - 将活动世界切分到 chunk 文件；
  - 把已保存/已生成 chunk 重新加载到活动窗口；
  - 尝试单人横向重定位。
- 标准 tModLoader ModSources 目录结构，没有单独测试模块。
- 实验性多人层：服务器负责重定位，并向客户端同步活动窗口原点和玩家全局位置。

## 已知限制

- 这还不是完整可玩的无限世界版本。
- 多人支持仍是实验性的。活动窗口由服务器权威控制，并且玩家全局位置会同步，但大型图格 section 流式加载、后加入压力场景和冲突解决仍需要游戏内多人验证。
- 活动窗口之外的图鉴/世界事件状态仍需要专门的序列化流程。
- tModLoader `TileIO` 是 internal 且以整个世界为单位，因此 chunk 持久化会为模组图格/墙身份以及可限定到图格/实体的世界保存容器扩展保存等价的 chunk-local tag。模组图格实体仍使用自己的 `SaveData`/`LoadData`。
- 重定位实现刻意保持简单，发布前必须在 tModLoader 内测试。
- 当前 provider 是兼容桥接层，会从捕获的原始世界 chunk 读取。临时世界沙盒方案已移除，因为独立生成的世界会产生拼接/seam 和加载问题。首选的下一个 provider 应该把原版/模组 worldgen 的边界假设重定向到活动窗口的 `long` 全局 X 范围，使生成地形连续，同时仍使用原版/模组生成流程。

## 下一步实现里程碑

1. 验证与目标稳定版 tModLoader API 的兼容性。
2. 在需要 chunk 感知行为的全局状态上，添加图鉴、击杀计数和世界事件 sidecar 持久化。
3. 添加脏 chunk 跟踪，替代每次刷新所有活动 chunk。
4. 添加玩家边界/相机行为 hook。
5. 添加游戏内调试覆盖层，显示全局坐标和已加载 chunk 范围。
6. 为暴露的活动窗口 strip 实现原版/模组重定向 worldgen 流程，避免拼接独立临时世界。
7. 验证并强化多人 section 流式加载、后加入和多个玩家推动相反活动窗口边缘的场景。
8. 添加专门的存档损坏恢复和 chunk 备份轮换。
