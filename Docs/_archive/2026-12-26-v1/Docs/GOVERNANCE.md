# HCGF Ultra 工程治理、零豁免门禁与 M0–M6 路线图（GOVERNANCE）

本文档定义 `ultra-unity-hybrid-casual-game-framework` 全周期的质量门禁，确保从第一行代码起即**零历史豁免、零空壳交付、零架构漂移**。

## 1. 研发流程铁律

1. **RTM 唯一真相源**：全部能力严格追溯至 [RTM_IDEAL_FRAMEWORK.md](RTM_IDEAL_FRAMEWORK.md) 的 62 条 `REQ-XX.Y`；未通过对应最高层级（L1–L7）自动化测试前，禁止标为 `Verified`。
2. **RFC 先行 + 垂直切片**：每个里程碑（M1–M6）开工前先冻结 `Docs/RFC/RFC-xxx.md`，按工作包垂直推进，每个切片结束必须全量验证全绿。
3. **ADR 变更门控**：任何偏离 [ADR-001](ADR/ADR-001-Contracts-Save-Codec-Abstraction.md)、[ADR-002](ADR/ADR-002-Eight-Package-Topology-Roslyn-And-Pure-CSharp-Tooling.md) 或 27 章设计目标的改动，须先提交新 ADR 获批。
4. **反例先行（Fail-First）**：事务原子性、幂等防重、切号隔离、隐私门控、冻结报价、跨桶恢复与 IL2CPP 裁剪均须先写必败反例测试再修复转绿。

## 2. 四条零豁免“反 Stub / 反假闭环”门禁（Definition of Done）

本仓库为全新洁净工程，**历史豁免数 = 0**，以下任一条触发即直接阻断合入：

1. **禁止绕开组合根**：所有业务与示例必须经 `GameLifetimeScope` → `HcgfGeneratedBootstrap` → `GameEntry` → `StagedBootPipeline` 运行；严禁 `Assets/Game/Features/` 中出现 `OnGUI()` 或手动 `new ShardedSaveService/AdService/PurchaseService/FileBucketStore`。
2. **禁止断链空壳工具**：任何 Studio 工具（Fault Simulator、Config Center、Project Doctor、Create Game、Manage Modules、Create Feature）必须具备真实运行时消费方与端到端集成测试。
3. **禁止用纯 `.NET` 测试冒充 Unity 实装**：纯 `.NET` 只验证 L1–L4；凡涉及 Unity 场景、uGUI、资源、音频、YooAsset、Studio 或多平台的里程碑，必须通过 `Tools/Scripts/run_unity_tests.sh` 隔离副本跑通 Unity EditMode + PlayMode（L5）或真实导出（L7）。
4. **禁止生产提供者以占位异常充数**：`ProviderKind.Production` 核心执行路径不得包含 `throw new NotSupportedException` 等未实现占位。

## 3. 自动化适应度函数（Fitness Functions）

| 门禁维度 | 执行工具 | 红线阈值 |
|---|---|---|
| **架构与防漂移门禁** | `Tools/DotNet/HCGF.BaselineGate`（接入 `verify_all.sh` 与 CI） | **0 违例、0 豁免**：8 包结构合法、全部可选 `.asmdef` `autoReferenced: false`、`Game.Features` 仅含契约白名单、Kit 0 互依、0 反 Stub/旁路、GUID 0 漂移/重复、公开 API 0 破坏、RTM 100% 合法 |
| **编译期静态守卫** | Roslyn 4.3.1 `HCGF.Codegen.dll`（`HCGF001–HCGF013`） | 0 Error（含 `HCGF013` 模块依赖环检测） |
| **增量编译预算** | Roslyn 1,001 文件夹具基准 | 增量编译额外开销 `< 150 ms` |
| **运行时稳态性能** | PlayMode & Fitness 性能门禁 | 空闲 GC = `0 B/frame`；原生 `HotProgress` P95 `< 5 ms`；小游戏检查点 P95 `< 15 ms` |
| **前后端契约一致** | Go 双库（SQLite / PG）+ OpenAPI 3.1 + HTTP Loopback | 双库 100% 一致，DTO 0 漂移 |

