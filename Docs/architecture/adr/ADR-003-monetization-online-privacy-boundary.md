# ADR-003：商业化（`com.hcgf.monetization`）、在线（`com.hcgf.online`）、经济与隐私的领域边界

- **状态**：Accepted（已生效，由 `HCGF.BaselineGate` 强制校验）
- **关联源码**：`Packages/com.hcgf.framework/Runtime/Privacy/`、`Packages/com.hcgf.framework/Modules/Economy/`、`Packages/com.hcgf.monetization/`、`Packages/com.hcgf.online/`

## 决策

1. **隐私门控归位核心底座**：`ConsentPrefsModel` + `LocalConsentService` 置于 `com.hcgf.framework/Runtime/Privacy/`，由 `CoreRuntimeModule` 默认注册（Fail-Closed），确保纯 Analytics、纯 IAA 或纯 IAP 项目共享同一合规门控。
2. **经济与背包归位可选框架模块**：`HCGF.Economy`（`com.hcgf.framework/Modules/Economy/`，`noEngineReferences: true`）独立于商业包；`ItemAmount` 显式携带 `CurrencyOrigin`（`Free`/`Paid`）与 `AssetAuthority`（`Local`/`Authoritative`），取代字符串前缀猜测，并提供单桶原子换购端口 `IEconomyExchangePort`。
3. **在线能力独立为 `Packages/com.hcgf.online`**：承载 `BffSessionClient`（鉴权 + 校时）、`CloudSaveSyncService`（4 权威模式 + CAS）与 `GuestAccountMigrationService`（同平台幂等迁移），与 `com.hcgf.monetization` 0 编译互依。
4. **`Packages/com.hcgf.monetization` 拆分为 5 个物理隔离纯 C# 程序集**：
   - `HCGF.Monetization.Core`（`hcgf.monetization.core`）：权益账本、两阶段跨桶履约、收入归因桥、事务会话围栏。
   - `HCGF.Monetization.Ads`（`hcgf.monetization.ads`）：仅依 `Core + Contracts`，含 12 规则 `AdPolicyPipeline`、`FrozenQuoteLedgerModel`、插屏/激励/横幅与薄门面 `AdServiceFacade`。
   - `HCGF.Monetization.Purchases`（`hcgf.monetization.iap`）：仅依 `Core + Contracts`，含 `ProductCatalog`、Confirm-Only `PurchaseOrderProcessor`、双协议族 `PurchaseService` 与 `/v1/iap/*` HTTP 验单网关。
   - `HCGF.Monetization.Opportunities`（`hcgf.monetization.opportunities`）：仅依 `Contracts`，策略模式编排免费/换购/激励广告/IAP 商业机会。
   - `HCGF.Monetization.Simulation`：强制 `"defineConstraints": ["UNITY_EDITOR || DEVELOPMENT_BUILD"]`，Release 物理零残留。

## 禁止回退事项（防 AI 误重构）

- ❌ 严禁让 `Ads`、`Purchases`、`Opportunities` 互相引用，或让 `HCGF.Online` 引用 `HCGF.Monetization.*`。
- ❌ 严禁把两阶段履约逻辑放回必装的 `HCGF.Runtime`，或去掉 `Simulation` 的 `UNITY_EDITOR || DEVELOPMENT_BUILD` 宏约束。
