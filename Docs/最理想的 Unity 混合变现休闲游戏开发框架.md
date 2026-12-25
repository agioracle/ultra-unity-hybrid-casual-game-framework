如果让我从零设计一套 Unity 混合变现休闲游戏开发框架，同时对它未来五年的演进、多个游戏项目的交付效率、商业化稳定性和维护成本负责，我会把它定位成：

> **一套面向休闲游戏研发的模块化生产平台。让开发者专注于游戏玩法和产品体验，让框架承担工程复杂性，让商业化能力能够随着产品生命周期自然演进。**

我会把目标定得非常高。一个只掌握基础 Unity 开发知识的开发者，能够用它快速完成一款游戏。一支经验丰富的商业游戏团队，也能够用它支撑长期运营、复杂经济系统、多平台发行和规模化生产。

这两个目标必须同时成立。

我重新审视了当前 HCGF `a9b5774` 的源码、架构文档、工程生成器、模块装配和示例工程。当前框架已经建立了相当扎实的基础，但如果完全放开既有实现的约束，我认为仍然有很大的设计空间。

下面是我会真正采用的方案。

---

# 一、首先定义什么叫理想的框架

我会先确定框架必须通过哪些实际开发任务，再决定采用什么技术。

## 1.1 核心目标

| 维度 | 我期望达到的状态 |
|---|---|
| 易用性 | 掌握基础 Unity 知识即可开始开发 |
| 模块化 | 能力可以独立安装、替换、升级和停用 |
| 可复用性 | 同一套模块可以服务不同类型的游戏 |
| 可扩展性 | 开发者无需修改框架源码即可增加新能力 |
| 防呆设计 | 常见错误在编辑、编译和构建阶段即可发现 |
| 轻量化 | 未选择的能力尽可能不进入工程和最终产物 |
| 商业化 | 支持从纯 IAA 平滑演进到 IAA + IAP |
| 数据可靠性 | 崩溃、断网、重启、重复回调均有明确处理机制 |
| 多平台 | 一份业务代码，平台能力独立装配 |
| 可维护性 | 框架升级尽量不影响已上线游戏 |
| 可测试性 | 核心规则可以脱离 Unity 验证 |
| 可观察性 | 开发者能够快速理解系统为何产生某个结果 |

## 1.2 我会设置四个终极验收场景

**场景 A：一个新人开发合成游戏。**

他只需要实现棋盘、合成规则、游戏界面和关卡内容，就可以得到完整的存档、资源管理、音频和广告能力。

**场景 B：一款纯广告游戏已经上线半年。**

现在需要增加免广告商品、钻石购买、账号登录和云存档。原有玩法代码、玩家进度和广告逻辑应当尽可能保持不变。

**场景 C：团队开发第二款完全不同的游戏。**

从合成游戏切换到放置经营游戏，已有签到、任务、商城、活动、广告、支付模块可以直接复用，只需要配置新的产品规则和表现。

**场景 D：第三方开发者为框架开发一个通行证模块。**

他能够独立开发、测试、发布模块，其他游戏团队可以直接安装使用，全程无需修改框架内核和工程生成器。

只要这四个场景有一个始终需要大量框架内部知识，就说明架构还存在改进空间。

---

# 二、整体架构设计

我会采用**模块化单体架构、依赖倒置、垂直功能切分和构建期静态装配**相结合的方式。

保持运行时简单，将复杂性尽可能放到开发工具和构建阶段解决。

```text
┌─────────────────────────────────────────────────────────┐
│                  HCGF Developer Tools                   │
│  创建游戏 · 模块管理 · 配表 · 调试 · 诊断 · 构建 · 升级    │
└─────────────────────────────────────────────────────────┘

┌─────────────────────────────────────────────────────────┐
│                    Game Application                     │
│                                                         │
│    游戏入口   游戏流程   产品策略   模块装配   平台选择     │
├─────────────────────────────────────────────────────────┤
│                     Game Features                       │
│                                                         │
│    核心玩法   主界面   关卡   结算   商城界面   活动界面    │
├─────────────────────────────────────────────────────────┤
│                    Reusable Game Kits                   │
│                                                         │
│    经济   背包   任务   签到   商店   通行证   成就         │
│    广告策略   权益   运营活动   奖励   玩家成长             │
├─────────────────────────────────────────────────────────┤
│                    Capability Contracts                 │
│                                                         │
│    存档   资源   UI   音频   网络   账号   支付   广告      │
├─────────────────────────────────────────────────────────┤
│                     Runtime Services                    │
│                                                         │
│    生命周期   调度   状态机   事务   对象池   事件   诊断    │
├─────────────────────────────────────────────────────────┤
│                       Pure Kernel                       │
│                                                         │
│       基础类型   操作结果   标识   时间   数值   纯算法      │
└─────────────────────────────────────────────────────────┘

              独立适配器，按项目和平台装配

    Unity     Android     iOS     微信     抖音     Backend
```

这是一张职责分层图。真正的源码依赖需要遵守以下关系。

```text
Game.Bootstrap
    ├── Game.Features
    ├── Game.UseCases
    ├── Selected Kits
    ├── Runtime Implementations
    └── Platform Adapters

Game.Features
    └── Game.Contracts

Game.UseCases
    ├── Game.Domain
    ├── Kit Contracts
    └── Capability Contracts

Kits / Adapters / Runtime
    └── Capability Contracts

Capability Contracts
    └── Pure Kernel

Game.Domain
    └── Pure Kernel（按需）
```

**绝大多数开发者日常工作只发生在最上面的三个区域。**

只有框架维护者、模块作者和平台集成开发者需要了解底层实现。

---

# 三、极简内核设计

这是我最想重新定义的部分之一。

理想情况下，框架内核应该非常小，而且长期稳定。

## 3.1 内核只保留真正普适的概念

```text
HCGF.Kernel/
├── Results/
│   ├── OperationResult.cs
│   └── ErrorCode.cs
├── Identity/
│   ├── PlayerId.cs
│   └── OperationId.cs
├── Time/
│   ├── IClock.cs
│   └── TimeRange.cs
├── Mathematics/
├── Collections/
└── Primitives/
```

我会对内核做以下限制。

- 不依赖 UnityEngine。
- 不依赖 VContainer。
- 不依赖 UniTask。
- 不依赖 R3。
- 不依赖 YooAsset。
- 不包含游戏商业逻辑。
- 不包含具体 SDK。
- 不提供全局服务定位器。
- 可以通过独立 .NET 测试工程编译运行。

当前的 [HCGF.Core.asmdef](/Users/agi/Documents/github/unity-hybrid-casual-game-framework/Packages/com.hcgf.framework/Runtime/Core/HCGF.Core.asmdef) 仍然引用 UniTask 和 VContainer，并且允许 UnityEngine 引用。

我会继续拆分这些职责。

但对于已经发布的类型，不直接搬迁导致消费者失效。先建立新的纯内核边界，通过兼容层和新增类型逐渐完成迁移。

## 3.2 区分内核、运行时与默认配置

我希望形成三种不同的概念。

| 层级 | 职责 |
|---|---|
| Kernel | 纯基础类型和算法 |
| Runtime | Unity 环境下的基础运行机制 |
| Preset | 面向特定游戏开发需求的默认组合 |

很多框架会把默认提供的能力逐渐变成所有游戏都必须依赖的能力。

我会严格避免这种情况。

例如：

- 对象池属于运行时能力。
- UI 属于可安装能力。
- 音频属于可安装能力。
- 网络属于可安装能力。
- 回放属于玩法工具库。
- Utility AI 属于算法库。
- 广告和支付属于商业化能力。

