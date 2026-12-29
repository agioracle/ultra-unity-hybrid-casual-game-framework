# HCGF v2 极简教学样板（Canonical Teaching Starters）

> **面向初级游戏开发者与 AI Agent 的唯一权威示范教科书**。
> 零压测 Lab 代码、零手动组合根接线、零手写二进制序列化；每个垂直切片控制在 **~100 行以内**，5 分钟看懂全部正确用法。

## 三阶段平滑演进一览

| 教学样板 | 适用阶段 | 展示的核心 v2 能力 | 升级至下一阶段的业务重写量 |
| :--- | :--- | :--- | :--- |
| **[01_Prototype](01_Prototype/)** | 核心玩法原型验证 | `[HcgfSave]` 声明式存档、`IGameSave` 原子事务、`IWallet` 经济与兑换、`[HcgfFeature]` / `[HcgfWindow]` 全自动装配、2 文件极简 UI（`ViewBase` + `WindowPresenter<TView>`）、18 行 `HcgfGameScope` | 升级 IAA 时 **0 行重写**（既有存档与钱包完全不变） |
| **[02_IAA](02_IAA/)** | 广告变现（IAA） | 在 `01_Prototype` 基础上零重写增量接入：`IAds.ShowRewardedAsync`（自动冻结报价 + 幂等发奖）、`IAds.TryShowInterstitialAsync`（自动走 12 规则频控）、`IPrivacy` Fail-Closed 隐私同意 | 升级 Hybrid 时 **0 行重写**（`IAds` 自动感应 `no_ads` 权益） |
| **[03_Hybrid](03_Hybrid/)** | 混合变现（IAA + IAP） | 在 `02_IAA` 基础上新增独立 `Shop/` 垂直切片：`IStore.GetProduct` / `PurchaseAsync` / `HasEntitlement("no_ads")` / `RestoreAsync` | 已覆盖完整商业化形态 |

## 推荐阅读顺序（5 分钟上手）
1. 看 [01_Prototype/Assets/Game/Features/TapForge/TapForgeSave.cs](01_Prototype/Assets/Game/Features/TapForge/TapForgeSave.cs)（12 行声明式零 GC 存档）
2. 看 [01_Prototype/Assets/Game/Features/TapForge/TapForgeUseCase.cs](01_Prototype/Assets/Game/Features/TapForge/TapForgeUseCase.cs)（`IGameSave` + `IWallet` 原子发奖与兑换）
3. 看 [01_Prototype/Assets/Game/Features/TapForge/TapForgePresenter.cs](01_Prototype/Assets/Game/Features/TapForge/TapForgePresenter.cs)（`WindowPresenter<TView>` + `BindClick` 自动释放）
4. 看 [01_Prototype/Assets/Game/Bootstrap/GameScope.cs](01_Prototype/Assets/Game/Bootstrap/GameScope.cs)（18 行零样板组合根）
5. 按需对照 `02_IAA`（加 3 行 `IAds`）与 `03_Hybrid`（加 `Shop` 切片用 `IStore`）。

> 需要查看极限故障注入、双槽损坏恢复与并发竞态压测的框架维护者，请前往 [Samples/Verification/OrbitMergeFlagship](../Verification/OrbitMergeFlagship/README.md)。
