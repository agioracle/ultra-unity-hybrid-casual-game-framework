# ADR-002：8 包黄金拓扑、纯 C# Roslyn 装配、单一源码工具内核与 Luban 配置管线

- **状态**：已采纳（Accepted — `ultra-unity-hybrid-casual-game-framework` 权威架构决议）
- **日期**：2026-12-24
- **关联文档**：[DIRECTORY_STRUCTURE.md](../DIRECTORY_STRUCTURE.md)、[RTM_IDEAL_FRAMEWORK.md](../RTM_IDEAL_FRAMEWORK.md)、[REFERENCE_MIGRATION_MATRIX.md](../REFERENCE_MIGRATION_MATRIX.md)

## 背景

总结过往两个参考仓库（`unity-hybrid-casual-game-framework` 与 `ideal-unity-hybrid-casual-game-framework`）的实践经验与教训，需在全新项目 `ultra-unity-hybrid-casual-game-framework` 中一次锁定最优的长期工程结构：
- 避免“1 个大包塞进 38 个 `.asmdef`”拖垮 Unity 2022.3 编译与 Domain Reload；
- 避免“拆成 20+ 个碎小 UPM 包”陷入多游戏版本同步地狱；
- 避免 `hcgf.module.json` 与 C# 签名双轨漂移，也避免 Python 工具链门槛；
- 保留参考项目成熟验证的 **Luban** 导表能力与 14 大能力域，并全部按新架构避坑重写。

## 决策

### 1. 8 包黄金拓扑（1 核心 + 3 领域扩展 + 4 独立适配器）
- **`Packages/com.hcgf.framework`**（唯一必装核心框架包，零外部重 SDK 依赖）：
  - 必装底座：`Kernel/`（`HCGF.Kernel`，0 依赖）、`Contracts/{Core,Engine,Commerce}/`（`HCGF.Contracts`，零引擎/零 DI）、`Runtime/`（`HCGF.Runtime`）、`Tools/Analyzers/HCGF.Codegen.dll`。
  - 轻量基础设施模块：`Modules/{UI,Audio,Feedback,Config,Network,Platform,Analytics,Debug}/`（全部强制 **`"autoReferenced": false`**）。
  - 工具层：`Tools/ToolingCore/`（纯 C# 共享工具内核）与 `Tools/Editor/`（Unity `HCGF.Studio.Editor`）。
- **3 个高内聚可选业务领域包**（离线原型不安装，零编译与 `.csproj` 污染）：
  - `Packages/com.hcgf.monetization`（5 程序集商业化套件：Core 权益/履约/归因/护栏、Ads 策略/频控/多道具冻结报价、Purchases 商品目录/双协议 IAP、Opportunities 策略编排、Dev-only Simulation；详见 [ADR-003](ADR-003-Monetization-Online-Economy-Privacy-Boundary.md)）。
  - `Packages/com.hcgf.online`（BFF 鉴权与校时、4 模式云存档 CAS、同平台游客迁移；详见 [ADR-003](ADR-003-Monetization-Online-Economy-Privacy-Boundary.md)）。
  - `Packages/com.hcgf.kits.liveops`（`Rules`、`Economy`、`CheckIn`、`Quest`、`Offer`、`BattlePass`、`LimitedEvent`——各自独立 `noEngineReferences: true` + `autoReferenced: false` `.asmdef`，Kit 间 0 编译互依）。
  - `Packages/com.hcgf.kits.gameplay`（纯 C# 零 GC 玩法算法库：`UtilityAI`、`Rewind`，后续新库须经两品类复证后按需新增）。
- **4 个独立平台与重型 SDK 适配器包**：`com.hcgf.adapter.{native,wechat,douyin,yooasset}`。
- **第三方外部模块（场景 D）**：任意独立 UPM 包（如 `Tools/Verification/ExternalFixtures/com.acme.hcgf.battlepass`），采用与内建模块完全一致的 Roslyn 协议零侵入接入。
- **框架研发宿主 vs 下游游戏工程的包形态说明**：
  - 在本框架研发仓库中，8 个包均置于 `Packages/` 下作为 Unity 本地嵌入式包便于联调开发，并通过全部可选 `.asmdef` 的 **`"autoReferenced": false`** 保持零污染编译；
  - 当通过 `Create Game` 生成下游游戏工程时，默认仅在游戏 `Packages/manifest.json` 中安装 `com.hcgf.framework`（其余 3 个领域包与 4 个适配器包仅在通过 `Manage Modules` 选中时才装入游戏工程）。

