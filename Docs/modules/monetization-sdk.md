# 商业化与隐私合规契约（`com.hcgf.monetization` + `Runtime/Privacy`）

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：隐私同意门控（`LocalConsentService`）、权益账本（`EntitlementService`）、两阶段跨桶履约（`MonetizationFulfillmentService`）、12 规则可解释广告决策 + 冻结报价（`AdPolicyPipeline` / `RewardedAdService` / `InterstitialAdService` / `BannerAdService`）、双协议族 IAP（`PurchaseService` / `PurchaseOrderProcessor`）、机会策略编排（`Opportunities`）、Editor/Dev 仿真（`Simulation`）。
- **不管什么**：不管云存档与 BFF 鉴权（归 `com.hcgf.online`）、不管货币背包实现（归 `HCGF.Economy`）、不直接引用任何第三方广告/支付 SDK（归 `com.hcgf.adapter.*`）。
- **模块与 Provider ID**（纯 C#，`noEngineReferences: true`，`autoReferenced: false`）：
  - 模块：`hcgf.monetization.core`、`hcgf.monetization.ads`、`hcgf.monetization.iap`、`hcgf.monetization.opportunities`
  - 仿真提供者（仅 `UNITY_EDITOR || DEVELOPMENT_BUILD`）：`hcgf.monetization.ads.sim`、`hcgf.monetization.iap.channel.sim`、`hcgf.monetization.iap.gateway.sim`
  - 生产提供者：`hcgf.monetization.iap.http`（校验网关），以及小游戏适配器中的 `hcgf.ads.{wechat,douyin}` / `hcgf.iap.{wechat,douyin}`（原生 App 侧按团队选用的广告聚合与商店 SDK 实现 `IAdMediationProvider` / `IPurchaseChannel`）。

## 2. 核心状态机与履约链路（Mermaid）

### 2.1 双协议 IAP + Confirm-Only 重试屏障（`PurchaseOrderProcessor`）

```mermaid
stateDiagram-v2
    [*] --> StorePending: 拉单(Family A) 或 预下单(Family B)
    StorePending --> Verified: Family A VerifyReceiptAsync / Family B PollOrderStatusAsync
    StorePending --> Cancelled: Rejected(非退款)
    StorePending --> Refunded: Rejected(order_refunded)
    Verified --> Fulfilled: 授予Entitlement + 两阶段跨桶履约 + 持久化Verified&Fulfilled
    note right of Fulfilled: Confirm-Only屏障：落盘后重试绝不重复验单或重复发奖
    Fulfilled --> Confirmed: AcknowledgeOrConsumeAsync(StoreToken)
    Confirmed --> Completed: 标记Acknowledged + RevenueAttributionBridge上报
    Completed --> [*]
```

### 2.2 两阶段跨桶幂等履约（`MonetizationFulfillmentService`）

```mermaid
sequenceDiagram
    participant Caller as RewardedAd / IAP
    participant CL as CommercialLedger
    participant HP as HotProgress (LocalClaimLedger + Economy)
    Caller->>CL: Step 1: StageLocalRewards(opId, reward) 并提交
    Caller->>HP: Step 2: TryReserveOnce(opId) + PrepareGrantLocal 并单桶原子提交
    Note over HP: 若Step 2后、Step 3前崩溃，重进时HasClaimed(opId)==true直接跳过发奖
    Caller->>CL: Step 3: MarkApplied(opId) 并提交
```

## 3. 黄金样板指针与关键契约

- **活代码调用样板**：见 `Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs`（`GrantPrivacyConsent`、`WatchRewardedDoubleCoinsAsync`、`TryInterstitialAsync`、`BuyNoAdsPackAsync`）与 `OrbitMergeLifetimeScope.cs`（`IAdContextProvider` + `IProductCatalogSource` 注册）。
- **隐私门控（Fail-Closed）**：`ConsentPrefsModel`（`SaveBucket.Prefs`，Key `hcgf.privacy.consent`）默认 `ConsentState.Unknown`；仅当 `GrantedPersonalized` 或 `GrantedNonPersonalized` 时 `AllowsThirdPartySdks == true`。
- **默认 12 条插屏决策规则（按 `Order` 固定顺序输出 `AdDecisionTrace`）**：
  10 `EmergencySwitch(kill_ads)` → 20 `NetworkOnline` → 30 `PrivacyConsent` → 40 `NoAdsEntitlement` → 50 `TutorialCompleted` → 60 `MinLevel` → 70 `Reentrancy` → 80 `Cooldown` → 90 `PostRewardedCooldown` → 100 `SessionCap` → 110 `DailyCap` → 120 `ProviderReadiness`。
