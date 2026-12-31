# 存档引擎与在线同步契约（`Runtime/Save` + `com.hcgf.online` + `Server/hcgf-bff`）

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：
  - 本地事务存档（`ShardedSaveService`）：4 桶物理分片、A/B 双槽 IEEE CRC32 自愈、模块级 `SchemaVersion` 链式迁移、未知模块 Key 原样保留（支持安全停用模块）、切号围栏与 `Indeterminate` 精准帧重放恢复。
  - 在线基础设施（`Packages/com.hcgf.online`，模块 `hcgf.online.cloud`，纯 C# `noEngineReferences: true`）：`BffSessionClient`（鉴权 + 校时）、`CloudSaveSyncService`（4 种数据权威模式 + CAS 冲突解决）、`GuestAccountMigrationService`（同平台幂等游客迁移）。
  - 参考商业后端（`Server/hcgf-bff/`）：Go + Gin + SQLite 单机参考实现，契约唯一真相源为 `Server/hcgf-bff/api/openapi.yaml`。
- **不管什么**：`com.hcgf.online` 严禁引用 `com.hcgf.monetization`；本地引擎不依赖 `Newtonsoft.Json` 或 `MemoryPack`（ADR-001）。

## 2. 四桶隔离模型与 CAS 时序（Mermaid）

| 桶（`SaveBucket`） | 归属域 | 典型 `ISaveableModel`（SaveKey） | `ResetProgress()` 是否清空 |
| :--- | :--- | :--- | :---: |
| `Prefs` (0) | **设备域** `__hcgf_device__` | `hcgf.privacy.consent`、`hcgf.audio.prefs`、`hcgf.haptics.prefs` | ❌ 永久保留（切号不丢失） |
| `HotProgress` (1) | 玩家账号域 | `hcgf.runtime.local_claim_ledger`、`hcgf.economy.inventory`、`hcgf.config.experiments`、业务主进度 | ✅ 清空 |
| `ColdArchive` (2) | 玩家账号域 | 历史统计、图鉴、低频冷数据 | ✅ 清空 |
| `CommercialLedger` (3) | 玩家账号域 | `hcgf.monetization.entitlements`、`hcgf.monetization.pending_fulfillments`、`hcgf.monetization.pending_orders`、`hcgf.monetization.frozen_quotes`、`hcgf.monetization.ad_policy_state` | ❌ 默认保留（`preserveCommercialLedger: true`） |

```mermaid
sequenceDiagram
    participant App as UseCase
    participant Save as ShardedSaveService
    participant Store as ISaveBucketStore (A/B Slots)
    App->>Save: using var batch = BeginBatch(SaveBucket.HotProgress)
    App->>Save: model.Mutate(batch, ...) -> batch.MarkDirty(model)
    App->>Save: Commit(batch)
    Save->>Store: 校验Owner/容量 -> CRC32编码 -> 写入非活动槽位(nextSlot)
    alt BucketWriteOutcome.Succeeded
        Store-->>Save: 更新 ActiveSlot/Sequence + CommittedSnapshots -> 发布 SaveBucketCommittedEvent
    else BucketWriteOutcome.Failed / 异常 / 容量不足
        Store-->>Save: 自动按 CommittedSnapshots 回滚全部脏 Model，返回 NotCommitted
    else BucketWriteOutcome.Indeterminate
        Store-->>Save: 锁定该桶并缓存 PendingFrame，返回 Indeterminate(SaveRecoveryRequired)
        App->>Save: RetryPendingRecovery() 核对或补写原帧，或显式回滚并确认
    end
```

### 小游戏同步存储

实现 ICapacityCheckedBucketStore 的存储在 WriteSlotBytes 内负责最终编码后的预算，普通存储仍由服务层预检。小游戏直接编码输入 Span，避免复制原始字节。只有实际对完整值做过相等检查的桥接才能返回 VerifiedWrite。微信的 writeVerified 在同一次 JS 调用中写入并比较宿主读回值，抖音在预算索引核销时复用完整值比较。普通 Ok 仍由存储层读回确认。同步调用和商业提交不应出现在逐帧循环中。

