# 配方：新增广告点位与幂等发奖（`add-ad-placement`）

先用 [Ad Lab](../../Samples/OrbitMergeFlagship/README.md#ad-lab-广告与奖励)验证拒绝授权、失败和奖励恢复。该入口使用隔离的开发模拟。真实广告位、展示回调和收入上报按[生产发布待办](../../Samples/OrbitMergeFlagship/ReleaseGates.md)逐渠道复验。

- **前置必读**：[Docs/modules/monetization-sdk.md](../modules/monetization-sdk.md)
- **黄金样板**：`Samples/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs`（`WatchRewardedDoubleCoinsAsync`、`TryInterstitialAsync`、`GrantPrivacyConsent`）

## 涉及文件清单

- 修改：`Assets/Game/Features/<Feature>/<Feature>UseCase.cs`（调用 `IAdService`）
- 修改：`Assets/Game/Bootstrap/GameLifetimeScope.cs`（确认已注册 `IAdContextProvider`；如需自定义频控规则可注册 `IAdPolicyRule`）
- 可选：`Sources/ConfigSource/`（如点位奖励/频控参数需配置驱动）
- 严禁修改：`Packages/com.hcgf.monetization/`（业务需求禁止改动商业包源码）

## 确定性步骤

1. **确认模块已启用**：
   ```bash
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- modules list --project .
   ```
   确认 `hcgf.monetization.core` 与 `hcgf.monetization.ads` 处于激活状态；未安装时按 [manage-modules-and-platforms.md](manage-modules-and-platforms.md) 安装。
2. **确认组合根已提供 `IAdContextProvider`**：
   - 在 `GameLifetimeScope` 注册拉模式 `IAdContextProvider`（提供 `PlayerLevel` 与 `TutorialCompleted`），防止插屏因缺上下文回退默认值被误拦截。
3. **接入激励视频（Rewarded Ad，带冻结报价与幂等发奖）**：
   - 为每次观看生成唯一 `OperationId.Compose("<placement>", Guid.NewGuid().ToString("N"))`。
   - 构造 `RewardedAdRequest`（单道具可用 `RewardedAdRequest.Single(placement, opId, itemId, baseAmount, multiplierPercent, extraAmount)`，多道具使用冻结报价请求）。
   - 调用 `await _ads.Rewarded.ShowQuotedAsync(req, ct)`，**禁止在外部手动重复发奖**（发奖由框架经 `FrozenQuoteLedgerModel` + `MonetizationFulfillmentService` 两阶段幂等完成）。
   - 根据返回的 `OperationResult` 更新 UI 状态快照（区分 `Completed` / `PendingRecovery` / `Rejected` / `Unavailable`）。
4. **接入插屏（Interstitial Ad，走 12 规则可解释决策）**：
   - 构造 `new AdPlacementContext(opportunity, placement)`，调用 `await _ads.Interstitial.TryShowAsync(ctx, ct)`。
   - **严禁绕过 `AdPolicyPipeline` 直接调底层广告 Provider**；`NoAds` 权益、新手期、冷启动/激励后冷却、日/会话上限均由管线自动裁决并输出 `AdDecisionTrace`。
5. **Editor / Dev 仿真与故障测试**：
   - 在单测或 PlayMode 测试中结合 `DevSimAdMediationProvider` + `RuntimeSimulationFaultSource` 覆盖 4 条必测路径：
     1. `ConsentState.Unknown` 时必须拦截（0 播放）；
     2. 拥有 `no_ads` 权益时插屏与横幅必须被拦截，激励视频仍可播放；
     3. 激励后立即触发插屏必须命中 `PostRewardedCooldown`；
     4. 观看激励视频成功后同一 `OperationId` 重放绝不重复发奖。

## 机器自检闭环（必须全绿）

```bash
./Tools/Scripts/verify_all.sh
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- doctor --release --project .
```

## 人类验收交接（Human-in-the-Loop）

- 在 Unity Editor 的 `HCGF -> Studio -> Simulation & Diagnostics` 面板实测注入无填充/离线/隐私未授权故障，核对 `AdDecisionTrace` 输出。
- 提审前在目标真机（Android / iOS / 微信 / 抖音开发者工具）验证真实广告填充、静音/恢复音频、以及切后台回前台不卡死。