### 2. 纯 C# Attribute + Roslyn 4.3 两段式编译期装配（零 JSON 模块描述）
- 废除 `hcgf.module.json` 与自研 JSON 依赖求解器；以 C# 强类型 Attribute（`[HcgfModule]`、`[HcgfProvider]`、`[HcgfCapability]`、`[HcgfRequiresCapability]`、`[HcgfOptionalCapability]`、`[HcgfProvidesCapability]`、`[HcgfModuleSave]`、`[HcgfModuleCategory]`、`[HcgfWindow]`、`[HcgfSelectProvider]`）为唯一元数据真相。
- Stage A 生成模块粒度 `TryInstallModule(moduleId, ...)`；Stage B 统一求解 Provider + Module 能力依赖、执行 Kahn 拓扑排序与 `HCGF013` 循环依赖检测、未激活 Manifest 零实例化、并生成 `RegisteredModuleIds` 与 `RegisteredWindows` 静态元表。

### 3. 单一源码纯 C# 共享工具内核（Editor + Headless CLI）
- `Packages/com.hcgf.framework/Tools/ToolingCore/`（`noEngineReferences: true`，`Editor`）作为唯一物理源码；`Tools/DotNet/HCGF.Tooling.Core.csproj` 与 `Tools/DotNet/HCGF.Cli` 通过 `<Compile Include>` 链接同一份源码。
- 零 Python 依赖，统一承载 `Create Game`、`Manage Modules`、`Config Center`、`Project Doctor`、`Platform Manager`（`TargetPlatforms/` 隔离同步）与 `Upgrade Framework`。
- **纯 `.NET` 离线零 NuGet 构建纪律**：`Tools/DotNet/` 下所有 `.csproj`（含 `HCGF.Codegen`、`HCGF.Tooling.Core`、`HCGF.Cli`、`HCGF.BaselineGate`、纯 `.NET` 桥接工程及测试工程）严禁依赖外部 NuGet `<PackageReference>`，仅使用 .NET SDK 内置库与 Unity 自带的本地 Roslyn DLL，保证 100% 离线可复现构建。

### 4. Luban + JSON 双源配置管线（纯 C# 编排）
- 支持单项目单选 `None / JSON / Excel(Luban)`；两套建项样板与内置 `Luban.dll`（`sha256.json` 校验）位于 `Tools/Templates/ConfigSource/{JSON,Luban}/`，游戏宿主 `Sources/ConfigSource/` 严格仅保留当前生效的单一配置源。
- 纯 C# `ToolingCore/ConfigPipeline` 取代原 Python/`openpyxl` 脚本调用 Luban；生成表类落 `Assets/Game/Core/Configs/Generated/` 且严格纯 POCO（`noEngineReferences: true`，不依赖 `UnityEngine.TextAsset`）。

### 5. `Assets/` 垂直切片与美术分工
- `Assets/Game/` 为程序主战场（仅 3 个默认 `.asmdef`：`Game.Core`、`Game.Features`、`Game.Bootstrap`），`Features/<Feature>/` 采用垂直切片自含专属 Prefab，唯一场景入口 `Assets/Game/Scenes/`；
- `Assets/Art/` 为美术主战场，存放跨功能共享图集/字体/音频/分包资源。

## 后果与权衡

- **收益**：兼具“编译快、升级简、离线零商业税、第三方平权扩展、零 Python 门槛、垂直切片无僵尸资产”六大长期工程优势。
- **约束**：由 `Tools/DotNet/HCGF.BaselineGate` 在每次提交和 CI 中以**零历史豁免**模式强制守护全部边界。
