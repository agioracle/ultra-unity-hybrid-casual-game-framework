# RFC-001：M0 建账门禁与 M1 底座实施方案（`ultra-unity-hybrid-casual-game-framework` · v2 八包拓扑）

- **状态**：已对齐 v2 目录结构定稿（Ready for Execution）
- **日期**：2026-12-24
- **关联文档**：[DIRECTORY_STRUCTURE.md](../DIRECTORY_STRUCTURE.md)、[ADR-001](../ADR/ADR-001-Contracts-Save-Codec-Abstraction.md)、[ADR-002](../ADR/ADR-002-Eight-Package-Topology-Roslyn-And-Pure-CSharp-Tooling.md)、[RTM_IDEAL_FRAMEWORK.md](../RTM_IDEAL_FRAMEWORK.md)、[GOVERNANCE.md](../GOVERNANCE.md)

---

## 1. M0 与 M1 的核心调整摘要（适配全新 v2 仓库）

相较此前针对旧 `ideal` 仓库设计的过渡方案，迁移到全新洁净仓库 `ultra-unity-hybrid-casual-game-framework` 并采用 **v2 八包黄金拓扑** 后，M0 与 M1 做了 4 项关键优化：

1. **零历史包袱、默认即严格门禁**：不再存在 7 项历史豁免（`M0-W01`~`M0-W07`），也不再需要“拆旧 `HCGF.Kit.LiveOps`”或“改旧 `MergeHybridDemoBehaviour`”的还债步骤；`HCGF.BaselineGate` 从第一天起以**零豁免严格模式**运行。
2. **8 包黄金拓扑一步到位**：核心框架包 `com.hcgf.framework` 仅包含 `Kernel`、`Contracts/{Core,Engine,Commerce}`、`Runtime`、轻量 `Modules/*` 与 `Tools`；商业化与重业务套件直接落独立领域包 `com.hcgf.commerce`、`com.hcgf.kits.liveops`、`com.hcgf.kits.gameplay`（M1 先落地核心底座，确保离线最小工程零商业包依赖）。
3. **Roslyn 4.3 增强版一次写对**：在 M1 初次落地 `HCGF.Codegen` 时即完整包含 `TryInstallModule(moduleId, ...)`、统一 Provider+Module 能力求解、Kahn 拓扑排序 + `HCGF013` 环检测、未激活 Manifest 零实例化、以及 `RegisteredModuleIds` 与 `RegisteredWindows` 静态元表。
4. **基线快照冻结时机精确化**：M0 搭建好 `HCGF.BaselineGate` 与全量校验链；待 M1 首个稳定底座（`Kernel` + `Contracts` + `Runtime` + `Assets/Game`）编译与 Unity PlayMode 全绿后，在 M1 收口时正式 `--freeze` 产出 `Docs/baselines/meta-guids-m1.json` 与 `api-surface-m1.json` 作为后续 M2–M6 的零破坏保护基线。

---

## 2. M0 任务清单（工程底座、依赖配置与零豁免门禁）

| 任务 ID | 工作内容与产物 | 验收标准 |
|---|---|---|
| `M0-T01` | 初始化 Git 仓库，校验 `.gitignore` 与当前 v2 目录洁净性，配置 `Packages/manifest.json` 的 OpenUPM `scopedRegistries` 引入底座必需包 `com.cysharp.unitask` (`2.5.10`) 与 `jp.hadashikick.vcontainer` (`1.17.0`)，并更新 `Packages/com.hcgf.framework/package.json` 依赖与 `testables` | Unity 2022.3.62f3 无包解析报错；`com.hcgf.framework` 零 `YooAsset`/`R3` 强依赖 |
| `M0-T02` | 落盘零豁免版 `Tools/DotNet/HCGF.BaselineGate`（**零 NuGet 依赖，100% 离线可编**）。采用两阶段渐进激活：<br>• **M0 结构态**：校验 v2 八包目录与 `package.json`、全部可选 `.asmdef` `autoReferenced: false`、`Game.Features` 白名单、Kit 0 互依、0 `OnGUI`/旁路/Stub、GUID 唯一性、RTM 62 条结构完整性<br>• **M1 完整态**（`M1-T08` 接入 `HCGF.Kernel` + `HCGF.Contracts.CompileVerify` 后自动激活）：追加公开 API 签名兼容校验与 `.meta` GUID 冻结漂移校验 | 编译 0 警告，运行输出 0 违例与 62 条 RTM 计分板 |
| `M0-T03` | 落盘 `Tools/Scripts/verify_all.sh`（自动编 Roslyn → Unity `netstandard2.1` `-warnaserror` → Pure `.NET` 测试 → `HCGF.BaselineGate` → 后续 Go BFF）、`Tools/Scripts/run_unity_tests.sh`（隔离副本 `/tmp/hcgf-unity-verify` 跑 Unity EditMode + PlayMode，绝不冲突打开的 Editor `UnityLockfile`）与 `.github/workflows/hcgf-ci.yml` | 脚本可执行权限齐全，M0 阶段门禁全绿 |

