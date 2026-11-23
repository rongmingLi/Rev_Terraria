# Phase 6：泰拉瑞亚 (`v1.4.5.6.4`) → Unity (`6000.6.9f1`) 纵深 1:1 对齐实施规划

## 目标概述

在前序阶段（Phase 1–5）中，工程已完成 14 份原版 JSON 数据库提取、分块地形渲染、RGB 光照、基础液体模拟、玩家移动/装备/坐骑/翅膀/钩爪、城镇 NPC、常见敌怪与主要 Boss AI、URP 2D 与新版 Input System 迁移，当前在 `Unity 6000.6.9f1` 下已可零报错编译与运行 `Tutorial` 存档。

**Phase 6** 的目标是补齐原版核心沙盒体验中**仍缺失或仅部分打通的 6 个关键机制闭环**，使游戏在地形物理、视听氛围、自由开局、深度机制与 UI 交互上全面对齐原版 `Terraria v1.4.5.6.4`：
1. **6A**：斜坡与半砖（视觉+物理）及 `.wld` / `.plr` 完整位域持久化对齐；
2. **6B**：`SceneMetrics` 群系环境判定与 104 首 BGM / `SoundID` 全量音效管线；
3. **6C**：原生 `WorldGen` 程序化世界生成管线与新世界创建界面；
4. **6D**：微光嬗变（`ShimmerTransforms`）、4 色电路（`Wiring`）、晶塔传送与矿车轨道；
5. **6E**：天气与事件系统（雨天、血月、史莱姆雨、哥布林入侵）；
6. **6F**：58 格完整背包（钱币/弹药/时装/染料）、箱子全功能按钮、右键加速拆堆与 `PopupText` 拾取跳字。

---

## 需要用户确认的关键决策

> [!IMPORTANT]
> 本规划涵盖 6 个独立且工作量较大的子阶段（6A → 6F）。建议**按依赖顺序分批交付与验证**（例如先完成 `6A + 6B` 打通物理/存档/视听体验，再推进 `6C` 世界生成，接着 `6D + 6E + 6F`），还是需要一次性连续全量推进？

> [!NOTE]
> **联机与创意模式说明**：本阶段规划聚焦**完整单机沙盒闭环**；`Telepathy` 多人联机（2 字节小端分帧）与旅行模式研究复制（`Sacrifices.txt`）已留出接口位置，暂列为后续 **Phase 7**，除非你希望提前纳入本阶段。

## 开放问题

1. **WorldGen 默认世界尺寸**：原版小世界为 `4200×1200`、中世界 `6400×1800`、大世界 `8400×2400`。是否保留原版三档尺寸的同时，额外提供一档 **`1600×600`（快速体验/测试档）** 作为默认开发开局选项，以缩短生成耗时与内存占用？
2. **BGM 资源加载方式**：目前 `Assets/Resources/content/music/` 下已有 104 首 `.ogg`（约百余 MB）。采用 `Resources.LoadAsync<AudioClip>` 按需异步加载并在切歌后释放旧曲目缓存（避免内存暴涨），是否符合你的目标平台（macOS + Android）需求？

---

## 整体依赖与架构流向

```mermaid
flowchart LR
    A["6A: 斜坡/半砖 + 完整 SaveIO"] --> C["6C: WorldGen 世界生成"]
    B["6B: SceneMetrics + BGM/SoundID"] --> E["6E: 天气/血月/入侵事件"]
    A --> D["6D: 微光/电路/晶塔/矿车"]
    C --> D
    B --> D
    A --> F["6F: 58格背包/时装染料/箱子/PopupText"]
```

---

## 详细改造方案

### 6A. 斜坡、半砖与完整 `.wld` / `.plr` 存档协议对齐