## 4. M0–M6 阶段路线图（适配 v2 八包拓扑）

| 阶段 | 核心交付 | 硬性退出门禁 |
|---|---|---|
| **M0 工程建账与门禁** | Git 初始化、OpenUPM 底座依赖（UniTask/VContainer）、全套 v2 治理文档、零豁免 `HCGF.BaselineGate`、`verify_all.sh` / `run_unity_tests.sh` / CI 流水线 | `HCGF.BaselineGate` 与基础校验链全绿 |
| **M1 纯核、契约、Roslyn、底座运行时与工具核** | `HCGF.Kernel` + 三域 `HCGF.Contracts` + Roslyn 4.3（`HCGF001–HCGF013` + `TryInstallModule` + 拓扑排序）+ `HCGF.Runtime`（四桶存档/两阶段收敛/依赖式启动/本地资源场景/对象池/状态机/操作追踪）+ `Assets/Game` 真实启动链 + 单一源码 `ToolingCore`/`HCGF.Cli` + 8 类文件所有权与锁清单 | L1–L4 全绿；Minimal 零选装 L4 裁剪通过；隔离 Unity EditMode + PlayMode 实跑 `Boot.unity` 启动链通过；冻结 `meta-guids-m1.json` 与 `api-surface-m1.json` |
| **M2 模块系统与场景 D** | 纯 C# Roslyn 模块全元数据扫描、能力依赖/反向依赖/冲突分析、5 态+安全停用、零特判 `Manage Modules`（跨包 + 包内 opt-in 勾选 + 预览令牌 + 备份恢复）与 `com.acme.hcgf.battlepass` 外部 UPM 包验收 | **场景 D** 全自动通过；Minimal/Casual/IAA/Hybrid 四组合 L4 零强制税验证通过 |
| **M3 引擎体验、Luban 管线与场景 A** | `Modules/{UI,Audio,Feedback,Config,Network,Platform}` + `com.hcgf.adapter.yooasset` + 纯 C# 编排 **Luban** 与 JSON 双源管线 + `Create Game` / `Create Feature` 脚手架 + 离线合成 uGUI 可玩版 | **场景 A** 完整 uGUI 可玩版 PlayMode 全绿；Luban/JSON `--check` 零漂移；新手耗时基准采集 |
| **M4 商业化闭环、经济、埋点与场景 B** | `com.hcgf.monetization`（Core/Ads/Purchases/Opportunities/Simulation 五程序集）+ `com.hcgf.online`（BFF 鉴权/校时/云存档 CAS/游客迁移）+ `Modules/Economy` + `Modules/Analytics` + `Server/hcgf-bff`（Go+Gin） | **场景 B** 离线合成原地演进混合变现（改旧玩法 = 0）PlayMode + Live BFF 全绿；L6 故障恢复全绿 |
| **M5 生产工具、多平台隔离与跨版本升级** | `Modules/Debug`（GM + 运行时真生效 FaultBridge）+ 剧本回放自动断言 Simulation Center + 10 项 Project Doctor + Resource/Diagnostics + 四端 `adapter.{native,wechat,douyin}` 与 `TargetPlatforms/` 隔离同步 + 跨版本升级 | 故障剧本 PlayMode 自动通过；Project Doctor 10/10 有效拦截；跨版本升级与回滚实测通过 |
| **M6 完整生态、旗舰 Sample、场景 C 与真机发行** | `com.hcgf.kits.liveops` 剩余独立套件 + `com.hcgf.kits.gameplay`（`UtilityAI`/`Rewind` 及两品类复证玩法库）+ `Samples/` 旗舰商业 Sample + `Tools/Verification/Consumers/` 5 品类消费者 + 模块成本报告 + L7 真机与新手实测 | **场景 C** + L1–L7 测试金字塔全绿 + 真机/开发者工具烟测与新手体验达标 |
