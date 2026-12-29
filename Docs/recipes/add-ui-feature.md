# 配方：新增垂直切片 UI 功能（`add-ui-feature`）

[HUD](../../Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs)示范绑定场景视图。[Expedition](../../Samples/OrbitMergeFlagship/Assets/Game/Features/Expedition)示范独立功能切片。在[启动入口](../../Samples/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L666)用 `AttachView` 绑定视图，打开后核对重复打开、返回和关闭时的订阅释放。全屏剔除与可选转场见 [PlayMode 断言](../../Samples/OrbitMergeFlagship/Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L270)。

- **黄金样板（动工前先读）**：`Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/{OrbitMergeUseCase.cs,OrbitMergeHudPresenter.cs,OrbitMergeHudViewBehaviour.cs}`
- **可复用切片模板**：`Tools/Templates/Features/{BattlePass,CheckIn,LimitedEvent,Offer,Quest}/`

## 涉及文件清单

- 新增：`Assets/Game/Core/Rules/<Feature>Rules.cs`（若有纯玩法计算/跨切片契约）
- 新增：`Assets/Game/Features/<Feature>/`（垂直切片：UseCase + SaveModel + `I<Feature>View` + `<Feature>Presenter` + `<Feature>ViewBehaviour` + 专属 Prefab）
- 修改：`Assets/Game/Bootstrap/GameLifetimeScope.cs`（注册 UseCase / SaveModel / Presenter / UI Factory）
- 严禁修改：`Packages/com.hcgf.*`、`Assets/Game/Bootstrap/Generated/*.g.cs`

## 确定性步骤

1. **生成标准脚手架**（推荐用纯 C# CLI，不手工拼目录）：
   ```bash
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- create-feature <PascalFeatureName> --with-ui --project .
   ```
2. **拆分纯核与表现边界**：
   - 纯规则/状态计算写入 `Assets/Game/Core/`（严禁 `UnityEngine`、`DateTime.Now`、`System.Random`、`R3`）。
   - 跨功能共享 DTO 放 `Assets/Game/Core/Contracts/`，避免触发 `HCGF007`。
3. **编写 L1 UseCase 与不可变 State**：
   - UseCase 仅注入 `HCGF.Contracts.*` 接口（`ISaveService`、`ILocalClaimLedger`、`IRewardFulfillmentPort`、`IAdService`、`IRedDotService` 等）。
   - 使用 R3 时对外暴露 `ReadOnlyReactiveProperty<TState>`（`TState` 用 `readonly struct`）。
4. **编写 Passive MVP Presenter 与 View**：
   - 按绑定需求选择下列基类，在 Presenter 上标注 `[HcgfWindow(Layer = ..., Cache = ..., Fullscreen = ..., CloseOnBack = ..., Address = "ui/<address>")]`。
   - 仅转发按钮事件时可用普通 `WindowPresenterBase`。在 `OnOpenAsync` 绑定具名委托，在 `OnBeforeClose` 成对解绑。需要回收的句柄用 `Scope.Track`。
   - 采用 `ReactivePresenterBase` 时，通过 `BindDisposable` 登记订阅和退订句柄。R3 绑定也可使用 `Bind`。两种方式都要验证关闭后迟到事件无效、重新打开只响应一次。见[窗口清理约定](../modules/ui-system.md#4-生命周期与性能契约)。
   - View 继承 `MonoBehaviour, I<Feature>View`，仅做 `Button.onClick -> event Action` 转发和 `Render(in TState)`，文本用 `TMP_Text`，**零业务逻辑、零 `OnGUI()`**。
5. **在组合根接线**：
   - 在 `GameLifetimeScope.Configure` 通过 `registrar` 注册 `ISaveableModel`（如有）、UseCase 与 Presenter；启动入口通过 `_ui.RegisterFactory(...)` 与 `OpenAsync<TPresenter>` 打开。
6. **若有新增 `ISaveableModel`，刷新锁清单**：
   ```bash
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- lock --generate --project .
   ```

## 机器自检闭环（必须全绿）

```bash
./Tools/Scripts/verify_all.sh
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- doctor --project .
./Tools/Scripts/run_unity_tests.sh play
```

## 人类验收交接（Human-in-the-Loop）

- 在 Unity Editor 中检查/挂载 `<Feature>ViewBehaviour` Prefab 上的 `TMP_Text`、`Button` 与 `SafeAreaFitter` 序列化引用（或执行对应 Editor Builder 脚本生成后实机目视确认）。
- 在 Game View 中验证打开、关闭、再次打开按钮无重复回调，以及 Android 返回键响应正常。
