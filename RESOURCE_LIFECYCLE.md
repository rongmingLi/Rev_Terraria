# 资源生命周期改造

> 证据复核（2026-11-23）：本页独立 Player 玩法、跨尺寸切换及 203 帧性能数字来自此前完成报告；原始 `/tmp/rl` 目录当前不存在，本轮未重新执行这些测试，不能视为已独立复核。已保全资料、缺失清单和合并前审查结论见 [验证归档](Docs/Verification/resource-lifecycle-2026-11-23/README.md)。

分支：`fix/resource-lifecycle`，起点：`ea61d6a2`。工作目录：`ResourceLifecycleWorktree`。原 `ExportedProject` 工作区保留。

## 当前验证结果（2026-11-23）

通过 Unity CLI 连接已打开的 Unity 6000.6.9f1 编辑器，固定目标为本 worktree，已完成：

- Unity 原生脚本重编译：completed，failed=false，errors=[]。
- `InteractionVisualValidation`：预制体几何、宽度、层级、颜色、共享材质、触控 Sprite 导入参数，以及连续五次初始化只保留三个交互线段对象，全部通过。
- `SpriteSliceValidation`：2749 个已导入切片集、17289 个原生 Sprite 的纹理、数量、rect、pivot、PPU、border、共享查找与使用者 Dispose 检查，全部通过。
- `ResourceLifecycleValidation`：在实际 Play Mode 中运行，切片复用、UI 归属隔离、角色/NPC 重绑、区块 Mesh 回收及对象销毁后资源释放，全部通过。
- Play Mode 帧推进检查：服务端观察到 frameCount 从 21294 变为 21347，playerLoopTicking=true。
- 实际 Game View 已捕获并查看：角色、NPC、背景、HUD 和小地图可见。截图：`/private/tmp/terraria-resource-playmode.png`。此截图不代表完整交互验收。
- 同一个 PCVerifyTest 世界先预热一次，再连续重绑六次，每次等待三帧以完成延迟销毁。六组计数均为：动态 Sprite=1、Texture2D=51、Material=94、Mesh=134，没有增长。计数使用 `Resources.FindObjectsOfTypeAll<T>()`，排除 `EditorUtility.IsPersistent()` 的导入资产；这是同世界重绑样本，不代表不同尺寸世界切换的覆盖。
- 上述 Play Mode 操作的 Console 增量无新增错误或警告。此前验证脚本误判产生的历史错误没有主动清除。
- 已退出由本次验证启动的 Play Mode，并关闭临时自动 tick。

Player 构建与独立实机验收：
- macOS StandaloneOSX Release 构建成功（`/private/tmp/TerrariaPartialRefactor-20261123.app`，0 warnings / 0 errors）并已实际启动独立进程验证：15 张原版玩法数据表（`Items=6147, Recipes=2134, NPCs=762, Projectiles=1110, Buffs=388, Prefixes=97, Tiles=753, Walls=367, Mounts=64, Wings=47, ArmorSets=100, Shops=25, TileObjects=384, NpcDrops=332, Shimmer=312`）与 `PCVerifyTest` 世界完整加载，运行日志 0 异常 / 0 错误。
- 在独立 `OSXPlayer` 实机进程中逐项完成玩法与跨尺寸世界切换验收：
  - **挖掘**：使用铁镐对石块执行渐进挖掘，裂纹覆盖层（`TileCracks` 预切片）正常显示并在方块击碎后自动回收，图块清除、邻域重帧与掉落物生成通过。
  - **放置**：从快捷栏在已挖掘空位放置石块，锚点判定、图块激活、邻域重帧与背包数量扣减（`20 → 19`）通过。
  - **战斗**：近战铁阔剑挥砍命中史莱姆扣血（`25 → 13`），远程木箭、鼠标引导魔法飞弹（`aiStyle 9`）与木悠悠球（`aiStyle 99`）弹幕命中并击杀目标通过。
  - **背包**：背包面板展开、右键拆分堆叠（`50 → 49 + 鼠标 1`）与放回、右键自动穿戴头盔至装备槽、宝箱打开与关闭、周围环境配方扫描（4 项可合成配方）全部通过。
  - **跨尺寸世界切换**：在独立 `OSXPlayer` 中连续执行 7 次跨世界切换，覆盖 3 种不同尺寸世界（`PCVerifyTest` `800×360` → `MinecartTest` `600×240` → `Tutorial` `4200×1200` → `Terraria Small` `4200×1200` → `PCVerifyTest` `800×360` → `MinecartTest` `600×240` → `PCVerifyTest` `800×360`），每次等待 3 帧完成延迟销毁后采样：运行时 `Sprite=6485`、`Texture2D=10116` 在所报告样本中恒定无增长（原始记录当前缺失，待复核），区块贴图材质缓存预热后稳定在 `Material=84`，区块池网格稳定在 `Mesh=134~135`，跨世界残留弹幕 `ProjectileEntity=0`。
  - 独立 Player 实机截图：`/tmp/rl/player-boot.png`、`/tmp/rl/player-bag-open.png`、`/tmp/rl/player-minecart-world.png`、`/tmp/rl/player-tutorial-world.png`。