微信快适配的部分 SDK 版本会让 StorageSetStringSync 先更新缓存，随后排队调用 wx.setStorage。直接读取缓存可能掩盖宿主拒写。微信适配器通过官方 WX.CallJSFunctionWithReturn 调用 [WebGL 同步存储入口](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/HcgfWeChatStorage.jspre)，执行 wx.getStorageSync、wx.setStorageSync、wx.removeStorageSync。它只处理框架的 Base64 槽数据，保持原键名。旧版本已落到宿主的槽无须迁移。不要同时通过 SDK 的缓存接口读写同一槽。同步读回只能确认此时宿主可读，仍需真机强退重启验证。

微信把缺键读成空字符串。空的埋点队列也编码为空字符串，因此微信桥在宿主中用 Base64 字母表以外的单字符 `~` 保存零字节帧。读取时还原为空字符串，经 SDK 返回 JSON 字符串 `""`。缺键仍返回数字 `0`，非空帧的键和值不变。旧版已写入的空字符串沿用缺键语义。清空后仍校验读回结果，静默丢写不能当作成功。

读取只有 NotFound 视为无槽。宿主失败或缺少读取接口时抛出 IOException，阻止把已有存档当作新号。非法 Base64 作为损坏帧交给双槽解码。删除后须确认键不存在，游客迁移遇到本地 I/O 异常返回 SaveRecoveryRequired，保留迁移编号用于核对并重试。

**写入已完成但确认丢失时**，先停止对该桶的修改，保留原操作号。调用 `ISaveService.RetryPendingRecovery()`。若存储中的待确认槽与缓存逐字节相同，就确认这一帧，无须额外空间。若未落盘且原槽仍可用，就补写原帧。读写错误或发现较新序号时保留写保护。遇到其他写入者，先停止并发操作、核对账户和最新存档，避免覆盖。该检查不提供跨进程互斥。

**主动撤销**仅适用于业务已确定可以放弃的本地操作。组合根掌握的 `ShardedSaveService.RollbackPendingRecovery()` 按桶执行。若目标槽已有待确认帧，就用原活动槽内容覆盖它，原活动槽不动。首次提交没有旧槽时写入序号 0、记录数 0 的空帧。游客迁移把该标记视为空档。存储无法确认回滚会抛出 `IOException` 并保留该桶的锁，切号后调用会抛出 `InvalidOperationException`。先解决容量或读写故障再重试回滚。多个桶不会一起原子回滚。远端已发放的订单仍须按原编号对账，禁止靠本地回滚重新领取。

[MiniGameSyncBucketStore](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs) 在写入前按 ASCII 键长加 4 × ceil(原始字节数 / 3) 计算 Base64 槽位用量。超出已知剩余容量或单槽超过 10 MiB 时返回 BucketWriteOutcome.CapacityExceeded，首次提交按 StorageCapacityExceeded 回滚。预检不假定覆盖前可以释放旧槽，剩余空间紧张时可能保守拒绝覆盖。容量未知时仍需验证写入。宿主报成功但读回缺失、出错或与写入不符时，结果为 Indeterminate。重试成功前保留原帧和写保护。