---

## 3. M1 任务清单（纯核、三域契约、Roslyn 增强、底座运行时、真实启动链与共享工具核）

### WP1.1 纯核与三域契约（`HCGF.Kernel` + `HCGF.Contracts`）

| 任务 ID | 具体内容与路径 | 验收标准 |
|---|---|---|
| `M1-T01` | 在 `Packages/com.hcgf.framework/Kernel/` 落地 `HCGF.Kernel.asmdef`（`noEngineReferences: true`, `references: []`）及纯核类型：`OperationStatus`、`ErrorCode`、`OperationResult`、`OperationResult<T>`、`PlayerId`、`OperationId`、`PlatformScope`、`SessionEpoch`、`IClock`、`TimeRange`、`OfflineRegenClock`、`SafeMath`、`DeterministicRng`、`BoundedRingBuffer`；并同步建立零 NuGet 离线桥接工程 `Tools/DotNet/HCGF.Kernel/HCGF.Kernel.csproj` | `netstandard2.1` `-warnaserror` 0 警告；`Tools/DotNet/Tests/HCGF.Kernel.Tests` 全部 L1 用例通过 |
| `M1-T02` | 在 `Packages/com.hcgf.framework/Contracts/` 落地 `HCGF.Contracts.asmdef`（`noEngineReferences: true`, 仅依赖 `HCGF.Kernel` + `UniTask`），同步建立纯 `.NET` 桥接工程 `Tools/DotNet/HCGF.Contracts.CompileVerify/`（含 `UniTaskCompileStub.cs`）。**严守零引擎类型红线**：引擎相关契约全部使用纯 C# 值类型（`SceneLoadMode`、`SafeAreaRect`、`Vec2`、`ColorRgba32`、`IObjectPool<T>`），绝不暴露 `UnityEngine.Rect/Vector2/Color/Sprite/GameObject/LoadSceneMode`（Unity 便捷扩展留在 `HCGF.Runtime` 或 `Modules/*`）。按 v2 三域组织：<br>• `Contracts/Core/`：`ModuleContracts`（含 `[HcgfProvidesCapability]`、`[HcgfModuleSave]`、`[HcgfModuleCategory]`）、`LifecycleContracts`（含 `IDependentBootStep : IBootStep`）、`TimeContracts`、`SaveContracts`（含 `SaveBinaryIO`）、`DebugContracts`（`IDebugCommandRegistry`、`ISimulationFaultSource`）<br>• `Contracts/Engine/`：`AssetContracts`（`IAssetService`/`AssetLease<T>`/`ISceneService`/`IPreloadService`/`IMemoryPressureService`）、`UIContracts`（`IUIService`/`IRedDotService`/`IPopupQueue`）、`AudioContracts`、`FeedbackContracts`（`IToastService`/`IFlyingRewardService`）、`ConfigContracts`、`NetworkContracts`、`PlatformContracts`<br>• `Contracts/Commerce/`：`EconomyContracts`（`RewardSpec`/`IRewardFulfillmentPort`）、`CommerceContracts`、`CloudContracts`、`AnalyticsContracts`（含 `IOperationTracer`） | 零 `UnityEngine`、零 `VContainer`、零序列化库依赖；`netstandard2.1` 与纯 `.NET` 桥接编译 0 警告；L1 契约纯度测试全绿 |

### WP1.2 Roslyn 4.3.1 增强版两段式装配与 13 条守卫（`HCGF001–HCGF013`）

