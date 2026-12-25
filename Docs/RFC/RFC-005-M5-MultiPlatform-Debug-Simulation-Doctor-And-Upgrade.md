# RFC-005: M5 多平台适配与隔离同步、真生效仿真中心、GM 浮窗、10 维体检、统一工作台与跨版本升级

- **状态**: Active (M5 Implementation)
- **前置**: M4 (`6fa1440`, 76/76 Pure .NET + 3/3 Go Gin BFF + Unity 6+2, RTM 43/62 Verified)
- **对应 RTM**: `REQ-12.3`, `REQ-14.5`, `REQ-14.7`, `REQ-16.2`, `REQ-17.1`, `REQ-17.4`, `REQ-18.1`, `REQ-19.1`, `REQ-19.2`, `REQ-21.2`

## 1. 核心交付范围

1. **真实生效的 `Modules/Debug` (`HCGF.Debug.asmdef`, `autoReferenced: false`)**：
   - `DebugCommandRegistry` / `NullDebugCommandRegistry`（业务零 `#if` 注册命令，Release 自动退化为零开销空实现）。
   - `RuntimeSimulationFaultSource`（运行时真实读取的 `ISimulationFaultSource`，支持身份/网络/广告/支付/存储/时钟/远端配置 7 域故障注入）与 `SimulationScenarioRunner`（多步故障剧本回放与自动断言）。
   - `GMDebugOverlay`（游戏内轻量 FPS/MB 浮窗 + 命令执行 + 低内存触发，严格由 `UNITY_EDITOR || DEVELOPMENT_BUILD` 隔离）。
2. **三端独立平台适配包 (`com.hcgf.adapter.{native,wechat,douyin}`, 均 `autoReferenced: false`)**：
   - `Native`: Android/iOS 平台服务与 Family A (`ReceiptPull`) 渠道适配器。
   - `WeChat`: 微信小游戏纯 C# 核心适配器 + 条件编译 `HCGF.Adapter.WeChat.Bridge`（`versionDefines` 自动探测 `com.qq.weixin.minigame`，直调 `WeChatWASM.WX.*` C# API 覆盖平台/同步存储/震动/激励插屏Banner广告/米大师 Family B 支付，零 `.jslib`）。
   - `Douyin`: 抖音小游戏纯 C# 核心适配器 + 条件编译 `HCGF.Adapter.Douyin.Bridge`（`defineConstraints: HCGF_HAS_DOUYIN_SDK`，直调 `TTSDK.TT.*` C# API 覆盖平台/`TT.PlayerPrefs` 同步存储/震动/广告/GamePay Family B 支付/录屏/侧边栏，零 `.jslib`）。
3. **四端 Platform Profile 与 `TargetPlatforms/` 隔离同步 (`ToolingCore/Platforms`)**：
   - `Assets/Settings/Platforms/{Android,iOS,WeChatMiniGame,DouyinMiniGame}.profile.json` 明确能力、线程模型、存储/包体/内存预算与发布门禁。
   - `TargetPlatformSyncEngine` 同步主工程核心目录至隔离平台工程，同时严格保护平台专属 SDK 配置、签名密钥与 `minigame.json` / `game.json`。
4. **10 维度 `ProjectDoctorEngine` (`ToolingCore/Doctor`)**：
   - 覆盖 `Architecture / ModuleDeps / DI / SaveSchema / ConfigRef / AssetAddress / Platform / CommercialReadiness / UIRegistration / MemoryBudget`，输出精确位置、原因、影响与修复建议。
5. **可预览可恢复跨版本升级引擎 (`ToolingCore/Upgrade`)**：
   - 差异分析 → 迁移计划 → 冲突检测 → 独立副本预演 → 备份并应用 → 后置完整性校验 → 升级报告。
6. **统一 `HCGF Studio Hub` + `HCGF.Cli` 命令集**：
   - `HCGF/Studio/Open HCGF Studio` 统一工作台（含 OperationTrace 与经济流水诊断视图、Simulation Center、Project Doctor、Platform Sync、Upgrade），与 `HCGF.Cli` 共享 100% 同一份 `ToolingCore` 源码。
