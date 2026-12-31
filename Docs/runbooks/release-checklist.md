# 发版与热更前强制检查清单（Release Checklist）

> 任何发版（Android / iOS / 微信小游戏 / 抖音小游戏）或线上热更前，必须完成本清单的**机器门禁**与**真机人工核验**两部分。

[开发集成验收](../../Samples/Verification/OrbitMergeFlagship/Acceptance.md)已经完成，[十组生产条件](../../Samples/Verification/OrbitMergeFlagship/ReleaseGates.md)仍待核实。按目标渠道列明适用条件、负责人、设备、构建摘要、实际提供者和证据。对未接入的平台明确排除范围。开发者工具内的域名豁免、本地身份、模拟商业渠道和基本目录体积均不能作正式发布凭据。

## 1. 机器门禁（全部通过后再发布）

```bash
# 1) 全量编译、Roslyn HCGF001-HCGF014、纯.NET测试、BaselineGate、Go BFF -race
HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh

# 2) 严格发布态 10 维体检（阻断任何 DevelopmentSimulation 提供者进入 Release）
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- doctor --release --project .

# 3) 配置零漂移 + 锁清单 + 文件所有权 + 四端 Profile 校验
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- config check --project .
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- lock --verify --project .
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- ownership --project .
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- platform validate --project .

# 4) 隔离 Unity EditMode + PlayMode + 旗舰样本全绿
./Tools/Scripts/run_unity_tests.sh all
```

在实际发布工程上重复第 2、3 步，将 `--project .` 换成目标目录。对照 `scan` 输出核实所需模块和提供者。根工程通过仅覆盖自身组合。若本地 HCGF 包路径或包名不匹配，先恢复依赖。若锁中的模块、提供者选择、依赖边或存档结构漂移，核对源码、组合根和迁移计划，确认变更意图后才可重新生成锁并审查差异。开发样本的模拟广告和内购应被发布检查拦截。

## 2. 商业化与合规核验

- [ ] **Go 持久库** 使用独立正式库，关闭开发鉴权，不在常驻配置保留 HCGF_ADOPT_LEGACY_SQLITE。按[环境隔离](../modules/save-and-data.md#go-持久库环境隔离)演练备份、升级和同环境重启。在隔离副本验证跨模式误用会在监听前退出。

- [ ] **隐私门控（Fail-Closed）**：冷启动未点击同意前抓包验证，0 次三方广告、归因、埋点 SDK 请求发出；同意后 `ResumeConsentGatedStepsAsync` 正常恢复并到达 `CommercialReadyReached == true`。
- [ ] **Simulation 零残留**：确认 `HCGF.Monetization.Simulation` / `HCGF.Online.Simulation` 未打入 Release 包，且 `CompositionSelection.g.cs` 中全部能力均绑定 `ProviderKind.Production`（`HCGF003` 0 报错）。
- [ ] **历史订单** 在完整备份上执行[编号兼容性与冲突检查](../modules/monetization-sdk.md#订单与撤销编号兼容性)。两项查询均成功且无异常行。涉及历史冲突时须完成对账及补单、退款、迁移重放复验。
- [ ] **双协议 IAP 与补单**：
  - [ ] App（iOS/Android）：沙盒实测购买 → 杀进程重进 → Confirm-Only 补单不重复发货 → 退款扣回 `Paid` 余额。
  - [ ] 小游戏（微信米大师 / 抖音）：实测预下单 → S2S Webhook（`X-Webhook-Secret` Fail-Closed）→ 轮询发货；微信 iOS 端遵守客服跳转支付合规策略。
- [ ] **`NoAds` 权益**：购买去广告后，插屏与横幅立即被拦截/隐藏，激励视频仍正常可用；`ResetProgress(preserveCommercialLedger: true)` 后权益不丢失。
- [ ] **存档兼容**：使用上一线上版本真实 `.hcgf` 覆盖安装，所有 `ISaveMigrator` 链式升级成功，无数据损坏或降级崩溃。

## 3. 分端发行核验（在 `TargetPlatforms/<slug>_<Platform>/` 隔离工程中确认）

- [ ] 已执行 `hcgf platform sync <slug> <Platform>`，且 `protectedPlatformFiles`（签名、Manifest、`PrivacyInfo.xcprivacy`、`game.json`、原生 SDK 目录）完整保留。
- [ ] **Android**：IL2CPP + `stripEngineCode: true` + AAB 产物；首包 ≤ 150 MB；Google Play Billing / UMP 实机拉起正常。
- [ ] **iOS**：IL2CPP + `bitcode: false`；`Info.plist` 含 `NSUserTrackingUsageDescription` 与最新 `SKAdNetworkItems`；`Assets/Plugins/iOS/PrivacyInfo.xcprivacy` 存在；StoreKit2 沙盒正常。
- [ ] **微信小游戏 / 抖音小游戏**：
  - [ ] IL2CPP WASM + Brotli；首包严格 **≤ 4 MB**；本地存储占用严格 **≤ 10 MB**；运行内存峰值控制在 **≤ 256 MB** 内。
  - [ ] `threadingModel == SingleThreadedWebGL` 且 `supportsJobsBurst == false`；无任何同步文件 IO 或 `HttpClient` 调用。
  - [ ] 抖音小游戏核验 `TTSDK >= 6.0.0`、录屏与侧边栏复访奖励通路。
