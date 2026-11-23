# ExportedProject 项目完整性审查报告

审查日期为 2026-11-21，范围是 `TerrariaModUnity/ExportedProject` 的本地工作区。项目声明的 Unity 版本是 `6000.6.9f1`，当前 Git HEAD 为 `1bc760fe`（工作区已干净，本地 `main` 领先 `origin/main` 3 个提交）。 [Unity 版本](../ExportedProject/ProjectSettings/ProjectVersion.txt)

**结论：报告及复查中列出的全部 P1 / P2 代码与资源配置问题均已修复、验证并提交至本地 `HEAD`（`1bc760fe`）；当前剩余收尾项为在 Unity 编辑器中重新构建 macOS Player 并做实机验收。**

## 主要发现与修复状态

### 已修复（原 P1） · 运行时目录漏绑 13 张玩法数据表

原问题：`GameContentCatalog.asset` 仅绑定了物品、配方和两个教程存档，其余 13 张玩法表未绑定，Player 构建会读到空表。

修复结果：已更新 [Phase3Setup.cs](../ExportedProject/Assets/Editor/Phase3Setup.cs#L104) 与 [GameContentCatalog.asset](../ExportedProject/Assets/Resources/GameContentCatalog.asset#L15)，将全部 15 张玩法 JSON 绑定为序列化 `TextAsset` 引用（15/15 均指向有效 `.meta` GUID），并在 [GameDatabases.cs](../ExportedProject/Assets/Scripts/Data/GameDatabases.cs#L656) 的初始化日志中补齐第 15 张表 `Shimmer` 计数。

### 已修复（原 P1） · 矿车、装备、抓钩、电路、Buff、小地图及部分战斗贴图依赖编辑器加载

原问题：矿车、头盔和腿甲、抓钩链条 `Chain`、四色电线、致动器以及大量 NPC / 弹射物 / Buff 贴图未索引；此外 `WorldMinimap` 加载边框、出生点、向导头像、Boss 头像和全图背景 5 处贴图时传参为 `null`，在 Player 中会退化为默认样式且边框回退的半透明深色矩形会遮暗小地图。

修复结果：已更新 [Phase3Setup.cs](../ExportedProject/Assets/Editor/Phase3Setup.cs#L158) 与 [GameContentCatalog.asset](../ExportedProject/Assets/Resources/GameContentCatalog.asset#L14443) 的 `playerTextures` 命名贴图索引（共 2,865 条，全部 GUID 可解析），覆盖 `Mount_Minecart`、292 张 `Armor_Head_*`、253 张 `Armor_Legs_*`、`Chain`、`Wires`–`Wires4` / `WiresNew`、`Actuator`、778 张 `NPC_*`、1,135 张 `Projectile_*`、389 张 `Buff_*` 及全部 UI / 背景贴图；已修改 [GameHUD.cs](../ExportedProject/Assets/Scripts/UI/GameHUD.cs#L245) 将 `_catalog` 传入 [WorldMinimap.cs](../ExportedProject/Assets/Scripts/UI/WorldMinimap.cs#L85)（并支持 `Resources.Load` 兜底与禁用遮暗回退层）。全量扫描运行时脚本字面量贴图键缺失数与传 `null` 目录调用数均为 0。 [玩家贴图加载](../ExportedProject/Assets/Scripts/Player/PlayerController2D.cs#L2250) · [抓钩贴图加载](../ExportedProject/Assets/Scripts/Player/PlayerController2D.cs#L1102) · [电路贴图加载](../ExportedProject/Assets/Scripts/World/TerrariaWorldController.cs#L489) · [战斗贴图加载](../ExportedProject/Assets/Scripts/Combat/EnemyManager.cs#L157) · [Buff 图标加载](../ExportedProject/Assets/Scripts/UI/GameHUD.cs#L1104) · [小地图贴图加载](../ExportedProject/Assets/Scripts/UI/WorldMinimap.cs#L481)

### 已修复（本地） · Git 版本复现与旧产物同步

初审遗留的 70 个 Phase 6 工作区文件已提交为 `1e4ec4ea`，本轮修复涉及的 11 个文件（目录补绑、小地图修复、昼夜存档修复及旧资产清理）已提交至本地 `main`（`1bc760fe`），当前工作区完全干净，可直接从本地 `HEAD` 复现修复后版本。本地 `main` 领先 `origin/main` 3 个提交，尚未推送远端；现有 `terraria.app` 的游戏程序集日期仍为 2026-11-17，需在 Unity 中重新构建 Player。 [URP 配置](../ExportedProject/ProjectSettings/GraphicsSettings.asset#L80)

### 已修复（原 P1） · 世界存档无法恢复昼夜进度

原问题：`WorldSaveIO` 的头部读写在 `RockLayer` 处停止，且 `preservedHeader` 分支原样写回旧头部，导致重读后均恢复为白天 `13500`。

修复结果：已在 [WorldSaveIO.cs](../ExportedProject/Assets/Scripts/SaveIO/WorldSaveIO.cs#L367) 的 `ReadHeaderCore` 与 `WriteMinimalHeader` 中补齐 `double Time` 与 `bool DayTime` 序列化（贴合 Terraria v2 `RockLayer` 后的原版二进制布局），并新增 `PatchPreservedHeaderTime` 在保存原版头时同步回写昼夜字段、对历史旧最小头自动向后兼容并升级。使用重编程序集实测：`Tutorial`（`5973` 白天 → `8100` 夜间 → `27000` 白天）、`WorldGenerator` 新建世界（`8100` 夜间）及旧最小头存档升级（默认 `13500` → 升级保存 `8100` 夜间）均往返一致，地块/墙/电线/帧坐标/绘漆/液体/箱子与文件尾校验全部通过。 [世界存档读写](../ExportedProject/Assets/Scripts/SaveIO/WorldSaveIO.cs#L205) · [世界时间默认值](../ExportedProject/Assets/Scripts/World/WorldMap.cs#L30)

### 已修复（原 P2） · 旧导出资产仍有 24 处失效脚本引用

原问题：未启用的 `ReleaseScene.unity`（23 处）与旧 `Resources/managers/SoundManager.asset`（1 处）共有 24 处失效脚本引用（8 个 GUID 全部对应 `Reference~/`）。

修复结果：确认两份旧导出资产在 `Assets/` 与 `ProjectSettings/` 中均无任何引用后已移除（含对应 `.meta`），避免旧 `SoundManager.asset` 随 `Resources/` 混入运行包。全量扫描 `Assets/` 失效 `m_Script` 引用已降为 0，缺失 `.meta` 与重复 GUID 均为 0。 [构建入口](../ExportedProject/ProjectSettings/EditorBuildSettings.asset#L7)

### 已修复（原 P2） · 切世界或反复读档导致小地图纹理泄漏

原问题：`WorldMinimap.Initialize` 每次直接 `new Texture2D` 覆盖 `_mapTex`（4200×1200 RGBA32 单张约 19 MiB），旧纹理未释放且每次重建 UI 重复创建运行时 Sprite。

修复结果：已在 [WorldMinimap.cs](../ExportedProject/Assets/Scripts/UI/WorldMinimap.cs#L85) 中改为同尺寸世界复用 `_mapTex` 与 `_pixels`/`_explored` 缓冲、尺寸变更时先解绑并 `Destroy(_mapTex)`，补充 `OnDestroy` 清理 `_mapTex`，并缓存 5 个小地图 UI Sprite 避免重复创建。实机连续读档切图时建议顺带做一次内存观察确认。

## 验证结果与边界

- **编译。** 使用 Unity `6000.6.9f1` 自带的 C# 编译器、项目生成的编译参数及本地包程序集，重新编译了修改后的全部 59 个运行脚本和 4 个编辑器脚本，两个程序集均以退出码 0 编译通过（无报错、无警告）。
- **资源和依赖。** 重扫全量资产未发现缺失 `.meta`、重复 GUID 或失效 `m_Script` 引用。`GameContentCatalog.asset` 共绑定 15/15 玩法 JSON 与 10,087 条有效 GUID 引用（0 条失效）；脚本中传 `null` 目录的贴图加载调用为 0。42 个直接包依赖与锁文件一致。
- **存档与世界生成。** 用重编后的 `Assembly-CSharp.dll` 实测 `Tutorial`、`WorldGenerator`（`1600×600`）与旧最小头存档的昼夜往返与全数组一致性校验全部通过。人工清单中的液体显示、电路卡人和矿车表现仍需按当前版本在实机复测。 [世界生成入口](../ExportedProject/Assets/Scripts/World/WorldGenerator.cs#L58) · [微光池生成](../ExportedProject/Assets/Scripts/World/WorldGenerator.cs#L714) · [人工验收清单](../ManualTests/Phase6_人工验收清单.md#L40)
- **玩法范围。** 历史 Unity 日志记录了教程、新世界和矿车地图成功进入。当前入口直接加载测试玩法，完整的角色与世界选择、联机和后期进度仍未形成闭环。 [启动流程](../ExportedProject/Assets/Scripts/Core/GameBootstrap.cs#L72) · [编辑器日志](../ExportedProject/Logs/Editor.log#L6891)
- **干净导入及 Player 打包。** 沙箱环境下 Unity 批处理因 Package Manager 本地 socket `EPERM` 无法启动，本轮未在命令行完成新的 Player 打包与实机 Play Mode 验收；现有存档未被修改。

## 剩余收尾建议

1. 按需将本地 `main`（领先 `origin/main` 3 个提交，最新 `1bc760fe`）推送至远端。
2. 在 Unity 编辑器中从 `1bc760fe` 重新构建一个 macOS Player，实测 15 张数据表加载、矿车/装备/抓钩/电路/Buff/小地图贴图显示、昼夜存档重读以及连续读档切图内存稳定性。
