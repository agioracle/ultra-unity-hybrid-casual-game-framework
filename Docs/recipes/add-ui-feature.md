# 配方：新增垂直切片 UI 功能（`add-ui-feature` — HCGF v2）

- **黄金样板（动工前先读）**：[Samples/Starters/01_Prototype/Assets/Game/Features/TapForge/](../../Samples/Starters/01_Prototype/Assets/Game/Features/TapForge/)（Save + UseCase + 2 文件 UI，共 ~120 行，**0 手改 Bootstrap**）

## 涉及文件清单

- 新增：`Assets/Game/Features/<Feature>/`（`<Feature>Save.cs`（可选）+ `<Feature>UseCase.cs` + `<Feature>View.cs` + `<Feature>Presenter.cs`）
- 自动生成：`Assets/Game/Resources/ui/<feature>.prefab`（Studio 在脚本编译后自动挂组件并落盘）
- **无需修改**：`Assets/Game/Bootstrap/GameScope.cs`（Roslyn 自动装配 Save / Feature / Window 工厂）、`Packages/com.hcgf.*`、`*.g.cs`

## 2 步填空题流程

### 第 1 步：一键生成骨架
- **Unity Studio（推荐）**：打开 `HCGF → Studio → Open HCGF Studio`，填写 `Feature Name`，勾选 `[HcgfSave]` 与 `2-File UI + Auto Prefab`，点击 **Generate Feature Slice**。Unity Domain Reload 完成后会自动挂好 `<Feature>View` 组件、生成可用 Prefab 并同步 `hcgf-lock.json`。
- **或纯 C# CLI**：
  ```bash
  dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- create-feature <PascalFeatureName> --with-ui --with-save --project .
  ```

### 第 2 步：只填业务与表现
1. **存档（`<Feature>Save.cs`）**：在 `[HcgfSave("game.<name>", Version = 1)]` 的 `partial class` 中声明 `[SaveField(n)]` 属性，Roslyn 自动生成零 GC 二进制序列化与 DI 注册。
2. **业务（`<Feature>UseCase.cs`）**：标注 `[HcgfFeature]`，按需注入 `IGameSave` / `IWallet` / `IAds` / `IStore` / `IClock`：
   - 单表更新：`_save.Update<MySave>(s => ...)`
   - 跨存档 + 发奖/扣费原子提交：`_save.Commit(tx => { tx.Edit<MySave>()...; tx.Grant("coins", 50, "reason"); }, idempotencyKey: "...")`
3. **视图与表现（2 文件极简默认）**：
   - `<Feature>View.cs` 继承 `ViewBase`，仅暴露 `Button` / `TMP_Text` 与 `Render(...)`（零业务逻辑、零 `OnGUI()`）；
   - `<Feature>Presenter.cs` 标注 `[HcgfWindow(Layer = UILayer.Popup, Cache = true, CloseOnBack = true)]` 并继承 `WindowPresenter<FeatureView>`，在 `OnOpenAsync` 中使用 `BindClick` / `BindClickAsync` / `Bind`（关闭与重开自动退订，零泄漏）。
4. **打开窗口**：在任意 Presenter 中调用 `await _ui.OpenAsync<FeaturePresenter>(ct);` 即可。

## 机器自检闭环

```bash
./Tools/Scripts/verify_all.sh
./Tools/Scripts/run_unity_tests.sh play
```

## 人类验收交接（Human-in-the-Loop）

- 在 Unity Editor 中调整自动生成的 `Assets/Game/Resources/ui/<feature>.prefab` 视觉排版与布局。
- 在 Game View 中验证打开、关闭、再次打开按钮无重复回调，以及返回键响应正常。
