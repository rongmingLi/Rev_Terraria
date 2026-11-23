# 资源生命周期分支：证据归档与合并前复核

复核日期：2026-11-23。分支：`fix/resource-lifecycle`。代码范围：`ea61d6a2..16a58a81`。本归档不代表重新执行过独立 Player 验收或性能采样。

## 结论

本轮静态审查未发现明确的代码阻塞问题；运行验证证据不完整，暂不签署无条件合并通过，也未执行合并。

三个业务提交存在，复核开始时 worktree 与原 ExportedProject 均干净。资源所有权、池内 Mesh 保留、partial 初始化顺序及性能修改的直接调用链已检查。未发现新依赖或外部通信入口。

## 本轮重新执行并通过

原始命令输出见 `static-checks.json`。

- `python3 Tools/bake_sprite_slices.py --check`：2749 个切片集、17289 个切片定义，0 文件更新。
- 三个目标组件共 26 个文件，全部不超过 800 行，最大 707 行，均有 `.meta`。
- 从 Git 提取 `c53128ba` 的目标组件后，使用原 Roslyn 校验工具对照归档基线：成员源码哈希集合、字段/属性顺序、入口 GUID 一致。
- 拆分前的三个入口源文件与 `f25f2fe6` 精确一致。
- C#、Python、Markdown 的提交差异空白检查通过。

后续性能提交有意修改了部分成员，不能用拆分前哈希来要求当前 HEAD 完全一致。上述机械验证针对拆分提交本身。

## 已保存资料

`manifest.json` 列出来源、字节数与 SHA-256。归档哈希只保证文件字节得到保全，不能证明历史测试成功。

- `scripts/`：Roslyn 拆分工具源码、配置与成员基线；构造器 IL 比较工具源码；编辑器 Play Mode 面板/移动/增益探针；同世界重绑资源计数探针。
- `screenshots/`：历史编辑器 Game View 截图，不能替代独立 Player 交互验收。
- `logs/`：历史导入日志，可能包含当时的失败，不作为当前编译通过证据。
- 项目现有 `Assets/Editor/{InteractionVisualValidation,SpriteSliceValidation,ResourceLifecycleValidation}.cs` 为原生验证入口。

探针通过 Unity CLI 的 `script eval --file` 在指定 worktree 编辑器中执行。运行前必须确认 PlayableLoop、进入 Play Mode，并使用专门的测试会话：`playmode-smoke.cs` 会关闭敌人自动生成、清理敌人并打开面板；结束应退出测试会话。同世界重绑探针是异步协程，调用返回 started 不代表通过，必须等待最终日志。两份探针依赖 UnityEditor，不能用它们证明 OSXPlayer 验收。

Roslyn/Cecil 工具源码依赖 Unity 6000.6.9f1 所带 .NET SDK、Microsoft.CodeAnalysis 与 Mono.Cecil；本归档没有复制 SDK、第三方 DLL 或完整 Player 包。可按源码引用重新编译。拆分校验参数为 `Splitter.dll <提取的c53128ba组件根目录> <本归档/scripts/groups.json> verify`，必须连同已有 SpriteSlices 分文件及所有入口 `.meta` 提取。

## 缺失证据及结论边界

- `/tmp/rl` 当前不存在：两份 `steady-gameplay*.data`、四张独立 Player 截图、OSXPlayer 玩法与跨世界探针及其原始输出未找到。仅检查了项目目录、相关临时目录和用户日志目录，没有扫描整块磁盘。
- 两个 `.app` 包仍存在，但包存在不能证明启动、具体玩法通过或运行时零错误。
- 本机现存 `~/Library/Logs/DrStudios/Terraria/Player.log` 标记 Unity 2021.3.45f2，与本项目版本不符，已排除且未归档。
- 203 帧 GC/耗时数据保留为历史报告值，未重新计算。主线程均值降低 41.2% 不能外推为稳定 60 FPS；还需考虑 GPU、长时间负载及尾部帧。
- 七次世界切换计数稳定只能说明样本未见持续增长，不能证明零泄漏；总对象数也不等同于动态对象所有权或内存字节数。

补齐方式：恢复原始文件，或在相同构建配置、场景和输入负载下重新采集优化前后数据，记录提交、构建标识、预热、采样帧数、分析脚本与原始输出；将新数据直接写入持久目录。重新采样结果必须作为新样本，不能冒充遗失的 203 帧记录。独立 Player 验收也需保留探针与实际输出。

## 代码审查观察

- 动态 Sprite 缓存只释放自身创建的回退资产，共享切片和源纹理借用；背景、世界和区块释放边界与所有者一致。
- HUD 缓存键在重新 Initialize 时重置，世界/角色重绑不会沿用旧显示键；委托缓存绑定当前控制器实例，材质数组按长度复用。
- 相机缓存仅在 Unity 引用为空时重新获取：当前相机保持同一对象的流程可用；以后如切换到另一个仍存活的主相机，需显式刷新引用。这是适用边界，当前未发现相关切换调用。
- 弹幕列表追踪启用组件，当前清图通过延迟 Destroy 并清空注册表。以后若加入停用组件的弹幕池或持久场景，应补相应清理测试。
- 完整 `git diff --check ea61d6a2..16a58a81` 会报告 Circle/Ring 的 Unity 自动生成 `.meta` 空值行尾空格；这是格式项，不影响运行。不能笼统声称全范围空白检查通过。

## 合并状态

本轮只保全证据、补充审查说明并校正报告结论，没有改变游戏代码，没有重跑构建或实际 Player 测试，也没有合并或改动原 ExportedProject 工作文件。asmdef 继续暂缓。
