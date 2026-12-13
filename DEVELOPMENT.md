# 开发计划

## 已实现基础

- tModLoader 模组骨架。
- 用于确定性 chunk 坐标的 chunk 模型。
- 与 Terraria section 对齐的 200x150 chunk 几何；全局横向坐标为 `long`，`ActiveWindow` 是唯一运行时视图与坐标权威。
- 基于 `.twld + TagCompound` 的 chunk 序列化与存储：`ChunkFormatVersion = 8`，版本不匹配或校验和不符时抛 `InvalidDataException` 拒绝加载（`ChunkSerializer.cs:20,281-288`）。
- 原版风格持久世界对象的 chunk `.twld` 数据：箱子物品/名称、告示牌文本、图格实体、加权压力板、已保存 NPC/城镇 NPC、地图探索、液体更新队列、模组图格/墙身份，以及人体模型装备、物品展示框等 tModLoader 容器扩展。物品、NPC、图格实体、地图、模组方块和容器 payload 通过 tModLoader 风格 tag 保存，从而在不为每个模组硬编码字段的情况下保留模组数据。
- 原版 worldgen 重定向：原版生成 pass 已整体落地为 `RegionalTerrain` 层链（`RegionalMarbleVersion=32`，`GeneratorVersion=RegionalFinalCleanupVersion=115`，`_batch` 84 层），在 chunk 管线内按阶段推进，无独立临时世界。
- 原版 segment 生成器架构，包含安全核心宽度、重叠边距、provider 缓存和相邻 segment 预取 hook。
- 异步/预加载 chunk 队列：`AsyncChunkGenerationPump` + `IChunkGeneratorPreloader`，预加载阈值由 `PreloadRefreshTicks` 驱动列级预取。
- 脏 chunk 跟踪：`DirtyChunkTracker` + `DirtyChunkTileSystem`（GlobalTile 钩子），仅 dirty chunk 参与保存与刷新。
- 地图：全局地图探索按 chunk 边界存储（`InfiniteWorldPlayerMapSystem.Storage`），经 `WorldMap.Load/Save` 钩子捕获与恢复；`InfiniteWorldMapSystem` 处理窗口平移后的地图刷新。
- 游戏内调试覆盖层：`InfiniteWorldDebugOverlaySystem` 显示 `originX`、玩家 `globalX`、chunk 网格与重定位阈值；另有 `InfiniteWorldDebugMapLayer` 与 `InfiniteWorldInfoDisplay`。
- `ModSystem` 集成：
  - 在 tModLoader 世界数据中保存 `originX` 与窗口布局；
  - 将活动世界切分到 chunk 文件；
  - 把已保存/已生成 chunk 重新加载到活动窗口；
  - 单人与服务器的横向重定位与预加载。
- 多人同步层：
  - 窗口布局握手：`LayoutHandoff` 状态机与 `PrepareLayout/LayoutPrepared/LayoutReady/LayoutAcknowledged/LayoutProjected/CancelLayout` 包，revision 校验、超时踢出与取消广播；
  - 窗口平移走独立 `WorldSections` 管理器切换，进服/传送/重生按落位中心补齐各连接缺失的 section，不使用 `Netplay.ResetSections()`；
  - 服务端按当前或来源布局校验 tile 坐标消息（`RejectWorldPacket` 覆盖放置/破坏、液体、导线、箱子、告示牌、门、开关、PaintTile/Wall、图格实体等），越界操作拒绝并按 chunk 分块重发正确投影；
  - 后加入玩家先收窗口布局再按出生点选择首批 section；
  - 多玩家边缘冲突：`TryRecenterAroundPlayers` 仅在所有活跃玩家需求方向一致时整体移窗，否则按最外侧玩家分段重定位；
  - 传送与重生先移窗再落位，复活钩子覆盖局部床坐标。

## 已知限制

- 这还不是完整可玩的无限世界版本。
- 多人握手、section 补发与越界拒绝已实现，但大型 section 流式加载、后加入压力场景和相反方向移窗冲突仍需要游戏内多人验证；发布前必须在 tModLoader 实际联机测试。
- NPC、物品、弹幕、城镇 NPC 房屋和入侵/事件位置的长期全局坐标持久化尚未迁移；窗口平移期的实体投影与在途物品重映射已实现（`InfiniteWorldSystem.SegmentEntities.cs`、`ProjectPendingItem`）。
- 活动窗口之外的图鉴/世界事件状态仍需要专门的序列化流程。
- tModLoader `TileIO` 是 internal 且以整个世界为单位，因此 chunk 持久化会为模组图格/墙身份以及可限定到图格/实体的世界保存容器扩展保存等价的 chunk-local tag。模组图格实体仍使用自己的 `SaveData`/`LoadData`。
- 原版 worldgen 重定向已由 `RegionalTerrain` 层链取代临时世界沙盒方案（独立生成会产生拼接 seam 与加载问题）。剩余工作为对照 `SRC/1.4.4.9/Terraria/WorldGen.cs` 的 `AddGenerationPass` 全列表补齐遗漏或降级实现的 pass。
- 小地图/大地图尚无全局 X 偏移显示；多人地图同步策略尚未确认。

## 下一步实现里程碑

1. 验证与目标稳定版 tModLoader API 的兼容性。
2. 在需要 chunk 感知行为的全局状态上，添加图鉴、击杀计数和世界事件 `.twld` 持久化。
3. 将 NPC、物品、弹幕、城镇 NPC 房屋和入侵/事件位置迁移为全局坐标持久化；窗口平移时只投影当前活动窗口内实体。
4. 对照 1.4.4.9 `AddGenerationPass` 全列表，为尚未覆盖或降级实现的 pass 建立清单并补齐；为每个 pass 标注全局结构状态与世界边缘依赖。
5. 将海洋、丛林神庙、微光、猩红/腐化蔓延、陨石和硬模式 V 型转化抽象为可持久化的全局 world feature；地牢入口/NPC、城镇 NPC 房屋、血肉墙已独立成系统。
6. 为小地图/大地图添加全局 X 偏移显示；确认多人地图同步按玩家访问过的全局 chunk 分批同步的策略。
7. 调试 overlay 补充已同步 section 范围与最近一次窗口同步 revision/tick 显示。
8. 审计存量代码中直接使用 `player.position.X`、`npc.position.X`、tile X 的坐标转换遗漏 `originX` 的调用点。
9. 为 chunk 存储补充旧版本迁移入口与损坏 chunk 隔离（当前仅整体拒绝加载）；添加 chunk 备份轮换与恢复命令。
10. 添加开发者命令：跳转全局 X、强制保存/加载 chunk、打印 chunk 状态（当前无 `ModCommand` 注册）。
11. 添加可自动化的 tModLoader 集成测试：单人移动、多人进服、窗口平移、传送、放置/破坏方块、重登恢复（`tools/` 已有脚本基础）。
12. 强化多人 section 流式加载、后加入和相反方向移窗冲突的游戏内验证。