- **多道具冻结报价（`FrozenQuoteLedgerModel`）**：播放激励视频前锁定奖励规格与 `OperationId` 落盘，防止播放期间配置热更或重启导致发奖漂移。
- **Editor Mock 与故障注入**：Editor/Dev 默认经 `DevSimAdMediationProvider`、`DevSimPurchaseProviders` 与 `RuntimeSimulationFaultSource`（HCGF Studio → Simulation & Diagnostics）模拟无填充、掉单、延迟确认、离线、退款等场景。

## 4. 生命周期、并发与可靠性契约

- **会话围栏与交易隔离**：`RewardedAdService` 与 `PurchaseService` 在进入交易后自动切换至 `MonetizationTransactionGuard.TransactionToken`（脱离调用方 UI `CancellationToken`），关闭弹窗不断单；`PurchaseOrderProcessor` 每步校验 `IsOwnerStillCurrent(ownerSnapshot)`，切号后立即返回 `PendingRecovery(ErrorCode.OwnerChanged)`，严禁错发给新账号。此外，远程配置开启 `kill_iap` 急停时仅阻断新购，仍允许 `RecoverPendingAsync` 补单。
- **双协议族差异**：
  - **Family A (`ReceiptPull`)**：Apple / Google Play — 客户端拿 `StoreToken` 调 `/v1/iap/verify-receipt`，成功后 `AcknowledgeOrConsumeAsync`。
  - **Family B (`OrderPrecreatePushPoll`)**：微信米大师 / 抖音 — 先 `/v1/iap/precreate` 预下单，支付后由平台 S2S 回调 `/v1/iap/webhook/push`，客户端轮询 `/v1/iap/orders/{orderId}`（`IsPendingServerPush` 返回 `PendingRecovery`）。
- **物理边界承认**：离线时钟回拨不可仅靠客户端绝对防篡改；无凭证崩溃恢复依赖平台商店未消费订单查询或服务端补单接口。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在业务层 `using` Max/TopOn/WeChatWASM/TTSDK 或直接依赖 `HCGF.Monetization.*` 具体类 → ✅ 业务层仅注入 `HCGF.Contracts.Monetization` 中的 `IAdService`、`IPurchaseService`、`IEntitlementQuery`。
- ❌ 在同意隐私前初始化广告/归因 SDK，或绕开 `IAdPolicyRule` 强弹插屏 → ✅ 始终先检查 `IConsentService`，插屏必走 `IAdService.Interstitial.TryShowAsync`。
- ❌ 在一次存档事务中同时提交本地软货币与远端付费货币 → ✅ 统一走 `MonetizationFulfillmentService.FulfillRewardAsync` 两阶段收敛。
- ❌ Release 构建保留 `hcgf.monetization.*.sim` → ✅ 编译期被 `HCGF003` + `ProjectDoctorEngine`（`doctor --release`）拦截。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| 广告始终 `Blocked`，Trace 显示 `PrivacyConsent` FAIL | 未授权或未调用 `IConsentService.ApplyDecision` | 完成合规弹窗授权后调用 `StagedBootPipeline.ResumeConsentGatedStepsAsync` |
| 插屏被拦截并提示 `(default: no IAdContextProvider)` | 未在组合根注册 `IAdContextProvider` 且调用时未填等级/新手状态 | 在 `GameLifetimeScope` 注册 `IAdContextProvider` 实例 |
| Release 构建报 `HCGF003` | 选中了 `DevelopmentSimulation` 提供者 | 使用 `hcgf modules switch-provider` 切换为对应平台的 `Production` 提供者 |
| 支付成功但未发货，状态停在 `PendingRecovery` | 确认屏障未完成或 BFF 尚未收到平台 webhook | 切回前台/重进时触发 `Stage2_CommercialReady` 补单恢复流程 |
