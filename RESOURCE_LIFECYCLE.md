# 资源生命周期改造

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

Player 构建：macOS StandaloneOSX 原生构建已成功，用时约 28 秒，0 warnings / 0 errors，产物为 `/private/tmp/TerrariaResourceVerify-20261123.app`，BuildReport 总大小 1541662996 bytes。独立 Player 实际启动、完整手动交互及不同尺寸世界切换仍待验收。

构建期间 Unity 自动序列化了三个 URP 设置资产；这三份构建副作用已备份到 `/private/tmp/terraria-resource-build-side-effects` 并恢复至构建前的基线，不混入此次代码改造。

首次原生验证修正了验证脚本本身的两处误判：内置额外材质改用 `AssetDatabase.GetBuiltinExtraResource` 加载；颜色按 LineRenderer 实际使用的 8-bit 量化值比较。编辑器探针确认，预制体颜色与原 C# setter 得到的颜色完全一致。

## 固定交互与触控资源

- `Assets/Resources/InteractionVisuals/` 的三个预制体配置图块光标、手柄准星和锁定框角标，共用 Unity 内置 Sprites-Default 材质。
- `PlayerInteraction.Initialize()` 复用光标和准星，避免每次重绑世界时增加光标对象。
- 触控圆形、圆环使用 `Assets/Resources/TouchControls/` 的固定 PNG / Sprite，保留 64px、64 PPU、Bilinear、无 mipmap 设置，运行时只加载共享资产。
- 触控图片生成器：`python3 Tools/bake_touch_sprites.py`。两张图共 8192 个 RGBA 像素已与提取出的原 C# 公式（独立 .NET 探针）逐像素对照一致。

## 切片资产与动态回退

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

## 后续大文件拆分

三个大组件的 partial 拆分、行数和单独验证范围见 [REFACTOR_SPLIT.md](REFACTOR_SPLIT.md)。资源生命周期测试已在拆分后重新运行通过。
