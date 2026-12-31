# 启动管线、会话与生命周期契约

> 覆盖组合根装配（宿主 `GameLifetimeScope` + `GameEntry` / 旗舰样本 `OrbitMergeLifetimeScope` + `OrbitMergeBootEntry`）、`StagedBootPipeline` 三阶段波次并行启动、隐私门控恢复、7 级托管作用域与切号围栏契约。
> 权威代码参考：`Packages/com.hcgf.framework/Runtime/Bootstrap/StagedBootPipeline.cs`、`Packages/com.hcgf.framework/Runtime/Lifecycle/LifecycleScopes.cs`、`Assets/Game/Bootstrap/GameLifetimeScope.cs`、`Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs`。

## 1. 冷启动与隐私门控时序

- [宿主 Boot](../../Assets/Game/Bootstrap/GameLifetimeScope.cs)通过 `GameEntry.StartAsync` 启动。Stage 0 内先建立本地游客会话，再由依赖该步骤的 `LocalSaveBootStep` 读档。宿主不负责打开旗舰 HUD。
- 下图对应[独立样本](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L636)。固定本地身份供演示，不能证明渠道登录成功。流水线的首屏标记与样本 HUD 打开后的标记是两个观察点。

```mermaid
sequenceDiagram
    autonumber
    participant Entry as OrbitMergeBootEntry
    participant Platform as IPlatform
    participant Config as IConfigService
    participant Sess as PlayerSessionService
    participant Save as ShardedSaveService
    participant Pipe as StagedBootPipeline
    participant Consent as LocalConsentService
    participant UI as UIService

    Entry->>Platform: InitializeAsync(ct)
    Entry->>Config: LoadAllAsync(ct)
    Entry->>Sess: SignIn (flagship_p1)
    Entry->>Save: LoadForCurrentSession()
    Entry->>Pipe: RunStage0Async
    Entry->>UI: 绑定宿主、挂接视图、注册工厂
    Entry->>Entry: HydrateFromSave()
    Entry->>UI: OpenAsync (OrbitMergeHudPresenter)
    Entry->>Entry: FirstInteractiveReached = true
    Entry->>Pipe: RunBackgroundAndCommercialStagesAsync(ct)
    alt Consent.AllowsThirdPartySdks == false
        Pipe-->>Consent: 跳过所有 RequiresPrivacyConsent=true 的 Step（记录入待恢复队列）
        Note over Pipe: 0 次三方广告/归因/埋点 SDK 初始化
    else 已授权
        Pipe->>Pipe: 执行符合条件的步骤
    end
```

### 观察步骤与会话

授权后，使用 v2 启动器的项目显式调用 `await coordinator.ResumeConsentGatedStepsAsync(ct)`。旧调用方也可以直接恢复同一个 `StagedBootPipeline`。首次启动、补跑和重试共用 Stage 2 就绪条件。全部步骤完成后，`HcgfBootCoordinator` 才启用商业模块，并保留产品策略与实时隐私门控。图中的独立样本没有自动调用恢复入口。

在阶段结束后复制 `StagedBootPipeline.Outcomes`，按步骤标识检查。未授权跳过会留下 `SkippedForConsent` 记录。允许降级的步骤可能同时有 `Executed` 和 `DegradedError`。授权恢复会追加执行结果，保留先前的跳过记录，不重跑已完成的降级步骤。同一波的完成顺序不固定。

