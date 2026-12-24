# HCGF Ultra 量化模块成本与全量验收报告（M0–M6 + 审计整改 Batch A/B/C 终局基线）

- **基线版本**: `1.0.0` (Unity `2022.3.62f3`, `.NET 9.0.201`, `Go 1.26.12`, `Roslyn 4.3.1`, 0 NuGet, 0 Python)
- **架构拓扑**: v2 8-UPM-Package 黄金拓扑（34 个 `.asmdef`（含可玩旗舰 Sample），全部可选模块与 8 个 Kit 严格 `autoReferenced: false`，0 Kit 间编译互依）

## 1. 实测性能与热路径预算（Measured Benchmarks）

| 指标 | 实测结果 | 目标预算 | 状态 | 验证套件 |
|---|---:|---:|:---:|---|
| 1,001 文件 Roslyn 4.3 Stage A 增量编译 | **~5.2–6.2 ms** | < 150 ms | PASS | `HCGF.Codegen.Tests` |
| 运行时稳态 1,000 帧（EventBus / Pool / FSM）GC 分配 | **0 bytes** | 0 B/frame | PASS | `HCGF.Runtime.Tests` |
| `HCGF.Kit.UtilityAI` 1,000 次稳态决策 GC 分配 | **0 bytes** | 0 B/tick | PASS | `HCGF.M6FitnessAndConsumers.Tests` |
| `HCGF.Kit.Rewind` 1,000 次录制/回溯 GC 分配 | **0 bytes** | 0 B/op | PASS | `HCGF.M6FitnessAndConsumers.Tests` |
| 四桶 `HotProgress` A/B CRC32 事务落盘耗时 | **P95=0.004 ms / P99=0.009 ms** | P95 < 5 ms / P99 < 15 ms | PASS | `HCGF.M6FitnessAndConsumers.Tests` |
| 全量 5 阶段离线门禁（`verify_all.sh`） | **~33 s** | < 60 s | PASS | `Tools/Scripts/verify_all.sh` |
| 隔离 Unity 2022.3 Batchmode EditMode + PlayMode | **EditMode 7/7 (0.05s) / PlayMode 3/3 (0.39s)** | 0 Errors | PASS | `Tools/Scripts/run_unity_tests.sh` |

## 2. 模块组合成本对比（Module Cost Report）

| 组合预设 | 激活模块 / 领域包 | 引用程序集数（含核心） | 可选包体/编译税 | 实测验证 |
|---|---|---:|---|---|
| **Minimal (纯离线)** | `hcgf.runtime.core` | 3 (`Kernel`, `Contracts`, `Runtime`) | **0**（零 UI/Audio/Commerce/Kit/Cloud 符号引用） | `L4_MinimalOfflineZeroTax` |
| **Casual (休闲基线)** | `+ Config, UI, Audio, Feedback` | 7 | 按需 opt-in，零商业/云端税 | `HCGF.M3Engine.Tests` |
| **IAA (广告变现)** | `+ com.hcgf.commerce (Ads)` | 8 | IAP/Cloud 可安全停用，零游戏规则代码改动 | `M4_ScenarioB_IaaToHybrid` |
| **Hybrid (混合变现)** | `+ IAP, Cloud, Economy, LiveOps, Analytics, BFF` | 14+ | `Game.Core` 与 `Game.Features` 依赖不变 | `M4_ScenarioB` + `FlagshipSample` |
| **Scenario D (第三方扩展)** | `+ com.acme.hcgf.battlepass` | +1 | 框架与工具 0 行代码修改，安全停用保留历史存档 | `M2_ScenarioD` |

## 3. 七层测试金字塔验收总览（L1–L7）

| 层级 | 覆盖内容 | 自动化用例数 | 状态 |
|---|---|---:|:---:|
| **L1 纯核与玩法规则** | `HCGF.Kernel.Tests` (11) + `UtilityAI`/`Rewind` 零 GC 实测 (2) | 13 | PASS |
| **L2 核心服务与商业契约** | `HCGF.Runtime.Tests` (18) + `HCGF.M3Engine.Tests` (17) + `HCGF.M4Commerce.Tests` (13) | 48 | PASS |
| **L3 行为契约与多端适配** | BucketStore 双实现契约、WebGL `HcgfSyncStorage.jslib` P/Invoke+`HcgfFree` 解析、Native/WeChat/Douyin 适配、1:N 扇出隔离 | 已含 L2/M5 | PASS |
| **L4 编译期架构/零税/工具引擎** | `HCGF.Codegen.Tests` (23，含 DevSim Release `HCGF003/006` 拦截) + `HCGF.Tooling.Tests` (6，含 `PlanSwitchProvider`) + `HCGF.M5StudioPlatform.Tests` (5) + `BaselineGate` + 10 维 Doctor | 34+ | PASS |
| **L5 Unity 真实引擎 EditMode + PlayMode** | `HCGF.Framework.EditorTests` (7，含 `GameObjectPool.PrewarmAsync`/`AssetReleaseOnDestroy`/Unity `AudioSource`) + `Game.Tests.PlayMode` (2) + `OrbitMergeFlagshipPlayTests` (1，可交互 uGUI 13 能力闭环) + 真实 `Boot.unity` 与 `OrbitMergeFlagship.unity` | 10 | PASS |
| **L6 故障恢复与 Go+Gin+SQLite BFF 集成** | 双槽损坏自愈、Indeterminate 锁定恢复、两阶段崩溃收敛、Ch 18 原版购买断网崩溃切号恢复剧本、`HttpBffClient` 协议闭环、Go Gin BFF CAS/409/双协议 IAP/退款 + **SQLite 跨重启持久化** (4 Go tests) | 4 Go + 6 .NET | PASS |
| **L7 真机/小游戏导出预检** | 4 端 `PlatformProfile`（Android/iOS/WeChat/Douyin）预算门禁 + `TargetPlatforms/` 隔离同步自动校验 | 4 Profile 门禁 | READY (见 §5) |