即使某项能力在 95% 的游戏中都会使用，也应该允许剩余 5% 的游戏去掉它。

---

# 四、模块化系统是整个框架的核心竞争力

如果只能选择一个方向投入最多精力，我会选择模块化系统。

当前很多 Unity 框架的模块化，主要体现为目录划分、程序集划分和接口抽象。

我希望 HCGF 的模块具备完整的工程生命周期。

## 4.1 每个模块都是一个独立交付单元

以每日签到模块为例。

```text
com.hcgf.kit.checkin/
├── package.json
├── hcgf.module.json
│
├── Runtime/
│   ├── Contracts/
│   ├── Domain/
│   ├── Application/
│   ├── Integration/
│   └── CheckInInstaller.cs
│
├── Editor/
│   ├── CheckInValidator.cs
│   └── CheckInInspector.cs
│
├── Tests/
│   ├── Domain/
│   ├── Integration/
│   └── Fixtures/
│
├── Samples~/
├── Documentation~/
├── CHANGELOG.md
└── README.md
```

并非每个模块都要建立以上所有目录。简单模块只需要保留实际使用的部分。

一个成熟模块应当能够明确回答：

- 它提供什么能力？
- 它依赖什么能力？
- 它在什么平台可用？
- 它拥有哪些数据？
- 它如何初始化和关闭？
- 它如何迁移旧数据？
- 它如何验证安装成功？
- 它被停用后会发生什么？

## 4.2 引入声明式模块描述

我会将当前的 `game_modules.json` 进一步演进为模块自描述机制。

下面是建议的新格式示例，并非当前已经支持的格式。

```json
{
  "id": "hcgf.checkin",
  "version": "1.2.0",
  "displayName": "Daily Check-in",

  "requires": [
    {
      "capability": "save.local",
      "version": "^1.0"
    },
    {
      "capability": "time.clock",
      "version": "^1.0"
    }
  ],

  "provides": [
    "liveops.checkin"
  ],

  "optional": [
    "time.server",
    "analytics.events"
  ],

  "platforms": [
    "android",
    "ios",
    "wechat",
    "douyin"
  ],

  "installer": "CheckInInstaller",

  "save": {
    "key": "liveops.checkin",
    "schema": 2
  },

  "validators": [
    "CheckInValidator"
  ]
}
```

这里最重要的是依赖关系的表达。

签到模块依赖的是时间能力和持久化能力。

它不应该关心当前使用的是哪个具体存档实现，也不应该强制游戏使用某一种经济系统。

## 4.3 从模块依赖进一步演进到能力依赖

例如：

```text
CheckIn
    ├── Requires: Time
    └── Requires: Save

Quest
    └── Requires: Save

Cloud Save
    ├── Requires: Account
    ├── Requires: Network
    └── Requires: Account-capable Save

Purchase
    ├── Requires: Account
    ├── Requires: Store Provider
    └── Requires: Fulfillment
```

每一种能力都可以拥有多个提供者。

```text
IAssetService
    ├── LocalAssetProvider
    ├── YooAssetProvider
    └── CustomAssetProvider

IAdsService
    ├── EditorSimulationProvider
    ├── AndroidAdsProvider
    ├── WeChatAdsProvider
    └── DouyinAdsProvider

ISaveService
    ├── FileSaveProvider
    ├── MiniGameSaveProvider
    └── CustomSaveProvider
```

新增提供者只需要满足能力契约及对应的行为测试。

已有业务代码无需知道具体提供者的存在。

## 4.4 模块系统需要区分五种状态

这是一个非常容易被忽略的问题。

| 状态 | 含义 |
|---|---|
| Available | 当前发行包中存在这个模块 |
| Installed | 当前游戏已经安装这个模块 |
| Registered | 模块已经完成运行时装配 |
| Ready | 模块已经具备某项操作的执行条件 |
| Enabled | 当前产品策略允许使用该操作 |

比如游戏已经安装 IAP 模块，仍然可能出现商店未连接、玩家未登录、商品不可售或者远程暂停销售的情况。

因此，业务代码不能依赖简单的 `HasModule("iap")` 判断是否允许购买。

需要进一步查询具体操作的可用性，同时依然检查最终执行结果。

## 4.5 构建期完成模块装配

我会优先采用以下流程。

```text
选择模块
    ↓
读取模块描述
    ↓
解析版本与依赖
    ↓
检查平台、冲突和提供者
    ↓
生成确定性的安装计划
    ↓
生成 C# 装配代码和程序集引用
    ↓
静态验证
    ↓
运行时验证
```

运行时不需要扫描所有程序集寻找模块，不需要大量反射，也不需要复杂的动态插件加载机制。

这对 IL2CPP 和小游戏平台尤其重要。

### 工程生成器只理解通用规则

当前 [generator.py](/Users/agi/Documents/github/unity-hybrid-casual-game-framework/Tools/creation/generator.py) 中仍存在针对具体模块的服务检查和模板处理逻辑。

理想情况下，未来增加一个通行证、排行榜或者限时活动模块，都不应要求修改 `generator.py`。

**模块的特殊性由模块自身提供，工程生成器负责执行统一协议。**

这是我衡量模块化是否真正成功的关键标准。

---

# 五、游戏工程应该比框架本身简单得多

框架内部可以具备很强的工程能力，但普通游戏开发者每天面对的工程必须清晰、直接。

## 5.1 我会采用这样的游戏目录

```text
Assets/
├── Game/
│   ├── Bootstrap/
│   │   ├── GameEntry.cs
│   │   └── Generated/
│   │
│   ├── Contracts/
│   │
│   ├── Features/
│   │   ├── Home/
│   │   ├── Gameplay/
│   │   ├── Result/
│   │   ├── Shop/
│   │   └── Settings/
│   │
│   ├── Policies/
│   │   ├── RewardPolicy.cs
│   │   ├── AdPolicy.cs
│   │   └── ProgressionPolicy.cs
│   │
│   ├── Shared/
│   ├── Scenes/
│   ├── Editor/
│   └── Tests/
│
├── GameContent/
│   ├── UI/
│   ├── Audio/
│   ├── Levels/
│   └── Characters/
│
└── Settings/

Packages/
├── com.hcgf.kernel/
├── com.hcgf.runtime/
├── com.hcgf.kit.economy/
└── ...

Sources/
├── ConfigSource/
└── ArtSource/

Tools/
```

这里展示的是目标逻辑结构，实际包的物理拆分应依据独立升级需求决定，避免形成大量没有实际价值的小包。

## 5.2 按功能组织代码

我会让每个复杂功能都尽量拥有自己的完整实现。

```text
Features/Gameplay/
├── Domain/
│   ├── Board.cs
│   ├── Piece.cs
│   └── MergeRules.cs
│
├── Application/
│   ├── StartGame.cs
│   ├── MergePiece.cs
│   └── FinishGame.cs
│
├── Presentation/
│   ├── GameplayView.cs
│   └── GameplayPresenter.cs
│
├── Adapters/
│   └── BoardRenderer.cs
│
├── Prefabs/
└── Tests/
```

对于一个简单的设置窗口，则可能只有：

```text
Settings/
├── SettingsView.cs
├── SettingsPresenter.cs
└── Settings.prefab
```

**架构复杂度应当随着功能复杂度增长。**

我不会要求开发者为了实现一个开关，就创建十几个类、多个接口和一套命令系统。

## 5.3 程序集应该表达真实依赖

