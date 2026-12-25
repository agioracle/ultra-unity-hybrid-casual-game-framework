# RFC-004: M4 混合变现商业化（7 职责广告/冻结报价/双协议 IAP/云同步）、双账本经济、独立 LiveOps 套件、埋点管线与标准 Go BFF

- **状态**: Active (M4 Implementation)
- **前置**: M3 (`32e92d0`, 67/67 Pure .NET + Unity EditMode 6/6 + PlayMode 2/2, RTM 29/62 Verified)
- **对应 RTM**: `REQ-01.1`, `REQ-01.2`, `REQ-05.3`, `REQ-08.1`, `REQ-09.2`, `REQ-10.1`, `REQ-10.2`, `REQ-10.3`, `REQ-10.4`, `REQ-11.1`, `REQ-12.1`, `REQ-15.1`, `REQ-15.2`, `REQ-16.1`

## 1. 核心架构设计

1. **`Packages/com.hcgf.commerce`** (`HCGF.Commerce.asmdef`, `noEngineReferences: true`, `autoReferenced: false`)：
   - **商业化 7 职责解耦 (`REQ-10.1`)**：Opportunities（如复活/双倍结算多选项评估）、Eligibility（资格校验）、Policies（频控/冷却/免广告抑制/策略版本）、Decision（实时可读 `AdDecisionTrace` 决策栈）、Providers（`IAdMediationProvider` / `IPurchaseChannel`）、Fulfillment（经 `IRewardFulfillmentPort` 原子履约）、Recovery（`TwoPhaseCommercialReconciler` 跨桶幂等收敛）。
   - **广告分层、竞态防护与冻结报价 (`REQ-10.2`, `REQ-10.3`)**：
     - 派发激励视频前先将 `FrozenRewardQuote`（`OperationId / Placement / BaseReward / Multiplier / ExtraReward / PolicyVersion`）写入 `SaveBucket.CommercialLedger`；播完严格按原冻结报价履约，不受播放期间远端配置变更影响。
     - `ShowGuardedAsync` 单活互斥 + 播前/播后发布 `AudioInterruptEvent`（配合 M3 `AudioInterruptionGuard` 防后台误恢复）。
     - 若激励广告中断且无回调凭证，诚实标记 `Unconfirmed`（绝不私发也绝不静默丢弃）。
   - **双协议族 IAP 与切号隔离 (`REQ-10.4`)**：
     - 协议族 A（`ReceiptPull`：Apple/Google 客户端回执校验）与协议族 B（`OrderPrecreatePushPoll`：微信米大师/抖音预下单+轮询）统一状态机。
     - 永久权益（如 `no_ads`）归入 `EntitlementLedgerModel`（`CommercialLedger` 桶），退款通过 `IEntitlementRevocationHandler` 幂等撤销。
     - 严格会话所有权围栏（`PlayerSessionSnapshot`），切号后旧订单绝不发给新账号。
   - **四种数据模式与云同步 (`REQ-09.2`, `REQ-11.1`)**：
     - 支持 `A_PureOffline / B_LocalFirstCloudProgress / C_HybridAuthoritative / D_ServerAuthoritative`，CAS `expectedVersion` 乐观锁、`409 Conflict` 冲突解决与游客迁移。
2. **`Packages/com.hcgf.framework/Modules/Analytics`** (`HCGF.Analytics.asmdef`, `noEngineReferences: true`, `autoReferenced: false`)：
   - Schema 校验 → Consent 门控 → PII 敏感字段自动脱敏 → 有界离线缓冲 → `MultiProviderFanout` 多 Sink 故障隔离扇出。
3. **`Packages/com.hcgf.kits.liveops`**（全部 `noEngineReferences: true`, `autoReferenced: false`, **0 Kit 间编译互依**）：
   - `HCGF.Kit.Economy`：双子账本（`free/paid`）、多货币/普通/可堆叠/唯一实例/限时道具、原子组合扣费、动态上限与溢出、离线体力恢复（复用 `OfflineRegenClock`）、经济流水记录、实现 `IRewardFulfillmentPort`。
   - 独立零耦合运营套件：`HCGF.Kit.CheckIn`、`HCGF.Kit.Quest`、`HCGF.Kit.Offer`、`HCGF.Kit.BattlePass`、`HCGF.Kit.LimitedEvent`（全部仅依赖可选 `IRewardFulfillmentPort`）。
4. **标准 Go BFF (`Server/hcgf-bff/`)**：
   - 覆盖会话鉴权、游客迁移、CAS 云存档（409 冲突检测）、双协议族 IAP 验单与预下单轮询、幂等退款撤销，完整 `go test -v ./...` 离线通过并接入 `verify_all.sh [5/5]`。
5. **场景 B（IAA → Hybrid 零玩法代码改动）与场景 A 端到端闭环 (`REQ-01.1`, `REQ-01.2`, `REQ-05.3`)**：
   - 在 `HCGF.Codegen.Tests` / `HCGF.Commerce.Tests` 验证：纯 IAA 游戏增装 `hcgf.commerce.iap` + `hcgf.commerce.cloud` + `hcgf.kit.economy` 后，`Game.Core` 与 `Game.Features` 依赖列表与代码改动量为 **0**！
