# 泰拉瑞亚移动版 (`v1.4.5.6.4`) Unity 可维护重构工程路线图

> **目标**: 构建一个可编译、可持续魔改核心玩法、可跨平台打包（Android / macOS / Windows）的干净 Unity (`2021.3.56f2`) 工程。  
> **参考分析报告**: [泰拉瑞亚v1.4.5.6.4_逆向与架构分析报告.md](file:///Users/suyuran/Documents/myProject/reaNixiang/泰拉瑞亚v1.4.5.6.4_逆向与架构分析报告.md)  
> **架构原则**: 原版资产底座 + 数据驱动配置化 + 原生 Unity 架构重构（剥离 XNA 模拟层、11 平台冗余分支及渠道/验证桩代码）。

---

## 阶段总览与进度追踪

| 阶段 | 核心目标 | 关键产出 | 当前状态 |
| :--- | :--- | :--- | :---: |
| **Phase 1** | 导出原版资产底座 | `AssetRipper 2.0.0` 解包出 `Texture2D`、`AudioClip`、`TextAsset`、`ProjectSettings`；隔离 Dummy 脚本至 `Reference~/`，形成干净 `Unity 2021.3.56f2` 工程底座 | ✅ 资产导出与清理完成（待 Unity Hub 安装 `2021.3.56f2` 打开验证） |
| **Phase 2** | 生成数据与接口层 | 1. 从 `dump.cs` 生成全套 ID 枚举（11 个类：`ItemID` / `TileID` / `WallID` / `ProjectileID` / `NPCID` / `BuffID` / `PrefixID` / `MountID` / `MessageID` / `SkyblockIslandID` / `GenPassNameID`）<br>2. 扫描 `SetDefaults1–5` 跳转表导出全量 `Items.json`（6,147 条，5,741 项数值+中英本地化）及 `ItemDatabase.cs`<br>3. 实现并验证兼容原版的 `SaveIO`（`.plr` AES-128-CBC & `.wld` 解析，已实测通过原版 `Tutorial` 存档验证） | ✅ 已完成并编译测试通过 |
| **Phase 3** | 搭建可玩最小闭环 | 在 Unity 中打通：分块 `WorldMap` 网格渲染 → 玩家物理/挖掘/放置 → 50 格背包与 `Items.json` 接入 → `.wld`/`.plr` 存档读取与保存 | ✅ 代码与联编测试已通过（待 Unity 编辑器打开 `PlayableLoop` 运行/打包） |
| **Phase 4** | 按需移植与玩法魔改 | 接入 `WorldGen` 管线、AI 行为、1.4.5 联动物品机制（对需 1:1 复刻的算法按 RVA 定点反编译）以及自定义玩法扩展 | 🔄 下一步 |

---

## 各阶段详细清单

### Phase 1：导出原版资产底座
- [x] 下载并配置 `AssetRipper 2.0.0` (`mac_arm64`)
- [x] 将 `com.and.games505.Terraria.apk` 与 `config.arm64_v8a.apk` 合并目录导入 AssetRipper
- [x] 导出完整资源工程到 [ExportedProject](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject)（2,284 PNG、968 OGG、181 Shader、本地化及 `content/` 数据）
- [x] 将 2,273+ 个报错 Dummy `.cs` 与 Dummy `.dll` 隔离至 `ExportedProject/Reference~/`，保留有效 `AudioMixerPostprocessor.cs` 与空目录 `Assets/Scripts/`、`Assets/Data/`、`Assets/Scenes/`
- [x] 逆向 `XNA/EffectSprite` 调色板 GLSL 与 18 个 `packedimages/*.bytes` 图集索引表，将全部图集及调色板小图还原为 **16,072 张全彩独立 PNG** 至 `Assets/Sprites/`（仅 99 MB，其中 13,453 张已反查恢复原始文件名，含 `Item_{id}_{internalName}.png`），并添加 [TerrariaSpritePostprocessor.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Editor/TerrariaSpritePostprocessor.cs) 自动配置为 `Sprite / Point / Uncompressed / PPU=16`
- [ ] 在 Unity Hub 中安装 Unity `2021.3.56f2`（或兼容 2021.3 LTS），导入打开 `TerrariaModUnity/ExportedProject` 验证零编译报错并按需移除冗余图集副本 (`packedimageslow`)

### Phase 2：生成数据与接口层
- [x] 从 `dump.cs` 与 `GenPassNameID..cctor` 导出 `Assets/Scripts/GeneratedIDs/` 全套 11 个 C# 常量类（零外部依赖）
- [x] 编写静态扫描器解析 `Item.SetDefaults1–5`（`0xF2EE08–0xF6AF94`）跳转表及分支，合并中/英本地化生成 `Assets/Data/Items.json`（6,147 条，5,741 条含解码属性）及 `Assets/Scripts/Data/ItemDatabase.cs`
- [x] 梳理 `Assets/Resources/localisation/`（14 种语言）与 `Assets/Resources/content/`（`Sacrifices.txt`、`WorldGen.txt`、`UILayout.bytes` 等原生文本/二进制资产）
- [x] 实现独立模块 `Assets/Scripts/SaveIO/`（`SaveCrypto.cs`、`FileMetadata.cs`、`PlayerSaveIO.cs`、`WorldSaveIO.cs`），并通过 `.NET 10` 编译及原版 `tutorial/Player.bytes` / `World.bytes` 端到端实测验证

### Phase 3：搭建可玩最小闭环
- [x] 实现紧凑列主序 [WorldMap.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/WorldMap.cs)、4 邻接自动拼边 [TileFraming.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/TileFraming.cs) 与 `32×32` 分块对象池多子网格渲染器 [TerrariaChunkRenderer.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/TerrariaChunkRenderer.cs) / [TerrariaWorldController.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/TerrariaWorldController.cs)
- [x] 实现玩家扫掠 AABB 物理（1 格自动上台阶、单向平台穿落）、原版分层像素小人与工具挥舞 [PlayerController2D.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Player/PlayerController2D.cs)、挖掘/放置/磁吸掉落物 [PlayerInteraction.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Player/PlayerInteraction.cs) / [WorldItemDrop.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Data/WorldItemDrop.cs) 与桌面键鼠 + 移动端虚拟触控双端输入
- [x] 接入 50 格背包 [InventoryModel.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Player/InventoryModel.cs)、运行时 uGUI 界面 [GameHUD.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/UI/GameHUD.cs) 与 `Items.json` 掉落/放置反查规则 [TileRules.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/TileRules.cs)
- [x] 升级 [WorldSaveIO.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/SaveIO/WorldSaveIO.cs) 与 [PlayerSaveIO.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/SaveIO/PlayerSaveIO.cs) 支持完整 RLE 物块读写与 58 格背包加密回写，新增入口 [GameBootstrap.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Core/GameBootstrap.cs)、资源索引 [GameContentCatalog.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Data/GameContentCatalog.cs) 及编辑器自动装配器 [Phase3Setup.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Editor/Phase3Setup.cs)，并在 [manifest.json](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Packages/manifest.json) 补齐 `com.unity.ugui`，全部 C# 代码已通过 `Unity 2021.3.45f2` 程序集编译与 `Tutorial` 存档读写往返实测
- [ ] 在 Unity Hub 中打开 `ExportedProject`（首次加载将由 `Phase3Setup` 自动生成 `GameContentCatalog.asset` 与 `PlayableLoop.unity`），点击 Play 实机试玩并执行首次 Android / Desktop 打包测试

### Phase 4：按需移植与玩法魔改
- [ ] 接入 `WorldGen` 管线（基础地形、洞穴、群系与按需反编译的 `DitherSnakePass` / `Skyblock`）
- [ ] 补全 NPC / Projectile / Buff 状态机与战斗系统
- [ ] 接入自定义魔改玩法（新武器、新配方、可调参数化规则）与可选 `Telepathy`（2B 小端前缀）联机框架
