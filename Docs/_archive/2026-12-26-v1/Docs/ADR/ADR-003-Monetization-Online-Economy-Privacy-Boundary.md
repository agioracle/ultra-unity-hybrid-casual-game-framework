# ADR-003：商业化包（`com.hcgf.monetization`）第一性原理重构与领域边界归位

- **状态**：已采纳（Accepted — 取代 `com.hcgf.commerce`）
- **日期**：2026-12-25
- **关联文档**：[DIRECTORY_STRUCTURE.md](../DIRECTORY_STRUCTURE.md)、[ADR-002](ADR-002-Eight-Package-Topology-Roslyn-And-Pure-CSharp-Tooling.md)

## 背景

原 `Packages/com.hcgf.commerce` 存在三类结构性缺陷：
1. **命名泛化**：游戏行业标准术语为 **Monetization**，泛化的 `Commerce` 诱发了非商业化模块混入；
2. **包边界混杂**：将隐私合规（`Consent`）、核心经济背包（`Economy`）、云存档 CAS 与游客迁移（`Cloud`）、以及 4 合 1 BFF 客户端（鉴权/校时/云存档/IAP）全部塞入商业包；同时将 `TwoPhaseCommercialReconciler` 反向泄漏到必装的 `HCGF.Runtime`；
3. **子模块内部高耦合**：`CommercialAdService`（17 参）与 `CommercialPurchaseService`（14 参）承担 7–8 种职责；`Ads` 直接依赖具体类 `EntitlementLedgerModel` 与 `MonetizationOpportunities.cs` 中的 `AdPolicyConfig`；`IConsentService` 被绑死在 `hcgf.commerce.ads` 导致只接 Analytics 或只接 IAP 时 Fail-Closed 全量静默；`MonetizationOpportunities` 存在多道具激励广告嵌套存档批次与非原子换购缺陷。

## 决策

### 1. 领域归位（跨包解耦）
- **隐私合规门控（Privacy）**：`ConsentPrefsModel` + `LocalConsentService` 迁入 `com.hcgf.framework/Runtime/Privacy/`，契约独立为 `HCGF.Contracts.Privacy`，由 `CoreRuntimeModule` 默认注册（Fail-Closed），彻底消除 Analytics-only / IAP-only 缺失 Consent 的缺陷。
- **双账本经济与背包（Economy）**：迁入 `com.hcgf.framework/Modules/Economy/`（`HCGF.Economy.asmdef`，`noEngineReferences: true`、`autoReferenced: false`）；`ItemAmount` 显式携带 `CurrencyOrigin`（`Free`/`Paid`）取代 `source.StartsWith("iap:")` 字符串猜测；新增单桶原子换购端口 `IEconomyExchangePort`。
- **在线基础设施（`Packages/com.hcgf.online`）**：独立为可选 UPM 包，承载 `BffSessionClient`（`IBffHttpClient` + `IServerTimeSyncSink` 校时）、`HttpCloudSaveTransport`、`CloudSaveSyncService`（4 模式 CAS）与 `GuestAccountMigrationService`，并隔离 `HCGF.Online.Simulation.asmdef`。

### 2. `Packages/com.hcgf.monetization` 5 程序集纯 C# 拓扑
全部 `.asmdef` 强制 `"noEngineReferences": true`、`"autoReferenced": false`，由编译器与 `HCGF.BaselineGate` 物理强制零横向耦合：
- **`HCGF.Monetization.Core`（`hcgf.monetization.core`）**：`EntitlementLedgerModel`/`EntitlementService`（暴露只读 `IEntitlementQuery` + `EntitlementChanged`）、`PendingFulfillmentLedgerModel`/`MonetizationFulfillmentService`（从 `HCGF.Runtime` 迁回的两阶段跨桶幂等履约，Ads 与 IAP 共用）、`RevenueAttributionBridge`、`MonetizationTransactionGuard`。
- **`HCGF.Monetization.Ads`（`hcgf.monetization.ads`）**：仅依赖 `Core` + `Contracts`（0 依赖 `Purchases`/`Opportunities`）；拆分为 `AdPolicySettings`、`AdPolicyStateModel`、`AdFrequencyTracker`、`AdPolicyPipeline`（可插拔 `IAdPolicyRule` 链 + 拉模式 `IAdContextProvider`）、`AdPresentationCoordinator`、`FrozenQuoteLedgerModel`（原生多道具冻结报价）、`InterstitialAdService`、`RewardedAdService`、`BannerAdService`（自动响应 `NoAds` 隐藏）、薄门面 `AdServiceFacade` 与 `RewardedAdOpportunityStrategy`。
- **`HCGF.Monetization.Purchases`（`hcgf.monetization.iap`）**：仅依赖 `Core` + `Contracts`（0 依赖 `Ads`/`Opportunities`）；拆分为 `ProductCatalog`（`IProductCatalog` 多渠道 SKU 映射）、`PendingOrderLedgerModel`（`IPurchaseOrderQuery`）、`PurchaseOrderProcessor`（严守 Confirm-Only 重试屏障）、`PurchaseService`、`HttpPurchaseVerificationGateway`（仅 `/v1/iap/*`，消费 `IBffHttpClient`）与 `IapOpportunityStrategy`。
- **`HCGF.Monetization.Opportunities`（`hcgf.monetization.opportunities`）**：仅依赖 `Contracts`（0 依赖 `Core`/`Ads`/`Purchases`）；提供 `OpportunityContextBuilder`、`OpportunityEvaluator`、`MonetizationOpportunityOrchestrator`（策略模式 `IOpportunityExecutionStrategy`）、`FreeOptionStrategy` 与单桶原子 `CurrencyExchangeOptionStrategy`。
- **`HCGF.Monetization.Simulation`**：强制 `"defineConstraints": ["UNITY_EDITOR || DEVELOPMENT_BUILD"]`，确保 Release 构建物理零模拟器代码。

## 后果

- 纯离线原型 0 商业化与 0 在线编译/运行时负担；
- 纯 IAA 游戏无需安装 `com.hcgf.online` 或启用 IAP；纯 IAP 游戏无需启用 Ads 且依然具备完备的 `IConsentService`；
- `HCGF.BaselineGate` 与 `verify_all.sh` 独立编译并校验 5 个商业化程序集及 `com.hcgf.online`，防止未来回归耦合。