**当前代码缺口实证**：
- [WorldSaveIO.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/SaveIO/WorldSaveIO.cs#L500-L560) 读取 `.wld` 图块时直接写死 `byte flags = (byte)(active ? 1 : 0)`，丢弃了 `b2` 中的半砖/斜坡/红蓝绿电线位与 `b3` 中的黄线/致动器/虚化位；
- [TerrariaChunkRenderer.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/TerrariaChunkRenderer.cs#L438) 与 [PlayerController2D.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Player/PlayerController2D.cs#L1150) 均未调用 `WorldMap.IsHalfBrick` / `GetSlope`，导致锤击仅改变内存标志，外观和碰撞无变化；
- [PlayerSaveIO.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/SaveIO/PlayerSaveIO.cs#L75-L131) 跳过 `Armor[20]`（100B）与 `Dye[10]`（50B）且回写时未更新 `StatLife`/`StatMana`。

#### [MODIFY] [WorldMap.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/WorldMap.cs)
- 扩展 `Flags` 位定义并新增独立紧凑数组 `public readonly byte[] WireFlags;`（`bit0..3`: 红/蓝/绿/黄线，`bit4`: 致动器 `Actuator`，`bit5`: 被致动虚化 `InActive`）。
- 增设 `HasWire(x, y, color)` / `SetWire(x, y, color, bool)` / `HasActuator(x, y)` / `IsInActive(x, y)`，供 `Wiring` 与 `TileRules.IsSolid` 查询。

#### [MODIFY] [WorldSaveIO.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/SaveIO/WorldSaveIO.cs)
- **解码 `LoadWorldTiles`**：
  ```csharp
  bool halfBrick = (b2 & 16) != 0;
  int slope = (b2 & 112) >> 4; // 1..4 对应原版 4 种斜坡（b2 bit4..6 组合）
  // 需按原版 WorldFile.LoadWorldTiles 解码规则区分 halfBrick(1) 与 slope(2..5 -> 1..4)
  if ((b2 & 2) != 0) wireFlags |= 1;   // Red
  if ((b2 & 4) != 0) wireFlags |= 2;   // Blue
  if ((b2 & 8) != 0) wireFlags |= 4;   // Green
  if ((b3 & 32) != 0) wireFlags |= 8;  // Yellow
  if ((b3 & 2) != 0) wireFlags |= 16;  // Actuator
  if ((b3 & 4) != 0) wireFlags |= 32;  // InActive
  ```
- **编码 `SaveWorldTiles`**：将 `Flags`、`WireFlags` 纳入 RLE 相等判断并写回 `b2`/`b3`。

#### [MODIFY] [TerrariaChunkRenderer.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/TerrariaChunkRenderer.cs)
- 新增 `AddHalfBrickQuad`（高度 `0.5f`、下移 `0.5f`，UV 取下半 `8px`）与 `AddSlopeQuad`（按斜坡类型 `1..4` 构造对应直角三角形顶点与 UV 裁剪，对齐原版 `TileDrawing.DrawPartialTile` 阶梯/斜边纹理切片）。
- 虚化方块（`IsInActive`）顶点颜色乘以 `0.4f` 暗化半透系数；当玩家手持扳手/钢丝钳/精密线控仪时，叠加绘制红/蓝/绿/黄电线层（`Assets/Sprites/Standalone/Wires.png`）。

#### [MODIFY] [PlayerController2D.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Player/PlayerController2D.cs)
- 对照原版 `Collision.SlopeCollision` (`0x15c836c`) 与 `Collision.StepUp` (`0x15d3d50`)：
  - 水平移动后检测脚底与头顶所接触格子的 `IsHalfBrick` / `GetSlope`；
  - 上坡平滑抬升 `pos.y` 至斜边高度 $y(x)$，下坡贴合吸附防止腾空抖动，倒斜坡顶头拦截。

#### [MODIFY] [PlayerSaveIO.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/SaveIO/PlayerSaveIO.cs)
- 完整读写 `Armor[20]`（0..2 实战防具、3..9 实战饰品、10..12 时装防具、13..19 时装饰品）与 `Dye[10]`，并在 `SaveFullPlayer` 时同步刷新 `StatLife`/`StatLifeMax`/`StatMana`/`StatManaMax`。

---

### 6B. `SceneMetrics` 群系环境判定与 BGM / 全量 `SoundID` 管线

#### [NEW] [SceneMetrics.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/SceneMetrics.cs)
- 对照原版 `Terraria.SceneMetrics`（TypeDefIndex 1265）每 `0.25s` 扫描玩家周围 `168×84` 格矩形区域（可分帧或采样加速），统计各群系方块计数：
  - 腐化（≥300）、猩红（≥300）、神圣（≥125）、丛林（≥140）、雪地（≥1500）、沙漠（≥1500）、发光蘑菇（≥100）、墓地（墓碑计数）、城镇（附近城镇 NPC ≥2）、地牢砖墙、地狱深度、微光（周围存在 `LiquidType == 3`）。
- 导出强类型属性 `ZoneCorrupt` / `ZoneCrimson` / `ZoneHallow` / `ZoneJungle` / `ZoneSnow` / `ZoneDesert` / `ZoneDungeon` / `ZoneUnderworldHeight` / `ZoneShimmer` / `ZonePeaceCandle` / `HasCampfire` / `WaterCandleCount`。

#### [MODIFY] [SoundManager.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Core/SoundManager.cs)
- **双通道 BGM 交叉淡入淡出播放器**：
  - 增加 `UpdateMusic(SceneMetrics metrics, WorldMap world, EnemyManager enemies, WorldEventManager events)`，按原版优先级（Boss 战 > 入侵事件 > 血月/雨天 > 微光/地下/群系 > 城镇 > 地表昼夜）映射到 `Music_1..Music_104`；
  - 使用 `Resources.LoadAsync<AudioClip>("content/music/Music_{id}")` 异步加载并循环播放，切换完成即释放旧曲目引用以控制内存。
- **全量 SFX 路由**：依据 `Items.json` 的 `useSound`、方块挖掘材质（木/石/矿/草/冰/玻璃）、NPC 受击/死亡 `hitSound` 映射 `Item_*`、`Dig_*`、`Tink_*`、`NPC_Hit_*`、`NPC_Killed_*`、`Splash_*` 等 527 个原生音效。

---

### 6C. 原生 `WorldGen` 世界生成管线与新世界创建

#### [NEW] [WorldGenerator.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/WorldGenerator.cs)
- 参考原版 `WorldGen.AddPasses` (`0x1750D8C`) 构建模块化 Pass 管线（支持进度回调与种子驱动 `System.Random`）：
  1. `Terrain`：多层柏林/正弦地表高度曲线、海洋坡岸与平缓出生点平台；
  2. `Tunnels & MountainCaves`：随机游走洞穴（Perlin Worms）与地下泥土/石块分层；
  3. `OresAndShinies`：按深度分布铜/锡、铁/铅、银/钨、金/铂金矿脉；
  4. `Biomes (Snow / Desert / Jungle / Corruption or Crimson)`：东西两侧对称布局（雪地与地牢同侧、丛林与沙漠同侧、邪恶群系 1~2 处含地下裂隙/血肉洞与恶魔祭坛）；
  5. `FloatingIslands & SkyLakes`：高空云层空岛、天湖与天域箱；
  6. `Dungeon & Underworld`：地牢砖结构/书架/上锁金箱与地狱灰烬层/黑曜石建筑/狱石；
  7. `Shimmer (Aether)`：在丛林侧海洋下方地下生成微光湖泊（`LiquidType = 3`）；
  8. `UndergroundHouses & BuriedChests`：木质/冰冻/红木/花岗岩地下小屋，向对应 `WorldChest` 写入按深度分级的原版战利品表（魔镜、赫尔墨斯靴、云朵瓶、矿工药水、火把等）；
  9. `SettleLiquids & SmoothWorld & Trees & FinalCleanup`：瞬时沉降液体、自动半砖/斜坡平滑地面（复用 6A 的斜坡位）、铺设地表草皮/野花/大树并计算 `SpawnX`/`SpawnY` + 全图 `TileFraming`。

#### [MODIFY] [GameBootstrap.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Core/GameBootstrap.cs) & [GameHUD.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/UI/GameHUD.cs)
- 系统菜单新增 **“生成新世界”弹窗**（支持输入世界名、种子、世界大小 `小型 1600×600 / 原版小 4200×1200 / 中 6400×1800`、难度 `经典/专家/大师`、邪恶 `腐化/猩红/随机`），生成过程显示 Pass 进度条并立即持久化为 `.wld`。

---

### 6D. 微光嬗变（Shimmer）、电路系统（Wiring）、晶塔与矿车

#### [NEW] [ShimmerTransforms.json](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Data/ShimmerTransforms.json) & [ShimmerSystem.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/ShimmerSystem.cs)
- 使用 Python 从 `libil2cpp.so` 反汇编 `ShimmerTransforms.GetTransformToItem` (`0xA516B0`) 与 `ItemID.Sets.ShimmerTransformToItem` 提取全量 1:1 物品嬗变表并导出 `ShimmerTransforms.json`（含生命水晶→活力水晶、魔力水晶→奥术水晶、生命果→神盾果等永久强化）。
- `WorldItemDrop` 检测到中心格 `LiquidType == 3 && Liquid >= 64` 时触发微光转化特效：优先查 `ShimmerTransforms`，无特判则调用 `RecipeDatabase` 逆向拆解为合成材料。
- `PlayerController2D` 检测全身浸入微光时施加 `BuffID.Shimmer`（穿墙向下相位坠落，直到抵达下方空腔后解除）。

#### [NEW] [WiringSystem.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/WiringSystem.cs)
- 对照原版 `Terraria.Wiring`（`TripWire` `0x16F2D48` / `HitSwitch` `0x16F38EC` / `HitWire` `0x16F6F80`）：
  - 支持红/蓝/绿/黄扳手铺设电线、钢丝钳剪线、致动器放置；
  - 实现 BFS 电线脉冲传播与 `_wireSkip` 防单次脉冲重复触发；
  - 支持交互组件：开关/拉杆/压力板（玩家踩踏触发）、计时器（1s/3s/5s 周期触发）、致动方块虚实切换、门开关、火把明暗、抽水泵（`XferWater` 抽排液体）与传送机（`Teleport` 配对点双向传送）。

#### [MODIFY] [PlayerController2D.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Player/PlayerController2D.cs) & [WorldMinimap.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/UI/WorldMinimap.cs)
- **矿车系统**：检测角色与 `TileID.MinecartTrack` 重叠时自动或按 `R` 切入矿车态，沿平轨/斜坡轨高速滑行、跳跃换轨并保留惯性。
- **晶塔网络**：扫描世界内 `TileID.TeleportationPylon`，校验所在位置附近城镇 NPC ≥ 2 且匹配对应群系，在小地图/大地图渲染可点击晶塔图标实现跨群系传送。

---

### 6E. 天气与入侵事件状态机

#### [NEW] [WorldEventManager.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/World/WorldEventManager.cs)
- 接入昼夜交替与随机事件判定（参照 `Main.UpdateTime` `0x107bfb8` 与 `UpdateWeather` `0x107742c`）：
  - **风速与雨天**：动态平滑 `WindSpeedTarget` 与 `RainStrength`，雨天在相机视野内生成斜向雨滴粒子与积水溅射、`RainAmbience` 环境音，并刷出雨伞史莱姆/飞鱼；
  - **血月（Blood Moon）**：夜晚概率触发或使用血泪召唤，天空/水面染红，刷怪率翻倍且僵尸可敲开门，生成血腥僵尸/滴滴怪；
  - **史莱姆雨（Slime Rain）**：天降各色史莱姆，累计击杀 150 只（首次）自动召唤史莱姆王；
  - **哥布林入侵（Goblin Army）**：使用哥布林战旗或自然触发，屏幕右下角显示原版进度条（`DrawInterface_15_InvasionProgressBars`），在出生点附近生成哥布林苦力/盗贼/战士/巫师，清零进度即结束并解锁哥布林工匠入住。

---

### 6F. 背包、容器、快捷键与 `PopupText` UI 1:1 收官

#### [MODIFY] [InventoryModel.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/Player/InventoryModel.cs) & [PlayerSaveIO.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/SaveIO/PlayerSaveIO.cs)
- 将 `MainSlotCount` 保持 50 格的同时新增独立 `Coins[4]`（槽 50..53）与 `Ammo[4]`（槽 54..57），`AddItem` 拾取钱币/弹药优先进入对应专用槽并支持自动进位（100 铜→1 银→1 金→1 铂金）。
- 新增 **时装槽（Vanity 3+5）**、**染料槽（Dye 3+5）** 及 **饰品隐藏小眼睛 (`HideAccessory[5]`)**，并在 `PlayerController2D` 中按原版优先级渲染时装覆盖层。

#### [MODIFY] [GameHUD.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/UI/GameHUD.cs) & [TerrariaResourceAndTooltipUI.cs](file:///Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Assets/Scripts/UI/TerrariaResourceAndTooltipUI.cs)
- **箱子全量交互按钮**：补充 `全部存入 (Deposit All)`（跳过 `favorited` 物品）、`补货 (Restock)`、`整理宝箱 (Sort)` 与 `重命名` 弹窗；
- **鼠标操作状态机**：实现 `MouseCarriedItem` 右键按住加速拆堆（`RefreshStackSplitCooldown`）、`Shift+左键` 上下文快捷转移（开箱↔背包、开商店直接出售、仅背包移入垃圾桶）；
- **世界拾取跳字 (`PopupText`)**：在玩家头顶生成按 `Item.rare` 著色的漂浮文字，连续拾取同类物品自动刷新存活时间并累加 `(数量)`（如 `泥土块 (42)`）。
- UI 布局与间距严格遵循 `4px/8px` 网格、使用原版 `Inventory_Back*` 系列切片区分常规/快捷栏/装备/时装/染料/收藏金边与垃圾桶状态。

---

## 验证方案

### 自动化编译与回归测试
1. **Unity `6000.6.9f1` 批处理全量编译校验**：
   ```bash
   /Applications/Unity/Hub/Editor/6000.6.9f1/Unity.app/Contents/MacOS/Unity \
     -batchmode -quit \
     -projectPath /Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject \
     -logFile /Users/suyuran/Documents/myProject/reaNixiang/TerrariaModUnity/ExportedProject/Logs/Phase6Verify.log
   ```
   确认退出码为 `0` 且日志无 `error CS` / `Exception`。
2. **离线数据与核心规则回归（更新并运行 `cs_verify`）**：
   - 验证 `.wld` RLE 往返读写（含斜坡 `1..4`、半砖、4 色电线与致动器标志无损保留）；
   - 验证 `PlayerSaveIO` 58 格 + `Armor[20]` + `Dye[10]` 加密往返；
   - 验证 `WorldGenerator` 在 `1600×600` 与 `4200×1200` 尺寸下全部 Pass 零越界生成、出生点安全且包含有效地下宝箱与微光池；
   - 验证 `ShimmerTransforms.json` 覆盖率与 `WiringSystem` 逻辑环路防死循环（`_wireSkip`）。

### 手工实机验证（Unity Editor Play Mode）
1. **6A 斜坡与存档**：用铁锤敲击地面砖块循环切换半砖/4 向斜坡，确认视觉三角形与角色斜坡平滑跑动；点击保存后重读存档，确认斜坡形状和装备栏保留无误。
2. **6B 音乐音效**：从地表森林走到地下洞穴/腐化/地狱，以及召唤克苏鲁之眼，观察背景 BGM 平滑交叉淡出切换。
3. **6C 世界生成**：在菜单点击“生成新世界”，检查地表/洞穴/矿脉/群系/地下小屋宝箱与微光湖是否正确生成并可正常游玩。
4. **6D 微光与电路**：向微光池丢入铜矿/可合成武器验证嬗变与拆解；使用红扳手连接开关与门/火把/传送机，拉动开关验证同步触发。
5. **6E & 6F 事件与 UI**：使用血泪/召唤事件验证血月与哥布林进度条；验证钱币自动进位入钱币槽、右键按住拆堆、Shift 快移与拾取 `PopupText` 累加显示。
