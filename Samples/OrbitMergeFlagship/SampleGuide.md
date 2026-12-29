# 从大厅读到可复用的示例

[运行工程](README.md#第一次打开) · [按模块找用法](DevelopmentCoverage.md#按任务查找) · [小游戏构建与排查](PlatformVerification.md) · [实测记录](Validation.md)

在 Unity Hub 打开仓库内的 `Samples/OrbitMergeFlagship`，运行[主场景](Assets/Game/Scenes/OrbitMergeFlagship.unity)。点 **Samples**，每行下方的路径从 [Assets/Game](Assets/Game) 起算。下面三条路线都能离线体验。先找目标玩法的规则和契约，再看它怎样接入宿主。

## 示例代码放在哪里

以文件夹中的程序集定义为边界。新增示例时先找同类用法，沿用现有程序集和命名空间。

| 需要写的代码 | 参考位置 | 接入与退出 |
| --- | --- | --- |
| 玩法规则和状态 | [Game.Core](Assets/Game/Core) | 纯 C# 代码只声明必要的接口。例如 [SnakeRound 和 CargoRound](Assets/Game/Core/PuzzleRounds.cs) 分别依赖 ISnakeBody 和 IMoveHistory |
| 用户操作与显示 | [关卡用例](Assets/Game/Features/Stages)、[视图契约](Assets/Game/Features/Stages/Contracts/StageContracts.cs) | 玩法依赖由构造函数接收。显示层只读当前状态。跨功能调用使用契约或组合根传入的回调 |
| 框架机制接入 | [Game.Bootstrap.Gameplay](Assets/Game/Bootstrap/Gameplay) | 在[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)创建实现，交给宿主。计时器、命令队列、对象池等实现依赖留在这一层 |
| 可复现的测试 | [场景夹具](Assets/Game/Tests/PlayMode/OrbitMerge)、[独立集成测试](Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs) | 依赖同一套场景初始化与清理的测试放进相应主题文件。纯 .NET 消费工程在 [Verification](Verification)，不进入 Unity 导入目录 |

### 从玩法找到资源释放位置

- [SnakeBody](Assets/Game/Bootstrap/Gameplay/SnakeBody.cs) 持有节段租约。移动时先还尾节，退出时 Clear 归还活跃节段并只留两个空闲对象。对照 [Snake 重开步骤](README.md#snake-贪吃蛇与对象池)。
- [MoveHistory](Assets/Game/Bootstrap/Gameplay/MoveHistory.cs) 负责可撤销命令。Cargo 换关或退出时清空历史，旧命令不能修改下一局。[复验撤销分支](README.md#cargo-推箱子与命令历史)。
- [BeaconSession](Assets/Game/Bootstrap/Gameplay/BeaconSession.cs) 使用注入的计时服务。暂停保留剩余时间，Stop 取消计时并断开渲染回调。宿主不释放共享计时服务。
- [ForgeTurn](Assets/Game/Bootstrap/Gameplay/ForgeTurn.cs) 每局持有独立命令队列。能量不足和取消分别返回提示，finally 清空待执行命令。宿主的 StopForge 在退出或重开时释放这一局的队列。

这四个实现由 [ExitCurrentMode](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs#L558) 统一结束当前玩法。新增资源时同时检查重开、切换、异步返回和宿主销毁四条路径。首次进入失败时，宿主只关闭已创建的实验，恢复 Merge 并继续抛出异常。Lazy 会缓存工厂异常，同一容器内再次访问该入口仍会失败，其他入口可继续使用。

### 三种不同的清理时机

- [宿主用例](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs#L405)先检查构造参数，再订阅红点和暂停事件。订阅中途或首次快照失败时，容器还没有接管实例，构造函数须自行逆序释放已取得的句柄并重新抛出异常。正常销毁复用同一清理方法。
- [大厅窗口](Assets/Game/Features/SampleMenu/SampleMenuPresenter.cs)每次打开都绑定具名事件，关闭前成对解绑。缓存保留上次分类，关闭后迟到的按钮事件不能改动分类。响应式窗口另见[绑定指南](../../Docs/modules/ui-system.md#4-生命周期与性能契约)。
- [订单实验](Assets/Game/Bootstrap/OrderLab.cs)的服务对象在启动时参与补单。进入实验才创建交互会话，返回 Merge 时结束会话。不要用宿主的 Lazy 访问次数推断容器已经创建了哪些对象。计数口径见[性能记录](Performance.md)。

## 只想提取一个玩法

想先在 Unity 之外验证玩法，可运行[最小 .NET 消费工程](Verification/Pulse/README.md)。它直接编译下表的规则、玩法契约和用例。

在旗舰场景选择 **Puzzles → Pulse**。从左上角开始按行数格，第一格记为 1。先点 1、2，看到 `Out of shots!` 后点 **Retry**。再点 3、8，看到 `Cleared!`。切到其他玩法再进入 Pulse，应从第一关重新开始。

| 阅读顺序 | 示例责任 | 提取到新游戏时 |
| --- | --- | --- |
| [PulseRound](Assets/Game/Core/PulseRound.cs) | 处理扣点、连锁、剩余次数与胜负 | 先验证纯逻辑。测试用从 0 开始的格号，对应上面的 2、7 |
| [IStageGame](Assets/Game/Features/Stages/Contracts/IStageGame.cs) 和 [PulseUseCase](Assets/Game/Features/Stages/PulseUseCase.cs) | 先调用 `StartRound()`，再用 `Tap(index)` 接收操作。无效输入返回 false，成功操作通过注入的 `IHapticsService` 请求反馈 | 触感服务由组合根提供，规则层无需引用平台 SDK |
| [StagePresenter](Assets/Game/Features/Stages/StagePresenter.cs) 和 [HUD Presenter](Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs) | HUD 将关卡状态交给 `IStagePresenter`，后者通过 `IStageView` 更新标题、格子与可点击状态 | 有自己的布局时实现视图契约，保留 Pulse 的渲染分支即可 |
| [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 和 [宿主用例](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) | 按模式创建实例，重试沿用该实例，`ExitCurrentMode` 清除关卡引用 | 只复用本玩法的组装和退出步骤，其他 Lab 无需引入 |

四个关卡用例都要求注入触感服务。构造时传入 null 会抛出 ArgumentNullException。开局前 Tap 返回 false，读取棋格和统计前先调用 StartRound。参见[关卡启动测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L595)。

关卡生命周期有差异。[Lights](Assets/Game/Features/Stages/LightsUseCase.cs) 的 `Open()` 保留关卡号并重置棋盘，[Memory](Assets/Game/Features/Stages/MemoryUseCase.cs) 复用发牌计数。移植前明确“重试”“再次进入”和“下一关”各自保留什么。

## 要做独立窗口或带奖励的长流程

点 **Play Forge Expedition**，开始一局，点 **Back to samples**，再进入应能继续战斗。具体招式、结算和成长见[完整流程](README.md#forge-expedition-综合示例)。

- [ExpeditionUseCase](Assets/Game/Features/Expedition/ExpeditionUseCase.cs) 管理局内和持久进度。窗口关闭不等于本局结算。
- [ExpeditionPresenter](Assets/Game/Features/Expedition/ExpeditionPresenter.cs) 在打开时订阅 `View.Press` 并用窗口令牌刷新体力，在关闭前解除订阅。缓存窗口仍保留对象，刷新任务随本次打开结束。
- [ExpeditionView](Assets/Game/Features/Expedition/ExpeditionView.cs) 负责控件和事件。返回大厅、钱包刷新和视频回调由组合根传入。默认模拟视频只用于演示业务流程。

## 要接入大厅

1. 在 [SampleCatalog](Assets/Game/Features/SampleMenu/SampleCatalog.cs) 找到分类。每项填写目标 `BoardMode`、短标题和能直接打开的源码相对路径。可用多行解释同一页面的不同功能，例如 Trail 和 Slide。
2. 已有页面复用 `NavigateToSample`。同一目标保留当前进度，切换时走宿主退出逻辑。新增独立模式还需接入创建、输入、状态渲染和退出。入口只导航，购买、领奖等动作由玩家另行确认。
3. [视图](Assets/Game/Features/SampleMenu/SampleMenuView.cs) 的画布目前容纳五个分类，每页最多七行。创建遮罩前，ValidateCapacity 会检查全部分类。第六个分类或某一页的第八行会触发异常，提示实际数量与上限，行数超限还会报告分类名。扩容前先修改布局与[路由测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs#L67)，核对短页、标题和源码路径均可见且不溢出。调整入口时，同步核对测试中的独立预期表 `ExpectedRoutes`。每行都要匹配实际标题、源码路径和点击后的目标模式，共用页面的入口也要逐行检查。
4. [大厅 Presenter](Assets/Game/Features/SampleMenu/SampleMenuPresenter.cs) 在窗口关闭成功后才调用目标回调。重新打开缓存窗口会恢复上次分类。**Back** 关闭大厅，Beacon 等暂停中的玩法仍需手动恢复。

组合根的 RegisterWindows 在绑定宿主和视图后注册窗口工厂，再恢复存档并打开 HUD。宿主用例的 IsCurrentScreen 同时检查释放、取消、模式和页面版本，防止离开后重新进入相同模式时显示旧请求结果。ReadRoundStats 只读取当前页面需要的状态，避免触发其他实验服务的延迟创建。

## 资源和回归入口

[按职责查全部 PlayMode 用例](Verification/PlayMode.md)

| 要检查的行为 | 入口和判据 |
| --- | --- |
| 配置与语言 | 从 [Configs](Assets/Game/Configs) 和[场景构建器](Assets/Game/Editor/OrbitMergeSceneBuilder.cs) 查内置绑定。按地址加载、取消与租约释放见[集成测试](Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs) |
| 场景与预制体 | Systems → Trail，执行 Load、Unload 再进入。对照 [TrailStage](Assets/Game/Bootstrap/TrailStage.cs)、[附加场景](Assets/Game/Scenes/OrbitTrail.unity) 和 [Resources](Assets/Game/Resources)。保留资源路径和对应 .meta，按需查看 [YooAsset 变体](README.md#trail-切换到-yooasset) |
| 关卡重试与退出 | [Pulse 三关](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L297)、[切换清理](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L329)、[预算与历史边界](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L360) |
| 弹窗生命周期 | [缓存后停止刷新](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs#L73)、[中断后继续与结算](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs#L116) |

在仓库根运行 `./Tools/Scripts/run_unity_tests.sh sample`，使用隔离副本和本地 Go 服务。手动体验上述路线无需启动服务。查版本和实测范围请看[验收报告](Acceptance.md)与[性能记录](Performance.md)，正式渠道和真机条件见[发布待办](ReleaseGates.md)。
