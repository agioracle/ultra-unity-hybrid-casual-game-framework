# HCGF Ultra 目录结构规范（v2 · 主程定稿版）

本文档定义 `ultra-unity-hybrid-casual-game-framework` 的权威目录结构、8 包黄金拓扑、`.asmdef` 裁剪纪律与 8 类文件所有权。

---

## 一、顶层目录（仅 9 个业务/工程根目录）

| 顶层目录 | 所有权 | 职责与边界 |
|---|---|---|
| `Assets/` | `GameCode` / `Starter` / `Generated` / `GameConfig` | 干净游戏宿主模板：`Game/`（程序主战场，3 个默认 `.asmdef` + 垂直切片含专属 Prefab）、`Art/`（美术主战场，跨功能共享资产与分包）、`Settings/`（URP + 四端 Profile） |
| `Packages/` | `FrameworkPackage` | **8 个高内聚本地 UPM 包**：核心框架 1 + 可选业务领域 3 + 平台/SDK 适配器 4 |
| `ProjectSettings/HCGF/` | 受管清单 | `game-profile.json`、`game-platforms.json`、`hcgf-lock.json` |
| `Sources/` | `GameConfig` | `ConfigSource/`（当前工程唯一生效的单一配置源，严禁混放 JSON 与 Luban）与 `ArtSource/`（不进 Unity） |
| `Server/hcgf-bff/` | 标准商业后端 | Go + Gin 标准开源商业后端（`api/openapi.yaml` 契约 + `migrations/*.sql` 独立迁移 + SQLite 单机参考实现与可替换 `Repository` 接口；生产集群化 PG/Redis 需按团队基础设施另行实现 `Repository`） |
| `Samples/OrbitMergeFlagship/` | 独立参考工程 | 独立 Unity 2022.3 旗舰可玩工程（通过 `file:../../Packages/com.hcgf.*` 引用框架包，100% 走 `HcgfGeneratedBootstrap.InstallAll` + R3 Passive MVP + `TMP_Text` + `FileBucketStore` + 真实导出配置） |
| `TargetPlatforms/` | `PlatformSdk` | 隔离的多平台输出工程（保护平台 SDK、签名与渠道配置不被覆盖） |
| `Tools/` | 工具与验证 | `DotNet/`（Roslyn 4.3 Codegen / 纯 `.NET` 桥接工程 `HCGF.Kernel`·`HCGF.Contracts.CompileVerify`·`HCGF.Runtime.PureVerify` / 链接单一源码的 ToolingCore / CLI / BaselineGate / Tests，全部零 NuGet 离线可编）、`Templates/ConfigSource/{JSON,Luban}/`（建项模板与内置 `Luban.dll`）、`Verification/`（多品类轻量消费者 + 场景 D 外部包夹具）、`Scripts/` |
| `Docs/` | 治理真相源 | `ADR/`、`RFC/`、`baselines/`、RTM 需求追溯矩阵与参考迁移矩阵 |

---

## 二、8 个高内聚 UPM 包拓扑（黄金平衡点）