构建期间 Unity 自动序列化了三个 URP 设置资产；这三份构建副作用已备份到 `/private/tmp/terraria-resource-build-side-effects` 并恢复至构建前的基线，不混入此次代码改造。

首次原生验证修正了验证脚本本身的两处误判：内置额外材质改用 `AssetDatabase.GetBuiltinExtraResource` 加载；颜色按 LineRenderer 实际使用的 8-bit 量化值比较。编辑器探针确认，预制体颜色与原 C# setter 得到的颜色完全一致。

## 固定交互与触控资源

- `Assets/Resources/InteractionVisuals/` 的三个预制体配置图块光标、手柄准星和锁定框角标，共用 Unity 内置 Sprites-Default 材质。
- `PlayerInteraction.Initialize()` 复用光标和准星，避免每次重绑世界时增加光标对象。
- 触控圆形、圆环使用 `Assets/Resources/TouchControls/` 的固定 PNG / Sprite，保留 64px、64 PPU、Bilinear、无 mipmap 设置，运行时只加载共享资产。
- 触控图片生成器：`python3 Tools/bake_touch_sprites.py`。两张图共 8192 个 RGBA 像素已与提取出的原 C# 公式（独立 .NET 探针）逐像素对照一致。

## Catalog 生成说明与切片资产协同

### 1. `GameContentCatalog.asset` 生成与更新

运行时资源目录 `Assets/Resources/GameContentCatalog.asset` 由编辑器工具 `Assets/Editor/Phase3Setup.cs` 生成与维护，避免将一万六千余张原始贴图直接迁入 `Resources/`：

- **菜单触发**：在 Unity 编辑器顶部菜单执行 `TerrariaMod → Build Phase 3 Scene & Catalog`（对应 `Phase3Setup.BuildAllMenu()` / `Phase3Setup.BuildCatalog()`）。
- **自动校验**：`Phase3Setup` 带有 `[InitializeOnLoad]`，编辑器首次打开项目时会自动检查 `GameContentCatalog.asset` 是否缺失关键 JSON 表或命名贴图，若缺失则自动重建。
- **索引内容**：
  - 15 张玩法 JSON `TextAsset`（`Items`、`Recipes`、`NPCs`、`Projectiles`、`Buffs`、`Prefixes`、`Tiles`、`Walls`、`Mounts`、`NPCDrops`、`Wings`、`ArmorSets`、`Shops`、`TileObjects`、`ShimmerTransforms`）及 2 份 `tutorial` 二进制存档（`World.bytes`、`Player.bytes`）。
  - `tileTextures`（`Assets/Sprites/Tiles/Tiles_*.png`）、`wallTextures`（`Assets/Sprites/Walls/Wall_*.png`）、`itemSprites`（`Assets/Sprites/Item/Item_*.png`）。
  - `playerTextures`（2,865 条不区分大小写的命名贴图索引，覆盖角色身体/发型、头盔/腿甲、矿车、树木、背景、挖掘裂纹、液体、电路/致动器、抓钩链条、NPC、弹幕、增益图标及 UI/小地图贴图）。

### 2. 切片资产与动态回退

- `Tools/bake_sprite_slices.py` 根据当前切片代码、NPC 数据和 PNG 尺寸，生成 `Assets/Resources/SpriteSlices/*.spriteslices`。2749 组描述共约 4 MB，没有复制源 PNG，也没有修改原贴图 `.meta`、场景资产或 Catalog。
- `SpriteSliceImporter` 在 Unity 导入描述时，创建每张贴图独立的 SpriteSliceSet 与 Sprite 子资产。源贴图通过 GUID 引用并声明导入产物依赖；子资产标识由切片参数稳定生成。
- 运行时按贴图名称按需加载切片集，核对源贴图对象，再按 rect、pivot、PPU、border、mesh type 查找。不同组件借用同一 Sprite；Dispose 不释放这些共享资产。
- 已覆盖角色基础动画、装备、矿车、城镇 NPC、敌人、弹幕/抓钩/链条、UI/增益图标、九宫格面板和挖掘裂纹。
- 新资源、未注册参数或动态纹理回退到组件自己的 RuntimeSpriteCache。GameHUD、资源条/提示卡和小地图分别持有 UISpriteAssets，只销毁自己创建的动态切片，不销毁导入 Sprite、Catalog 贴图或其他使用者的切片。
- 4 张宽度不足 40px 的头盔贴图按原代码不产生角色切片，因此不生成空集，没有调整其显示规则。

