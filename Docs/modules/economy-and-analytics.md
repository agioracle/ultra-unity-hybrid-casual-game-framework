# 双账本经济与埋点管线契约（`Modules/Economy` + `Modules/Analytics`）

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：
  - **双账本经济（`HCGF.Economy`，模块 `hcgf.economy`，`noEngineReferences: true`）**：`DualLedgerInventoryModel`（Key `hcgf.economy.inventory`，`SaveBucket.HotProgress`）、`CurrencyWalletStore`（区分 `Free` / `Paid` 余额）、`EconomyService`（实现 `IEconomyQueryPort`、`IRewardFulfillmentPort`、`IEconomyExchangePort`）、`OfflineRegenTracker`（基于 `IClock` 离线体力恢复）、`UniqueItemRegistry`（唯一物品防重发放）。
  - **埋点管线（`HCGF.Analytics`，模块 `hcgf.analytics`）**：`AnalyticsPipelineService`（实现 `IAnalyticsService`），负责强类型/字符串事件 Schema 校验、Fail-Closed 隐私门控、过滤、PII 敏感词自动脱敏、有界离线环形缓冲（暂停/退出自动落盘）、1:N 故障隔离 Sink 扇出。
- **不管什么**：`HCGF.Economy` 不处理商店支付协议或广告决策（归 `com.hcgf.monetization`）；`HCGF.Analytics` 不直接耦合具体三方埋点 SDK（由各 `IAnalyticsSink` 适配器接入）。

## 2. 埋点管线与双账本流转（Mermaid）

```mermaid
flowchart LR
    Emit["Track(in TEvent) / Track(name, props)"] --> Schema["Schema 校验<br/>(合法事件名)"]
    Schema --> Consent{"IConsentService<br/>AllowsThirdPartySdks?"}
    Consent -- "false / null" --> Drop["Fail-Closed 静默丢弃"]
    Consent -- "true" --> Filter["EventFilter 过滤"]
    Filter --> PII["子串 PII 脱敏<br/>(email/phone/token/idfa等)"]
    PII --> Online{"IsOnline?"}
    Online -- "false" --> Ring["BoundedRingBuffer(>=8)<br/>满阈/Pause/Quit 自动落盘"]
    Online -- "true" --> Fanout["1:N Sink 故障隔离扇出<br/>(全失败回落离线缓冲)"]
```

## 3. 黄金样板指针与核心契约

- **活代码样板**：
  - 经济发奖与查询：`Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs`（`_fulfillment.PrepareGrantLocal(batch, RewardSpec.Local("coins", pts), ...)`、`_economy.GetTotal("coins")`、`_economy.GetBalance("gems").Paid`）。
  - 核心源码：`Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs`、`Packages/com.hcgf.framework/Modules/Analytics/AnalyticsPipelineService.cs`。
- **双账本核心模型（`CurrencyOrigin` + `AssetAuthority`）**：
  - 每笔 `ItemAmount` 显式声明来源（`Free` vs `Paid`）与权威性（`Local` vs `Authoritative`），**禁止通过字符串前缀（如 `"iap:"`）猜测付费属性**（ADR-003）。
  - 单桶原子换购（例如扣免费金币换道具）统一走 `IEconomyExchangePort`，在单个 `HotProgress` Batch 内原子扣减与发放，失败即整体回滚。
- **PII 自动脱敏清单（子串匹配，不区分大小写）**：
  属性 Key 包含以下任一片段自动脱敏：`email`、`phone`、`token`、`password`、`passwd`、`secret`、`receipt`、`authorization`、`id_card`、`address`、`openid`、`unionid`、`device_id`、`idfa`、`gaid`、`oaid`、`imei`。

## 4. 生命周期与性能契约

- **离线埋点持久化**：`AnalyticsPipelineService` 订阅 `IEventBus` 的 `AppPauseEvent` 与 `AppQuitEvent`，当离线计数达到阈值（16 条）、缓冲区满或切后台/退出时自动调用 `FlushBufferToDisk()`，防止进程被杀丢漏斗数据。
- **零分配优先**：高频事件优先实现 `struct : ITypedAnalyticsEvent` 走 `Track<TEvent>(in TEvent)` 避免装箱；离线缓冲使用 `HCGF.Kernel.Collections.BoundedRingBuffer<AnalyticsEvent>` 防止断网无限吃内存。
- **离线恢复防作弊**：`OfflineRegenTracker` 仅依赖注入的 `IClock`（单调/受信任时钟），禁止直接读取系统本地时间。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在业务层直接拼接/修改余额而不经过 `ISaveBatch` + `ILocalClaimLedger` → ✅ 本地发奖必走 `BeginBatch(HotProgress)` + `TryReserveOnce` + `PrepareGrantLocal`。
- ❌ 在业务代码里硬编码零散埋点字符串或上报用户明文 Token/手机号/Receipt → ✅ 统一定义强类型 `ITypedAnalyticsEvent` 结构体，并依赖管线 PII 脱敏。
- ❌ 绕过 `IAnalyticsService` 直接调用三方 SDK 上报 → ✅ 会绕开 Fail-Closed 隐私门控导致合规审核被拒。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| 埋点全部未送达 Sink，`DeliveredEventCount == 0` | `IConsentService` 未注册或 `AllowsThirdPartySdks == false` | 确认已通过合规授权流程（`ConsentState.Granted*`） |
| `RejectedSchemaEvents > 0` | 事件名不符合规范（空串或非法字符） | 检查事件命名，改为小写蛇形强类型事件定义 |
| `Paid` 余额在退款后需要扣回却误扣了免费币 | 发放时未正确标注 `CurrencyOrigin.Paid` | 检查 `RewardSpec` 与 `ItemAmount` 的 `CurrencyOrigin` 构造参数 |
| `OfflineRegenTracker` 体力计算异常 | 未校时或错误注入了非受信任时钟 | 联网启动时经 `BffSessionClient` 同步 `IServerTimeSyncSink` |
