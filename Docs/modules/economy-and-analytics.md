# 双账本经济与埋点管线契约（`Modules/Economy` + `Modules/Analytics`）

从 [Forge Expedition](../../Samples/Verification/OrbitMergeFlagship/README.md#forge-expedition-综合示例)观察体力、结算和成长，从 [Live Ops](../../Samples/Verification/OrbitMergeFlagship/README.md#live-ops-运营与经济)观察五类模板的领取和防重。核对真实服务端余额时使用[订单实验](../../Samples/Verification/OrbitMergeFlagship/README.md#order-lab-验单与补单)，不要把独立实验钱包的变化当作服务端入账。

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：
  - **双账本经济（`HCGF.Economy`，模块 `hcgf.economy`，`noEngineReferences: true`）**：`DualLedgerInventoryModel`（Key `hcgf.economy.inventory`，`SaveBucket.HotProgress`）、`CurrencyWalletStore`（区分 `Free` / `Paid` 余额）、`EconomyService`（实现 `IEconomyQueryPort`、`IRewardFulfillmentPort`、`IEconomyExchangePort`）、`OfflineRegenTracker`（基于 `IClock` 离线体力恢复）、`UniqueItemRegistry`（唯一物品防重发放）。
  - **埋点管线（`HCGF.Analytics`，模块 `hcgf.analytics`）**：`AnalyticsPipelineService`（实现 `IAnalytics`），负责强类型/字符串事件 Schema 校验、Fail-Closed 隐私门控、过滤、PII 敏感词自动脱敏、有界离线环形缓冲（暂停/退出自动落盘）、1:N 故障隔离 Sink 扇出。
- **不管什么**：`HCGF.Economy` 不处理商店支付协议或广告决策（归 `com.hcgf.monetization`）；`HCGF.Analytics` 不直接耦合具体三方埋点 SDK（由各 `IAnalyticsSink` 适配器接入）。

## 2. 埋点管线与双账本流转（Mermaid）

```mermaid
flowchart LR
    Emit["Track(in TEvent) / Track(name, props)"] --> Schema["Schema 校验<br/>(合法事件名)"]
    Schema --> Consent{"IPrivacy<br/>AllowsThirdPartySdks?"}
    Consent -- "false / null" --> Drop["Fail-Closed 静默丢弃"]
    Consent -- "true" --> Filter["EventFilter 过滤"]
    Filter --> PII["子串 PII 脱敏<br/>(email/phone/token/idfa等)"]
    PII --> Online{"IsOnline?"}
    Online -- "false" --> Ring["BoundedRingBuffer(>=8)<br/>满阈/Pause/Quit 自动落盘"]
    Online -- "true" --> Fanout["1:N Sink 故障隔离扇出<br/>(全失败回落离线缓冲)"]
```

### 退款扣回

单项扣回可用 `IEconomyClawbackPort.ClawbackPaid`。礼包中的多项不能共用同一操作号逐笔调用该方法，第一项提交后其余项将被视为重放。商店退款由 [履约服务](monetization-sdk.md#退款同步) 开启一次 HotProgress 批次，`EconomyFulfillmentPort.PrepareRefund` 只处理本地付费项。每种物品实际扣回量最多为可用付费余额，余额变化写入审计并更新恢复时钟。

可恢复资源发生有效扣回时，模型在同一批次内先按扣回前的余额结算离线恢复，再扣减付费余额。恢复已满时，从扣回时刻重新计时。尚未满时，保留未走完的恢复周期。零扣回或没有可扣余额时不触发恢复。可在 Samples → Vault 中用 Free only → +300s → Recall → Reload → Sync 验证。初始免费 3、付费 2、上限 5，消耗 2 后离线最多恢复 2，扣回后应为免费 3、付费 0。

## 3. 黄金样板指针与核心契约

- **活代码样板**：
  - 经济发奖与查询：`Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs`（`_fulfillment.PrepareGrantLocal(batch, RewardSpec.Local("coins", pts), ...)`、`_economy.GetTotal("coins")`、`_economy.GetBalance("gems").Paid`）。
  - 核心源码：`Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs`、`Packages/com.hcgf.framework/Modules/Analytics/AnalyticsPipelineService.cs`。
- **双账本核心模型（`CurrencyOrigin` + `AssetAuthority`）**：
  - 每笔 `ItemAmount` 显式声明来源（`Free` vs `Paid`）与权威性（`Local` vs `Authoritative`），**禁止通过字符串前缀（如 `"iap:"`）猜测付费属性**（ADR-003）。
  - 单桶原子换购（例如扣免费金币换道具）统一走 `IEconomyExchangePort`，在单个 `HotProgress` Batch 内原子扣减与发放，失败即整体回滚。本地换购在预留领取记录前检查所有成本与奖励的权威来源，任何非本地项都会拒绝整笔操作。免费机会也拒绝包含远端奖励的报价。需要同时发放本地与远端奖励时，使用 MonetizationFulfillmentService 的两阶段流程。
- **PII 自动脱敏清单（子串匹配，不区分大小写）**：
  属性 Key 包含以下任一片段自动脱敏：`email`、`phone`、`token`、`password`、`passwd`、`secret`、`receipt`、`authorization`、`id_card`、`address`、`openid`、`unionid`、`device_id`、`idfa`、`gaid`、`oaid`、`imei`。

## 4. 生命周期与性能契约

- **诊断与归因**。`OperationTracer` 按操作标识关联记录。Detail 会遮蔽常见邮箱、Bearer / Basic 头、receiptToken 与 access_token 等字段，保留普通阶段信息。业务不得依赖正则表达式过滤任意敏感文本，禁止把凭证放入操作标识、阶段名或原始日志。`RevenueAttributionBridge` 在调用每个广告或内购归因提供者前重新检查授权，防止前一个回调撤权后继续转发。
- **撤权和分发**。每次调用接收方和逐条回放前重新检查授权。实现 `IConsentChangeSource` 的服务（含 LocalConsentService）通知撤权时，管线立即中止本轮分发，清空内存并尝试覆盖旧队列，包括尚未读取的旧队列。已交给接收方的批次无法撤回。只实现 `IPrivacy` 的自定义服务没有主动清理通知，应补充变更源。接收方内部重入 Track 会返回 false，避免递归上报。
- **失败恢复**。加载旧事件时重新检查当前过滤条件、属性数量和脱敏规则。写入返回 Failed、Indeterminate 或抛出 IOException 时，`StorageWriteFailures` 递增，保留待写状态，下一次暂停、退出或释放时重试。连续写失败后强制杀进程仍可能丢失新事件或残留旧数据。需要跨进程保证撤权清除的产品应核实持久化成功再复用队列。事件投递不保证恰好一次。
- **样本**。[Events 实验](../../Samples/Verification/OrbitMergeFlagship/README.md#events-埋点与撤权) 默认使用内存存储与两个本地观察器。开发包可点 Host / RAM，使用框架为当前平台注册的 `ISaveBucketStore`。实验仅写合成数据，单独使用 `sample.events.host.v1`，避免与游戏存档和正式埋点共用 ColdArchive 槽。Inspect 逐条比对脱敏后的预期格式。
- **启动顺序**。构造埋点服务时不访问小游戏存储。授权后首次有效 Track 或在线 FlushBuffered 才读取旧队列。若平台尚未就绪而返回 IOException，本次操作拒绝接收或返回 0，StorageReadFailures 递增，下次重试。加载成功前不会用空队列覆盖旧数据。BufferedCount 只反映当前内存中的事件数。
- **离线埋点持久化**：`AnalyticsPipelineService` 订阅 `IEventBus` 的 `AppPauseEvent` 与 `AppQuitEvent`，当离线计数达到阈值（16 条）、缓冲区满或切后台/退出时自动调用 `FlushBufferToDisk()`，防止进程被杀丢漏斗数据。
- **零分配优先**：高频事件优先实现 `struct : ITypedAnalyticsEvent` 走 `Track<TEvent>(in TEvent)` 避免装箱；离线缓冲使用 `HCGF.Kernel.Collections.BoundedRingBuffer<AnalyticsEvent>` 防止断网无限吃内存。
- **账本诊断的生命周期**。开发环境的模块装配将 `QueryEconomyLedger` 绑定到主库存实例。释放 EconomyService 时只移除指向自己库存的回调。独立钱包的生命周期不得影响主游戏的 Studio 诊断。回归入口为 [Summit](../../Samples/Verification/OrbitMergeFlagship/README.md#summit-登山与机会选择)。
- **离线恢复防作弊**：调用方从注入的可信时钟取毫秒时间，传给 DualLedgerInventoryModel。禁止直接读取系统本地时间。满额同步时保留已记录的较晚恢复起点。满额后消耗或扣回导致余额低于上限，从操作时间与原起点的较大值开始计时。回拨时不能用较早的操作时间覆盖已保存的起点。该规则不防止伪造未来时间，付费资产仍需远端权威校验。

### 在独立样本中验证恢复边界

见 [VaultLab](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/VaultLab.cs) 和[操作说明](../../Samples/Verification/OrbitMergeFlagship/README.md#vault-双账本与离线恢复)。组合根为演示创建独立账号、内存存储和 ShardedSaveService。先配置 RegenResourceConfig 和动态上限，首次 SyncOfflineRegen 建立起点，提交 HotProgress。之后用同一时间快照调用 TrySpendBundle，会先按预计恢复额检查可支付性，失败不会部分扣除。读取 GetBalance 仅返回已落入模型的余额。恢复时调用 SyncOfflineRegen 并提交后再刷新界面。

Vault 使用手动毫秒值复现边界，Reload 只重载内存档。游戏实际接入时应在每次创建模型时重新配置恢复规则，登录后加载对应账号存档，时间可信后处理恢复，并检查提交结果。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在业务层直接拼接/修改余额而不经过 `ISaveBatch` + `ILocalClaimLedger` → ✅ 本地发奖必走 `BeginBatch(HotProgress)` + `TryReserveOnce` + `PrepareGrantLocal`。
- ❌ 在业务代码里硬编码零散埋点字符串或上报用户明文 Token/手机号/Receipt → ✅ 统一定义强类型 `ITypedAnalyticsEvent` 结构体，并依赖管线 PII 脱敏。
- ❌ 绕过 `IAnalytics` 直接调用三方 SDK 上报 → ✅ 会绕开 Fail-Closed 隐私门控导致合规审核被拒。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| 埋点全部未送达 Sink，`DeliveredEventCount == 0` | `IPrivacy` 未注册或 `AllowsThirdPartySdks == false` | 确认已通过合规授权流程（`ConsentState.Granted*`） |
| `RejectedSchemaEvents > 0` | 事件名不符合规范（空串或非法字符） | 检查事件命名，改为小写蛇形强类型事件定义 |
| `Paid` 余额在退款后需要扣回却误扣了免费币 | 发放时未正确标注 `CurrencyOrigin.Paid` | 检查 `RewardSpec` 与 `ItemAmount` 的 `CurrencyOrigin` 构造参数 |
| `OfflineRegenTracker` 体力计算异常 | 未校时或错误注入了非受信任时钟 | 联网启动时经 `BffSessionClient` 同步 `IServerTimeSyncSink` |

### 撤权与广告清理

LocalConsentService 以最近一次决策为准。存档成功事件内再次撤权，即使内层写入失败，外层完成也不能重新授权。HasUnsavedDecision 为真时仍限制 SDK，恢复存储后再次明确提交撤权。ConsentChanged 按订阅顺序隔离异常并交给 HcgfLog，监听器读取实时状态。BannerAdService 切换广告位时先隐藏旧广告，缺少新广告位不会保留旧实例。见 [ConsentLifecycleTests](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/ConsentLifecycleTests.cs)。平台广告位和 SDK 清理仍须在真机复验。

### 首次解析前撤权与恢复期间的回调

[LocalConsentService](../../Packages/com.hcgf.framework/Runtime/Privacy/LocalConsentService.cs) 在从未授权状态进入授权状态时，和授权决定一起提交新的 GrantEpoch。离线队列首行保存对应编号。加载时仅恢复当前授权期内的记录。先撤权再授权，即使期间没有创建 AnalyticsPipelineService，也不会恢复旧队列。这里保证的是拒绝回放，实际擦除仍依赖存储成功。授权保存失败时按 HasUnsavedDecision 处理，不能依赖重启后的内存限制。

接入持久队列前先加载设备偏好。自定义授权服务应同时实现 IConsentPersistenceStatus 和 IConsentChangeSource。前者提供持久的授权期编号，后者负责实时清理。仅实现 IPrivacy 无法识别首次创建管线之前的授权变化。设备偏好重置时须一并清理关联的队列，避免重用编号。开发期 hcgf.privacy.consent 桶记录升级到 schema 2，默认组合根将不含授权期的 v1 决定重置为 Unknown，重新征求授权。

Track 和 FlushBuffered 从过滤、恢复到分发期间都拒绝嵌套调用，分别返回 false 和 0。过滤器抛出取消异常时，保留磁盘源记录，重试时从头加载。回归见 [Analytics_LateResolveAfterWithdrawal 与 Analytics_NoRecursiveRestore](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/ConsentLifecycleTests.cs)。

撤权提交回调中同步重新授权，即使最终授权类型与最初相同，新的有效授权期也会触发 ConsentChanged，使内存中的旧队列失效。没有确认的授权不会单独触发授权期变更通知。