在持有 `PlayerSessionService` 的组合层订阅 `SessionChanged`，在回调中读取新快照，退出订阅范围时退订。切号会取消旧作用域，服务释放不会再发退出通知。业务通过 `IPlayerSession.Current` 和 `IsCurrent` 检查异步结果是否仍然有效。见[启动及切号回归 D012、D016](../../Samples/Verification/OrbitMergeFlagship/DevelopmentCoverage.md#五项接入补充)。

## 2. 三阶段启动契约（`BootStage`）

| 阶段 | 语义 | 取消行为 | 失败策略 | 典型步骤 |
| :--- | :--- | :--- | :--- | :--- |
| `Stage0_Blocking` | 阻塞首屏可交互（TTFI） | 取消立即抛出 | 仅当 `AllowDegradedFailure == true` 时降级记录 | 配置加载、存档加载、核心表校验、主界面准备 |
| `Stage1_Background` | 首屏后后台预热 | 静默退出 | 受 `RequiresPrivacyConsent` 严格 Fail-Closed 门控 | 隐私门控后的三方 SDK 初始化、资源后台预载、远端配置拉取 |
| `Stage2_CommercialReady` | 商业就绪屏障 | 静默退出 | 首次执行时，Stage 2 有步骤因未授权或依赖未完成而跳过，就绪标记保持 `false`。独立的 Stage 1 跳过不一定阻塞 Stage 2 | 商品目录加载（`ProductCatalogBootStep`）、待补单/待履约恢复（`ReconcileAllPending`） |

- **依赖声明**：实现 `IDependentBootStep`（`StepId` + `DependsOn`），`StagedBootPipeline` 在构造期执行 Kahn 拓扑波次切分；存在未知依赖、重复 `StepId` 或环依赖时立即抛 `InvalidOperationException`。
- **进度事件**：每完成一个 Step 自动向 `IEventBus` 发布 `BootProgressEvent(stage, completed, total, progress, description)`。

### 切号和释放期间的回调

若有合并写入尚未落盘，内置会话在更新快照之前先以旧身份刷盘。失败时保留原会话，具体重试条件见[存档契约](../modules/save-and-data.md#4-生命周期并发与升级契约)。

[PlayerSessionService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/PlayerSessionService.cs) 更新快照后再取消旧作用域。SignIn 和 SignOut 执行期间禁止在取消、释放或 SessionChanged 回调里同步嵌套切号，否则抛出 InvalidOperationException。需要再次切换时在外层调用返回后重新检查当前会话。Dispose 使 Current 失效，结束游戏会话，释放玩家作用域，清除事件订阅。重复 Dispose 安全，已释放实例不能重新登录。注册表仍由创建者管理，交易作用域保留至其释放。

每次异步操作开始时保存完整快照，恢复前调用 IsCurrent，禁止只比较玩家 ID。重新登录同账号也会改变 Epoch。参考 [Sessions 实验](../../Samples/Verification/OrbitMergeFlagship/README.md#sessions-切号与延迟写入)。

## 3. 7 级托管作用域与取消边界（`LifecycleScopes.cs`）

`LifetimeScopeKind` 定义了 7 个显式作用域（`Application` / `Player` / `GameSession` / `Run` / `Scene` / `Window` / `Transaction`），底层均基于 `ManagedLifetimeScope`（支持故障隔离的 LIFO 确定性 `Dispose`）：

| 作用域载体 | 对应 `LifetimeScopeKind` | 释放/重置时机 | 允许绑定内容 | 严禁绑定内容 |
| :--- | :--- | :--- | :--- | :--- |
| `LifecycleScopeRegistry.ApplicationScope` | `Application` | 进程退出（`ShutdownCoordinator`） | 应用级单例、配置、存档引擎 | 单窗口 UI 订阅 |
| `PlayerSessionService`（`SessionEpoch`） | `Player` | 账号切换 / 登出时递增 Epoch | 账号归属围栏、云存档同步队列 | 设备级偏好（应入 `SaveBucket.Prefs`） |
| `LifecycleScopeRegistry.GameSessionScope` | `GameSession` | `EndGameSession()` | 单次游玩会话态缓存 | 跨账号持久状态 |
| `LifecycleScopeRegistry.RunScope` / `SceneScope` | `Run` / `Scene` | `BeginNewRun()` / `BeginSceneTransition()` | 单局战斗协程、场景内临时租约 | 跨场景商业交易 |
| `WindowScope`（`WindowPresenterBase` 内置） | `Window` | `CloseInternal()` 时 `CloseAndReset()` | R3 订阅、按钮监听、窗口动效/资产租约 | **商业结算/履约（见下）** |
| `LifecycleScopeRegistry.TransactionScope` | `Transaction` | 进程退出（独立于 Window/Run/Scene） | 广告播放回调、IAP 验单与两阶段履约 | UI 控件直接引用 |

> **关键不变量**：`TransactionScope` 生命周期严格长于 `WindowScope` / `RunScope` / `SceneScope`。`RewardedAdService` 与 `PurchaseService` 内部均通过 `MonetizationTransactionGuard.TransactionToken` 与调用方 UI `CancellationToken` 解耦，因此玩家在广告或支付中关闭弹窗**绝不会中断商业结算与写盘**；同时每步校验 `PlayerSessionSnapshot`（Owner + `SessionEpoch`）防止切号串单。

## 4. 前后台切换、内存告警与账号切换契约

1. **应用暂停/退出（`ApplicationLifecycleBridge` → `IEventBus`）**：
   - [ApplicationLifecycleBridge](../../Packages/com.hcgf.framework/Runtime/Lifecycle/ApplicationLifecycleBridge.cs) 将 Unity 暂停、平台隐藏（`PlatformVisibilityEvent`）和启用时的失焦合并。任一来源仍处于暂停状态时，其余来源恢复不会提前唤醒应用。WebGL Player 默认将失焦计为暂停。
   - 业务订阅去重后的 `AppPauseEvent(isPaused)` 和 `AppQuitEvent`。仅平台适配器发送原始可见性事件。桥接组件仍推进共享计时器，需要冻结的玩法自行暂停对应的 TimerHandle。
   - `AnalyticsPipelineService` 自动在暂停/退出时尝试 Flush 离线缓冲并落盘；`ShutdownCoordinator` 按注册顺序执行有序异步清理。
2. **内存压力（`MemoryPressureService`）**：
   - 订阅低内存信号（特别是微信/抖音小游戏 WASM 内存告警），触发 `IAssets.UnloadUnusedAsync` 与对象池收缩（`BoundedObjectPool` / `PrefabPoolRegistry`）。
3. **切号隔离（`PlayerSessionService`）**：
   - 每次切换 `PlatformScope` 递增 `SessionEpoch`。
   - `ShardedSaveService` 提交前校验 `_session.IsCurrent(batch.Owner)`，不匹配立即回滚并返回 `ErrorCode.OwnerChanged`；`SaveBucket.Prefs` 绑定设备域 `__hcgf_device__`，切号不丢失音量/画质/隐私设置。
   - `PurchaseOrderProcessor` 在验单/发货/确认每一步前后校验 `MonetizationTransactionGuard.IsOwnerStillCurrent`，杜绝 A 账号支付错发给 B 账号。

## 5. 反模式（Anti-Patterns）

- ❌ **在 `MonoBehaviour.Start()` 里手写启动顺序或静态单例初始化** → ✅ 全部通过 `GameLifetimeScope` + `IBootStep` 声明阶段与 `DependsOn`。
- ❌ **把跨窗口的商业后处理或履约手动绑定到 `WindowScope` 上释放** → ✅ UI 动画/刷新绑定 `WindowScope`，商业交易由 `TransactionScope` + `MonetizationTransactionGuard` 保护完成。
- ❌ **无 `IPrivacy` 时默认放行三方 SDK** → ✅ `StagedBootPipeline.ConsentGranted()` 严格 Fail-Closed：`_consent == null` 等价于未授权。

### 独立样本的启动顺序

宿主与样本通过 `RuntimeModuleInstallContext.ForCurrentPlayer` 创建运行上下文。样本的 OrbitMergeBootEntry 先把生成的注册列表、禁用列表与能力映射写入 CapabilityReadinessService，再等待平台服务初始化，再加载配置、建立本地样本会话和读档。此处只初始化平台运行环境，商业 SDK 仍由隐私门控管理。编辑器使用默认平台实现，小游戏开发包通过编译期提供者选择接入官方存储。

Stage 0 成功后启用非商业模块，CommercialReadyReached 为真后才启用 hcgf.monetization 下的模块。广告能力查询会额外读取实时隐私授权。未授权时模块可以已启用，但 QueryCapability<IRewardedAdService>() 返回 Ready 和 runtime_gate_closed。授权变化无需重新注册。可在[样本的 Modules 入口](../../Samples/Verification/OrbitMergeFlagship/README.md#查看模块与广告能力)查看状态。实际播放前仍需检查具体广告服务的就绪情况。

### 样本的跨启动补发检查

[OrbitMergeBootEntry](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 在首屏可操作且商业阶段已就绪后调用 [OrderLab.RecoverOnBootAsync](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrderLab.cs)。实验限本地 BFF 开发包。完成检查与完成奖励发放是两个状态，`GrantCheckFinished` 仅说明本次检查结束。没有预存操作时不发起网络请求。完成的操作校验 CommercialLedger 与 HotProgress 中的原操作号和独立账户星星余额。未完成记录重用原操作号请求，失败后保留记录供下次启动或玩家手动重试。退出订单页不取消启动检查，销毁组合根时取消。该示例没有后台轮询，也不重试真实平台支付。

### 诊断编译选择和启动里程碑

[第二阶段生成器](../../Tools/DotNet/HCGF.Codegen/HcgfBootstrapGenerator.cs) 从 InstallAll 使用的 winningProviders 按相同顺序生成 `HcgfGeneratedBootstrap.GetSelectedProviders()`。调用时得到新数组，每项包含契约全名 Contract、提供者 Id 和 ProviderKind 类型的 Kind。未选中的实现不进入该数组。读取元数据不解析服务，也不执行安装器。调用者可缓存一次结果用于翻页。生成器变化后须通过 verify_all.sh 重建仓库内 Unity 分析器。

[样本 Debug Lab](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/DebugLab.cs) 中 Boot 仅在开发环境下显示上述信息。Production 描述提供者声明，可能包含 null 实现，不能从该标记推断设备支持、联机成功或已授权。开发实验单独构造的客户端也不属于全局装配结果。

[OrbitMergeBootEntry](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 从 BootAsync 入口开始，用作用域内 IClock.MonotonicMilliseconds 记录平台初始化、配置加载、HUD 打开和商业阶段返回的累计毫秒数。-1 表示尚未到达，0 表示同一毫秒内完成。该值不含引擎启动、分包下载和容器构建。商业阶段结束后，隐私门控仍可阻止具体 SDK 执行。

### 独立样本的计时与暂停

[OrbitMergeLifetimeScope](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 在容器组装完成时绑定 ApplicationLifecycleBridge、IEventBus、IShutdownCoordinator 与 ITimer。一个计时服务只应由一个桥接组件推进，每帧分别传入缩放时间和未缩放时间。回调中新建的定时器从下次 Tick 开始扣时，复用尚未遍历到的槽位也遵循该规则。

[BeaconSession](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/Gameplay/BeaconSession.cs) 每次只持有一个 TimerHandle。暂停保留剩余时间，继续时 Resume，重开或离开时 Cancel。OrbitMergeUseCase 订阅 AppPauseEvent，进入后台时冻结玩法，回前台后由玩家决定何时继续，释放时取消订阅。切换玩法时不要调用共享时钟的 CancelAll。

## 可取消的连招与队列生命周期

参考 [ForgeTurn](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/Gameplay/ForgeTurn.cs)。每局持有独立 CommandQueue，设置 ContinueOnFault 为 false，依次加入 AsyncCompositeCommand 和有条件的反击。CanExecute 返回 false 时跳过命令，抛异常时按队列故障策略处理。取消当前命令后，调用方在 finally 清空尚未执行的反击。

CommandQueue、CommandHistory 和 CommandBuffer 的 `Observed` 只通知结果。监听器抛错不会改变命令结果、覆盖原始异常或阻止其他监听器。历史记录的 `Changed` 同样隔离。订阅变化时更新回调列表，派发中的退订在下次通知生效。批量清理过期输入时整批共享清理前的监听列表。业务失败应从命令本身返回或抛出，监听器自行记录诊断错误。

每个 IAsyncUndoableCommand 在执行前保存快照。失败步骤须自行保证失败时无残留修改。组合命令在每一步成功后记录完成数，再检查取消令牌，因此最后一步执行期间收到的取消也会触发逆序撤销。该机制只恢复步骤明确管理的状态，不能撤销已经发出的网络请求或商业发放。

退出或重开先解除当前回合引用，再释放旧队列。异步返回时检查回合身份和外部取消令牌，避免旧回合向新界面提交结果。

### 有效期不同的输入

[CommandBuffer](../../Packages/com.hcgf.framework/Runtime/Commands/CommandBuffer.cs) 用单调时间判断过期。有效期可以不同，入队和取出前按原顺序压紧全部有效输入，避免过期项占满队列而挤掉仍有效的队首。到达截止时间即失效。显式清空不触发命令，观察者收到过期通知时队列已整理。切场景、换角色或更改操作配置时由持有者清空旧输入。参见[样本三步操作](../../Samples/Verification/OrbitMergeFlagship/README.md#debug-lab-平台覆盖与输入缓冲)。

## 附加场景的取消与回收

[LocalSceneService](../../Packages/com.hcgf.framework/Runtime/Assets/LocalSceneService.cs) 对加载和卸载串行处理。使用 Build Settings 中的完整路径，卸载传入与加载相同的字符串。加载前取消不启动 Unity 操作。已经开始的附加加载收到取消时，等待 Unity 加载结束，再卸载附加场景，最后返回取消。等待期间仍拒绝并发切换。进度回调抛错同样需要清理附加场景。取消不能阻止场景组件短暂进入 Awake 或 OnEnable，业务发奖等操作应在调用方确认加载成功、会话仍有效后执行。

单场景替换及卸载一旦开始无法撤回，完成后以 Unity 实际状态为准。[Slide 数字滑块](../../Samples/Verification/OrbitMergeFlagship/README.md#slide-数字滑块与单场景替换) 展示本地和 YooAsset 两种 Single 加载。旧 HUD 销毁时请求令牌可能已经取消，新场景应独立建立输入系统和界面，避免沿用已销毁的组合根。调用方应在释放场景服务前显式卸载自己持有的附加场景。示例见 [TrailStage](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/TrailStage.cs) 和 [Trail 回归](../../Samples/Verification/OrbitMergeFlagship/Validation.md)。

## 玩家队列与事件订阅

[Rail Yard](../../Samples/Verification/OrbitMergeFlagship/README.md#rail-yard-装货调度) 使用跨局保留的独立 StructEventBus 和每次登录新建的 SerialAsyncQueue。在主线程先用 PlayerScope.Track 登记队列，再登记订阅。切号触发逆序释放，先取消订阅，再清空待执行步骤并请求取消当前步骤。任务必须响应 CancellationToken，恢复后仍需校验会话快照。未响应取消的任务可能继续执行，释放队列不保证外部副作用已结束。

[SerialAsyncQueue](../../Packages/com.hcgf.framework/Runtime/Lifecycle/SerialAsyncQueue.cs) 的 PendingCount 不含执行中步骤。取消或释放后旧步骤迟到的错误不再通知新观察器。StepFailed 观察器彼此隔离。[StructEventBus](../../Packages/com.hcgf.framework/Runtime/Events/StructEventBus.cs) 按订阅实例移除监听器，同一委托多次注册可独立释放。发布开始后新注册的监听器不接收本次事件，已经释放的监听器也会跳过。ErrorHandler 抛错不会中断后续投递。

### 回调中断与重试

- 授权恢复按依赖顺序执行。开始前取消或步骤抛出 OperationCanceledException 时，未完成项及其依赖标记继续保留，下一次 ResumeConsentGatedStepsAsync 从该项重试。已成功或已按策略降级的步骤不重跑。步骤应响应令牌，外部副作用须可幂等重试。商业阶段的步骤全部结束后才可就绪。
- SessionChanged 中释放 PlayerSessionService 会立即停止剩余通知，正在执行的登录或退出抛出 ObjectDisposedException。见[交错时序测试](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/InterleavingTests.cs)。
- 开发构建中首次解析 ISimulationFaultSource 或 RuntimeSimulationFaultSource 时挂接 Studio 故障桥。只构建容器不会挂接。最后解析的容器持有当前委托，其销毁后清空委托，不恢复更早的实例。参考 [Debug_LiveBridgeBelongsToLastResolvedContainer](../../Packages/com.hcgf.framework/Tests/Editor/UnityEngineEditModeTests.cs)。

首次后台启动时，前置步骤自行取消也会阻止后续依赖执行。再次调用 RunBackgroundAndCommercialStagesAsync 补齐未完成步骤。只有因授权跳过的步骤才通过 ResumeConsentGatedStepsAsync 恢复。
