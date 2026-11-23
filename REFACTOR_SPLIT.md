# 大文件 partial 拆分

> 证据复核（2026-11-23）：本页独立 Player 玩法、跨尺寸切换及 203 帧性能数字来自此前完成报告；原始 `/tmp/rl` 目录当前不存在，本轮未重新执行这些测试，不能视为已独立复核。已保全资料、缺失清单和合并前审查结论见 [验证归档](Docs/Verification/resource-lifecycle-2026-11-23/README.md)。

分支：`fix/resource-lifecycle`。本轮只处理 GameHUD、PlayerController2D、PlayerInteraction，在已有资源生命周期修改之上进行物理拆分。

## 文件边界

| 组件入口 | 拆分前 | 拆分后 | 分文件 |
|---|---:|---:|---|
| GameHUD.cs | 3794 | 372 | Inventory 547、Input 545、Layout 682、Status 318、Equipment 168、Chest 292、NpcShop 376、Crafting 411、Settings 134、Touch 159 |
| PlayerController2D.cs | 2796 | 423 | StatsAndBuffs 465、Mounts 164、Grapple 329、Movement 707、Environment 354、Rendering 462；保留已有 SpriteSlices 59 |
| PlayerInteraction.cs | 2010 | 360 | Pointer 405、ItemUse 312、Combat 199、Mining 371、Placement 178、WorldInteraction 281 |

共新增 22 个职责分文件，全部低于 800 行，最大文件为 PlayerController2D.Movement.cs（707 行）。小功能保持完整边界，没有为凑行数合并无关职责。

入口文件保留依赖、状态字段、初始化和帧循环；分文件承接对应功能方法。本轮是 partial 文件组织调整，同一组件仍共享其私有状态，没有宣称已拆成互相独立的业务类。

## 兼容性保证

- 使用 Roslyn 语法树逐个移动完整方法，不改方法体、方法签名、访问级别或注释。
- 拆分前后的全部类成员源码哈希集合一致；字段和属性声明的顺序、内容及所在文件保持不变。
- GameHUD 与 PlayerInteraction 的原声明增加 partial；PlayerController2D 已是 partial。
- 原入口 `.cs.meta` 和组件 GUID 保持不变；新 `.meta` 由 Unity 原生导入产生。
- 字段和初始化表达式留在原文件，避免引入跨 partial 文件的初始化顺序变化。
- SpriteSlice 描述生成一致性检查仍通过，没有重新生成或迁移贴图、切片描述、场景或 Catalog。

## 已完成验证

- 三批分别完成 Unity 原生重编译，均无编译错误。
- 每批后逐成员源码、字段/属性顺序和组件 GUID 核对通过。
- 编辑器中的 InteractionVisualValidation、SpriteSliceValidation 重跑通过。
- PlayableLoop 实际运行，确认游戏帧推进。
- 原生组件绑定仍指向三个原入口脚本。
- Play Mode API 回归：背包/合成/装备面板打开，箱子打开与关闭，NPC 对话打开与关闭，均通过；未执行物品消费或存档写入。
- 在独立的临时平地世界中，以原控制器的固定 60Hz 移动函数验证移动与跳跃：向右移动 4.64166546 tiles，跳跃上升 4.070633 tiles；增益添加、属性生效和移除通过。此项是运行时受控探针，不是键盘或手柄人工验收。
- ResourceLifecycleValidation 在 Play Mode 重跑通过。Console 在本次 cursor 94 之后没有新增错误或警告；已有历史错误未清除。
- 已查看背包展开后的 Game View 截图：`/private/tmp/terraria-partial-refactor/hud-playmode.png`。
- 已退出本次启动的 Play Mode，关闭临时自动 tick。

macOS StandaloneOSX Player 原生构建成功，0 warnings / 0 errors，用时约 10.6 秒，输出 `/private/tmp/TerrariaPartialRefactor-20261123.app`。构建副作用产生的 URP 设置已备份并恢复为构建前的精确字节。

另将拆分前 Player 程序集与拆分后程序集通过 Mono.Cecil 对照，解析元数据 token 后，GameHUD 的实例/静态初始化器（2 个）、PlayerController2D 的构造器（1 个）、PlayerInteraction 的构造器（1 个）指令完全一致，确认构造器初始化顺序没有变化。这项不等同于全部方法的二进制一致性；全部方法内容的保证来自前述语法树源码核对。

目标组件的 26 个源码文件均低于 800 行，新文件 metadata 配对、GUID 唯一性、新 C#/Markdown 文件空白和 git diff --check 均通过。

## 独立 macOS Player 实机验收与收尾状态

- 独立 macOS Player（`OSXPlayer`）已实际启动并完成实机交互验收：
  - **战斗**：近战挥砍命中与远程/魔法飞弹（`aiStyle 9`）/悠悠球（`aiStyle 99`）弹幕命中击杀通过。
  - **挖掘与放置**：石块渐进挖掘、裂纹覆盖层显示与回收、掉落物生成、方块放置与背包扣减通过。
  - **背包与交互面板**：背包开关、右键拆分堆叠与放回、右键自动穿戴装备、宝箱打开与关闭、合成配方环境扫描通过。
  - **跨尺寸世界切换**：在 `PCVerifyTest`（`800×360`）、`MinecartTest`（`600×240`）、`Tutorial`（`4200×1200`）与 `Terraria Small`（`4200×1200`）之间连续切换 7 次，`Sprite`（6485）、`Texture2D`（10116）、`Material`（84）、`Mesh`（134~135）计数在所报告样本中稳定（不能据此认定零泄漏），切图后残留 `ProjectileEntity` 为 0。
- Profiler 实机采样测量与 GC.Alloc / 帧耗时优化、Catalog 生成说明、相机缓存与弹丸注册表落地，以及 `asmdef` 暂缓结论详见 [RESOURCE_LIFECYCLE.md](RESOURCE_LIFECYCLE.md)。
