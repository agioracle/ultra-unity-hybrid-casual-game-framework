# HCGF Ultra 量化模块成本与全量验收报告（生产级终局基线）

- **基线版本**: `1.0.0` (Unity `2022.3.62f3`, `.NET 9.0.201`, `Go 1.26.12`, `Roslyn 4.3.1`, 0 NuGet, 0 Python)
- **架构拓扑**: v2 8-UPM-Package 黄金拓扑（全部可选模块与 **19 个 Kit（11 LiveOps + 8 Gameplay）** 严格 `autoReferenced: false` + `noEngineReferences: true`，0 Kit 间编译互依，零冗余 `.asmdef` 引用）

## 1. 实测性能与热路径预算（Measured Benchmarks）

| 指标 | 实测结果 | 目标预算 | 状态 | 验证套件 |
|---|---:|---:|:---:|---|
| 1,001 文件 Roslyn 4.3 Stage A 增量编译 | **~5.2 ms** | < 150 ms | PASS | `HCGF.Codegen.Tests` |
| 运行时稳态 1,000 帧（EventBus / Pool / FSM）GC 分配 | **0 bytes** | 0 B/frame | PASS | `HCGF.Runtime.Tests` |
| `HCGF.Kit.UtilityAI` 1,000 次稳态决策 GC 分配 | **0 bytes** | 0 B/tick | PASS | `HCGF.M6FitnessAndConsumers.Tests` |
| `HCGF.Kit.Rewind` 1,000 次录制/回溯 GC 分配 | **0 bytes** | 0 B/op | PASS | `HCGF.M6FitnessAndConsumers.Tests` |
| 6 个新增 Gameplay Kit（`Grid`/`Simulation`/`Timeline`/`SpatialQuery`/`SpawnSystem`/`Attributes`）× 1,000 热循环 GC | **0 bytes** | 0 B/tick | PASS | `HCGF.M6FitnessAndConsumers.Tests` |
| **真实磁盘 `FileBucketStore`（`fsync` + 原子 `File.Replace`）** `HotProgress` A/B CRC32 落盘 | **P95=5.19 ms / P99=5.77 ms** | 真机落盘安全区间 | PASS | `HCGF.M6FitnessAndConsumers.Tests` |
| 全量 5 阶段离线门禁（`verify_all.sh`） | **~39 s** | < 60 s | PASS | `Tools/Scripts/verify_all.sh` |
| 隔离 Unity 2022.3 Batchmode EditMode + PlayMode | **EditMode 7/7 (0.066s) / PlayMode 3/3 (0.250s)** | 0 Errors | PASS | `Tools/Scripts/run_unity_tests.sh` |

## 2. 模块组合成本对比（Module Cost Report）

| 组合预设 | 激活模块 / 领域包 | 引用程序集数（含核心） | 可选包体/编译税 | 实测验证 |
|---|---|---:|---|---|
| **Minimal (纯离线)** | `hcgf.runtime.core` | 3 (`Kernel`, `Contracts`, `Runtime`) | **0**（零 UI/Audio/Commerce/Kit/Cloud 符号引用） | `L4_MinimalOfflineZeroTax` |
| **Casual (休闲基线)** | `+ Config, UI, Audio, Feedback` | 7 | 按需 opt-in，零商业/云端税 | `HCGF.M3Engine.Tests` |
| **IAA (广告变现)** | `+ com.hcgf.commerce (Ads)` | 8 | IAP/Cloud 可安全停用，零游戏规则代码改动 | `M4_ScenarioB_IaaToHybrid` |
| **Hybrid (混合变现)** | `+ IAP, Cloud, Economy, 10 LiveOps Kits, Analytics, BFF` | 按需组合 | `Game.Core` 与 `Game.Features` 依赖不变 | `M4_ScenarioB` + `FlagshipSample` |
| **Scenario D (第三方扩展)** | `+ com.acme.hcgf.battlepass` | +1 | 框架与工具 0 行代码修改，安全停用保留历史存档 | `M2_ScenarioD` |

## 3. 七层测试金字塔验收总览（L1–L7）

| 层级 | 覆盖内容 | 自动化用例数 | 状态 |
|---|---|---:|:---:|
| **L1 纯核与玩法规则** | `HCGF.Kernel.Tests` (11) + 全部 8 个 Gameplay Kit 零 GC 实测 (3) + 5 大品类独立 Consumer（`Merge`/`Idle`/`Runner`/`Puzzle`/`Action`）(1) | 15 | PASS |
| **L2 核心服务与商业契约** | `HCGF.Runtime.Tests` (18) + `HCGF.M3Engine.Tests` (17) + `HCGF.M4Commerce.Tests` (13) + 全部 10 个 LiveOps Kit & 商业抗取消/防重发/权威模式/配置管线加固测试 (6) | 54 | PASS |
| **L3 行为契约与多端适配** | `FileBucketStore`/`InMemoryBucketStore` 双实现契约、`DelegateSyncStorageBridge` 宿主机异常隔离、Native（真 `Screen.safeArea`/`Application.targetFrameRate`）/WeChat（官方 `WeChatWASM.WX` 桥）/Douyin（官方 `TTSDK.TT` 桥）零 `.jslib` 适配、1:N 扇出隔离 | 已含 L2/M5 | PASS |
| **L4 编译期架构/零税/工具引擎** | `HCGF.Codegen.Tests` (23，含 DevSim Release `HCGF003/006` 拦截) + `HCGF.Tooling.Tests` (6) + `HCGF.M5StudioPlatform.Tests` (5) + ToolingCore 保留 profile/条件编译/升级回归 (1) + `BaselineGate` (0 违规, API breaking=0) + 10 维 Doctor (0 error / 0 warning) | 36+ | PASS |
| **L5 Unity 真实引擎 EditMode + PlayMode** | `HCGF.Framework.EditorTests` (7) + `Game.Tests.PlayMode` (`StarterPlayTests` + 生成的 `GeneratedModuleChecksTests`) + `OrbitMergeFlagshipPlayTests`（通过真 VContainer `OrbitMergeFlagshipLifetimeScope` + Passive MVP `UIService` + `ConfigService` + `Grid2D` 启动的 13 能力闭环）+ 真实 `Boot.unity` 与 `OrbitMergeFlagship.unity` | 10 | PASS |
| **L6 故障恢复与 Go+Gin+SQLite BFF 集成** | 双槽损坏自愈、`Indeterminate` 锁定恢复、两阶段崩溃收敛、关窗不取消商业交易、Ack 失败重试零重复验单/发放、Ch 18 多步故障剧本、`HttpBffClient` 协议闭环、Go Gin+SQLite BFF（含 `__`/`|` 双分隔符跨端拦截、24h 会话过期、恒定时间 Webhook 鉴权、服务端钱包入账与退款扣回、游客迁移墓碑化 + 订单转移） | 5 Go + 10 .NET | PASS |
| **L7 真机/小游戏导出预检** | 4 端完整 `PlatformProfile`（含 `supportedCapabilities`/`sdkRequirements`/`buildSettings`/`releaseValidators`）+ `TargetPlatforms/` 隔离同步与删文件清理 | 4 Profile 门禁 | READY (见 §5) |

## 4. 生产级全量加固闭环摘要（Phase 1–6）

- **Phase 1（核心契约、生命周期与引擎运行时）**：
  - 严格对齐 `Ready != Enabled` 语义（`ModuleCapabilityStatus.IsOperational` 仅在 `Enabled` 且运行时/产品策略门均开启时为真）；补齐 `BootStage.Stage2_CommercialReady` 与 `StagedBootPipeline` 真 DAG 波次并行（`UniTask.WhenAll`）+ `ResumeConsentGatedStepsAsync` 防重跑。
  - `HcgfLiveDiagnosticsBridge` 严格收口于 `#if UNITY_EDITOR || DEVELOPMENT_BUILD`（Release 构建零可变静态全局状态，由 `HCGF.BaselineGate` 自动扫描防回归）；`SimulationFaultSnapshot` 完整扩展至 Ch 18 全部 7 域并 100% 保留 M1 6 参构造兼容。
  - 统一 `WindowScope` / `PlayerScope` / `TransactionScope` 生命周期；`BoundedObjectPool` 回收空槽位防止 `_slots` 无限增长；`LocalAssetService` 消除多调用方取消串扰并实装 `PreloadGroupAsync`；`UIService` 跟踪并销毁非缓存实例化的 `GameObject` 消除孤儿泄漏；`AudioService` 实现双源 BGM 淡入淡出与静音期切歌解禁播修复；`Feedback` 补齐 `IAudioService` 联动及 `NumberRollController`/`ComboFeedbackTracker`/`FloatingTextService`/`TutorialMaskController`；`AnalyticsPipelineService` 实装强类型事件、批量 Sink、子串 PII 脱敏与离线持久化。
- **Phase 2（存档、经济、双协议商业闭环与 Go BFF 加固）**：
  - `FileBucketStore` 零拷贝 `ArrayPool<byte>` + `fs.Flush(true)` + 原子 `File.Replace`；`LocalClaimLedgerModel` 容量升至 4096 且对 `iap:/rv:/ad:/refund:` 永不淘汰；`SaveBucket.Prefs` 严格设备级隔离（`"__hcgf_device__"`）；接入实时存储故障注入与降级/回退守卫。
  - `DualLedgerInventoryModel` 修复满值消耗离线回复锚点重置、新增 `FreeOnly`/`PaidOnly`/`ClawbackPaid`/`UniqueItems` 完整去重与流水持久化、新增 `EconomyModelSimulator`。
  - `CommercialPurchaseService` 持久化完整 8 态订单状态机，经 `TransactionScope` 与 UI 关窗解耦；验证/发放先于 `AcknowledgeOrConsumeAsync` 落盘确保 Ack 重试绝不重复验单或双发；`CommercialAdService` 补齐 `AdPolicyStateModel` 持久化、`ICommercialAdService`、`RecoverPendingQuotes()`、`IBannerAdProvider`、RemoteConfig 策略覆盖与 `MonetizationOpportunityOrchestrator`。
  - `CloudSyncService` 真实区分 A/B/C/D 四种数据权威模式，并在游客迁移时同步迁移本地 `ISaveBucketStore` 分桶并墓碑化游客存档；Go BFF 修复 `__`/`|` 双分隔符跨端隔离、补齐价格/币种、24h Token 过期、恒定时间 Webhook 鉴权、服务端钱包退款扣回与订单迁移。
- **Phase 3（配置运行时加载器 + 全部 11 LiveOps & 8 Gameplay Kit）**：
  - `ConfigPipelineEngine` 补齐大小写无关 `Localization` 发现、非主键 `RefField` 索引校验、列类型校验，并生成零依赖运行时 `ConfigJsonReader.g.cs` + `ParseJson` + `ValidateReferences`，配合 `JsonConfigTableLoader<T>` 与 `LocalizationJsonLoader` 直连 `ConfigService`。
  - `FiveLayerRemoteConfigService` 补齐数值范围校验、版本回滚、实验资格谓词与 7 域仿真故障接入。
  - 深化全部既有 LiveOps Kit（含 `LimitedEvent` 持久化里程碑防新 `opId` 重放、`CheckIn` 补签、`Quest` 日/周重置、`BattlePass` 换季、`Offer` 资格与周期重置），并补齐 `Achievement`/`Season`/`Mail`/`Leaderboard`/`Energy` 及 `Grid`/`Simulation`/`Timeline`/`SpatialQuery`/`SpawnSystem`/`Attributes` 全部缺失 Kit。
- **最终收敛轮（做减法 + 18 项 P0 封口 + 诚实 RTM）**：
  - **减法去冗余**：删除重复的 Go `MemoryStore`（统一由 `SQLiteStore(":memory:")` 驱动单一真事务路径）、删除 4 个未接入的 `Feedback` 凑数类与破损 `EconomyModelSimulator`、将 7 处脆弱正则 JSON 抓取收口为唯一 RFC-8259 递归下降解析器 `ToolingJson`、合并两套重复旗舰样板为唯一纯 C# 核 `OrbitMergeFlagshipSession` + 5 参薄 uGUI Runner、清理 18 处无用 `.asmdef` 引用并拆分 `HCGF.Adapter.YooAsset.Bridge.asmdef` 彻底消除 YooAsset 编译缺引用风险。
  - **18 项 P0 封口**：Roslyn 改为逐入口直调静态方法实现真 IL2CPP 静态裁剪；修复 `DEVELOPMENT_BUILD` 掩码、`switch-provider` 优先级 `-10` 覆盖 `#if` 块、`Activator.CreateInstance<T>()` 守卫与 `Game.Features` VContainer 守卫；`StagedBootPipeline` 隐私门控改为 fail-closed；`StructEventBus`/`BoundedObjectPool`/`GameObjectPool`/`StateMachine` 全线抗重入与异常隔离；Go BFF 封死空 Webhook Secret fail-closed、跨账号收据重放返回 409、退款状态机防重复扣回与未支付误扣；`TwoPhaseCommercialReconciler` 快照防 >64 剪枝漏发；`AdService`/`PurchaseService` 补齐切号归属围栏、冷启冷却水合与毒丸订单隔离；全部 v2 LiveOps 补齐 v1→v2 `ISaveMigrator` 与防未来日补签；`FrameworkUpgradeEngine` 校验失败自动回滚；4 端 `PlatformProfile` 保护 `Packages/manifest.json`；Studio 窗口消除 `OnGUI` 磁盘扫描；CI 接入 `--api-dir` 公有 API 门禁与 `--release` 严苛 Doctor。

## 5. 诚实边界说明（需外部二进制 / 真机 / 真人执行的项）

以下 4 类验证依赖外部商业二进制、真机环境或人工操作，**未在本地离线仓库内伪造通过**：
1. **Excel / Luban 真实导表执行**：`ConfigPipelineEngine` 已完整实装单一源检测、`.NET 8/9` 运行时探针与 `Luban.dll` 编排调用，接入 Excel 方案时需团队放入与本机 `.NET` 匹配的 `Luban.dll` 二进制。
2. **外部商业 SDK 真包接入**：`com.hcgf.adapter.{native,wechat,douyin}` 已提供完整协议族、能力边界与官方 C# SDK 条件桥接（微信 `HCGF.Adapter.WeChat.Bridge` 直调 `WeChatWASM.WX.*`，抖音 `HCGF.Adapter.Douyin.Bridge` 直调 `TTSDK.TT.*`，零 `.jslib`），在目标工程安装官方 `com.qq.weixin.minigame` / `TTSDK >= 6.0.0` / AppLovin MAX / Google Play Billing / Apple StoreKit 2 并配置渠道账号与广告位 ID 即可直接编译生效。
3. **L7 真机/小游戏平台实测**：仓库已内置四端增强 `PlatformProfile` 与 `TargetPlatforms/` 隔离同步校验；真机冷启动时间、微信/抖音小游戏真实包体体积、真机内存峰值与帧耗时需在目标设备与小游戏开发者工具中实测采数。
4. **7 项新手任务真人计时验收**：自动化 CLI/Studio 流程实测均 `< 1s`；Ch 22.3 要求的"不了解源码的新人按文档完成 7 项任务并记录人工耗时"需由团队成员在真实 onboarding 环节计时记录。
