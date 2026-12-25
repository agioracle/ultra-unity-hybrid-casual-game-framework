# HCGF Ultra — Unity 混合变现游戏模块化开发平台

面向 **Unity 2022.3 LTS** 混合变现（IAA + IAP）与四端发行（Android / iOS / 微信小游戏 / 抖音小游戏）的生产级游戏框架平台：
- **8 包黄金拓扑**：1 个无重依赖核心包 + 3 个纯 C# 可选领域包 + 4 个平台/SDK 适配器包，全部可选程序集强制 `"autoReferenced": false`。
- **纯 C# Roslyn 4.3.1 编译期静态装配**：无 `hcgf.module.json` 双轨漂移，编译期生成 `HcgfGeneratedBootstrap.InstallAll` 并执行 `HCGF001–HCGF014` 架构守卫。
- **单一源码纯 C# 工具内核**：`Packages/com.hcgf.framework/Tools/ToolingCore/` 同时驱动 Unity `HCGF.Studio.Editor` 与无头命令行 `Tools/DotNet/HCGF.Cli`（零 Python 依赖）。
- **商业级可靠性**：四桶 A/B 双槽 CRC32 事务存档、Fail-Closed 隐私门控、12 规则可解释广告决策管线、双协议族 IAP（Apple/Google 拉取 + 微信米大师/抖音预下单回调）、两阶段跨桶幂等履约，以及开源 Go + Gin + SQLite 参考 BFF（`Server/hcgf-bff/`）。

## 8 包结构一览

| 分类 | UPM 包路径 | 定位 |
| :--- | :--- | :--- |
| **核心框架（1）** | `Packages/com.hcgf.framework` | 必装底座（`Kernel` / `Contracts` / `Runtime` 含 `Privacy`）+ 8 个按需模块（`UI`/`Audio`/`Config`/`Network`/`Platform`/`Analytics`/`Debug`/`Economy`）+ Roslyn 分析器 + `ToolingCore`/`Editor` |
| **可选领域（3）** | `Packages/com.hcgf.monetization` | 5 个纯 C# 程序集：`Core` / `Ads` / `Purchases` / `Opportunities` / dev-only `Simulation` |
| | `Packages/com.hcgf.online` | BFF 鉴权与校时、4 模式云存档 CAS、同平台游客迁移 + dev-only `Simulation` |
| | `Packages/com.hcgf.algorithms` | 纯 C# 零 GC 通用玩法算法库（当前含 `UtilityAI`；`RewindBuffer` 位于 `HCGF.Kernel`） |
| **平台/SDK 适配（4）** | `Packages/com.hcgf.adapter.{native,wechat,douyin,yooasset}` | 原生 App、微信 `WeChatWASM`、抖音 `TTSDK`、`YooAsset` 独立适配与条件编译 Bridge |

## 快速验证（无需先打开 Unity）

```bash
# 全量离线验证（Roslyn 重建 + netstandard2.1 编译 + .NET 测试 + BaselineGate + CLI 检查 + Go BFF）
./Tools/Scripts/verify_all.sh

# 隔离副本执行 Unity EditMode / PlayMode / 旗舰样本 PlayMode
./Tools/Scripts/run_unity_tests.sh all
```

## 文档导航

> **如果你是 AI Agent 或首次接手本仓库的开发者，请先阅读 [AGENTS.md](AGENTS.md)。**

- **规格入口与路由**：[AGENTS.md](AGENTS.md)
- **架构与决策**：
  - [目录边界、`.asmdef` 拓扑与 Roslyn 守卫](Docs/architecture/boundaries-and-asmdef.md)
  - [启动管线、会话与生命周期契约](Docs/architecture/lifecycle.md)
  - [ADR-001：契约层存档字节缓冲抽象](Docs/architecture/adr/ADR-001-contracts-save-codec.md) · [ADR-002：8 包拓扑与纯 C# 工具核](Docs/architecture/adr/ADR-002-eight-package-roslyn-tooling.md) · [ADR-003：商业化/在线/隐私边界](Docs/architecture/adr/ADR-003-monetization-online-privacy-boundary.md)
- **模块契约**：[商业化与隐私](Docs/modules/monetization-sdk.md) · [存档与在线同步](Docs/modules/save-and-data.md) · [UI 与 Passive MVP](Docs/modules/ui-system.md) · [资源与配置管线](Docs/modules/resource-and-config.md) · [双账本经济与埋点](Docs/modules/economy-and-analytics.md) · [四端平台差异矩阵](Docs/modules/platform-matrix.md)
- **任务配方（Recipes）**：[新增 UI 功能切片](Docs/recipes/add-ui-feature.md) · [新增广告点位](Docs/recipes/add-ad-placement.md) · [新增内购商品](Docs/recipes/add-iap-product.md) · [新增配置表](Docs/recipes/add-config-table.md) · [存档 Schema 迁移](Docs/recipes/migrate-save-schema.md) · [模块与多端管理](Docs/recipes/manage-modules-and-platforms.md)
- **运维与排错**：[验证体系与 CI 门禁](Docs/runbooks/verification-and-ci.md) · [发版前 Checklist](Docs/runbooks/release-checklist.md) · [报错与排错速查](Docs/runbooks/troubleshooting.md) · [变更日志](CHANGELOG.md)
- **权威旗舰样板**：[Samples/OrbitMergeFlagship/README.md](Samples/OrbitMergeFlagship/README.md)
- **CI 受管需求追溯矩阵**：[Docs/RTM_IDEAL_FRAMEWORK.md](Docs/RTM_IDEAL_FRAMEWORK.md)（历史旧版文档已归档至 `Docs/_archive/2026-12-26-v1/`）
