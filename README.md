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
- 初始世界切分为 chunk；
- 图格以及原版风格持久对象的 chunk `.twld` 持久化：箱子、告示牌、图格实体、加权压力板、已保存 NPC/城镇 NPC、地图探索、液体更新队列、模组图格/墙身份，以及人体模型装备、物品展示框等 tModLoader 容器扩展。物品、NPC、图格实体、地图、模组方块和容器 payload 通过 tModLoader 风格 tag 保存，而不是为每个模组硬编码字段；
- 单人横向流式加载的重定位/加载/生成骨架；
- 用于缓存、重叠且兼容世界生成源范围的原版 segment 架构；
- 实验性多人同步：服务器拥有活动窗口原点，并同步玩家全局位置。

Segment 生成器的目标是避免手写地形规则。无限 X 会映射到带重叠边距的原版缓存源范围，并且只使用每个范围的安全核心区域。当前 provider 会从捕获的原始世界 chunk 读取，作为兼容性回退。下一步生成方向是连续的重定向 worldgen provider：在普通活动窗口中运行原版和模组 `ModifyWorldGenTasks` 流程，同时把边界/全局 X 假设重定向到基于 `long` 的无限坐标，而不是拼接多个临时世界。多人目前是实验性的服务器权威原型；纵向无限、自定义全局地图 UI、完整的原版/模组重定向世界生成仍是未来里程碑。

## tModLoader 目录结构

```text
TerrariaInfiniteWorld.csproj   tModLoader 项目文件
build.txt                      tModLoader 构建元数据
description.txt                创意工坊/模组浏览器描述
TerrariaInfiniteWorld.cs        模组入口点
Core/                          Chunk 模型、存储和生成代码
Systems/                       tModLoader 系统和图格适配器
```

## 构建

官方 tModLoader 模组模板默认依赖源码文件夹上一级的 `tModLoader.targets`。最稳妥的做法仍然是把此文件夹克隆或复制到 `Documents/My Games/Terraria/tModLoader/ModSources/TerrariaInfiniteWorld`，保持普通 tModLoader 模组源码目录结构。

如果要把源码放在 `ModSources` 之外，tModLoader 官方支持的做法是创建一个自定义源码根目录，把原 `ModSources` 里的 `tModLoader.targets` 复制到这个根目录，然后把本模组文件夹放在该根目录下。也可以在构建时显式指定 targets 文件位置：

```sh
dotnet build TerrariaInfiniteWorld.csproj -p:TModLoaderTargetsPath="/path/to/tModLoader.targets"
```

然后可以通过 tModLoader 游戏内模组源码菜单构建，也可以在 Visual Studio 中打开 `TerrariaInfiniteWorld.sln`，或在该工作区的本文件夹内运行 `dotnet build TerrariaInfiniteWorld.csproj`。

## 路线图

1. M0：仓库 + tModLoader 骨架。
2. M1：chunk 模型、序列化器和 `.twld` 存储。
3. M2：初始原版世界切分与重新加载。
4. M3：横向重定位 MVP。
5. M4：原版 segment/template 生成器。
6. M5：脏 chunk 跟踪与返回已访问区域的体验打磨。
7. M6：更深入的模组内容兼容。
8. M7：实验性多人。

更细的后续 TODO 见 [TODO.md](TODO.md)。
