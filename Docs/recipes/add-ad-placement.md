# 配方：新增广告点位与幂等发奖（`add-ad-placement` — HCGF v2）

- **黄金样板（先读）**：[Samples/Starters/02_IAA/Assets/Game/Features/TapForge/TapForgeUseCase.cs](../../Samples/Starters/02_IAA/Assets/Game/Features/TapForge/TapForgeUseCase.cs)
- **底层机制详述**：[Docs/modules/monetization-sdk.md](../modules/monetization-sdk.md)
- **框架回归验证参考**：[Samples/Verification/OrbitMergeFlagship](../../Samples/Verification/OrbitMergeFlagship/README.md)

## 确定性步骤

1. **一键升级至 IAA 阶段（若尚未启用广告模块）**：
   - 在 Unity Studio 首页点击 **`Preview: IAA` → `Apply Upgrade to IAA`**，或运行 CLI：
     ```bash
     dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- stage apply Iaa --project .
     ```
2. **在业务 UseCase / Presenter 中注入 `IAds`（1~2 行接入）**：
   - **激励视频（自动冻结报价 + 两阶段幂等发奖，禁止外部重复发奖）**：
     ```csharp
     var res = await _ads.ShowRewardedAsync("double_coins", Reward.Of("coins", 200), ct);
     ```
   - **插屏广告（自动经过 12 规则策略管线：隐私 / NoAds / 新手期 / 激励后冷却 / 频控）**：
     ```csharp
     await _ads.TryShowInterstitialAsync("level_complete", ct);
     ```
   - **横幅广告**：`_ads.ShowBanner("banner_home");` / `_ads.HideBanner();`
   - *需要读取 `AdDecisionTrace` 或自定义 `IAdPolicyRule` 时，通过 `_ads.Advanced` 访问专家接口。*
3. **Fail-Closed 隐私门禁**：
   - `IPrivacy.AllowsThirdPartySdks == false` 时，`IAds` 自动拦截（0 次三方 SDK 初始化与播放）。在合适的时机向玩家弹出隐私同意弹窗并调用 `_consent.ApplyDecision(...)`。

## 机器自检闭环

```bash
./Tools/Scripts/verify_all.sh
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- doctor --release --project .
```

## 人类验收交接（Human-in-the-Loop）

- 在 Unity Editor 的 `HCGF → Studio → 7-Domain Simulation` 实测无填充/离线/隐私未授权故障。
- 提审前在目标真机（Android / iOS / 微信 / 抖音开发者工具）实测真实广告填充、音频静音恢复与切后台回前台流程。