我实际使用当前工程生成器进行了四组只读推演。

| 游戏配置 | `Game.Features` 预计直接引用数 |
|---|---:|
| 无配表、零选装 | 14 |
| 增加广告 | 15 |
| 广告、IAP、永久权益 | 18 |
| 再增加云存档 | 18 |

这反映的是当前生成规则赋予业务程序集的访问范围，不能据此推断实际包体和运行性能。

我的目标是让一个合成规则程序集在接入广告、支付、账号、云存档之后，依赖数量保持不变。

```text
Game.Merge.Domain
    └── 基础 .NET 类型

Game.Merge.Application
    ├── Game.Merge.Domain
    └── Game.Contracts

Game.Merge.Presentation
    ├── Game.Contracts
    └── HCGF.UI

Game.Bootstrap
    └── 当前游戏使用的所有具体实现
```

当一个游戏增加支付能力时，应该主要影响商业化模块、产品策略和组合根。

合成算法没有任何理由获得访问支付 SDK 的能力。

---

# 六、玩法架构必须支持完全不同类型的游戏

我不会试图定义一个所有休闲游戏都必须继承的 `BaseGame`。

合成、三消、跑酷、塔防、放置经营、物理弹射和割草游戏之间存在非常大的运行模型差异。

统一它们的基础设施具有很高价值，强行统一内部玩法结构会限制开发效率。

## 6.1 提供多种可独立选择的玩法工具

| 工具 | 适合的玩法 |
|---|---|
| Grid | 三消、合成、棋盘、解谜 |
| Simulation | 战斗、放置模拟、数值模拟 |
| State Machine | 游戏流程、角色行为、交互状态 |
| Utility AI | 自动战斗、NPC 决策 |
| Timeline | 关卡事件、技能时序 |
| Rewind | 撤销、回溯、复盘 |
| Spatial Query | 大量单位、范围检测 |
| Spawn System | 波次、刷怪、对象生成 |
| Offline Progress | 放置经营、离线收益 |
| Random | 可复现随机、掉落、关卡生成 |
| Attributes | 属性、加成、装备、Buff |

这些工具应当可以独立使用和组合。

例如三消游戏不需要安装 Utility AI，放置经营游戏不必安装空间查询和战斗模块。

## 6.2 核心玩法尽可能使用纯 C#

以合成游戏为例，我希望开发者可以这样实现规则。

```csharp
public sealed class MergeRules
{
    public MergeResult TryMerge(Piece a, Piece b)
    {
        if (a.Level != b.Level)
            return MergeResult.Rejected();

        if (a.Level >= 12)
            return MergeResult.Rejected();

        return MergeResult.Success(
            new Piece(a.Level + 1)
        );
    }
}
```

这里没有 Unity、UI、存档、广告、支付和 DI 容器。

也不要求为这个类额外创建一个接口。

界面负责采集输入和展示结果，应用层负责调用规则、管理持久化和连接其他功能。

## 6.3 对实时玩法允许高性能实现

对于割草、弹幕、塔防等高频模拟，我会允许使用：

- 连续数组数据。
- 结构体状态。
- 固定时间步长。
- 预分配缓冲区。
- 批量渲染。
- 按需空间分区。
- 平台允许时使用 Burst、Jobs 或 ECS。

不会要求每个子弹、每个敌人、每次伤害都经过事件总线、命令总线和响应式属性。

框架必须允许热路径采用最直接的实现。

同时，小游戏单线程 WebGL 构建需要有明确的兼容路径。

---

# 七、开发者 API 必须分层设计

这是我认为绝大多数框架易用性不足的根本原因之一。

框架经常把内部实现需要的接口，直接暴露给最普通的使用者。

我会设计三个使用层级。

## L1：普通游戏开发者

只理解游戏业务操作。

```csharp
var result = await _dailyReward.ClaimAsync(ct);

if (result.Succeeded)
{
    ShowRewardAnimation();
}
```

开发者不需要在这里理解事务、存档批次、广告回执、重复领取、任务联动和异常恢复。

这些属于对应业务用例的职责。

## L2：高级游戏开发者

能够定制产品规则、创建自己的业务用例、组合多个系统。

```csharp
var batch = _save.BeginBatch();

_wallet.PrepareGrant(batch, reward);
_quests.PrepareAdvance(batch, "win_level", 1);
_progress.PrepareComplete(batch, levelId);

var result = _save.Commit(batch);
```

这里是示意 API。正式实现还需要在同一批次中完成稳定领取 ID 的幂等检查和记录，并区分提交失败与结果未知。

## L3：框架及模块开发者

负责实现底层能力。

```text
ISaveService
IAssetService
IPurchaseService
IAdsProvider
IAccountProvider
ICloudTransport
IModuleInstaller
```

这一层提供完整的扩展点和契约测试。

**简单需求拥有简单入口，复杂需求拥有足够的控制权。**

此外，我不会建立一个全局静态 `Game.Services`，让所有业务代码随时获取任意系统。那会让依赖关系重新变得不可见。

---

# 八、生命周期应该成为框架的一等设计概念

Unity 游戏中的大量问题都可以归结为生命周期和所有权不清晰。

例如：

- 界面已经关闭，异步请求仍然访问 UI。
- 游戏重新开始，上一次战斗的事件仍然存在。
- 玩家切换账号，旧玩家的异步请求写入新玩家存档。
- 广告播放结束后窗口已经销毁，奖励丢失。
- 对象池回收后，旧回调修改了重新租出的对象。

我会建立明确的作用域。

| 作用域 | 典型对象 | 结束条件 |
|---|---|---|
| Application | 平台、日志、资产系统 | 应用关闭 |
| Player | 玩家存档、经济、账号 | 切号或登出 |
| Game Session | 本次游戏流程 | 返回主界面或重启流程 |
| Run | 单局战斗、棋盘、关卡 | 单局结束 |
| Scene | 场景资源 | 场景卸载 |
| Window | UI 交互、订阅 | 窗口关闭 |
| Transaction | 已派发广告、订单、履约 | 完成或进入持久恢复 |

一条非常重要的规则是：

> **取消界面观察，不代表取消已经发生的商业交易。**

窗口可以停止等待购买结果，但支付系统仍然必须继续验证、履约、记录和恢复。

同理，切换玩家时，旧玩家的未决交易必须保留原始归属，不能转交给当前玩家。

## 启动流程也需要进一步演进

当前 [BootPipeline.cs](/Users/agi/Documents/github/unity-hybrid-casual-game-framework/Packages/com.hcgf.framework/Runtime/Bootstrap/BootPipeline.cs) 采用有序启动步骤。

未来我会进一步支持基于依赖关系的启动流程。

```text
                  Platform
                     │
           ┌─────────┴─────────┐
           │                   │
        Session             Assets
           │                   │
       Local Save          Local Config
           │                   │
           └─────────┬─────────┘
                     │
                First Screen
                     │
       ┌─────────────┼─────────────┐
       │             │             │
    Ads Ready    Remote Config   Analytics
```

首屏只等待必要条件。

广告、非关键远程配置、非必要在线服务采用延迟初始化，允许失败降级。

涉及账号归属和商业恢复的操作则设置独立的就绪门槛。

---

# 九、数据与存档系统是框架最重要的可靠性基础

如果这是一个真正用于商业发行的框架，我会在数据系统上投入非常高的设计成本。

## 9.1 首先明确数据归属

我会将数据分为六类。

