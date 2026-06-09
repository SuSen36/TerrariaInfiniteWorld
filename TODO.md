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

- [ ] 为活动窗口同步建立明确握手：服务端发送窗口状态后，客户端确认已应用窗口元数据，再由服务端触发 section 补发，避免窗口原点与瓦片 section 的包顺序/加载状态产生竞态。
- [ ] 将窗口平移后的 section 同步从全量 `Netplay.ResetSections()` 优化为“仅失效受影响 section/strip”，保留全量重置作为安全回退。
- [ ] 覆盖后加入玩家场景：玩家加入时应先收到当前 `originX`，再按当前活动窗口请求出生点和玩家附近 section。
- [ ] 处理多玩家位于活动窗口两侧边缘的冲突：定义服务端窗口移动策略，例如锁定到最外侧活跃玩家、排队移动、或阻止相反方向抖动。
- [ ] 增加多人调试信息：服务端/客户端显示 `originX`、本地 X、全局 X、已同步 section 范围和最近一次窗口同步 tick。

## P1：坐标和网络包兼容

- [ ] 统一封装本地坐标与全局坐标转换，避免各系统直接使用 `player.position.X`、`npc.position.X`、tile X 时遗漏 `originX`。
- [ ] 审计所有会发送 tile 坐标的原版消息和 tModLoader hook：放置/破坏方块、液体、导线、箱子、告示牌、门、机关、图格实体等都需要在服务端按当前活动窗口解释为全局坐标并持久化。
- [ ] 按原版 `MessageID.TeleportEntity` 流程完善传送：虫洞药水、回忆/回城/返回药水、魔镜、晶塔、床出生点、死亡复活都应先保证目标 section 已同步，再移动玩家。
- [ ] 将 NPC、物品、弹幕、城镇 NPC 房屋和入侵/事件位置升级为全局坐标持久化；窗口平移时只投影当前活动窗口内实体。
- [ ] 明确客户端只能渲染和交互当前活动窗口，所有越界或陈旧窗口的客户端操作必须由服务端拒绝或重映射。

## P1：地图和探索

- [ ] 基于 `.twld` 中的 chunk 数据保存全局地图探索数据，而不是只依赖固定大小的 `WorldMap`。
- [ ] 为小地图/大地图添加全局 X 偏移显示；窗口平移后刷新当前窗口地图，但不丢失旧全局 chunk 的探索记录。
- [ ] 处理多人地图同步：服务端可选择只同步当前窗口探索，或按玩家访问过的全局 chunk 分批同步。

## P1：世界生成和 chunk 生命周期

- [ ] 继续推进 `REDIRECTED_WORLDGEN.md`：为暴露 strip 实现逐 pass 的重定向写入，优先复用原版 `WorldGen.VanillaGenPasses` 和 tModLoader `ModifyWorldGenTasks` 后的 pass 列表。
- [ ] 为每个 worldgen pass 标记是否 strip-safe、是否需要全局结构状态、是否依赖世界边缘；不安全 pass 先禁用或提供 shim。
- [ ] 将海洋、地牢、丛林神庙、微光、地狱结构、猩红/腐化、陨石和硬模式 V 型转化等全局结构抽象为可持久化的全局 world feature。
- [ ] 添加异步/预加载 chunk 队列，避免在主线程或网络回调中执行重 IO、长时间 worldgen 或整窗口恢复。
- [ ] 实现脏 chunk 跟踪，替代每次刷新全部活动 chunk。

## P2：存档、恢复和开放兼容性

- [ ] 为 `.twld` chunk 存储增加 schema version、迁移入口和损坏 chunk 隔离机制。
- [ ] 增加 chunk 备份轮换与恢复命令，避免窗口平移期间崩溃导致活动窗口和 `.twld` 数据不一致。
- [ ] 增加开发者命令：跳转全局 X、强制保存/加载 chunk、打印 chunk 状态、重置客户端 sections。
- [ ] 增加可自动化的 tModLoader 集成测试脚本：单人移动、多人进服、窗口平移、传送、放置/破坏方块、重登恢复。
- [ ] 为公开开源贡献补充 issue 模板、测试说明和多人复现步骤。
