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
| `CommercialLedger` (3) | 玩家账号域 | `hcgf.monetization.entitlements`、`pending_fulfillments`、`pending_orders`、`frozen_quotes`、`ad_policy_state` | ❌ 默认保留（`preserveCommercialLedger: true`） |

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
        App->>Save: RetryPendingRecovery() 重放原帧 或 RollbackPendingRecovery() 回滚解锁
    end
```

## 3. 黄金样板指针与在线权威模式

- **活代码样板**：`Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs` 中的 `OrbitMergeSaveModel`（`SaveBinaryIO` 零分配读写 + `ILocalClaimLedger.TryReserveOnce` 同桶原子防重）。
- **4 种云存档权威模式（`DataAuthorityMode`）**：
  - `ModeA_PureOffline`：纯本地，不访问云端。
  - `ModeB_LocalFirstCloudProgress`：本地优先，异步上传/拉取进度快照。
  - `ModeC_HybridAuthoritative`：按桶隔离 CAS（`IBucketedCloudSaveTransport`），进度本地可写，商业/付费由服务端权威。
  - `ModeD_ServerAuthoritative`：需携带 `serverAuthorityToken` 的服务端权威写入。
- **CAS 冲突策略（`CloudConflictStrategy`）**：`KeepRemote`（保留远端并记录 `LastConflictRemoteDocument`）与 `PreferLocalOverwrite`（基于远端最新 `version` 二次 CAS 覆盖）。
- **Go BFF 核心端点与客户端传输约定（见 `Server/hcgf-bff/api/openapi.yaml` 与 `HttpCloudSaveTransport.cs`）**：
  - `GET /healthz`、`POST /v1/auth/session`、`GET|PUT|POST /v1/save`、`GET /v1/wallet/{itemId}`、`POST /v1/account/migrate-guest`（严禁跨平台迁移，403）、`POST /v1/iap/{verify-receipt,precreate,webhook/push,refund}`、`GET /v1/iap/orders/{orderId}`。
  - `HttpCloudSaveTransport` 拉取非 `HotProgress` 桶使用 `GET /v1/save?bucket=<Bucket>`，写入统一走 `POST /v1/save`（兼容小游戏 HTTP 限制，请求体含 `bucket`/`expectedVersion`/`payloadBase64`，`ModeD` 附加请求头 `X-Server-Authority-Token`）；游客迁移时同步携带 `fromGuestToken`。

## 4. 生命周期、并发与升级契约

- **禁止嵌套/并发 Batch**：同一时刻仅允许一个 `ActiveBatch`；离开 `using` 块未调用 `Commit` 会自动按 `CommittedSnapshots` 回滚内存状态。
- **单向 Schema 迁移**：读取时若 `persistedVersion > runtimeVersion` 直接抛异常拒绝降级；若 `< runtimeVersion`，按 `(SaveKey, FromVersion)` 串联执行 `ISaveMigrator`（`ToVersion` 必须严格大于 `FromVersion`）。
- **存档 Schema 锁同步**：任何 `ISaveableModel` 新增或变更 `SchemaVersion` 后，须运行 `hcgf lock --generate` 更新 `ProjectSettings/HCGF/hcgf-lock.json` 的 `saveSchemas`。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在 `BeginBatch` 外直接修改 `ISaveableModel` 可持久化字段 → ✅ 一切修改必须接收 `ISaveBatch` 并先校验 `batch.Bucket` 再 `batch.MarkDirty(this)`。
- ❌ 在业务代码里手写 `File.WriteAllText` / `PlayerPrefs` 存进度或商业账本 → ✅ 统一实现 `ISaveableModel` 走 `ShardedSaveService`（小游戏同步文件 API 会崩）。
- ❌ 跨平台执行游客账号迁移（如 Android 游客迁到 iOS） → ✅ 仅支持同平台幂等迁移（由 `migrationId` 防重，跨平台 BFF 返回 403）。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| `Bucket '...' has an indeterminate commit awaiting RetryPendingRecovery` | 上次写入返回 `Indeterminate` 触发写保护锁 | 调用 `RetryPendingRecovery()` 重放或 `RollbackPendingRecovery()` 解锁 |
| `Missing ISaveMigrator for '...' from vN towards vM` | 提高了 `SchemaVersion` 但未注册对应 `ISaveMigrator` | 实现并注册 `ISaveMigrator`（详见 [migrate-save-schema.md](../recipes/migrate-save-schema.md)） |
| `Commit` 返回 `ErrorCode.StorageCapacityExceeded` | 小游戏 10MB 配额不足或故障模拟开启了 `StorageCapacity.Full` | 清理 `ColdArchive`/缓存或关闭 Simulation Center 容量故障 |
| BFF `PUT /v1/save` 返回 `409 version_conflict` | 本地持有的 `expectedVersion` 落后于远端 | 读取 `LastConflictRemoteDocument` 按策略合并后以新版本号重试 |
