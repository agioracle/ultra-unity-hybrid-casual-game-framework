# RFC-002: M2 模块全生命周期、5+1 状态机、零特判管理引擎与场景 D 第三方包

- **状态**: Active (M2 Implementation)
- **前置**: M0 + M1 (`0f21e51`, 47/47 Pure .NET + Unity EditMode 3/3 + PlayMode 2/2, 0 waivers)
- **对应 RTM**: `REQ-01.4`, `REQ-04.1`, `REQ-04.2`, `REQ-04.3`, `REQ-04.4`, `REQ-04.5`, `REQ-12.2`, `REQ-17.3`

## 1. 设计目标

在保持 M1 纯 C# Attribute + Roslyn 4.3 编译期装配（零 `hcgf.module.json`、零运行时反射）与 8 包黄金拓扑的前提下，完整落地理想框架第 4 章与第 17.3 节的全部模块工程能力：

1. **5+1 模块生命周期状态与运行时能力就绪查询 (`REQ-04.4`)**：
   - 区分 `Available / Installed / Registered / Ready / Enabled` 五种标准状态与 `Deactivated` 安全停用态。
   - 新增 `[assembly: HcgfDeactivateModule("module.id")]` 编译期安全停用指令（写入受管 `CompositionSelection.g.cs`）：
     - 保持包与程序集已安装，不向 DI 容器安装该模块，但 `ShardedSaveService` 原样保留其历史 `SaveKey` 字节。
     - 若仍有其他启用模块依赖该被停用模块**独占提供**的能力，Roslyn Stage B 直接在编译期报错 `HCGF006`。
     - 生成 `HcgfGeneratedBootstrap.DeactivatedModuleIds` 供运行时与诊断工作台只读查询。
   - 新增 `ICapabilityReadiness`（`HCGF.Contracts.Modules`）与 `CapabilityReadinessService`（`HCGF.Runtime`），业务按能力或操作查询就绪态，不再分散写 `null` 判定。
2. **单/多提供者契约与故障隔离扇出 (`REQ-04.3`)**：
   - Single (1:1) 通过 `[assembly: HcgfSelectProvider(typeof(TContract), "provider.id")]` 确定性切换；多候选未选择编译期报 `HCGF004`。
   - Multiple (1:N) 新增 `MultiProviderFanout` 故障隔离分发器：单个 Provider 抛异常绝不阻断其余 Provider，并上报隔离错误回调。
   - 新增 L3 行为契约测试套，验证 `ISaveBucketStore`（InMemory / File）、`IAssetService`、`ISceneService` 及 Multiple 扇出契约。
3. **零特判通用模块规划与事务执行引擎 (`REQ-04.5`, `REQ-17.3`)**：
   - 在 `Packages/com.hcgf.framework/Tools/ToolingCore/Modules/` 实现 100% 纯 C# 共享引擎（Unity Studio 与 `HCGF.Cli` 同一源码）：
     - **通用发现 (`ModuleCatalogDiscovery`)**：扫描 `Packages/`、项目 `Assets/` 以及任意外部 UPM 目录中的 C# `[HcgfModule]` / `[HcgfProvider]` 与 `.asmdef`，绝不硬编码模块名列表。
     - **通用规划 (`ModulePlanEngine`)**：支持 `Install`（传递依赖闭包 + 候选提供者/冲突检测）、`SwitchProvider`、`Deactivate`（反向依赖阻塞检测 + 存档保留提示）、`Remove`（反向依赖 + 存档数据影响警告）。所有写操作生成确定性 `PreviewToken`（SHA-256）。
     - **事务执行与恢复 (`TransactionalPlanExecutor`)**：写前必须校验 `PreviewToken`，自动在 `.hcgf/backups/<txId>/` 备份受影响文件（`Game.Bootstrap.asmdef`、`CompositionSelection.g.cs`、`Packages/manifest.json`、`ProjectSettings/HCGF/*`），支持 `Recover` 一键回滚。
   - 同时暴露于 `HCGF.Cli` (`modules list|plan|apply|recover`) 与 Unity 菜单 `HCGF/Studio/Manage Modules`。
4. **场景 D：第三方独立 UPM 包零修改接入 (`REQ-01.4`, `REQ-12.2`)**：
   - 在 `Tools/Verification/ExternalFixtures/com.acme.hcgf.battlepass` 落地完整独立第三方模块包：
     - 独立 `Acme.BattlePass.asmdef`（`noEngineReferences: true`, `autoReferenced: false`），仅引用 `HCGF.Kernel` + `HCGF.Contracts` + `UniTask`。
     - 内部 `[HcgfModule(Id = "acme.battlepass")]`，声明 `[HcgfModuleSave("acme.battlepass.state", 2)]`、v1→v2 `ISaveMigrator`、可选 `IRewardFulfillmentPort`（无经济系统也可独立运行，0 强耦合）。
     - 自动化 L2 + L4 测试证明：不修改框架核心或工具任意一行代码，直接通过 `ModulePlanEngine` 规划安装→Stage A/B 编译装配→存档读写与 v1→v2 迁移→安全停用保留存档→重新启用恢复全部数据→回滚恢复。

## 2. 兼容与门禁约束

- `HCGF.Contracts` 所有新增类型均为 **严格增量（Additive-Only）**，对 M1 冻结的 `Docs/baselines/api-surface-m1.json` 保持 `breaking=0`。
- 新增文件严格遵循 v2 目录拓扑与 `.asmdef` 边界；`Tools/Verification/ExternalFixtures/**` 保持独立，不污染主工程 Minimal 默认装配。
- M2 退出必须同时通过 `./Tools/Scripts/verify_all.sh`（0 警告、0 豁免）与 `./Tools/Scripts/run_unity_tests.sh all`（EditMode + PlayMode 全绿）。
