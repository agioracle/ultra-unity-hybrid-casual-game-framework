# Samples PlayMode 用例索引

[操作指南](../README.md#samples-示例大厅) · [独立 Pulse](Pulse/README.md) · [验收记录](../Validation.md)

从仓库根运行 `./Tools/Scripts/run_unity_tests.sh sample`。脚本创建隔离工程和本地 Go 服务，需要真实服务器夹具和多次进程重启的测试请走脚本。只查普通场景用例时，在 Unity Test Runner 的 PlayMode 页搜索方法名。

## 订阅和实验生命周期回归

2026-12-29，新增构造失败用例。覆盖参数检查、四个订阅位置以及首次快照异常。缓存菜单、订单和性能用例分别补查关闭后的迟到事件、交互会话开关及工厂创建数。隔离 PlayMode 的 66 个通过结果按方法名与下表和源码声明逐项匹配，未跳过。见[性能记录](../Performance.md)。

## 目录调整后核对

2026-12-29，eff2390 隔离 PlayMode 65/65。与上轮 XML 对照，64 个原有用例全名、结果和相对顺序未变。新增关卡依赖与开局边界测试。当时逐行校验了 65 个方法名和源码链接，均能定位到对应声明。

## 拆分前后核对

2026-12-29，Unity 2022.3.62f3。按两次 TestResults-SampleFlagship-PlayMode.xml 的 test-case 全名和结果逐项比对。bb5bb15 为 63/63，da00e03 为 64/64。原有 63 项全部保留且 XML 中的相对顺序一致。下表按职责重排，容量保护和关卡启动检查分别标明引入轮次。运行时不依赖用例顺序。

[共享夹具](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.cs)保留 SetUp、TearDown、隔离存档、服务注入和点击命中检查。十个主题文件通过 partial 共用同一类型，当前 62 个方法都使用 `Game.Tests.PlayMode.OrbitMergePlayModeTests.方法名`。另有五项 IntegrationCoverageTests 和一项 Generated.GeneratedModuleChecksTests，均位于 Game.Tests.PlayMode 命名空间。

同一脚本在两版均完成 GrantStart、GrantResume、GrantDone。筛选器仍定位 LocalGoBff_GrantIntent_SurvivesPlayerRestart。最终数据库记录为一次发奖、七颗宝石、两个会话。这三轮不重复计入用例数。

## 大厅、适配与弹窗（5）

- [Hud_ReservesMenuClearance_WhenSafeAreaChanges](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs#L20)
- [PopupProbe_Back_Close_DelayedCompletion_AndReuse](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs#L174)
- [PopupTour_Priority_Mask_Back_Skip_AndReopen](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs#L224)
- [SamplesMenu_CachedPopup_AllRoutes_AndPausedRound](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs#L67)
- [SamplesMenu_ReportsOverflowBeforeBuildingTheView](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs#L271) **容量保护新增**

## 玩法与关卡（14）

- [Beacon_RealFrameTimeout_Pause_Restart_Win_AndExit](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L533)
- [Duel_BlocksLine_ThenWinsAcrossDiagonal](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L58)
- [Duel_WinOnce_Restart_AndReturn_ThroughHud](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L19)
- [Forge_Rollback_Stop_Defeat_ThreeWins_AndExit](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L427)
- [Meteor_AllSectors_RequireTwelveHitsAndLockAtCompletion](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L76)
- [Meteor_EachConfiguredIntervalIsPlayable](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L92)
- [Prism_AllMirrorLayouts_HaveOneSolutionPerStage](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L268)
- [Prism_Mirrors_BurstThrottle_And_Three_Stages](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L225)
- [Pulse_Chain_Loss_Retry_And_Three_Stages](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L297)
- [Pulse_Exhaustive_Budget_And_Ring_History](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L360)
- [RailYard_QueuedShipments_AndOwnerSwitch](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L389)
- [StageGames_RejectMissingFeedbackAndIgnoreInputBeforeStart](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L595) **目录与代码规范复验新增**
- [Stages_Switch_Clears_Action_And_Resets_The_Previous_Game](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L329)
- [Summit_Routes_Exclusion_Fog_Budget_AndRetry](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L114)

## 远征（3）

- [Expedition_RefreshesWhileOpen_StopsWhenCached](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs#L73)
- [Expedition_Reload_Rollback_AndOfflineStamina](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs#L23)
- [Expedition_Suspend_Settle_Upgrade_AndDailyChest](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs#L116)

## 资源、对象池与场景（8）

- [Assets_ConcurrentPrefabLoad_CancelFirst_KeepSecond_AndEvict](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L74)
- [Pool_CallbackFailure_DiscardsFaultyObjects_AndRecovers](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L38)
- [Pool_DisposeDuringPrewarm_DoesNotRepopulateIdle](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L143)
- [Pool_ParentlessRent_EscapesInactiveRoot_AndDoesNotReusePreviousParent](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L115)
- [Trail_Buttons_Restart_Win_Unload_Reenter_AndExit](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L226)
- [Trail_PathCancellation_Retry_Duplicate_Unload](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L516)
- [Trail_RestartCannotRaceDelayedTrim](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L184)
- [Trail_Slide_Single_RoundTrip](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs#L448)

## 存档与账号（6）

- [CloudBoard_RejectsLegacyTruncatedTamperedAndOversizedPayloads](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs#L291)
- [MergeAndExpedition_RecoverOriginalFrameBeforeAnotherAction](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs#L103)
- [SaveLab_ClaimRecovery_AfterDiskWriteAndLostAcknowledgement](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs#L39)
- [SaveLab_Migration_Crc_Rollback_Retry_Reset_AndOwnerIsolation](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs#L243)
- [SaveLab_MoveGuest_KeepExisting_RejectCorruption_AndReplay](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs#L157)
- [SessionLab_DelayedResults_Scopes_AndOwnerFences](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs#L202)

## 网络与本地服务（8）

- [BffDevelopmentOrigin_RestrictsLoopback_AndRejectsMalformedFlags](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L23)
- [LocalGoBff_ArchiveRace_Conflict_Union_And_Replay](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L34)
- [LocalGoBff_ConfigLab_Failure_Retry_Freeze_And_Play](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L113)
- [LocalGoBff_MigrationPreservesConflictingOrders](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L161)
- [LocalGoBff_RetiredGuest_CannotResumeCommerce](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L197)
- [LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L288)
- [LocalGoBff_SessionStorageOutage_RetainsTokenAndSave](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L237)
- [Network_StalledLoopback_Timeout_And_Cancel_While_Paused](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs#L71)

## 订单、广告与经济（5）

- [AdLab_Consent_Banner_FrozenRetry_AndReplay](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs#L253)
- [LocalGoBff_GrantIntent_SurvivesPlayerRestart](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs#L16)
- [LocalGoBff_OrderLab_ReceiptBinding_AndLostAck](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs#L58)
- [Vault_Rollback_Recall_DualSpend_AndExpiry](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs#L359)
- [Vault_SwitchPlayers_RestoresLedgerKeysAndRegenAnchor](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs#L307)

## 设备、调试、事件、配置、窗口构造与隐私（10）

- [ConfigLab_RealInputs_Freeze_Stop_Rollback_AndStickyExposure](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L348)
- [DebugLab_CommandOwnership_AnchoredTime_AndIsolation](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L140)
- [DebugLab_LocalGoTime_AnchorsGameWithoutMutatingLab](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L25)
- [Device_UnsupportedRecording_AndNumberRush](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L318)
- [EditorDefaults_DeviceFallbacks_AndSimulatedCloudCas](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L245)
- [EventLab_Privacy_Retry_Reload_AndBatch](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L71)
- [HudConstruction_ReleasesSubscriptionsAfterEveryFailure](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L485)
- [LabCleanupFailure_StillReleasesHudSubscriptions](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L556)
- [LabFactoryFailure_RestoresMergeAndAllowsNavigation](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L516)
- [Privacy_LateNativeReply_CannotOverrideDenialOrCancellation](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs#L419)

## 分配与性能（2）

- [Performance_HudIdleAndInbox](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Performance.cs#L85)
- [Performance_ModuleRegistration](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Performance.cs#L37)

## 主场景全流程（1）

- [StandaloneFlagshipScene_EndToEnd_RealButtons_RoslynBootstrap_And_DiskPersistence](../Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.EndToEnd.cs#L29)

## 契约集成（5）

- [AssetLanguage_SwitchRefreshAndRelease](../Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L101)
- [AssetTable_ReloadPreservesPublishedRows](../Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L50)
- [Bindings_Language_Badge_SafeArea_And_Debug](../Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L189)
- [Composition_Transition_Cancellation_Culling_Attachment](../Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L270)
- [Profile_ReloadExternalAssets_OverrideAndFallback](../Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L144)

## 生成模块（1）

- [ActiveModules_Match_GeneratedRoslynBootstrap](../Assets/Game/Tests/PlayMode/Generated/ModuleChecks.g.cs#L14)