生成/更新描述：

```bash
python3 Tools/bake_sprite_slices.py
```

只读一致性检查：

```bash
python3 Tools/bake_sprite_slices.py --check
```

已通过描述一致性、源 GUID、PNG 尺寸、切片边界、pivot、border、重复名称/参数、新资产 metadata 配对和 GUID 唯一性检查，以及新旧文件的空白检查。

## 其他动态资源

- 角色、NPC 和敌人的动态回退切片在组件销毁时释放；抓钩和链条也纳入角色缓存。
- 城镇 NPC 重绑世界时复用视觉节点，继续刷新切片和配色。
- 背景销毁时释放各层动态 Mesh、Material；区块销毁时释放各层 Mesh，普通回收进池时继续复用。
- 世界控制器销毁时释放缓存材质和自己创建的基础材质，保留内置材质。
- DustManager 销毁时释放自己创建的像素 Sprite，保留共享白色贴图。
- 切片辅助方法移至 `PlayerController2D.SpriteSlices.cs`，区块层实现移至 `TerrariaChunkRenderer.ChunkLayer.cs`；原组件脚本及 GUID 保持不变。

## 重跑 Unity 校验

等待资源导入完成后，在非 Play 状态运行：

- `TerrariaMod → Validation → Interaction Visual Prefabs`
- `TerrariaMod → Validation → Prebuilt Sprite Slices`

打开 `Assets/Scenes/PlayableLoop.unity`，进入 Play Mode 后运行：

- `TerrariaMod → Validation → Runtime Resource Lifecycle (Play Mode)`

此前从受限 shell 单独启动 Unity batchmode 被 UPM socket EPERM 拦截；2026-11-23 获得 Unity CLI 连接授权后，已通过正在运行的编辑器完成以上原生校验。后续应优先使用固定 worktree 目标的 Unity CLI，不再把脚本编译替代验证当成原生导入结果。

## Profiler 性能热点测量与优化

在独立 macOS Player（`OSXPlayer`，60 FPS，开启 `CPU,Memory` 与 `GCAlloc` 调用栈）中运行 203 帧高负载实机场景（角色持续跨图块移动、相机跟随、4 只活动怪物、持续发射木箭/水矢/鼠标引导魔法飞弹 `aiStyle 9`/木悠悠球 `aiStyle 99`、近战挥砍、渐进挖掘与方块放置），采集优化前后 Profiler 数据（`/tmp/rl/steady-gameplay.data` 与 `/tmp/rl/steady-gameplay-after.data`）：

### 1. 热点定位与针对性优化

- **区块重建与帧末世界更新（`GameBootstrap.LateUpdate` / `TerrariaWorldController.LateUpdate` / `ChunkLayer.Commit`）**：
  - 根因：每帧 `WiringSystem.UpdateTimers` 与每次 `chunk.Rebuild` 传入实例方法组（`GetTileTex`、`GetWallTex`、`GetSpecialTex`、`GetMaterialForTexture`、`NotifyLightingChangedAround`、`OnTileWashedByLiquid`）每次都会分配新的 `Func<>` / `Action<>` 委托对象；`_prewarmQueue.Sort` 捕获局部变量产生闭包分配；`ChunkLayer.Commit` 每次调用 `_submeshMaterials.ToArray()` 分配新 `Material[]`；`LateUpdate` 每帧调用 `_playerTransform.GetComponent<PlayerController2D>()`。
  - 优化：在 `TerrariaWorldController` 中缓存上述委托实例、比较器与 `PlayerController2D` 引用；在 `ChunkLayer` 中按子网格数量缓存复用 `_sharedMaterialsArray`。
- **HUD 与资源条每帧字符串格式化（`GameHUD.Update` / `TerrariaResourceAndTooltipUI.Update` / `SceneMetrics.FormatLocation`）**：
  - 根因：`UpdateStatusText()` 每帧无条件格式化时钟、罗盘英尺、深度/群系文本；`UpdateBuffBar()` 每帧格式化增益倒计时；`UpdateResourceBars()` 每帧格式化 `"生命: {hp}/{maxHp}"`（固定每帧 3 次分配共 84 B）。
  - 优化：新增 `WorldLighting.GetVanillaClockMinuteKey`、`SceneMetrics.FormatLocation` 结果缓存，以及 HUD 状态栏、增益栏、生命标题的键值脏检查，仅在显示数值变化时才构造字符串并写回 uGUI `Text.text`。
