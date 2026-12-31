# Changelog

All notable changes to `ultra-unity-hybrid-casual-game-framework` are documented in this file.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

> **Breaking Change 铁律**：凡涉及 `BREAKING CHANGE`，必须在本文件附带 `Old -> New` 对照迁移代码或 CLI 迁移命令；公开 API 变更须同步评估 `Docs/baselines/api-surface-v1.json`。

## [Unreleased]

### Breaking Changes
- **`IPurchaseVerificationGateway.PrecreateOrderAsync`** 新增必填 `string idempotencyKey` 参数以支持 Protocol Family B（微信米大师 / 抖音支付）幂等预下单防重，调用方迁移对照：
  - Old: `gateway.PrecreateOrderAsync(ownerStorageId, productId, storeId, ct)`
  - New: `gateway.PrecreateOrderAsync(ownerStorageId, productId, storeId, idempotencyKey, ct)`
- **Go BFF 已退役游客只读端点返回 `409 guest_already_migrated`**：迁移完成后旧游客 Token 访问 `GET /v1/save`、`GET /v1/wallet/:itemId`、`GET /v1/account/entitlements`、`GET /v1/monetization/state` 统一返回 `409`（客户端 `HttpCloudSaveTransport` 与 `BffRevocationSyncService` 映射为 `OperationStatus.Rejected(ErrorCode.OwnerChanged)`），避免旧设备展示虚假零余额/空存档。

### Added
- **v2 运行时与工具链增强**：
  - 新增 `INetworkStatus` / `RuntimeNetworkStatusService` 真实设备联网感知，并接入 `AdPolicyPipeline`（`NetworkOnlineRule`）与 `AnalyticsPipelineService`（断网自动缓冲、恢复自动补发）。
  - 新增存档分级刷盘 `SaveFlushMode`（`Immediate` vs `Coalesced`）与 `ICoalescedSaveService` / `IGameSave.FlushPending`，支持高频玩法内存合并提交，并在定时窗口 / `AppPause` / `AppQuit` / `Shutdown` / 立即提交时自动刷盘；`CommercialLedger` 强制立即落盘永不延迟。
  - 新增 `IUI.CloseAsync<TPresenter>`（接通 `IViewTransition.HideAsync` 退场动效与防重复关闭）、`WindowPresenter` 按按钮粒度防重入及 `BindCommercialClickAsync` 商业点击封装；`AdServiceFacade`（`IAds`）与 `StoreFacade`（`IStore`）接入 `LifecycleScopeRegistry.TransactionScope`，关窗不再取消进行中的商业交易。
  - `[HcgfSave]` Roslyn 源生成器新增 `Dictionary<K, V>` 与 `HashSet<T>` 零反射编译期编解码支持（含只读 getter 集合属性）。
  - 新增 `AudioRuntimeSettings` 可配置音频池与节流阈值，修复 `PlaySfx` 未预加载首播静默丢音与池满轮转时的 Pitch 串扰。
  - 新增共享纯 C# `SaveBucketInspector`（CRC32 四桶二进制检查、字段编辑重算校验、JSON 快照导入导出与备份），同时集成至 Unity `HCGF Studio -> Save Inspector` 页签与 `hcgf save inspect` CLI 子命令。
  - 升级 `GMDebugOverlay` 支持 SafeArea 与高 DPI 缩放、参数化 GM 指令（`IParameterizedDebugCommandRegistry`）以及实时 `Save/Eco` / `Ads/Trace` / `Assets` 检查页签。
