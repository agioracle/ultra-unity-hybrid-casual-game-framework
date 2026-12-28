# PR #1 独立审查整改与复审

2026-12-28 · 原 PR 头 `8bb6e2e` · 本地候选源码 `fea0853` · [验收报告](Acceptance.md) · [回归摘要](ValidationEvidence/DevelopmentIntegration/PR1Regression.txt)

## 最终建议

本地开发集成检查通过。10 个 P1 和 18 个 P2 的原复现条件均有处置和回归证据，复审发现的组合问题已补修。建议将此候选提交到 PR 后再核对同一提交的 Ubuntu CI 及与 main 的冲突状态，满足后可合并。当前远端版本不包含这些修复。

| 本地检查 | 结果 |
|---|---|
| .NET / Go / Node | 254 项、41 个顶层竞态测试、50 项均通过 |
| 主工程 Unity | EditMode 14/14，PlayMode 2/2 |
| 独立 Samples | PlayMode 61/61，含本地 Go BFF。另跑三个独立进程，最终 1 次发奖、7 宝石、2 个会话 |
| 包、契约和工具 | 8 包、程序集、GUID 和更新后的 API 基线通过。两个工程验锁通过，主工程发布诊断通过，Samples 发布诊断按预期拒绝模拟广告及内购 |

## 决策范围

按原报告的编号追踪 10 个 P1 和 18 个 P2。表中每项给出修复边界及永久回归入口。复审由三名未参与修复的审查者按订单与迁移、隐私与运行时、样本与工具分组只读核对，主会话在干净副本执行测试。复审从 `26c8396` 开始，追加核对 `3efe381` 和 `fea0853` 的受影响路径。没有对历史 137 项逐条重新验收。历史能力清单、RTM 需求和本表问题数采用各自的统计单位。

测试入口缩写见 [授权与埋点][privacy]、[订单][order]、[商业联调][commerce]、[Go 存储][go]、[引擎][engine]、[运行时][runtime]、[平台][platform]、[工具][tool]、[工程工作流][workflow] 和 [Samples PlayMode][unity]。联调用本机 Go、SQLite 及开发身份，商店为替身。实际 SDK、支付和真机另行验收。

## P1

| 编号 | 修改和断言 | 用例与提交 |
|---|---|---|
| P01 | 决策版本隔离嵌套撤权。失败、超限、结果不明和成功均不能被外层授权覆盖 | [Consent_NestedWithdrawal][privacy] · c283fe8 |
| P02 | 分别调用授权监听器并记录异常，首、中、末监听器抛错都不影响其余清理 | [Consent_ObserverFailure][privacy] · c283fe8 |
| P02b | 切换广告位前关闭旧横幅，覆盖缺配、成功、撤权、免广告和销毁 | [Banner_RetireOldPlacement][privacy] · c283fe8 |
| P03 | 权益回调返回后核对原会话，B 无奖励、领取键或订单，A 恢复一次 | [Checkout_EntitlementSwitch][order] · 4512653 |
| P04 | 订单只由服务端结算权威部分，客户端仅处理 Local。双协议重放和重启后 7 单位维持 7，退款为 0 | [TestOrderOwnsAuthoritativeGrant][go]、[真实 HTTP 混合商品][commerce] · 4512653 |
| P05 | 退款按当前有效权益过滤。请求期间发生交易则拒用旧快照，重新获取，旧单只扣一次 | [RefundSync_FirstAfterRepurchase][commerce]、[Checkout_StaleRefund][order] · 4512653、a831dfd |
| P06 | 迁移前拦截未决商业帧。只取消可证明未派发的收据意图，推送桥失败后等待权威状态。成交、取消后可迁移，后续退款仍处理 | [Checkout_ReservationAndMigration、Checkout_AbandonedIntent、Checkout_LatePush][order] · daf3297、a831dfd。模拟拒付见 [Checkout_RejectedSimulationCannotSettle][order] · fea0853 |
| P07 | 结算待确认时保留原帧并停止下一次操作。覆盖落盘丢回执、未落盘、重试、下一局及重启后金额 | [MergeAndExpedition_RecoverOriginalFrameBeforeAnotherAction][unity] · 5111f0c |
| P08 | 按目标、条件与实际程序集判断商业提供者。仅切平台、缺桥或跨端不能通过。CLI 对无法证明的条件拒绝放行 | [Doctor_RejectsUnverifiedPlayerBridges][workflow] · 5bae7b5。正向编译图为替身，实际 SDK 另验 |
| P09 | 脚手架预检全部本地包，缺包时目录内容不变，修正后原地成功，已有工程受保护 | [CreateGame_CliAndStudio_PreflightAndConfigLock][workflow] · 3da5bc5。CLI 子进程及 Studio 共用引擎，未点按面板 |

## P2