| 数据类型 | 权威来源 | 示例 |
|---|---|---|
| 本地偏好 | 当前设备 | 音量、画质、震动 |
| 普通游戏进度 | 本地或选装的云进度服务 | 关卡、棋盘、剧情 |
| 临时运行状态 | 当前游戏环境 | 子弹、动画、临时 Buff |
| 商业交易记录 | 商业交易服务及可核对的凭证 | 订单、履约记录 |
| 高价值资产 | 选定的权威账本 | 付费钻石、付费道具 |
| 永久权益 | 经过验证的权益记录 | 去广告、永久会员 |

它们的持久化策略、同步策略、恢复策略和冲突处理方式应当分别定义。

尤其需要避免把玩家全部数据序列化成一个 JSON，然后统一上传和覆盖。

## 9.2 支持不同级别的数据模式

### 模式 A：纯离线

```text
Gameplay
    ↓
Local Save
```

适合快速原型、纯单机游戏和不需要账号的基础 IAA 游戏。

### 模式 B：本地优先 + 云进度

```text
Gameplay
    ↓
Local Save
    ↓
Sync Coordinator
    ↓
Cloud Save
```

支持离线游戏，同一平台的账号可以同步普通进度。

### 模式 C：混合权威

```text
                 Gameplay
                    │
        ┌───────────┴───────────┐
        │                       │
   Local Progress        Commercial Ledger
        │                       │
   Cloud Progress        Verified Backend
```

普通进度仍然允许本地优先。

付费资产、订单和永久权益遵循更严格的权威规则。

### 模式 D：服务端权威

适用于高价值经济、排行榜竞争、交易或者其他需要严格控制状态的产品。

框架能够支持这种模式，但普通 IAA 游戏无需承担相同的后端复杂度。

## 9.3 所有重要业务操作都具备事务语义

例如完成一关：

```text
完成关卡
    ├── 更新关卡进度
    ├── 发放金币
    ├── 增加任务进度
    ├── 更新成就
    └── 记录本次结算 ID
```

这些必要操作必须拥有明确的提交边界。

```text
检查前置条件
      ↓
准备所有状态变更
      ↓
验证约束与重复领取
      ↓
原子提交
      ↓
发布已提交事件
      ↓
UI、音效、动画、埋点
```

不能依靠事件监听器来完成必须成功的奖励发放。

本地事务也不能被误认为能够原子提交远程订单。涉及远端时，需要通过稳定操作 ID、幂等处理、持久回执和恢复协调完成一致性。

## 9.4 必须支持模块级数据迁移

每个模块都拥有自己的数据版本。

```text
Economy          v3
Quest            v2
CheckIn          v1
Progression      v6
BattlePass       v2
```

升级签到模块时，不应该要求迁移整个游戏的所有数据。

一个模块停用后，它的数据应当按照明确的保留策略处理，避免其他模块保存时意外丢弃未知记录。

---

# 十、混合变现必须成为独立的架构体系

这是 HCGF 与普通 Unity 通用开发框架最大的差异化机会。

我认为一个优秀的混合变现框架，不能止步于封装广告和内购 SDK。

它需要理解商业机会、玩家状态、产品策略、商业交易、奖励履约和长期运营之间的关系。

## 10.1 我会将商业化拆成七个职责

```text
Monetization
├── Opportunities     商业机会
├── Eligibility       资格判断
├── Policies          产品策略
├── Decision          决策选择
├── Providers         渠道执行
├── Fulfillment       履约
└── Recovery          恢复与对账
```

### 第一步，玩法产生商业机会

```text
玩家失败
玩家胜利
离线收益领取
体力耗尽
关卡结束
返回主界面
```

玩法层不需要直接决定调用哪个广告 SDK。

### 第二步，产品策略决定应该提供什么

例如玩家失败后，可供选择的产品行为包括：

- 免费复活。
- 激励广告复活。
- 消耗道具复活。
- 展示可购买的复活礼包。
- 直接结束游戏。

由游戏产品策略根据当前状态决定展示哪些选项。

```text
                玩家失败
                   │
             商业机会评估
                   │
      ┌────────────┼────────────┐
      │            │            │
    免费复活     广告复活      道具复活
      │            │            │
      └────────────┼────────────┘
                   │
              玩家主动选择
                   │
               执行与履约
```

框架负责保证资格、执行和履约机制正确。

具体复活次数、奖励倍率、礼包价格由游戏决定。

## 10.2 广告系统需要分层

```text
Ads
├── Rewarded
├── Interstitial
├── Banner
├── Placement
├── FrequencyCap
├── Cooldown
├── Suppression
├── Provider
└── RewardRecovery
```

一个插屏广告的决策可能受到以下条件影响：

- 是否处于新手保护期。
- 玩家是否拥有免广告权益。
- 距离上次广告的时间。
- 上一局是否刚看过激励广告。
- 当前是否为合适的展示场景。
- 远程策略是否允许。
- 渠道是否具备展示能力。

我希望开发者能够在调试窗口直接看到：

```text
Opportunity     LevelCompleted
Placement       ResultInterstitial

Decision        Suppressed

Reasons
  ✓ Tutorial completed
  ✓ Level threshold reached
  ✓ Provider ready
  ✗ Rewarded ad cooldown active

Policy          ads_policy_v18
```

这样，开发者可以快速知道广告为什么没有展示。

这也是防呆设计和可观察性的体现。

## 10.3 商业奖励需要冻结承诺

例如玩家完成关卡，基础奖励为 100 金币，看到观看广告可以获得 3 倍收益。

此时需要保存本次报价。

```text
OperationId      result:10086
BaseReward       100
Multiplier       3
ExtraReward      200
PolicyVersion    18
```

即使广告播放过程中远程策略更新为 5 倍，本次已经承诺的收益仍然按照原报价处理。

紧急停用可以拦截新的派发，已经发生的有效履约继续处理。

当前 Samples 中的 [ResultRewardService.cs](/Users/agi/Documents/github/unity-hybrid-casual-game-framework/Samples/Assets/Game/Features/Progression/Scripts/ResultRewardService.cs) 和相关结算策略已经实践了其中一些重要机制。

我会进一步将可复用的报价、派发、恢复机制提炼成独立基础能力，让其他游戏也能使用。

同时必须明确，如果渠道没有可查询的持久凭证，广告回调在首次可靠落盘前因进程退出而完全丢失，框架无法保证恢复。此时应保留不确定状态和处理策略，不能假定已经完成。

## 10.4 内购系统需要独立的订单生命周期

```text
Created
   ↓
IntentPersisted
   ↓
Dispatched
   ↓
StorePending / Purchased
   ↓
Verified
   ↓
Fulfilled
   ↓
Confirmed
   ↓
Completed
```

任意一个可能产生不确定结果的阶段，都可以进入待恢复状态。

框架应保证：

- 派发前持久化购买意图。
- 重复回调不会重复发货。
- 验证失败不能授予资产。
- 履约提交后确认失败只重试确认。
- 游戏重启后可以按原交易恢复。
- 暂停新销售时仍可处理历史订单。
- 切换账号后不能把旧订单发给新玩家。
- 退款、撤销和权益变化具有明确的处理入口。

对于常见的小型游戏，我会优先提供成熟的标准商业后端参考实现和可替换接口，让团队无需从零设计订单协议。

---

# 十一、IAA 到混合变现的演进应该像增加普通模块一样自然

这是我会作为整个框架长期架构验收的主线。

以下是我建议的不同玩法与商业模式组合，可以切换查看。

## 第一阶段：快速原型

开发者创建一个离线游戏。

```text
√ Core
√ Local Save
√ Assets
√ UI
√ Audio
√ Gameplay
```

