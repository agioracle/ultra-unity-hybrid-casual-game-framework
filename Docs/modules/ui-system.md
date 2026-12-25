# UI 与 Passive MVP 契约（`Modules/UI` · `HCGF.UI`）

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：基于 Passive MVP 的窗口管理（`UIService` / `WindowPresenterBase<TView, TArgs>` / `ReactivePresenterBase`）、层级与全屏剔除（`UIRoot` / `UILayer` / `IFullscreenCullable`）、返回键路由（`UIBackButtonHandler`）、防连点遮罩（`InputBlocker`）、安全区适配（`SafeAreaFitter`）、红点树（`RedDotService` / `RedDotBadgeView`）、弹窗优先级队列（`PopupQueueService`）、过渡动效接口（`IViewTransition` / `FadeScaleTransition` / 可选 `PrimeTweenViewTransition`）。
- **不管什么**：View 层**绝对不含任何业务逻辑、存档写入或 SDK 调用**；商业逻辑必须驻留在 UseCase / `Game.Core` 中。
- **模块 ID**：`hcgf.ui`（`Packages/com.hcgf.framework/Modules/UI/HCGF.UI.asmdef`，`autoReferenced: false`）。

## 2. 窗口生命周期与防重入/防泄漏时序（Mermaid）

```mermaid
sequenceDiagram
    participant Caller as UseCase / Nav
    participant UI as UIService
    participant Pres as ReactivePresenterBase (WindowScope)
    participant View as IWindowView (MonoBehaviour)
    Caller->>UI: OpenAsync<TPresenter, TArgs>(args, ct)
    Note over UI: 若已在 _openingTypes 中防重入；取消旧打开CTS；从缓存或Factory获取实例
    UI->>Pres: OpenInternalAsync(args, openCt)
    Pres->>View: SetVisible(true)
    Pres->>Pres: OnOpenAsync(args, Scope.OpenToken)
    Note over Pres: R3 Subscribe 与 View 事件绑定全部注册进 BindDisposable(bag)
    alt Fullscreen == true
        UI-->>UI: 自动对下层已开窗口调用 SetFullscreenCulled(true) 降低 Overdraw
    end
    Caller->>UI: Close<TPresenter>() 或 HandleBackPressed()
    UI->>Pres: BeginClose() -> OnBeforeClose()
    UI->>Pres: CloseInternal() -> Scope.CloseAndReset()
    Note over Pres: 自动取消 WindowScope Token 并 Dispose 全部 R3/事件订阅（0 泄漏）
    Pres->>View: SetVisible(false)（若 CacheOnClose==false 则 DestroyView()）
```

## 3. 黄金样板指针与核心契约

- **活代码样板**（新增界面直接照抄此三件套）：
  1. Presenter：`Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs`
  2. Passive View：`Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs`
  3. 组合根绑定：`Samples/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs`（`_ui.BindUnityHost(_uiRoot)` + `_ui.RegisterFactory(...)` + `HcgfGeneratedBootstrap.GetRegisteredWindows()`）
- **窗口元数据声明（唯一真相源）**：
  在 Presenter 类上标注 `[HcgfWindow(Layer = ..., Cache = ..., Fullscreen = ..., CloseOnBack = ..., Address = "...")]`，由 Roslyn Stage B 静态汇入 `HcgfGeneratedBootstrap.GetRegisteredWindows()`，并由 `ProjectDoctorEngine` 第 9 维（`UIRegistration`）校验。
- **R3 严格限域（`HCGF014`）与自动条件助手**：
  - 仅允许在 `Game.Features` / `HCGF.UI` 表现层使用 `ReadOnlyReactiveProperty<T>` 投射不可变状态快照（如 `readonly struct OrbitMergeHudState`），严禁在 `Game.Core` 或纯核程序集引入 R3。
  - 当项目安装 `com.cysharp.r3 >= 1.0.0` 时，`HCGF.UI.asmdef` 通过 `versionDefines` 自动定义 `HCGF_HAS_R3`，`ReactivePresenterBase` 会激活 `OpenDisposables`、`Bind(ReadOnlyReactiveProperty<T>, Action<T>)`、`Bind(Observable<T>, Action<T>)` 与 `RedDotR3Extensions.ObserveCount(...)`（也可继续使用通用的 `BindDisposable(IDisposable)`）；安装 `com.kyrylokuzyk.primetween >= 1.0.0` 时自动定义 `HCGF_HAS_PRIMETWEEN`。
- **红点与弹窗队列**：
  - `IRedDotService` 支持路径层级聚合（如 `"home/daily"` 自动冒泡更新 `"home"`），通过 `RedDotBadgeView` 或 `Subscribe` 绑定。
  - `IPopupQueue` 按 `priority` + `canShow` 谓词串行弹框，支持战斗/新手引导期 `Pause()` 与结束后 `Resume()`。

## 4. 生命周期与性能契约

- **关闭即清理**：在 `OnOpenAsync` 中创建的所有 `IDisposable`（R3 订阅、事件退订、红点订阅、临时 `AssetLease<T>`）必须调用 `BindDisposable(...)`，由 `WindowScope.CloseAndReset()` 确定性释放。
- **稳态零 GC**：View 的 `Render(in TState state)` 接收 `readonly struct`（`in` 传参），且避免在 `Update()` 中轮询状态；动效优先复用 `FadeScaleTransition` 或条件编译 `HCGF_HAS_PRIMETWEEN` 下的 `PrimeTweenViewTransition`。
- **文本规范**：一律使用 `TMP_Text`（TextMeshPro）与 `LocalizedTextView`，严禁在 Features 使用 `OnGUI()`（`HCGF.BaselineGate` 直接阻断）。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在 `MonoBehaviour`（View）里直接调 `ISaveService`、`IAdService`、`IPurchaseService` 或写业务分支 → ✅ View 只做 `event Action` 转发和 `Render(in state)`。
- ❌ 在 `OnOpenAsync` 中订阅 R3 / 事件却不调用 `BindDisposable` → ✅ 多次开关缓存窗口必然导致重复回调与内存泄漏。
- ❌ 在 `Game.Core` 或核心战斗 Update 循环使用 R3 → ✅ 触发编译期 `HCGF014` Error。
- ❌ 手动 `Instantiate` UI Prefab 绕过 `UIService` 管理层级与返回键 → ✅ 统一通过 `IUIService.OpenAsync` 打开。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| 打开窗口报找不到 Factory 或 View 为 null | 未在 `Bootstrap` 注册 `_ui.RegisterFactory(...)` 或未绑定 View/Prefab 地址 | 参考 `OrbitMergeBootEntry` 注册 Factory 并确保 `[HcgfWindow(Address = ...)]` 与资产地址一致 |
| 窗口关闭后再打开，按钮点击触发两次 | `OnOpenAsync` 中绑定的 View 事件未在 `BindDisposable` 中解绑 | 将 `View.XxxClicked -= handler` 包装进 `BindDisposable` |
| 编译报 `HCGF014` | 在非 UI/Features 程序集引用了 `R3` | 将 R3 移出纯核程序集，仅保留在 UI Presenter/UseCase 投影层 |
| `BaselineGate` 报 `OnGUI() is forbidden` | 在 `Assets/Game/Features/` 中写了 `void OnGUI()` | 改用 uGUI + `TMP_Text` Passive MVP；调试指令统一注册到 `IDebugCommandRegistry` |
