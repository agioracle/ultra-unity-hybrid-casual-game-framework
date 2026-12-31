# HCGF v2 教学样板

先运行 [01_Prototype](01_Prototype/)，再对照两个商业化切片学习广告和内购。三个目录共用程序集名，不能同时复制到同一个 Unity 项目。

## 运行 TapForge

从仓库根执行 `./Tools/Scripts/run_unity_tests.sh starter`。脚本将宿主的包和项目设置、原型的 `Assets/Game` 与[测试程序集](../../Tools/Verification/StarterPlayMode/)复制到隔离工程。PlayMode 测试在空场景创建 `GameScope`，使用内存存档，等首屏打开后按按钮的屏幕坐标依次点击。

手动体验时，在使用本仓库 `Packages` 和 `ProjectSettings` 的独立工程中，将 [01 的 Game 目录](01_Prototype/Assets/Game/)放到空的 `Assets/Game`。打开空场景，给一个空物体添加 `Game.Bootstrap.GameScope`，点击 Play。默认使用本地文件存档。新玩家依次操作应看到以下结果。

| 按钮 | 结果 |
| --- | --- |
| Clear stage | 进入第 2 关，获得 20 金币 |
| Daily bonus | 金币增至 70，当天领取按钮禁用 |
| Upgrade forge | 消耗 25 金币，锻炉升至 1 级，剩余 45 金币 |

[GameScope](01_Prototype/Assets/Game/Bootstrap/GameScope.cs) 通过 [PrototypeUI](01_Prototype/Assets/Game/Bootstrap/PrototypeUI.cs) 绑定 `UIRoot`，在场景缺少 `EventSystem` 时创建一个并使用宿主的旧版输入管理器。内存中的 uGUI 模板注册在 `ui/tapforge`，无需导入 TMP 字体或手动绑定 Prefab。`UIService` 通过生成的窗口描述和工厂加载模板、创建实例并连接 Presenter。

## 阅读顺序

1. [TapForgeSave](01_Prototype/Assets/Game/Features/TapForge/TapForgeSave.cs) 声明存档字段，Roslyn 生成编解码和注册代码。
2. [TapForgeUseCase](01_Prototype/Assets/Game/Features/TapForge/TapForgeUseCase.cs) 在同一次提交中修改关卡并发放金币，再通过 `IWallet.Exchange` 兑换升级。
3. [TapForgePresenter](01_Prototype/Assets/Game/Features/TapForge/TapForgePresenter.cs) 用 `BindClick` 订阅按钮，关闭窗口时自动退订。[TapForgeView](01_Prototype/Assets/Game/Features/TapForge/TapForgeView.cs) 负责刷新界面。
4. [02_IAA](02_IAA/Assets/Game/Features/TapForge/) 演示授权、通关后尝试插屏和观看激励视频。示例授权按钮代表玩家明确选择非个性化广告。正式接入时须提供同意、拒绝和撤回入口，遵守[隐私及商业化约定](../../Docs/modules/monetization-sdk.md)。
5. [03_Hybrid](03_Hybrid/Assets/Game/Features/Shop/) 展示商店切片如何通过 `IStore` 查价、购买、恢复订单和检查 `no_ads` 权益。

02 和 03 只提供 Core 与 Features 示例代码。独立运行还需要宿主组合根、UI 资源、商业模块和渠道配置。需要查看完整开发模拟及故障回归工程时，参见 [OrbitMergeFlagship](../Verification/OrbitMergeFlagship/README.md)。
