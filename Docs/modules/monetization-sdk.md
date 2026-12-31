# 商业化与隐私合规契约（`com.hcgf.monetization` + `Runtime/Privacy`）

先区分三条路径。样本主游戏使用开发模拟广告和内购。Order Lab 可单独连接[本地 Go BFF](../../Server/hcgf-bff/internal/httpapi/router.go)验证订单和奖励恢复。实际商店、广告位及服务端凭据需按[生产发布待办](../../Samples/Verification/OrbitMergeFlagship/ReleaseGates.md)验证。用例入口见[新增广告位](../recipes/add-ad-placement.md)和[新增商品](../recipes/add-iap-product.md)。

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：隐私同意门控（`LocalConsentService`）、权益账本（`EntitlementService`）、两阶段跨桶履约（`MonetizationFulfillmentService`）、12 规则可解释广告决策 + 冻结报价（`AdPolicyPipeline` / `RewardedAdService` / `InterstitialAdService` / `BannerAdService`）、双协议族 IAP（`PurchaseService` / `PurchaseOrderProcessor`）、机会策略编排（`Opportunities`）、Editor/Dev 仿真（`Simulation`）。
- **不管什么**：不管云存档与 BFF 鉴权（归 `com.hcgf.online`）、不管货币背包实现（归 `HCGF.Economy`）、不直接引用任何第三方广告/支付 SDK（归 `com.hcgf.adapter.*`）。
- **模块与 Provider ID**（纯 C#，`noEngineReferences: true`，`autoReferenced: false`）：
  - 模块：`hcgf.monetization.core`、`hcgf.monetization.ads`、`hcgf.monetization.iap`、`hcgf.monetization.opportunities`
  - 仿真提供者（仅 `UNITY_EDITOR || DEVELOPMENT_BUILD`）：`hcgf.monetization.ads.sim`、`hcgf.monetization.iap.channel.sim`、`hcgf.monetization.iap.gateway.sim`
  - 生产提供者：`hcgf.monetization.iap.http`（校验网关），以及小游戏适配器中的 `hcgf.ads.{wechat,douyin}` / `hcgf.iap.{wechat,douyin}`（原生 App 侧按团队选用的广告聚合与商店 SDK 实现 `IAdMediationProvider` / `IPurchaseChannel`）。

## 2. 核心状态机与履约链路（Mermaid）

### 原生收据与商店确认

使用 [NativeReceiptPullPurchaseChannel](../../Packages/com.hcgf.adapter.native/Runtime/NativePlatformAdapters.cs) 的项目升级时须同时提供 `storeBridge` 和 `ackBridge`。缺任一委托时支付能力为 Disabled，直接结账返回 NotReady。仅提供购买委托的旧接入须补齐商店确认或消耗逻辑后再启用购买。商品查询委托独立可用。