| 分组 | UPM 包名 | 内部结构与 `.asmdef` 原则 | 安装策略 |
|---|---|---|---|
| **核心框架（1 包）** | `Packages/com.hcgf.framework` | • `Kernel/`（`HCGF.Kernel`，纯 `.NET`，0 依赖）<br>• `Contracts/`（`HCGF.Contracts`，按域平铺 `*Contracts.cs`，含 `Privacy`/`Monetization`/`Economy`/`CloudSave`/`Network` 等，零引擎/零 DI）<br>• `Runtime/`（`HCGF.Runtime`，极简必装运行底座，含 Fail-Closed `Privacy/LocalConsentService`）<br>• `Modules/{UI,Audio,Config,Network,Platform,Analytics,Debug,Economy}/`（全部 **`autoReferenced: false`**）<br>• `Tools/{Analyzers,ToolingCore,Editor}/`（单一纯 C# 源码供 Editor 与 CLI 共用）<br>• `Tests/{Editor,PlayMode}/` | 所有游戏必装（零外部重 SDK 依赖） |
| **可选领域包（3 包）** | `Packages/com.hcgf.monetization` | 5 个纯 C# `.asmdef`：`Runtime/{Core,Ads,Purchases,Opportunities,Simulation}/`（全部 **`noEngineReferences: true`**、**`autoReferenced: false`**；`Ads`/`Purchases`/`Opportunities` 间 0 编译互依；`Simulation` 仅限 Editor/DevBuild） | 纯离线原型不安装；纯 IAA 仅启用 `core + ads`；Hybrid 按需启用 `iap + opportunities` |
| | `Packages/com.hcgf.online` | `Runtime/{Bff,CloudSave,Simulation}/`（`HCGF.Online` + dev-only `HCGF.Online.Simulation`，全部 **`noEngineReferences: true`**、**`autoReferenced: false`**）：BFF 鉴权/校时、4 模式云存档 CAS、同平台游客迁移 | 仅需联网后端/云存档/服务端验单时安装，与 `com.hcgf.monetization` 0 编译互依 |
| | `Packages/com.hcgf.algorithms` | `Runtime/UtilityAI/`（经验证零 GC 纯 C# 玩法算法库，`noEngineReferences: true`、**`autoReferenced: false`**） | 需要通用玩法算法库时按需安装 |
| **平台/SDK 适配器（4 包）** | `Packages/com.hcgf.adapter.native`<br>`Packages/com.hcgf.adapter.wechat`<br>`Packages/com.hcgf.adapter.douyin`<br>`Packages/com.hcgf.adapter.yooasset` | 纯 C# Core + 可选条件编译 `Runtime/Bridge/` 直连官方 SDK（微信 `WeChatWASM` / 抖音 `TTSDK` / `YooAsset`，零 `.jslib`） | 按目标发行平台与资源方案安装 |

---

## 三、`Assets/` 团队协作与垂直切片规范

```text
Assets/
├── Game/                         # 【程序主战场】
│   ├── Bootstrap/Generated/      # [Game.Bootstrap] 唯一组合根与受管 .g.cs
│   ├── Core/                     # [Game.Core] noEngineReferences: true（纯玩法 / 跨功能契约 / Luban&JSON 生成 POCO）
│   │   ├── Contracts/
│   │   ├── Rules/
│   │   └── Configs/Generated/
│   ├── Features/                 # [Game.Features] 垂直功能切片（每功能目录自含脚本 + 专属 Prefab！）
│   ├── Policies/                 # 产品商业策略
│   ├── Configs/                  # 导出的运行时配置数据（Tables / Localization / ConfigManifest）
│   ├── Scenes/                   # 唯一场景目录（Boot.unity）
│   ├── Editor/                   # 游戏专属 Editor 工具
│   └── Tests/                    # EditMode + PlayMode（Generated/ 物理分离框架生成测试）
├── Art/                          # 【美术主战场】跨功能共享资产
│   ├── Common/                   # 首包共享字体/图集/通用 UI 控件
│   ├── Audio/                    # 共享音乐与音效
│   └── Bundles/                  # 按分包策略组织的远程资源包
└── Settings/Platforms/           # URP 设置 + 四端 Platform Profile
```

---

## 四、5 条不可突破的目录铁律

1. **零强制税与快速编译**：核心框架包精炼可控；重商业与业务套件独立为领域包；所有可选 `.asmdef` 统一 `"autoReferenced": false`，未选能力 0 装配、0 运行成本。
2. **垂直切片不撕裂**：功能专属 Prefab 与功能代码同目录存放，删除功能即彻底清理，杜绝僵尸资产；跨功能共享资产统一归 `Assets/Art/`。
3. **单一配置源防呆**：`Sources/ConfigSource/` 下只允许存在一种生效源（JSON 或 Luban）；两套建项样板与内置 `Luban.dll` 收纳于 `Tools/Templates/ConfigSource/`。
4. **纯 C# 工具单一源码**：`Packages/com.hcgf.framework/Tools/ToolingCore/` 为唯一物理源码，`HCGF.Studio.Editor` 直接引用，`Tools/DotNet/HCGF.Tooling.Core` 与 `HCGF.Cli` 通过 `<Compile Include>` 链接，零双份漂移、零 Python 依赖。
5. **YAGNI 克制演进**：绝不预建未排期实现的空 Kit 目录，所有新增套件必须随 RFC 与两品类复证按需落盘。
