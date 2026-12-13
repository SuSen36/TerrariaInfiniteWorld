# TODO

基于 Terraria / tModLoader 源码中世界数据同步、section 流式加载、传送、地图和 worldgen 管线的接口梳理，后续完善优先级如下。

## 参考的原版接口

- 多人世界数据：`MessageID.WorldData` 会发送固定 `Main.maxTilesX/maxTilesY`、世界状态以及 `WorldIO.SendModData`；客户端在 `WorldIO.ReceiveModData` 中接收模组世界状态。
- 初始进服瓦片：客户端请求出生点附近 section 后，服务端通过 `NetMessage.SendSection` 发送 200x150 tile section。
- 运行中 section：`RemoteClient.TileSections` 记录每个客户端已加载 section；`RemoteClient.CheckSection(playerIndex, position, fluff)` 是传送或视角脱离玩家时的原版补 section 入口；`Netplay.ResetSections()` 用于大范围世界变化后让所有客户端重新接收 section。
- 玩家同步：`MessageID.PlayerControls` 同步玩家本地坐标和控制状态；`PlayerLoader.SyncPlayer` 是 tModLoader 的玩家模组数据同步入口。
- 传送同步：`MessageID.TeleportEntity` 在服务端传送玩家时会先 `RemoteClient.CheckSection` 再广播传送。
- 地图：`Main.Map` / `WorldMap` 仍按固定 `Main.maxTilesX/maxTilesY` 分配，不能直接表达无限全局 X。
- 世界生成：原版 pass 通过 `WorldGen.VanillaGenPasses`、`WorldGenerator`、`PassLegacy` 和 tModLoader worldgen task 修改点组织，后续 strip 生成应尽量复用这套管线。

## P0：多人稳定性

- [x] 为活动窗口同步建立明确握手：已实现 `LayoutHandoff` 状态机与 `PrepareLayout/LayoutPrepared/LayoutReady/LayoutAcknowledged/LayoutProjected/CancelLayout` 包，带 revision 校验、超时踢出与取消广播（`InfiniteWorldSystem.Network.cs`）。
- [x] 窗口平移后的 section 同步不再全量 `Netplay.ResetSections()`：平移走独立 `WorldSections` 管理器切换，进服/传送/重生按落位中心补齐各连接缺失的 section（`InfiniteWorldSystem.cs:2634,2708`）。
- [x] 后加入玩家场景：客户端先收窗口布局，再按出生点选择首批 section；入场未完成前拦截常规布局广播，超时 boot（`AwaitingRestoreAck`/`JoinTarget`/`JoinPlaced`，`InfiniteWorldSystem.cs:2749,3023`）。
- [x] 多玩家两侧边缘冲突：`TryRecenterAroundPlayers` 只在所有活跃玩家需求方向一致时整体移窗；存在反向需求时锁定窗口，按最外侧玩家分段重定位（`InfiniteWorldSystem.cs:3104-3142`）。
- [x] 多人调试信息：`InfiniteWorldDebugOverlaySystem` 显示 `originX`、玩家 `globalX`、chunk 网格与重定位阈值（`InfiniteWorldDebugOverlaySystem.cs:202-242`）。
- [ ] overlay 补充已同步 section 范围与最近一次窗口同步 revision/tick 显示。

## P1：坐标和网络包兼容