## 4. 审计整改闭环摘要（Batch A / B / C）

- **Batch A（核心闭环断链整改）**：
  - 真实 `ISimulationFaultSource` 注入贯通 `UnityHttpService`、`CommercialAdService`、`CommercialPurchaseService`、`CloudSyncService`、`TrustedClockService` 与 `DevSim*` Providers（Release 构建由 Roslyn 拦截禁止出包）。
  - 落地 `TrustedClockService`（服务端 UTC 锚定 + 单调时钟增量 + 回拨检测 + Dev 偏移）与 7 域 `LifecycleScopeRegistry`（关窗不取消商业交易）。
  - 落地 `HttpBffClient`（对接 `Server/hcgf-bff`）+ Go BFF `SQLiteStore`（`modernc.org/sqlite` 零 CGO 跨重启持久化）+ `POST /v1/save` 兼容路由。
  - 配置管线拆分纯 Schema POCO（`.g.cs` 0 硬编码数据行）与运行时数据 JSON（`Assets/Game/Configs/{Tables,Localization}/*.json`）；`ExperimentSaveModel` 跨重启持久化分组与首次曝光等级/时间戳；广告补齐新手保护、激励后冷却与 `IAttributionProvider` 收入扇出；新增 Ch 18 原版多步故障剧本自动断言。
- **Batch B（真实 Unity 引擎驱动与工作台升级）**：
  - `UIService` 接通 `HcgfGeneratedBootstrap.GetRegisteredWindows()` 自动注册、`IAssetService` + `UIRoot` 分层挂载、`InputBlocker` 锁定与全屏下层遮挡剔除。
  - `AudioService` 接通真实 Unity BGM `AudioSource` + 8 路延迟 SFX `AudioSource` 池与双标志暂停/静音同步。
  - `HCGF.Feedback` 补齐真实 uGUI `ToastOverlayView` 与对象池化贝塞尔 `FlyingRewardOverlayView`。
  - 补齐 `GameObjectPool.PrewarmAsync`（2.5ms 分帧预热）、`AssetReleaseOnDestroy` 与 `LocalAssetService` 持有者标签泄漏诊断。
  - 补齐 `HcgfSyncStorage.jslib` `HcgfFree` WASM 堆释放与 `JslibSyncStorageBridge` 真实 WebGL P/Invoke JSON 解析。
  - 升级 `HCGFStudioHubWindow`（通过零耦合 `HcgfLiveDiagnosticsBridge` 实装 PlayMode 实时故障开关、`OperationTracer` 检索与 `DualLedgerInventoryModel` 经济流水视图）、`ProjectDoctorEngine.Check6_AssetAddress`、`GameScaffoldingEngine.CreateFeature`（补齐 `ViewBehaviour` + `PlayTests`）与 `PlanSwitchProvider` 测试。
- **Batch C（真实场景与可玩旗舰样板）**：
  - 隔离 Unity Batchmode 生成并提交真实 `Assets/Game/Scenes/Boot.unity`（挂载 `GameLifetimeScope` 并写入 `EditorBuildSettings.asset`）与 `Assets/Samples/OrbitMergeFlagship/OrbitMergeFlagship.unity`。
  - 交付完整可交互 uGUI 旗舰样板 `OrbitMergeFlagshipRunner` + Unity PlayMode 自动化回归 `OrbitMergeFlagshipPlayTests`（实测 13 项产品能力 0 异常闭环）。

## 5. 诚实边界说明（需外部二进制 / 真机 / 真人执行的项）

以下 4 类验证依赖外部商业二进制、真机环境或人工操作，**未在本地离线仓库内伪造通过**：
1. **Excel / Luban 真实导表执行**：`ConfigPipelineEngine` 已完整实装单一源检测、`.NET 8/9` 运行时探针（拦截 `net10.0` 误配）与 `Luban.dll` 编排调用，但在项目接入 Excel 方案时需团队按文档放入与本机 `.NET` 匹配的 `Luban.dll` 二进制。
2. **外部商业 SDK 真包接入**：`com.hcgf.adapter.{native,wechat,douyin}` 已提供完整协议族与能力边界（含 `WeChatMidasPurchaseChannel` / `DouyinPurchaseChannel` / `JslibSyncStorageBridge`），接入正式 AppLovin MAX / Google Play Billing / Apple StoreKit 2 / 微信米大师 / 抖音小游戏 SDK 时需按项目渠道账号配置具体 SDK 包与签名。
3. **L7 真机/小游戏平台实测**：仓库已内置四端 `PlatformProfile` 与 `TargetPlatforms/` 隔离同步校验；真机冷启动时间、微信/抖音小游戏真实包体体积、真机内存峰值与帧耗时需在目标设备与小游戏开发者工具中实测采数。
4. **7 项新手任务真人计时验收**：自动化 CLI/Studio 流程均实测 `< 1s`；Ch 22.3 要求的"不了解源码的新人按文档完成 7 项任务并记录人工耗时"需由团队成员在真实 onboarding 环节计时记录。