不需要账号系统、支付系统和远程配置。

## 第二阶段：IAA 游戏

通过模块管理器增加：

```text
+ Ads
+ Monetization Policies
+ Analytics（可选）
```

原玩法规则保持不变。

## 第三阶段：增加免广告商品

```text
+ Account
+ Purchases
+ Entitlements
+ Store Provider
```

已有玩家仍可进入原有游戏流程，在需要购买时完成登录。

已有存档通过明确的游客导入流程绑定到当前平台账号。

普通进度的云同步可以继续作为独立选项。

## 第四阶段：增加付费货币及长期运营

```text
+ Commercial Wallet
+ Cloud Save
+ Remote Config
+ Offers
+ LiveOps
+ BattlePass
```

此时必须重新审查资产权威来源。

尤其是既能通过 gameplay 产出、又能通过付费购买的同一种货币，需要明确账本归属、消费顺序和迁移策略，避免离线复制及重复消费。

### 身份体系保持平台独立

根据这个框架的产品定位，我会继续保持：

```text
App
  └── App Account / App Save

WeChat
  └── WeChat Account / WeChat Save

Douyin
  └── Douyin Account / Douyin Save
```

平台内部支持账号同步、进度恢复和商业履约。

默认不引入跨 App、微信、抖音的账号绑定和数据互通。

---

# 十二、经济系统设计

经济系统应该成为商业化、运营活动和游戏成长之间的通用基础能力。

## 12.1 统一奖励与消耗表达

```csharp
Reward.Of(
    Item.Coins(100),
    Item.Energy(5),
    Item.Prop("hammer", 2)
);
```

这是建议的上层表达方式。

底层应当支持：

- 多种货币。
- 普通道具。
- 可堆叠物品。
- 唯一实例物品。
- 限时道具。
- 体力恢复。
- 容量上限。
- 溢出处理。
- 消耗约束。
- 资产来源记录。
- 奖励幂等。
- 组合奖励。
- 权威资产的远程履约。

## 12.2 经济系统只处理资产变化

签到系统决定玩家是否有资格签到。

任务系统决定任务是否达成。

商店系统决定玩家购买的商品内容。

经济系统负责验证和执行对应资产变化。

```text
CheckIn ──────┐
Quest ────────┤
Level ────────┼──→ Reward / Cost ──→ Economy
Shop ─────────┤
BattlePass ───┘
```

但签到、任务等模块仍然可以独立存在，由游戏应用层组合经济系统。

这样，即使某款游戏没有金币和背包，也可以使用签到模块发放关卡解锁、角色皮肤或者其他自定义能力。

## 12.3 提供经济诊断工具

我希望可以随时查看：

```text
Gold Changes

+100   LevelComplete    Level 18
+200   RewardedAd       Result 18
 -50   HeroUpgrade      Hero 3
 +30   DailyCheckIn     Day 7
```

通过来源、操作 ID、策略版本和时间关联变化。

开发阶段还可以模拟不同的关卡奖励、体力恢复速度、付费商品和消耗模型，帮助产品团队验证经济循环。

---

# 十三、配置系统应该真正服务于策划和开发者

我会延续目前每个游戏只选择一种主要配置源的设计。

```text
Create Game

Config Source
  ○ None
  ○ JSON
  ○ Excel
```

游戏内表格和多语言配置统一遵循选择的配置来源。

## 13.1 配置管线

```text
JSON / Excel
      ↓
Schema Validation
      ↓
Cross-table Validation
      ↓
Typed C# Generation
      ↓
Runtime Data
      ↓
Asset Binding
      ↓
Runtime Validation
```

所有解析、类型转换和关联检查尽量在导出阶段完成。

例如商品引用了不存在的道具，应该直接定位到源文件、工作表、行和列。

```text
ShopProducts.xlsx
Sheet: Products
Cell: F28

Unknown item ID "diamond_pack_01".

Referenced by product "starter_bundle".
```

开发者无需启动游戏后再追踪空引用。

## 13.2 远程配置独立于静态配置

我会将配置拆分成以下职责。

| 配置 | 作用 |
|---|---|
| Static Config | 游戏内容、关卡、道具、基础数值 |
| Remote Config | 远程参数、功能开关 |
| Experiment Config | 实验分组和测试参数 |
| Session Snapshot | 当前局生效的规则快照 |
| Emergency Switch | 紧急停用和风险控制 |

远程配置必须具备类型检查、取值范围约束、默认值、版本记录和回退机制。

对于商业承诺、关卡结算以及已开始的活动，还需要明确配置更改的生效边界。

---

# 十四、资源和 UI 系统设计

## 14.1 资源系统

保留 YooAsset 作为成熟的可选资源后端，同时提供轻量的本地资源实现和统一的资源契约。

```text
IAssetService
├── Load
├── Instantiate
├── Preload
├── Release
└── Diagnostics
```

所有资源使用都具有明确所有权。

```csharp
using var lease =
    await _assets.LoadAsync<GameObject>(address, ct);
```

以租约表达资源持有关系的方向值得继续保留。

还需要提供：

- 分组预加载。
- 加载优先级。
- 并发限制。
- 场景资源作用域。
- 内存压力处理。
- 对象池容量限制。
- 资源重复加载合并。
- 泄漏诊断。
- 资源预算检查。
- 资源依赖分析。

开发环境中，我希望可以直接看到某张纹理当前被哪个界面、场景或对象池持有。

## 14.2 UI 系统

我会继续采用以 uGUI 为默认实现的被动 View + Presenter 模式。

但 UI 框架需要进一步降低常见窗口的创建成本。

```text
HCGF → Create Feature → UI Window
```

输入：

```text
Name: Settings
Layer: Popup
Cache: Enabled
Animation: Scale
```

自动生成：

```text
SettingsView.cs
SettingsPresenter.cs
Settings.prefab
SettingsRegistration.g.cs
SettingsPlayTests.cs
```

业务开发者主要完成：

1. 编辑 Prefab。
2. 绑定界面组件。
3. 编写交互逻辑。
4. 获取和更新业务状态。

框架负责层级、遮罩、安全区、返回键、动画、生命周期和资源回收。

## 14.3 UI 动画和反馈作为独立工具

我还会提供可选的休闲游戏表现工具：

- 数字滚动。
- 飞金币。
- 奖励展示。
- 按钮反馈。
- 弹窗过渡。
- 连击反馈。
- 震动。
- 音效联动。
- 引导遮罩。
- 飘字和提示。

框架负责机制，游戏负责美术表现和节奏。

---

# 十五、LiveOps 与实验体系

这是我认为理想框架需要大幅拓展的方向。

一款混合变现休闲游戏真正进入长期运营后，大量研发工作会发生在运营活动和产品实验上。

## 15.1 可复用运营模块

| 模块 | 通用机制 |
|---|---|
| Daily Check-in | 周期、补签、领取记录 |
| Quest | 条件、进度、领取 |
| Achievement | 成就状态、里程碑 |
| Battle Pass | 经验、等级、免费与付费轨道 |
| Limited Event | 活动时间、状态、奖励 |
| Offer | 商品展示资格、限购、有效期 |
| Season | 赛季、重置、历史记录 |
| Mail | 消息、附件、领取 |
| Leaderboard | 排行榜客户端契约及适配 |
| Energy | 恢复、消耗、补充 |

这些模块应当共享时间、交易、存档和诊断等基础能力。

每个模块仍然可以独立安装。

## 15.2 A/B 实验

提供统一实验服务。

