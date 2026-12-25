# HCGF Ultra — Ideal Unity Hybrid-Casual Game Development Platform

> 面向混合变现休闲游戏研发的**模块化生产平台**（Unity 2022.3 LTS + Roslyn 4.3.1 编译期装配 + 纯 C# 共享工具内核 + Luban/JSON 双源配置管线 + Go Gin 标准开源商业后端）。

## 核心架构特性

- **8 包黄金拓扑（ADR-002 / ADR-003）**：1 个精炼分层核心包 `com.hcgf.framework`（含 `Runtime/Privacy` 与按需 `Modules/Economy`）+ 3 个高内聚可选领域包（`com.hcgf.monetization`、`com.hcgf.online`、`com.hcgf.algorithms`）+ 4 个独立平台/重 SDK 适配器包（`adapter.{native,wechat,douyin,yooasset}`）。离线原型零商业与零在线编译税。
- **纯 C# Roslyn 编译期静态装配**：无 `hcgf.module.json` 双轨漂移，两段式 Roslyn 4.3.1 增量源生成器 + `HCGF001–HCGF014` 架构守卫（含限域 R3 `HCGF014`），模块级拓扑排序、循环依赖检测与 IL2CPP High Stripping 零反射安全。
- **单一源码纯 C# 工具内核（零 Python 门槛）**：`Packages/com.hcgf.framework/Tools/ToolingCore/` 由 Unity `HCGF.Studio.Editor` 与命令行 `Tools/DotNet/HCGF.Cli` 共享同一物理源码，统一驱动建项、模块管理、内置 `.NET 8.0` Luban 4.12 / JSON 双源导表（含真实 `--check` 漂移校验）、Project Doctor、故障模拟器、四端隔离同步与影子升级。
- **商业级数据与混合变现可靠性**：四桶 A/B 双槽 CRC32 事务存档、跨桶两阶段幂等收敛、严格 Fail-Closed 隐私合规门控（`LocalConsentService`）、7 步可解释广告决策与冻结报价、双协议族 IAP（Apple/Google 拉取 + 微信米大师/抖音预下单回调）与标准开源 Go + Gin BFF（SQLite 单机参考实现 + 可替换 `Repository` 接口）。
- **独立旗舰工程与克制套件**：`Samples/OrbitMergeFlagship/` 作为真正独立 Unity 2022.3 工程经 `HcgfGeneratedBootstrap.InstallAll` + R3 Passive MVP + `TMP_Text` + `FileBucketStore` 跑通闭环；仅保留经多品类验证的 6 个核心 LiveOps Kit（`Economy`/`CheckIn`/`Quest`/`Offer`/`BattlePass`/`LimitedEvent`）与 2 个零 GC Gameplay Kit（`UtilityAI`/`Rewind`）。

## 核心文档索引

- [目录结构规范（v2 主程定稿版）](Docs/DIRECTORY_STRUCTURE.md)
- [27 章理想框架需求追溯矩阵（RTM · 62 条）](Docs/RTM_IDEAL_FRAMEWORK.md)
- [参考项目 14 大能力迁移与避坑重写矩阵](Docs/REFERENCE_MIGRATION_MATRIX.md)
- [工程治理、反 Stub 门禁与 M0–M6 路线图](Docs/GOVERNANCE.md)
- [ADR-001：契约层存档字节缓冲抽象（解耦 MemoryPack）](Docs/ADR/ADR-001-Contracts-Save-Codec-Abstraction.md)
- [ADR-002：8 包黄金拓扑、纯 C# Roslyn 装配、共享工具内核与 Luban 管线](Docs/ADR/ADR-002-Eight-Package-Topology-Roslyn-And-Pure-CSharp-Tooling.md)
- [ADR-003：商业化包（`com.hcgf.monetization`）第一性原理重构与领域边界归位](Docs/ADR/ADR-003-Monetization-Online-Economy-Privacy-Boundary.md)
- [RFC-001：M0 基线与 M1 底座完整实施方案](Docs/RFC/RFC-001-M0-And-M1-Foundation-Plan.md)
- [开发与 AI 协同守则](AGENTS.md)
