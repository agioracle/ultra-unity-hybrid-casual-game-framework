# HCGF Ultra — 开发与 AI 协同守则（AGENTS.md）

本文件是所有人类开发者与 AI Agent 在 `ultra-unity-hybrid-casual-game-framework` 工作的硬性执行守则。任何提交若违反以下约束，一律拒绝合并。

## 1. 唯一真相源

- 目录结构与 8 包边界：[Docs/DIRECTORY_STRUCTURE.md](Docs/DIRECTORY_STRUCTURE.md)
- 核心架构决议：[Docs/ADR/ADR-001-Contracts-Save-Codec-Abstraction.md](Docs/ADR/ADR-001-Contracts-Save-Codec-Abstraction.md) · [Docs/ADR/ADR-002-Eight-Package-Topology-Roslyn-And-Pure-CSharp-Tooling.md](Docs/ADR/ADR-002-Eight-Package-Topology-Roslyn-And-Pure-CSharp-Tooling.md) · [Docs/ADR/ADR-003-Monetization-Online-Economy-Privacy-Boundary.md](Docs/ADR/ADR-003-Monetization-Online-Economy-Privacy-Boundary.md)
- 27 章全量需求追溯矩阵（62 条）：[Docs/RTM_IDEAL_FRAMEWORK.md](Docs/RTM_IDEAL_FRAMEWORK.md)
- 参考项目 14 大能力迁移与避坑矩阵：[Docs/REFERENCE_MIGRATION_MATRIX.md](Docs/REFERENCE_MIGRATION_MATRIX.md)
- 质量门禁、反 Stub 铁律与 M0–M6 路线图：[Docs/GOVERNANCE.md](Docs/GOVERNANCE.md)
- M0 + M1 执行方案：[Docs/RFC/RFC-001-M0-And-M1-Foundation-Plan.md](Docs/RFC/RFC-001-M0-And-M1-Foundation-Plan.md)

## 2. 不可违背的架构铁律

1. **零 JSON 模块双轨漂移**：绝不引入 `hcgf.module.json` 或自研 JSON 包/依赖求解器；一切模块声明、能力提供/需求与数据归属以 C# 强类型 Attribute + Roslyn 4.3 两段式编译期装配为唯一真相。
2. **零 Python 门槛**：所有工程生成、模块管理、Luban/JSON 导表编排、Project Doctor、多平台同步与升级工具一律归入单一源码纯 C# `HCGF.Tooling.Core`（`Packages/com.hcgf.framework/Tools/ToolingCore/`），由 `HCGF.Studio.Editor` 与 `Tools/DotNet/HCGF.Cli` 共享。
3. **8 包黄金拓扑 + 零强制税**：
   - 核心包 `com.hcgf.framework` 绝不强绑定 `YooAsset`、`R3`、`PrimeTween` 等重型外部依赖；
   - `com.hcgf.framework/Modules/*` 及可选领域包（`com.hcgf.monetization`、`com.hcgf.online`、`com.hcgf.algorithms`）内所有 `.asmdef` 强制 **`"autoReferenced": false`**；
   - `com.hcgf.monetization` 内 `Ads`、`Purchases`、`Opportunities` 程序集间 **0 直接编译耦合**，统一经 `HCGF.Contracts` 通信。
4. **业务程序集收敛与垂直切片**：游戏工程默认仅 3 个程序集（`Game.Core` `noEngineReferences: true`、`Game.Features` 仅引用 `Game.Core + HCGF.Kernel + HCGF.Contracts + 可选 HCGF.UI + UniTask`、`Game.Bootstrap` 唯一组合根）；功能专属 Prefab 与功能代码同目录存放，跨功能共享资产统一归 `Assets/Art/`。
5. **四条反 Stub / 反假闭环零容忍**：
   - 禁止在 `Assets/Game/Features/` 中使用 `OnGUI()` 或绕开 `GameLifetimeScope` 手动 `new` 框架服务；
   - 禁止 `ProviderKind.Production` 核心路径使用 `throw new NotSupportedException` 等占位异常；
   - 禁止“只写 JSON 无人读取”的断链空壳模拟器/工具；
   - 禁止用纯 `.NET` 测试冒充 Unity 真实场景与 PlayMode 闭环。
6. **商业与数据可靠性底线**：
   - 隐私同意（Consent Gate）完成前 0 次三方广告/埋点/归因 SDK 初始化；
   - `LocalClaimLedger` 必须内嵌于 `HotProgress` 保证单桶原子提交；
   - 本地软货币与远端权威付费货币严禁混在一次假原子提交（必须走跨桶两阶段幂等收敛）；
   - 四端支付严格区分拉取族 A（Apple/Google）与预下单回调族 B（微信米大师/抖音），承认离线时钟与无凭证崩溃恢复的物理边界；
   - 业务代码 0 处平台 `#if` 宏（`HCGF008`），网络层严禁使用 `System.Net.Http.HttpClient`。
7. **架构克制**：绝不设计万能 `GameManager`/`BaseGame`/全局服务定位器/全局可变静态状态，绝不强迫高频热路径走事件总线/Command/R3，绝不预建未经两品类复证的空壳玩法套件。
8. **GUID 冻结与防锁冲突**：对外发布后的 `.meta` GUID 永久冻结；禁止对正在被 Unity Editor 打开（存在 `Temp/UnityLockfile`）的主工程目录直接启动 Unity Batchmode，必须经 `Tools/Scripts/run_unity_tests.sh` 在隔离副本执行。