| 任务 ID | 具体内容与路径 | 验收标准 |
|---|---|---|
| `M1-T03` | 在 `Tools/DotNet/HCGF.Codegen/` 落地完整 Roslyn 4.3.1 分析器与源生成器，编译产物落 `Packages/com.hcgf.framework/Tools/Analyzers/HCGF.Codegen.dll`，并**显式配置 `HCGF.Codegen.dll.meta`（`labels: [RoslynAnalyzer]` 且 `Any/Editor: enabled: 0`）**防止 Unity 误当运行时插件加载：<br>• `HcgfArchitectureAnalyzer`（`HCGF001–HCGF002`, `HCGF007–HCGF012`；明确将 `HCGF.Tooling.Core` / `*.Tooling.*` 识别为工具程序集，避免 `HCGF009` 误报）<br>• `HcgfAssemblyManifestGenerator`（Stage A：生成模块粒度 `TryInstallModule(moduleId, ...)` + `RegisterModules` + `TryInstallProvider` + `HcgfModuleDescriptor` 含 `ProvidesCapabilities` + `Windows` 静态元表）<br>• `HcgfBootstrapGenerator`（Stage B：统一 Provider+Module 能力求解、Kahn 模块拓扑排序 + `HCGF013` 环检测、Release 禁止模拟 `HCGF003`、歧义/无效选择 `HCGF004–HCGF006`、未激活 Manifest 零实例化、输出 `HcgfGeneratedBootstrap.InstallAll` + `RegisteredModuleIds` + `RegisteredWindows`） | `HCGF.Codegen.Tests` 全部 16+ 项用例通过（覆盖 `HCGF001–HCGF013`、模块粒度拓扑顺序、第三方 `internal` 模块静态构造）；1,001 文件增量基准 `< 150 ms`；Unity 导入零插件报错 |

### WP1.3 最小必装核心运行时底座（`HCGF.Runtime`）

| 任务 ID | 具体内容与路径 | 验收标准 |
|---|---|---|
| `M1-T04` | 在 `Packages/com.hcgf.framework/Runtime/` 落地 `HCGF.Runtime.asmdef`（依赖 `HCGF.Kernel`, `HCGF.Contracts`, `UniTask`, `VContainer`），并同步建立纯 `.NET` 桥接工程 `Tools/DotNet/HCGF.Runtime.PureVerify/`（所有 `UnityEngine`/`VContainer` 桥接代码严格使用 `#if UNITY_5_3_OR_NEWER` 隔离，确保核心服务纯 `.NET` 秒级可测）：<br>• `DI/VContainerRegistrar.cs`（完整支持 `RegisterSingleton`/`AsSelf`/`RegisterFactory`/`RegisterInstance`）<br>• `Bootstrap/StagedBootPipeline.cs`（三阶段门控 + `IDependentBootStep` 同阶段 Kahn 拓扑排序与环检测 + Consent 门控 + 后台故障隔离）<br>• `Lifecycle/`（`PlayerSessionService`、`WindowScope`、`MemoryPressureService`）<br>• `Events/StructEventBus.cs`、`Pooling/{BoundedObjectPool,GameObjectPool,PoolHandle}.cs`、`StateMachine/StateMachine.cs` | 稳态热路径 1,000 帧 0 B/frame GC；`StagedBootPipeline` 依赖拓扑与环检测、100 次 `WindowScope` 开关窗 0 泄漏测试全绿 |
| `M1-T05` | 在 `Packages/com.hcgf.framework/Runtime/Save/`、`Assets/`、`Diagnostics/`、`Providers/` 落地：<br>• 四桶分片 A/B 双槽 IEEE CRC32 事务存档引擎 `ShardedSaveService`（含 `ISaveMigrator` 链、未知键透传、Owner/Epoch 围栏、`Indeterminate` 锁与精确重放）、`LocalClaimLedgerModel`、`TwoPhaseCommercialReconciler`、`FileBucketStore`、`InMemoryBucketStore`<br>• `LocalAssetService`、`LocalSceneService`、`OperationTracer`（有界环形操作时间线）<br>• `CoreRuntimeModule`（用 `RegisterFactory<ISaveService>` 安全显式装配 `ShardedSaveService` 与 `StagedBootPipeline`，规避 VContainer 可选集合参数陷阱）与默认本地 `ProviderInstaller` | `HCGF.Runtime.Tests` 全部故障注入单测通过（双槽损坏自愈、跨桶两阶段崩溃恢复、切号围栏、未知键保留、版本迁移链、操作追踪） |

### WP1.4 干净游戏宿主真实启动链、单一源码工具核与 M1 门禁

