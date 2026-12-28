# 从大厅读到可复用的示例

[运行工程](README.md#第一次打开) · [按模块找用法](DevelopmentCoverage.md#按任务查找) · [小游戏构建与排查](PlatformVerification.md) · [实测记录](Validation.md)

在 Unity Hub 打开仓库内的 `Samples/OrbitMergeFlagship`，运行[主场景](Assets/Game/Scenes/OrbitMergeFlagship.unity)。点 **Samples**，每行下方的路径从 [Assets/Game](Assets/Game) 起算。下面三条路线都能离线体验。先找目标玩法的规则和契约，再看它怎样接入宿主。

## 只想提取一个玩法

想先在 Unity 之外验证玩法，可运行[最小 .NET 消费工程](Verification/Pulse/README.md)。它直接编译下表的规则、玩法契约和用例。

在旗舰场景选择 **Puzzles → Pulse**。从左上角开始按行数格，第一格记为 1。先点 1、2，看到 `Out of shots!` 后点 **Retry**。再点 3、8，看到 `Cleared!`。切到其他玩法再进入 Pulse，应从第一关重新开始。

| 阅读顺序 | 示例责任 | 提取到新游戏时 |
| --- | --- | --- |
| [PulseRound](Assets/Game/Core/PulseRound.cs) | 处理扣点、连锁、剩余次数与胜负 | 先验证纯逻辑。测试用从 0 开始的格号，对应上面的 2、7 |
| [IStageGame](Assets/Game/Features/Stages/Contracts/IStageGame.cs) 和 [PulseUseCase](Assets/Game/Features/Stages/PulseUseCase.cs) | 先调用 `StartRound()`，再用 `Tap(index)` 接收操作。无效输入返回 false，成功操作通过注入的 `IHapticsService` 请求反馈 | 触感服务由组合根提供，规则层无需引用平台 SDK |
| [StagePresenter](Assets/Game/Features/Stages/StagePresenter.cs) 和 [HUD Presenter](Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs) | HUD 将关卡状态交给 `IStagePresenter`，后者通过 `IStageView` 更新标题、格子与可点击状态 | 有自己的布局时实现视图契约，保留 Pulse 的渲染分支即可 |
| [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 和 [宿主用例](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) | 按模式创建实例，重试沿用该实例，`ExitCurrentMode` 清除关卡引用 | 只复用本玩法的组装和退出步骤，其他 Lab 无需引入 |

关卡生命周期有差异。[Lights](Assets/Game/Features/Stages/LightsUseCase.cs) 的 `Open()` 保留关卡号并重置棋盘，[Memory](Assets/Game/Features/Stages/MemoryUseCase.cs) 复用发牌计数。移植前明确“重试”“再次进入”和“下一关”各自保留什么。

## 要做独立窗口或带奖励的长流程

点 **Play Forge Expedition**，开始一局，点 **Back to samples**，再进入应能继续战斗。具体招式、结算和成长见[完整流程](README.md#forge-expedition-综合示例)。

- [ExpeditionUseCase](Assets/Game/Features/Expedition/ExpeditionUseCase.cs) 管理局内和持久进度。窗口关闭不等于本局结算。
- [ExpeditionPresenter](Assets/Game/Features/Expedition/ExpeditionPresenter.cs) 在打开时订阅 `View.Press` 并用窗口令牌刷新体力，在关闭前解除订阅。缓存窗口仍保留对象，刷新任务随本次打开结束。
- [ExpeditionView](Assets/Game/Features/Expedition/ExpeditionView.cs) 负责控件和事件。返回大厅、钱包刷新和视频回调由组合根传入。默认模拟视频只用于演示业务流程。

## 要接入大厅

1. 在 [SampleCatalog](Assets/Game/Features/SampleMenu/SampleCatalog.cs) 找到分类。每项填写目标 `BoardMode`、短标题和能直接打开的源码相对路径。可用多行解释同一页面的不同功能，例如 Trail 和 Slide。
2. 已有页面复用 `NavigateToSample`。同一目标保留当前进度，切换时走宿主退出逻辑。新增独立模式还需接入创建、输入、状态渲染和退出。入口只导航，购买、领奖等动作由玩家另行确认。
3. [视图](Assets/Game/Features/SampleMenu/SampleMenuView.cs) 的画布目前容纳五个分类，每页最多七行。创建遮罩前，ValidateCapacity 会检查全部分类。第六个分类或某一页的第八行会触发异常，提示实际数量与上限，行数超限还会报告分类名。扩容前先修改布局与[路由测试](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.Navigation.cs#L66)，核对短页、标题和源码路径均可见且不溢出。
4. [大厅 Presenter](Assets/Game/Features/SampleMenu/SampleMenuPresenter.cs) 在窗口关闭成功后才调用目标回调。重新打开缓存窗口会恢复上次分类。**Back** 关闭大厅，Beacon 等暂停中的玩法仍需手动恢复。

组合根的 RegisterWindows 在绑定宿主和视图后注册窗口工厂，再恢复存档并打开 HUD。宿主用例的 IsCurrentScreen 同时检查释放、取消、模式和页面版本，防止离开后重新进入相同模式时显示旧请求结果。ReadRoundStats 只读取当前页面需要的状态，避免触发其他实验服务的延迟创建。

## 资源和回归入口

[按职责查全部 PlayMode 用例](Verification/PlayMode.md)

| 要检查的行为 | 入口和判据 |
| --- | --- |
| 配置与语言 | 从 [Configs](Assets/Game/Configs) 和[场景构建器](Assets/Game/Editor/OrbitMergeSceneBuilder.cs) 查内置绑定。按地址加载、取消与租约释放见[集成测试](Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs) |
| 场景与预制体 | Systems → Trail，执行 Load、Unload 再进入。对照 [TrailStage](Assets/Game/Bootstrap/TrailStage.cs)、[附加场景](Assets/Game/Scenes/OrbitTrail.unity) 和 [Resources](Assets/Game/Resources)。保留资源路径和对应 .meta，按需查看 [YooAsset 变体](README.md#trail-切换到-yooasset) |
| 关卡重试与退出 | [Pulse 三关](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.Gameplay.cs#L295)、[切换清理](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.Gameplay.cs#L327)、[预算与历史边界](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.Gameplay.cs#L358) |
| 弹窗生命周期 | [缓存后停止刷新](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.Expedition.cs#L73)、[中断后继续与结算](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.Expedition.cs#L116) |

在仓库根运行 `./Tools/Scripts/run_unity_tests.sh sample`，使用隔离副本和本地 Go 服务。手动体验上述路线无需启动服务。查版本和实测范围请看[验收报告](Acceptance.md)与[性能记录](Performance.md)，正式渠道和真机条件见[发布待办](ReleaseGates.md)。