```text
Experiment
├── Assignment
├── Eligibility
├── Parameter
├── Exposure
├── Persistence
└── Diagnostics
```

实验分组应当稳定，曝光需要明确记录，配置应当能够追溯。

例如：

```text
实验名称        ResultMultiplier
实验分组        Group B
奖励倍率        3
首次曝光        Level 5
策略版本        12
```

产品团队可以通过统一机制实验激励广告位置、奖励倍率、难度、资源消耗和商品展示。

具体实验决策和商业策略仍然由游戏掌握。

---

# 十六、分析、埋点与可观察性

商业游戏框架应该知道如何接入数据分析，但不应强制绑定某个分析厂商。

## 16.1 统一业务事件

```csharp
_analytics.Track(new LevelCompleted
{
    LevelId = levelId,
    Duration = duration,
    Attempt = attempt,
    Result = result
});
```

通过适配器转发到具体分析服务。

```text
Game Events
     ↓
Analytics Pipeline
     ├── Schema Validation
     ├── Consent & Privacy
     ├── Filtering
     ├── Buffering
     └── Provider
```

支持离线缓存、批量提交、采集开关、字段校验和敏感信息过滤。

埋点系统故障不应该改变游戏业务结果。

## 16.2 操作级诊断

每次重要操作都拥有可关联的 ID。

```text
Operation: result:10086

12:00:00.120  Result committed
12:00:02.310  Reward selected
12:00:02.320  Intent persisted
12:00:02.400  Ad dispatched
12:00:32.100  Reward observed
12:00:32.130  Grant committed
12:00:32.150  UI notified
```

当玩家反馈看完广告没有得到奖励时，可以很快定位具体中断阶段。

诊断记录应当容量有界、按需采集、避免包含原始凭证和个人敏感信息。

---

# 十七、开发工具应该占据框架至少同等重要的位置

如果让我重新规划 HCGF 的资源投入，我会将开发工具与运行时架构放在同等优先级。

因为开发者每天真正接触的是 Unity Editor。

## 17.1 统一的 HCGF 工作台

```text
HCGF
├── Dashboard
├── Create Game
├── Manage Modules
├── Create Feature
├── Config Center
├── Resource Center
├── Platform Manager
├── Simulation Center
├── Diagnostics
├── Project Doctor
├── Build & Release
└── Upgrade Framework
```

开发者没有必要记忆大量 CLI 命令。

Editor 和 CLI 调用同一套底层实现，避免两套工具行为分叉。

## 17.2 Create Game 应该非常简单

第一步，游戏基础信息。

```text
Game Name       Merge Garden
Game ID         com.studio.mergegarden
```

第二步，选择游戏需要的能力。

```text
Preset
  ○ Minimal
  ○ Casual
  ● IAA
  ○ Hybrid
  ○ Custom
```

第三步，选择可选模块和配置来源。

第四步，选择目标平台。

第五步，预览项目将获得什么。

```text
Selected modules           8
Automatically required     3
Development simulations    1
Missing production SDKs    1
Configuration              Excel
Targets                    Android / WeChat
```

每一个自动增加的依赖都应该能够解释原因。

## 17.3 Manage Modules

模块管理界面应支持：

- 安装。
- 预览变更。
- 查看依赖关系。
- 查看反向依赖。
- 替换提供者。
- 升级。
- 停用。
- 检查数据影响。
- 在安全条件满足时移除。
- 中断恢复。

其中物理卸载需要谨慎。

如果存在未决订单、未迁移数据、还有其他模块依赖它，就必须拒绝直接卸载，或者提供保留恢复能力的停用方案。

## 17.4 Project Doctor

这是我最希望加入框架的工具之一。

提供一键工程健康检查。

```text
Project Doctor

Architecture                 PASS
Module Dependencies          PASS
Dependency Injection         PASS
Save Schema                  PASS
Config References            PASS
Asset Addresses              PASS
Platform Compatibility       PASS

Commercial Readiness         ERROR
  Development store provider is active.

UI Registration              WARNING
  ShopWindow has no close action.

Memory Budget                WARNING
  IconAtlas exceeds the selected profile.
```

每个问题都应该提供：

- 问题位置。
- 出现原因。
- 实际影响。
- 修复方式。
- 可以安全自动修复时提供对应操作。

有经验的框架开发者知道需要检查什么，新人也应该能够得到同样的检查结果。

---

# 十八、模拟器应该成为核心开发体验

我希望开发者没有安装任何广告、支付和账号 SDK，也能完整开发和验证游戏的商业流程。

## Simulation Center

```text
Identity
  Player        Guest / Account A / Account B

Network
  Mode          Online / Offline / Slow / Timeout

Advertising
  Rewarded      Success / Cancel / Failed / No Fill
  Callback      Normal / Duplicate / Delayed / Lost

Purchase
  Status        Success / Pending / Rejected
  Confirm       Success / Response Lost

Storage
  Capacity      Normal / Full
  Commit        Success / Failed / Indeterminate

Time
  Offset        +7 Days

Remote Config
  Profile       Default / Experiment B / Emergency Stop
```

进一步可以保存故障场景。

例如：

```text
购买成功
→ 服务端履约完成
→ 客户端丢失响应
→ 强制退出
→ 重启
→ 切换账号
→ 切回原账号
→ 恢复购买
```

最终自动断言：

- 购买只派发一次。
- 资产只授予一次。
- 原玩家获得正确资产。
- 其他玩家资产保持不变。
- 未决订单正确收敛。

这类工具对商业游戏开发的实际价值非常高。

当然，模拟器验证只能证明对应协议和业务处理逻辑，真实渠道 SDK、设备行为和平台审核仍需独立验证。

---

# 十九、多平台架构

我会延续当前主工程与目标平台工程分离的基本路线。

```text
Main Game
├── Game Code
├── Game Content
├── Game Config
├── Shared Packages
└── Platform Definitions

TargetPlatforms/
├── Merge Garden_Android/
├── Merge Garden_iOS/
├── Merge Garden_WeChat/
└── Merge Garden_Douyin/
```

## 19.1 业务代码统一

业务代码通过能力接口访问平台服务。

```csharp
await _haptics.PlayAsync(...);

await _ads.ShowRewardedAsync(...);

await _recorder.ShareAsync(...);
```

针对只有特定平台提供的能力，明确处理不可用状态。

避免在业务代码中散布：

```csharp
#if UNITY_ANDROID
#elif UNITY_IOS
#elif WECHAT_MINIGAME
#elif DOUYIN_MINIGAME
#endif
```

条件编译应当尽量集中在平台适配层和装配层。

## 19.2 平台配置具备独立所有权

| 主工程管理 | 目标平台管理 |
|---|---|
| 游戏源码 | 平台 SDK |
| 公共资源 | 渠道配置 |
| 配置表 | 本地签名及凭证引用 |
| 通用框架 | 特定平台构建设置 |
| 模块选择 | 平台适配器覆盖 |
| 资产地址 | 本地构建产物 |

同步时保证平台专属输入不被覆盖。

## 19.3 平台能力与预算

建立独立的平台描述。

```text
Platform Profile
├── Supported Capabilities
├── SDK Requirements
├── Threading Model
├── Storage Backend
├── Asset Constraints
├── Memory Budget
├── Build Settings
└── Release Validators
```

小游戏的单线程限制、内存预算、资源限制和 SDK 裁剪问题应当在模块选择及开发阶段即可暴露。

不要等到最终导出时才发现一个模块无法在目标平台运行。

---

# 二十、性能设计原则

