# HCGF Ultra 量化模块成本与全量验收报告（主程零妥协收敛基线）

- **基线版本**: `1.0.0` (Unity `2022.3.62f3`, `.NET 9.0.3`, `Go`, `Roslyn 4.3.1`, 内置 `.NET 8.0` `Luban 4.12.0`, 0 Python)
- **架构拓扑**: v2 8-UPM-Package 黄金拓扑（全部可选模块与 **8 个经验证核心 Kit（6 LiveOps + 2 Gameplay）** 严格 `autoReferenced: false` + `noEngineReferences: true`，0 Kit 间编译互依，0 门禁豁免）
- **第 23 章第三方技术栈**：Unity 2022.3 LTS / UniTask 2.5.10 / VContainer 1.17.0 / 可选 YooAsset (`HCGF_HAS_YOOASSET`) / 限域 R3 (`HCGF_HAS_R3` + Roslyn `HCGF014`) / uGUI + TextMeshPro (`TMP_Text`) / 可选 PrimeTween (`HCGF_HAS_PRIMETWEEN` via `IViewTransition`) / 平台门控 Jobs·Burst (`supportsJobsBurst`) / 内置 `.NET 8` Luban 4.12 + JSON 双源管线 / 标准 Go+Gin+SQLite BFF。

## 1. 实测性能与热路径预算（Measured Benchmarks）

| 指标 | 实测结果 | 目标预算 | 状态 | 验证套件 |
|---|---:|---:|:---:|---|
| 1,001 文件 Roslyn 4.3 Stage A 增量编译 | **~5.6 ms** | < 150 ms | PASS | `HCGF.Codegen.Tests` |
| 运行时稳态 1,000 帧（EventBus / Pool / FSM）GC 分配 | **0 bytes** | 0 B/frame | PASS | `HCGF.Runtime.Tests` |
| `HCGF.Kit.UtilityAI` 1,000 次稳态决策 GC 分配 | **0 bytes** | 0 B/tick | PASS | `HCGF.FitnessAndConsumers.Tests` |
| `HCGF.Kit.Rewind` 1,000 次录制/回溯/Seek GC 分配 | **0 bytes** | 0 B/op | PASS | `HCGF.FitnessAndConsumers.Tests` |
| **真实磁盘 `FileBucketStore`（`fsync` + 原子 `File.Replace`）** `HotProgress` A/B CRC32 落盘 | **P95 ~5.3 ms / P99 ~5.5 ms** | 真机落盘安全区间 | PASS | `HCGF.FitnessAndConsumers.Tests` |
| 真实 `.NET 8.0` Luban 4.12.0 Excel 导表 + 真实 `--check` 漂移检测 | **~110 ms** | < 3 s | PASS | `HCGF.Engine.Tests` |
| 真实 Go+Gin+SQLite BFF 子进程 HTTP Loopback（`/v1/time` + 分桶云存档 + IAP + 游客迁移） | **PASS (`-race`)** | 0 竞态/0 失败 | PASS | `HCGF.Monetization.Tests` + `go test -race` |

## 2. 模块组合成本对比（Module Cost Report）

| 组合预设 | 激活模块 / 领域包 | 引用程序集数（含核心） | 可选包体/编译税 | 实测验证 |
|---|---|---:|---|---|
| **Minimal (纯离线)** | `hcgf.runtime.core` | 3 (`Kernel`, `Contracts`, `Runtime`) | **0**（零 UI/Audio/Commerce/Kit/Cloud 符号引用） | `L4_MinimalOfflineZeroTax` |
| **Casual (休闲基线)** | `+ Config, UI, Audio, Feedback` | 7 | 按需 opt-in，零商业/云端税 | `HCGF.Engine.Tests` |
| **IAA (广告变现)** | `+ com.hcgf.monetization (Core + Ads)` | 8 | IAP/Online 物理不编译，零游戏规则代码改动 | `ScenarioB_IaaToHybrid` |
| **Hybrid (混合变现)** | `+ IAP, Cloud, Economy, 5 LiveOps Kits, Analytics, BFF` | 按需组合 | `Game.Core` 与 `Game.Features` 依赖不变 | `ScenarioB` + `Samples/OrbitMergeFlagship` |
| **Scenario D (第三方扩展)** | `+ com.acme.hcgf.battlepass` | +1 | 框架与工具 0 行代码修改，安全停用保留历史存档 | `ScenarioD` + `HCGF.FitnessAndConsumers.Tests` |

## 3. 架构减法与全量缺陷收敛摘要（Wave 0–5）

