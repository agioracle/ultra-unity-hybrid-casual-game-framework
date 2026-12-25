# 启动管线、会话与生命周期契约

> 覆盖组合根装配（宿主 `GameLifetimeScope` + `GameEntry` / 旗舰样本 `OrbitMergeLifetimeScope` + `OrbitMergeBootEntry`）、`StagedBootPipeline` 三阶段波次并行启动、隐私门控恢复、7 级托管作用域与切号围栏契约。
> 权威代码参考：`Packages/com.hcgf.framework/Runtime/Bootstrap/StagedBootPipeline.cs`、`Packages/com.hcgf.framework/Runtime/Lifecycle/LifecycleScopes.cs`、`Assets/Game/Bootstrap/GameLifetimeScope.cs`、`Samples/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs`。

## 1. 冷启动与隐私门控时序（Mermaid）

```mermaid
sequenceDiagram
    autonumber
    participant Boot as GameLifetimeScope (VContainer)
    participant Gen as HcgfGeneratedBootstrap
    participant Entry as GameEntry / OrbitMergeBootEntry
    participant Sess as IPlayerSession
    participant Save as ShardedSaveService
    participant Pipe as StagedBootPipeline
    participant Consent as LocalConsentService (Fail-Closed)
    participant UI as UIService

    Boot->>Gen: InstallAll(VContainerRegistrar, RuntimeModuleInstallContext)
    Note over Gen: 静态拓扑顺序安装全部已选模块与 Provider（零反射）
    Boot->>Entry: Start() -> BootAsync(ct)
    Entry->>Sess: SignIn(PlatformScope)
    Entry->>Save: LoadForCurrentSession()
    Note over Save: 加载 Prefs(设备域) + HotProgress/ColdArchive/CommercialLedger(账号域)
    Entry->>Pipe: RunStage0Async(onFirstInteractive, ct)
    Note over Pipe: Stage0_Blocking：DAG 波次并行，完成后标记 FirstInteractiveReached=true
    Entry->>UI: OpenAsync<MainPresenter>(ct)
    Entry->>Pipe: RunBackgroundAndCommercialStagesAsync(ct)
    alt Consent.AllowsThirdPartySdks == false
        Pipe-->>Consent: 跳过所有 RequiresPrivacyConsent=true 的 Step（记录入待恢复队列）
        Note over Pipe: 0 次三方广告/归因/埋点 SDK 初始化
    else 玩家完成授权（Personalized / NonPersonalized）
        Consent->>Save: 提交 SaveBucket.Prefs（ConsentPrefsModel）
        Entry->>Pipe: ResumeConsentGatedStepsAsync(ct)
        Pipe-->>Entry: 按拓扑顺序补跑被门控步骤 -> CommercialReadyReached=true
    end
```

## 2. 三阶段启动契约（`BootStage`）

| 阶段 | 语义 | 取消行为 | 失败策略 | 典型步骤 |
| :--- | :--- | :--- | :--- | :--- |
| `Stage0_Blocking` | 阻塞首屏可交互（TTFI） | 取消立即抛出 | 仅当 `AllowDegradedFailure == true` 时降级记录 | 配置加载、存档加载、核心表校验、主界面准备 |
| `Stage1_Background` | 首屏后后台预热 | 静默退出 | 受 `RequiresPrivacyConsent` 严格 Fail-Closed 门控 | 隐私门控后的三方 SDK 初始化、资源后台预载、远端配置拉取 |
| `Stage2_CommercialReady` | 商业就绪屏障 | 静默退出 | 若有前置或本阶段 Step 因 Consent 跳过，`CommercialReadyReached` 保持 `false` | 商品目录加载（`ProductCatalogBootStep`）、待补单/待履约恢复（`ReconcileAllPending`） |

- **依赖声明**：实现 `IDependentBootStep`（`StepId` + `DependsOn`），`StagedBootPipeline` 在构造期执行 Kahn 拓扑波次切分；存在未知依赖、重复 `StepId` 或环依赖时立即抛 `InvalidOperationException`。
- **进度事件**：每完成一个 Step 自动向 `IEventBus` 发布 `BootProgressEvent(stage, completed, total, progress, description)`。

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
   - 发布 `AppPauseEvent(isPaused)` 与 `AppQuitEvent`。
   - `AnalyticsPipelineService` 自动在暂停/退出时尝试 Flush 离线缓冲并落盘；`ShutdownCoordinator` 按注册顺序执行有序异步清理。
2. **内存压力（`MemoryPressureService`）**：
   - 订阅低内存信号（特别是微信/抖音小游戏 WASM 内存告警），触发 `IAssetService.UnloadUnusedAsync` 与对象池收缩（`BoundedObjectPool` / `PrefabPoolRegistry`）。
3. **切号隔离（`PlayerSessionService`）**：
   - 每次切换 `PlatformScope` 递增 `SessionEpoch`。
   - `ShardedSaveService` 提交前校验 `_session.IsCurrent(batch.Owner)`，不匹配立即回滚并返回 `ErrorCode.OwnerChanged`；`SaveBucket.Prefs` 绑定设备域 `__hcgf_device__`，切号不丢失音量/画质/隐私设置。
   - `PurchaseOrderProcessor` 在验单/发货/确认每一步前后校验 `MonetizationTransactionGuard.IsOwnerStillCurrent`，杜绝 A 账号支付错发给 B 账号。

## 5. 反模式（Anti-Patterns）

- ❌ **在 `MonoBehaviour.Start()` 里手写启动顺序或静态单例初始化** → ✅ 全部通过 `GameLifetimeScope` + `IBootStep` 声明阶段与 `DependsOn`。
- ❌ **把跨窗口的商业后处理或履约手动绑定到 `WindowScope` 上释放** → ✅ UI 动画/刷新绑定 `WindowScope`，商业交易由 `TransactionScope` + `MonetizationTransactionGuard` 保护完成。
- ❌ **无 `IConsentService` 时默认放行三方 SDK** → ✅ `StagedBootPipeline.ConsentGranted()` 严格 Fail-Closed：`_consent == null` 等价于未授权。