[Host Slots 操作步骤](../../Samples/Verification/OrbitMergeFlagship/README.md#host-slots-平台双槽读写) 展示新建模型和跨启动的读回。微信同步键值剩余空间与 SDK 文件缓存分别核对。抖音 PlayerPrefs 桥以持久化索引在多个账号、桶和槽之间共享 10 MiB 预算，计入 ASCII 槽键、Base64 值和索引。新增或扩容先预留并回读索引，缩容和删除先核实数据，重启或写入结果不明时按实际槽位核销未兑现的预留。要求单写入者，禁止单独清除索引。预算只统计通过此桥写入的槽，不含 SDK 缓存及平台开销，总占用仍需真机实测。

## 3. 黄金样板指针与在线权威模式

- **活代码样板**：`Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs` 中的 `OrbitMergeSaveModel`（`SaveBinaryIO` 零分配读写 + `ILocalClaimLedger.TryReserveOnce` 同桶原子防重）。
- **4 种云存档权威模式（`DataAuthorityMode`）**：
  - `ModeA_PureOffline`：纯本地，不访问云端。Push 的 `offline_noop` 只返回当前账号、所请求桶的已知版本，未读过该桶或尚未登录时返回 0。该结果不代表已上传，也不会推进版本。`LastKnownServerVersion` 仅对应 HotProgress。
  - `ModeB_LocalFirstCloudProgress`：本地优先，异步上传/拉取进度快照。
  - `ModeC_HybridAuthoritative`：按桶隔离 CAS（`IBucketedCloudSaveTransport`），进度本地可写，商业/付费由服务端权威。
  - `ModeD_ServerAuthoritative`：需携带 `serverAuthorityToken` 的服务端权威写入。部署时在 [Go 路由](../../Server/hcgf-bff/internal/httpapi/router.go) 的 `RouterConfig.SaveAuthorityVerifier` 注入业务校验器，绑定已认证账号、规范化桶名、预期版本、完整载荷和凭证。启用后所有 POST/PUT 存档请求都必须提供有效凭证，校验通过仍要执行 CAS。客户端不能写 CommercialLedger。
  - 默认 Go 启动程序未配置签发和校验服务，支持普通进度 CAS，带权威请求头一律返回 403。它**不能部署为 Mode D 服务**。只改客户端 Mode 无法限制其他客户端普通写入。正向校验示例见 [TestSaveAuthorityBoundWrite](../../Server/hcgf-bff/internal/httpapi/router_test.go)，其中固定字符串仅用于测试。生产须从受信服务获取与本次写入绑定的凭证，不可将签发密钥放在客户端。
- **CAS 冲突处理**。同一个 [CloudSaveSyncService](../../Packages/com.hcgf.online/Runtime/CloudSave/CloudSaveSyncService.cs) 对同账号、同桶只允许一个在途读写，其余返回 busy。调用方应等待当前操作完成。并发设备各有自己的版本缓存。两个本地 Go 进程共用同一 SQLite 文件时，[存储层](../../Server/hcgf-bff/internal/store/sqlite_store.go)用条件插入或更新作为事务首句，版本不匹配时在同一事务读回当前记录并返回 409。迁移失效的游客仍回滚写入。参见[双进程 PUT/POST 回归](../../Tools/Verification/orbit-bff.test.cjs)。数据库不可用或锁等待超时仍属于服务错误，客户端不能当成版本冲突处理。
  - 默认 KeepRemote 收到 409 后只更新观察到的版本。重复 Push 仍拒绝，直到成功 Pull 对应桶。调用方须校验并合并拉取的内容再提交，成功拉取本身不会合并业务数据。LastConflictRemoteDocument 只对发生冲突的会话可见。切号时丢弃旧的拉取结果，写入响应遇到切号按 PendingRecovery 处理。
  - 仅在业务明确允许本地覆盖时传 PreferLocalOverwrite。冲突后最多额外写一次，若再次冲突，保留最新远端文档。Mode D 不自动重试。跨桶请求或 Mode D 写入要求 IBucketedCloudSaveTransport，防止旧传输把其他桶写入 HotProgress 或丢弃权威令牌。实际令牌校验需服务端实现。
  - [Save Lab 的 Race](../../Samples/Verification/OrbitMergeFlagship/README.md#race-双客户端存档冲突) 演示永久解锁项的集合合并。不要把这种规则用于金币、体力、付费道具或商业履约。
- **拉取后保护本地和远端**。Pull 成功会更新本地已知版本。若在校验快照、提交本地存档或等待 UI 时中断，不应直接继续上传。参见 [Restore Board](../../Samples/Verification/OrbitMergeFlagship/README.md#跨设备恢复合成棋盘)，先锁住上传，校验确定性布局和 HotProgress 序号，只允许空棋盘恢复或同一棋盘确认版本。用 ISaveBatch 只写棋盘模型，提交成功后替换内存棋盘。旧统计摘要不能还原棋盘，保留原档等待迁移。

- **Go BFF 核心端点与客户端传输约定（见 `Server/hcgf-bff/api/openapi.yaml` 与 `HttpCloudSaveTransport.cs`）**：
  - `GET /healthz`、`POST /v1/auth/session`、`GET|PUT|POST /v1/save`、`GET /v1/wallet/{itemId}`、`POST /v1/account/migrate-guest`（严禁跨平台迁移，403）、`POST /v1/iap/{verify-receipt,precreate,webhook/push,refund}`、`GET /v1/iap/orders/{orderId}`。
  - [SQLite 会话](../../Server/hcgf-bff/internal/store/sqlite_store.go) 从签发时起满 24 小时失效。每次成功签发在同一事务中回收最早的至多 64 条过期记录，包括因请求超时从未交付的会话。其他有效设备不受影响。未再次登录时没有后台清理，过期令牌仍会被拒绝。升级由 [0005](../../Server/hcgf-bff/migrations/0005_session_expiry.sql) 为创建时间增加索引。大库上线前须预留首次建索引的时间与磁盘空间。
  - [BffSessionClient](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) 在首次认证及 401 刷新时要求响应提供非空字符串 `token`，且字符串 `scopeId` 与请求按序数相等。调用 PostAuthenticatedAsync 时只向 extraHeaders 传入本次操作的附加数据，例如 X-Server-Authority-Token。客户端在等待登录之前复制这些值，401 重试只更新会话凭据。Authorization 由客户端独占，调用方传入任何大小写形式时直接返回状态码 0 和 reserved_authorization_header，不发起登录或上传。身份映射改变时应先走显式切号流程。取消后迟到的认证响应不会填充缓存。自定义 BFF 和测试桩必须提供这两个字段。
  - [HttpCloudSaveTransport](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs) 校验读取、409 冲突文档和成功回执中的作用域、桶、非负整数版本及字符串载荷。旧协议省略桶仅适用于 HotProgress。写入成功必须回显同一载荷，版本为期望值加一。回执校验失败时远端可能已提交，应重新读取并比对，禁止直接覆盖。此处不校验业务快照内容。
  - Go 的 PUT 与 POST /v1/save 共用写入约束。显式提供非负整数 `expectedVersion` 和字符串 `payloadBase64`。缺失、null 或负版本返回 400，不推进版本。首次写入显式传 0，空字符串仍可写入。省略零值的序列化器需调整。客户端遇到 400 先修正请求，只有 409 才按远端版本处理冲突。旧版误写的空档仍需从有效副本恢复。
  - Go 的 `Repository.GetSave` 和 `GetSaveBucket` 返回记录、是否存在、错误三个值。自定义仓库需同步调整。仅缺记录返回版本 0，数据库读取失败返回 HTTP 503，禁止按新玩家处理。空桶写入冲突的 remote 仍携带账号和桶。
  - `HttpCloudSaveTransport` 拉取非 `HotProgress` 桶使用 `GET /v1/save?bucket=<Bucket>`，写入统一走 `POST /v1/save`（兼容小游戏 HTTP 限制，请求体含 `bucket`/`expectedVersion`/`payloadBase64`，`ModeD` 附加请求头 `X-Server-Authority-Token`）。UnityHttpService 与 Authorization 同样限制该请求头的目标来源。游客迁移时同步携带 `fromGuestToken`。

## 4. 生命周期、并发与升级契约

- **禁止嵌套/并发 Batch**：同一时刻仅允许一个 `ActiveBatch`；离开 `using` 块未调用 `Commit` 会自动按 `CommittedSnapshots` 回滚内存状态。
- **幂等提交**。带操作号的 `IGameSave.Commit` 仅支持 `HotProgress`，其他桶返回 `InvalidArgument`。缺少 `ILocalClaimLedger` 时返回 `NotReady`，两种情况均不执行编辑回调。钱包同样要求带操作号的调用配置领取账本。写入结果不明时，使用相同操作号重试。存档与钱包会先恢复待确认帧，再判断是否已领取。未确认前，内存中的领取记录不能作为成功凭据。
- **高频合并刷盘**。使用 `SaveFlushMode.Coalesced` 调用 `IGameSave.Update` 或 `Commit` 时，成功只表示内存事务已提交。所有脏模型完成序列化后才更新快照。序列化抛错时，整个批次连同领取记录回滚，保留之前尚未刷盘的进度。默认组合根每 3 秒尝试刷盘，暂停、退出、关闭、同桶立即提交或显式 `FlushPending()` 也会触发写入。`CommercialLedger` 始终立即落盘。
- **切号与登出**。内置 `PlayerSessionService` 在切换账号、同号重登或登出前，先以旧身份刷盘。若有待刷进度且批次仍在编辑，或写入未确认，切换会抛出 `InvalidOperationException`，原会话、作用域和待刷进度保留。结束批次或排除存储故障后重试切换。自定义 `IPlayerSession` 应在改变身份前完成恢复和刷盘。重新加载时引擎也会检查待刷进度，拒绝覆盖无法写入的旧档。回归见[存档事务测试](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/SaveTransactionTests.cs)和[钱包恢复测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/WalletRecoveryTests.cs)。
- **离线/实时存档检查器（`SaveBucketInspector`）**：可在 Unity `HCGF -> Studio -> Open Save Inspector`（或无头命令行 `hcgf save inspect <path>`）直接查看四桶 `.hcgf` 文件的 CRC32 校验、序号、各 `SaveKey` 的 `SchemaVersion` 与载荷，支持改版本/载荷重算 CRC32、JSON 快照导入导出与一键备份。
- **单向 Schema 迁移**。拒绝降级。旧版本按 `(SaveKey, FromVersion)` 串联执行 `ISaveMigrator`，每步都须前进。仅当该键没有注册任何外部迁移器时，生成的模型才能用 `OnMigrate` 直接升级。旧版无边界 `[HcgfSaveStruct]` 需显式迁移，详见[迁移步骤](../recipes/migrate-save-schema.md)。
- **存档 Schema 锁同步**：任何 `ISaveableModel` 新增或变更 `SchemaVersion` 后，须运行 `hcgf lock --generate` 更新 `ProjectSettings/HCGF/hcgf-lock.json` 的 `saveSchemas`。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在 `BeginBatch` 外直接修改 `ISaveableModel` 可持久化字段 → ✅ 一切修改必须接收 `ISaveBatch` 并先校验 `batch.Bucket` 再 `batch.MarkDirty(this)`。
- ❌ 在业务代码里手写 `File.WriteAllText` / `PlayerPrefs` 存进度或商业账本 → ✅ 统一实现 `ISaveableModel` 走 `ShardedSaveService`（小游戏同步文件 API 会崩）。
- ❌ 跨平台执行游客账号迁移（如 Android 游客迁到 iOS） → ✅ 仅支持同平台幂等迁移（由 `migrationId` 防重，跨平台 BFF 返回 403）。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| `Bucket '...' has an indeterminate commit awaiting RetryPendingRecovery` | 上次写入返回 `Indeterminate` 触发写保护锁 | 优先调用 `RetryPendingRecovery()`。明确放弃该操作时才由存档管理层调用 `RollbackPendingRecovery()`，失败时保留写保护 |
| `Missing ISaveMigrator for '...' from vN towards vM` | 外部迁移链缺步，或模型钩子未处理旧版本 | 补全迁移链。未注册外部迁移器时，检查 `OnMigrate` 能否处理该版本（详见[迁移步骤](../recipes/migrate-save-schema.md)） |
| `Commit` 返回 `ErrorCode.StorageCapacityExceeded` | 小游戏 10MB 配额不足或故障模拟开启了 `StorageCapacity.Full` | 清理 `ColdArchive`/缓存或关闭 Simulation Center 容量故障 |
| BFF `PUT /v1/save` 返回 `409 version_conflict` | 本地持有的 `expectedVersion` 落后于远端 | 读取 `LastConflictRemoteDocument` 按策略合并后以新版本号重试 |

### 未配置 BFF 地址

使用 HTTP 提供者时，在组合根通过 NetworkRuntimeSettings.BaseOriginUrl 指定服务地址。未配置时，UnityHttpService 对非空相对路径返回状态码 0 和 `base_origin_missing`，不访问网络、不重试。鉴权返回 NetworkUnavailable，校时无结果，云档读取失败应保留本地进度。取消请求仍抛出 OperationCanceledException。显式的公共 HTTPS 地址仍可访问，未绑定来源时不附加默认凭据。服务可达性和凭据有效性须另行联调。

### Go 持久库环境隔离

参考服务启动时，HCGF_ALLOW_INSECURE_DEV_AUTH=true 选择 development，其余配置选择 production。使用 HCGF_SQLITE_PATH 时，[OpenBFFSQLite](../../Server/hcgf-bff/internal/store/sqlite_store.go) 在迁移和监听前检查 SQLite 文件头 application_id。空库首次启动写入 HCGD（开发）或 HCGP（正式）。环境不同或其他非零标记一律拒绝，文件改名不会改变归属。不要让不同环境共享目录、数据库、备份或凭据。标记用于防止误配，不能替代文件访问控制、平台身份校验和支付验签。

升级已有未标记库时，先停掉访问它的所有旧进程，核对来源并创建一致性备份。在备份副本演练以下步骤。

1. 确定原有环境，保持鉴权模式不变。只给升级进程设置一次 `HCGF_ADOPT_LEGACY_SQLITE=development` 或 `HCGF_ADOPT_LEGACY_SQLITE=production`。只有已记录 0001_init.sql 的旧 HCGF 库才允许声明。该声明由操作人员负责，库内无法证明旧数据来自何处。
2. 核对原存档版本、订单和钱包，移除声明，按同一模式重新启动。旧版本服务不认识标记，禁止新旧混跑。失败时检查日志和备份，不能清除标记或用另一环境接管。
3. 来源不明、开发正式混用或无法核对的库应保持隔离。开发测试直接另建空库。生产恢复需从可信备份和权威账本对账。不要将开发库声明为正式库。

[路由构造](../../Server/hcgf-bff/internal/httpapi/router.go)时，NewRouterWithConfig 通过 BindRouterMode 固定存储实例的环境。OpenBFFSQLite 在打开文件时已确定环境，内存库在首次构造路由时确定。多个路由共享会话和验单策略，只可绑定相同模式。配置冲突会在构造期 panic，防止服务带有错误的验单策略继续启动。不要捕获后降级运行。切换环境时需停止原服务并使用独立存储。NewRouter 是开发测试快捷入口，会开启开发身份和未接验证器时的模拟发放。正式服务使用 NewRouterWithConfig，保持 AllowInsecureDevAuth 关闭。参见[内存与文件双向回归](../../Server/hcgf-bff/internal/httpapi/router_mode_test.go)。

只用内存启动时无跨进程持久化。自行嵌入存储时，低层 NewSQLiteStore 不区分环境，持久化服务须使用 OpenBFFSQLite 或提供等效隔离。

### 并发会话刷新

Go 参考实现的内部 Repository.ResolveSession 返回 (string, error)。自定义仓储仅在令牌不存在或过期时返回 ErrNotFound。会话查询或签发遇到存储故障时，HTTP 返回 503 storage_unavailable，客户端保留当前令牌与本地进度。登录参数不合法返回 400，令牌无效或过期仍按 401 处理。游客证明查库失败也返回 503，避免触发游客重登。退款按 Bearer 补全账号时遇到存储故障应停止处理，恢复后沿用原撤销编号重试。

复验时运行 `./Tools/Scripts/run_unity_tests.sh sample`。隔离测试 LocalGoBff_SessionStorageOutage_RetainsTokenAndSave 临时重命名测试库的 sessions 表，确认已登录账号读写均返回 503，恢复后原令牌读回 v1 且数据库只签发一次。不要对运行中的业务库执行故障注入。若请求响应丢失，仍需先读回版本和内容再决定是否重写。

BffSessionClient 对同一 scope 的缓存检查、失效判断和鉴权任务登记使用同一把短锁。网络调用、凭据回调和唤醒等待者均在锁外。迟到的 401 只能移除本次请求所用的旧 token。独立测试分别用三个过期请求和 48 个并发冷启动读取验证请求合并与作用域隔离。日志不得打印 token 或原始凭据。

### 读取失败和回退的处理

参见 [Save Lab](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/SaveLab.cs)。[样本组合根](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 通过 ISaveLab 工厂提供独立的测试会话、存储和存档服务工厂。正式游戏从容器注入 ISaveService。

- 任意非空槽的帧校验失败都会置位 ShardedSaveService.LastLoadHadCorruption。用 GetSequence 区分退回另一个有效帧和没有可用帧。回退后不会立即覆写损坏的槽，下一次成功提交才替换它。
- 迁移的 ToVersion 必须高于当前版本且不能越过运行时版本。缺少迁移器、越界或反序列化异常时加载抛错，IsLoaded 保持 false，清除未完成加载的内存模型。禁止在此时用默认值覆盖已有存档。纠正迁移链并成功重新加载后再写入。
- 实际返回 Indeterminate 的存储可能已经写入。先 RetryPendingRecovery，避免对同一业务操作重复加分。Save Lab 的 Unsure 用内存存储模拟已写入但结果不确定的分支。

### BFF 校时与乱序响应

组合根装配 `hcgf.online.bff.http` 时，将同一容器的 `ITrustedClock` 作为校时接收端。业务调用 `IBffHttpClient.FetchServerTimeUtcMsAsync(ct)`。成功时由客户端向时钟应用服务器锚点，业务不要再应用一次。核心时钟默认没有主动拉取委托，单独调用 `RefreshServerAnchorAsync` 不会发起 BFF 请求。

Go 的 `GET /v1/time` 返回 `Cache-Control: no-store`。在同一个带时钟接收端的 BffSessionClient 内，较新请求已成功应用后，先发后到的旧请求返回 null。失败、非正时间和已取消的请求均不更新锚点，调用方需处理取消。此机制防止本地响应乱序，不能证明服务器本身的时间正确。示例见 [Debug Lab](../../Samples/Verification/OrbitMergeFlagship/README.md)。

设备授权使用 v2 格式。开发设备上不含授权期的 v1 记录读作 Unknown，需重新选择。其他偏好和玩家进度保留。

### 游客迁移的顺序与恢复

提供本地存储时先检查游客商业帧。未决订单会在远端迁移前返回 `PendingRecovery(order_pending)`。应切回游客完成订单，并按原迁移编号重试。

- 调用方先冻结游客写入、提交未落盘内容，记住原作用域，再切换到已认证目标会话。开始前处理 pending recovery。传入稳定的 migrationId，断线后沿用同一编号和同一对账号。GameId 和 PlatformKey 必须一致。
- 无论是否复制本地桶，都要在已认证目标会话中调用迁移。除 ModeA 外先确认远端成功，再检查会话代次并复制本地桶。服务端拒绝时不写目标本地档。若远端已经完成且发生切号、取消或本地写失败，重新进入正确账号后按原编号重试。远端和本地没有跨存储事务。
- 已存在的目标进度优先，迁移不会合并两份进度。Prefs 仍由设备共享。缺少有效副本的损坏桶和不一致的非空游客商业账本进入待恢复状态，保留游客数据，需恢复存档或对账。核实目标可加载后再清理游客本地桶。商业记录需要独立的权威校验，不能仅依据客户端复制结果发放权益。
- 先升级 Go 服务或自建后端，再更新客户端。成功回执必须包含字符串 `status=migrated`、`migrationId`、`fromGuestScopeId` 和 `toAuthScopeId`，后三项须逐一匹配请求和目标身份。空响应、旧协议或错配返回 PendingRecovery，保留本地游客档，修复后按原编号重放。游客证明过期时仅对明确的 `401 guest_session_proof_required` 刷新游客凭证一次。真实身份源必须能为原游客重新提供有效凭证。
- 完成迁移的游客作用域不可再写入云档，也不可用作新迁移的目标。旧客户端即使使用版本 0 也会收到 `409 guest_already_migrated`，客户端应切回正确账号（OwnerChanged），禁止用覆盖策略重试。
- 迁移完成后，旧会话仍可证明游客身份并重放同一次迁移。旧账号不能再预下单、验单、发放权威奖励或轮询订单。Go 返回 409 guest_already_migrated。订单、权益、撤销记录和钱包随迁移转至目标账号。已预下单的支付回调仍按订单号处理，发给数据库中的当前持有人。旧客户端需停止商业写入并切回正确账号，不能仅更换操作号。参见[订单恢复](monetization-sdk.md#游客迁移后的交易恢复)。
- 合并前，Go 在同一写事务中核对双方订单编号。任一账号的非空 clientOrderId 与另一方 clientOrderId 或服务端 orderId 相同，或双方使用相同的非空预下单幂等键，均返回 409 operation_owner_conflict，原账号和迁移编号保持可用。此错误也可能表示迁移编号已绑定其他账号。客户端收到 Rejected / VerificationFailed 时应保留原始账号对和订单，按服务端记录对账。不能靠更换迁移编号消除订单冲突。参见[商业账本处理](monetization-sdk.md#游客迁移后的交易恢复)。
- Go 记录迁移编号及原始来源和目标。异账号复用编号返回 409。同编号且同来源、同目标的请求返回成功，不重复转移。SQLite 在同一事务内先按编号条件插入，再检查迁移资格、转移资产。失败会回滚编号。两个服务进程共库时，并发重放同一次迁移都应成功，钱包只增加一次。可从仓库根运行 `node --test Tools/Verification/orbit-bff.test.cjs` 验证并发、拒绝后的编号复用和重启读回。开发模拟只验证云档和重放，不涉及真实身份、订单、钱包和服务端会话证明。

可操作示例见 [Save Lab](../../Samples/Verification/OrbitMergeFlagship/README.md)。
