# UI 与 Passive MVP 契约（`Modules/UI` · `HCGF.UI`）

从[样本工厂](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L666)对照两种挂接方式。HUD 复用场景中的视图，Expedition 在 Popup 层创建视图。两者都显式调用 `AttachView`。窗口元数据负责描述策略，不能替代视图绑定。见[新增 UI 切片](../recipes/add-ui-feature.md)。

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：基于 Passive MVP 的窗口管理（`UIService` / `WindowPresenterBase<TView, TArgs>` / `ReactivePresenterBase`）、层级与全屏剔除（`UIRoot` / `UILayer` / `IFullscreenCullable`）、返回键路由（`UIBackButtonHandler`）、防连点遮罩（`InputBlocker`）、安全区适配（`SafeAreaFitter`）、红点树（`RedDotService` / `RedDotBadgeView`）、弹窗优先级队列（`PopupQueueService`）、过渡动效接口（`IViewTransition` / `FadeScaleTransition` / 可选 `PrimeTweenViewTransition`）。
- **不管什么**：View 层**绝对不含任何业务逻辑、存档写入或 SDK 调用**；商业逻辑必须驻留在 UseCase / `Game.Core` 中。
- **模块 ID**：`hcgf.ui`（`Packages/com.hcgf.framework/Modules/UI/HCGF.UI.asmdef`，`autoReferenced: false`）。

## 2. 窗口生命周期与防重入/防泄漏时序（Mermaid）