| 编号 | 修改和断言 | 用例与提交 |
|---|---|---|
| M01 | 窗口刷新重入关闭后隐藏视图、回收作用域，再次打开成功 | [UI_CancelDuringScopeReset][engine] · af6b073 |
| M02 | 后设紧急停止使在途配置失效，后续有效响应可恢复 | [Config_EmergencyStopInvalidatesFetch][engine] · af6b073 |
| M03 | 诊断注册归容器，销毁 A 保留 B，销毁 B 清空委托 | [Debug_LiveBridgeBelongsToLastResolvedContainer](../../Packages/com.hcgf.framework/Tests/Editor/UnityEngineEditModeTests.cs) · af6b073 |
| M04 | 授权期随设备偏好保存。管线尚未创建或已缓存队列时，撤权再授权均隔离旧事件 | [Analytics_LateResolveAfterWithdrawal、Analytics_NestedRegrantInvalidatesQueue][privacy] · 26c8396、abe07b9、e73b03f |
| M05 | 恢复和分发全程防重入，过滤器中断后重试不重复、不漏发 | [Analytics_NoRecursiveRestore][privacy] · 26c8396 |
| M06 | 通知中释放会话后停止发送失效快照 | [Session_DisposalStopsNotification][runtime] · af6b073 |
| M07 | 预订请求键先落盘，丢响应、重启和派发前写失败都沿用原键，后台不打开支付 UI | [Checkout_ReservationAndMigration][order] · daf3297 |
| M08 | 钱包上限对应的 409 保留收据。服务端回滚后腾出容量，原单重试仅结算一次 | [Checkout_WalletOverflow][order]、[TestReceiptOverflowRetry][go] · 4512653、a831dfd |
| M09 | [OpenAPI](../../Server/hcgf-bff/api/openapi.yaml) 声明 orderStatus，未付款取消和已付款退款分别处理 | [双协议状态][go]、[撤销同步][commerce] · 4512653 |
| M10 | 抖音槽位按账号共享预算，核对覆盖、删除、拒写、静默丢写与预留回读异常后的重启重试 | [DouyinSharedBudget][platform] · 6502e59、3efe381。委托存储，单写入者，覆盖时保守预检，未计 SDK 缓存 |
| M11 | 卸载后异步清理未结束时阻止 Restart，完成后能重进，租约归零 | [Trail_RestartCannotRaceDelayedTrim][unity] · 5111f0c。可控异步替身 |
| M12 | 连续 100 次逐次编码、解码，允许末尾合法补子。第 11 次立即模拟云同步，撤销重玩不重复发奖 | [CloudBoard_RejectsLegacyTruncatedTamperedAndOversizedPayloads、EditorDefaults_DeviceFallbacks_AndSimulatedCloudCas][unity] · 5111f0c |
| M13 | 锁记录带条件的提供者选择，核对 Editor、原生和小游戏 | [SwitchProvider_ScopesMiniGameBridgesToPlayer][tool] · 5bae7b5 |
| M14 | 持久化外部模块来源，移除临时扫描根后再次检查模块、依赖和 schema | [GenericModuleEngine_ScenarioD_Install_Deactivate_Remove_And_Recover][tool] · 538bc43 |
| M15 | 生成与比较三端证据时拒绝既有 meta 变更和删除，允许 SDK 新增 | [orbit-baseline.test.cjs](../../Tools/Verification/orbit-baseline.test.cjs) · 1b39b31 |
| M16 | 预取消、恢复中取消和初次独立超时不提前就绪，依赖按序重试一次。跨阶段 ID 去空格后不得重复 | [Boot_ResumeCancellationRetainsDependencies、Boot_StepTimeoutBlocksDependent][runtime] · af6b073、abe07b9、fea0853 |
| M17 | [导表配方](../../Docs/recipes/add-config-table.md) 先审差异再生成锁并复核，配置通过不能替代验锁 | [CreateGame_CliAndStudio_PreflightAndConfigLock][workflow] · 3da5bc5 |
| M18 | 身份模式是开发宿主登录扩展点。验证游客、A/B 作用域和清空后正常登录。Studio 不自动切换现有会话 | [HostIdentityPolicy][platform] · 6502e59。[REQ-18.1](../../Docs/RTM_IDEAL_FRAMEWORK.md) 保留 In Progress，未宣称完整剧本编辑器 |

## 复验和边界

- 从干净副本执行 `HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh`，再执行 `./Tools/Scripts/run_unity_tests.sh all`。Node 命令与结果见回归摘要。CI 的 Release Doctor 要求主工程通过，旗舰示例仅因两个开发商业提供者被拒绝。
- 首次干净回归识别出 CLI 测试启动依赖和目录别名问题。c6d7f7b 改从对应构建配置启动 CLI，e6500e9 统一 MSBuild 与 NuGet 使用的路径。相同源码从 /tmp 和 /private/tmp 的对照验证重现了差异。
- 首次 Host PlayMode 从已有设备数据读取 v1 授权时启动失败。3efe381 仅把缺少授权期的记录重置为 Unknown，不沿用旧授权。未清空用户数据。[StarterPlayTests](../../Assets/Game/Tests/PlayMode/StarterPlayTests.cs) 检查实际注册及重置输出。
- e1ebe2e 更新尚未发布的 API 基线。自定义验单网关实现 PrecreateOrderAsync 时须接收稳定请求键。订单记录移入 Contracts，在线与商业化包保持分离。自定义授权持久化需提供 GrantEpoch。未保留旧 API 适配层。
- [生产发布待办](ReleaseGates.md) 与微信首触、真机测试、渠道域名及真实支付另行处理。未重新导出微信或抖音包，Node 脚本和平台委托测试均不能代替端上复验。P3 延期。远端 PR 仍为原提交，原 CI 不能代表本地候选。

[privacy]: ../../Tools/DotNet/Tests/HCGF.Monetization.Tests/ConsentLifecycleTests.cs
[order]: ../../Tools/DotNet/Tests/HCGF.Monetization.Tests/OrderRegressionTests.cs
[commerce]: ../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs
[go]: ../../Server/hcgf-bff/internal/store/order_settlement_test.go
[engine]: ../../Tools/DotNet/Tests/HCGF.Engine.Tests/InterleavingTests.cs
[runtime]: ../../Tools/DotNet/Tests/HCGF.Runtime.Tests/InterleavingTests.cs
[platform]: ../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/StorageAndSimulationTests.cs
[tool]: ../../Tools/DotNet/Tests/HCGF.Tooling.Tests/Program.cs
[workflow]: ../../Tools/DotNet/Tests/HCGF.Tooling.Tests/ProjectWorkflowTests.cs
[unity]: Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs
