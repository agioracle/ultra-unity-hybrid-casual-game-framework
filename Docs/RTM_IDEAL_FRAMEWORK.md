# HCGF Ultra 理想框架需求追溯矩阵（RTM · 27 章 + 参考能力全量基准）

> **用途**：本文件是《最理想的 Unity 混合变现休闲游戏开发框架》27 章设计 + 参考仓库 14 大能力域在 `ultra-unity-hybrid-casual-game-framework` 中的**唯一需求追溯真相源**。
>
> **状态定义**（全新仓库严格按实测推进，禁止跳级标注）：
> - `Not Started`：尚未在 `ultra` 仓库落盘代码。
> - `In Progress`：正在开发中。
> - `Verified`：代码已落盘且通过对应最高验收层级（L1–L7）自动化测试或实测，无违规豁免。

## 0. 设计需求状态

REQ-18.1 的身份模式由开发宿主在登录边界显式读取。参考 [HostIdentityPolicy](../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/StorageAndSimulationTests.cs)。向 Studio 写入快照不会自动变更已登录角色或存档。测试分别验证游客、账号 A、账号 B 的作用域与清空后的正常登录，正式身份仍由宿主认证。

本表保留需求编号、里程碑和原门禁状态。BaselineGate 校验条目结构与计数。面向开发者的 137 项行为按[开发集成清单](../Samples/Verification/OrbitMergeFlagship/DevelopmentCoverage.md)独立计数。各平台实际验证版本见[验收报告](../Samples/Verification/OrbitMergeFlagship/Acceptance.md)。两套统计都不能代替渠道和真机验收。

| 统计维度 | 数量 | 说明 |
|---|---:|---|
| 总需求条目 | 62 | 完整覆盖 27 章理想设计 + 参考项目全部迁移能力（由 `HCGF.BaselineGate` 自动校核） |
| `Verified` | 59 | 按下表各行的测试层级和门禁记录（与 `HCGF.BaselineGate` 实测统计一致）。运营能力由经济模块与五个业务模板提供，Utility AI 位于 `HCGF.Algorithms`，回退缓冲区位于 `HCGF.Kernel` |
| `In Progress` | 3 | `REQ-18.1`（身份模式仅作为宿主登录扩展点、未提供持久化 Studio 剧本回放）、`REQ-20.1`（真机/小游戏多端冷启/包体/内存实测矩阵）与 `REQ-22.3`（7 项新手任务真人计时记录）—— 自动化门禁均已通过，待后续补齐或真机/真人实测采数，严禁虚标 `Verified` |
| `Not Started` | 0 | 渠道与真机条件见[生产发布待办](../Samples/Verification/OrbitMergeFlagship/ReleaseGates.md)，真人计时见 REQ-22.3 |

---

## 1. 全量追溯明细（62 条）

| Req ID | 文档章节 / 来源 | 核心设计要求 | 目标里程碑 | 状态 | v2 目标归属（包 / 模块 / 工具） | 验收层级 | 目标验收 ID |
|---|---|---|---|---|---|---|---|
| `REQ-01.1` | 1.2 场景 A | 新人仅实现棋盘/规则/UI/关卡即可获得完整存档、资源、音频、广告能力 | M3 | `Verified` | `Assets/Game` + `com.hcgf.framework` | L5 | `GATE-SCENARIO-A` |
| `REQ-01.2` | 1.2 场景 B | 纯 IAA 上线后增装免广告、钻石、账号与云存档，原有玩法代码改动 = 0 | M4 | `Verified` | `+ com.hcgf.monetization` + `com.hcgf.online` + `Modules/Economy` + `Server/hcgf-bff` | L5/L6 | `GATE-SCENARIO-B` |
| `REQ-01.3` | 1.2 场景 C | 合成切换至放置等不同品类，商业/经济/运营模块直接复用，框架零改动 | M6 | `Verified` | `HCGF.FitnessAndConsumers.Tests` (`ScenarioC_RealMergeAndIdleGenres`) | L4/L5 | `GATE-SCENARIO-C` |
| `REQ-01.4` | 1.2 场景 D | 第三方独立开发、测试、发布通行证 UPM 包，游戏零改框架与工具直接安装 | M2 | `Verified` | `Tools/Verification/ExternalFixtures/com.acme.hcgf.battlepass` | L2/L4 | `GATE-SCENARIO-D` |
| `REQ-02.1` | 2 整体架构 | 严格依赖拓扑：`Game.Core -> Kernel`、`Game.Features -> Core+Contracts(+UI)`、`Game.Bootstrap` 唯一组合根 | M1 | `Verified` | `Assets/Game/{Core,Features,Bootstrap}` + `HCGF.BaselineGate` | L1/L4 | `GATE-M1-ASMDEF` |
| `REQ-02.2` | 2 整体架构 | 真实 Unity 运行时经 `GameLifetimeScope` + Roslyn 装配 + `GameEntry` + `StagedBootPipeline` 驱动，0 旁路 | M1 | `Verified` | `Assets/Game/Bootstrap` + `Boot.unity` | L5 | `GATE-M1-BOOT` |
| `REQ-03.1` | 3.1 极简内核 | 纯内核（`OperationResult`/`ErrorCode`/`PlayerId`/`OperationId`/`IClock`/`TimeRange`/`Math`/`Random`/`Collections`）零引擎/零外部依赖 | M1 | `Verified` | `com.hcgf.framework/Kernel` | L1 | `GATE-KERNEL-PURE` |
| `REQ-03.2` | 3.2 内核/运行时/可选分层 | 8 包黄金拓扑 + `Modules/*` 与领域包内所有 `.asmdef` `autoReferenced: false`，未选能力零编译与包体税 | M1 | `Verified` | `Packages/com.hcgf.*` + Minimal L4 测试 | L4 | `GATE-M1-MINIMAL-STRIP` |
| `REQ-04.1` | 4.1 独立模块交付单元 | 官方模块采用 8 包分层 + 独立 opt-in `.asmdef` + 独立 `[HcgfModule]`；外部模块独立 UPM 包交付 | M1/M2 | `Verified` | `Packages/com.hcgf.*` + `ExternalFixtures` | L4 | `GATE-M2-MODULE-PKG` |
| `REQ-04.2` | 4.2 纯 C# 编译期模块声明（替代 JSON） | C# 强类型 Attribute（`[HcgfModule]`/`[HcgfProvider]`/`[HcgfRequiresCapability]`/`[HcgfProvidesCapability]`/`[HcgfModuleSave]`/`[HcgfModuleCategory]`）+ Roslyn 源生成为唯一真相 | M1/M2 | `Verified` | `Contracts/` + `Tools/DotNet/HCGF.Codegen` | L2/L4 | `GATE-M2-ROSLYN-META` |
| `REQ-04.3` | 4.3 能力依赖与多提供者 | 能力级依赖求解（统一 Provider + Module）；Single 1:1 切换与 Multiple 1:N 故障隔离扇出 + 行为契约测试 | M1/M2 | `Verified` | `HCGF.Codegen` + 契约测试套 | L3/L4 | `GATE-M2-CAPABILITY` |
| `REQ-04.4` | 4.4 五种常规状态与停用状态 | 区分 `Available / Installed / Registered / Ready / Enabled` + `Deactivated` 安全停用；业务按操作查询就绪态 | M2 | `Verified` | `HcgfGeneratedBootstrap.RegisteredModuleIds` + `IModuleReadinessRegistry` | L2/L4 | `GATE-M2-STATES` |
| `REQ-04.5` | 4.5 构建期静态装配与通用工具引擎 | 模块粒度 `TryInstallModule` + Kahn 拓扑排序 + `HCGF013` 环检测 + 零特判通用安装计划器 | M1/M2 | `Verified` | `HCGF.Codegen` + `ToolingCore/Modules` | L4 | `GATE-M2-PLANNER` |
| `REQ-05.1` | 5.1 清晰游戏目录 | 规范 v2 `Assets/Game` + `Assets/Art` + `Assets/Settings` 与 3 个默认业务程序集 | M1/M3 | `Verified` | `Assets/` + `Create Game` 模板 | L4 | `GATE-M3-PROJECT-LAYOUT` |
| `REQ-05.2` | 5.2 按功能垂直组织 | `Assets/Game/Features/<Feature>/` 自含脚本与专属 Prefab；复杂度随功能增长 | M3 | `Verified` | `Assets/Game/Features/` + `Create Feature` | L5 | `GATE-M3-VERTICAL-SLICE` |
| `REQ-05.3` | 5.3 程序集表达真实依赖 | 接入广告/支付/云存档后，`Game.Core` 仅引用 `HCGF.Kernel`，`Game.Features` 依赖不变 | M1/M4 | `Verified` | `HCGF.BaselineGate` + 场景 B 回归 | L1/L4 | `GATE-M1-ASMDEF` |
| `REQ-06.1` | 6.1 可独立选择玩法工具库 | `com.hcgf.algorithms` 提供可选的纯 C# Utility AI 算法 | M6 | `Verified` | `Packages/com.hcgf.algorithms` | L1/L4 | `GATE-M6-GAMEPLAY-KITS` |
| `REQ-06.2` | 6.2 纯 C# 核心玩法 | 核心玩法不依赖 Unity/UI/存档/广告/支付/DI，不强迫普通规则类套接口 | M1 | `Verified` | `Assets/Game/Core/Rules` | L1 | `GATE-GAMECORE-PURE` |
| `REQ-06.3` | 6.3 高频热路径零 GC 与小游戏兼容 | 支持连续数组/结构体/预分配缓冲/零分配热路径，不强制走事件总线/Command/R3，兼容 WebGL 单线程 | M1/M6 | `Verified` | `HCGF.FitnessAndConsumers.Tests` + 0 B/frame 实测 | L1/L7 | `GATE-HOTPATH-0GC` |
| `REQ-07.1` | 7 分层 API（L1/L2/L3） | L1 极简业务用例、L2 事务与策略编排、L3 底层能力契约与契约测试；禁止全局 ServiceLocator | M3 | `Verified` | `Contracts` + `Game.Features` 用例门面 | L2/L5 | `GATE-M3-LAYERED-API` |
| `REQ-08.1` | 8 显式生命周期作用域 | 覆盖 Application/Player/GameSession/Run/Scene/Window/Transaction 七类所有权；关窗不取消商业交易；切号不串档 | M1/M4 | `Verified` | `Runtime/Lifecycle` + `WindowScope` + 100 次开关窗 PlayMode 测试 | L2/L5 | `GATE-M4-LIFECYCLE` |
| `REQ-08.2` | 8 依赖门控启动流程 | `StagedBootPipeline` 支持三阶段门控 + `IDependentBootStep` 同阶段依赖拓扑与环检测；隐私门控优先，非关键在线服务后台降级 | M1 | `Verified` | `Contracts/` + `Runtime/Bootstrap` | L2/L5 | `GATE-M1-BOOT` |
| `REQ-09.1` | 9.1 六类数据归属与四桶分片存储 | `Prefs`/`HotProgress`/`ColdArchive`/`CommercialLedger` 四桶 A/B 双槽 + IEEE CRC32，避免单体 JSON 全量覆盖 | M1 | `Verified` | `Runtime/Save` | L2 | `GATE-SAVE-SHARDED` |
| `REQ-09.2` | 9.2 四种数据模式（A/B/C/D） | 支持纯离线（A）、本地优先+云进度（B）、混合权威（C）、服务端权威（D）平滑切换 | M4 | `Verified` | `com.hcgf.online/Runtime/CloudSave` | L2/L6 | `GATE-M4-DATA-MODES` |
| `REQ-09.3` | 9.3 事务语义与跨桶两阶段收敛 | 单桶原子提交（读己写、异常回滚、Committed/NotCommitted/Indeterminate 三态）+ 跨桶两阶段幂等收敛 | M1 | `Verified` | `Runtime/Save/ShardedSaveService` + `MonetizationFulfillmentService` | L2/L6 | `GATE-SAVE-TX` |
| `REQ-09.4` | 9.4 模块级数据迁移与未知键保留 | 每个 `ISaveableModel` 独立 `SchemaVersion` 与 `ISaveMigrator` 链；未知 `SaveKey` 原样透传保留 | M1 | `Verified` | `Runtime/Save/ShardedSaveService` | L2 | `GATE-SAVE-MIGRATION` |
| `REQ-10.1` | 10.1 商业化七职责解耦 | 拆分 Opportunities / Eligibility / Policies / Decision / Providers / Fulfillment / Recovery（支持复活多选项等通用机会评估） | M4 | `Verified` | `com.hcgf.monetization/Runtime/Opportunities` | L2/L5 | `GATE-M4-MONETIZATION` |
| `REQ-10.2` | 10.2 广告分层、竞态防护与可解释决策 | Rewarded / Interstitial / Banner、频控（FrequencyCap）、冷却、免广告抑制、`ShowGuardedAsync` 音频中断复查、实时可读决策原因栈 | M4 | `Verified` | `com.hcgf.monetization/Runtime/Ads` | L2/L5 | `GATE-M4-ADS` |
| `REQ-10.3` | 10.3 商业奖励冻结承诺（FrozenQuote） | 派发广告前持久化报价（`OperationId/BaseReward/Multiplier/ExtraReward/PolicyVersion`），播完按原承诺履约；诚实标记无凭证丢失态 `Unconfirmed` | M4 | `Verified` | `com.hcgf.monetization/Runtime/Ads` | L2/L6 | `GATE-M4-FROZEN-QUOTE` |
| `REQ-10.4` | 10.4 独立 IAP 订单生命周期与标准 Go BFF | 双协议族（Apple/Google 拉取 A + 微信米大师/抖音预下单回调 B）、切号隔离、退款撤销、标准 Go + Gin BFF（SQLite 单机参考实现 + 可替换 `Repository` 接口 + 真实进程 HTTP Loopback 实测） | M4 | `Verified` | `com.hcgf.monetization/Runtime/Purchases` + `Server/hcgf-bff` | L2/L6 | `GATE-M4-IAP` |
| `REQ-11.1` | 11 IAA→Hybrid 四阶段演进 | 原型→IAA→免广告 IAP→付费货币与 LiveOps 四阶段无痛增装；保持 App/微信/抖音平台内账号隔离与游客迁移 | M4 | `Verified` | `com.hcgf.monetization` + `com.hcgf.online` + 场景 B 端到端测试 | L4/L5/L6 | `GATE-SCENARIO-B` |
| `REQ-12.1` | 12.1 完整双账本经济与背包恢复 | 多货币、普通/可堆叠/唯一实例/限时道具、原子组合扣费、动态容量上限与溢出、离线资源/体力恢复、双子账本（`free/paid`） | M4 | `Verified` | `Packages/com.hcgf.framework/Modules/Economy` | L1/L2 | `GATE-M4-ECONOMY` |
| `REQ-12.2` | 12.2 经济与运营模块解耦 | CheckIn/Quest/Offer/BattlePass 仅通过可选 `IRewardFulfillmentPort` 交互，0 Kit 编译互依，无金币游戏可独立使用 | M1/M2 | `Verified` | `Contracts/` + `Tools/Templates/Features` | L1/L4 | `GATE-M1-KIT-ISOLATION` |
| `REQ-12.3` | 12.3 经济流水与数值模拟诊断 | 每笔资产变动携带 `(Source, OperationId, PolicyVersion, Timestamp)`，提供编辑器经济流水查看与经济模型模拟 | M4/M5 | `Verified` | `Packages/com.hcgf.framework/Modules/Economy` + `Studio/Diagnostics` | L5 | `GATE-M5-ECON-DIAG` |
| `REQ-13.1` | 13.1 单一配置源与 Luban/JSON 导出管线 | 支持 `None / JSON / Excel(Luban)` 单一源（含多语言与 `c`/`s`/`c,s` 投影），纯 C# 编排调用 `Luban.dll`（零 Python/`openpyxl`）+ 跨表 `ref` 校验 + 纯 POCO（`noEngineReferences: true`）+ `--check` 漂移校验 + `IConfigService` 原子加载与 `ILocalization` 回退 | M3 | `Verified` | `Modules/Config` + `ToolingCore/ConfigPipeline` + `Tools/Templates/ConfigSource` | L2/L5 | `GATE-M3-CONFIG` |
| `REQ-13.2` | 13.2 五层远端配置、实验与快照 | Static / Remote / Experiment / SessionSnapshot / EmergencySwitch，拒收 `NaN`/`Infinity`/空白键，类型范围校验与回退 | M3 | `Verified` | `Modules/Config` | L2 | `GATE-M3-REMOTE-CFG` |
| `REQ-14.1` | 14.1 资源、场景、对象池、预下载与低内存 | 轻量本地 + 真实 `com.hcgf.adapter.yooasset` 双后端；`AssetLease<T>`、`IScenes`（串行/取消卸载/排空）、`IGameObjectPool`（2.5ms 分帧预热 + `GameObjectRental` 代次保护）、`IPreloadService`、`IMemoryPressureService` 与持有者泄漏追踪 | M1/M3 | `Verified` | `Runtime/Assets` + `Runtime/Pooling` + `com.hcgf.adapter.yooasset` | L3/L5 | `GATE-M3-ASSETS` |
| `REQ-14.2` | 14.2 uGUI 被动 MVP、红点、弹窗队列与脚手架 | `ViewBase`（Canvas 显隐防重建）、`Presenter<TView, TArgs>`、`UIRoot`/`SafeAreaFitter`、`InputBlocker`、`IRedDotService` 前缀树、`IPopupQueue`、`LocalizedTextView`、`FadeScaleTransition` + `Create Feature -> UI Window` | M3 | `Verified` | `Modules/UI` + `Studio/Creation` | L5 | `GATE-M3-UI` |
| `REQ-14.3` | 14.3 音频与触觉反馈设置服务 | 独立 `HCGF.Audio`（1 BGM + 8 延迟 SFX 池、BGM/SFX 开关与音量持久化、50ms 限流、`AppPause`/`AudioInterrupt` 双标志防误恢复、低内存清缓存）+ `HCGF.Platform` 统一 `IHaptics`/`IHapticsDriver`（开关与强弱档位持久化、50ms 节流）；移除低内聚 `Modules/Feedback`（Toast/飞奖励交由游戏层按美术定制） | M3 | `Verified` | `Modules/Audio` + `Modules/Platform` | L5 | `GATE-M3-AUDIO-HAPTICS` |
| `REQ-14.4` | 参考迁移 · WebGL 安全 HTTP 网络层 | `HCGF.Network`（`UnityWebRequest` + `UniTask`、同源 HTTPS 凭据保护、`redirectLimit=0`、首次 `await` 前凭据快照、GET 退避重试、非幂等 POST 禁重试、防 CR/LF 注入） | M3/M4 | `Verified` | `Modules/Network` | L2/L5 | `GATE-M3-NETWORK` |
| `REQ-14.5` | 参考迁移 · 平台服务与小游戏官方 SDK 适配桥 | `HCGF.Platform`（`IPlatform`/`IHaptics`/`IGameRecorderService`/`ISidebarService` + `DelegateSyncStorageBridge`/`MiniGameSyncBucketStore`）+ 微信 `WeChatWASM.WX` / 抖音 `TTSDK.TT` 官方 C# SDK 直连桥接（零 `.jslib`） | M3/M5 | `Verified` | `Modules/Platform` + `com.hcgf.adapter.{wechat,douyin}` | L3/L5 | `GATE-M5-MINIGAME-BRIDGE` |
| `REQ-14.6` | 参考迁移 · 纯 C# 玩法算法库（UtilityAI / Rewind） | `HCGF.Algorithms` 的 Utility AI 与 `HCGF.Kernel` 的 `RewindBuffer<TState>`，验证分配与边界行为 | M6 | `Verified` | `Packages/com.hcgf.algorithms` + `Packages/com.hcgf.framework/Kernel/RewindBuffer.cs` | L1 | `GATE-M6-REF-GAMEPLAY` |
| `REQ-14.7` | 参考迁移 · 游戏内 GM 调试浮窗与命令注册 | `HCGF.Debug`（`IDebugCommandRegistry` 业务零 `#if`、Release 退化为零开销空实现、`GMDebugOverlay` FPS/MB 浮标与低内存/安全重置/商业模拟），联动 Simulation Center | M5 | `Verified` | `Modules/Debug` | L5 | `GATE-M5-GM-DEBUG` |
| `REQ-15.1` | 15.1 可复用运营模块生态 | `Economy`/`CheckIn`/`Quest`/`Offer`/`BattlePass`/`LimitedEvent` 由一个可选经济模块和五个可复用业务模板组成，按需接入 | M4/M6 | `Verified` | `Packages/com.hcgf.framework/Modules/Economy` + `Tools/Templates/Features` | L2/L4 | `GATE-M6-LIVEOPS` |
| `REQ-15.2` | 15.2 统一 A/B 实验服务 | Assignment / Eligibility / Parameter / Exposure / Persistence / Diagnostics（稳定分组、曝光持久化、策略版本追溯） | M3/M4 | `Verified` | `Modules/Config` | L2 | `GATE-M4-EXPERIMENT` |
| `REQ-16.1` | 16.1 统一分析埋点管线 | 业务事件→Schema 校验→Consent 门控→敏感脱敏→离线缓冲批量提交→多 `IAnalyticsSink` 故障隔离扇出 | M4 | `Verified` | `Modules/Analytics` | L2/L3 | `GATE-M4-ANALYTICS` |
| `REQ-16.2` | 16.2 操作级诊断（Operation Trace） | 按 `OperationId` 串联全链路阶段（结算→选奖→落盘→派发→回调→履约→UI），容量有界、脱敏、可在工作台检索 | M1/M5 | `Verified` | `Runtime/Diagnostics` + `Studio/Diagnostics` | L2/L5 | `GATE-M5-DIAGNOSTICS` |
| `REQ-17.1` | 17.1 统一 HCGF 工作台 + 单一源码纯 C# CLI | Dashboard / Create Game / Manage Modules / Create Feature / Config / Resource / Platform / Simulation / Diagnostics / Project Doctor / Build / Upgrade；Editor 与 CLI 共享 `Tools/ToolingCore` | M1–M5 | `Verified` | `Tools/ToolingCore` + `Tools/Editor` + `Tools/DotNet/HCGF.Cli` | L4/L5 | `GATE-M5-STUDIO` |
| `REQ-17.2` | 17.2 Create Game 五步向导 | 基础信息→预设（Minimal/Casual/IAA/Hybrid/Custom）→模块与配置源→目标平台→预览清单（解释自动依赖、模拟警告、缺失生产 SDK） | M3 | `Verified` | `ToolingCore` + `Studio` | L4/L5 | `GATE-M3-CREATE-GAME` |
| `REQ-17.3` | 17.3 Manage Modules 全生命周期管理 | 跨领域包与包内 opt-in 模块安装、依赖/反向依赖图、替换提供者、升级、安全停用、数据影响检查、条件移除、预览令牌与备份恢复 | M2 | `Verified` | `ToolingCore` + `Studio` | L4/L5 | `GATE-M2-MANAGE-MODULES` |
| `REQ-17.4` | 17.4 全维度 Project Doctor | 10 项体检（Architecture/Module Deps/DI/Save Schema/Config Ref/Asset Address/Platform/Commercial Readiness/UI Registration/Memory Budget）+ 位置/原因/影响/一键修复 | M5 | `Verified` | `ToolingCore` + `Studio` | L4/L5 | `GATE-M5-DOCTOR` |
| `REQ-18.1` | 18 真生效 Simulation Center + 故障剧本自动断言 | 运行时读取 `ISimulationFaultSource` 控制网络/广告/支付/存储/时间/远端配置。身份仅为宿主扩展点，Studio 不自动切号。代码定义的多步剧本可执行断言，未提供 Studio 持久化回放 | M5 | `In Progress` | `Modules/Debug` + `Studio` | L5/L6 | `GATE-M5-SIMULATOR` |
| `REQ-19.1` | 19.1–19.2 多平台隔离同步与统一业务代码 | 主工程与 `TargetPlatforms/<Game>_{Android,iOS,WeChat,Douyin}` 隔离同步，保护平台 SDK/签名/渠道配置；业务 0 平台 `#if` | M5 | `Verified` | `ToolingCore` + `com.hcgf.adapter.*` | L4/L5 | `GATE-M5-PLATFORMS` |
| `REQ-19.2` | 19.3 Platform Profile 与发布校验门禁 | 四端独立 Profile（支持能力/SDK/线程模型/存储/资源限制/内存预算/构建设置/发布校验），开发期提前暴露小游戏约束 | M5 | `Verified` | `Assets/Settings/Platforms` + `ToolingCore` | L4/L5 | `GATE-M5-PLATFORM-PROFILE` |
| `REQ-20.1` | 20 性能原则与模块成本报告 | 空闲 0 GC、高频无分配、缓存有界淘汰；量化输出 `Module Cost Report`（启动/内存/包体/帧耗时/存档 P95-P99/编译/安装时间） | M5/M6 | `In Progress` | `HCGF.FitnessAndConsumers.Tests` + [开发包与真机边界](../Samples/Verification/OrbitMergeFlagship/ReleaseGates.md) + [性能复测](../Samples/Verification/OrbitMergeFlagship/Performance.md)（空闲计时器零分配，磁盘 P95 未达 5 ms，真机包体与内存待验） | L5/L7 | `GATE-M6-PERF-REPORT` |
| `REQ-21.1` | 21.1–21.2 文件所有权与工程锁定清单 | 8 类文件所有权（`.g.cs` 与 Starter/Game 代码分离）；生成并校验 `ProjectSettings/HCGF/{game-profile,game-platforms,hcgf-lock}.json` | M1 | `Verified` | `ToolingCore` + `ProjectSettings/HCGF` | L4 | `GATE-M1-OWNERSHIP` |
| `REQ-21.2` | 21.3 可预览可恢复跨版本升级体系 | 差异分析→迁移计划→业务冲突检测→独立副本执行→代码与数据迁移→验证→升级报告 | M5 | `Verified` | `ToolingCore` + `HCGF.Cli` | L4/L6 | `GATE-M5-UPGRADE` |
| `REQ-22.1` | 22.1 完整可玩旗舰商业 Sample | 1 个独立完整参考工程覆盖 多项产品能力（主界面/关卡/成长/经济/签到/任务/激励/插屏/内购/权益/云进度/配置多语言/商业恢复/调试工具） | M6 | `Verified` | `Samples/Verification/OrbitMergeFlagship` | L5/L6 | `GATE-M6-SAMPLE` |
| `REQ-22.2` | 22.2 多品类真实集成与第三方作者验证 | 真实运行时集成验证 `Merge + Idle` 双品类共享商业/经济/LiveOps + `com.acme.hcgf.battlepass` 第三方外部包零改框架接入 | M6 | `Verified` | `HCGF.FitnessAndConsumers.Tests` + `Tools/Verification/ExternalFixtures` | L4/L5 | `GATE-M6-CONSUMERS` |
| `REQ-22.3` | 22.3 七层测试金字塔与新手任务计时验收 | 补全 L1–L6 全层自动化测试（含隔离 Unity PlayMode 与 L7 四端 Profile 门禁）+ 7 项新手任务实测记录 | M0–M6 | `In Progress` | `Tools/DotNet/Tests` + `Tools/Scripts/run_unity_tests.sh`（L1–L6 自动化已证，待 7 项真人计时采数） | L1–L7 | `GATE-M6-TEST-PYRAMID` |
| `REQ-23.1` | 23 第三方技术边界 | Unity 2022.3 LTS / UniTask / VContainer / 可选 YooAsset / 限域 R3（`HCGF014` 守卫） / uGUI / TMP / 可选 PrimeTween / 平台门控 Jobs·Burst / Roslyn 4.3 / 纯 C# 工具核 + 内置 `.NET 8` Luban 4.12 + Go Gin | M0 | `Verified` | `Packages/manifest.json` + `ADR-002` + `HCGF.Codegen` | L1/L4 | `GATE-TECH-BASELINE` |
| `REQ-26.1` | 26 架构克制与 14 条反模式守卫 | 严禁万能 GameManager/事件总线/Command/BaseGame、过度接口化、全局静态可变状态、运行时反射自动装配 | M0–M6 | `Verified` | `HCGF.Codegen` + `HCGF.BaselineGate` | L1/L4 | `GATE-ANTI-PATTERNS` |