理想的框架应该有明确的性能约束，同时避免为所有游戏引入复杂优化。

我会坚持以下原则。

### 1. 空闲时尽量零开销

没有运行任务的模块，不应该持续执行无意义的 `Update`。

### 2. 高频路径避免分配

战斗模拟、寻路、子弹、碰撞、对象池等路径避免临时集合、装箱和不必要的闭包。

### 3. 响应式编程用在合适的地方

R3 非常适合：

- UI 状态。
- 玩家属性。
- 设置变化。
- 低频业务事件。

高频模拟应根据实际负载选择直接的数据访问方式。

### 4. 资源具备预算和淘汰策略

不能仅靠对象池和缓存解决性能问题。没有明确容量限制的缓存，本身就可能成为内存问题。

### 5. 每个模块都应该可以量化成本

```text
Module Cost Report

                Startup   Memory   Package   Frame
Economy
Quest
Ads
Cloud
BattlePass
```

记录真实测量结果，包括增装模块前后的变化。

### 我会重点追踪的指标

| 指标 | 关注内容 |
|---|---|
| 首屏可交互时间 | 必要启动步骤、资源和 SDK 等待 |
| 框架空闲 GC | 稳态生命周期是否产生分配 |
| 单局峰值内存 | 资源和临时数据是否可控 |
| 场景往返内存 | 是否存在持续增长 |
| 存档 P95/P99 | 主线程阻塞和异常慢提交 |
| 包体增量 | 每个选装模块的实际代价 |
| 编译时间 | 修改玩法后的反馈速度 |
| 模块安装时间 | 新增能力的工程成本 |

具体阈值按 Android、iOS、微信和抖音的目标设备分别确定。

在获得真实设备数据之前，不承诺未经验证的性能数字。

---

# 二十一、框架升级必须从第一天就设计好

很多框架在第一个游戏开发时非常好用，到了第三个、第五个游戏，就开始出现大量不同版本的复制代码，最后无法统一升级。

我会从工程所有权上解决这个问题。

## 21.1 文件所有权严格划分

| 类型 | 所有者 | 升级策略 |
|---|---|---|
| Framework Package | 框架 | 版本替换 |
| Module Package | 模块 | 独立升级 |
| Generated Files | 生成器 | 根据输入重新生成 |
| Starter Files | 游戏团队 | 首次创建后归游戏 |
| Game Code | 游戏团队 | 永远不自动覆盖 |
| Game Config | 游戏团队 | 显式迁移 |
| Platform SDK | 平台工程 | 独立维护 |
| Save Data | 玩家 | 版本化迁移与恢复 |

例如当前生成器仍会维护 `StarterPlayTests.cs` 中的部分内容。

我会把它进一步拆分。

```text
Tests/
├── StarterPlayTests.cs        游戏团队所有
└── Generated/
    └── ModuleChecks.g.cs      框架生成器所有
```

所有生成文件都明确标识为生成文件，必要时使用 `.g.cs`。

开发者无需阅读文档才能知道哪些文件可以修改。

## 21.2 引入工程锁定清单

```text
game-profile.json
game-platforms.json
hcgf-lock.json
```

锁定清单记录：

- 框架版本。
- 生成器版本。
- 已解析模块版本。
- 实际提供者。
- 模块依赖关系。
- 受管文件摘要。
- 模块数据版本。
- 迁移记录。

## 21.3 升级采用可预览、可验证、可恢复机制

```text
读取当前工程
      ↓
分析版本差异
      ↓
计算迁移计划
      ↓
检查业务定制和冲突
      ↓
生成独立升级副本
      ↓
执行代码及数据迁移
      ↓
运行验证
      ↓
输出升级报告
```

现有的 IAA 到 Hybrid 工具可以继续作为商业模式升级入口。

框架版本升级需要一套独立的迁移机制，明确支持哪些源版本、哪些目标版本、哪些情况必须人工合并。

---

# 二十二、测试体系需要覆盖实际游戏生命周期

我会建立七层测试。

| 层级 | 验证内容 |
|---|---|
| L1 纯规则测试 | 玩法算法、经济计算、条件、掉落 |
| L2 模块测试 | 模块行为、自身数据与迁移 |
| L3 契约测试 | 不同提供者的一致性 |
| L4 组合测试 | 多模块装配、物理裁剪、依赖关系 |
| L5 Unity 集成测试 | EditMode、PlayMode、场景和资源 |
| L6 故障与恢复测试 | 崩溃、重启、丢响应、切号、旧存档 |
| L7 平台与发行测试 | 导出、IDE、真机、实际 SDK、渠道 |

## 22.1 保留一个完整可玩的 Samples

我赞同当前保留一个独立完整示例工程的方向。

这个示例应该展示：

- 完整游戏流程。
- 主界面与关卡。
- 角色成长。
- 经济系统。
- 签到任务。
- 激励广告。
- 插屏。
- 内购。
- 永久权益。
- 云进度。
- 配置与多语言。
- 商业恢复。
- 调试工具。

它是完整的产品参考实现。

## 22.2 使用多个轻量消费者验证通用性

另外维护：

```text
Verification Consumers
├── Merge
├── Idle
├── Runner
├── Puzzle
├── Action
└── CustomModuleAuthor
```

这些消费者用于证明框架能够适应不同类型的游戏。

它们不需要变成多套完整的游戏模板，也不需要承担完整游戏的美术及维护成本。

## 22.3 必须验证真实的新手开发体验

除了自动化测试，我会专门让只有基础 Unity 知识的开发者完成以下任务。

| 任务 | 建议验收目标 |
|---|---:|
| 创建工程并看到可交互首屏 | 5 分钟 |
| 新增一个带交互的窗口 | 10 分钟 |
| 新增可持久化的金币 | 15 分钟 |
| 实现不能重复领取的奖励 | 30 分钟 |
| 接入模拟激励广告 | 15 分钟 |
| 增装签到模块 | 10 分钟 |
| 创建一个简单独立模块 | 60 分钟 |

以上是我建议预设的目标，尚未经过真人实验验证。

实际测试需要分别记录操作时间、Unity 导入等待时间、求助次数、错误次数和任务完成率。

这比单纯统计框架有多少 API、多少模块更有意义。

---

# 二十三、我会如何选择第三方技术

我不会为了追求完全自主而重写所有成熟基础设施。

| 技术 | 我的选择 | 定位 |
|---|---|---|
| Unity | 保留当前受支持基线，独立规划升级 | 游戏引擎 |
| UniTask | 保留 | Unity 异步基础设施 |
| VContainer | 保留 | 默认依赖注入实现 |
| YooAsset | 保留并可替换 | 资源管理后端 |
| R3 | 保留，限制使用范围 | 响应式状态与 UI，Passive MVP 设计模式 |
| uGUI | 默认支持 | UI 实现 |
| TextMeshPro | 保留 | 文本 |
| PrimeTween 等动画库 | 可选适配 | 动画表现 |
| Jobs / Burst | 按游戏和目标平台选择 | 高性能玩法 |
| Roslyn | 强化 | 静态规则和错误诊断 |

第三方库的类型尽量限制在确实需要的边界。

我也不会为了隐藏一个成熟库，机械地给它的全部 API 再套一层同名接口。

只有需要稳定契约、模拟、替换、跨平台或者控制生命周期的地方才建立抽象。

---

# 二十四、对当前 HCGF 的重新评价

结合当前仓库的实际实现，如果我是这套框架的长期负责人，我不会推倒重来。

目前已经具备一批值得长期保留的设计。

## 24.1 值得保留并继续强化的部分

