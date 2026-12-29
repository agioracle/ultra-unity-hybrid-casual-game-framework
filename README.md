# HCGF Ultra — Unity 混合变现游戏模块化开发平台

HCGF Ultra 面向 Unity 2022.3 LTS 的广告与内购混合变现游戏。仓库包含框架宿主、独立游戏样本、开发工具和 Go 参考后端，提供 Android、iOS、微信小游戏与抖音小游戏的配置和适配入口。

**开发集成已完成，生产发布尚未通过。** [验收报告](Samples/Verification/OrbitMergeFlagship/Acceptance.md)汇总各阶段证据。纳入的 137 项本地开发行为均有用法和验证记录，包含模拟与专项测试，未在每个平台逐项执行。正式身份、广告、支付、生产网络、设备性能等见[十组发布待办](Samples/Verification/OrbitMergeFlagship/ReleaseGates.md)。微信首触丢失和坐标偏移保留为 P1，发布前需要人工鼠标及 Android、iOS 真机复核。

## 从哪里开始

| 目标 | 打开位置 | 预期结果 |
|---|---|---|
| 新人 / AI 首选样板（v2） | [Samples/Starters](Samples/Starters/README.md)（`01_Prototype` → `02_IAA` → `03_Hybrid`） | 体验 `[HcgfSave]` + `IGameSave` + `IWallet` + `IAds` + `IStore` + 18 行 `HcgfGameScope` 零手改自动装配 |
| 运行框架宿主 | 在 Unity Hub 添加仓库根目录，打开 [Boot.unity](Assets/Game/Scenes/Boot.unity) | 启动本地游客会话、加载存档并执行分阶段启动 |
| 体验回归验证工程 | 单独添加 [Samples/Verification/OrbitMergeFlagship](Samples/Verification/OrbitMergeFlagship/README.md#第一次打开)，打开 OrbitMergeFlagship.unity | 点 Samples 进入五类示例，点 Play Forge Expedition 体验综合流程。保留仓库相对目录以解析本地包 |
| 开发新功能 | [按任务查用法](Samples/Verification/OrbitMergeFlagship/DevelopmentCoverage.md#按任务查找) · [按接口找实现](Samples/Verification/OrbitMergeFlagship/SourceIndex.md) · [按源文件查验证](Samples/Verification/OrbitMergeFlagship/CapabilitySources.md) | 从用例追到契约、示例、失败恢复和测试记录 |
| 接入后端 | [本机 Go 联调](Samples/Verification/OrbitMergeFlagship/README.md#本机-go-联调) · [小游戏 HTTPS](Samples/Verification/OrbitMergeFlagship/README.md#本机-https-联调) · [路由](Server/hcgf-bff/internal/httpapi/router.go) | 以客户端、服务端和 SQLite 读回核对结果。默认样本使用模拟云服务 |

[版本与证据](Samples/Verification/OrbitMergeFlagship/Acceptance.md#本次交付)区分冻结版 `214fd34`、三端共同回归 `5f03bf4`、Trail 清理修复 `3dcaad1` 和原交付代码 `93fee3e`。[合并前回归](Samples/Verification/OrbitMergeFlagship/Acceptance.md#合并前增量回归)记录 `fc6b2ce` 的撤权与广告桥修复，以及 CI 增量检查。后续专项只覆盖各自注明的范围。模块和提供者的[注册索引](Samples/Verification/OrbitMergeFlagship/Validation.md#模块与提供者源码索引)用于查装配，不能据此推算实测通过率。

## 框架组成

- **8 包结构**：1 个无重依赖核心包 + 3 个纯 C# 可选领域包 + 4 个平台/SDK 适配器包，可选模块和适配器程序集使用 `"autoReferenced": false`。
- **纯 C# Roslyn 4.3.1 编译期静态装配**：无 `hcgf.module.json` 双轨漂移，编译期生成 `HcgfGeneratedBootstrap.InstallAll` 并执行 `HCGF001–HCGF014` 架构守卫。
- **单一源码纯 C# 工具内核**：`Packages/com.hcgf.framework/Tools/ToolingCore/` 同时驱动 Unity `HCGF.Studio.Editor` 与无头命令行 `Tools/DotNet/HCGF.Cli`（零 Python 依赖）。
- **存档与商业化**：四桶 A/B 双槽 CRC32 事务存档、Fail-Closed 隐私门控、12 规则可解释广告决策管线、双协议族 IAP（Apple/Google 拉取 + 微信米大师/抖音预下单回调）、两阶段跨桶幂等履约，以及开源 Go + Gin + SQLite 参考 BFF（`Server/hcgf-bff/`）。

## 8 包结构一览

| 分类 | UPM 包路径 | 定位 |
| :--- | :--- | :--- |
| **核心框架（1）** | `Packages/com.hcgf.framework` | 必装底座（`Kernel` / `Contracts` / `Runtime` 含 `Privacy`）+ 8 个 Modules 子目录（`UI`/`Audio`/`Config`/`Network`/`Platform`/`Analytics`/`Debug`/`Economy`）+ Roslyn 分析器 + `ToolingCore`/`Editor` |
| **可选领域（3）** | `Packages/com.hcgf.monetization` | 5 个纯 C# 程序集：`Core` / `Ads` / `Purchases` / `Opportunities` / dev-only `Simulation` |
| | `Packages/com.hcgf.online` | BFF 鉴权与校时、4 模式云存档 CAS、同平台游客迁移 + dev-only `Simulation` |
| | `Packages/com.hcgf.algorithms` | 纯 C# 零 GC 通用玩法算法库（当前含 `UtilityAI`；`RewindBuffer` 位于 `HCGF.Kernel`） |
| **平台/SDK 适配（4）** | `Packages/com.hcgf.adapter.{native,wechat,douyin,yooasset}` | 原生 App、微信 `WeChatWASM`、抖音 `TTSDK`、`YooAsset` 独立适配与条件编译 Bridge |

## 快速验证

两个工程均使用 Unity 2022.3.62f3。从仓库根目录执行。CLI 使用 .NET 9 SDK。全量脚本还需 Unity 编译器、[Go 工具链](Server/hcgf-bff/go.mod)和依赖缓存，隔离测试需要可运行的 Unity Editor。环境和命令参数见[验证指南](Docs/runbooks/verification-and-ci.md)。

```bash
# 快速核对宿主和独立样本。开发样本使用普通 Doctor
dotnet run --project Tools/DotNet/HCGF.Cli -c Release -- doctor --project .
dotnet run --project Tools/DotNet/HCGF.Cli -c Release -- doctor --project Samples/Verification/OrbitMergeFlagship
```

发布前对目标工程另跑 `doctor --release`。当前宿主通过，默认 Samples 预期拦截模拟广告和内购。检查干净检出时，先核对随包分析器，再运行隔离测试。

```bash
# 校验随包分析器、编译、.NET 测试、BaselineGate、CLI 和 Go BFF
HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh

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
- **极简教学样板（v2）**：[Samples/Starters/README.md](Samples/Starters/README.md)
- **框架 QA 回归验证工程**：[Samples/Verification/OrbitMergeFlagship/README.md](Samples/Verification/OrbitMergeFlagship/README.md)
- **CI 受管需求追溯矩阵**：[Docs/RTM_IDEAL_FRAMEWORK.md](Docs/RTM_IDEAL_FRAMEWORK.md)（历史旧版文档已归档至 `Docs/_archive/2026-12-26-v1/`）