- [ ] 统一封装本地坐标与全局坐标转换，避免各系统直接使用 `player.position.X`、`npc.position.X`、tile X 时遗漏 `originX`；对存量调用点做一次遗漏审计。
- [x] 审计发送 tile 坐标的消息：`RejectWorldPacket` 已覆盖放置/破坏、液体、导线（含 MassWireOperation）、箱子开/物品/改名、告示牌、门、开关、PaintTile/Wall、TileSquare、图格实体放置与交互等消息，按当前或来源布局校验目标矩形并标脏（`InfiniteWorldSystem.Network.cs:192-327`）。
- [x] 传送与重生先保证目标 section 已同步再落位：传送/重生先移窗再补齐 section，复活钩子覆盖局部床坐标，入场传送由 `AwaitingRestoreAck` 门控（`InfiniteWorldSystem.Respawn.cs`、`InfiniteWorldMapSystem.Teleport.cs`、`InfiniteWorldSystem.cs:2708`）。
- [ ] NPC、物品、弹幕、城镇 NPC 房屋和入侵/事件位置的长期全局坐标持久化仍待迁移；窗口平移期的实体投影与在途物品重映射已完成（`InfiniteWorldSystem.SegmentEntities.cs`、`ProjectPendingItem`）。
- [x] 服务端拒绝越界或陈旧窗口的客户端操作：`RejectWorldPacket`/`RejectPendingLayoutPacket` 拦截越界与交接期包，被拒区域按 chunk 分块重发正确投影（`ResendRejectedTiles`）。

## P1：地图和探索

- [x] 全局地图探索保存：`InfiniteWorldPlayerMapSystem.Storage` 按窗口边界存取探索数据，经 `WorldMap.Load/Save` 钩子捕获与恢复（`InfiniteWorldPlayerMapSystem.cs:56-57,95`）。
- [ ] 为小地图/大地图添加全局 X 偏移显示：未落地（`InfiniteWorldMapSystem.Parchment.cs` 仅有视口裁剪，无偏移标注）；窗口平移后当前窗口地图刷新已由 section 重绘与探索数据恢复覆盖。
- [ ] 多人地图同步：确认服务端按玩家访问过的全局 chunk 分批同步的策略是否已由 per-player 存储覆盖；未覆盖部分补齐。

## P1：世界生成和 chunk 生命周期

- [x] 原版 pass 重定向写入：已整体落地为 `RegionalTerrain` 层链（`RegionalMarbleVersion=32`，`GeneratorVersion=RegionalFinalCleanupVersion=115`，`_batch` 84 层），原 `REDIRECTED_WORLDGEN.md` 计划被该实现取代。
- [ ] 对照 `SRC/1.4.4.9/Terraria/WorldGen.cs` 的 `AddGenerationPass` 全列表，为尚未覆盖或降级实现的 pass 建立清单并补齐。
- [ ] 将海洋、丛林神庙、微光、猩红/腐化蔓延、陨石和硬模式 V 型转化抽象为可持久化的全局 world feature；地牢入口/NPC、城镇 NPC 房屋、血肉墙已独立成系统（`InfiniteWorldSystem.DungeonEntrance/DungeonNpc`、`InfiniteWorldTownNpcHome`、`InfiniteWorldWallOfFlesh`）。
- [x] 异步/预加载 chunk 队列：`AsyncChunkGenerationPump` + `IChunkGeneratorPreloader`，预加载阈值由 `PreloadRefreshTicks` 驱动，避免主线程重 IO 与长时间 worldgen。
- [x] 脏 chunk 跟踪：`DirtyChunkTracker` + `DirtyChunkTileSystem`（GlobalTile 钩子），仅 dirty chunk 参与保存与刷新（`InfiniteWorldSystem.cs:3569,3620`）。

## P2：存档、恢复和开放兼容性

- [x] 为 `.twld` chunk 存储增加 schema version：`ChunkFormatVersion = 8` 已写入且版本不匹配/校验和不符时抛 `InvalidDataException` 拒绝加载（`ChunkSerializer.cs:20,152,281-288`）。
- [ ] 补充迁移入口与损坏 chunk 隔离机制：当前仅整体拒绝加载，无旧版本升级迁移路径，单个损坏 chunk 会阻断而非隔离。
- [ ] 增加 chunk 备份轮换与恢复命令，避免窗口平移期间崩溃导致活动窗口和 `.twld` 数据不一致。
- [ ] 增加开发者命令：跳转全局 X、强制保存/加载 chunk、打印 chunk 状态、重置客户端 sections（当前无 `ModCommand` 注册）。
- [ ] 增加可自动化的 tModLoader 集成测试脚本：单人移动、多人进服、窗口平移、传送、放置/破坏方块、重登恢复（`tools/` 已有脚本基础，可复用）。
