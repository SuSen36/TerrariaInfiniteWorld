# Terraria Infinite World

这是一个 tModLoader 原型模组，用于在 Terraria 中实现类似 Minecraft 的横向无限探索。

实现上刻意不把 Terraria 固定大小的 `Main.tile`、`WorldMap` 和 `WorldFile` 替换成真正无限大的数组，而是使用：

- 固定大小的原版活动窗口；
- 基于 `long` 的全局 X 坐标；
- 与 Terraria 网络 section 对齐的 200x150 图格 chunk；
- 基于 `.twld` 的一体化 chunk 持久化；
- 玩家接近活动窗口边缘时的窗口重定位。

## 当前范围

本仓库目前包含基础实现：

- tModLoader 模组骨架；
- 纯 .NET chunk 坐标、存储与序列化核心；
- 世界元数据保存/加载；
- 新建无限世界时，初始区域由 tModLoader 按原版和已启用模组共同配置的生成步骤生成。首次保存时按全局区块坐标从实际图格捕获结果。重新创建同一种子的初始地形会随本次生成流程调整而变化；
- 离开初始区域后，已有区块优先读取快照，首次探索的远区使用项目的确定性生成器。远区与初始区域交界处的地形衔接、跨边界模组结构及模组私有数据的保存恢复仍待验证；
- 图格以及原版风格持久对象的 chunk `.twld` 持久化：箱子、告示牌、图格实体、加权压力板、已保存 NPC/城镇 NPC、地图探索、液体更新队列、模组图格/墙身份，以及人体模型装备、物品展示框等 tModLoader 容器扩展。物品、NPC、图格实体、地图、模组方块和容器 payload 通过 tModLoader 风格 tag 保存，而不是为每个模组硬编码字段；
- 单人横向流式加载的重定位/加载/生成骨架；
- 用于缓存、重叠且兼容世界生成源范围的原版 segment 架构；
- 实验性多人同步：服务器拥有活动窗口原点，并同步玩家全局位置。

## tModLoader 目录结构

```text
TerrariaInfiniteWorld.csproj   tModLoader 项目文件
build.txt                      tModLoader 构建元数据
description.txt                创意工坊/模组浏览器描述
TerrariaInfiniteWorld.cs        模组入口点
Core/                          Chunk 模型、存储和生成代码
Systems/                       tModLoader 系统和图格适配器
```

```sh
dotnet build TerrariaInfiniteWorld.csproj -p:TModLoaderTargetsPath="/path/to/tModLoader.targets"
```

然后可以通过 tModLoader 游戏内模组源码菜单构建，也可以在 Visual Studio 中打开 `TerrariaInfiniteWorld.sln`，或在该工作区的本文件夹内运行 `dotnet build TerrariaInfiniteWorld.csproj`。

## 路线图

1. M0：仓库 + tModLoader 骨架。
2. M1：chunk 模型、序列化器和 `.twld` 存储。
3. M2：初始原版世界切分与重新加载。
4. M3：横向重定位 MVP。
6. M5：脏 chunk 跟踪与返回已访问区域的体验打磨。
7. M6：更深入的模组内容兼容。
8. M7：实验性多人。

更细的后续 TODO 见 [TODO.md](TODO.md)。