- 如果窗口工厂已通过 `AttachView` 绑定场景或动态生成的视图，框架保留该视图并跳过预制体加载。未绑定视图时，框架才按窗口地址加载预制体。
- 使用 `await ui.CloseAsync<TPresenter>()` 等待退场完成。退场期间再次对同类型调用 `CloseAsync` 返回 `false`，调用 `OpenAsync` 会抛出 `InvalidOperationException`。等待关闭完成后可以安全重开缓存窗口。见[暂停退场动画的 PlayMode 回归](../../Tools/Verification/StarterPlayMode/WindowTransitionTests.cs)。
- [PrototypeUI](../../Samples/Starters/01_Prototype/Assets/Game/Bootstrap/PrototypeUI.cs) 演示运行时创建并绑定 `UIRoot`，提供 `ui/tapforge` 模板。自有场景需要在首次开窗前绑定宿主，并确保对应地址能加载带有匹配 View 的资源。
- 同一 Presenter 正在加载、执行 OnOpenAsync 或播放入场动效时，再次 OpenAsync 会抛出 InvalidOperationException。应先等待原请求结束。刷新已完成打开的窗口会沿用实例，WindowPresenterBase 先执行 OnBeforeClose、清理旧作用域、执行 OnClosed，再绑定新参数。
- Close<T> 或对已入栈且允许返回的窗口调用 HandleBackPressed 会取消对应的打开任务。调用方应等待任务退出后再重开。协作式异步操作应传入 windowCt。无法中断的加载返回后，服务会再次检查取消状态，清理未成功打开的对象并释放输入阻塞。
- 首次打开成功前，CacheOnClose 不保证保留实例。首次打开失败会销毁视图，已缓存窗口重开失败则关闭并保留缓存。UIService.Dispose 取消在途任务并释放活动视图和缓存。参考 [Cancel UI 实验](../../Samples/Verification/OrbitMergeFlagship/README.md#cancel-ui-取消打开中的弹窗)。

```mermaid
sequenceDiagram
    participant Caller as UseCase / Nav
    participant UI as UIService
    participant Pres as ReactivePresenterBase (WindowScope)
    participant View as IWindowView (MonoBehaviour)
    Caller->>UI: OpenAsync<TPresenter, TArgs>(args, ct)
    Note over UI: 同类型打开中拒绝重复请求。已完成打开的实例可以用新参数刷新
    UI->>Pres: OpenInternalAsync(args, openCt)
    Pres->>View: SetVisible(true)
    Pres->>Pres: OnOpenAsync(args, Scope.OpenToken)
    Note over Pres: 普通事件在关闭前解绑，响应式订阅跟随窗口作用域
    alt Fullscreen == true
        UI-->>UI: 自动对下层已开窗口调用 SetFullscreenCulled(true) 降低 Overdraw
    end
    Caller->>UI: Close<TPresenter>() 或 HandleBackPressed()
    UI->>Pres: BeginClose() -> OnBeforeClose()
    UI->>Pres: CloseInternal() -> Scope.CloseAndReset()
    Note over Pres: 取消本次打开的令牌，释放登记到 Scope 的句柄
    Pres->>View: SetVisible(false)（若 CacheOnClose==false 则 DestroyView()）
```

## 3. 黄金样板指针与核心契约

- **响应式 HUD 示例**：
  1. Presenter：`Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs`
  2. Passive View：`Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs`
  3. 组合根绑定：`Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs`（`_ui.BindUnityHost(_uiRoot)` + `_ui.RegisterFactory(...)` + `HcgfGeneratedBootstrap.GetRegisteredWindows()`）
- **窗口元数据声明（唯一真相源）**：
  在 Presenter 类上标注 `[HcgfWindow(Layer = ..., Cache = ..., Fullscreen = ..., CloseOnBack = ..., Address = "...")]`，由 Roslyn Stage B 静态汇入 `HcgfGeneratedBootstrap.GetRegisteredWindows()`，并由 `ProjectDoctorEngine` 第 9 维（`UIRegistration`）校验。
- **R3 严格限域（`HCGF014`）与自动条件助手**：
  - 仅允许在 `Game.Features` / `HCGF.UI` 表现层使用 `ReadOnlyReactiveProperty<T>` 投射不可变状态快照（如 `readonly struct OrbitMergeHudState`），严禁在 `Game.Core` 或纯核程序集引入 R3。
  - 当项目安装 `com.cysharp.r3 >= 1.0.0` 时，`HCGF.UI.asmdef` 通过 `versionDefines` 自动定义 `HCGF_HAS_R3`，`ReactivePresenterBase` 会激活 `OpenDisposables`、`Bind(ReadOnlyReactiveProperty<T>, Action<T>)`、`Bind(Observable<T>, Action<T>)` 与 `RedDotR3Extensions.ObserveCount(...)`（也可继续使用通用的 `BindDisposable(IDisposable)`）；安装 `com.kyrylokuzyk.primetween >= 1.0.0` 时自动定义 `HCGF_HAS_PRIMETWEEN`。
- **红点与弹窗队列**：
  - `IRedDotService` 支持路径层级聚合（如 `"home/daily"` 自动冒泡更新 `"home"`），通过 `RedDotBadgeView` 或 `Subscribe` 绑定。
  - `IPopupQueue` 按 `priority` + `canShow` 谓词串行弹框，支持战斗/新手引导期 `Pause()` 与结束后 `Resume()`。

## 4. 生命周期与性能契约

- **关闭即清理**。打开窗口时建立的绑定只属于本次打开。刷新已打开窗口也会结束旧绑定。关闭时仍可能缓存视图，不能等到 Destroy 才清理。
  - 普通 [WindowPresenterBase](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs) 在 OnOpenAsync 用具名委托订阅 View 事件，在 OnBeforeClose 用同一个委托解除。返回 IDisposable 的资源可交给 Scope.Track。参考[示例大厅](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/SampleMenu/SampleMenuPresenter.cs)。
  - [ReactivePresenterBase](../../Packages/com.hcgf.framework/Modules/UI/ReactivePresenterBase.cs) 可通过 BindDisposable 管理退订句柄、红点订阅和临时租约。启用 R3 后还可用 Bind 或 OpenDisposables。参考[旗舰 HUD](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs)。两种基类都由窗口作用域在关闭时清理已登记的资源。
- **稳态零 GC**：View 的 `Render(in TState state)` 接收 `readonly struct`（`in` 传参），且避免在 `Update()` 中轮询状态；动效优先复用 `FadeScaleTransition` 或条件编译 `HCGF_HAS_PRIMETWEEN` 下的 `PrimeTweenViewTransition`。
- **文本规范**：一律使用 `TMP_Text`（TextMeshPro）与 `LocalizedTextView`，严禁在 Features 使用 `OnGUI()`（`HCGF.BaselineGate` 直接阻断）。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在 `MonoBehaviour`（View）里直接调 `ISaveService`、`IAdService`、`IPurchaseService` 或写业务分支 → ✅ View 只做 `event Action` 转发和 `Render(in state)`。
- ❌ 缓存窗口重新打开时重复订阅，或用新建的匿名委托退订 → ✅ 使用同一委托成对解绑，或把退订句柄登记到本次窗口作用域。
- ❌ 在 `Game.Core` 或核心战斗 Update 循环使用 R3 → ✅ 触发编译期 `HCGF014` Error。
- ❌ 手动 `Instantiate` UI Prefab 绕过 `UIService` 管理层级与返回键 → ✅ 统一通过 `IUIService.OpenAsync` 打开。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| 打开窗口报找不到 Factory 或 View 为 null | 未在 `Bootstrap` 注册 `_ui.RegisterFactory(...)` 或未绑定 View/Prefab 地址 | 参考 `OrbitMergeBootEntry` 注册 Factory 并确保 `[HcgfWindow(Address = ...)]` 与资产地址一致 |
| 窗口关闭后再打开，按钮点击触发两次 | 旧窗口事件未解绑 | 检查 OnBeforeClose 的成对退订或窗口作用域中的清理句柄 |
| 编译报 `HCGF014` | 在非 UI/Features 程序集引用了 `R3` | 将 R3 移出纯核程序集，仅保留在 UI Presenter/UseCase 投影层 |
| `BaselineGate` 报 `OnGUI() is forbidden` | 在 `Assets/Game/Features/` 中写了 `void OnGUI()` | 改用 uGUI + `TMP_Text` Passive MVP；调试指令统一注册到 `IDebugCommandRegistry` |

### 完整显示参考画布

固定位置的竖屏 HUD 在横屏 Game View 按宽度缩放时，底部按钮可能落到屏幕外。注册 `UIRuntimeSettings { ExpandToFit = true }` 或勾选 UISettingsAsset 的 Expand To Fit 可保证整个参考画布在可视区域内。默认关闭，维持原有 MatchWidthOrHeight 策略。OrbitMergeFlagship 的 PlayMode 测试使用屏幕坐标、EventSystem 射线和首个命中对象派发点击。

### 弹窗批次与清空

参见 [GuideTour](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/GuideView.cs)。在独占调度时先 Pause，集中 Enqueue 后在 finally 中 Resume。优先级大的先显示，同级按入队顺序显示。展示委托需要一直等待窗口关闭，返回 OpenAsync 只意味着打开完成。每张卡片出队前重新检查 canShow，所以跳过一组提示无需清空其他业务的消息。

Clear 会丢弃待展示项，并请求取消执行中的委托。委托必须响应取消并释放窗口。清空后立即加入的新项使用新的取消令牌，等旧委托退出后才开始。回归用例见 HCGF.Engine.Tests 的 UI_PassiveMvp_WindowScope_RedDotTrie_And_PopupQueue。

## 可选转场与组件复验

从组合根解析 `IViewTransition`。需要动效的窗口挂 `CanvasGroup`，向 ShowAsync / HideAsync 传窗口取消令牌。直接调用 Close 会关闭窗口，需要退场动画时先等待 HideAsync。全屏覆盖时检查底层 Canvas 和射线开关，关闭覆盖层后应恢复。

`HCGF.UI` 通过程序集名引用 `PrimeTween.Runtime`，包版本定义控制适配器编译。无需在核心包清单加入 PrimeTween。仅有版本定义而缺少程序集引用会导致安装后出现 CS0246，离线桩编译无法发现该问题。

在两个隔离 Samples 副本中分别不安装、安装 `com.kyrylokuzyk.primetween@1.5.3`，用 PlayMode Test Runner 运行 [IntegrationCoverageTests](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs)。核对日志分别为 FadeScaleViewTransition、PrimeTweenViewTransition，暂停时仍可完成隐藏、取消和再次显示。另测外置 Profile、实际 View 挂接和错误类型拒绝、红点改绑、语言刷新及安全区回退。面板加载用内存替身，屏幕安全区取自 Editor。

缓存窗口重新打开时，旧作用域令牌的回调可同步调用 Close。此时当前刷新取消，旧视图隐藏并移出栈，下一次打开仍复用缓存视图。调用方应处理 OperationCanceledException。见 [UI_CancelDuringScopeReset](../../Tools/DotNet/Tests/HCGF.Engine.Tests/InterleavingTests.cs)。