- 新增可叠加契约接口与端点：`ICommercialPreservingSaveModel`、`IStorePendingTransactionQuery`、`IOrderReservationQuery`、`IPurchaseOrderRecoveryService`、`ErrorCode.NotFound` 以及 BFF 只读预订查询 `GET /v1/iap/reservations/:idempotencyKey`；`Docs/baselines/api-surface-v1.json` 同步包含公开字段并已更新基线。
- CI 与 `verify_all.sh` 接入全部 8 组 Node 验证套件（`Tools/Verification/**/*.test.cjs`）、SQLite 碰撞校验（`orbit-order-collisions.test.sql`）以及宿主 `doctor --release` 严格检查。
- 独立 Samples 增加[示例大厅和 Forge Expedition](Samples/OrbitMergeFlagship/README.md#第一次打开)，串联关卡、体力、成长、经济、结算、模拟广告和活动。提供资源、场景、UI、调试、在线服务与商业化实验。
- 补充[开发集成能力清单](Samples/OrbitMergeFlagship/DevelopmentCoverage.md#按任务查找)、[实现反查](Samples/OrbitMergeFlagship/CapabilitySources.md)和[版本化验收报告](Samples/OrbitMergeFlagship/Acceptance.md)。新增表与语言包的资源服务用例、平台 GC 委托、会话通知与启动结果回归。
- 本机 Go 联调覆盖开发身份、校时、冲突读回、迁移、订单与发奖恢复、配置分发及服务故障。支持本机 TLS 和独立 Trail 资源服务。双端同版实测范围见[云档记录](Samples/OrbitMergeFlagship/ValidationEvidence/5fdfec5a/CloudSync.txt)。

### Fixed
- 修复 `HcgfGameScope` 遗漏 `ApplicationLifecycleBridge`、`IMemoryPressureService` 与 `AppRuntimeSettings` 接线的问题，并修正 `HcgfBootCoordinator` 平台键自动推导与默认本地游客鉴权状态；统一 `README.md` 与 `Docs/` 中指向 `Samples/Verification/OrbitMergeFlagship/` 的路径，并为 `02_IAA` / `03_Hybrid` 补齐 `ViewBase` 表现层。
- 隐私选择写入失败时保持本次运行关闭第三方服务，Samples 提示重试。微信和抖音广告桥在撤权后阻止后续加载和展示，保留已展示的结算回调。
- Ubuntu CI 使用核验过摘要的 Roslyn 4.3.1 引用，增加独立样本五项 CLI 检查和 Release Doctor 拒绝断言。
- 修正配置重载取消后的旧表保护、窗口与资源取消清理、对象池重入、切号和存档恢复边界。Trail 先释放标记再卸载场景并清理资源。Unity 批处理退出问题的处理范围见[专项记录](Samples/OrbitMergeFlagship/ValidationEvidence/DevelopmentIntegration/TrailExit-3dcaad1.txt)。
- 合并前独立审查 6 波全量修复：修复 `StagedBootPipeline` 并发恢复与 `LocalAssetService` 并发加载/回收竞态、`AudioServices` 淡出 CTS 释放与 SFX 代次栅栏、`UIService` 销毁守卫与按层返回、`YooAssetBridge` 未初始化/失败句柄清理、`FileBucketStore` 哈希防路径碰撞、`ShardedSaveService` 保留商业账本重置、`PurchaseService` Family A/B 中断恢复与 `AbandonUnverifiedOrderAsync`、`GuestAccountMigrationService` 远端迁移前本地预检、`BffSessionClient` 引用计数防 leader 取消毒化、Go BFF `BEGIN IMMEDIATE` 锁超时 / 外部验单去锁 / `provider_transaction_id` 去重、微信/抖音动态 iOS 判定 / 支付超时 / Banner `Destroy()` / `onError` 重试、`FrameworkUpgradeEngine` 第三方本地包升级、Samples `OrbitMergeUseCase` 释放与代次守卫、LiveOps 模板 `CheckInSaveModel.ClaimedDays` 与反序列化校验，并清理 24+ MiB 历史过程快照。
- 加强订单绑定、未付款取消与退款区分、撤权和多项奖励一致性检查。升级存量数据库前先核对[环境隔离](Docs/modules/save-and-data.md#go-持久库环境隔离)与[订单兼容规则](Docs/modules/monetization-sdk.md)。
- 同步宿主 UPM 依赖锁，移除失效的 SampleScene 引用。宿主构建场景只保留 Boot。独立样本保留 OrbitMergeFlagship 和 OrbitTrail。

### Changed
- Samples 内置表与语言改由场景绑定 TextAsset，保留按地址及文件加载接口。详见[配置接入指南](Docs/modules/resource-and-config.md#按数据来源选择加载入口)。
- 更新框架接入配方、验证脚本说明、需求映射与排错步骤。开发集成已结项，[生产发布待办](Samples/OrbitMergeFlagship/ReleaseGates.md)单列，微信首触仍待人工及真机确认。
- **文档体系 Agent-First 重构**：
  - 将原有 `v1` 过程文档、旧 RFC 与旧版说明完整归档至 `Docs/_archive/2026-12-26-v1/`（`Docs/baselines/` 与 CI 受管 `Docs/RTM_IDEAL_FRAMEWORK.md` 保持原位）。
  - 重写根目录精简入口 `AGENTS.md`（<150 行硬红线 + 权限边界 + 验证闭环 + 按需路由）与 `README.md`。
  - 新增并校准 `Docs/architecture/`（边界/DAG/Roslyn 守卫、生命周期契约、ADR-001~003）、`Docs/modules/`（6 篇原子契约）、`Docs/recipes/`（6 篇确定性任务配方）与 `Docs/runbooks/`（验证/CI/发版/排错）。
  - 修正 `Samples/OrbitMergeFlagship/README.md` 中的历史路径与命令漂移，明确其作为仓库权威黄金样板（Canonical Reference Implementation）的定位。

## [1.0.0] - 2026-12-25

### Added
- **8 包黄金拓扑**：`com.hcgf.framework`（核心底座 + 8 按需模块）、`com.hcgf.monetization`（5 程序集隔离）、`com.hcgf.online`、`com.hcgf.algorithms` 与 4 个平台/SDK 适配器包（`native` / `wechat` / `douyin` / `yooasset`）。
- **Roslyn 4.3.1 两段式编译期装配与守卫**：`HCGF.Codegen` 支持零反射静态装配与 `HCGF001–HCGF014` 诊断。
- **单一源码纯 C# 工具核与无头 CLI**：`ToolingCore` + `HCGF.Studio.Editor` + `HCGF.Cli`（建项、模块事务管理、JSON/Luban 单源导表、10 维 Project Doctor、四端隔离同步、框架升级）。
- **商业级可靠性与标准后端**：四桶 A/B CRC32 事务存档、Fail-Closed 隐私门控、12 规则可解释广告决策 + 冻结报价、双协议族 IAP、两阶段跨桶幂等履约、Go + Gin + SQLite 参考 BFF（`Server/hcgf-bff`）。
- **独立旗舰参考工程**：`Samples/OrbitMergeFlagship/`（完整接入 `HcgfGeneratedBootstrap.InstallAll` + Passive MVP + R3 + `TMP_Text` + 真实配置导出与 PlayMode 测试）。
- **零豁免自动化基线门禁**：`HCGF.BaselineGate`、`verify_all.sh`、`run_unity_tests.sh`、`.github/workflows/hcgf-ci.yml`，并冻结 `api-surface-v1.json` 与 `meta-guids-v1.json`。
