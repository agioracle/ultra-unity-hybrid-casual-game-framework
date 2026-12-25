# RFC-003: M3 可玩休闲底座（配置/Luban/远端配置 + uGUI MVP + 反馈/音频 + WebGL 网络 + 平台桥 + YooAsset + 脚手架）

- **状态**: Active (M3 Implementation)
- **前置**: M2 (`919216e`, 55/55 Pure .NET + Unity EditMode 3/3 + PlayMode 2/2, RTM 19/62 Verified)
- **对应 RTM**: `REQ-01.1`, `REQ-05.1`, `REQ-05.2`, `REQ-07.1`, `REQ-13.1`, `REQ-13.2`, `REQ-14.1`, `REQ-14.2`, `REQ-14.3`, `REQ-14.4`, `REQ-14.5`, `REQ-15.2`, `REQ-17.2`

## 1. 模块边界与零污染原则

所有 M3 运行时模块严格遵循 v2 8 包拓扑与 `"autoReferenced": false` 铁律：
1. `Packages/com.hcgf.framework/Modules/Config` (`HCGF.Config.asmdef`, `noEngineReferences: true`, `autoReferenced: false`)：
   - `ConfigService`（原子加载与 `IConfigReferenceValidator` 跨表校验）
   - `LocalizationService`（多语言回退链 + `LanguageChangedEvent`）
   - `FiveLayerRemoteConfigService`（Static / Remote / Experiment / SessionSnapshot / EmergencySwitch 五层解析，拒收 `NaN`/`Infinity`/空白键，内置确定性 FNV-1a A/B 分组与曝光去重）
2. `Packages/com.hcgf.framework/Modules/Network` (`HCGF.Network.asmdef`, `autoReferenced: false`)：
   - `HttpSecurityPolicy`（同源 HTTPS 凭据保护、禁止非同源泄露 `Authorization`、`redirectLimit=0`、防 CR/LF 头注入、首次 `await` 前凭据快照）
   - `UnityHttpService`（WebGL 安全 `UnityWebRequest` + `UniTask`、GET 退避重试、非幂等 POST 默认禁重试、支持可测 `IHttpTransport`）
3. `Packages/com.hcgf.framework/Modules/Platform` (`HCGF.Platform.asmdef`, `autoReferenced: false`)：
   - `DefaultPlatformService` / `DefaultHapticsService` / `NullGameRecorderService` / `NullSidebarService`
   - `DelegateSyncStorageBridge` + `MiniGameSyncBucketStore : ISaveBucketStore`（零自定义 `.jslib`，由微信/抖音官方 SDK C# 同步存储 API 直接驱动四桶 A/B CRC32 体系，附带剩余配额查询与宿主机异常隔离）
4. `Packages/com.hcgf.framework/Modules/UI` (`HCGF.UI.asmdef`, `autoReferenced: false`)：
   - `ViewBase`（Canvas/CanvasGroup 显隐防重建）、`WindowPresenterBase<TView, TArgs>`（内置 `WindowScope`）、`UIService`（8 层管理 + `[HcgfWindow]` 元数据 + 返回键栈）、`RedDotService`（前缀树聚合）、`PopupQueueService`（优先级条件排队）、`UIRoot`/`SafeAreaFitter`/`InputBlocker`/`LocalizedTextView`/`FadeScaleTransition`
5. `Packages/com.hcgf.framework/Modules/Audio` (`HCGF.Audio.asmdef`, `autoReferenced: false`)：
   - `AudioPrefsModel`（落 `SaveBucket.Prefs`，彻底移除 `PlayerPrefs`）、`AudioInterruptionGuard`（`AppPause` + `AudioInterrupt` 双标志防误恢复）、`AudioService`（1 BGM + 8 延迟 SFX 池 + 50ms 限流 + 低内存清缓存）
6. `Packages/com.hcgf.framework/Modules/Feedback` (`HCGF.Feedback.asmdef`, `autoReferenced: false`)：
   - `FeedbackService`（50ms 限流）、`ToastService`、`FlyingRewardService`（对象池化二次贝塞尔飞行）
7. `Packages/com.hcgf.adapter.yooasset` (`HCGF.Adapter.YooAsset.asmdef`, `autoReferenced: false`, `versionDefines` 探测 `com.tuyoogame.yooasset`)：
   - 真实 YooAsset 2.x 适配（`YooInitParametersFactory`、`YooAssetService`、`YooSceneService`、`PreloadService`），零 `NotSupportedException` 假壳。
8. 纯 C# 配置导出管线与脚手架（`Tools/ToolingCore/{ConfigPipeline,Scaffolding}` + `HCGF.Cli` + `HCGF.Studio.Editor`）：
   - `None / JSON / Excel(Luban)` 单一配置源、跨表 `ref` 校验、本地化键一致校验、`c`/`s`/`c,s` 投影、导出纯 POCO 至 `Assets/Game/Core/Configs/Generated/`、`--check` 漂移校验。
   - `Create Game`（5 步向导，含预设 Minimal/Casual/IAA/Hybrid/Custom）与 `Create Feature`（垂直功能切片 + 可选 UI Window 模板）。