- **坚决做减法（对照第 26 章）**：删除 5 个弱抽象/重复 LiveOps Kit（`Leaderboard`/`Energy`/`Achievement`/`Season`/`Mail`）、6 个未经两品类复证的 Gameplay Kit（`Grid`/`Simulation`/`Timeline`/`SpatialQuery`/`SpawnSystem`/`Attributes`）、5 个玩具 Consumer（`Tools/Verification/Consumers/*.cs`）、重复 `ByteArrayBufferWriter` 与死字符串字典故障 API；移除 `HCGF.BaselineGate` 中的 `FlagshipSession.cs` 豁免并将旗舰样板迁移为真正独立 Unity 2022.3 工程 `Samples/OrbitMergeFlagship/`。
- **P0/P1 核心闭环修复**：
  - 修复 `ToolingJson` 畸形输入死循环、`GameObjectPool.Rent` 死循环、`SerialAsyncQueue` 取消重入队卡死、`UIService` 异步打开中途关闭竞态与按层遮挡剔除。
  - 全链路隐私门控统一 **Fail-Closed**（补齐 `LocalConsentService` 持久化、`CommercialAdService` 与 `AnalyticsPipelineService` 严格拒绝未授权/空同意，归因上报受同意门控）。
  - 修复 `CommercialPurchaseService` 并发购买/恢复互斥锁与每步 `await` 后切号归属围栏；修复 `HttpBffClient` 全局头串号（改为每请求头 + 分 Scope 令牌）、401/408/429 映射 `PendingRecovery`、补齐 `[HcgfProvider]` 生产安装器并通过真实 Go BFF 子进程 HTTP Loopback 闭环验证。
  - 修复 `WeChatSdkBridge` / `DouyinSdkBridge` 全部 10 处非 `async` `using (ct.Register(...))` 提前释放、`GetSafeArea()` 逻辑像素与 Y 轴坐标系换算、抖音插屏 `OnLoad` 时序与侧边栏启动来源判定、SettingAsset 移除 SDK 后防 Missing Script；补齐 `YooAssetBootStep` Stage 0 启动接入，并在 `verify_all.sh` 中用编译桩全量 `-warnaserror` 编译所有 `#if HCGF_HAS_*` 桥接。
  - 集成第 23 章技术选型：新增 Roslyn `HCGF014` 严禁 `R3` 侵入 `Kernel`/`Contracts`/`*.Core`/`HCGF.Kit.*`；新增 `ReactivePresenterBase` + `IViewTransition`（默认 `FadeScaleViewTransition`，可选 `PrimeTweenViewTransition`）；UI/脚手架/样板升级 `TMP_Text`；四端 Profile 增加 `supportsJobsBurst` 平台门控并纳入 Doctor 校验；内嵌 `.NET 8.0` `Luban 4.12.0` + 6 个真实 OpenXML `.xlsx` 模板 + 真实 `--check` 漂移校验与 Server/Client 输出隔离。

## 4. 诚实边界说明（需外部商业 SDK / 真机 / 集群基础设施 / 真人执行的项）

以下 4 类验证依赖外部商业二进制、真机环境或集群基础设施，**未在本地离线仓库内伪造通过**：
1. **外部商业 SDK 真包接入**：`com.hcgf.adapter.{native,wechat,douyin,yooasset}` 的条件桥接代码均已通过 `-warnaserror` 桩编译验收；实际发包时需在目标工程安装官方 `com.qq.weixin.minigame` / `TTSDK` / `YooAsset` / AppLovin MAX / Google Play Billing / Apple StoreKit 2 并配置真实渠道参数。
2. **Go BFF 生产高可用存储替换**：`Server/hcgf-bff` 仓库内提供标准 Go + Gin + SQLite 单机参考实现与可替换 `store.Repository` 接口，并已通过 `go test -race` 与客户端真实子进程 HTTP Loopback 验证；多实例生产集群所需的 PostgreSQL / Redis `Repository` 实现需按团队云基础设施接入。
3. **L7 真机/小游戏平台实测（`REQ-20.1`）**：四端 `PlatformProfile` 与 `TargetPlatforms/` 隔离同步已自动化校验；真机冷启动时间、微信/抖音小游戏真实包体体积与真机内存峰值需在目标真机与小游戏开发者工具中实测采数。
4. **7 项新手任务真人计时验收（`REQ-22.3`）**：自动化 CLI/Studio 流程均已通过；新人按文档完成 7 项任务的人工耗时需在真实团队 onboarding 环节记录。