- **相机缓存与弹丸注册表（根据测量结果落地）**：
  - **相机缓存**：`ProjectileEntity.StepSimulation` 在 `aiStyle 9`（魔法飞弹）与 `aiStyle 99`（悠悠球）每个物理子步中多次访问 `Camera.main`。已在 `ProjectileEntity` 中缓存 `_camera` 引用（初始化时绑定并在为空时兜底获取），消除引导弹幕飞行期间的重复原生标签查找。
  - **弹丸注册表**：与 `EnemyEntity.ActiveEnemies`、`TownNpcEntity.ActiveTownNpcs` 对齐，在 `ProjectileEntity` 中新增静态注册表 `ActiveProjectiles`（通过 `OnEnable` / `OnDisable` 维护），并将 `GameBootstrap.ClearTransientEntities()` 中的 `FindObjectsByType<ProjectileEntity>()` 替换为遍历 `ActiveProjectiles`，消除世界切换时的全场景对象扫描与数组分配（实机验证切换前后 `before=8 -> after=0`）。

### 2. 优化前后 Profiler 对比（203 帧实机采样）

| 指标 / Marker | 优化前 | 优化后 | 变化 |
|---|---:|---:|---:|
| `GameBootstrap.LateUpdate()` GC.Alloc（总计 / 帧均） | 122,986 B / 605.8 B | **0 B / 0.0 B** | **-100.0%** |
| `GameHUD.Update()` GC.Alloc（总计 / 帧均） | 68,724 B / 338.5 B | **2,120 B / 10.4 B** | **-96.9%** |
| `TerrariaResourceAndTooltipUI.Update()` GC.Alloc（总计 / 帧均） | 16,666 B / 82.1 B | **246 B / 1.2 B** | **-98.5%** |
| `TerrariaWorldController.LateUpdate()` GC.Alloc（总计 / 帧均） | 68,376 B / 336.8 B | **34,408 B / 169.5 B** | **-49.7%** |
| `GameBootstrap.LateUpdate()` 帧均耗时 | 1.081 ms | **0.621 ms** | **-42.6%** |
| `GameHUD.Update()` 帧均耗时 | 0.246 ms | **0.032 ms** | **-87.0%** |
| `TerrariaWorldController.LateUpdate()` 帧均 / 峰值耗时 | 2.601 ms / 19.183 ms | **1.734 ms / 13.030 ms** | **-33.3% / -32.1%** |
| Main Thread Active 耗时（中位数 / 均值 / P95 / 峰值） | 2.489 / 6.227 / 19.626 / 33.796 ms | **1.460 / 3.661 / 13.031 / 17.134 ms** | **本次报告样本均值 -41.2%；不代表长期稳定 60 FPS** |

## 后续大文件拆分与方案收尾状态

三个大组件的 partial 拆分、行数和单独验证范围见 [REFACTOR_SPLIT.md](REFACTOR_SPLIT.md)。

| 原方案条目 | 当前状态 | 说明 |
|---|---|---|
| 资源生命周期修复与预切片资产化 | **已完成** | 独立提交 `f25f2fe6`，2749 组预切片集、3 个交互预制体、2 张触控贴图与运行时缓存全部通过校验 |
| `GameHUD` / `PlayerController2D` / `PlayerInteraction` 拆分 | **已完成** | 独立提交 `c53128ba`，26 个源码文件全部低于 800 行，组件 GUID 与序列化绑定不变 |
| 独立 macOS Player 实机验收 | **已完成** | Release / Dev Player 均实际启动，战斗、挖掘、放置、背包、宝箱、合成与 3 种尺寸世界切换全部通过 |
| Profiler 性能测量与 GC/帧耗时优化 | **已完成** | 消除 HUD/资源条每帧字符串分配与世界更新委托/材质数组分配，主线程均值耗时降低 41.2% |
| 相机缓存与弹丸注册表 | **已完成** | `ProjectileEntity` 缓存 `_camera` 并维护 `ActiveProjectiles` 注册表，`ClearTransientEntities` 移除 `FindObjectsByType` |
| Catalog 生成说明补充 | **已完成** | 已在本节补充 `Phase3Setup.BuildCatalog()` 与 `Tools/bake_sprite_slices.py` 的协同流程 |
| 程序集定义（`asmdef`）划分 | **暂缓** | 保持单主程序集与 Editor 程序集结构，避免跨程序集可见性调整干扰当前 partial 拆分与验证脚本 |
