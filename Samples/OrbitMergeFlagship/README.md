# OrbitMergeFlagship — HCGF Ultra 权威黄金样板工程

> 本工程是 `ultra-unity-hybrid-casual-game-framework` 的**独立可运行旗舰样本与权威活代码样板（Canonical Reference Implementation）**。
> AI Agent 与开发者新增 UI 功能、存档模型、配置表或商业接入前，应优先阅读本工程源码，而非凭空猜测框架用法。

## 架构与核心切片索引

本工程作为独立 Unity 2022.3 LTS 项目通过 `Packages/manifest.json` 引用仓库内 `com.hcgf.*` 包，100% 遵循组合根与契约隔离铁律（0 手动 `new` 服务旁路、0 业务层商业具体类强转）：

| 层级 | 权威参考文件 | 演示核心能力 |
| :--- | :--- | :--- |
| **组合根 (`Game.Bootstrap`)** | `Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs` | `HcgfGeneratedBootstrap.InstallAll` + `StagedBootPipeline` + `IAdContextProvider` + `IProductCatalogSource` + JSON 配置表与外键校验注册 |
| **纯核玩法 (`Game.Core`)** | `Assets/Game/Core/OrbitMergeBoard.cs` | `noEngineReferences: true` 4x4 合成棋盘与撤回栈 |
| **生成配置 (`Game.Core`)** | `Assets/Game/Core/Configs/Generated/*.g.cs` | 纯 C# POCO 配置表（`ItemConfig` / `LevelConfig` / `ProductConfig` / `LocalizationKeys`），源文件位于 `Sources/ConfigSource/JSON/` |
| **契约级 UseCase (`Game.Features`)** | `Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs` | `OrbitMergeSaveModel`（`SaveBinaryIO`）、`ILocalClaimLedger` 单桶防重、`IRewardFulfillmentPort`、隐私同意、冻结报价激励广告、12 规则插屏、去广告内购、云存档 CAS、多语言切换与 GM 指令注册 |
| **Passive MVP + R3 (`Game.Features`)** | `Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs` | `[HcgfWindow]` 元数据、`ReactivePresenterBase`、`WindowScope` 内全量 `BindDisposable` 防泄漏 |
| **Passive View (`Game.Features`)** | `Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs` | 零业务逻辑 uGUI + `TMP_Text` 视图（纯事件转发 + `Render(in OrbitMergeHudState)`） |
| **场景生成 (`Game.Editor`)** | `Assets/Game/Editor/OrbitMergeSceneBuilder.cs` | 以脚本化方式构建 `Assets/Game/Scenes/OrbitMergeFlagship.unity`（避免手改复杂 `.unity` YAML） |
| **Unity PlayMode 测试** | `Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs` | 真实场景启动与端到端交互 PlayMode 验证 |

## 运行与验证方式

### 1. 命令行隔离运行 PlayMode 测试（推荐，不冲突 Editor 锁）
在仓库根目录执行：
```bash
./Tools/Scripts/run_unity_tests.sh sample
```

### 2. 在 Unity Editor 中直接运行
1. 使用 Unity 2022.3 LTS 打开 `Samples/OrbitMergeFlagship/` 工程目录。
2. 打开场景 `Assets/Game/Scenes/OrbitMergeFlagship.unity`（如需脚本重建，点击菜单 **HCGF -> Sample -> Build OrbitMergeFlagship Scene**）。
3. 点击 **Play**，在 Game View 中直接体验合成、撤回、隐私授权、激励广告、插屏决策、去广告内购、云同步与中英切换；配合 **HCGF -> Studio -> Open HCGF Studio**（Simulation & Diagnostics 面板）可实时注入故障并查看 `AdDecisionTrace`。
