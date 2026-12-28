# 能力反查表

[逐项验证](DevelopmentCoverage.md) · [公开接口与调用点](SourceIndex.md)

按文件反查公开声明。方法按声明计数，含重载和接口实现。右列按文件关联功能，逐项结果在能力表，不能由引用数量推断行为。

| 文件 | 公开类型 | 方法声明 | 能力编号 |
|---|---|---:|---|
| <a id="s1"></a>[1 DouyinSdkBridge.cs](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | 内部实现 | 0 | D070 D071 D072 D073 D074 D077 D078 D128 |
| <a id="s2"></a>[2 DouyinAdapterSettingsAsset.cs](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinAdapterSettingsAsset.cs) | [DouyinAdPlacementEntry](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinAdapterSettingsAsset.cs#L10) · [DouyinSkuQuantityEntry](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinAdapterSettingsAsset.cs#L17) · [DouyinAdapterSettingsAsset](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinAdapterSettingsAsset.cs#L24) | 1 | D070 |
| <a id="s3"></a>[3 DouyinMiniGameAdapters.cs](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs) | [DouyinAdapterConfig](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L20) · [DouyinPlatformService](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L57) · [DouyinHapticsDriver](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L111) · [DouyinStorageBridge](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L128) · [DouyinAdMediationProvider](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L142) · [IDouyinRecorderBridge](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L191) · [DouyinGameRecorderService](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L199) · [DouyinSidebarService](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L357) · [DouyinPurchaseChannel](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L383) | 31 | D070 D071 D072 D073 D074 D077 D078 D128 · [TriggerGC](DevelopmentCoverage.md#五项接入补充) |
| <a id="s4"></a>[4 NativePlatformAdapters.cs](../../Packages/com.hcgf.adapter.native/Runtime/NativePlatformAdapters.cs) | [NativePlatformService](../../Packages/com.hcgf.adapter.native/Runtime/NativePlatformAdapters.cs#L16) · [NativeReceiptPullPurchaseChannel](../../Packages/com.hcgf.adapter.native/Runtime/NativePlatformAdapters.cs#L77) | 10 | D075 D076 |
| <a id="s5"></a>[5 WeChatSdkBridge.cs](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) | 内部实现 | 0 | D070 D071 D072 D077 D078 D128 |
| <a id="s6"></a>[6 WeChatAdapterSettingsAsset.cs](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatAdapterSettingsAsset.cs) | [WeChatAdPlacementEntry](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatAdapterSettingsAsset.cs#L10) · [WeChatSkuQuantityEntry](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatAdapterSettingsAsset.cs#L17) · [WeChatAdapterSettingsAsset](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatAdapterSettingsAsset.cs#L24) | 1 | D070 |
| <a id="s7"></a>[7 WeChatMiniGameAdapters.cs](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatMiniGameAdapters.cs) | [WeChatAdapterConfig](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatMiniGameAdapters.cs#L19) · [WeChatPlatformService](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatMiniGameAdapters.cs#L59) · [WeChatHapticsDriver](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatMiniGameAdapters.cs#L113) · [WeChatStorageBridge](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatMiniGameAdapters.cs#L130) · [WeChatAdMediationProvider](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatMiniGameAdapters.cs#L144) · [WeChatMidasPurchaseChannel](../../Packages/com.hcgf.adapter.wechat/Runtime/WeChatMiniGameAdapters.cs#L194) | 20 | D070 D071 D072 D077 D078 D128 · [TriggerGC](DevelopmentCoverage.md#五项接入补充) |
| <a id="s8"></a>[8 YooAssetBridge.cs](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs) | [YooAssetService](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs#L17) · [YooSceneService](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs#L113) · [YooAssetBootStep](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs#L228) | 9 | D037 D038 |
| <a id="s9"></a>[9 YooAssetBackend.cs](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetBackend.cs) | [YooPlayModeChoice](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetBackend.cs#L10) · [YooInitProfile](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetBackend.cs#L18) · [YooInitParametersFactory](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetBackend.cs#L37) · [TagPreloadService](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetBackend.cs#L69) | 6 | D037 D038 |
| <a id="s10"></a>[10 YooAssetRuntimeSettings.cs](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetRuntimeSettings.cs) | [YooAssetRuntimeSettings](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetRuntimeSettings.cs#L9) | 0 | D037 |
| <a id="s11"></a>[11 YooAssetSettingsAsset.cs](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetSettingsAsset.cs) | [YooAssetSettingsAsset](../../Packages/com.hcgf.adapter.yooasset/Runtime/YooAssetSettingsAsset.cs#L9) | 1 | D037 |
| <a id="s12"></a>[12 UtilityAiEngine.cs](../../Packages/com.hcgf.algorithms/Runtime/UtilityAI/UtilityAiEngine.cs) | [IUtilityConsideration](../../Packages/com.hcgf.algorithms/Runtime/UtilityAI/UtilityAiEngine.cs#L5) · [IUtilityAction](../../Packages/com.hcgf.algorithms/Runtime/UtilityAI/UtilityAiEngine.cs#L10) · [UtilityAiAgent](../../Packages/com.hcgf.algorithms/Runtime/UtilityAI/UtilityAiEngine.cs#L27) | 6 | D010 |
| <a id="s13"></a>[13 AnalyticsContracts.cs](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs) | [AnalyticsProperty](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L7) · [AnalyticsEvent](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L19) · [IAnalyticsSink](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L32) · [IAnalyticsBatchSink](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L38) · [ITypedAnalyticsEvent](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L44) · [IAnalyticsService](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L51) · [IAttributionProvider](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L59) · [OperationTraceEntry](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L65) · [IOperationTracer](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs#L84) | 11 | D064 D065 D066 D128 |
| <a id="s14"></a>[14 AssetContracts.cs](../../Packages/com.hcgf.framework/Contracts/AssetContracts.cs) | [SceneLoadMode](../../Packages/com.hcgf.framework/Contracts/AssetContracts.cs#L9) · [AssetLease](../../Packages/com.hcgf.framework/Contracts/AssetContracts.cs#L15) · [IAssetService](../../Packages/com.hcgf.framework/Contracts/AssetContracts.cs#L53) · [ISceneService](../../Packages/com.hcgf.framework/Contracts/AssetContracts.cs#L62) · [IPreloadService](../../Packages/com.hcgf.framework/Contracts/AssetContracts.cs#L69) | 11 | D032 D033 D034 |
| <a id="s15"></a>[15 AudioContracts.cs](../../Packages/com.hcgf.framework/Contracts/AudioContracts.cs) | [IAudioService](../../Packages/com.hcgf.framework/Contracts/AudioContracts.cs#L8) | 5 | D056 |
| <a id="s16"></a>[16 CloudSaveContracts.cs](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs) | [DataAuthorityMode](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L10) · [CloudConflictStrategy](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L18) · [CloudSaveDocument](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L24) · [CloudPutOutcome](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L36) · [ICloudSaveTransport](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L53) · [IBucketedCloudSaveTransport](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L64) · [ICloudSaveService](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L70) · [IGuestAccountMigrationService](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L90) | 11 | D089 D090 D091 D132 |
| <a id="s17"></a>[17 ConfigContracts.cs](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs) | [IConfigReferenceValidator](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs#L8) · [IConfigService](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs#L13) · [ILocalizationService](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs#L20) · [IRemoteConfigSource](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs#L29) · [IRemoteConfigService](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs#L35) · [IExperimentService](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs#L47) | 15 | D044 D045 D046 D047 |
| <a id="s18"></a>[18 DebugContracts.cs](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs) | [DebugCommandEntry](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L6) · [IDebugCommandRegistry](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L24) · [SimulatedIdentityMode](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L29) · [SimulatedAdOutcome](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L30) · [SimulatedAdCallbackMode](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L31) · [SimulatedPurchaseOutcome](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L32) · [SimulatedConfirmOutcome](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L33) · [SimulatedStorageCapacity](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L34) · [SimulatedStorageCommitMode](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L35) · [SimulatedRemoteConfigMode](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L36) · [SimulationFaultSnapshot](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L42) · [ISimulationFaultSource](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L126) · [HcgfLiveDiagnosticsBridge](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L137) | 2 | D058 D059 |
| <a id="s19"></a>[19 EconomyContracts.cs](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs) | [AssetAuthority](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L12) · [CurrencyOrigin](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L18) · [SpendOrder](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L24) · [DualBalance](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L32) · [ItemAmount](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L45) · [RewardSpec](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L78) · [IEconomyQueryPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L99) · [IRewardFulfillmentPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L105) · [IEconomyExchangePort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L111) · [ILocalRefundPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L122) · [IEconomyClawbackPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L128) · [IRemoteRewardFulfillmentPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L136) | 12 | D060 D061 D062 |
| <a id="s20"></a>[20 LifecycleContracts.cs](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs) | [BootStage](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L11) · [IBootStep](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L23) · [IDependentBootStep](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L36) · [IMemoryPressureResponder](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L43) · [IMemoryPressureService](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L49) · [CapabilityReadinessStatus](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L54) · [CapabilityReadiness](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L67) · [ICapabilityReadiness](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L84) · [PlayerSessionSnapshot](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L89) · [IPlayerSession](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L112) · [IEventBus](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L122) · [PlatformVisibilityEvent](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L129) · [AppPauseEvent](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L135) · [AudioInterruptEvent](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L141) · [LanguageChangedEvent](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L147) · [AppQuitEvent](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L153) · [BootProgressEvent](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L157) · [IShutdownCoordinator](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L175) | 14 | D016 D017 D018 D019 D020 D021 D022 D023 |
| <a id="s21"></a>[21 ModuleContracts.cs](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs) | [PreserveAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L8) · [HcgfPlatforms](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L11) · [ProviderKind](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L25) · [ProviderCardinality](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L31) · [ModuleCategory](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L40) · [ModuleLifecycleState](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L53) · [IServiceRegistrar](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L67) · [IServiceResolver](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L82) · [IModuleInstallContext](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L88) · [IHcgfModuleInstaller](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L95) · [IHcgfProviderInstaller](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L100) · [IHcgfAssemblyManifest](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L109) · [HcgfModuleAssemblyAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L118) · [HcgfProviderAssemblyAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L121) · [HcgfBootstrapAssemblyAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L124) · [HcgfGeneratedManifestAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L127) · [HcgfModuleDescriptorAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L135) · [HcgfProviderDescriptorAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L160) · [HcgfCapabilityAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L187) · [HcgfModuleAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L195) · [HcgfModuleCategoryAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L204) · [HcgfModuleSaveAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L211) · [HcgfProviderAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L224) · [HcgfRequiresCapabilityAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L234) · [HcgfProvidesCapabilityAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L241) · [HcgfOptionalCapabilityAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L248) · [HcgfSelectProviderAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L255) · [HcgfDeactivateModuleAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L274) · [ModuleCapabilityStatus](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L286) · [IModuleReadinessRegistry](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L307) · [UILayer](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L317) · [HcgfWindowAttribute](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L330) · [RegisteredWindowDescriptor](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L339) | 22 | D011 D012 D013 D014 |
| <a id="s22"></a>[22 MonetizationContracts.cs](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs) | [IEntitlementQuery](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L16) · [EntitlementRevocationContext](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L24) · [IEntitlementRevocationHandler](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L53) · [AdRevenueInfo](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L60) · [AdDecisionStep](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L80) · [AdDecisionTrace](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L94) · [AdPlacementContext](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L112) · [IAdContextProvider](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L129) · [AdPolicyEvaluationInput](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L135) · [IAdPolicyRule](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L164) · [RewardedAdRequest](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L171) · [IAdMediationProvider](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L212) · [IBannerAdProvider](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L220) · [IInterstitialAdService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L226) · [IRewardedAdService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L233) · [IBannerAdService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L239) · [IAdService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L247) · [PurchaseProtocolFamily](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L256) · [StorePaymentCapability](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L262) · [ProductKind](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L269) · [PurchaseOrderState](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L276) · [ProductDefinition](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L290) · [StoreProductMetadata](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L329) · [ProductDisplayInfo](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L362) · [IProductCatalogSource](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L405) · [IStoreProductMetadataProvider](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L415) · [IProductCatalog](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L423) · [VerifiedOrderGrant](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L435) · [IStoreCheckoutPreflight](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L446) · [IPurchaseChannel](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L452) · [IPurchaseVerificationGateway](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L462) · [PurchaseOrderSnapshot](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L469) · [IPurchaseOrderQuery](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L489) · [IPurchaseService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L495) · [OfferOptionKind](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L505) · [OpportunityOption](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L514) · [OpportunityRequest](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L543) · [OpportunityContext](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L555) · [EvaluatedOption](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L566) · [IOpportunityEligibilityRule](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L580) · [IOpportunityExecutionStrategy](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L586) · [IMonetizationOpportunityService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L592) | 39 | D076 D077 D079 D080 D081 D082 D083 D084 D085 D086 D087 D088 |
| <a id="s23"></a>[23 NetworkContracts.cs](../../Packages/com.hcgf.framework/Contracts/NetworkContracts.cs) | [HttpResponse](../../Packages/com.hcgf.framework/Contracts/NetworkContracts.cs#L9) · [IHttpService](../../Packages/com.hcgf.framework/Contracts/NetworkContracts.cs#L25) · [IPerRequestHeaderHttpService](../../Packages/com.hcgf.framework/Contracts/NetworkContracts.cs#L36) · [IBffHttpClient](../../Packages/com.hcgf.framework/Contracts/NetworkContracts.cs#L46) | 10 | D067 D068 |
| <a id="s24"></a>[24 PlatformContracts.cs](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs) | [HapticIntensity](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L9) · [HapticStrength](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L20) · [PlatformKind](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L27) · [IPlatformService](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L39) · [IHapticsDriver](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L52) · [IHapticsDiagnostics](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L58) · [IHapticsService](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L64) · [IGameRecorderService](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L72) · [RecordingState](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L81) · [IRecordingControl](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L84) · [ISidebarService](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L94) | 15 | D057 D069 D070 D073 D074 D075 · [TriggerGC](DevelopmentCoverage.md#五项接入补充) |
| <a id="s25"></a>[25 PrivacyContracts.cs](../../Packages/com.hcgf.framework/Contracts/PrivacyContracts.cs) | [ConsentState](../../Packages/com.hcgf.framework/Contracts/PrivacyContracts.cs#L6) · [IConsentChangeSource](../../Packages/com.hcgf.framework/Contracts/PrivacyContracts.cs#L15) · [IConsentService](../../Packages/com.hcgf.framework/Contracts/PrivacyContracts.cs#L24) | 2 | D063 D124 |
| <a id="s26"></a>[26 SaveContracts.cs](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs) | [SaveBucket](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L11) · [SaveCommitStatus](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L19) · [SaveCommitResult](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L26) · [ISaveableModel](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L55) · [ISaveMigrator](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L65) · [ISaveBatch](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L73) · [BucketWriteOutcome](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L79) · [ISaveBucketStore](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L88) · [ISaveService](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L96) · [ILocalClaimLedger](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L108) · [SaveBinaryIO](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L117) · [SaveByteBufferWriter](../../Packages/com.hcgf.framework/Contracts/SaveContracts.cs#L188) | 35 | D039 D040 D041 D042 D043 |
| <a id="s27"></a>[27 TimeContracts.cs](../../Packages/com.hcgf.framework/Contracts/TimeContracts.cs) | [ClockTrustState](../../Packages/com.hcgf.framework/Contracts/TimeContracts.cs#L8) · [IServerTimeSyncSink](../../Packages/com.hcgf.framework/Contracts/TimeContracts.cs#L15) · [ITrustedClock](../../Packages/com.hcgf.framework/Contracts/TimeContracts.cs#L20) · [TimerHandle](../../Packages/com.hcgf.framework/Contracts/TimeContracts.cs#L27) · [ITimerService](../../Packages/com.hcgf.framework/Contracts/TimeContracts.cs#L46) | 13 | D002 D027 D028 |
| <a id="s28"></a>[28 UIContracts.cs](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs) | [SafeAreaRect](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L8) · [Vec2](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L26) · [ColorRgba32](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L36) · [IWindowView](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L46) · [IWindowPresenter](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L52) · [IUIService](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L64) · [IRedDotService](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L73) · [IPopupQueue](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L80) | 25 | D048 D049 D050 |
| <a id="s29"></a>[29 BoundedRingBuffer.cs](../../Packages/com.hcgf.framework/Kernel/BoundedRingBuffer.cs) | [BoundedRingBuffer](../../Packages/com.hcgf.framework/Kernel/BoundedRingBuffer.cs#L8) | 2 | D001 |
| <a id="s30"></a>[30 ClockTypes.cs](../../Packages/com.hcgf.framework/Kernel/ClockTypes.cs) | [IClock](../../Packages/com.hcgf.framework/Kernel/ClockTypes.cs#L5) · [ManualClock](../../Packages/com.hcgf.framework/Kernel/ClockTypes.cs#L11) · [TimeRange](../../Packages/com.hcgf.framework/Kernel/ClockTypes.cs#L36) · [OfflineRegenClock](../../Packages/com.hcgf.framework/Kernel/ClockTypes.cs#L63) · [RegenOutcome](../../Packages/com.hcgf.framework/Kernel/ClockTypes.cs#L65) | 8 | D002 |
| <a id="s31"></a>[31 DeterministicRng.cs](../../Packages/com.hcgf.framework/Kernel/DeterministicRng.cs) | [RngSnapshot](../../Packages/com.hcgf.framework/Kernel/DeterministicRng.cs#L5) · [DeterministicRng](../../Packages/com.hcgf.framework/Kernel/DeterministicRng.cs#L21) | 8 | D003 |
| <a id="s32"></a>[32 ErrorCode.cs](../../Packages/com.hcgf.framework/Kernel/ErrorCode.cs) | [ErrorCode](../../Packages/com.hcgf.framework/Kernel/ErrorCode.cs#L8) | 4 | D004 |
| <a id="s33"></a>[33 IdentityTypes.cs](../../Packages/com.hcgf.framework/Kernel/IdentityTypes.cs) | [PlayerId](../../Packages/com.hcgf.framework/Kernel/IdentityTypes.cs#L5) · [OperationId](../../Packages/com.hcgf.framework/Kernel/IdentityTypes.cs#L56) · [SessionEpoch](../../Packages/com.hcgf.framework/Kernel/IdentityTypes.cs#L98) · [PlatformScope](../../Packages/com.hcgf.framework/Kernel/IdentityTypes.cs#L116) | 23 | D005 |
| <a id="s34"></a>[34 MiniJsonReader.cs](../../Packages/com.hcgf.framework/Kernel/MiniJsonReader.cs) | [MiniJsonObject](../../Packages/com.hcgf.framework/Kernel/MiniJsonReader.cs#L13) · [MiniJsonReader](../../Packages/com.hcgf.framework/Kernel/MiniJsonReader.cs#L145) | 15 | D006 |
| <a id="s35"></a>[35 OperationResult.cs](../../Packages/com.hcgf.framework/Kernel/OperationResult.cs) | [OperationResult](../../Packages/com.hcgf.framework/Kernel/OperationResult.cs#L5) · [OperationResult](../../Packages/com.hcgf.framework/Kernel/OperationResult.cs#L53) | 15 | D004 |
| <a id="s36"></a>[36 OperationStatus.cs](../../Packages/com.hcgf.framework/Kernel/OperationStatus.cs) | [OperationStatus](../../Packages/com.hcgf.framework/Kernel/OperationStatus.cs#L7) | 0 | D004 |
| <a id="s37"></a>[37 RewindBuffer.cs](../../Packages/com.hcgf.framework/Kernel/RewindBuffer.cs) | [RewindBuffer](../../Packages/com.hcgf.framework/Kernel/RewindBuffer.cs#L10) | 8 | D007 D008 |
| <a id="s38"></a>[38 SafeMath.cs](../../Packages/com.hcgf.framework/Kernel/SafeMath.cs) | [SafeMath](../../Packages/com.hcgf.framework/Kernel/SafeMath.cs#L5) | 5 | D009 |
| <a id="s39"></a>[39 AnalyticsPipelineService.cs](../../Packages/com.hcgf.framework/Modules/Analytics/AnalyticsPipelineService.cs) | [AnalyticsPipelineService](../../Packages/com.hcgf.framework/Modules/Analytics/AnalyticsPipelineService.cs#L21) | 5 | D064 D065 |
| <a id="s40"></a>[40 AudioServices.cs](../../Packages/com.hcgf.framework/Modules/Audio/AudioServices.cs) | [AudioPrefsModel](../../Packages/com.hcgf.framework/Modules/Audio/AudioServices.cs#L21) · [AudioInterruptionGuard](../../Packages/com.hcgf.framework/Modules/Audio/AudioServices.cs#L92) · [AudioService](../../Packages/com.hcgf.framework/Modules/Audio/AudioServices.cs#L111) | 16 | D056 |
| <a id="s41"></a>[41 ConfigService.cs](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs) | [IConfigTableLoader](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs#L25) · [JsonConfigTableLoader](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs#L35) · [DelegateConfigReferenceValidator](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs#L122) · [ConfigService](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs#L134) | 8 | D044 D126 · [FromAssetService](DevelopmentCoverage.md#五项接入补充) |
| <a id="s42"></a>[42 FiveLayerRemoteConfigService.cs](../../Packages/com.hcgf.framework/Modules/Config/FiveLayerRemoteConfigService.cs) | [ExperimentAssignmentRecord](../../Packages/com.hcgf.framework/Modules/Config/FiveLayerRemoteConfigService.cs#L14) · [ExperimentSaveModel](../../Packages/com.hcgf.framework/Modules/Config/FiveLayerRemoteConfigService.cs#L28) · [ExperimentDefinition](../../Packages/com.hcgf.framework/Modules/Config/FiveLayerRemoteConfigService.cs#L86) · [FiveLayerRemoteConfigService](../../Packages/com.hcgf.framework/Modules/Config/FiveLayerRemoteConfigService.cs#L123) | 23 | D045 D046 |
| <a id="s43"></a>[43 LocalizationService.cs](../../Packages/com.hcgf.framework/Modules/Config/LocalizationService.cs) | [LocalizationJsonLoader](../../Packages/com.hcgf.framework/Modules/Config/LocalizationService.cs#L17) · [LocalizationService](../../Packages/com.hcgf.framework/Modules/Config/LocalizationService.cs#L135) | 9 | D047 D126 · [LoadFromAssetAsync](DevelopmentCoverage.md#五项接入补充) |
| <a id="s44"></a>[44 DebugCommandRegistry.cs](../../Packages/com.hcgf.framework/Modules/Debug/DebugCommandRegistry.cs) | [DebugCommandRegistry](../../Packages/com.hcgf.framework/Modules/Debug/DebugCommandRegistry.cs#L11) · [NullDebugCommandRegistry](../../Packages/com.hcgf.framework/Modules/Debug/DebugCommandRegistry.cs#L92) | 6 | D058 |
| <a id="s45"></a>[45 GMDebugOverlay.cs](../../Packages/com.hcgf.framework/Modules/Debug/GMDebugOverlay.cs) | [GMDebugOverlay](../../Packages/com.hcgf.framework/Modules/Debug/GMDebugOverlay.cs#L12) | 1 | D058 |
| <a id="s46"></a>[46 SimulationFaultServices.cs](../../Packages/com.hcgf.framework/Modules/Debug/SimulationFaultServices.cs) | [NullSimulationFaultSource](../../Packages/com.hcgf.framework/Modules/Debug/SimulationFaultServices.cs#L8) · [RuntimeSimulationFaultSource](../../Packages/com.hcgf.framework/Modules/Debug/SimulationFaultServices.cs#L18) · [SimulationStep](../../Packages/com.hcgf.framework/Modules/Debug/SimulationFaultServices.cs#L57) · [SimulationScriptReport](../../Packages/com.hcgf.framework/Modules/Debug/SimulationFaultServices.cs#L71) · [SimulationScenarioRunner](../../Packages/com.hcgf.framework/Modules/Debug/SimulationFaultServices.cs#L83) | 5 | D059 |
| <a id="s47"></a>[47 CurrencyWalletStore.cs](../../Packages/com.hcgf.framework/Modules/Economy/CurrencyWalletStore.cs) | 内部实现 | 0 | D060 |
| <a id="s48"></a>[48 DualLedgerInventoryModel.cs](../../Packages/com.hcgf.framework/Modules/Economy/DualLedgerInventoryModel.cs) | [DualLedgerInventoryModel](../../Packages/com.hcgf.framework/Modules/Economy/DualLedgerInventoryModel.cs#L17) | 16 | D060 |
| <a id="s49"></a>[49 EconomyService.cs](../../Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs) | [EconomyService](../../Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs#L21) · [EconomyFulfillmentPort](../../Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs#L145) | 9 | D060 |
| <a id="s50"></a>[50 EconomyTypes.cs](../../Packages/com.hcgf.framework/Modules/Economy/EconomyTypes.cs) | [UniqueItemInstance](../../Packages/com.hcgf.framework/Modules/Economy/EconomyTypes.cs#L5) · [EconomyLedgerEntry](../../Packages/com.hcgf.framework/Modules/Economy/EconomyTypes.cs#L19) · [RegenResourceConfig](../../Packages/com.hcgf.framework/Modules/Economy/EconomyTypes.cs#L48) | 0 | D060 |
| <a id="s51"></a>[51 OfflineRegenTracker.cs](../../Packages/com.hcgf.framework/Modules/Economy/OfflineRegenTracker.cs) | 内部实现 | 0 | D061 |
| <a id="s52"></a>[52 UniqueItemRegistry.cs](../../Packages/com.hcgf.framework/Modules/Economy/UniqueItemRegistry.cs) | 内部实现 | 0 | D062 |
| <a id="s53"></a>[53 NetworkRuntimeSettings.cs](../../Packages/com.hcgf.framework/Modules/Network/NetworkRuntimeSettings.cs) | [NetworkRuntimeSettings](../../Packages/com.hcgf.framework/Modules/Network/NetworkRuntimeSettings.cs#L10) | 0 | D014 |
| <a id="s54"></a>[54 NetworkSettingsAsset.cs](../../Packages/com.hcgf.framework/Modules/Network/NetworkSettingsAsset.cs) | [NetworkSettingsAsset](../../Packages/com.hcgf.framework/Modules/Network/NetworkSettingsAsset.cs#L9) | 1 | D014 |
| <a id="s55"></a>[55 UnityHttpService.cs](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs) | [HttpTransportRequest](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs#L13) · [IHttpTransport](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs#L33) · [HttpSecurityPolicy](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs#L45) · [UnityHttpService](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs#L137) | 10 | D067 D068 |
| <a id="s56"></a>[56 AdCallback.cs](../../Packages/com.hcgf.framework/Modules/Platform/AdCallback.cs) | [AdCallback](../../Packages/com.hcgf.framework/Modules/Platform/AdCallback.cs#L9) | 2 | D078 |
| <a id="s57"></a>[57 DefaultPlatformServices.cs](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) | [DefaultPlatformService](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs#L18) · [DefaultHapticsDriver](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs#L73) · [HapticsPrefsModel](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs#L89) · [HapticsService](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs#L143) · [NullGameRecorderService](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs#L248) · [NullSidebarService](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs#L259) | 19 | D057 D069 D071 · [TriggerGC](DevelopmentCoverage.md#五项接入补充) |
| <a id="s58"></a>[58 MiniGameSyncStorage.cs](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs) | [SyncStorageStatus](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs#L6) · [SyncStorageResult](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs#L14) · [ISyncStorageBridge](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs#L25) · [DelegateSyncStorageBridge](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs#L38) · [MiniGameSyncBucketStore](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs#L135) | 12 | D072 |
| <a id="s59"></a>[59 FadeScaleTransition.cs](../../Packages/com.hcgf.framework/Modules/UI/FadeScaleTransition.cs) | [FadeScaleTransition](../../Packages/com.hcgf.framework/Modules/UI/FadeScaleTransition.cs#L8) | 1 | D054 |
| <a id="s60"></a>[60 InputBlocker.cs](../../Packages/com.hcgf.framework/Modules/UI/InputBlocker.cs) | [InputBlocker](../../Packages/com.hcgf.framework/Modules/UI/InputBlocker.cs#L8) | 2 | D051 |
| <a id="s61"></a>[61 IViewTransition.cs](../../Packages/com.hcgf.framework/Modules/UI/IViewTransition.cs) | [IViewTransition](../../Packages/com.hcgf.framework/Modules/UI/IViewTransition.cs#L11) · [FadeScaleViewTransition](../../Packages/com.hcgf.framework/Modules/UI/IViewTransition.cs#L19) | 4 | D054 D055 |
| <a id="s62"></a>[62 LocalizedTextView.cs](../../Packages/com.hcgf.framework/Modules/UI/LocalizedTextView.cs) | [LocalizedTextView](../../Packages/com.hcgf.framework/Modules/UI/LocalizedTextView.cs#L11) | 2 | D047 |
| <a id="s63"></a>[63 PopupQueueService.cs](../../Packages/com.hcgf.framework/Modules/UI/PopupQueueService.cs) | [PopupQueueService](../../Packages/com.hcgf.framework/Modules/UI/PopupQueueService.cs#L13) | 6 | D050 |
| <a id="s64"></a>[64 PrimeTweenViewTransition.cs](../../Packages/com.hcgf.framework/Modules/UI/PrimeTweenViewTransition.cs) | [PrimeTweenViewTransition](../../Packages/com.hcgf.framework/Modules/UI/PrimeTweenViewTransition.cs#L14) | 2 | D055 |
| <a id="s65"></a>[65 ReactivePresenterBase.cs](../../Packages/com.hcgf.framework/Modules/UI/ReactivePresenterBase.cs) | [ReactivePresenterBase](../../Packages/com.hcgf.framework/Modules/UI/ReactivePresenterBase.cs#L15) · [RedDotR3Extensions](../../Packages/com.hcgf.framework/Modules/UI/ReactivePresenterBase.cs#L63) | 1 | D049 D127 |
| <a id="s66"></a>[66 RedDotBadgeView.cs](../../Packages/com.hcgf.framework/Modules/UI/RedDotBadgeView.cs) | [RedDotBadgeView](../../Packages/com.hcgf.framework/Modules/UI/RedDotBadgeView.cs#L15) | 3 | D052 |
| <a id="s67"></a>[67 RedDotService.cs](../../Packages/com.hcgf.framework/Modules/UI/RedDotService.cs) | [RedDotService](../../Packages/com.hcgf.framework/Modules/UI/RedDotService.cs#L12) | 3 | D052 D127 |
| <a id="s68"></a>[68 SafeAreaFitter.cs](../../Packages/com.hcgf.framework/Modules/UI/SafeAreaFitter.cs) | [SafeAreaFitter](../../Packages/com.hcgf.framework/Modules/UI/SafeAreaFitter.cs#L8) | 2 | D053 |
| <a id="s69"></a>[69 UIBackButtonHandler.cs](../../Packages/com.hcgf.framework/Modules/UI/UIBackButtonHandler.cs) | [UIBackButtonHandler](../../Packages/com.hcgf.framework/Modules/UI/UIBackButtonHandler.cs#L12) | 2 | D051 |
| <a id="s70"></a>[70 UIRoot.cs](../../Packages/com.hcgf.framework/Modules/UI/UIRoot.cs) | [UIRoot](../../Packages/com.hcgf.framework/Modules/UI/UIRoot.cs#L9) | 2 | D048 |
| <a id="s71"></a>[71 UIRuntimeSettings.cs](../../Packages/com.hcgf.framework/Modules/UI/UIRuntimeSettings.cs) | [UIRuntimeSettings](../../Packages/com.hcgf.framework/Modules/UI/UIRuntimeSettings.cs#L9) | 0 | D014 |
| <a id="s72"></a>[72 UIService.cs](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs) | [IFullscreenCullable](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs#L18) · [IViewAttachablePresenter](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs#L26) · [WindowPresenterBase](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs#L35) · [UIService](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs#L128) | 20 | D048 D049 |
| <a id="s73"></a>[73 UISettingsAsset.cs](../../Packages/com.hcgf.framework/Modules/UI/UISettingsAsset.cs) | [UISettingsAsset](../../Packages/com.hcgf.framework/Modules/UI/UISettingsAsset.cs#L9) | 1 | D014 |
| <a id="s74"></a>[74 ViewBase.cs](../../Packages/com.hcgf.framework/Modules/UI/ViewBase.cs) | [ViewBase](../../Packages/com.hcgf.framework/Modules/UI/ViewBase.cs#L12) | 2 | D048 |
| <a id="s75"></a>[75 AssetReleaseOnDestroy.cs](../../Packages/com.hcgf.framework/Runtime/Assets/AssetReleaseOnDestroy.cs) | [AssetReleaseOnDestroy](../../Packages/com.hcgf.framework/Runtime/Assets/AssetReleaseOnDestroy.cs#L13) | 2 | D033 |
| <a id="s76"></a>[76 LocalAssetService.cs](../../Packages/com.hcgf.framework/Runtime/Assets/LocalAssetService.cs) | [ActiveAssetLeaseDiagnostic](../../Packages/com.hcgf.framework/Runtime/Assets/LocalAssetService.cs#L11) · [LocalAssetService](../../Packages/com.hcgf.framework/Runtime/Assets/LocalAssetService.cs#L31) | 9 | D032 |
| <a id="s77"></a>[77 LocalSceneService.cs](../../Packages/com.hcgf.framework/Runtime/Assets/LocalSceneService.cs) | [LocalSceneService](../../Packages/com.hcgf.framework/Runtime/Assets/LocalSceneService.cs#L18) | 3 | D034 |
| <a id="s78"></a>[78 StagedBootPipeline.cs](../../Packages/com.hcgf.framework/Runtime/Bootstrap/StagedBootPipeline.cs) | [BootStepOutcome](../../Packages/com.hcgf.framework/Runtime/Bootstrap/StagedBootPipeline.cs#L11) · [StagedBootPipeline](../../Packages/com.hcgf.framework/Runtime/Bootstrap/StagedBootPipeline.cs#L35) | 5 | D012 D124 · [Outcomes](DevelopmentCoverage.md#五项接入补充) |
| <a id="s79"></a>[79 CommandBuffer.cs](../../Packages/com.hcgf.framework/Runtime/Commands/CommandBuffer.cs) | [CommandBuffer](../../Packages/com.hcgf.framework/Runtime/Commands/CommandBuffer.cs#L13) | 5 | D031 |
| <a id="s80"></a>[80 CommandContracts.cs](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs) | [ICommand](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L10) · [IUndoableCommand](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L18) · [IAsyncCommand](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L26) · [IAsyncUndoableCommand](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L34) · [IConditionalCommand](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L42) · [CommandExecutionKind](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L47) · [CommandExecutionEvent](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L56) | 5 | D029 D030 |
| <a id="s81"></a>[81 CommandHistory.cs](../../Packages/com.hcgf.framework/Runtime/Commands/CommandHistory.cs) | [CommandHistory](../../Packages/com.hcgf.framework/Runtime/Commands/CommandHistory.cs#L10) · [TransactionScope](../../Packages/com.hcgf.framework/Runtime/Commands/CommandHistory.cs#L238) | 9 | D029 |
| <a id="s82"></a>[82 CommandQueue.cs](../../Packages/com.hcgf.framework/Runtime/Commands/CommandQueue.cs) | [CommandQueue](../../Packages/com.hcgf.framework/Runtime/Commands/CommandQueue.cs#L12) | 8 | D030 |
| <a id="s83"></a>[83 CompositeCommand.cs](../../Packages/com.hcgf.framework/Runtime/Commands/CompositeCommand.cs) | [CompositeCommand](../../Packages/com.hcgf.framework/Runtime/Commands/CompositeCommand.cs#L12) · [AsyncCompositeCommand](../../Packages/com.hcgf.framework/Runtime/Commands/CompositeCommand.cs#L72) | 8 | D030 |
| <a id="s84"></a>[84 VContainerRegistrar.cs](../../Packages/com.hcgf.framework/Runtime/DI/VContainerRegistrar.cs) | [VContainerRegistrar](../../Packages/com.hcgf.framework/Runtime/DI/VContainerRegistrar.cs#L15) | 8 | D011 |
| <a id="s85"></a>[85 HcgfLog.cs](../../Packages/com.hcgf.framework/Runtime/Diagnostics/HcgfLog.cs) | [HcgfLogLevel](../../Packages/com.hcgf.framework/Runtime/Diagnostics/HcgfLog.cs#L5) · [HcgfLog](../../Packages/com.hcgf.framework/Runtime/Diagnostics/HcgfLog.cs#L20) | 9 | D024 |
| <a id="s86"></a>[86 MainThreadGuard.cs](../../Packages/com.hcgf.framework/Runtime/Diagnostics/MainThreadGuard.cs) | [MainThreadGuard](../../Packages/com.hcgf.framework/Runtime/Diagnostics/MainThreadGuard.cs#L10) | 3 | D024 |
| <a id="s87"></a>[87 OperationTracer.cs](../../Packages/com.hcgf.framework/Runtime/Diagnostics/OperationTracer.cs) | [OperationTracer](../../Packages/com.hcgf.framework/Runtime/Diagnostics/OperationTracer.cs#L15) | 4 | D025 |
| <a id="s88"></a>[88 StructEventBus.cs](../../Packages/com.hcgf.framework/Runtime/Events/StructEventBus.cs) | [StructEventBus](../../Packages/com.hcgf.framework/Runtime/Events/StructEventBus.cs#L12) | 2 | D023 |
| <a id="s89"></a>[89 ApplicationLifecycleBridge.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/ApplicationLifecycleBridge.cs) | [ApplicationLifecycleBridge](../../Packages/com.hcgf.framework/Runtime/Lifecycle/ApplicationLifecycleBridge.cs#L13) | 3 | D018 |
| <a id="s90"></a>[90 CapabilityReadinessService.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/CapabilityReadinessService.cs) | [CapabilityReadinessService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/CapabilityReadinessService.cs#L12) | 14 | D013 |
| <a id="s91"></a>[91 LifecycleScopes.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/LifecycleScopes.cs) | [LifetimeScopeKind](../../Packages/com.hcgf.framework/Runtime/Lifecycle/LifecycleScopes.cs#L7) · [ManagedLifetimeScope](../../Packages/com.hcgf.framework/Runtime/Lifecycle/LifecycleScopes.cs#L23) · [LifecycleScopeRegistry](../../Packages/com.hcgf.framework/Runtime/Lifecycle/LifecycleScopes.cs#L97) · [WindowScope](../../Packages/com.hcgf.framework/Runtime/Lifecycle/LifecycleScopes.cs#L123) | 10 | D017 |
| <a id="s92"></a>[92 MemoryPressureService.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/MemoryPressureService.cs) | [MemoryPressureService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/MemoryPressureService.cs#L10) | 2 | D019 |
| <a id="s93"></a>[93 MultiProviderFanout.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/MultiProviderFanout.cs) | [MultiProviderFanout](../../Packages/com.hcgf.framework/Runtime/Lifecycle/MultiProviderFanout.cs#L12) | 2 | D020 |
| <a id="s94"></a>[94 PlayerSessionService.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/PlayerSessionService.cs) | [PlayerSessionService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/PlayerSessionService.cs#L7) | 4 | D016 · [SessionChanged](DevelopmentCoverage.md#五项接入补充) |
| <a id="s95"></a>[95 SerialAsyncQueue.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/SerialAsyncQueue.cs) | [SerialAsyncQueue](../../Packages/com.hcgf.framework/Runtime/Lifecycle/SerialAsyncQueue.cs#L14) | 4 | D021 |
| <a id="s96"></a>[96 ShutdownCoordinator.cs](../../Packages/com.hcgf.framework/Runtime/Lifecycle/ShutdownCoordinator.cs) | [ShutdownError](../../Packages/com.hcgf.framework/Runtime/Lifecycle/ShutdownCoordinator.cs#L9) · [ShutdownCoordinator](../../Packages/com.hcgf.framework/Runtime/Lifecycle/ShutdownCoordinator.cs#L27) | 2 | D022 |
| <a id="s97"></a>[97 BoundedObjectPool.cs](../../Packages/com.hcgf.framework/Runtime/Pooling/BoundedObjectPool.cs) | [PoolHandle](../../Packages/com.hcgf.framework/Runtime/Pooling/BoundedObjectPool.cs#L9) · [BoundedObjectPool](../../Packages/com.hcgf.framework/Runtime/Pooling/BoundedObjectPool.cs#L28) | 6 | D035 |
| <a id="s98"></a>[98 GameObjectPool.cs](../../Packages/com.hcgf.framework/Runtime/Pooling/GameObjectPool.cs) | [IPoolable](../../Packages/com.hcgf.framework/Runtime/Pooling/GameObjectPool.cs#L11) · [GameObjectPool](../../Packages/com.hcgf.framework/Runtime/Pooling/GameObjectPool.cs#L21) | 8 | D036 |
| <a id="s99"></a>[99 PrefabPoolRegistry.cs](../../Packages/com.hcgf.framework/Runtime/Pooling/PrefabPoolRegistry.cs) | [PrefabPoolRegistry](../../Packages/com.hcgf.framework/Runtime/Pooling/PrefabPoolRegistry.cs#L15) | 7 | D036 |
| <a id="s100"></a>[100 LocalConsentService.cs](../../Packages/com.hcgf.framework/Runtime/Privacy/LocalConsentService.cs) | [ConsentPrefsModel](../../Packages/com.hcgf.framework/Runtime/Privacy/LocalConsentService.cs#L15) · [LocalConsentService](../../Packages/com.hcgf.framework/Runtime/Privacy/LocalConsentService.cs#L52) | 6 | D063 |
| <a id="s101"></a>[101 CoreRuntimeModule.cs](../../Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs) | [RuntimeSystemClock](../../Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs#L28) | 0 | D011 |
| <a id="s102"></a>[102 BucketFrameCodec.cs](../../Packages/com.hcgf.framework/Runtime/Save/BucketFrameCodec.cs) | [BucketRecordFrame](../../Packages/com.hcgf.framework/Runtime/Save/BucketFrameCodec.cs#L10) · [DecodedBucketFrame](../../Packages/com.hcgf.framework/Runtime/Save/BucketFrameCodec.cs#L24) · [BucketFrameCodec](../../Packages/com.hcgf.framework/Runtime/Save/BucketFrameCodec.cs#L48) | 2 | D039 |
| <a id="s103"></a>[103 BucketStores.cs](../../Packages/com.hcgf.framework/Runtime/Save/BucketStores.cs) | [InMemoryBucketStore](../../Packages/com.hcgf.framework/Runtime/Save/BucketStores.cs#L9) · [FileBucketStore](../../Packages/com.hcgf.framework/Runtime/Save/BucketStores.cs#L48) | 9 | D040 |
| <a id="s104"></a>[104 Crc32.cs](../../Packages/com.hcgf.framework/Runtime/Save/Crc32.cs) | [Crc32](../../Packages/com.hcgf.framework/Runtime/Save/Crc32.cs#L6) | 1 | D039 |
| <a id="s105"></a>[105 LocalClaimLedgerModel.cs](../../Packages/com.hcgf.framework/Runtime/Save/LocalClaimLedgerModel.cs) | [LocalClaimLedgerModel](../../Packages/com.hcgf.framework/Runtime/Save/LocalClaimLedgerModel.cs#L16) | 6 | D043 D125 |
| <a id="s106"></a>[106 ShardedSaveService.cs](../../Packages/com.hcgf.framework/Runtime/Save/ShardedSaveService.cs) | [SaveBucketCommittedEvent](../../Packages/com.hcgf.framework/Runtime/Save/ShardedSaveService.cs#L12) · [ShardedSaveService](../../Packages/com.hcgf.framework/Runtime/Save/ShardedSaveService.cs#L28) | 8 | D039 D041 D042 |
| <a id="s107"></a>[107 AppRuntimeSettings.cs](../../Packages/com.hcgf.framework/Runtime/Settings/AppRuntimeSettings.cs) | [AppRuntimeSettings](../../Packages/com.hcgf.framework/Runtime/Settings/AppRuntimeSettings.cs#L10) | 1 | D014 |
| <a id="s108"></a>[108 AppRuntimeSettingsAsset.cs](../../Packages/com.hcgf.framework/Runtime/Settings/AppRuntimeSettingsAsset.cs) | [AppRuntimeSettingsAsset](../../Packages/com.hcgf.framework/Runtime/Settings/AppRuntimeSettingsAsset.cs#L11) | 1 | D014 |
| <a id="s109"></a>[109 HcgfModuleSettingsAsset.cs](../../Packages/com.hcgf.framework/Runtime/Settings/HcgfModuleSettingsAsset.cs) | [HcgfModuleSettingsAsset](../../Packages/com.hcgf.framework/Runtime/Settings/HcgfModuleSettingsAsset.cs#L12) | 1 | D014 |
| <a id="s110"></a>[110 HcgfRuntimeProfileAsset.cs](../../Packages/com.hcgf.framework/Runtime/Settings/HcgfRuntimeProfileAsset.cs) | [PlatformSettingsOverrideEntry](../../Packages/com.hcgf.framework/Runtime/Settings/HcgfRuntimeProfileAsset.cs#L9) · [HcgfRuntimeProfileAsset](../../Packages/com.hcgf.framework/Runtime/Settings/HcgfRuntimeProfileAsset.cs#L22) | 2 | D014 |
| <a id="s111"></a>[111 RuntimeSettingsRegistry.cs](../../Packages/com.hcgf.framework/Runtime/Settings/RuntimeSettingsRegistry.cs) | [RuntimeSettingsRegistry](../../Packages/com.hcgf.framework/Runtime/Settings/RuntimeSettingsRegistry.cs#L12) · [RuntimeModuleInstallContext](../../Packages/com.hcgf.framework/Runtime/Settings/RuntimeSettingsRegistry.cs#L226) | 10 | D014 D015 |
| <a id="s112"></a>[112 StateMachine.cs](../../Packages/com.hcgf.framework/Runtime/StateMachine/StateMachine.cs) | [IState](../../Packages/com.hcgf.framework/Runtime/StateMachine/StateMachine.cs#L6) · [StateMachine](../../Packages/com.hcgf.framework/Runtime/StateMachine/StateMachine.cs#L16) | 6 | D026 |
| <a id="s113"></a>[113 TimerService.cs](../../Packages/com.hcgf.framework/Runtime/Time/TimerService.cs) | [TimerService](../../Packages/com.hcgf.framework/Runtime/Time/TimerService.cs#L10) | 8 | D027 |
| <a id="s114"></a>[114 TrustedClockService.cs](../../Packages/com.hcgf.framework/Runtime/Time/TrustedClockService.cs) | [TrustedClockService](../../Packages/com.hcgf.framework/Runtime/Time/TrustedClockService.cs#L15) | 2 | D028 |
| <a id="s115"></a>[115 BootSceneBuilderMenu.cs](../../Packages/com.hcgf.framework/Tools/Editor/BootSceneBuilderMenu.cs) | [BootSceneBuilderMenu](../../Packages/com.hcgf.framework/Tools/Editor/BootSceneBuilderMenu.cs#L12) | 3 | D104 D134 |
| <a id="s116"></a>[116 CreateGameWizardWindow.cs](../../Packages/com.hcgf.framework/Tools/Editor/CreateGameWizardWindow.cs) | [CreateGameWizardWindow](../../Packages/com.hcgf.framework/Tools/Editor/CreateGameWizardWindow.cs#L21) | 2 | D105 D134 |
| <a id="s117"></a>[117 HcgfBuildPreprocessor.cs](../../Packages/com.hcgf.framework/Tools/Editor/HcgfBuildPreprocessor.cs) | [BuildPreflightResult](../../Packages/com.hcgf.framework/Tools/Editor/HcgfBuildPreprocessor.cs#L14) · [HcgfBuildPreprocessor](../../Packages/com.hcgf.framework/Tools/Editor/HcgfBuildPreprocessor.cs#L26) | 3 | D106 |
| <a id="s118"></a>[118 HCGFStudioHubWindow.cs](../../Packages/com.hcgf.framework/Tools/Editor/HCGFStudioHubWindow.cs) | [HCGFStudioHubWindow](../../Packages/com.hcgf.framework/Tools/Editor/HCGFStudioHubWindow.cs#L25) | 1 | D105 |
| <a id="s119"></a>[119 IosPackageBuildProcessor.cs](../../Packages/com.hcgf.framework/Tools/Editor/IosPackageBuildProcessor.cs) | [IosPackageBuildProcessor](../../Packages/com.hcgf.framework/Tools/Editor/IosPackageBuildProcessor.cs#L21) | 3 | D107 |
| <a id="s120"></a>[120 ManageModulesWindow.cs](../../Packages/com.hcgf.framework/Tools/Editor/ManageModulesWindow.cs) | [ManageModulesWindow](../../Packages/com.hcgf.framework/Tools/Editor/ManageModulesWindow.cs#L16) | 1 | D105 |
| <a id="s121"></a>[121 ConfigCodeGenerator.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/ConfigPipeline/ConfigCodeGenerator.cs) | 内部实现 | 0 | D113 |
| <a id="s122"></a>[122 ConfigPipelineEngine.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/ConfigPipeline/ConfigPipelineEngine.cs) | [ConfigSourceKind](../../Packages/com.hcgf.framework/Tools/ToolingCore/ConfigPipeline/ConfigPipelineEngine.cs#L13) · [ConfigProjectionTarget](../../Packages/com.hcgf.framework/Tools/ToolingCore/ConfigPipeline/ConfigPipelineEngine.cs#L20) · [ConfigPipelineResult](../../Packages/com.hcgf.framework/Tools/ToolingCore/ConfigPipeline/ConfigPipelineEngine.cs#L26) · [ConfigPipelineEngine](../../Packages/com.hcgf.framework/Tools/ToolingCore/ConfigPipeline/ConfigPipelineEngine.cs#L57) | 2 | D113 D133 |
| <a id="s123"></a>[123 ProjectDoctorEngine.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/Doctor/ProjectDoctorEngine.cs) | [DoctorSeverity](../../Packages/com.hcgf.framework/Tools/ToolingCore/Doctor/ProjectDoctorEngine.cs#L13) · [DoctorFinding](../../Packages/com.hcgf.framework/Tools/ToolingCore/Doctor/ProjectDoctorEngine.cs#L20) · [ProjectDoctorReport](../../Packages/com.hcgf.framework/Tools/ToolingCore/Doctor/ProjectDoctorEngine.cs#L30) · [ProjectDoctorEngine](../../Packages/com.hcgf.framework/Tools/ToolingCore/Doctor/ProjectDoctorEngine.cs#L45) | 2 | D116 |
| <a id="s124"></a>[124 FileOwnershipModel.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/FileOwnershipModel.cs) | [FileOwnershipClass](../../Packages/com.hcgf.framework/Tools/ToolingCore/FileOwnershipModel.cs#L9) · [OwnershipAuditIssue](../../Packages/com.hcgf.framework/Tools/ToolingCore/FileOwnershipModel.cs#L21) · [FileOwnershipClassifier](../../Packages/com.hcgf.framework/Tools/ToolingCore/FileOwnershipModel.cs#L40) | 5 | D114 |
| <a id="s125"></a>[125 ModuleCatalogDiscovery.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModuleCatalogDiscovery.cs) | [CatalogModuleEntry](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModuleCatalogDiscovery.cs#L9) · [CatalogProviderEntry](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModuleCatalogDiscovery.cs#L27) · [ModuleCatalogSnapshot](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModuleCatalogDiscovery.cs#L42) · [ModuleCatalogDiscovery](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModuleCatalogDiscovery.cs#L56) | 1 | D110 |
| <a id="s126"></a>[126 ModulePlanEngine.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModulePlanEngine.cs) | [ModulePlanOperation](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModulePlanEngine.cs#L9) · [ModuleMutationPlan](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModulePlanEngine.cs#L18) · [ModulePlanEngine](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/ModulePlanEngine.cs#L83) | 7 | D117 D118 D119 |
| <a id="s127"></a>[127 TransactionalPlanExecutor.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/TransactionalPlanExecutor.cs) | [ExecutionResult](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/TransactionalPlanExecutor.cs#L10) · [TransactionalPlanExecutor](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/TransactionalPlanExecutor.cs#L23) | 3 | D117 D118 D119 D120 |
| <a id="s128"></a>[128 TargetPlatformSyncEngine.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/Platforms/TargetPlatformSyncEngine.cs) | [PlatformProfileInfo](../../Packages/com.hcgf.framework/Tools/ToolingCore/Platforms/TargetPlatformSyncEngine.cs#L9) · [PlatformSyncReport](../../Packages/com.hcgf.framework/Tools/ToolingCore/Platforms/TargetPlatformSyncEngine.cs#L23) · [TargetPlatformSyncEngine](../../Packages/com.hcgf.framework/Tools/ToolingCore/Platforms/TargetPlatformSyncEngine.cs#L38) | 3 | D121 |
| <a id="s129"></a>[129 ProjectLockManifests.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs) | [GameProfileManifest](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs#L10) · [GamePlatformsManifest](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs#L20) · [ManagedFileDigest](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs#L26) · [ModuleSaveSchemaEntry](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs#L32) · [HcgfLockManifest](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs#L39) · [ProjectLockManager](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs#L58) | 4 | D115 |
| <a id="s130"></a>[130 GameScaffoldingEngine.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/GameScaffoldingEngine.cs) | [GamePresetKind](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/GameScaffoldingEngine.cs#L11) · [CreateGameRequest](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/GameScaffoldingEngine.cs#L20) · [CreateGamePreview](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/GameScaffoldingEngine.cs#L31) · [ScaffoldResult](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/GameScaffoldingEngine.cs#L40) · [GameScaffoldingEngine](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/GameScaffoldingEngine.cs#L51) | 7 | D111 D112 |
| <a id="s131"></a>[131 SourceMetadataScanner.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/SourceMetadataScanner.cs) | [ScannedModuleInfo](../../Packages/com.hcgf.framework/Tools/ToolingCore/SourceMetadataScanner.cs#L9) · [ScannedProviderInfo](../../Packages/com.hcgf.framework/Tools/ToolingCore/SourceMetadataScanner.cs#L27) · [SourceMetadataScanner](../../Packages/com.hcgf.framework/Tools/ToolingCore/SourceMetadataScanner.cs#L52) | 4 | D110 |
| <a id="s132"></a>[132 ToolingJson.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/ToolingJson.cs) | [ToolingJson](../../Packages/com.hcgf.framework/Tools/ToolingCore/ToolingJson.cs#L13) | 9 | D113 |
| <a id="s133"></a>[133 FrameworkUpgradeEngine.cs](../../Packages/com.hcgf.framework/Tools/ToolingCore/Upgrade/FrameworkUpgradeEngine.cs) | [UpgradePlan](../../Packages/com.hcgf.framework/Tools/ToolingCore/Upgrade/FrameworkUpgradeEngine.cs#L12) · [UpgradeReport](../../Packages/com.hcgf.framework/Tools/ToolingCore/Upgrade/FrameworkUpgradeEngine.cs#L22) · [FrameworkUpgradeEngine](../../Packages/com.hcgf.framework/Tools/ToolingCore/Upgrade/FrameworkUpgradeEngine.cs#L38) | 2 | D122 |
| <a id="s134"></a>[134 AdsModule.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/AdsModule.cs) | 内部实现 | 0 | D079 |
| <a id="s135"></a>[135 AdServiceFacade.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/AdServiceFacade.cs) | [AdServiceFacade](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/AdServiceFacade.cs#L11) | 1 | D079 |
| <a id="s136"></a>[136 BannerAdService.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/BannerAdService.cs) | [BannerAdService](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/BannerAdService.cs#L13) | 3 | D080 |
| <a id="s137"></a>[137 InterstitialAdService.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/InterstitialAdService.cs) | [InterstitialAdService](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/InterstitialAdService.cs#L16) | 3 | D081 |
| <a id="s138"></a>[138 RewardedAdOpportunityStrategy.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/RewardedAdOpportunityStrategy.cs) | [RewardedAdOpportunityStrategy](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/RewardedAdOpportunityStrategy.cs#L15) | 1 | D083 |
| <a id="s139"></a>[139 RewardedAdService.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/RewardedAdService.cs) | [RewardedAdService](../../Packages/com.hcgf.monetization/Runtime/Ads/Formats/RewardedAdService.cs#L26) | 3 | D082 |
| <a id="s140"></a>[140 FrozenQuoteLedgerModel.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Ledger/FrozenQuoteLedgerModel.cs) | [FrozenQuoteState](../../Packages/com.hcgf.monetization/Runtime/Ads/Ledger/FrozenQuoteLedgerModel.cs#L10) · [FrozenRewardQuote](../../Packages/com.hcgf.monetization/Runtime/Ads/Ledger/FrozenQuoteLedgerModel.cs#L23) · [FrozenQuoteLedgerModel](../../Packages/com.hcgf.monetization/Runtime/Ads/Ledger/FrozenQuoteLedgerModel.cs#L91) | 8 | D082 |
| <a id="s141"></a>[141 AdFrequencyTracker.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdFrequencyTracker.cs) | [AdFrequencyTracker](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdFrequencyTracker.cs#L12) | 6 | D079 |
| <a id="s142"></a>[142 AdPolicyPipeline.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs) | [AdPolicyPipeline](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L15) · [EmergencyKillSwitchRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L135) · [NetworkOnlineRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L145) · [PrivacyConsentRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L155) · [NoAdsEntitlementRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L165) · [TutorialCompletedRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L176) · [MinPlayerLevelRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L186) · [ReentrancyRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L200) · [InterstitialCooldownRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L208) · [PostRewardedCooldownRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L223) · [SessionCapRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L238) · [DailyCapRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L254) · [ProviderReadinessRule](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyPipeline.cs#L270) | 16 | D079 D130 |
| <a id="s143"></a>[143 AdPolicySettings.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicySettings.cs) | [AdPolicySettings](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicySettings.cs#L9) | 6 | D079 |
| <a id="s144"></a>[144 AdPolicyStateModel.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyStateModel.cs) | [AdPolicyStateModel](../../Packages/com.hcgf.monetization/Runtime/Ads/Policy/AdPolicyStateModel.cs#L12) | 6 | D079 D130 |
| <a id="s145"></a>[145 AdPresentationCoordinator.cs](../../Packages/com.hcgf.monetization/Runtime/Ads/Presentation/AdPresentationCoordinator.cs) | [AdPresentationCoordinator](../../Packages/com.hcgf.monetization/Runtime/Ads/Presentation/AdPresentationCoordinator.cs#L24) | 4 | D081 |
| <a id="s146"></a>[146 EntitlementLedgerModel.cs](../../Packages/com.hcgf.monetization/Runtime/Core/Entitlements/EntitlementLedgerModel.cs) | [EntitlementLedgerModel](../../Packages/com.hcgf.monetization/Runtime/Core/Entitlements/EntitlementLedgerModel.cs#L16) | 6 | D085 D131 |
| <a id="s147"></a>[147 EntitlementService.cs](../../Packages/com.hcgf.monetization/Runtime/Core/Entitlements/EntitlementService.cs) | [EntitlementService](../../Packages/com.hcgf.monetization/Runtime/Core/Entitlements/EntitlementService.cs#L15) | 5 | D085 D131 |
| <a id="s148"></a>[148 MonetizationTransactionGuard.cs](../../Packages/com.hcgf.monetization/Runtime/Core/Fencing/MonetizationTransactionGuard.cs) | [MonetizationTransactionGuard](../../Packages/com.hcgf.monetization/Runtime/Core/Fencing/MonetizationTransactionGuard.cs#L12) | 2 | D084 |
| <a id="s149"></a>[149 HttpRemoteRewardFulfillmentPort.cs](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/HttpRemoteRewardFulfillmentPort.cs) | [HttpRemoteRewardFulfillmentPort](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/HttpRemoteRewardFulfillmentPort.cs#L19) | 1 | D084 |
| <a id="s150"></a>[150 MonetizationFulfillmentService.cs](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/MonetizationFulfillmentService.cs) | [MonetizationFulfillmentService](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/MonetizationFulfillmentService.cs#L20) | 5 | D084 |
| <a id="s151"></a>[151 PendingFulfillmentLedgerModel.cs](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/PendingFulfillmentLedgerModel.cs) | [PendingFulfillmentEntry](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/PendingFulfillmentLedgerModel.cs#L10) · [PendingFulfillmentLedgerModel](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/PendingFulfillmentLedgerModel.cs#L23) | 5 | D084 |
| <a id="s152"></a>[152 MonetizationCoreModule.cs](../../Packages/com.hcgf.monetization/Runtime/Core/MonetizationCoreModule.cs) | 内部实现 | 0 | D084 |
| <a id="s153"></a>[153 RevenueAttributionBridge.cs](../../Packages/com.hcgf.monetization/Runtime/Core/Revenue/RevenueAttributionBridge.cs) | [RevenueAttributionBridge](../../Packages/com.hcgf.monetization/Runtime/Core/Revenue/RevenueAttributionBridge.cs#L14) | 2 | D066 |
| <a id="s154"></a>[154 OpportunitiesModule.cs](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunitiesModule.cs) | 内部实现 | 0 | D083 |
| <a id="s155"></a>[155 OpportunityContextBuilder.cs](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityContextBuilder.cs) | [OpportunitiesSettings](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityContextBuilder.cs#L6) · [OpportunityContextBuilder](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityContextBuilder.cs#L16) | 1 | D083 |
| <a id="s156"></a>[156 OpportunityOrchestrator.cs](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityOrchestrator.cs) | [OpportunityEvaluator](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityOrchestrator.cs#L13) · [FreeOptionStrategy](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityOrchestrator.cs#L99) · [CurrencyExchangeOptionStrategy](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityOrchestrator.cs#L142) · [MonetizationOpportunityOrchestrator](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunityOrchestrator.cs#L177) | 8 | D083 D129 |
| <a id="s157"></a>[157 ProductCatalog.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Catalog/ProductCatalog.cs) | [ProductCatalogSettings](../../Packages/com.hcgf.monetization/Runtime/Purchases/Catalog/ProductCatalog.cs#L12) · [ProductCatalog](../../Packages/com.hcgf.monetization/Runtime/Purchases/Catalog/ProductCatalog.cs#L27) | 10 | D086 |
| <a id="s158"></a>[158 ProductCatalogBootStep.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Catalog/ProductCatalogBootStep.cs) | [ProductCatalogBootStep](../../Packages/com.hcgf.monetization/Runtime/Purchases/Catalog/ProductCatalogBootStep.cs#L15) | 1 | D086 |
| <a id="s159"></a>[159 BffMonetizationClients.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs) | [BffProductCatalogSource](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs#L20) · [BffRevocationSyncService](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs#L62) · [BffRevocationSyncBootStep](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs#L154) | 3 | D087 |
| <a id="s160"></a>[160 HttpPurchaseVerificationGateway.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs) | [PurchaseGatewaySettings](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs#L14) · [HttpPurchaseVerificationGateway](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs#L34) | 5 | D087 |
| <a id="s161"></a>[161 PendingOrderLedgerModel.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Ledger/PendingOrderLedgerModel.cs) | [PendingPurchaseOrder](../../Packages/com.hcgf.monetization/Runtime/Purchases/Ledger/PendingOrderLedgerModel.cs#L9) · [PendingOrderLedgerModel](../../Packages/com.hcgf.monetization/Runtime/Purchases/Ledger/PendingOrderLedgerModel.cs#L34) | 9 | D088 |
| <a id="s162"></a>[162 PurchaseOrderProcessor.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Pipeline/PurchaseOrderProcessor.cs) | [PurchaseOrderProcessor](../../Packages/com.hcgf.monetization/Runtime/Purchases/Pipeline/PurchaseOrderProcessor.cs#L24) | 2 | D088 |
| <a id="s163"></a>[163 PurchasesModule.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/PurchasesModule.cs) | 内部实现 | 0 | D087 |
| <a id="s164"></a>[164 IapOpportunityStrategy.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/IapOpportunityStrategy.cs) | [IapOpportunityStrategy](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/IapOpportunityStrategy.cs#L14) | 1 | D083 |
| <a id="s165"></a>[165 PurchaseService.cs](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs) | [PurchaseService](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs#L30) | 4 | D087 |
| <a id="s166"></a>[166 DevSimAdMediationProvider.cs](../../Packages/com.hcgf.monetization/Runtime/Simulation/DevSimAdMediationProvider.cs) | [DevSimAdMediationProvider](../../Packages/com.hcgf.monetization/Runtime/Simulation/DevSimAdMediationProvider.cs#L17) | 5 | D080 D081 D082 |
| <a id="s167"></a>[167 DevSimPurchaseProviders.cs](../../Packages/com.hcgf.monetization/Runtime/Simulation/DevSimPurchaseProviders.cs) | [DevSimPurchaseChannel](../../Packages/com.hcgf.monetization/Runtime/Simulation/DevSimPurchaseProviders.cs#L17) · [DevSimPurchaseVerificationGateway](../../Packages/com.hcgf.monetization/Runtime/Simulation/DevSimPurchaseProviders.cs#L113) | 7 | D088 |
| <a id="s168"></a>[168 MonetizationSimulationProviders.cs](../../Packages/com.hcgf.monetization/Runtime/Simulation/MonetizationSimulationProviders.cs) | 内部实现 | 0 | D088 |
| <a id="s169"></a>[169 BffSessionClient.cs](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) | [BffSessionClient](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs#L20) | 5 | D089 |
| <a id="s170"></a>[170 CloudSaveSyncService.cs](../../Packages/com.hcgf.online/Runtime/CloudSave/CloudSaveSyncService.cs) | [CloudSaveSyncService](../../Packages/com.hcgf.online/Runtime/CloudSave/CloudSaveSyncService.cs#L21) | 5 | D090 |
| <a id="s171"></a>[171 GuestAccountMigrationService.cs](../../Packages/com.hcgf.online/Runtime/CloudSave/GuestAccountMigrationService.cs) | [GuestAccountMigrationService](../../Packages/com.hcgf.online/Runtime/CloudSave/GuestAccountMigrationService.cs#L18) | 1 | D091 |
| <a id="s172"></a>[172 HttpCloudSaveTransport.cs](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs) | [HttpCloudSaveTransport](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs#L18) | 5 | D090 |
| <a id="s173"></a>[173 OnlineModules.cs](../../Packages/com.hcgf.online/Runtime/OnlineModules.cs) | 内部实现 | 0 | D089 |
| <a id="s174"></a>[174 OnlineSimulationProviders.cs](../../Packages/com.hcgf.online/Runtime/Simulation/OnlineSimulationProviders.cs) | [DevSimCloudSaveTransport](../../Packages/com.hcgf.online/Runtime/Simulation/OnlineSimulationProviders.cs#L19) | 5 | D132 |
| <a id="s175"></a>[175 Program.cs](../../Tools/DotNet/HCGF.BaselineGate/Program.cs) | 内部实现 | 0 | D108 |
| <a id="s176"></a>[176 Program.cs](../../Tools/DotNet/HCGF.Cli/Program.cs) | 内部实现 | 0 | D110 D111 D112 D113 D114 D115 D116 D117 D118 D119 D120 D121 D122 |
| <a id="s177"></a>[177 DiagnosticDescriptors.cs](../../Tools/DotNet/HCGF.Codegen/DiagnosticDescriptors.cs) | 内部实现 | 0 | D108 |
| <a id="s178"></a>[178 HcgfArchitectureAnalyzer.cs](../../Tools/DotNet/HCGF.Codegen/HcgfArchitectureAnalyzer.cs) | [HcgfArchitectureAnalyzer](../../Tools/DotNet/HCGF.Codegen/HcgfArchitectureAnalyzer.cs#L15) | 1 | D108 |
| <a id="s179"></a>[179 HcgfAssemblyManifestGenerator.cs](../../Tools/DotNet/HCGF.Codegen/HcgfAssemblyManifestGenerator.cs) | [HcgfAssemblyManifestGenerator](../../Tools/DotNet/HCGF.Codegen/HcgfAssemblyManifestGenerator.cs#L18) | 1 | D011 D109 |
| <a id="s180"></a>[180 HcgfBootstrapGenerator.cs](../../Tools/DotNet/HCGF.Codegen/HcgfBootstrapGenerator.cs) | [HcgfBootstrapGenerator](../../Tools/DotNet/HCGF.Codegen/HcgfBootstrapGenerator.cs#L18) | 1 | D011 D109 |
| <a id="s181"></a>[181 BattlePassFeature.cs](../../Tools/Templates/Features/BattlePass/BattlePassFeature.cs) | [OfficialBattlePassModel](../../Tools/Templates/Features/BattlePass/BattlePassFeature.cs#L12) · [OfficialBattlePassService](../../Tools/Templates/Features/BattlePass/BattlePassFeature.cs#L53) · [BattlePassFeatureRegistration](../../Tools/Templates/Features/BattlePass/BattlePassFeature.cs#L153) | 11 | D099 |
| <a id="s182"></a>[182 CheckInFeature.cs](../../Tools/Templates/Features/CheckIn/CheckInFeature.cs) | [CheckInSaveModel](../../Tools/Templates/Features/CheckIn/CheckInFeature.cs#L13) · [CheckInService](../../Tools/Templates/Features/CheckIn/CheckInFeature.cs#L75) · [CheckInFeatureRegistration](../../Tools/Templates/Features/CheckIn/CheckInFeature.cs#L166) | 11 | D100 |
| <a id="s183"></a>[183 LimitedEventFeature.cs](../../Tools/Templates/Features/LimitedEvent/LimitedEventFeature.cs) | [EventPhase](../../Tools/Templates/Features/LimitedEvent/LimitedEventFeature.cs#L14) · [LimitedEventSaveModel](../../Tools/Templates/Features/LimitedEvent/LimitedEventFeature.cs#L23) · [LimitedEventService](../../Tools/Templates/Features/LimitedEvent/LimitedEventFeature.cs#L82) · [LimitedEventFeatureRegistration](../../Tools/Templates/Features/LimitedEvent/LimitedEventFeature.cs#L152) | 13 | D101 |
| <a id="s184"></a>[184 OfferFeature.cs](../../Tools/Templates/Features/Offer/OfferFeature.cs) | [OfferSaveModel](../../Tools/Templates/Features/Offer/OfferFeature.cs#L14) · [OfferService](../../Tools/Templates/Features/Offer/OfferFeature.cs#L74) · [OfferFeatureRegistration](../../Tools/Templates/Features/Offer/OfferFeature.cs#L133) | 9 | D102 |
| <a id="s185"></a>[185 QuestFeature.cs](../../Tools/Templates/Features/Quest/QuestFeature.cs) | [QuestPeriod](../../Tools/Templates/Features/Quest/QuestFeature.cs#L13) · [QuestProgressEntry](../../Tools/Templates/Features/Quest/QuestFeature.cs#L20) · [QuestSaveModel](../../Tools/Templates/Features/Quest/QuestFeature.cs#L29) · [QuestService](../../Tools/Templates/Features/Quest/QuestFeature.cs#L78) · [QuestFeatureRegistration](../../Tools/Templates/Features/Quest/QuestFeature.cs#L160) | 10 | D103 |

## 公开方法检索

下列为源码反查范围。同名重载并列。条件编译、属性、构造器和生成代码的计数边界见[清单](DevelopmentCoverage.md)。

- [2 DouyinAdapterSettingsAsset](#s2) · `BuildSettings`
- [3 DouyinAdapterConfig](#s3) · `ResolveAdUnitId`、`ResolveBuyQuantity`、`CanCheckout`
- [3 DouyinPlatformService](#s3) · `GetSafeArea`、`InitializeAsync`、`LoginAsync`、`ShareAsync`、`TriggerGC`、`SetTargetFrameRate`
- [3 DouyinHapticsDriver](#s3) · `Trigger`
- [3 DouyinAdMediationProvider](#s3) · `CheckReadiness`、`ShowInterstitialAsync`、`ShowRewardedAsync`、`ShowBanner`、`HideBanner`、`NotifyRevenueObserved`
- [3 IDouyinRecorderBridge](#s3) · `StartRecording`、`StopRecording`、`ShareRecordingAsync`
- [3 DouyinGameRecorderService](#s3) · `FromBridge`、`StartRecording`、`StartSilentRecording`、`StopRecording`、`DiscardRecording`、`ShareRecordingAsync`
- [3 DouyinSidebarService](#s3) · `CheckEnteredFromSidebarAsync`、`NavigateToSidebarAsync`
- [3 DouyinPurchaseChannel](#s3) · `CheckCheckout`、`CheckReadiness`、`ExecuteStoreCheckoutAsync`、`AcknowledgeOrConsumeAsync`
- [4 NativePlatformService](#s4) · `GetSafeArea`、`InitializeAsync`、`LoginAsync`、`ShareAsync`、`TriggerGC`、`SetTargetFrameRate`
- [4 NativeReceiptPullPurchaseChannel](#s4) · `CheckReadiness`、`FetchProductsAsync`、`ExecuteStoreCheckoutAsync`、`AcknowledgeOrConsumeAsync`
- [6 WeChatAdapterSettingsAsset](#s6) · `BuildSettings`
- [7 WeChatAdapterConfig](#s7) · `ResolveAdUnitId`、`ResolveBuyQuantity`、`CanCheckout`
- [7 WeChatPlatformService](#s7) · `GetSafeArea`、`InitializeAsync`、`LoginAsync`、`ShareAsync`、`TriggerGC`、`SetTargetFrameRate`
- [7 WeChatHapticsDriver](#s7) · `Trigger`
- [7 WeChatAdMediationProvider](#s7) · `CheckReadiness`、`ShowInterstitialAsync`、`ShowRewardedAsync`、`ShowBanner`、`HideBanner`、`NotifyRevenueObserved`
- [7 WeChatMidasPurchaseChannel](#s7) · `CheckCheckout`、`CheckReadiness`、`ExecuteStoreCheckoutAsync`、`AcknowledgeOrConsumeAsync`
- [8 YooAssetService](#s8) · `ContainsAddress`、`LoadAsync`、`PreloadGroupAsync`、`UnloadUnusedAsync`、`TrimMemoryAsync`
- [8 YooSceneService](#s8) · `LoadSceneAsync`、`UnloadSceneAsync`、`ShutdownAsync`
- [8 YooAssetBootStep](#s8) · `ExecuteAsync`
- [9 YooInitParametersFactory](#s9) · `SelectProfile`、`SelectProfile`
- [9 TagPreloadService](#s9) · `EnqueueTags`、`Pause`、`Resume`、`DrainAsync`
- [11 YooAssetSettingsAsset](#s11) · `BuildSettings`
- [12 IUtilityConsideration](#s12) · `Evaluate`
- [12 IUtilityAction](#s12) · `Enter`、`Tick`、`Exit`
- [12 UtilityAiAgent](#s12) · `Tick`、`ScoreAction`
- [13 IAnalyticsSink](#s13) · `Track`
- [13 IAnalyticsBatchSink](#s13) · `TrackBatch`
- [13 ITypedAnalyticsEvent](#s13) · `ToProperties`
- [13 IAnalyticsService](#s13) · `Track`、`Track`、`FlushBuffered`
- [13 IAttributionProvider](#s13) · `ReportAdRevenue`、`ReportPurchaseRevenue`
- [13 IOperationTracer](#s13) · `Record`、`GetEntries`、`GetRecent`
- [14 AssetLease](#s14) · `Dispose`
- [14 IAssetService](#s14) · `ContainsAddress`、`LoadAsync`、`PreloadGroupAsync`、`UnloadUnusedAsync`
- [14 ISceneService](#s14) · `LoadSceneAsync`、`UnloadSceneAsync`、`ShutdownAsync`
- [14 IPreloadService](#s14) · `EnqueueTags`、`Pause`、`Resume`
- [15 IAudioService](#s15) · `PlayMusicAsync`、`StopMusic`、`PreloadSfxAsync`、`PlaySfx`、`ReleaseSfxCache`
- [16 ICloudSaveTransport](#s16) · `GetLatestAsync`、`PutCasAsync`、`MigrateGuestAsync`
- [16 IBucketedCloudSaveTransport](#s16) · `GetLatestBucketAsync`、`PutBucketCasAsync`
- [16 ICloudSaveService](#s16) · `GetKnownVersion`、`PullAsync`、`PullBucketAsync`、`PushWithCasAsync`、`PushBucketWithCasAsync`
- [16 IGuestAccountMigrationService](#s16) · `MigrateGuestAccountAsync`
- [17 IConfigReferenceValidator](#s17) · `ValidateReferences`
- [17 IConfigService](#s17) · `Get`、`LoadAllAsync`
- [17 ILocalizationService](#s17) · `SetLanguage`、`Get`、`Format`
- [17 IRemoteConfigSource](#s17) · `LoadAsync`
- [17 IRemoteConfigService](#s17) · `IsEmergencyStopped`、`GetString`、`GetInt`、`GetFloat`、`GetBool`、`FetchAsync`
- [17 IExperimentService](#s17) · `GetVariant`、`RecordExposure`
- [18 IDebugCommandRegistry](#s18) · `Register`
- [18 HcgfLiveDiagnosticsBridge](#s18) · `Reset`
- [19 ItemAmount](#s19) · `Equals`、`Equals`、`GetHashCode`
- [19 RewardSpec](#s19) · `Local`、`PaidLocal`
- [19 IEconomyQueryPort](#s19) · `GetBalance`、`GetTotal`
- [19 IRewardFulfillmentPort](#s19) · `PrepareGrantLocal`
- [19 IEconomyExchangePort](#s19) · `TryAtomicExchange`
- [19 ILocalRefundPort](#s19) · `PrepareRefund`
- [19 IEconomyClawbackPort](#s19) · `ClawbackPaid`
- [19 IRemoteRewardFulfillmentPort](#s19) · `FulfillAuthoritativeAsync`
- [20 IBootStep](#s20) · `ExecuteAsync`
- [20 IMemoryPressureResponder](#s20) · `TrimMemoryAsync`
- [20 IMemoryPressureService](#s20) · `TrimMemoryAsync`
- [20 CapabilityReadiness](#s20) · `Ready`、`Of`
- [20 ICapabilityReadiness](#s20) · `CheckReadiness`
- [20 PlayerSessionSnapshot](#s20) · `Equals`、`Equals`、`GetHashCode`
- [20 IPlayerSession](#s20) · `IsCurrent`
- [20 IEventBus](#s20) · `Subscribe`、`Publish`
- [20 IShutdownCoordinator](#s20) · `Register`、`ShutdownAsync`
- [21 IServiceRegistrar](#s21) · `RegisterSingleton`、`RegisterSingleton`、`RegisterSingleton`、`RegisterSingletonAsSelfAnd`、`RegisterSingletonAsSelfAnd`、`RegisterTransient`、`RegisterInstance`、`RegisterFactory`
- [21 IServiceResolver](#s21) · `Resolve`、`TryResolve`
- [21 IModuleInstallContext](#s21) · `GetSettingsOrDefault`
- [21 IHcgfModuleInstaller](#s21) · `Install`
- [21 IHcgfProviderInstaller](#s21) · `Install`
- [21 IHcgfAssemblyManifest](#s21) · `RegisterModules`、`TryInstallModule`、`TryInstallProvider`
- [21 IModuleReadinessRegistry](#s21) · `GetModuleState`、`IsModuleOperational`、`QueryCapability`、`QueryCapability`、`GetRegisteredModuleIds`、`GetDeactivatedModuleIds`
- [22 IEntitlementQuery](#s22) · `HasEntitlement`
- [22 EntitlementRevocationContext](#s22) · `UnpaidCancellation`
- [22 IEntitlementRevocationHandler](#s22) · `HandleRevocationAsync`
- [22 IAdPolicyRule](#s22) · `Evaluate`
- [22 RewardedAdRequest](#s22) · `Single`
- [22 IAdMediationProvider](#s22) · `ShowInterstitialAsync`、`ShowRewardedAsync`
- [22 IBannerAdProvider](#s22) · `ShowBanner`、`HideBanner`
- [22 IInterstitialAdService](#s22) · `Evaluate`、`TryShowAsync`
- [22 IRewardedAdService](#s22) · `ShowQuotedAsync`、`RecoverPendingQuotes`
- [22 IBannerAdService](#s22) · `TryShow`、`Hide`
- [22 ProductDefinition](#s22) · `ResolveStoreSku`
- [22 IProductCatalogSource](#s22) · `LoadProductsAsync`
- [22 IStoreProductMetadataProvider](#s22) · `FetchProductsAsync`
- [22 IProductCatalog](#s22) · `TryGetProduct`、`TryGetStoreMetadata`、`GetDisplayInfo`、`SyncFromSourcesAsync`、`RefreshStoreMetadataAsync`
- [22 IStoreCheckoutPreflight](#s22) · `CheckCheckout`
- [22 IPurchaseChannel](#s22) · `ExecuteStoreCheckoutAsync`、`AcknowledgeOrConsumeAsync`
- [22 IPurchaseVerificationGateway](#s22) · `PrecreateOrderAsync`、`VerifyReceiptAsync`、`PollOrderStatusAsync`
- [22 IPurchaseOrderQuery](#s22) · `TryGetOrder`、`GetPendingOrders`
- [22 IPurchaseService](#s22) · `PurchaseAsync`、`RecoverPendingAsync`、`ProcessRefundAsync`
- [22 IOpportunityEligibilityRule](#s22) · `IsEligible`
- [22 IOpportunityExecutionStrategy](#s22) · `ExecuteAsync`
- [22 IMonetizationOpportunityService](#s22) · `Evaluate`、`Evaluate`、`ExecuteAsync`
- [23 IHttpService](#s23) · `SetDefaultHeader`、`RemoveDefaultHeader`、`GetAsync`、`PostJsonAsync`
- [23 IPerRequestHeaderHttpService](#s23) · `GetAsync`
- [23 IBffHttpClient](#s23) · `AuthenticateScopeAsync`、`EnsureScopeTokenAsync`、`FetchServerTimeUtcMsAsync`、`GetAuthenticatedAsync`、`PostAuthenticatedAsync`
- [24 IPlatformService](#s24) · `GetSafeArea`、`InitializeAsync`、`LoginAsync`、`ShareAsync`、`TriggerGC`、`SetTargetFrameRate`
- [24 IHapticsDriver](#s24) · `Trigger`
- [24 IHapticsService](#s24) · `Play`
- [24 IGameRecorderService](#s24) · `StartRecording`、`StopRecording`、`ShareRecordingAsync`
- [24 IRecordingControl](#s24) · `StartSilentRecording`、`DiscardRecording`
- [24 ISidebarService](#s24) · `CheckEnteredFromSidebarAsync`、`NavigateToSidebarAsync`
- [25 IConsentService](#s25) · `ApplyDecision`、`EnsureConsentAsync`
- [26 SaveCommitResult](#s26) · `ToOperationResult`
- [26 ISaveableModel](#s26) · `ResetToDefault`、`Serialize`、`Deserialize`
- [26 ISaveMigrator](#s26) · `Migrate`
- [26 ISaveBatch](#s26) · `MarkDirty`
- [26 ISaveBucketStore](#s26) · `ReadSlotBytes`、`WriteSlotBytes`、`DeleteScope`、`GetRemainingCapacityBytes`
- [26 ISaveService](#s26) · `LoadForCurrentSession`、`GetSequence`、`BeginBatch`、`Commit`、`RetryPendingRecovery`、`ResetProgress`
- [26 ILocalClaimLedger](#s26) · `HasClaimed`、`TryReserveOnce`
- [26 SaveBinaryIO](#s26) · `WriteByte`、`WriteBool`、`WriteInt32`、`WriteInt64`、`WriteSingle`、`WriteString`、`TryReadByte`、`TryReadBool`、`TryReadInt32`、`TryReadInt64`、`TryReadSingle`、`TryReadString`
- [26 SaveByteBufferWriter](#s26) · `Clear`、`Advance`、`GetMemory`、`GetSpan`、`ToArray`
- [27 IServerTimeSyncSink](#s27) · `ApplyServerAnchor`
- [27 ITrustedClock](#s27) · `RefreshServerAnchorAsync`
- [27 TimerHandle](#s27) · `Equals`、`Equals`、`GetHashCode`
- [27 ITimerService](#s27) · `Schedule`、`ScheduleRepeating`、`IsActive`、`Pause`、`Resume`、`Cancel`、`CancelAll`、`Tick`
- [28 SafeAreaRect](#s28) · `Equals`、`Equals`、`GetHashCode`
- [28 Vec2](#s28) · `Equals`、`Equals`、`GetHashCode`
- [28 ColorRgba32](#s28) · `Equals`、`Equals`、`GetHashCode`
- [28 IWindowView](#s28) · `SetVisible`、`DestroyView`
- [28 IWindowPresenter](#s28) · `OpenInternalAsync`、`BeginClose`、`CloseInternal`
- [28 IUIService](#s28) · `OpenAsync`、`OpenAsync`、`Close`、`HandleBackPressed`
- [28 IRedDotService](#s28) · `SetCount`、`GetCount`、`Subscribe`
- [28 IPopupQueue](#s28) · `Enqueue`、`Pause`、`Resume`、`Clear`
- [29 BoundedRingBuffer](#s29) · `Push`、`Clear`
- [30 ManualClock](#s30) · `AdvanceMilliseconds`、`TamperWallClockMilliseconds`
- [30 TimeRange](#s30) · `Contains`、`Overlaps`、`Equals`、`Equals`、`GetHashCode`
- [30 OfflineRegenClock](#s30) · `Compute`
- [31 RngSnapshot](#s31) · `Equals`、`Equals`、`GetHashCode`
- [31 DeterministicRng](#s31) · `Capture`、`Restore`、`NextUInt64`、`NextInt`、`NextDouble01`
- [32 ErrorCode](#s32) · `Equals`、`Equals`、`GetHashCode`、`ToString`
- [33 PlayerId](#s33) · `Parse`、`TryParse`、`Equals`、`Equals`、`GetHashCode`、`ToString`
- [33 OperationId](#s33) · `Parse`、`TryParse`、`Compose`、`Equals`、`Equals`、`GetHashCode`、`ToString`
- [33 SessionEpoch](#s33) · `Next`、`Equals`、`CompareTo`、`Equals`、`GetHashCode`、`ToString`
- [33 PlatformScope](#s33) · `Equals`、`Equals`、`GetHashCode`、`ToString`
- [34 MiniJsonObject](#s34) · `ContainsKey`、`GetString`、`GetInt64`、`GetDouble`、`GetBool`、`GetObject`、`TryGetString`、`TryGetBool`、`TryGetInt64`、`TryGetObjectArray`、`GetObjects`、`GetStrings`、`GetStringMap`
- [34 MiniJsonReader](#s34) · `ParseObject`、`EscapeString`
- [35 OperationResult](#s35) · `Completed`、`PendingRecovery`、`Rejected`、`Unavailable`、`Cancelled`、`Equals`、`Equals`、`GetHashCode`、`ToString`、`Completed`、`PendingRecovery`、`Rejected`、`Unavailable`、`Cancelled`、`WithoutValue`
- [37 RewindBuffer](#s37) · `Clear`、`Record`、`TryPeekLatest`、`Seek`、`TryStepBackPreview`、`CommitPreview`、`CancelPreview`、`TryUndo`
- [38 SafeMath](#s38) · `TryAdd`、`TrySub`、`TryMul`、`SaturatingAdd`、`Clamp`
- [39 AnalyticsPipelineService](#s39) · `Dispose`、`Track`、`Track`、`FlushBufferToDisk`、`FlushBuffered`
- [40 AudioPrefsModel](#s40) · `SetPreferences`、`SetPreferences`、`SetVolatile`、`SetVolatile`、`ResetToDefault`、`Serialize`、`Deserialize`
- [40 AudioInterruptionGuard](#s40) · `SetAppPaused`、`SetAudioInterrupted`
- [40 AudioService](#s40) · `PlayMusicAsync`、`StopMusic`、`PreloadSfxAsync`、`PlaySfx`、`ReleaseSfxCache`、`TrimMemoryAsync`、`Dispose`
- [41 IConfigTableLoader](#s41) · `LoadTableAsync`
- [41 JsonConfigTableLoader](#s41) · `FromAssetService`、`FromAssetService`、`FromFile`、`LoadTableAsync`
- [41 DelegateConfigReferenceValidator](#s41) · `ValidateReferences`
- [41 ConfigService](#s41) · `Get`、`LoadAllAsync`
- [42 ExperimentSaveModel](#s42) · `Upsert`、`ResetToDefault`、`Serialize`、`Deserialize`
- [42 FiveLayerRemoteConfigService](#s42) · `SetNumericRange`、`SetStaticDefault`、`ApplyRemotePayload`、`RollbackToPreviousVersion`、`ResetForPlayerSwitch`、`RegisterExperiment`、`FreezeSessionSnapshot`、`UnfreezeSessionSnapshot`、`SetEmergencySwitch`、`IsEmergencyStopped`、`GetString`、`GetInt`、`GetFloat`、`GetBool`、`FetchAsync`、`GetVariant`、`GetExperimentDiagnostics`、`RecordExposure`、`RecordExposure`
- [43 LocalizationJsonLoader](#s43) · `LoadFromAssetAsync`、`LoadFromAssetAsync`、`LoadJsonInto`、`LoadDirectoryInto`
- [43 LocalizationService](#s43) · `SetFallbackLanguage`、`RegisterLanguageTable`、`SetLanguage`、`Get`、`Format`
- [44 DebugCommandRegistry](#s44) · `Register`、`Unregister`、`Unregister`、`TryInvoke`、`TryInvoke`
- [44 NullDebugCommandRegistry](#s44) · `Register`
- [45 GMDebugOverlay](#s45) · `Bind`
- [46 RuntimeSimulationFaultSource](#s46) · `SetSnapshot`、`ClearAll`、`AttachToLiveDiagnosticsBridge`、`Dispose`
- [46 SimulationScenarioRunner](#s46) · `Run`
- [48 DualLedgerInventoryModel](#s48) · `GetLedgerEntry`、`SetDynamicCap`、`ConfigureOfflineRegen`、`GetBalance`、`GetTotal`、`Grant`、`ClawbackPaid`、`TrySpendBundle`、`HasUniqueItem`、`AddUniqueItem`、`TryRemoveUniqueItem`、`PruneExpiredUniqueItems`、`SyncOfflineRegen`、`ResetToDefault`、`Serialize`、`Deserialize`
- [49 EconomyService](#s49) · `Dispose`、`GetBalance`、`GetTotal`、`GrantIdempotent`、`TrySpend`、`TryAtomicExchange`、`ClawbackPaid`
- [49 EconomyFulfillmentPort](#s49) · `PrepareRefund`、`PrepareGrantLocal`
- [54 NetworkSettingsAsset](#s54) · `BuildSettings`
- [55 IHttpTransport](#s55) · `SendAsync`
- [55 HttpSecurityPolicy](#s55) · `ValidateHeader`、`ResolveUrl`、`BuildSafeHeaderSnapshot`、`IsCredentialSafeTarget`
- [55 UnityHttpService](#s55) · `SetDefaultHeader`、`RemoveDefaultHeader`、`GetAsync`、`GetAsync`、`PostJsonAsync`
- [56 AdCallback](#s56) · `TrySetResult`、`Dispose`
- [57 DefaultPlatformService](#s57) · `GetSafeArea`、`InitializeAsync`、`LoginAsync`、`ShareAsync`、`TriggerGC`、`SetTargetFrameRate`
- [57 DefaultHapticsDriver](#s57) · `Trigger`
- [57 HapticsPrefsModel](#s57) · `SetPreferences`、`SetVolatile`、`ResetToDefault`、`Serialize`、`Deserialize`
- [57 HapticsService](#s57) · `Play`、`MapIntensity`
- [57 NullGameRecorderService](#s57) · `StartRecording`、`StopRecording`、`ShareRecordingAsync`
- [57 NullSidebarService](#s57) · `CheckEnteredFromSidebarAsync`、`NavigateToSidebarAsync`
- [58 ISyncStorageBridge](#s58) · `GetString`、`SetString`、`Remove`、`GetRemainingBytes`
- [58 DelegateSyncStorageBridge](#s58) · `GetString`、`SetString`、`Remove`、`GetRemainingBytes`
- [58 MiniGameSyncBucketStore](#s58) · `ReadSlotBytes`、`WriteSlotBytes`、`DeleteScope`、`GetRemainingCapacityBytes`
- [59 FadeScaleTransition](#s59) · `PlayAsync`
- [60 InputBlocker](#s60) · `Acquire`、`Release`
- [61 IViewTransition](#s61) · `ShowAsync`、`HideAsync`
- [61 FadeScaleViewTransition](#s61) · `ShowAsync`、`HideAsync`
- [62 LocalizedTextView](#s62) · `Bind`、`Refresh`
- [63 PopupQueueService](#s63) · `Enqueue`、`Pause`、`Resume`、`Clear`、`DrainNowAsync`、`Dispose`
- [64 PrimeTweenViewTransition](#s64) · `ShowAsync`、`HideAsync`
- [65 RedDotR3Extensions](#s65) · `ObserveCount`
- [66 RedDotBadgeView](#s66) · `Configure`、`Bind`、`Unbind`
- [67 RedDotService](#s67) · `SetCount`、`GetCount`、`Subscribe`
- [68 SafeAreaFitter](#s68) · `Bind`、`Apply`
- [69 UIBackButtonHandler](#s69) · `Bind`、`DispatchBack`
- [70 UIRoot](#s70) · `ApplySettings`、`GetLayerRoot`
- [72 IFullscreenCullable](#s72) · `SetFullscreenCulled`
- [72 IViewAttachablePresenter](#s72) · `TryAttachView`
- [72 WindowPresenterBase](#s72) · `AttachView`、`TryAttachView`、`SetFullscreenCulled`、`OpenInternalAsync`、`BeginClose`、`CloseInternal`、`Dispose`
- [72 UIService](#s72) · `SetInputBlockerHooks`、`BindUnityHost`、`RegisterDescriptor`、`RegisterWindowDescriptors`、`TryGetDescriptor`、`RegisterFactory`、`OpenAsync`、`OpenAsync`、`Close`、`HandleBackPressed`、`Dispose`
- [73 UISettingsAsset](#s73) · `BuildSettings`
- [74 ViewBase](#s74) · `SetVisible`、`DestroyView`
- [75 AssetReleaseOnDestroy](#s75) · `Attach`、`Bind`
- [76 LocalAssetService](#s76) · `RegisterLogicalAddress`、`RegisterGroup`、`ContainsAddress`、`LoadAsync`、`LoadAsync`、`GetActiveLeaseDiagnostics`、`PreloadGroupAsync`、`UnloadUnusedAsync`、`TrimMemoryAsync`
- [77 LocalSceneService](#s77) · `LoadSceneAsync`、`UnloadSceneAsync`、`ShutdownAsync`
- [78 StagedBootPipeline](#s78) · `RunStage0Async`、`RunStage1BackgroundAsync`、`RunStage2CommercialReadyAsync`、`RunBackgroundAndCommercialStagesAsync`、`ResumeConsentGatedStepsAsync`
- [79 CommandBuffer](#s79) · `Buffer`、`TryConsumeAndExecute`、`TryDequeueExecutable`、`PruneExpired`、`Clear`
- [80 ICommand](#s80) · `Execute`
- [80 IUndoableCommand](#s80) · `Undo`
- [80 IAsyncCommand](#s80) · `ExecuteAsync`
- [80 IAsyncUndoableCommand](#s80) · `UndoAsync`
- [80 IConditionalCommand](#s80) · `CanExecute`
- [81 CommandHistory](#s81) · `Execute`、`BeginTransaction`、`CommitTransaction`、`RollbackTransaction`、`Undo`、`Redo`、`Clear`
- [81 TransactionScope](#s81) · `Commit`、`Dispose`
- [82 CommandQueue](#s82) · `Enqueue`、`Enqueue`、`Pause`、`Resume`、`ClearPending`、`CancelCurrent`、`DrainAsync`、`Dispose`
- [83 CompositeCommand](#s83) · `Add`、`CanExecute`、`Execute`、`Undo`
- [83 AsyncCompositeCommand](#s83) · `Add`、`CanExecute`、`ExecuteAsync`、`UndoAsync`
- [84 VContainerRegistrar](#s84) · `RegisterSingleton`、`RegisterSingleton`、`RegisterSingleton`、`RegisterSingletonAsSelfAnd`、`RegisterSingletonAsSelfAnd`、`RegisterTransient`、`RegisterInstance`、`RegisterFactory`
- [85 HcgfLog](#s85) · `GetMinLevel`、`SetMinLevel`、`SetSink`、`IsEnabled`、`Verbose`、`Info`、`Warning`、`Error`、`Exception`
- [86 MainThreadGuard](#s86) · `Initialize`、`ResetForTest`、`AssertMainThread`
- [87 OperationTracer](#s87) · `Record`、`SanitizeDetail`、`GetEntries`、`GetRecent`
- [88 StructEventBus](#s88) · `Subscribe`、`Publish`
- [89 ApplicationLifecycleBridge](#s89) · `Bind`、`TriggerPause`、`TriggerQuit`
- [90 CapabilityReadinessService](#s90) · `SeedFromBootstrap`、`RegisterKnownInstalled`、`SetModuleState`、`MarkAllRegisteredReady`、`SetProductPolicyPredicate`、`MarkAllReadyEnabled`、`BindCapability`、`BindCapability`、`GetModuleState`、`IsModuleOperational`、`QueryCapability`、`QueryCapability`、`GetRegisteredModuleIds`、`GetDeactivatedModuleIds`
- [91 ManagedLifetimeScope](#s91) · `Track`、`Reset`、`Dispose`
- [91 LifecycleScopeRegistry](#s91) · `BeginNewRun`、`EndGameSession`、`BeginSceneTransition`、`Dispose`
- [91 WindowScope](#s91) · `Track`、`CloseAndReset`、`Dispose`
- [92 MemoryPressureService](#s92) · `TrimMemoryAsync`、`Dispose`
- [93 MultiProviderFanout](#s93) · `InvokeEach`、`InvokeEachAsync`
- [94 PlayerSessionService](#s94) · `SignIn`、`SignOut`、`IsCurrent`、`Dispose`
- [95 SerialAsyncQueue](#s95) · `Enqueue`、`WaitIdleAsync`、`Cancel`、`Dispose`
- [96 ShutdownCoordinator](#s96) · `Register`、`ShutdownAsync`
- [97 BoundedObjectPool](#s97) · `Rent`、`Return`、`Discard`、`TrimIdle`、`PrewarmOne`、`TrimMemoryAsync`
- [98 IPoolable](#s98) · `OnRent`、`OnReturn`
- [98 GameObjectPool](#s98) · `PrewarmAsync`、`Rent`、`Return`、`TrimInactive`、`TrimMemoryAsync`、`Dispose`
- [99 PrefabPoolRegistry](#s99) · `GetOrCreatePool`、`Rent`、`Return`、`PrewarmAsync`、`TrimAllInactive`、`TrimMemoryAsync`、`Dispose`
- [100 ConsentPrefsModel](#s100) · `SetState`、`ResetToDefault`、`Serialize`、`Deserialize`
- [100 LocalConsentService](#s100) · `ApplyDecision`、`EnsureConsentAsync`
- [102 BucketFrameCodec](#s102) · `Encode`、`TryDecode`
- [103 InMemoryBucketStore](#s103) · `ReadSlotBytes`、`WriteSlotBytes`、`CorruptSlotByte`、`DeleteScope`、`GetRemainingCapacityBytes`
- [103 FileBucketStore](#s103) · `ReadSlotBytes`、`WriteSlotBytes`、`DeleteScope`、`GetRemainingCapacityBytes`
- [104 Crc32](#s104) · `Compute`
- [105 LocalClaimLedgerModel](#s105) · `CreateWithCapacity`、`HasClaimed`、`TryReserveOnce`、`ResetToDefault`、`Serialize`、`Deserialize`
- [106 ShardedSaveService](#s106) · `LoadForCurrentSession`、`ResolveBucketScope`、`GetSequence`、`BeginBatch`、`Commit`、`RetryPendingRecovery`、`RollbackPendingRecovery`、`ResetProgress`
- [107 AppRuntimeSettings](#s107) · `ClampTargetFrameRate`
- [108 AppRuntimeSettingsAsset](#s108) · `BuildSettings`
- [109 HcgfModuleSettingsAsset](#s109) · `BuildSettings`
- [110 HcgfRuntimeProfileAsset](#s110) · `Configure`、`BuildRegistry`
- [111 RuntimeSettingsRegistry](#s111) · `RegisterBase`、`RegisterBase`、`RegisterOverride`、`RegisterOverride`、`TryGet`、`GetOrDefault`、`TryGetObject`、`MatchesPlatform`
- [111 RuntimeModuleInstallContext](#s111) · `ForCurrentPlayer`、`GetSettingsOrDefault`
- [112 IState](#s112) · `OnEnter`、`OnTick`、`OnExit`
- [112 StateMachine](#s112) · `Register`、`TryTransition`、`Tick`
- [113 TimerService](#s113) · `Schedule`、`ScheduleRepeating`、`IsActive`、`Pause`、`Resume`、`Cancel`、`CancelAll`、`Tick`
- [114 TrustedClockService](#s114) · `ApplyServerAnchor`、`RefreshServerAnchorAsync`
- [115 BootSceneBuilderMenu](#s115) · `CreateOrOpenBootScene`、`BuildBootSceneBatchmode`、`RegenerateProjectLock`
- [116 CreateGameWizardWindow](#s116) · `Open`、`ExportConfigsMenu`
- [117 HcgfBuildPreprocessor](#s117) · `OnPreprocessBuild`、`ValidateProjectForBuild`、`ValidateBuild`
- [118 HCGFStudioHubWindow](#s118) · `Open`
- [119 IosPackageBuildProcessor](#s119) · `OnPostprocessBuild`、`LoadIosProfileConfig`、`ApplyInfoPlistPatch`
- [120 ManageModulesWindow](#s120) · `Open`
- [122 ConfigPipelineEngine](#s122) · `DetectConfigSource`、`Export`
- [123 ProjectDoctorEngine](#s123) · `RunAll`、`ApplySafeAutoFixes`
- [124 OwnershipAuditIssue](#s124) · `ToString`
- [124 FileOwnershipClassifier](#s124) · `Classify`、`ComputeSha256Hex`、`AuditGeneratedFiles`、`Normalize`
- [125 ModuleCatalogDiscovery](#s125) · `Discover`
- [126 ModuleMutationPlan](#s126) · `ComputeCanonicalSummary`、`FinalizePreviewToken`
- [126 ModulePlanEngine](#s126) · `PlanInstall`、`PlanSwitchProvider`、`PlanDeactivate`、`PlanRemove`、`PlanUpgradeModule`
- [127 TransactionalPlanExecutor](#s127) · `Apply`、`RecoverLatest`、`ConfigureMiniGameDevelopmentPlayer`
- [128 TargetPlatformSyncEngine](#s128) · `LoadAllProfiles`、`ValidateProfiles`、`SyncToTargetPlatform`
- [129 ProjectLockManager](#s129) · `ReadProfile`、`ReadPlatforms`、`GenerateAndWriteAll`、`VerifyLockIntegrity`
- [130 GameScaffoldingEngine](#s130) · `ResolvePresetModules`、`PreviewCreateGame`、`PreviewCreateGame`、`ApplyCreateGame`、`ListAvailableFeatureTemplates`、`ImportFeatureTemplates`、`CreateFeature`
- [131 SourceMetadataScanner](#s131) · `ScanModules`、`ScanModulesInDirectory`、`ScanProviders`、`ScanProvidersInDirectory`
- [132 ToolingJson](#s132) · `Parse`、`ParseObject`、`ParseArray`、`GetString`、`GetInt`、`GetBool`、`GetStringArray`、`GetObjectArray`、`Escape`
- [133 FrameworkUpgradeEngine](#s133) · `PlanUpgrade`、`ExecuteUpgrade`
- [135 AdServiceFacade](#s135) · `CheckReadiness`
- [136 BannerAdService](#s136) · `TryShow`、`Hide`、`Dispose`
- [137 InterstitialAdService](#s137) · `CheckReadiness`、`Evaluate`、`TryShowAsync`
- [138 RewardedAdOpportunityStrategy](#s138) · `ExecuteAsync`
- [139 RewardedAdService](#s139) · `CheckReadiness`、`ShowQuotedAsync`、`RecoverPendingQuotes`
- [140 FrozenRewardQuote](#s140) · `FromRequest`、`ToRewardSpec`
- [140 FrozenQuoteLedgerModel](#s140) · `Find`、`Freeze`、`UpdateState`、`ResetToDefault`、`Serialize`、`Deserialize`
- [141 AdFrequencyTracker](#s141) · `GetDailyInterstitialCount`、`IsInterstitialCooldownSatisfied`、`IsPostRewardedCooldownSatisfied`、`RecordInterstitialShown`、`RecordRewardedInBatch`、`RecordRewardedShown`
- [142 AdPolicyPipeline](#s142) · `AddRule`、`Evaluate`、`Dispose`、`CreateDefaultInterstitialRules`
- [142 EmergencyKillSwitchRule](#s142) · `Evaluate`
- [142 NetworkOnlineRule](#s142) · `Evaluate`
- [142 PrivacyConsentRule](#s142) · `Evaluate`
- [142 NoAdsEntitlementRule](#s142) · `Evaluate`
- [142 TutorialCompletedRule](#s142) · `Evaluate`
- [142 MinPlayerLevelRule](#s142) · `Evaluate`
- [142 ReentrancyRule](#s142) · `Evaluate`
- [142 InterstitialCooldownRule](#s142) · `Evaluate`
- [142 PostRewardedCooldownRule](#s142) · `Evaluate`
- [142 SessionCapRule](#s142) · `Evaluate`
- [142 DailyCapRule](#s142) · `Evaluate`
- [142 ProviderReadinessRule](#s142) · `Evaluate`
- [143 AdPolicySettings](#s143) · `ResolvePolicyVersion`、`ResolveInterstitialCooldownSec`、`ResolvePostRewardedCooldownSec`、`ResolveMaxPerSession`、`ResolveMaxPerDay`、`ResolveMinLevel`
- [144 AdPolicyStateModel](#s144) · `EnsureDayBucket`、`RecordInterstitial`、`RecordRewarded`、`ResetToDefault`、`Serialize`、`Deserialize`
- [145 AdPresentationCoordinator](#s145) · `CheckBaseReadiness`、`DispatchInterstitialAsync`、`DispatchRewardedAsync`、`Dispose`
- [146 EntitlementLedgerModel](#s146) · `HasEntitlement`、`Grant`、`Revoke`、`ResetToDefault`、`Serialize`、`Deserialize`
- [147 EntitlementService](#s147) · `HasEntitlement`、`Grant`、`RevokeInBatch`、`DispatchRevocationSideEffectsAsync`、`RevokeAsync`
- [148 MonetizationTransactionGuard](#s148) · `CaptureOwner`、`IsOwnerStillCurrent`
- [149 HttpRemoteRewardFulfillmentPort](#s149) · `FulfillAuthoritativeAsync`
- [150 MonetizationFulfillmentService](#s150) · `ReversePaidOrder`、`StageLocalRewards`、`ReconcileAllPending`、`FulfillAuthoritativeIfNeededAsync`、`FulfillRewardAsync`
- [151 PendingFulfillmentLedgerModel](#s151) · `Stage`、`MarkApplied`、`ResetToDefault`、`Serialize`、`Deserialize`
- [153 RevenueAttributionBridge](#s153) · `ReportAdRevenue`、`ReportPurchaseRevenue`
- [155 OpportunityContextBuilder](#s155) · `Build`
- [156 OpportunityEvaluator](#s156) · `AddRule`、`EvaluateOptions`
- [156 FreeOptionStrategy](#s156) · `ExecuteAsync`
- [156 CurrencyExchangeOptionStrategy](#s156) · `ExecuteAsync`
- [156 MonetizationOpportunityOrchestrator](#s156) · `RegisterStrategy`、`Evaluate`、`Evaluate`、`ExecuteAsync`
- [157 ProductCatalog](#s157) · `AddSource`、`Register`、`ReplaceAll`、`ApplyStoreMetadata`、`TryGetProduct`、`ResolveStoreSku`、`TryGetStoreMetadata`、`GetDisplayInfo`、`SyncFromSourcesAsync`、`RefreshStoreMetadataAsync`
- [158 ProductCatalogBootStep](#s158) · `ExecuteAsync`
- [159 BffProductCatalogSource](#s159) · `LoadProductsAsync`
- [159 BffRevocationSyncService](#s159) · `SyncServerRevocationsAsync`
- [159 BffRevocationSyncBootStep](#s159) · `ExecuteAsync`
- [160 HttpPurchaseVerificationGateway](#s160) · `PrecreateOrderAsync`、`PrecreateOrderAsync`、`VerifyReceiptAsync`、`PollOrderStatusAsync`、`PollOrderStatusAsync`
- [161 PendingPurchaseOrder](#s161) · `ToSnapshot`
- [161 PendingOrderLedgerModel](#s161) · `Find`、`TryGetOrder`、`GetPendingOrders`、`Upsert`、`IsTerminal`、`ResetToDefault`、`Serialize`、`Deserialize`
- [162 PurchaseOrderProcessor](#s162) · `ProcessAsync`、`PersistOrder`
- [164 IapOpportunityStrategy](#s164) · `ExecuteAsync`
- [165 PurchaseService](#s165) · `CheckReadiness`、`PurchaseAsync`、`RecoverPendingAsync`、`ProcessRefundAsync`
- [166 DevSimAdMediationProvider](#s166) · `CheckReadiness`、`ShowBanner`、`HideBanner`、`ShowInterstitialAsync`、`ShowRewardedAsync`
- [167 DevSimPurchaseChannel](#s167) · `CheckReadiness`、`FetchProductsAsync`、`ExecuteStoreCheckoutAsync`、`AcknowledgeOrConsumeAsync`
- [167 DevSimPurchaseVerificationGateway](#s167) · `PrecreateOrderAsync`、`VerifyReceiptAsync`、`PollOrderStatusAsync`
- [169 BffSessionClient](#s169) · `AuthenticateScopeAsync`、`EnsureScopeTokenAsync`、`FetchServerTimeUtcMsAsync`、`GetAuthenticatedAsync`、`PostAuthenticatedAsync`
- [170 CloudSaveSyncService](#s170) · `GetKnownVersion`、`PullAsync`、`PullBucketAsync`、`PushWithCasAsync`、`PushBucketWithCasAsync`
- [171 GuestAccountMigrationService](#s171) · `MigrateGuestAccountAsync`
- [172 HttpCloudSaveTransport](#s172) · `GetLatestAsync`、`GetLatestBucketAsync`、`PutCasAsync`、`PutBucketCasAsync`、`MigrateGuestAsync`
- [174 DevSimCloudSaveTransport](#s174) · `GetLatestAsync`、`GetLatestBucketAsync`、`PutCasAsync`、`PutBucketCasAsync`、`MigrateGuestAsync`
- [178 HcgfArchitectureAnalyzer](#s178) · `Initialize`
- [179 HcgfAssemblyManifestGenerator](#s179) · `Initialize`
- [180 HcgfBootstrapGenerator](#s180) · `Initialize`
- [181 OfficialBattlePassModel](#s181) · `Update`、`ResetToDefault`、`Serialize`、`Deserialize`
- [181 OfficialBattlePassService](#s181) · `IsTierClaimed`、`RotateSeason`、`AddPoints`、`UnlockPremium`、`SyncPremiumWithEntitlement`、`ClaimTier`
- [181 BattlePassFeatureRegistration](#s181) · `Register`
- [182 CheckInSaveModel](#s182) · `IsDayClaimed`、`RecordClaim`、`RecordMakeUp`、`ResetToDefault`、`Serialize`、`Deserialize`
- [182 CheckInService](#s182) · `IsDayClaimed`、`CanClaimToday`、`ClaimToday`、`ClaimMakeUpDay`
- [182 CheckInFeatureRegistration](#s182) · `Register`
- [183 LimitedEventSaveModel](#s183) · `GetScore`、`HasClaimedMilestone`、`AddScore`、`MarkMilestoneClaimed`、`ResetToDefault`、`Serialize`、`Deserialize`
- [183 LimitedEventService](#s183) · `GetScore`、`HasClaimedMilestone`、`EvaluatePhase`、`RecordScore`、`ClaimMilestone`
- [183 LimitedEventFeatureRegistration](#s183) · `Register`
- [184 OfferSaveModel](#s184) · `GetCount`、`Increment`、`ResetToDefault`、`Serialize`、`Deserialize`
- [184 OfferService](#s184) · `GetPurchaseCount`、`IsOfferAvailable`、`RedeemOffer`
- [184 OfferFeatureRegistration](#s184) · `Register`
- [185 QuestSaveModel](#s185) · `GetOrDefault`、`SetEntry`、`ResetToDefault`、`Serialize`、`Deserialize`
- [185 QuestService](#s185) · `GetProgress`、`IsClaimed`、`AddProgress`、`Claim`
- [185 QuestFeatureRegistration](#s185) · `Register`