- `Create Game` 的干净宿主模式。
- 独立完整的 Samples。
- `Manage Modules` 的增量装配。
- 主工程与目标平台工程隔离。
- VContainer 组合根。
- 被动 MVP UI。
- 存档批次和快照恢复。
- 账号归属与游客迁移。
- 商业交易幂等和待恢复状态。
- 云存档冲突处理。
- 广告报价冻结。
- 资源租约与对象池。
- Roslyn 静态架构检查。
- API 基线与独立消费者验证。
- 隔离 Unity 验证工程。
- JSON / Excel 配置选择。

这些能力已经覆盖了很多通用 Unity 框架没有深入解决的问题。

## 24.2 我最希望继续重构的部分

| 优先级 | 当前设计 | 理想目标 |
|---|---|---|
| P0 | 部分基础能力固定内置 | 最小必需内核与可选默认组合 |
| P0 | 中央模块目录与部分特殊处理 | 模块自描述、独立发布、通用装配 |
| P0 | 较宽泛的 Game.Features 引用 | 业务功能仅引用必要契约 |
| P0 | 生成文件与启动模板边界不完全清晰 | 文件所有权完全明确 |
| P0 | 开发者需要了解较多底层细节 | 分层 API 与功能生成工具 |
| P1 | 有序启动流程 | 基于依赖和实际需要的启动 |
| P1 | 已具备成熟的商业交易基础 | 独立可复用的商业决策与履约体系 |
| P1 | 开发模拟能力分布在多个入口 | 统一模拟和故障注入中心 |
| P1 | 模块主要支持增装 | 完整的版本、替换、停用和迁移 |
| P1 | 多项检查工具 | 统一 Project Doctor |
| P2 | 基础经济、任务、签到 | 更完整的经济和 LiveOps 模块生态 |
| P2 | 基础运行诊断 | 操作级追踪与工程性能预算 |
| P2 | 商业模式升级工具 | 独立的框架跨版本升级体系 |

特别说明，当前 [架构演进实施方案](/Users/agi/Documents/github/unity-hybrid-casual-game-framework/Docs/ARCHITECTURE_ROADMAP.zh-CN.md) 已经将阶段 0–6 的工程任务标记为实现完成。这里讨论的是进一步提高架构上限的方向，其中部分目标与既有设计一致，部分则需要新的工程机制。

---

# 二十五、真正实施时，我会分七个阶段

我不会同时铺开所有模块。

先证明架构能够支撑长期复用，然后扩大模块生态。

| 阶段 | 核心工作 | 完成标准 |
|---|---|---|
| M0 基线 | 冻结 API、消费者、存档、开发体验和性能基线 | 改造前后可比较 |
| M1 内核 | 纯内核、运行时边界、最小装配、文件所有权 | 离线玩法可独立运行 |
| M2 模块系统 | 自描述、依赖解析、安装、版本、提供者 | 外部模块无需修改生成器即可安装 |
| M3 游戏开发体验 | 功能脚手架、分层 API、生命周期、工作台 | 新人独立完成完整功能 |
| M4 数据与商业化 | 事务、资产权威、商业决策、订单恢复 | IAA 到 Hybrid 完整演进 |
| M5 生产工具 | 模拟器、Project Doctor、性能、升级 | 可独立定位和恢复常见故障 |
| M6 模块生态 | LiveOps、玩法工具、更多适配器、发行验证 | 多游戏复用与实际渠道验证 |

## 第一阶段我会具体修改哪些地方

| 位置 | 工作内容 |
|---|---|
| `Packages/com.hcgf.framework/Runtime/Core/` | 持续分离纯类型、运行时和能力契约 |
| `Tools/creation/game_modules.json` | 演进到模块自描述和能力声明 |
| `Tools/creation/game_plan.py` | 加入提供者、平台、版本与冲突解析 |
| `Tools/creation/generator.py` | 消除具体模块特殊分支，分离生成文件 |
| `Tools/manage_modules.py` | 引入模块生命周期和文件所有权 |
| `Tools/creation/templates/Game/` | 缩小默认业务程序集依赖 |
| `Assets/Editor/` | 统一工作台和工程诊断 |
| `Tools/verification/contracts/` | 增加能力与模块行为契约 |
| `Tools/tests/compositions/` | 扩大独立游戏与外部模块作者验证 |

每一步都保留迁移路径和独立验证，能够在进入下一阶段前判断收益是否值得继续投入。

---

# 二十六、哪些东西我会坚决避免

理想框架也需要有明确的克制。

我会避免以下设计。

1. **万能 GameManager**，所有系统都通过它访问。
2. **万能事件总线**，所有业务交互都依赖事件。
3. **万能 Command**，每次简单方法调用都必须封装成命令。
4. **万能 BaseGame**，强制不同类型玩法继承同一种流程。
5. **过度接口化**，每个普通类都配一个没有替换需求的接口。
6. **过度响应式编程**，高频状态变化产生大量间接调用和分配。
7. **默认安装所有能力**，再通过开关隐藏未使用模块。
8. **强制联网架构**，让纯广告游戏承担完整商业后端成本。
9. **全局可变静态状态**，导致切号、重启和测试难以隔离。
10. **运行时反射式自动装配**，增加小游戏和 IL2CPP 的不确定性。
11. **框架掌握具体游戏数值**，阻碍跨游戏复用。
12. **无法解释的自动化**，开发者出现问题时无法追踪生成结果。
13. **为了兼容无限保留历史实现**，让内核长期背负已经废弃的结构。
14. **将 AI、热更新、ECS 等技术作为所有游戏的强制基础设施**。

判断一项抽象是否值得加入，我只会问三个问题：

- 它是否消除了真实存在的重复工作？
- 它是否降低了错误发生的概率？
- 它是否降低了未来变化的成本？

如果没有，就暂时不加入。

---

# 二十七、我最终希望 HCGF 成为什么

如果由我长期负责，我希望最终可以将 HCGF 划分为五个相互配合的产品。

| 产品 | 主要价值 |
|---|---|
| **HCGF Runtime** | 轻量、稳定、可靠的游戏运行基础 |
| **HCGF Modules** | 可以跨游戏复用的功能模块生态 |
| **HCGF Studio** | 面向普通 Unity 开发者的可视化研发工具 |
| **HCGF Commerce** | 广告、内购、权益、履约及后端协议 |
| **HCGF Verification** | 自动化测试、故障模拟、平台验证和发行保障 |

它们共享稳定契约，也允许分别演进。

最后，我认为整套设计中最重要的是以下五句话。

**第一，框架的能力可以越来越强，但创建一个最简单游戏的成本不能随之增长。**

**第二，每增加一个模块，都应该减少未来游戏的重复开发工作，同时保持其他模块的独立性。**

**第三，玩法开发者应该主要思考游戏是否好玩，框架承担那些每款游戏都需要解决的工程问题。**

**第四，一款成功的纯广告游戏，应该能够在保留原有玩法和玩家数据的前提下，逐步成长为长期运营的混合变现游戏。**

**第五，最好的防呆设计，是让开发者沿着最自然、最简单的开发路径，就能得到正确、可靠、可维护的实现。**

如果要我选出下一轮 HCGF 架构改造最值得优先攻克的三个方向，我会选择：

1. **真正独立、可交付、可组合的模块系统。**
2. **极简的游戏开发体验与强大的编辑器工程工具。**
3. **覆盖游戏完整生命周期的数据与混合变现架构。**

这三个方向决定了 HCGF 最终能够达到的高度。

---