| 任务 ID | 具体内容与路径 | 验收标准 |
|---|---|---|
| `M1-T06` | 建立 `Assets/Game/` 三程序集与真实启动闭环：<br>• `Assets/Game/Core/Game.Core.asmdef`（`noEngineReferences: true`，仅引用 `HCGF.Kernel`）+ 纯 C# 示例规则 `StarterSessionRules.cs`<br>• `Assets/Game/Features/Game.Features.asmdef`（严格白名单：`Game.Core`, `HCGF.Kernel`, `HCGF.Contracts`, `UniTask`）<br>• `Assets/Game/Bootstrap/Game.Bootstrap.asmdef` + `GameLifetimeScope.cs`（调用 `HcgfGeneratedBootstrap.InstallAll` + `RegisterEntryPoint<GameEntry>()` + 预留 `RegisterDynamicModules` 钩子）+ `GameEntry.cs`（驱动 `StagedBootPipeline` 完成首屏）+ `Generated/CompositionSelection.g.cs`<br>• 通过最小 Editor 菜单/Batchmode 场景构建器生成干净的 `Assets/Game/Scenes/Boot.unity`（绝不手写易碎场景 YAML），并更新 `EditorBuildSettings.asset` 指向 `Boot.unity` | `HCGF.BaselineGate` 0 违例；`Game.Features` 0 越权引用；`Boot.unity` 无 `OnGUI` / 手动 `new` 旁路 |
| `M1-T07` | 建立单一源码纯 C# 共享工具核：<br>• `Packages/com.hcgf.framework/Tools/ToolingCore/`（`HCGF.Tooling.Core.asmdef`，`noEngineReferences: true`, `Editor`）落地 8 类文件所有权判定、`ProjectSettings/HCGF/{game-profile,game-platforms,hcgf-lock}.json` 模型与 SHA-256 受管 `.g.cs` 校验、C# 源码 `[HcgfModule]`/`[HcgfProvider]` 扫描与 `CompositionSelectionEmitter`<br>• `Tools/DotNet/HCGF.Tooling.Core/HCGF.Tooling.Core.csproj`（`<Compile Include>` 链接同一份源码）+ `Tools/DotNet/HCGF.Cli/`（`hcgf lock --generate/--verify`、`hcgf ownership --check`、`hcgf sync-selection`）+ `HCGF.Tooling.Tests` | `HCGF.Tooling.Tests` 全绿；`hcgf lock --verify` 能精准检出手改 `.g.cs` 或锁不一致 |
| `M1-T08` | 落地测试文件所有权分离与 L4/L5 退出门禁：<br>• 分离 `Assets/Game/Tests/PlayMode/StarterPlayTests.cs`（游戏团队所有）与 `Assets/Game/Tests/PlayMode/Generated/ModuleChecks.g.cs`（受管生成）<br>• 在 `HCGF.Codegen.Tests` 新增 **Minimal 离线零选装 L4 裁剪测试**（仅引用 `Kernel + Contracts + Runtime`，断言生成代码 0 处引用可选模块并跑通启动与存档提交）<br>• 执行 `Tools/Scripts/run_unity_tests.sh` 在隔离副本跑通 Unity EditMode + PlayMode（真实验证 `Boot.unity` → `GameLifetimeScope` → `GameEntry` → `StagedBootPipeline` 首屏就绪与存档读写）<br>• 执行 `HCGF.BaselineGate --freeze` 冻结 `Docs/baselines/meta-guids-m1.json` 与 `api-surface-m1.json`，更新 `RTM_IDEAL_FRAMEWORK.md` 对应条目为 `Verified` | `./Tools/Scripts/verify_all.sh` + `run_unity_tests.sh` 全绿，0 警告、0 违例、0 豁免 |

---

## 4. M1 硬性退出门禁（Exit Gate）

以下 **6 条全部通过**，M1 才允许关闭并进入 M2：
1. `./Tools/Scripts/verify_all.sh` 全绿（Roslyn 4.3 编译、Unity `netstandard2.1` `-warnaserror`、全部 L1–L4 `.NET` 测试、`HCGF.BaselineGate` 零豁免通过）。
2. Minimal 离线消费者 L4 裁剪断言通过（未安装 `com.hcgf.commerce` / `kits.*` 且未引用 `Modules/*` 时，0 注册、0 引用、独立跑通启动与事务存档）。
3. `Tools/Scripts/run_unity_tests.sh` 在隔离副本实跑 Unity 2022.3 EditMode + PlayMode 全绿，验证 `Boot.unity` 真实启动链与 VContainer 注入无异常。
4. Roslyn 1,001 文件夹具增量编译 `< 150 ms`；稳态热路径 1,000 帧 GC = `0 bytes`。
5. `ProjectSettings/HCGF/{game-profile,game-platforms,hcgf-lock}.json` 生成并通过 `HCGF.Cli lock --verify`；`meta-guids-m1.json` 与 `api-surface-m1.json` 正式冻结。
6. `Docs/RTM_IDEAL_FRAMEWORK.md` 中 M0/M1 对应条目均具备自动化测试证据并更新为 `Verified`。