商店确认失败时保留已履约订单，恢复时用原交易令牌重试确认。即使暂停新购也可保留确认委托处理存量订单。只有商店确认成功或已核实该交易已确认时才能返回成功。参见[委托回归用例](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/PaymentBridgeTests.cs)及[验收步骤](../../Samples/Verification/OrbitMergeFlagship/Validation.md#渠道与真机复验)。正式发布仍须在对应商店沙箱核验。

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

#### 非消耗品购买入口

[Orbit Merge 示例](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 下单前查询 no_ads，已有权益返回 already_owned。进入其他页面或关闭窗口不会中断已开始的结算。退款同步清除权益后可再次购买。商品与权益的对应关系由业务指定。客户端检查只能防止本机重复发起，跨设备的购买资格仍需由商店和权威后端核对。历史多笔有效订单需要分别处理，不能丢弃已支付的订单。

#### Family B 跨渠道预下单

对配置了 EntitlementID 的 NonConsumable，Go BFF 在一个 SQLite 事务内按账户和权益检查已购及待支付订单。已有权益返回 409 already_owned，独立的待支付订单返回 409 order_pending。消耗品不受此限制。跨渠道使用同一个账户作用域才共享检查。旧数据库的历史重复订单仍须分别对账。

[HTTP 网关](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs) 默认每次调用生成一个请求键，网络层重试沿用此键。直接调用网关跨进程恢复时须先保存请求键，使用显式键重载。标准 PurchaseAsync 已在预下单前把账号、商品、渠道和请求键写入商业账本 Created。相同账号、商品和渠道再次主动购买时复用该键，收到有效预订后将请求记录原子替换为服务器订单号及 Dispatched 状态，再启动渠道。响应丢失或格式无效时保留请求键，后台 RecoverPendingAsync 返回 checkout_retry_required，等待用户主动续购。自定义 IPurchaseVerificationGateway 必须接收并复用 idempotencyKey。相同账户、键、渠道和商品重放返回订单的当前状态，只有 PENDING 可进入结账。已支付或已取消的历史响应不能再次拉起商店。网关将已购与待支付冲突分别返回给调用方。

已向推送渠道派发后，桥接失败只表示结果待确认。继续保留订单并通过 RecoverPendingAsync 查单，直到服务端确认成交或取消。收据渠道恢复时，只有未派发的 IntentPersisted 且没有凭据才可自动关闭。已派发但缺少凭据的订单返回 receipt_required，需要向商店找回收据，迁移仍会被阻止。

收到 order_pending 后先查原单。网络超时、关窗或设备离线不能证明支付失败。待支付记录不会自动过期，需在服务端核实渠道终态后通过可信回调确认或取消。取消未付款订单不扣款，撤销最后一笔已付款权益后才允许新购。没有渠道对账或取消回调时可能长期阻塞新购，发布前须接入。演示见 [Order Lab](../../Samples/Verification/OrbitMergeFlagship/README.md#order-lab-验单与补单)。

#### 订单入账边界

两种支付协议都要求验单端在返回 PAID 前，由订单事务完成 Authoritative 项入账。VerifiedOrderGrant 保留冻结清单，客户端只将 Local 项交给履约服务。通用奖励接口拒绝操作号或来源以 `iap:` 开头的请求。商品混合两类奖励时，权威项以原订单查单核对，本地项按原单防重。自定义验单网关须遵循相同契约。服务端钱包溢出返回 409 wallet_overflow 时，客户端保留收据和订单等待恢复，腾出余额空间后用原单重试。

PurchaseService 把原会话快照和实时会话交给订单处理器。权益通知中切号时停止后续发奖和确认，返回 OwnerChanged。切回原账号后装载原存档，调用 RecoverPendingAsync。参见[客户端回归](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/OrderRegressionTests.cs)和[服务端重放与退款测试](../../Server/hcgf-bff/internal/store/order_settlement_test.go)。

#### 礼包清单与旧订单升级

[Go 商品配置](../../Server/hcgf-bff/internal/store/store.go)会拒绝字段类型错误和包含无效奖励项的礼包。每项需要非空 itemId、正整数 amount。origin 可为 Paid 或 Free，authority 可为 Local 或 Authoritative，省略时分别使用 Paid、Local。更新失败时保留原目录。仅发权益的商品可以不填奖励。上线前用实际配置跑一遍导入，排除曾经被静默跳过的条目。

**退款与原单一致性**　[迁移 0007](../../Server/hcgf-bff/migrations/0007_revocation_order.sql) 为按原单核对撤销记录增加索引。升级前对一致性备份执行 `sqlite3 -readonly -bail backup.db < Tools/Verification/orbit-refund-state.sql`。预期无输出。[检查脚本](../../Tools/Verification/orbit-refund-state.sql) 只报表名和快照内行号。命中时暂停相关订单处理，核对原始成交记录、渠道退款流水、钱包和权益账本。在隔离库恢复并验证后再切换。缺失的撤销不能凭当前商品表补造，空权益字段也可能表示仍有另一笔有效购买。

**订单终态写入失败**　[订单处理器](../../Packages/com.hcgf.monetization/Runtime/Purchases/Pipeline/PurchaseOrderProcessor.cs)在商店确认成功或验单被拒绝后，先复制订单，在商业账本事务中提交终态。提交失败时返回 `PendingRecovery`、存储错误和原订单号。完成记录提交成功后才能上报收入。终态未写入时，已履约订单仍处于 Fulfilled，重试只补商店确认。已拒绝订单保留原待验状态，重试用原编号再次查单。存储结果不确定时应先按[存档恢复](save-and-data.md)解决待确认帧，禁止重新下单。渠道接入须验证对已确认或已消耗凭证的重试处理。确认次数不等于发货次数。

**未支付取消和已支付退款**　两个权益查询接口的 `revocations[].orderStatus` 来自同一读事务中的原单。支付回调接口 `/v1/iap/refund` 的旧响应 `status=refunded` 仅表示请求已受理，不能据此判定已扣款。查单或同步时以订单终态为准。

- `CANCELLED` 只使用推送订单的服务端编号。客户端通过 `EntitlementRevocationContext.UnpaidCancellation` 处理。已核实未付款的订单结束等待，保留权益与钱包，跳过退款回调。历史客户端误记为 Refunded 的未验单推送记录可在同步时更正。缺失的本地订单不补造。
- `REFUNDED` 继续按成交快照和撤销编号处理。没有本地扣回明细也可能是已付款退款，不能从金额、权益或空列表推断订单状态。
- 如果取消事件携带客户订单号、权益或扣回明细，或本地已有验单与履约证据，停止本次同步并核对原单。未知终态也拒绝处理。已成功处理的前序事件可安全重放。
- 标准 PurchaseService 在同步请求期间发生购买或恢复时，拒绝使用旧快照，返回 PendingRecovery(Busy)，调用方应重新拉取。自定义购买服务需自行串行化同步与购买。客户端要求返回 orderStatus 和同事务的 entitlements 数组。缺失、类型不符或状态未知时停止同步。退款后已复购同名权益时，保留当前权益，旧订单仍按原编号扣回本地付费项并记防重。示例见 [Order Lab](../../Samples/Verification/OrbitMergeFlagship/README.md#order-lab-验单与补单)。

只有 PENDING 可以取消，只有 PAID 可以扣回。遇到未知状态或原单已有撤销却恢复为 PAID 时，退款请求返回 503。撤销同步按订单首条事件核对同账号原单和终态，缺单、错账号、终态冲突或撤销权益不符时，权益与商业状态接口都返回 storage_unavailable。客户端保留本地账本，修复后重试。[迁移 0008](../../Server/hcgf-bff/migrations/0008_order_scope.sql) 增加账号范围索引。同步还会从订单反查撤销事件，避免撤销记录全部丢失时返回空列表。订单查询、同键预下单、回执重试和支付推送都在读取订单时核对状态与撤销记录。若取消后订单异常回退到 PENDING，迟到推送返回 503，不发奖。恢复取消状态及原始事件后重放应仍为 CANCELLED。对照检查仍有必要，订单与事件同时丢失或同时被改成另一组合理值时只能依靠外部流水发现。

[迁移 0006](../../Server/hcgf-bff/migrations/0006_frozen_grants.sql) 在 iap_orders 增加 grant_count。升级前备份并核对历史订单，停用仍会写入旧格式的进程。已有清单从原 JSON 回填项数。旧单无清单且项数为 NULL 时兼容历史单项字段。新单在写入清单时同时写项数。读取时核对首项、项数和逐项字段。[订单服务](../../Server/hcgf-bff/internal/store/sqlite_store.go)遇到异常会停止本次发放、扣回或撤销同步，HTTP 503 storage_unavailable。客户端保留待处理订单与权益，服务端核对原交易快照后再用同一订单、收据或撤销编号重试。

项数检查无法识别同项数且字段仍合法的所有内容变化，也无法补回升级前已丢失的奖励。历史空串可能与早期单项格式相同。迁移时已损坏的文档可能留下无效计数。恢复须从可信历史记录同时核实原清单、首项及项数，对照钱包、权益和交易流水核查是否已部分结算。禁止用今天的商品配置推算旧单。见[故障与升级用例](../../Server/hcgf-bff/internal/httpapi/frozen_grants_test.go)。

#### 余额与权益的读取失败

Go BFF 在同一个 SQLite 读事务中加载权益和撤销记录。查询、扫描或迭代失败时，`/v1/account/entitlements` 和 `/v1/monetization/state` 返回 503 `storage_unavailable`，不返回部分结果。`/v1/wallet/{itemId}` 对不存在的货币返回 0，对存储读取失败返回 503。客户端保留本地订单、权益和余额，恢复后重新同步。每次请求只读一种货币，两次请求之间可能发生交易。

单笔发奖、验单、推送确认或游客合并使任一货币超过 Int64 上限时，服务端返回 409 `wallet_overflow` 并回滚整笔事务。处理时先检查余额上限和交易明细，不要把 409 当成成功重放。

#### 游客迁移后的交易恢复

接入本地存档时，GuestAccountMigrationService 会先读取游客商业账本。未决预订、交易、未确认发货均会在调用远端前返回 PendingRecovery(order_pending)，回执为待处理编号。切回游客并加载存档后，按状态主动续购、恢复查单或同步取消。核实全部终态后切回目标会话并沿用原迁移编号重试。已取消的历史记录保留原账号信息，同步重放跳过已确认取消，不会阻塞后续独立退款。仅调用底层 HTTP 迁移接口无法检查本机账本。对照[真实 Go 回环测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/OrderRegressionTests.cs)。

[Go 参考实现](../../Server/hcgf-bff/internal/store/sqlite_store.go)在调用验单或验奖回调之前检查游客是否已迁移，并在写事务内复核，避免验证期间迁移后把奖励发回旧账号。仅旧账号返回 409 guest_already_migrated。新预下单返回 Rejected(OwnerChanged)，已有收据、轮询和权威奖励返回 PendingRecovery(OwnerChanged)。RecoverPendingAsync 收到该信号时停止本轮恢复，不取消订单，不继续处理旧账号的本地奖励。存储故障时轮询返回 503，其他活跃账号查询不属于自己的订单仍返回 404。

两笔独立订单若在合并后共用本地发奖或扣回编号，可能造成少发奖励或退款串单。服务端保留历史订单参与检查，包含已退款和取消的订单。客户端订单号和服务端订单号共同用于本地履约，预下单幂等键独立检查。空客户端编号不参与比较，订单仍以服务端编号识别。见[冲突与兼容用例](../../Server/hcgf-bff/internal/httpapi/migration_orders_test.go)。

遇到冲突先停止迁移，分别在原账号查询订单，保留两边的购买凭据、存档、退款记录和钱包。核实渠道原单及本地领取账本，未经对账不得直接修改订单号、重发奖励或切换到其他目标。两边已存在相同编号的历史账本不会自动修复。需要离线对账的情况交由业务服务处理，确认一致后再按原账号和迁移编号复验。

上线前应先部署能识别迁移错误的客户端，再启用新的迁移流程。旧客户端可能把 409 当成订单终止。目标账号应按原订单号查单并核对本地领取记录，禁止自动转绑来源不明的凭据。服务端转移不会自动修复设备已有的商业账本冲突。真实商店的晚到回执、退款和跨设备对账仍需渠道复验。

#### 多进程订单重放

多个本机 Go 进程共用同一 SQLite WAL 数据库时，进程内互斥锁不能串行化其他进程的订单写入。验单落库、预下单、推送和退款事务通过不匹配任何行的 UPDATE 先取得写锁，再读订单和资格。外部验签在写事务前进行。验签结束后再次核对账号、回执、商品和客户端订单号，避免并发验单重复记账。查单和权益读取仍用只读路径。

从仓库根执行 `node --test Tools/Verification/orbit-bff.test.cjs`。两个服务共库，按同一回执或预订键并发重放，检查钱包、撤销记录、权益和重启后的查单。不同渠道争用同一免广告权益时，只有一个预订成功。退款与推送竞争时，已支付再退款以 REFUNDED 结束，未支付先取消以 CANCELLED 结束，迟到推送不能恢复权益。测试使用开发回执与本机回调。仍需渠道验签和对账。锁等待有上限，服务不可用时保留原始操作标识并查单，不能据超时推断订单未生效。

#### 退款同步

[Order Lab 的 Sync Refunds](../../Samples/Verification/OrbitMergeFlagship/README.md#order-lab-验单与补单) 使用 `BffRevocationSyncService`。服务端从鉴权范围返回 `scopeId` 和 `revocations`。客户端校验响应范围，收据订单优先用 `clientOrderId` 对齐本地订单，推送订单使用 `orderId`。订单和权益随 CommercialLedger 一起提交，之后调用 `IEntitlementRevocationHandler`。处理失败时保留故障状态，切号时停止后续通知和剩余记录。回调执行前若进程退出，已提交的事件不会自动重发，必要状态应从持久化账本复原。

#### 订单与撤销编号兼容性

[Go 存储](../../Server/hcgf-bff/internal/store/sqlite_store.go)在验单和退款写入前按 [Unity OperationId](../../Packages/com.hcgf.framework/Kernel/IdentityTypes.cs) 检查字符和长度。见 [OpenAPI](../../Server/hcgf-bff/api/openapi.yaml)。非空 clientOrderId 最长 153 个 ASCII 字符，为本地扣回键的 `refund:` 预留 7 位。旧版未提供该字段时仍回退到服务端订单号。revocationId 长度为 1 至 160。两者都只接受大小写英文字母、数字、下划线、短横线、点和冒号。前后空白也会收到 HTTP 400。第三方原始事件号不符合要求时，在可信服务端保存与唯一内部编号的稳定映射。同一通知的所有重试都应复用该编号，避免直接截断或删字符导致两个事件共用一键。

升级前从仓库根对**单独生成、已关闭且不会再变动的 SQLite 完整备份**运行[只读检查](../../Tools/Verification/orbit-refund-keys.sql)。下例的 SNAPSHOT 为该文件的绝对路径，路径不能包含 URI 特殊字符。immutable 只能用于独立快照，不能用于正在写入或仍有未合并 WAL 的文件。

```bash
sqlite3 -readonly -bail "file:${SNAPSHOT}?immutable=1" < Tools/Verification/orbit-refund-keys.sql
sqlite3 -readonly -bail "file:${SNAPSHOT}?immutable=1" < Tools/Verification/orbit-order-collisions.sql
```

两条命令各自退出码为 0 且无输出才表示这两项检查未发现异常。首项输出表名与快照内 rowid。[订单冲突检查](../../Tools/Verification/orbit-order-collisions.sql)输出用途与快照内 rowid。订单号和客户端编号位于同一个 order 空间，预下单键单独计为 precreate。同一账号下不同订单共用同一用途的编号均需核对，包括已退款的订单。同一订单用两个相同编号只计一次。不同账号之间重号不报警，未来迁移时仍可能收到 409。检查需要支持窗口函数的 SQLite 和包含 idempotency_key 的表结构。缺列或查询失败时应先在隔离副本验证架构升级并重跑。

命中时，结合原订单、渠道回执、权益、钱包和客户端领取记录人工对账。老记录不会被自动改写，历史异常仍可能中断对应玩家的后续同步。禁止按行号直接改线上记录或改用新订单号再次发奖。修复历史映射后先在副本复验同步、重放和重新购买。

Go 针对同一订单仅同步第一条撤销事件，其他有效付费订单仍授予同一权益时，此事件不含权益名。回调可用于刷新显示。BFF 扣回服务端余额，再按原订单返回 localPaid 数组，包含 Local 且 Paid 的物品和数量。已取消且从未支付的推送订单没有扣回明细。旧服务端省略该字段时仅处理权益和订单，部署应先升级 BFF。

客户端 `MonetizationFulfillmentService.ReversePaidOrder` 在 HotProgress 内先检查原发奖键 `iap:<orderId>`。已发奖时通过 `ILocalRefundPort` 将所有付费项和 `refund:<orderId>` 同批提交。未发奖时保留两个操作键以拦截迟到发放。此后提交 CommercialLedger 的订单及权益。任一阶段失败应重新拉取退款列表。已扣回的订单重试只补齐未完成阶段。自定义本地发奖端口需同时实现 `ILocalRefundPort`。默认实现只扣到零，不产生负余额，不扣免费项。跨设备消费、负债追偿和历史数据迁移需单独验证。禁止将退款 webhook 密钥写入客户端。

### 2.2 两阶段跨桶幂等履约（`MonetizationFulfillmentService`）

订单以外的业务奖励统一调用 `FulfillRewardAsync`。混合奖励要求注入 `IPlayerSession` 和远端端口，默认模块会从容器解析。缺少必要依赖返回 Unavailable。远端先按操作号确认权威项，回到原会话后才进入下图的本地流程。切号返回 PendingRecovery，不能给新账户写入。只有当前操作能触发随附的冷却与报价回调，其他积压记录由 `ReconcileAllPending` 单独恢复。

[HTTP 履约端口](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/HttpRemoteRewardFulfillmentPort.cs) 只接受符合[回执契约](../../Server/hcgf-bff/api/openapi.yaml)的 HTTP 200。账户、操作号、来源以及每一项的顺序、物品、整数数量、来源账本和 Authoritative 标记均须匹配。newlyGranted 必须是布尔值，首次发放和已发放重放都可确认。createdAtMs 必须是整数。自定义 BFF 升级时先补齐响应字段。若响应为空、错单、缺项或仅返回 202，客户端返回 PendingRecovery(VerificationFailed)，不写本地奖励。使用原操作号和原始明细重试，避免重复远端入账。回执匹配不能代替服务端渠道验奖。

同一活动资格即使刷新凭据也必须映射到同一个服务端操作号。接入 SetRewardVerifier 时核对可信资格记录中的玩家、操作号、来源和完整奖励。若仅校验凭据有效性，不同操作号仍可能各自入账。[HTTPS 演练](../../Server/hcgf-bff/internal/httpapi/reward_eligibility_test.go)用固定资格验证首次发放、换号拒绝和跨重启读回。生产回调需要接入真实的资格来源。开发模式下未接验证器的 Resume Grant 只证明同操作号恢复。

多个 Go 进程共用同一 SQLite 文件时，同一笔奖励的并发请求可能都进入验奖回调。验奖方也要按操作号防重。写事务以 operation_id 为唯一键，只有成功插入的一方修改钱包。另一方重新核对已提交的账户、来源和有序奖励，一致时返回原记录及 newlyGranted=false，冲突时返回 409。参见[双进程回环测试](../../Tools/Verification/orbit-bff.test.cjs)。此保证仅针对同一数据库内的权威奖励，不涵盖独立数据库或第三方副作用。

调用方须持久保存操作号和原始奖励以便断点重试。Go BFF 对同一操作号校验账户、来源与规范化后的有序权威奖励列表，冲突返回 409。远端确认与本地暂存之间仍有中断窗口，本地账本无法独自恢复未暂存的内容。广告仅剩未确认报价时不能据此推断平台已验奖。[Order Lab 的 Resume Grant](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrderLab.cs) 在首次远程请求前持久化单笔操作的 v1 奖励，再用相同操作号和原始明细补发。生产项目应按账户隔离每笔记录，保留来源、奖励版本及验证所需凭据，并在重登后从未完成记录恢复。对照 [Order Lab 的 Mixed](../../Samples/Verification/OrbitMergeFlagship/README.md#order-lab-验单与补单)。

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

- **活代码调用样板**：见 `Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs`（`GrantPrivacyConsent`、`WatchRewardedDoubleCoinsAsync`、`TryInterstitialAsync`、`BuyNoAdsPackAsync`）与 `OrbitMergeLifetimeScope.cs`（`IAdContextProvider` + `IProductCatalogSource` 注册）。
- **隐私门控（Fail-Closed）**：`ConsentPrefsModel`（`SaveBucket.Prefs`，Key `hcgf.privacy.consent`）默认 `ConsentState.Unknown`；仅当 `GrantedPersonalized` 或 `GrantedNonPersonalized` 时 `AllowsThirdPartySdks == true`。
- **异步授权**。在游戏主线程调用 `EnsureConsentAsync(ct)`，将窗口生命周期令牌传入，提示桥应回到主线程。取消后即使桥返回允许，也会抛出 `OperationCanceledException`，且不保存。等待期间若调用过 `ApplyDecision`（包括显式重置为 Unknown），旧答复作废，返回当前决定。未提供桥且状态为 Unknown 时，门控保持关闭。独立样本采用[显式选择弹窗](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/PrivacyChoice.cs)，返回键不写入授权。
- **授权持久化**。使用 [LocalConsentService](../../Packages/com.hcgf.framework/Runtime/Privacy/LocalConsentService.cs) 时，撤权立即限制当前会话。存储满、写入失败、忙或提交结果不确定时，`IConsentPersistenceStatus.HasUnsavedDecision` 为真。此时停止广告与埋点，提示玩家在恢复存储后重新选择。重试前会尝试确认本次未决写入。未确认的允许操作不会打开 SDK。若未能持久化就终止进程，下次启动可能读到上次保存值，不能提示“已保存”。[样本入口](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs#L1047)通过再次打开授权窗口重试。
- **加载期间撤权**。微信和抖音的广告提供者工厂从组合根解析 `IPrivacy`。每次加载和展示前复查授权，支持 `IConsentChangeSource` 时撤权立即结束等待中的加载，重新授权也不会复用旧请求。已经调用 Show 的广告仍接收关闭结果，避免吞掉已完成的奖励。微信失败回调此时不可再加载或重试。参见[延迟回调测试](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/AdBridgeTests.cs)，SDK 替身不代表真实广告验收。
- **展示时复查**：激励广告和插屏通过常规策略检查后，`AdPresentationCoordinator` 在中断音频前和调用渠道前都检查授权。同步监听器撤回授权时，恢复音频并返回 `ConsentRequired`，不调用展示接口。中断音频时切号则不展示，恢复音频时切号则拦截旧结果。两种切号都返回 `PendingRecovery(OwnerChanged)`，不向新玩家写入旧奖励或展示频次。业务仍通过 `IAdService` 走完整策略。
- **默认 12 条插屏决策规则（按 `Order` 固定顺序输出 `AdDecisionTrace`）**：
  10 `EmergencySwitch(kill_ads)` → 20 `NetworkOnline` → 30 `PrivacyConsent` → 40 `NoAdsEntitlement` → 50 `TutorialCompleted` → 60 `MinLevel` → 70 `Reentrancy` → 80 `Cooldown` → 90 `PostRewardedCooldown` → 100 `SessionCap` → 110 `DailyCap` → 120 `ProviderReadiness`。
- **多道具冻结报价（`FrozenQuoteLedgerModel`）**：播放激励视频前锁定奖励规格与 `OperationId` 落盘，防止播放期间配置热更或重启导致发奖漂移。
- **Editor Mock 与故障注入**：Editor/Dev 默认经 `DevSimAdMediationProvider`、`DevSimPurchaseProviders` 与 `RuntimeSimulationFaultSource`（HCGF Studio → Simulation & Diagnostics）模拟无填充、掉单、延迟确认、离线、退款等场景。

### 多选一机会

`IMonetizationOpportunityService.Evaluate` 按输入顺序返回资格和原因。余额规则区分 FreeOnly 与 PaidOnly，自定义规则可继续拒绝已通过基础检查的候选项。排序与互斥由业务定义。执行前再次评估所选候选项，避免使用已失效的展示结果。直接调用 ExecuteAsync 只分派策略，不会自动执行资格规则。

[Summit](../../Samples/Verification/OrbitMergeFlagship/README.md#summit-登山与机会选择) 每段使用相同领取键，先检查是否已领，再由免费策略或货币交换策略在 HotProgress 内提交。每次 Retry 创建新的隔离账本。持久化业务应将赛季或对局标识纳入领取键。

补给区复用同一机会服务。免费与激励视频以补给领取键发奖。内购按订单 ID 发放付费宝石，成功后再以补给领取键执行 PaidOnly 兑换。两步独立提交，不能把订单 ID 当作所有选项共享的领取键。等待恢复期间锁住其他选项。此处仅演示内存模拟，线上须持久化订单与补给意图的对应关系并在重启后对账。

直接调用 `PurchaseService.PurchaseAsync`、调用机会服务或内置策略前已取消的请求返回 Cancelled，不消费余额、不发奖、不拉起渠道。交易已经开始时按下节的交易令牌处理。

## 4. 生命周期、并发与可靠性契约

- **轮询与补单**：`RecoverPendingAsync` 完成一轮检查后，仍可能有服务器明确返回 PENDING 的订单。此时处理器返回 NotReady，业务按订单账本显示等待。网络故障或回执不可信时，保留原订单并返回 PendingRecovery 与具体原因，稍后用同一账号重试。批量恢复继续检查其他订单，遇到切号立即退出。对账失败优先返回，随后是非待恢复错误，最后是首个非 NotReady 的待恢复错误。不要把一次轮询成功当作每笔交易已付款。
- **会话围栏与交易隔离**：`RewardedAdService` 与 `PurchaseService` 在进入交易后自动切换至 `MonetizationTransactionGuard.TransactionToken`（脱离调用方 UI `CancellationToken`），关闭弹窗不断单；`PurchaseOrderProcessor` 每步校验 `IsOwnerStillCurrent(ownerSnapshot)`，切号后立即返回 `PendingRecovery(ErrorCode.OwnerChanged)`，严禁错发给新账号。此外，远程配置开启 `kill_iap` 急停时仅阻断新购，仍允许 `RecoverPendingAsync` 补单。
- **双协议族差异**：
  - **Family A (`ReceiptPull`)**：Apple / Google Play — 客户端拿 `StoreToken` 调 `/v1/iap/verify-receipt`，成功后 `AcknowledgeOrConsumeAsync`。
    - **收据重试**。首次请求前持久化 `clientOrderId`，超时后沿用原值。Go BFF 为同一商店收据绑定首次账号、商品和客户端订单号。更换或清空已绑定的订单号返回 HTTP 409，避免同一笔支付生成第二个本地履约键。旧版空订单号只允许继续以空值重试。验单和查单响应不返回 `receiptToken`。参见 [Order Lab](../../Samples/Verification/OrbitMergeFlagship/README.md#order-lab-验单与补单)。
  - [HTTP 验单](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs)要求响应显式返回非空字符串 scopeId、productId、storeId、protocolFamily、orderId、status。预下单仅接受匹配本次请求的 PENDING。验收据要匹配 clientOrderId，轮询要匹配服务端 orderId。履约及 Order Lab 使用携带商品、渠道的查单重载。旧的三参数查询缺少预期商品和渠道，只适合独立状态查询。即便响应是退款或取消也先校验绑定，错单保留待恢复状态。
  - PAID 至少需要有效权益或奖励。grants 每项都要有字符串 itemId、正整数 amount、明确的 Paid/Free 及 Local/Authoritative。整包校验失败时不发放任何项，不回退到单项字段。旧版单项 grantItemId 和 grantAmount 只在没有 grants 字段时生效。升级前先检查服务端字段与 [OrderRecord](../../Server/hcgf-bff/api/openapi.yaml) 一致。MiniJsonReader 拒绝重复字段、尾随内容、非法转义与非法数字，避免歧义。
  - 本地 Go BFF 的同账号预下单重试必须保持渠道和商品一致。同渠道同账号的收据重放也必须保持商品一致。参数不一致返回 HTTP 403，客户端不得据此发奖。
  - **Family B (`OrderPrecreatePushPoll`)**：微信米大师 / 抖音 — 先 `/v1/iap/precreate` 预下单，支付后由平台 S2S 回调 `/v1/iap/webhook/push`，客户端轮询 `/v1/iap/orders/{orderId}`（`IsPendingServerPush` 返回 `PendingRecovery`）。
- **小游戏直付迁移**。微信和抖音的 SKU 都要显式填写 skuBuyQuantities，即使 SKU 本身为数字。未映射时 ResolveBuyQuantity 返回 0。平台安装器注入的渠道实现 IStoreCheckoutPreflight，PurchaseService 在预下单前检查 SKU，SDK 调用前再次检查。已付款订单的恢复不依赖当前商品映射。微信 iOS 客服转接不使用直付数量，抖音 iOS 仍禁用。详见[接入配方](../recipes/add-iap-product.md)。
- **物理边界承认**：离线时钟回拨不可仅靠客户端绝对防篡改；无凭证崩溃恢复依赖平台商店未消费订单查询或服务端补单接口。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在业务层 `using` Max/TopOn/WeChatWASM/TTSDK 或直接依赖 `HCGF.Monetization.*` 具体类 → ✅ 业务层仅注入 `HCGF.Contracts.Monetization` 中的 `IAdService`、`IPurchaseService`、`IEntitlementQuery`。
- ❌ 在同意隐私前初始化广告/归因 SDK，或绕开 `IAdPolicyRule` 强弹插屏 → ✅ 始终先检查 `IPrivacy`，插屏必走 `IAdService.Interstitial.TryShowAsync`。
- ❌ 在一次存档事务中同时提交本地软货币与远端付费货币 → ✅ 统一走 `MonetizationFulfillmentService.FulfillRewardAsync` 两阶段收敛。
- 非 Editor 且未定义 `DEVELOPMENT_BUILD` 时，Roslyn 对选中的模拟提供者报 `HCGF003`。自定义符号 `HCGF_DEV_TEST` 不能跳过检查。测试模拟渠道请使用 Editor 或 Development Build。
- `doctor --release` 预检源码目录中的显式选择与可用候选。平台桥与模拟实现同时存在时，预检通过仍须核验目标平台的非开发编译、实际渠道配置及回调。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| 广告始终 `Blocked`，Trace 显示 `PrivacyConsent` FAIL | 未授权或未调用 `IPrivacy.ApplyDecision` | 完成合规弹窗授权后调用 `StagedBootPipeline.ResumeConsentGatedStepsAsync` |
| 插屏被拦截并提示 `(default: no IAdContextProvider)` | 未在组合根注册 `IAdContextProvider` 且调用时未填等级/新手状态 | 在 `GameLifetimeScope` 注册 `IAdContextProvider` 实例 |
| Release 构建报 `HCGF003` | 选中了 `DevelopmentSimulation` 提供者 | 使用 `hcgf modules switch-provider` 切换为对应平台的 `Production` 提供者 |
| 支付成功但未发货，状态停在 `PendingRecovery` | 确认屏障未完成或 BFF 尚未收到平台 webhook | 切回前台/重进时触发 `Stage2_CommercialReady` 补单恢复流程 |

### 无后端的独立开发包

开发模拟的收据协议在商店回调时判定拒付。推送协议由模拟网关在预订时判定拒付，拒付不会启动渠道或留下可发奖的预订。渠道和网关需共享同一故障源。内存模拟网关重建后，未知预订保持待确认，不能推断默认商品。真实推送订单遇到渠道失败时仍需等服务端确认，不能仅凭客户端错误确认取消。

本地模拟商店通过 PurchaseGatewaySettings.OfflineDevelopmentCatalog 显式关闭自动添加的 BFF 商品目录和启动撤权拉取。仅在 IModuleInstallContext.IsDevelopmentBuild 为真时生效，默认关闭，显式注册的目录来源仍按原顺序执行。生产项目必须配置可信网关、凭据校验和真实撤权流程。

### 横幅退出和授权变更

展示前调用 `IAdService.Banner.TryShow`。提供者缺少 IBannerAdProvider 时返回 false。销毁服务或获得免广告权益时收起已显示的横幅。LocalConsentService 实现可选接口 IConsentChangeSource，ApplyDecision 改变当前授权后通知横幅服务。撤回立即收起，重新允许后仍需主动调用 TryShow。自定义授权服务可实现相同接口，或在撤回时显式 Hide。IsVisible 只反映提供者返回的状态，实际曝光仍需渠道确认。

[Ad Lab 操作表](../../Samples/Verification/OrbitMergeFlagship/README.md#ad-lab-广告与奖励) 使用开发模拟提供者注册的独立工厂运行，故障源与主游戏隔离。生产提供者无需注册此工厂。
