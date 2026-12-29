# 独立样本运行验收表

[开发集成逐项清单](DevelopmentCoverage.md) · [验收报告](Acceptance.md) · [生产发布待办](ReleaseGates.md)

[验收状态与退出条件](#验收状态与退出条件) · [源码能力追踪](#源码能力追踪) · [公开接口](SourceIndex.md) · [操作入口](#玩家可直接操作的入口) · [当前模块与提供者](#模块与提供者源码索引) · [历史平台记录](#模块与提供者历史记录) · [缺口](#框架能力缺口) · [渠道与真机复验](#渠道与真机复验)

路径相对 `Assets/Game`，框架路径相对仓库根目录。E 表示 Unity Editor 隔离 PlayMode，W 和 T 表示微信、抖音开发者工具，G 表示本地 Go BFF。标记「模拟」的结果只覆盖客户端流程。未记录通过的平台均待验证。旧构建的实测只作为排查证据，切换 SDK 提供者后须重新验收。

## 订阅清理与按需加载复验 81f3c2f

2026-12-29，[接入指南](SampleGuide.md#三种不同的清理时机) · [用例索引](Verification/PlayMode.md#订阅和实验生命周期回归) · [性能与双端记录](Performance.md#p2-回归-81f3c2f) · [读数摘要](ValidationEvidence/DevelopmentIntegration/SamplesP2.txt)

| 用例 | 本轮验证结果 |
| --- | --- |
| HudConstruction_ReleasesSubscriptionsAfterEveryFailure | E 通过。参数不合法时不订阅，四个订阅位置和首次快照分别抛错后均无残留订阅，原异常继续传递 |
| SamplesMenu_CachedPopup_AllRoutes_AndPausedRound | E 通过。返回或关闭后调用缓存页签，重开时分类保持不变。五类 33 个入口的导航断言保留 |
| Performance_HudIdleAndInbox | E 通过。分开检查工厂创建、宿主访问、订单会话，验证切换和重复进入 Rail 不增加额外热存档提交 |
| LocalGoBff_OrderLab_ReceiptBinding_AndLostAck | E + G 通过。进入订单实验时创建会话，退出时结束，启动恢复和交互会话分别检查 |

首次隔离副本在执行 Samples 用例前停在 Unity 原生场景初始化的资源回收阶段，结束该副本后换用最新夹具重跑。最终主工程 EditMode 14/14、PlayMode 2/2，Samples 66/66，均无跳过。三次独立启动完成发奖恢复，数据库为一次发奖、七颗宝石、两个会话。Pulse 独立消费工程通过失败、重试、胜利和进入第二关。

离线门禁通过 .NET 270 项、Node 51 项、Go 竞态检查 46 个顶层用例（缓存）。主工程 Release Doctor 通过，Samples 按预期拒绝模拟广告和内购。5 ms 严格磁盘门禁独立跟踪。未重跑真机和生产渠道。

W 和 T 的性能探针实测均通过。Inbox 100/100、Host 105/105、Labs 1/0/0。宿主提交 P95/P99 分别为微信 3/4 ms 和抖音 3/3 ms。仅在 E + G 复验本地在线业务。小游戏本轮未重跑联网、首触或全玩法。

## 目录与代码规范复验 eff2390

2026-12-29，基线 da5d33e。[目录和示例职责](SampleGuide.md#示例代码放在哪里) · [场景测试清单](Verification/PlayMode.md#目录调整后核对)

| 检查项 | 实测与范围 |
| --- | --- |
| 目录与引用 | 1450020 将四个玩法适配器集中到 Bootstrap/Gameplay，eff2390 将场景夹具归入 Tests/PlayMode/OrbitMerge。13 个移动文件的 .meta 与基线逐字节一致，四个新增 GUID 无冲突，场景、预制体和程序集定义未修改。游戏内 Beacon 更新到新源码路径，33 个入口由场景测试遍历 |
| 依赖与生命周期 | [关卡启动测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L595)覆盖四个用例的缺失依赖、提前输入和正常开局。[独立 Pulse](Verification/Pulse/README.md) 在空目录重新编译，提前点击无反馈，失败、重试、胜利和晋级通过。原有场景回归覆盖 Snake 池复用、Cargo 撤销分支、Beacon 计时器退出、Forge 取消及回滚 |
| 执行记录 | 仓库根运行 `./Tools/Scripts/run_unity_tests.sh sample`，隔离 PlayMode 65/65。Go BFF 联调及三进程恢复通过，最终一次发奖、七颗宝石、两个会话。`HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh` 默认门禁通过，Go race 含缓存 |
| 未复测 | 宿主 Unity 套件、小游戏开发者工具、真机与生产渠道。5 ms 专用磁盘门禁沿用此前未通过结论 |

## Pulse 独立复用与结构回归 da00e03

2026-12-29，以 bb5bb15 为对照。bb40496 分离玩法契约，8424362 整理窗口注册、异步结果检查和 HUD 状态读取，da00e03 拆分测试并保护大厅容量。原版本的测试链接按现有文件定位，历史输入摘要和命令仍对应当时的目录结构。

- [Pulse 独立执行记录](Verification/Pulse/README.md)包含最少源码、构建依赖、触感记录器和失败重试路径。宿主内另测三关和切换退出。
- [Unity 逐项对照](Verification/PlayMode.md)保留全部 63 项，新增一项容量测试，共 64/64 通过。五类 33 行均可访问。5 类 7 行达到布局边界，6 类和 8 行分别触发预期提示。共享设置、清理与筛选名称保留。11 份新增 .meta 来自隔离导入，与既有 GUID 无冲突。
- 两版均运行 `./Tools/Scripts/run_unity_tests.sh sample`。本地 Go BFF 校时、会话、存档冲突、迁移、订单、配置失败重试和跨进程恢复通过。仓库默认离线门禁通过，.NET 270 项、Node 51 项、Go race 含缓存结果。
- 本次只改独立样本，未重跑宿主 Unity 套件、微信和抖音开发者工具、真机或生产渠道。未复测专用磁盘门禁，下文 5 ms 未通过记录保留。

## 示例大厅与导航回归 19f9934

2026-12-29，基于 f561820。五类 33 行的目标、标题和源码路径与变更前一致。未移动场景、预制体或资源，未改框架包。[接入指南](SampleGuide.md) · [小游戏复验步骤](PlatformVerification.md)

- 仓库根执行 `HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh`，共享门禁通过，含 .NET 270 项、Node 51 项和 Go race（复用缓存）。并行导入期间 HotProgress P95 为 7.01 ms。Unity 退出后单跑 HCGF.FitnessAndConsumers.Tests，`HCGF_STRICT_PERF=1` 下 14/15 通过。存档 P95 为 5.62 ms，同盘 4 KiB 对照为 5.36 ms。**严格门禁未通过**，沿用原有强制落盘与 5 ms 标准。
- `./Tools/Scripts/run_unity_tests.sh all` 隔离导入，宿主 EditMode 14/14、PlayMode 2/2。首次 Samples 62/63，新增测试在关闭后查找已隐藏标题。仅将标题读取移到关闭前，重跑 `./Tools/Scripts/run_unity_tests.sh sample`，PlayMode 63/63。[大厅用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs#L67)覆盖返回、缓存分类、短页隐藏、文字溢出、入口文件、全模式导航与暂停。[远征用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs#L116)覆盖离开再进入与结算。
- 本地 Go BFF 联调通过。发奖、恢复、完成三个独立进程结束后的数据库记录依次为 1/7/1、1/7/2、1/7/2（发奖操作数、宝石数、会话数）。未更改平台或通信实现，本轮未重导小游戏、未复测开发者工具及真机。历史平台结果仍按原版本解读。

## 验收状态与退出条件

[合并前增量回归](Acceptance.md#合并前增量回归)覆盖隐私写入失败、双端广告撤权、独立样本 CI 与构建检查。

开发集成阶段按[交付范围](Acceptance.md#本次交付)结项。60083ec 和 93fee3e 补齐[五项接入补充](DevelopmentCoverage.md#五项接入补充)，见[复验记录](ValidationEvidence/DevelopmentIntegration/FiveChecks.txt)。137 项计数沿用各自证据版本。真机与生产渠道另列。

2026-12-28 在 f707c6c 补测 [D038 YooAsset 下载与缓存](ValidationEvidence/DevelopmentIntegration/YooAsset-f707c6c.txt)、[D105 Studio 面板](ValidationEvidence/DevelopmentIntegration/Studio-f707c6c.txt)。远程首次运行在写出 XML 后退出异常，串行复测通过。Studio 已核对主工程图形界面与 Samples 隔离预检。137 项本地开发行为均有本轮执行记录。

3dcaad1 · [Trail 退出排查与复验](ValidationEvidence/DevelopmentIntegration/TrailExit-3dcaad1.txt)。旧版在卸载场景前就清理资源，会留下场景包。新版先释放标记，再卸载场景并回收未使用资源。旧版测试还会在 Busy 为真时结束。修正这两项后仍复现 Unity 退出 134。仅远程批处理测试在断言后提前回收托管对象并等待终结线程，专项复测 6 次退出码均为 0。

2026-12-28 [5fdfec5a 双端回归](ValidationEvidence/5fdfec5a/CloudSync.txt)补齐 W/T 示例大厅与本地 HTTPS 联调。W 写入、T 冲突保护、读回及再次同步通过。同库重启后，用户在 W 确认读回 v2。微信首触 P1 与抖音首次请求延迟仍保留。下列旧版失败记录按原版本理解。

2026-12-27 更新。[终态写入失败](#终态写入失败-031adcb4)已在 E/G、T/G 复验，W 显示棋盘，未触发同步。以下各版按专项保留。[未付款取消](#未付款取消-a572c4d9)在 E/G 及 T/G 通过，W 已加载但未进入大厅。[轮询错误恢复](#轮询错误恢复-f2a5e42b)已在 E/G 和 T/G 补测，W 加载后未触发同步。[取消订单与迟到推送](#取消订单与迟到推送-a46e4962)阻止重复发奖，发现轮询提示异常。[撤销与原单失联](#撤销与原单失联-f52aaf45)补测异常扣款与恢复。[礼包清单缺项](#礼包清单缺项-cdb5d801)修复部分发奖和扣回，E/T 与 G 复验通过。[会话存储故障](#会话存储故障-e1ab79f1)修复 G 将数据库异常误报为登录失效的问题，已在 E/G、T/G 复验。T 运行中也出现迁移响应迟到。[抖音同库重启联调](#抖音同库重启联调-de2f2c3e)复验配置、存档及开发补单，首连仍超时。[首次导入与渲染设置](#首次导入与渲染设置)修复 URP 缺失与 GUID 重建。[目标工程发布检查](#目标工程发布检查)已拦截本地包失效和锁清单漂移。[存档确认与撤销](#存档确认与撤销)修复确认丢失后重复写入和撤销记录重现。[新版开发包](#同版存档复验-7b694658) T/G 冲突、迁移和棋盘通过，W 未触发同步。[四端同步](#四端同步与目标工程)已修复外部包路径失效。[独立工程升级演练](#独立工程升级演练)已修复本地包丢失及错误版本放行。[建项与功能生成](#基线-ce805c20)已修复旧项目覆盖和模板遗漏。[抖音启动脚本与分包错配](#基线-d9f1ae9b)已能在导入前拦截。[干净检出的编译失败](#基线-bec5cb5a)已修复，W 的既有窗口未完成本机同步。[游客迁移订单冲突](#基线-ea6b97f2)已修复，E/G 与 T/G 已验拒绝和恢复，W 未复测。[退款编号兼容性](#基线-f1c817b5)已修复，E/G 和 T/G 通过，历史数据需只读检查。[同一存储实例的环境隔离](#基线-1f1fdf61)已修复，E/G 全量回归和 T/G 配置、验单、奖励复验通过。T 复用 bf25b091 包，W 未复测。[Go 持久库环境隔离](#基线-bf25b091)已通过 E/G 与 T/G 回归，旧库升级前须核实来源。[双进程订单写入及抖音退款](#基线-8ca6888f)已通过开发环境回归，真实支付待验。[Go 双进程游客迁移](#基线-25e42b20)的 500 已修复，E/G 与 T/G 重试通过，W 未复测。已修复[模拟提供者发布检查](#发布组合根复验)、[平台选择导致 Editor 编译失败](#双端非开发脚本复验)和[非开发包无服务地址时的异常](#非开发-il2cpp-导出与无地址降级)。[Vault 切号回归](#基线-f0e2ad0c)在 Editor 和抖音通过，微信未进入。[bf25b091 同版复核](#同版开发包-bf25b091)中，三端输入一致，E/G 与 T/G 有实测，W 启动恢复成功，云同步无响应。上次[三端均有 Go 联调证据](#基线-6c29a99f)的版本为 6c29a99f。抖音回环首登和重连出现迟到响应，人工恢复已验证。双端非开发包沿用 7c6bb8f2。**可按已验证路径开展开发集成，正式发布未通过。**

2026-12-27，补测[自然跨日远征](#抖音跨日远征复验)。以 [9fd81c31](#基线-9fd81c31) 同版验证请求头隔离与两端会话续期，[82789233](#基线-82789233) 验证双进程存档与抖音棋盘恢复，[809a35a5](#基线-809a35a5) 验证并发奖励与抖音停服补发，[6e7fa710](#基线-6e7fa710) 验证 Go 会话回收与续期，[eeb14372](#基线-eeb14372) 验证网络超时，[77ec2e4a](#基线-77ec2e4a) 验证配置失败提示，其余联调沿用 [7ef1a6d6](#基线-7ef1a6d6) 等标注版本。**开发集成可继续，三端验收未关闭，生产发布阻塞。** [逐项矩阵](#模块与提供者源码索引) 的 13 个模块和 30 个提供者各计一次。主状态只描述所列路径，不能据此计算框架通过率。底层机制、算法、模板和工具另见[源码追踪](#源码能力追踪)与[缺口](#框架能力缺口)，不重复计入 43 项。

| 主状态 | 数量 | 认定范围 |
| --- | ---: | --- |
| 实 | 29 | 本轮或标注的既往 Editor、开发者工具或本地服务观察到指定行为。包括预期降级，含局部阻塞的行保留平台限制 |
| 模 | 8 | 对应版本运行走模拟渠道或开发回执。HTTP 到达本地 Go 也不能证明商店验签 |
| 史 | 0 | 可复现的历史对照，当前没有同等断言 |
| 败 | 1 | P1 微信工具间歇丢事件与坐标偏移，保留失败记录，平台兼容性待确认 |
| 未 | 0 | 仅指注册行的主状态。行内仍有未验路径和真机要求 |
| 阻 | 5 | 两端广告与购买、原生平台缺外部条件。其他行的生产依赖另计 |

[冻结版发布检查](ValidationEvidence/031adcb4/ReleaseCheck.txt)确认根工程可通过，独立样本因模拟广告和购买被拒绝。抖音开发分包未压缩，正式发布条件见[发布待办](ReleaseGates.md)。

### 本地退出检查

| 检查 | 状态 | 复验与关闭条件 |
| --- | --- | --- |
| 输入一致性与门禁 | 通过 | 5f03bf4 的 [949 项输入](ValidationEvidence/5fdfec5a/InputsAndLink.txt)与三端一致，[Samples 57 项和三次发奖重启](ValidationEvidence/5fdfec5a/Editor.txt)通过。历史记录见[冻结版三端比对](ValidationEvidence/031adcb4/Compare.txt)、[门禁](ValidationEvidence/031adcb4/Terminal.txt)。历史对照见a572c4d9 三端比对 (`ValidationEvidence/a572c4d9/Compare.txt`, pruned)、f2a5e42b 三端比对 (`ValidationEvidence/f2a5e42b/Compare.txt`, pruned)、[de2f2c3e 三端比对及渲染](#同版渲染复验-de2f2c3e)、[随包分析器与严格检查](#基线-bec5cb5a)、7b694658 比对 (`ValidationEvidence/7b694658/Compare.txt`, pruned)、bf25b091 比对 (`ValidationEvidence/bf25b091/Compare.txt`, pruned)、[Vault 开发包](#基线-f0e2ad0c)和[联网开发包](#基线-6c29a99f)。[三端与测试汇总](#同版检查与限制)。输入哈希和锁一致，离线、Editor、Samples 与三进程发奖均通过。任一变更需重算影响范围 |
| 三端共同交互 | 通过（大厅与开发存档） | 5fdfec5a [E 棋盘恢复与冲突保护](ValidationEvidence/5fdfec5a/Editor.txt)、[W/T 大厅、W 写 v1、T 读回并写 v2](ValidationEvidence/5fdfec5a/CloudSync.txt)通过。G 同库重启后，用户在 W 确认 Board matches v2，数据库新增同一 scope 的会话，未改写 v2。未逐项复测三端全部玩法。历史记录见[031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt) T 场景、同步、补单成功，W 加载后未触发同步。[a572c4d9](#未付款取消-a572c4d9) T 完成取消和云同步，W 未进入大厅。[f2a5e42b](#轮询错误恢复-f2a5e42b) T 完成关灯挑战和模拟补单，W 仅确认加载。[前版 Cargo、Slide 与远征](#基线-6d64a876) 通过。以下为历史专项。 Device → 数字挑战 → 结算。E/W 验不支持降级，T 录屏中通关。W 首触另列为平台兼容性待确认，[W/T 已补测远征、Cargo 和 Slide](#微信重载与三端玩法对照)，T 使用导出后处理 |
| 微信冷启动 | P1 待确认，未通过 | [5fdfec5a 进入大厅成功，重编后自动点击未切页，人工读回成功](ValidationEvidence/5fdfec5a/CloudSync.txt)。不阻塞开发集成和其余验证。[7b694658 仍未触发](#同版存档复验-7b694658)、既有窗口未同步 (`ValidationEvidence/bec5cb5a/WeChat.txt`, pruned)、[bf25b091 同步未触发](#同版开发包-bf25b091)。[Vault 入口未打开](#基线-f0e2ad0c)。[历史成功](#基线-6d64a876)与[失败对照](#微信重载与三端玩法对照)均保留。原生 Canvas 也能复现，根因与真机影响未知。见[原生画布与校准](#w-原生画布对照) |
| Go 存档 | 本机通过，[T 首连在 Go 接入前等待](#抖音本机连接计时)，根因待查 | [5fdfec5a 双端同库](ValidationEvidence/5fdfec5a/CloudSync.txt) T 首连 19.61 秒，重试遇冲突，读回一致后同步。历史记录见[031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt) T 首连 20.41 秒，重试 v2。f2a5e42b T 首连 18.71 秒，重试成功 (`ValidationEvidence/f2a5e42b/Runtime.txt`, pruned)。[e1ab79f1 E/G、T/G 会话表故障保留 v1](#会话存储故障-e1ab79f1)。[de2f2c3e 首连 23.65 秒，重试及重启读回通过](#抖音同库重启联调-de2f2c3e)。[7b694658 T/G 合并、迁移与复读](#同版存档复验-7b694658)。[跨环境拒绝与同库重启](#基线-bf25b091)。[并发迁移和回滚](#基线-25e42b20)。[同版跨端棋盘与停服恢复](#基线-6c29a99f)。[同版 W/T 续期与徽章合并](#基线-9fd81c31)。 [双写冲突及 T 棋盘保护](#基线-82789233)。 [本轮三端与 G](#同版双端本地服务)。 E/G、W/G 冲突合并、无权限拒绝和读回见[Go 修复增量](#go-存档必填字段与权益对照)。[T 本机调试联调通过](#抖音本机联调补测)，正常校验仍需受信域名 |
| 图形与设备 | 部分通过 | [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt) T 过关、切换、卸载后引用归零，6 条查询告警未增加。[T 纹理与场景](#抖音三维纹理增量回归) 通过，格式查询仍有 6 条告警。需真机核验渲染、切换与内存，复核 SNORM 格式支持 |

以上 5 组为 3 通过（含本机）、1 部分（图形与设备）、1 项 P1 待确认。共同交互限本轮大厅与开发存档路径。另有[外部验收表](#渠道与真机复验) 10 组均未关闭，含受信服务、验证器、统计、CDN、原生、广告、支付、平台账号、性能与首次使用者、设备实测。各组条件、动作和通过标准见表。按目标渠道选用的能力须逐项关闭，未接入的可选渠道不得宣称支持。微信发布前须由人工鼠标和 Android、iOS 微信真机分别对照原生画布与 Samples，冷启动后直点应准确命中一次，连续操作及前后台恢复不得丢失、偏移、误触或重复。暂停自动化首触专项，不做输入补偿。确认 Unity 或框架有独立缺陷后再针对根因修复。正式发布还需关闭图形兼容性、身份与资金风险及[发布清单](../../Docs/runbooks/release-checklist.md)。临时放宽网络校验的联调不计入生产验收。

2026-12-28，[五份本地订单快照](ValidationEvidence/031adcb4/LedgerSnapshots.md)通过编号、冲突、撤销状态和钱包检查。各专项的抖音包单独列示。

## 终态写入失败 031adcb4

2026-12-27，修复 68f8ffa。[PurchaseOrderProcessor](../../Packages/com.hcgf.monetization/Runtime/Purchases/Pipeline/PurchaseOrderProcessor.cs)在商业账本提交终态前不再直接修改原记录。写入失败保留待处理状态并返回原单号。仅完成提交后上报收入，真实归因 SDK 未验。

| 环境 | 操作、合格标准及结果 |
| --- | --- |
| .NET [回归测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) | 已发货与取消两种订单写入失败，旧版分别误报 Completed 和 Rejected。修复后返回 PendingRecovery。内存和重载均保留原状态，恢复写入后才变为 Completed、Cancelled |
| E + G [Order Lab](README.md#order-lab-验单与补单) | 沿用下节复购账号。Full on ACK → PendingRecovery storage_capacity_exceeded，Pending 1、Ack 3。Reload → Fulfilled，Check Wallet → 2000/550 Match。Recover 两次 → Reload，Completed、Pending 0、Ack 4。SQLite 仅一笔已支付 500 钻石订单，余额与客户端一致。实验商店模拟确认，实际回环 HTTP 和数据库 |
| T + G | [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt)。Full on ACK 后重载 Fulfilled，两次 Recover 后 Completed。验单与发货各一次，钱包 500。真实渠道已消耗凭证重试待验 |
| W | 同版加载，未触发云同步，无订单恢复结论 |

输入 (`ValidationEvidence/031adcb4/Editor-inputs.json`, pruned)相比 a572c4d9 变更 6 项，Go 未变。[Unity 结果](ValidationEvidence/031adcb4/Editor.json) · [前后对照与数据库](ValidationEvidence/031adcb4/Terminal.txt)。严格门禁 .NET 225、Go -race 39、主工程 13 + 2、Samples 54 与三阶段重启通过。

## 未付款取消 a572c4d9

2026-12-27，修复 1c6a671。[旧版抖音实测](#取消订单与迟到推送-a46e4962)中未付款取消被同步为 Refunded。[Go 查询](../../Server/hcgf-bff/internal/store/sqlite_store.go)现在返回 orderStatus，[客户端](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs)只对明确的 CANCELLED 结束未付款推送订单。[旧接口限制和升级顺序](../../Docs/modules/monetization-sdk.md)仍适用。

| 环境 | 操作、预期及实测 |
| --- | --- |
| .NET | RefundSync_Cancelled 先失败后通过。可修正旧版未验单推送记录，拒绝已履约订单、冲突字段和未知状态。没有本地记录时不创建订单 |
| G | [双进程 HTTP](../../Tools/Verification/orbit-bff.test.cjs) 16 轮推送与退款竞争，两个权益视图与查单终态一致。Go -race 39 项通过 |
| E + G | [Order Lab](README.md#order-lab-验单与补单) 先退礼包再复购，TT 创建未付款订单。[运行器](../../Tools/Scripts/run_unity_tests.sh)通过本机 HTTP 取消该单。[PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 两轮 Sync Refunds → Reload → Poll → Check Wallet，均为 Rows 2、Handled 1、Bundle True、Cancelled、Pending 0，钱包 2000/50 匹配。SQLite 同账号按顺序为 REFUNDED、PAID、CANCELLED。仅开发回执和模拟商店 |
| T + G 导出 (`ValidationEvidence/a572c4d9/Douyin-summary.txt`, pruned) · 文件 (`ValidationEvidence/a572c4d9/Douyin-runtime.json`, pruned) | TT → Poll 等待，运行器对同单发送两次取消，SQLite CANCELLED、1 条撤销。首次 Poll 提示 Rejected verification_failed。Sync Refunds → Reload 显示 Cancelled，重复同步后 Poll Cancelled，Handled 0，钱包 0/0 Match。发起云同步时两次登录迟到，21.53 秒及 12.38 秒，恢复后写入 v1、v2 |
| W 导出 (`ValidationEvidence/a572c4d9/WeChat-summary.txt`, pruned) · 文件 (`ValidationEvidence/a572c4d9/WeChat-runtime.json`, pruned) | 恢复主界面，Samples 未打开。W/G 订单未验，首触 P1 待人工复核 |

三端比对 (`ValidationEvidence/a572c4d9/Compare.txt`, pruned) · 运行记录与清理 (`ValidationEvidence/a572c4d9/Runtime.txt`, pruned)。T 临时忽略域名后已恢复并重编复查，W 沿用既有调试配置。真实支付和渠道验签仍受阻。

输入清单 (`ValidationEvidence/a572c4d9/Editor-inputs.json`, pruned) 947 项，相比 f2a5e42b 变更 8 项。Unity 结果 (`ValidationEvidence/a572c4d9/Editor.json`, pruned) · 失败、回归和数据库摘录 (`ValidationEvidence/a572c4d9/Cancellation.txt`, pruned)。严格门禁 .NET 223、主工程 13 + 2、Samples 54 及三次重启阶段通过。

## 轮询错误恢复 f2a5e42b

2026-12-27，客户端 40477f0，G 1e3122d。[故障源](#取消订单与迟到推送-a46e4962)为旧抖音开发包 Poll 503 显示等待推送。[PurchaseService](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs)恢复订单时保留首个需要重试的错误，继续检查其他订单。正常等待保持原行为。此改动不改变取消后收到撤销事件的账本状态映射，客户端 Refunded 标签仍不能用于区分未支付取消与实际退款。

| 环境 | 操作、合格标准与结果 |
| --- | --- |
| .NET [双协议测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) | 正常 PENDING 后模拟断网，修复前误报成功，修复后 PendingRecovery 与 NetworkUnavailable，重试只加 500 |
| E + G [Order Lab](README.md#order-lab-验单与补单) | [脚本](../../Tools/Scripts/run_unity_tests.sh)和[PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs)在三笔待处理订单中只破坏 TT 钻石订单。正常 Poll 等待推送，503 时显示 Poll PendingRecovery network_unavailable，Reload 保留三单、2000/550、Ack 3。恢复后双发推送并反复查询，2000/1650、Pending 0、Ack 3，钱包一致 |
| T + G 导出 (`ValidationEvidence/f2a5e42b/Douyin-summary.txt`, pruned) · 运行文件 (`ValidationEvidence/f2a5e42b/Douyin-runtime.json`, pruned) | 云同步首次超时，重试 v1。Order Lab → TT → Poll 正常等待，注入 503 后显示 PendingRecovery network_unavailable。重载保留一单，修复后重复模拟推送只加 500，复查钱包一致。Lights Out 两步通关。开发身份和模拟支付，真实渠道待验 |
| W 导出 (`ValidationEvidence/f2a5e42b/WeChat-summary.txt`, pruned) · 运行文件 (`ValidationEvidence/f2a5e42b/WeChat-runtime.json`, pruned) | 重载显示 Loaded，常规 Cloud Sync CAS 一次未触发，G 未见新会话或写入。该版订单路径未验。按 P1 保留现象，待人工和真机复核 |

三端输入与依赖比对 (`ValidationEvidence/f2a5e42b/Compare.txt`, pruned) · 两端操作与数据库观察 (`ValidationEvidence/f2a5e42b/Runtime.txt`, pruned) · 缓存清理范围 (`ValidationEvidence/f2a5e42b/Cleanup.txt`, pruned)。测试工程配置与操作前备份逐字节相同。

输入 (`ValidationEvidence/f2a5e42b/Editor-inputs.json`, pruned) 947 项，相比 a46e4962 仅 PurchaseService、样本测试和脚本改变。Editor 结果 (`ValidationEvidence/f2a5e42b/Editor.json`, pruned) · 回归摘录 (`ValidationEvidence/f2a5e42b/Poll.txt`, pruned)。严格门禁 .NET 222、Go -race 39、双进程 HTTP、主工程 13 + 2、Samples 54 与三阶段重启发奖通过。

清理前核对历史基线、路径、停止标记、锁和进程占用。e8264bad 的 acct826、orders826 和 4b67f257 的 local 三份 BFF 与各自 cfg2 完全一致，仅移除重复二进制，卷可用 1652296 → 1753588 KiB。保留数据库和日志。确认成功导出后移除 qkIucjAi 和 eRAHXli0 两份 Library 下的 Artifacts、BurstCache 及 10ep1KtV 的 BurstCache，1643276 → 2116636 KiB，保留原始构建与运行目录。

## 取消订单与迟到推送 a46e4962

2026-12-27，G 1e3122d。[订单实验](README.md#order-lab-验单与补单) · [核对规则与升级](../../Docs/modules/monetization-sdk.md#礼包清单与旧订单升级) · 故障与恢复记录 (`ValidationEvidence/a46e4962/Cancel.txt`, pruned)。模拟渠道，未验证真实付款或平台通知。

| 环境 | 操作与结果 |
| --- | --- |
| G [异常用例](../../Server/hcgf-bff/internal/httpapi/frozen_grants_test.go)与旧库 | 修复前取消单回退后迟到推送仍发奖。旧进程 c6be266 取消订单，新进程接同库，缺事件或回退时查询、同步、预下单重放和推送均 503，其他账号 200。恢复并重启后仍取消，余额零 |
| E + G | [隔离脚本](../../Tools/Scripts/run_unity_tests.sh)补充已退款订单丢失全部撤销事件。同步不可用，重载保留 2000/50 和权益，恢复后只扣一次。严格门禁 .NET 222、Go -race 39、双进程 HTTP、主工程 13 + 2、Samples 54 及跨进程发奖三阶段通过 |
| T de2f2c3e + G | TT → Poll 后取消该单。缺事件、状态回退均未发奖，恢复后 Pending 0，Check Wallet 一致。**旧客户端 Poll 503 仍提示正常等待，失败**。未支付取消在同步后本地标为 Refunded，服务端为 CANCELLED。首连超时，重试可达。域名校验已恢复复查 |
| W | 未进入 Live Ops，宿主内存告警及本次订单测试未验，不再对首触做自动化专项 |

输入 (`ValidationEvidence/a46e4962/Editor-inputs.json`, pruned) 947 项，仅 Go、迁移、测试和脚本变化。Editor 结果 (`ValidationEvidence/a46e4962/Editor.json`, pruned)。完成后核对路径、锁和占用，移除 orbit-orderguard.ClOZrM5Y/src 共 32 个复制缓存及编译目录，卷可用 1747772 → 1761592 KiB，保留日志和实验库。

## 撤销与原单失联 f52aaf45

2026-12-27，G c6be266。[只读检查及恢复边界](../../Docs/modules/monetization-sdk.md#礼包清单与旧订单升级) · [Order Lab 操作](README.md#order-lab-验单与补单) · HTTP、HUD 与数据库记录 (`ValidationEvidence/f52aaf45/Refund.txt`, pruned)。使用开发回执，未验渠道签名、真实退款和设备。W 本项未复测。微信首触维持 P1 待确认。

| 环境 | 实测与判据 |
| --- | --- |
| G [退款事务与状态查询](../../Server/hcgf-bff/internal/store/sqlite_store.go)、[故障用例](../../Server/hcgf-bff/internal/httpapi/frozen_grants_test.go) | 修复前未知状态仍扣款、缺单同步返回 200。修复后未知状态不扣款，错账号、状态回退、缺单和权益冲突均拒绝同步，修复后返回两项。升级前在备份上跑[一致性检查](../../Tools/Verification/orbit-refund-state.sql)，有输出时人工核账 |
| E + G [隔离脚本](../../Tools/Scripts/run_unity_tests.sh) | Order Lab 先模拟清单缺项，再恢复清单并断开订单关联。两次同步失败均保留双币和权益。重新关联后扣回两项，复购后重放未误扣 |
| T de2f2c3e + G | 仅测试工程临时忽略域名，原值未选，结束后恢复并重编复核。目录首次超时，21.65 秒迟到 200，重试 4 ms。Bundle 开发验单后模拟退款，断开原单时 state 503，重载保留 2000/50 与权益。恢复原单后两次同步 200，仅处理一次，钱包 0/0 Match |

Editor 输入 (`ValidationEvidence/f52aaf45/Editor-inputs.json`, pruned) 946 项，对比 cdb5d801 仅 Go 存储、迁移、Go 与 PlayMode 测试、隔离脚本五处变化。小程序运行代码未变，复用既有导出，未重新构建三端。Editor 结果指纹 (`ValidationEvidence/f52aaf45/Editor.json`, pruned)。严格门禁 .NET 222、Go -race 38、双进程 HTTP、主工程 13 + 2、Samples 54 与跨进程奖励三阶段通过。

清理前核对来源、实际路径、锁与占用。orbit-move.uI0qyjDx/pass 的 28 个临时 bin/obj 清理前后可用 1962376 → 1967200 KiB。orbit-refundstate.Af954rMS/src 的 32 个复制缓存与编译目录清理前后 2048760 → 2068532 KiB。两次可用空间共增加约 24 MiB，保留日志、测试库、最新导出和在用工程。

## 礼包清单缺项 cdb5d801

2026-12-27，Go a0cebae。修复前截断 starter_pack 订单清单时，回调 200 且已标 PAID，实际只发 2000 金币、0 宝石。[升级规则与限制](../../Docs/modules/monetization-sdk.md#礼包清单与旧订单升级) · [Order Lab 操作](README.md#order-lab-验单与补单) · 故障、回归和抖音记录 (`ValidationEvidence/cdb5d801/Bundle.txt`, pruned)。

| 入口与代码 | 验收步骤和实际结果 |
| --- | --- |
| G [订单存储与商品配置测试](../../Server/hcgf-bff/internal/httpapi/frozen_grants_test.go) | 无效奖励项和字段类型错误拒绝。旧单项订单可恢复。清单截断、空串、无效项或项数不符时不可发奖。修复后回调两次仅结算一次。异常退款保留钱包、订单与权益，清单恢复后同号退款只扣一次 |
| G 双版本进程与 [0006](../../Server/hcgf-bff/migrations/0006_frozen_grants.sql) | 0488979 创建 PENDING 礼包，停服后新版接同库，回填项数 2。仅保留第一项时推送和同键预下单返回 503，恢复后 2000/50。再缺项退款 503，恢复后 0/0。撤销同步两个入口均拒绝缺项，恢复原文并重启后仅一条撤销、两项扣回 |
| E/G [Order Lab 场景测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) | 运行 [run_unity_tests.sh sample](../../Tools/Scripts/run_unity_tests.sh)。表恢复后脚本单独移除退款清单第二项。Sync Refunds 不可用，重载仍为 2000/50、Bundle True。恢复原文后再同步，两项归零且权益撤销，复购与撤销重放通过 |
| T/G Samples → Store → IAP → Catalog → Bundle | 模拟收据，实际 HTTPS。目录首请求 20.33 秒迟到，重试 4.56 秒。清单少一项时退款 503、Replay 显示 PendingRecovery。恢复原文后退款成功。再移除第二项，Sync Refunds 503，Reload 仍有礼包与两项余额。复原后同号退款未二次扣款，客户端同步 Rows 1 Handled 1、Bundle False，重复同步后 Server 0/0 Match。项目域名豁免已恢复并核对 |
| W 与外部条件 | 微信本次未复测。T 复用 de2f2c3e 客户端，G 的 25 项输入与 E 相同。未验证真实商店、回调验签与设备。项数不能证明每项内容，也不能还原升级前已缺失的明细 |

Editor 输入 (`ValidationEvidence/cdb5d801/Editor-inputs.json`, pruned) 945 项，相比 e1ab79f1 仅 Go、迁移、测试及隔离脚本变化。Editor 结果指纹 (`ValidationEvidence/cdb5d801/Editor.json`, pruned)。严格门禁 .NET 222、Go -race 37、双进程 HTTP、主工程 13 + 2、Samples 54、跨进程奖励三阶段通过。核对路径、进程和锁后移除 orbit-frozengrants.CvbGo0iW 中隔离包缓存及 bin、obj，保留证据。可用量 1940168 → 1959236 KiB。

## 会话存储故障 e1ab79f1

2026-12-27，Go 0488979。入口为 Samples PlayMode 的 [LocalGoBff_SessionStorageOutage_RetainsTokenAndSave](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs)，从仓库根运行 [run_unity_tests.sh sample](../../Tools/Scripts/run_unity_tests.sh)。仅在测试脚本的独立 SQLite 内注入故障。见[服务契约与接入说明](../../Docs/modules/save-and-data.md)、失败和复验记录 (`ValidationEvidence/e1ab79f1/Session.txt`, pruned)。

| 场景 | 预期及实测 |
| --- | --- |
| G [会话解析](../../Server/hcgf-bff/internal/store/sqlite_store.go)与[路由](../../Server/hcgf-bff/internal/httpapi/router.go) | 修复前会话表不可读时登录暴露 SQL 错误，存档返回 401，退款回退到查单并返回 404。修复后本机 HTTP 登录、存档读取和写入、钱包及退款均返回 503 storage_unavailable。恢复后 A 读回 v1、B 为 v0、未知令牌 401，再重启 A 仍为 v1。开发身份，未涉及商店 |
| G [游客证明](../../Server/hcgf-bff/internal/httpapi/router_test.go) | 已登录目标账号，仅游客时间字段不可解析时应返回 503，删除该会话后应为 401 guest_session_proof_required。两项通过 |
| E/G [BffSessionClient](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) | 登录后写 v1，临时移走会话表，GET 与 POST 各收到 503。恢复后令牌保持相同，内容及版本未变，数据库仅一条该账号的会话。独立 Node 探针、Go 路由测试与 Unity 测试分开运行 |
| T/G [Merge 同步](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) | 首登 19.82 秒迟到，手动重试写 v1。隔离库移走会话表，Cloud Sync CAS 和 Samples → Online → Cloud → Restore Board 均返回 503，恢复后显示 Board matches v1。两条既有会话、棋盘内容与更新时间未变。将测试会话调旧 25 小时，读档 401 → 续期一次 → 读回 200。再次同步仅进到 v2，原数据不变 |
| T/G [Cloud Move](Assets/Game/Bootstrap/SaveLab.cs) | 首次迁移成功后，仅使游客会话时间字段不可读。重放得到 503，不重登。恢复字段后重放成功。再单独使游客过期，两次请求分别在 27.55、16.59 秒后返回 401，均晚于 HUD 报错。网络恢复后原编号重试只续期游客，会员会话不变。旧写 409、游客空档、会员 v1，迁移记录仍为一条。运行中延迟根因未定，不能只评估首连 |
| W/G | 已打开的 W 棋盘点 Cloud Sync CAS 后仍为 Loaded，T 请求前空库仍无会话、无存档。未验证此次后端修复，P1 专项继续暂停 |

两端操作与本机数据库证据 (`ValidationEvidence/e1ab79f1/MiniGame-Session.txt`, pruned)。沿用 [de2f2c3e 客户端](#同版渲染复验-de2f2c3e)，新版服务 23 个输入与 Editor 一致。抖音项目域名豁免由未选临时改为选中，结束后恢复并重新编译复核。微信未改。两端配置与备份一致。未验证正式域名、真实账号或真机。

全量 6f79514b (`ValidationEvidence/e1ab79f1/Editor-all.json`, pruned) 相比 de2f2c3e 的 943 项输入仅 5 个 Go 文件不同。严格门禁 .NET 222、Go -race 34、双进程联调、主工程 13 + 2、Samples 53 和跨进程奖励三阶段通过。复验输入 (`ValidationEvidence/e1ab79f1/Editor-inputs.json`, pruned)仅再变更 PlayMode 测试与隔离脚本，复验产物 (`ValidationEvidence/e1ab79f1/Editor.json`, pruned)对应 Samples 54 和奖励三阶段通过。清理 orbit-sessionio.cQ2YJ9Wa 的隔离包缓存、bin 和 obj 前已检查进程、锁及路径，保留日志和证据。卷可用量 2186528 → 2206984 KiB。

## 首次导入与渲染设置

2026-12-27，`a760dae`。按[独立工程说明](PlatformVerification.md#同一输入基线验收)从干净检出运行 `./Tools/Scripts/run_unity_tests.sh all`，指定空的证据目录。对比 60979b4a (`ValidationEvidence/60979b4a/Editor.json`, pruned) 和 de2f2c3e (`ValidationEvidence/de2f2c3e/Editor.json`, pruned)。新输入 (`ValidationEvidence/de2f2c3e/Editor-inputs.json`, pruned) 与 日志摘录 (`ValidationEvidence/de2f2c3e/Import.txt`, pruned) 包含修复前警告、修复后变更摘要及回归结果。

| 复验点 | 期望和实测 |
| --- | --- |
| [图形设置](ProjectSettings/GraphicsSettings.asset) 与 [URP 全局资产](Assets/UniversalRenderPipelineGlobalSettings.asset) | 旧版本只有资产的 .meta，引用却指向主工程。干净导入重建 GUID，53 个 PlayMode 用例仍全过。现保留原样本 GUID，补齐 Unity 生成的资产并纠正引用。再次导入无缺失告警，三处文件均无改写 |
| [基线检查](../../Tools/Verification/orbit-baseline.cjs) | 启用证据采集时在隔离前后检查资产、GUID、fileID 和图形设置。移除资产、错指主工程或重新生成 GUID 应停止。旧检出触发缺失检查，[三项测试](../../Tools/Verification/orbit-baseline.test.cjs)通过 |
| [Stages](Assets/Game/Features/Stages) 与字体资源 | 对照 Unity 导入结果补齐 8 个原 GUID 的导入器和 9 个 TMP 文件夹的元数据。补入同版 Editor 生成的场景模板设置与 [UPM 锁](Packages/packages-lock.json)。212 个 GUID 无重复 |
| 干净导入及本地联调 | 23 条变化减为 1 条。隔离 PlayMode 中仅 runInBackground 从 0 变 1，未写回仓库。严格门禁 .NET 222、Go 33、双进程联调、主工程 13 + 2、旗舰 53 和奖励跨进程 3 阶段通过 |
| [初始化目标](README.md#核对四端同步) | 四端新目标各 8 个本地包路径与 UPM 锁、包名一致，锁、平台检查通过。按文档补齐微信目标后验证 URP 引用。此项仅覆盖文件同步 |

清理前核对真实路径、占用及原始构建与验收记录。orbit-ide.TbkXzgHC 中 6 份历史分包备份按字节与完整导出逐项比对后移除。8f797c45 对应 previous.5PUzkstX、previous.TGviJtTO，63eca473 对应 previous.U0ayRCHV、previous.n7klzGvf，91bf6397 对应 previous.ZikEb6pu、previous.nCWDGjb5。保留各版完整导出、当前运行工程及复现记录。卷可用量（KiB）1509840 → 1766660，orbit-import.mxJibpmQ 清理临时包缓存及 bin、obj 后 2446728 → 2465932。

2026-12-27，按两端 fixed.log 和 final.log 核对成功退出的构建路径，再检查进程、打开文件和 Unity 锁。仅移除 orbit-il2cpp.JwnxJtwS 与 orbit-playercheck.sRAkJFtX 各自 wechat、douyin 副本中 Samples/OrbitMergeFlagship/Library 下的 Bee、BurstCache。保留开发者工具占用的 stage、OrbitIL2CPP-W、原始导出、日志和复现工程。卷可用量 1543348 → 2446276 KiB，增加约 882 MiB。

### 同版渲染复验 de2f2c3e

2026-12-27，`a760dae`。三端比对 (`ValidationEvidence/de2f2c3e/Compare.txt`, pruned)确认共同输入和 UPM 锁一致。开发者工具观察记录 (`ValidationEvidence/de2f2c3e/Runtime.txt`, pruned)仅覆盖开发包。先确认原运行目录与 7b694658 一致，再备份并替换变化的脚本和分包。重载后重新检查导出、运行目录、测试 AppID 和配置。渲染检查时两端均未改动域名校验。后续[补测 T/G](#抖音同库重启联调-de2f2c3e)，W/G 未复跑。Editor 联调见上表。

| 平台 | 预期和实际 |
| --- | --- |
| 抖音导出 (`ValidationEvidence/de2f2c3e/Douyin-summary.txt`, pruned) · 运行目录 (`ValidationEvidence/de2f2c3e/Douyin-runtime.json`, pruned) | 主目录 854532 字节。12 个非配置文件匹配。控制台确认新数据包 1aad6e5a85beab78，提示缺少 StreamingAssets 分包后继续加载。主场景恢复 105 分，1530 币。Lights Out 按 0、10 后全灭，下一关步数归零。两次振动回调成功，仅证明模拟器接口 |
| 微信导出 (`ValidationEvidence/de2f2c3e/WeChat-summary.txt`, pruned) · 运行目录 (`ValidationEvidence/de2f2c3e/WeChat-runtime.json`, pruned) | 主目录 1247790 字节。65 个非配置文件匹配，未独立确认内存中的包指纹。重新加载 OrbitWeChat 后显示原棋盘、105 分、1735 币。点一次 Lights Out 仍为 Loaded，P1 未通过。控制台有 worker 不支持错误，未确认关联 |

缓存清理按占用、锁、路径和验收摘要分别核查。保留开发者工具工程、备份、原始构建和日志，清理前后复核 T 13、W 66 个文件。卷可用量（KiB）在移除本版隔离工程 Bee 和副本 PackageCache 前后为 qkIucjAi 1185456 → 1947196、eRAHXli0 1125632 → 1611612。7b694658 仅移除 Bee，XGLwtaeh 1026400 → 1198032、UsvpMHUH 1193404 → 1361524。

### 抖音同库重启联调 de2f2c3e

2026-12-27，复用上节导出。Go 源码及依赖清单共 23 个输入与 Editor 基线 (`ValidationEvidence/de2f2c3e/Editor-inputs.json`, pruned)一致。按[本机 HTTPS 联调](README.md#本机-https-联调)运行，仅监听 127.0.0.1:49690，独立空库，开发鉴权。详见客户端、Network 和数据库记录 (`ValidationEvidence/de2f2c3e/Douyin-Go.txt`, pruned)。

[客户端时限](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs#L260)与[首次时限验证](#基线-eeb14372)相比，文件改动涉及 URL 解析和缺少服务地址时的返回，单次请求的截止和取消逻辑未变。本版隔离 unity.log 确认 Network_StalledLoopback_Timeout_And_Cancel_While_Paused 通过。抖音中，客户端结束等待后，开发者工具仍可显示 Pending。即使调用 Abort，也不能据此认定服务端未执行。会话迟到后的数据库读回见下表。

| 操作与源码 | 通过标准及结果 |
| --- | --- |
| Merge → Cloud Sync CAS，超时后先查会话及存档再重试。[HTTP 传输](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs) | **首连未通过**。客户端已报不可用，session 在 23.65 秒返回 200。空库从 0 会话变为 1，存档仍为 0。未见自动写入。手动重试登录和保存各 4 ms，v1。无凭据直连配置为 401。上述结论仅限首次鉴权超时，写入超时仍应先读回 |
| Live Ops → [Save Lab](Assets/Game/Bootstrap/SaveLab.cs) → Restore Board、[Race](Assets/Game/Bootstrap/CloudRace.cs)、Cloud Move | 重启前后均 Board matches v1，按 [OrbitBoardCheckpoint](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 解析为 76 字节、105 分、3 次合成。冲突 409 后合并到 v2，徽章掩码 7。C/D 本地拒写，无效证明 403，复读 Hot 0 Cold 2。迁移两次 200，旧写 409，库内 1 条迁移和 1 条游客停用记录 |
| Live Ops → [Config Lab](Assets/Game/Bootstrap/MeteorPolicy.cs) → V1、Fetch、Freeze、BFF 503，随后停服再 Fetch。同库以间隔 6 重启，Fetch、Thaw、Play | 503 与停服均保持 go-4 和 Drop 4。重试 200 后版本 go-6，冻结仍为 4。解冻后实玩 Meteor 从 6 降到 5。停服请求在重试成功时仍显示 Pending，未确认底层传输已取消。[Debug Lab](Assets/Game/Bootstrap/DebugLab.cs) → BFF 校时 200，显示 ServerAnchored |
| Debug Lab → [Order Lab](Assets/Game/Bootstrap/OrderLab.cs) → Catalog、DropAck、Reload、Recover 两次、Check Wallet、Mixed 三次 | 开发回执。确认丢失时 Pending 1、Ack 1。恢复后 Pending 0、Ack 2，钱包仍 500。混合奖励 7/0 → 7/4 → 7/4。服务端各一条订单和奖励，完整性检查通过。未涉及真实扣费、商店签名或广告播放 |

仅本轮抖音测试工程临时勾选忽略域名。结束恢复未勾选，重编译后核对开关和配置原始字节，本机登录再次被 21100 拒绝。服务已停，一次性私钥已删除。没有改微信设置。W/G 保留历史结果。首连延迟仍需结合[既有计时](#抖音本机连接计时)在受信域名与真机复测。

## 目标工程发布检查

2026-12-27，`9ab35bb`。按 [Samples 四端同步](README.md#核对四端同步)生成隔离目标，对实际目标运行 `doctor --release` 与 `lock --verify`。命令结果 (`ValidationEvidence/60979b4a/Doctor.txt`, pruned)和回归记录 (`ValidationEvidence/60979b4a/Regression.txt`, pruned)覆盖以下场景。

| 入口与复验方法 | 预期与实际 | 代码 |
| --- | --- | --- |
| 旧 Android 同步副本保留原样本的相对路径，两级目录变化使 8 个本地包不可用 | 修复前 0 模块，两条命令均退出 0。修复后均退出 1，逐包报错。在另一副本运行 `doctor --fix --release` 和 `lock --generate` 均失败，逐次比较 ProjectSettings/HCGF 内容未变 | [Doctor](../../Packages/com.hcgf.framework/Tools/ToolingCore/Doctor/ProjectDoctorEngine.cs)、[CLI](../../Tools/DotNet/HCGF.Cli/Program.cs) |
| 正确同步的 Android 目标，在隔离仓库临时移走微信适配包，随后恢复 | 缺包时 scan 仍成功，13 模块、25 提供者，两项检查均报该包缺失。恢复后锁通过。正常目标与 Samples 发布检查因模拟广告、内购失败，根工程通过 | [包校验与锁比对](../../Packages/com.hcgf.framework/Tools/ToolingCore/ProjectLockManifests.cs) |
| 运行 `Doctor_RejectsUnresolvedPackagesAndStaleCatalog`，分别破坏包名、模块源码和锁中四个字段 | 均按预期拒绝。升级先检查受管文件与本地包，允许新版本改变模块集合，在影子工程验证新锁。版本、冲突和回滚测试通过 | [回归用例](../../Tools/DotNet/Tests/HCGF.Tooling.Tests/Program.cs)、[升级](../../Packages/com.hcgf.framework/Tools/ToolingCore/Upgrade/FrameworkUpgradeEngine.cs) |

仅校验 manifest 声明的本地 HCGF 包及锁中记录的模块、提供者选择、依赖边与存档结构。锁未记录全部可选提供者，仍需核对目标平台清单和实际运行。Editor 输入 (`ValidationEvidence/60979b4a/Editor-inputs.json`, pruned)相对 7b694658 只有上述三份 ToolingCore 文件变化。CLI 和 .NET 用例另见提交。W/T 未重导，沿用[上轮运行记录](#同版存档复验-7b694658)及其限制。Android 仅验证工程文件，未构建原生包。

隔离 Editor 60979b4a (`ValidationEvidence/60979b4a/Editor.json`, pruned) 主工程 EditMode 13、PlayMode 2、Samples PlayMode 53 和跨进程奖励 3 阶段通过。Go 记录依次为 1|7|1、1|7|2、1|7|2（操作、宝石、会话）。严格门禁 .NET 222、Go 33 和双进程 BFF 通过。门禁编译期间更正了内部方法名和诊断文字，最终文件另用 Unity 的编译器以 netstandard2.1 和 -warnaserror 复编通过，后续 .NET 与 Editor 均使用最终文件。隔离导入报告 23 个变化路径，未回写主工程。

核实路径、Unity 锁、进程及打开文件后，仅清理本轮副本的 bin、obj 和复制的包缓存。卷可用量（KiB）在 orbit-doctor.Z6PjmIPT 为 2124216 → 2126224，在 orbit-doctorgates.EMkFqMJO 为 2048040 → 2067488。保留复现工程、日志、输入与最新小游戏导出。

## 存档确认与撤销

2026-12-27，框架 `3c29698`。输入清单 (`ValidationEvidence/7b694658/Editor-inputs.json`, pruned)与 36b0f8ef 相比，仅 [ShardedSaveService](../../Packages/com.hcgf.framework/Runtime/Save/ShardedSaveService.cs)、[GuestAccountMigrationService](../../Packages/com.hcgf.online/Runtime/CloudSave/GuestAccountMigrationService.cs) 和样本 PlayMode 测试变化。修复前后与门禁 (`ValidationEvidence/7b694658/Recovery.txt`, pruned)保留了原始缺陷、修复中发现的首写空档迁移问题及重跑记录。首次全量运行 Roslyn 抛出 MissingMethodException。相同代码设置 DOTNET_PROCESSOR_COUNT=2、DOTNET_TieredCompilation=0 重跑，严格检查、.NET 221、Go -race 33、双进程通过。编译器异常的根因未定。

| 步骤 | 通过标准 | 实测与范围 |
| --- | --- | --- |
| [小游戏桥测试](../../Tools/DotNet/Tests/HCGF.Engine.Tests/Program.cs) 先让写入落地再抛异常，剩余容量设为 0 后 Retry | 原帧相同即可确认，写入计数不增加。静默丢写不得解锁 | N 模拟通过。存储未知容量和小于编码容量的拒绝一并回归，未在设备上写满 |
| [运行时测试](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/Program.cs) 提交不确定时由另一实例推进序号，再由旧实例重试和回滚 | 拒绝旧实例，保留新值 88。正常撤销后重载不能出现已撤销领取记录 | N 通过。只覆盖已有更新的检测，不保证并发互斥 |
| [游客迁移](../../Tools/DotNet/Tests/HCGF.FitnessAndConsumers.Tests/Program.cs) 先让目标账号首次提交不确定并回滚，再迁入游客 777 币。重放不确定写入并注入清理失败 | 目标空帧不能阻挡迁入。失败保留源，成功后只保留目标 777 币 | N 本地存储和模拟传输通过。真实游客凭证、跨设备迁移仍待验 |
| [Samples 文件测试](README.md#确认丢失后的磁盘检查)。实写临时目录，注入确认丢失与空间不足，每步另开实例读回 | 首笔撤销序号 0，重新提交后零空间确认序号 1，无额外写入。第二笔撤销失败锁定，恢复可写后只留第一笔 | E (`ValidationEvidence/7b694658/Editor.json`, pruned) 通过。主工程 13+2、旗舰 53/53，含 Save Lab 面板操作。E/G 另跑补发三次启动，均为 1 笔 7 钻，会话 1→2→2 |

清理前核查进程、路径和锁，保留日志、失败复现和输入。卷可用量（KiB）在 orbit-recovery.paUqoBps 清理 14 个 bin、obj 前后为 3067328 → 3069976，orbit-recoverygates.vF49FTOh 清理包缓存和 bin、obj 前后为 2958384 → 2980224。

[W/T 已重导](#同版存档复验-7b694658)。W 待复验，T 内存流程通过。先走 [Save Lab](README.md#save-lab-存档恢复) → Unsure → Retry → Reload 核对分数。宿主层再用独立测试账号对比确认丢失与[静默丢写](#双槽故障注入)，核对真实写入次数、重启读回和无重复领取。内存按钮不能证明平台配额或持久性。

### 同版存档复验 7b694658

2026-12-27，从 `88b394b` 对应的已过门禁副本顺序导出。首次导入克隆 UPM 缓存，其余由 Unity 生成。三端输入与依赖一致 (`ValidationEvidence/7b694658/Compare.txt`, pruned)。对比 bf25b091，两个 SDK 的指纹和各自构建改动路径集合未变。平台选择为 HTTPS 回环端口 49690、开发身份、模拟广告和购买。

| 环境 | 原始导出与启动 | 实测边界 |
| --- | --- | --- |
| T 4.27.0.1 | 导出 (`ValidationEvidence/7b694658/Douyin-summary.txt`, pruned)主目录 854532 字节，运行副本 (`ValidationEvidence/7b694658/Douyin-runtime.json`, pruned) 12 个文件及测试 ID 匹配。控制台确认数据 7d3b7b71dff0220e、Wasm ea6a2457eed7ce40 | 105 分、1530 币、100 模拟钻石。Host Slots 17→18，Compile 后继续 18→19→20，剩余容量未知。另在内存实验 Upgrade → Unsure → +10 拒绝 → Retry → Reload，Seq 2、Score 20、Stars 1 |
| W Stable 2.01.2510280 | 导出 (`ValidationEvidence/7b694658/WeChat-summary.txt`, pruned)主目录 1247790 字节，运行副本 (`ValidationEvidence/7b694658/WeChat-runtime.json`, pruned) 65 个文件及测试 ID 匹配。重载后核对 OrbitWeChat 路径，控制台未取得实际运行哈希 | 105 分、1735 币、200 模拟钻石，仍见 worker not support。一次 Cloud Sync CAS 后保持 Loaded，库内会话和存档未增加。W/G 未通过，未再排查首触，不认定为网络失败 |

界面记录与 SQLite 汇总 (`ValidationEvidence/7b694658/Joint.txt`, pruned)。T 首次同步未确认结果。进入 Live Ops → Save Lab，依次点 Race 五次。[冲突演练](Assets/Game/Bootstrap/CloudRace.cs)显示旧版本冲突、重试拦截、合并至 v2 三徽章、拒写后热档 0 和归档 2。Cloud Move 显示游客 v0、会员 v1、重放成功、旧写入被拒。主盘同步 v1，Restore Board 在重编前后均显示匹配。全新本机库共 6 会话、4 身份、3 存档、1 迁移、1 条游客失效记录，完整性正常。未捕获逐请求日志，未验证真实账号、平台容量耗尽或确认丢失的宿主故障。

T 临时忽略域名后编译，结束取消、重编、重开详情核实。正常校验再同步出现 21100 域名拒绝。W 项目及私有校验原为关闭，保持不变。两端配置均与操作前逐字节一致。未启用 CLI 服务端口，已停服并移除临时私钥。

缓存清理前核实来源、构建成功日志、路径、锁、打开文件与进程。前后分别按对应基线检验 T 13 和 W 66 个原始文件。保留导出、运行目录、备份、数据库与日志。以下为各次卷可用量（KiB），受 APFS 共享块及同期写入影响。

- 本版 XGLwtaeh 的 PackageCache、Artifacts、BurstCache、WebGL il2cppOutput 和 GameAssembly，1733296 → 2537076。UsvpMHUH 同范围，1420760 → 1997600。
- bf25b091 的 dONuIsL3 和 tuh8VHzP 只清理 Library/Bee，1986540 → 2159572 和 2159116 → 2328684。

## 四端同步与目标工程

2026-12-27，代码 `9a959a0`。按[样本操作步骤](README.md#核对四端同步)调用 [TargetPlatformSyncEngine](../../Packages/com.hcgf.framework/Tools/ToolingCore/Platforms/TargetPlatformSyncEngine.cs)。四端指 Android、iOS、微信、抖音的工程配置。未导出 SDK 或运行新的 W/T 包，平台运行结论仍见各版记录。

| 步骤 | 合格条件 | 实测 |
| --- | --- | --- |
| 干净副本分别 sync、scan 与检查依赖 | 外部八包仍指向原位置，模块和提供者与源一致 | 前后对照 (`ValidationEvidence/36b0f8ef/Sync.txt`, pruned)。340ba3f 均报告成功但发现 0/0。修复后四端均为 13/30。抖音目标 Doctor 提示广告与购买为模拟 |
| 目标加入过期业务文件，再次同步，比较 manifest 哈希并运行 lock --verify 与 platform validate。另对原错误目标同步 | 清理过期业务文件，保护平台依赖。发现无效框架引用时先拒绝写入 | 四端均符合。Sync.txt 末段的四次 FAIL 是预期拒绝。样本干净检出未带 UPM 锁，路径含空格、已有自定义锁与失败前不写入由 [专项测试](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/Program.cs) 验证 |
| 干净副本执行严格门禁、Go 双进程及 Unity all | 未改动样本运行输入，确保编辑器能编译同步工具 | 输入 (`ValidationEvidence/36b0f8ef/Editor-inputs.json`, pruned)与 ce805c20 相比只变更三份 ToolingCore 源码，含此前升级修复。回归 (`ValidationEvidence/36b0f8ef/Regression.txt`, pruned) .NET 221、Go -race 33 和双进程通过。Editor (`ValidationEvidence/36b0f8ef/Editor.json`, pruned) 主工程 13+2、样本 52 和奖励三次启动通过 |
| 在微信新目标补齐 Assets/Packages、TMP、根 meta 与 ProjectSettings。仅在临时副本改 run_unity_tests.sh 的样本路径及包缓存来源，运行 sample | E 加载八包、检查 13 个模块、奖励跨进程仅到账一次 | 目标工程日志 (`ValidationEvidence/36b0f8ef/Target.txt`, pruned)已去掉临时根路径。52 项通过，三次启动均为 1 笔、7 钻，会话数 1→2→2。此衍生工程另测，未使用主样本指纹代替 |

两次验证结束后核对路径、锁与占用，只清理副本中的包缓存和 .NET bin、obj。卷可用量（KiB）在 orbit-syncgates.d6ojIk1t 清理前后为 3191836 → 3165916（期间目标工程运行），orbit-sync.OW6VVl25 为 3324852 → 3332252。克隆共享磁盘块，无法单独归因实际释放量。保留目标、旧引用复现与日志。

## 独立工程升级演练

2026-12-27，代码 `8d0ae17`。基线 a578da67 是升级后的**隔离测试副本**。输入清单 (`ValidationEvidence/a578da67/Editor-inputs.json`, pruned)相对 ce805c20 变更两处 ToolingCore 文件，另含用于验证保留业务修改的 OrbitMergeBoard.cs 注释和升级产生的锁历史。新增 .NET 测试不在该清单内。仓库中的样本锁、业务文件和本地包版本均未改动。

| 入口与步骤 | 合格条件 | 实际结果 |
| --- | --- | --- |
| [升级预演](README.md#核对独立工程升级)。保留原 1.0.0 本地包，尝试 1.1.0。另在临时副本分别移出组合选择、本地包描述、Android 配置 | 不应放行未安装的本地版本。缺失文件不能被重新生成的锁掩盖 | 修复前后 (`ValidationEvidence/a578da67/Upgrade.txt`, pruned)。之前可错误写入 1.1.0，锁中模块由 13 变成 0。修复后版本不符、受管文件和包描述缺失在写入前阻断。平台配置缺失在临时验证环节拒绝。项目内容均未变 |
| [CLI 升级与恢复](../../Docs/recipes/manage-modules-and-platforms.md#独立工程的升级与恢复)。仅将测试副本中旧锁版本模拟为 0.9.0，加入业务注释，执行 plan 和 apply 1.0.0，modules recover 后重放 | 相对引用和配置保持原样，模块、依赖及存档声明完整。恢复后内容一致 | 13 模块、18 依赖、11 存档声明、7 受管文件。相对原 1.0.0 锁仅新增一条迁移记录。恢复后 Assets、Packages、ProjectSettings 和 Sources 的 387 个文件路径与摘要均一致，再次升级结果相同。另用 [N 测试](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/Program.cs)验证自定义字段保留、备份时间排序和缺失清单拒绝 |
| E/G 用重放后的副本运行严格门禁、双进程回环及隔离 Unity all | 能编译和运行，重启后没有重复发奖 | 回归结果 (`ValidationEvidence/a578da67/Regression.txt`, pruned)和 Editor 清单 (`ValidationEvidence/a578da67/Editor.json`, pruned)。220 项 .NET、33 项 Go、宿主 13+2、Samples 52 通过，最终 1 笔、7 宝石、2 会话。Doctor 仍提示广告与购买使用开发模拟 |

本轮验证本地锁迁移与工具行为，未使用真实旧版包、用户生产数据或远程注册表。小游戏端不执行升级工具，未重跑 W/T。核对进程、路径和锁后清理 orbit-upgrade.isLMFv3E/src 的 .NET bin、obj，卷可用量 3146184 → 3148996 KiB。orbit-upgradecheck.C3Z8D2JK/src 清理两份 PackageCache 和临时 bin、obj，3440284 → 3461008 KiB。保留前后锁、失败工程和验证日志。

## 基线 ce805c20

2026-12-27，`9e6975b`。对比 Editor 输入 (`ValidationEvidence/ce805c20/Editor-inputs.json`, pruned)与 d9f1ae9b 仅建项引擎变化。另改 CLI、引擎测试及说明，不在此输入清单内。客户端和服务端运行代码不变。W/T 不执行建项，本次未重新导出或实测。Unity 向导使用同一引擎，未人工点击向导。

| 入口与步骤 | 合格标准 | 实测 |
| --- | --- | --- |
| [建项流程](../../Docs/recipes/manage-modules-and-platforms.md)，在不同临时目录选择 JSON、Luban、None。修改配置后用不同游戏 ID 再次初始化，另对 Samples 副本尝试建项 | 有模板时产生单一配置源，无模板或目标冲突时在写入前退出 | 修复前后 (`ValidationEvidence/ce805c20/Scaffold.txt`, pruned)。原版在外部空目录漏复制模板，在已有模板的工程覆盖配置及身份。修复后三种选择均通过锁检查，拒绝重建后 12 个和 938 个文件的路径及哈希均不变。缺失模板、批量导入冲突、非法参数已验 |
| 使用 Samples 包引用和四份平台配置新建 Casual 游戏，导表、创建 DailyBonus，修改 Presenter 后再次执行生成 | 导表无漂移、保留修改，识别尚缺的启动接线 | 8 个导表输出。归属、锁和平台检查通过。Doctor 零错误，提示缺 LifetimeScope。裸目录不含平台配置，Doctor 报四项错误。未生成可玩场景，未执行真实工程原地升级 |
| [在样本副本增加功能](README.md#在样本副本增加功能)，带 UI 和无 UI 各一次，运行隔离 PlayMode 并核对两条新增测试名称 | 生成 5 和 2 个文件，重复生成 0，两条操作号测试均通过 | 专项 54 项 (`ValidationEvidence/ce805c20/Scaffold.txt`, pruned)。在 98f2c7a 副本强制核对两条新增 XML 记录。9e6975b 再生成的 7 个文件逐字节相同。未手工绑定新窗口，也未验证新窗口实际交互 |
| 修复后执行严格门禁、双进程回环和原始工程 all | 正常回归不依赖额外功能文件 | 回归 (`ValidationEvidence/ce805c20/Regression.txt`, pruned)及 Editor 清单 (`ValidationEvidence/ce805c20/Editor.json`, pruned)。219 项 .NET、33 项 Go、宿主 13+2、Samples 52 通过，三进程恢复后发奖一笔、7 宝石、2 会话 |

磁盘记录（KiB）。核验锁、物理路径和占用后清理两个隔离副本 src 内的 PackageCache 及 .NET bin、obj。orbit-scaffold.yWa7nszb 可用量 3665384 → 3677804，orbit-create.dZS2xVm5 为 3642324 → 3663820。保留建项结果、失败样例与验证日志。

## 基线 d9f1ae9b

2026-12-27，`c9a42f3`。抖音 [导出检查](../../Tools/Verification/Douyin/check-export.cjs)曾放行引用旧分包的启动脚本。修复后按当前 TTSDK 样板核对静态配置。931 项输入 (`ValidationEvidence/d9f1ae9b/Editor-inputs.json`, pruned)与 bec5cb5a 相比只变更导出脚本、检查和测试。客户端、Go 与编译器未变。本轮没有重新构建小游戏或重启开发工具。

| 复验入口 | 预期 | 实际 |
| --- | --- | --- |
| T 离线，按[导出开发包](PlatformVerification.md#导出开发包)检查 bf25b091 构建副本，仅将 game.js 换成较早导出的启动脚本 | 文件内容与 Player 一致时，仍应识别错误引用 | 修复前后 (`ValidationEvidence/d9f1ae9b/Loader.txt`, pruned)。旧版返回 0，新版拒绝 wasmcode。另一历史临时副本的 Player 与分包不同，也被拒绝。新增 [9 项检查](../../Tools/Verification/Douyin/check-export.test.cjs)，导出相关 Node 测试共 47 项通过 |
| T 离线，恢复完整配套目录，指定测试 AppID 后检查开发包和非开发包 | 启动配置、WASM、数据文件、测试身份一致，主目录不超过 4 MiB | 开发包主目录 854532 字节，复核 12 文件清单 (`ValidationEvidence/bf25b091/Douyin-runtime.json`, pruned)一致。非开发包主目录 510538 字节，符号归档与分包报告 (`ValidationEvidence/7c6bb8f2/Douyin-stage-proof.json`, pruned)逐字节一致。未验证运行时缓存、正式签名与设备表现 |
| E/G 严格门禁、双进程回环和全部隔离 Unity 测试 | 无失败，重启不重复发奖 | 回归结果 (`ValidationEvidence/d9f1ae9b/Regression.txt`, pruned)及 Editor 清单 (`ValidationEvidence/d9f1ae9b/Editor.json`, pruned)。218 项 .NET、33 项 Go、宿主 13+2、Samples 52 和回环通过。三进程最终 1 笔、7 宝石、2 会话 |

核对实际路径、锁与进程占用后，仅清理 orbit-ttloader.aP786BiY/src 内两份 PackageCache 和 30 个 .NET bin、obj。卷可用量 3899048 → 3919308 KiB。保留故障复现副本与原始导出。

## 基线 bec5cb5a

2026-12-27。修复 `921f3ba`。从 Git 归档重新采集的 930 项输入 (`ValidationEvidence/bec5cb5a/Editor-inputs.json`, pruned)与实际运行副本逐字节一致。此前全量脚本会先重建 DLL，掩盖了直接检出的编译失败。复现与修复均采用隔离工程，先运行 Unity，再执行全量门禁。分析器指纹和差异 (`ValidationEvidence/bec5cb5a/Analyzer.txt`, pruned)与[开发者操作说明](../../Docs/runbooks/verification-and-ci.md)。

| 操作 | 合格条件 | 结果 |
| --- | --- | --- |
| E 在干净检出中直接运行 `./Tools/Scripts/run_unity_tests.sh sample`，检查 [DebugLab](Assets/Game/Bootstrap/DebugLab.cs) 的提供者列表依赖 | 能编译并进入 PlayMode | a2b7eb1 在第 238 行报 CS0117，随包 DLL 缺少 GetSelectedProviders 的生成逻辑。更新已跟踪的 Roslyn 分析器，GUID 不变。修复后运行 all (`ValidationEvidence/bec5cb5a/Regression.txt`, pruned)，宿主 13+2、独立样本 52 全部通过，三进程发奖最终 1/7/2。见 Editor 清单 (`ValidationEvidence/bec5cb5a/Editor.json`, pruned) |
| 从仓库根运行 `HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh` | 发现旧版时拒绝并保留原文件，一致时继续门禁 | 旧包退出 1，文件未变。另在阶段 1 隔离测试缺失 DLL 和变更源码，均拒绝，默认重建后通过。新版严格全量检查通过 218 项 .NET、33 项 Go |
| W/T 对比 bf25b091 导出目录内分析器与新提交，W 在已加载棋盘点 Cloud Sync CAS | 分析器字节相同。微信新库应有会话及云档 | 两份 DLL 均相同。未重新导出。W 实际操作 (`ValidationEvidence/bec5cb5a/WeChat.txt`, pruned)仍为 Loaded，开发工具 Network 标签也未切换，独立库无会话或云档。无法判定输入丢失位置，未通过。未改调试设置，未重跑首触专项。T 本轮只核文件 |

相对 ea6b97f2 实测输入仅验证脚本变化。相对 bf25b091 另有服务端、测试与脚本变化，历史客户端结果不包括后续服务端行为。核对路径、锁及占用后清理本轮 orbit-packagecheck.yAHheV32/src 下两份 PackageCache 和 30 个 .NET bin、obj，卷可用 4007060 → 4031036 KiB。保留原件、失败复现和日志。

## 基线 ea6b97f2

2026-12-27，bcdea76 修复跨账号合并时的订单编号冲突，e062d71 增加 Samples 联调。对比本轮 930 项输入 (`ValidationEvidence/ea6b97f2/Editor-inputs.json`, pruned)与 f1c817b5 (`ValidationEvidence/f1c817b5/Editor-inputs.json`, pruned)，变动为 Go 存储及测试、Samples PlayMode、隔离运行脚本。另更新 OpenAPI、双进程验证脚本和接入说明。游戏运行代码未变。T 复用 bf25b091 开发包 (`ValidationEvidence/bf25b091/Douyin-runtime.json`, pruned)，磁盘清单一致。W 未复测。

| 环境与操作 | 合格条件 | 结果 |
| --- | --- | --- |
| G [六种订单组合](../../Server/hcgf-bff/internal/httpapi/migration_orders_test.go)，分别让两端使用同号订单、交叉引用服务端单号、复用预下单键 | 不能合并会共用履约编号的订单，拒绝后保留双方数据。互不相关的编号不阻断 | 修复前后 (`ValidationEvidence/ea6b97f2/Migration.txt`, pruned)。此前三种冲突错误返回 200，预下单键冲突返回 500。现在四种均为 409，空客户端编号及不同用途的键通过 |
| G [双进程回环](../../Tools/Verification/orbit-bff.test.cjs)，两份不同云档和同编号独立付款，两个进程并发迁移后重启 | 两次 409，存档、订单、权益与钱包均保持原值。后续测试退款不影响另一方 | 验证结果 (`ValidationEvidence/ea6b97f2/Loopback.txt`, pruned)。两边各保留 100 宝石和免广告。仅在隔离实验中将游客迁至空白测试账号，沿用原迁移号重放成功，退款后新账号余额为零，原冲突目标仍有 100 和免广告 |
| E/G [LocalGoBff_MigrationPreservesConflictingOrders](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs)，两边用相同幂等键预下单再迁移 | 客户端收到 Rejected / VerificationFailed，双方均能查到自己的待支付单 | Unity (`ValidationEvidence/ea6b97f2/Editor.txt`, pruned)新旧迁移用例均通过，宿主 13+2、独立样本 52，三进程发奖最终 1/7/2。门禁 (`ValidationEvidence/ea6b97f2/Gates.txt`, pruned)通过 218 项 .NET 与 33 项 Go |
| T/G Live Ops → Save Lab → Cloud Move。临时空库首次写游客档时以测试触发器生成同幂等键、不同账号的两笔模拟待支付订单 | 拒绝后原档完整，无成功迁移或游客停用记录 | 抖音与只读查询 (`ValidationEvidence/ea6b97f2/Douyin.txt`, pruned)。前两次会话 23.46 秒、9.67 秒迟到。重试后存档 200，迁移 409，界面 verification_failed。各持一单，游客 v1，迁移和停用均为零 |
| T/G 备份后移除测试触发器，仅使模拟目标订单的键不再冲突。同一界面和账号对再点 Cloud Move | 原迁移编号可重试，重放不重复转移，旧端写入拒绝 | 恢复记录 (`ValidationEvidence/ea6b97f2/Douyin.txt`, pruned)。迁移 200/200，旧写 409，双方读回 200/200。游客 v0、目标 v1。两单归目标，迁移和停用各一条 |
| G 升级前按[商业接入说明](../../Docs/modules/monetization-sdk.md#订单与撤销编号兼容性)查历史订单，并运行[内存样例](../../Tools/Verification/orbit-order-collisions.test.sql) | 同账号不同订单共用编号时列出所有相关行，跨账号重号不误报，快照保持不变 | 只读检查 (`ValidationEvidence/ea6b97f2/OrderAudit.txt`, pruned)。复用上面两份开发库快照，拒绝与恢复状态均无账号内冲突。独立副本注入同号和交叉引用，均只命中预期两行。未检查正式库 |

本次空间清理明细 (`ValidationEvidence/ea6b97f2/Cleanup.txt`, pruned)。只删除 25 份无占用的历史本地测试服务程序，卷可用量从 3231892 增至 4044312 KiB，保留最新程序、诊断副本、所有数据库和证据。

仅开发身份和模拟订单。正式账本冲突必须[先对账](../../Docs/modules/monetization-sdk.md#游客迁移后的交易恢复)，不能照搬测试数据调整或改绑玩家。抖音项目临时豁免从关到开，结束后关闭、复核并重编，配置与备份一致。已停服并移除测试私钥。确认进程退出且无占用后，清理 orbit-movekeys.PLokHgX6/src 的两个 PackageCache 副本和 .NET bin、obj。保留构建、日志和冲突前后证据。卷可用量 3203464 → 3220656 KiB，净增 17192 KiB。

## 基线 f1c817b5

2026-12-27，0aab375。旧 BFF 接受 Unity 无法解析的撤销号和客户端订单号。退款列表遇到这类记录时，[同步服务](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs)可能中途退出，影响同一玩家后续退款。现按[编号兼容性说明](../../Docs/modules/monetization-sdk.md#订单与撤销编号兼容性)在写入前拒绝不兼容编号，保留旧客户端未填订单号的路径。已入库的历史记录需单独检查。

对比本轮输入 (`ValidationEvidence/f1c817b5/Editor-inputs.json`, pruned)与 1f1fdf61 (`ValidationEvidence/1f1fdf61/Editor-inputs.json`, pruned)，929 项中变更或新增三项，分别为 Go 存储、Go HTTP 测试和 Unity 隔离脚本。OpenAPI 与只读 SQL 独立核查。T 复用 bf25b091 开发包 (`ValidationEvidence/bf25b091/Douyin-runtime.json`, pruned)，清单一致。W 未复测。

| 环境与步骤 | 合格标准 | 实际结果 |
| --- | --- | --- |
| G [TestRefundOperationKeys](../../Server/hcgf-bff/internal/httpapi/refund_keys_test.go)，验单与退款各提交非法字符及超长编号 | HTTP 400，余额和撤销记录不变。153 位订单和 160 位事件可用，重试不多扣 | 修复前后 (`ValidationEvidence/f1c817b5/Refund.txt`, pruned)。改前不合法编号仍返回 200 并改变状态。改后通过，含空格、换行、非 ASCII、内嵌零字符和长度上限 |
| G [只读查询](../../Tools/Verification/orbit-refund-keys.sql)，历史开发库独立备份及八组人工构造数据 | 定位不兼容记录，文件不变 | 检查结果 (`ValidationEvidence/f1c817b5/Refund.txt`, pruned)。历史两单一撤销未发现异常。单独副本命中超长、非法字符、非 ASCII、空白、内嵌零字符和空撤销号，边界及旧版空订单号未误报。未检查生产库 |
| E/G [隔离脚本](../../Tools/Scripts/run_unity_tests.sh)运行 all，Order Lab 模拟礼包退款前先发送非法键 | 两次 400，订单仍 PAID。合法退款在服务异常恢复后可同步，重放不损害复购 | Unity (`ValidationEvidence/f1c817b5/Editor.txt`, pruned)宿主 13+2，独立样本 51，跨进程奖励最终 1/7/2。离线门禁 (`ValidationEvidence/f1c817b5/Gates.txt`, pruned)通过 218 项 .NET 和 32 项 Go，双进程联调 (`ValidationEvidence/f1c817b5/Loopback.txt`, pruned)通过 |
| T/G [Order Lab](README.md#order-lab-验单与补单) → Catalog、Bundle。服务端发送两次非法退款，再 Sync Refunds 和 Check Wallet | 不产生退款，不改变钱包 | 界面、网络和数据库 (`ValidationEvidence/f1c817b5/Douyin.txt`, pruned)。首次目录迟到 17.74 秒，重试成功。斜杠和 161 位编号均 400，PAID、Rows 0、Bundle True、2000/50 |
| T/G 发送 160 位编号，同号和异号重放，Sync Refunds → Reload → 再同步 → 再购再同步 | 只撤销第一单，重复事件不扣第二单 | 同次记录 (`ValidationEvidence/f1c817b5/Douyin.txt`, pruned)。三次 200，仅首次 newlyRevoked。同步后 0/0，Rows 1、Handled 1。复购后仍只处理一次，权益有效，2000/50。数据库两条事件指向同一退款单，另一单 PAID，完整性正常 |

开发商店和本机管理回调不覆盖真实支付。抖音临时豁免从关到开，结束后关闭、复核并重编，配置逐字节一致。已停服并移除临时密钥。确认进程退出且无占用后，清理 orbit-refundid.p6FdKEfh/src 的两个 PackageCache 副本和 .NET 项目 bin、obj。保留证据、测试库及构建。卷可用量 3362104 → 3382320 KiB，净增 20216 KiB。

## 基线 1f1fdf61

2026-12-27，506b093 固定 BFF 实例环境，f02160d 增加活动资格演练。对比本版 928 项输入 (`ValidationEvidence/1f1fdf61/Editor-inputs.json`, pruned)与 bf25b091 (`ValidationEvidence/bf25b091/Editor-inputs.json`, pruned)，七个差异全部在 Go 后端及测试。E/G 全量复跑，T 使用上版 IL2CPP 开发包连接新版服务，重新核对运行清单 (`ValidationEvidence/bf25b091/Douyin-runtime.json`, pruned)一致。W 未重跑，旧包云同步未触发的结论保留。

| 环境、入口与代码 | 通过标准 | 结果与证据 |
| --- | --- | --- |
| G [同一存储实例重复创建路由](../../Server/hcgf-bff/internal/httpapi/router_mode_test.go)，内存与持久库各验两个方向 | 同模式可复用。跨模式在注册接口前拒绝。原正式模式缺验证器时不发奖、不入账 | 修复前后 (`ValidationEvidence/1f1fdf61/Router.txt`, pruned)。此前两个接口返回 200 且钱包变化。现在配置冲突在构造期 panic，测试捕获后确认原正式路由验单和发奖均为 501，原开发路由仍为 200。仅涉及同一实例混用环境，参考程序单路由启动未观察到此误配 |
| G [Order Lab 服务端资格演练](README.md#order-lab-验单与补单)，参照 [HTTPS 示例](../../Server/hcgf-bff/internal/httpapi/reward_eligibility_test.go) | 一份资格只对应一个操作号。换凭据、重启后不可重复入账 | 真实回环 HTTPS、模拟资格 (`ValidationEvidence/1f1fdf61/Router.txt`, pruned)。缺证明、错玩家、来源、额外奖励均 403。首次 200，换号 403，重启后换凭据换号仍为 403。原号 200 不再发奖，原号改来源 409，钱包 7/0。生产验证器须自行接入，开发模式默认不执行此资格策略 |
| G 运行 [orbit-bff.test.cjs](../../Tools/Verification/orbit-bff.test.cjs) | 进程隔离、重启一致，竞争只入账一次 | 双进程 (`ValidationEvidence/1f1fdf61/Loopback.txt`, pruned)通过。包括 64 次存档竞争、16 对迁移、16 次并发奖励及订单和退款 |
| E/G 隔离执行 verify_all.sh 和 run_unity_tests.sh all | 所有门禁通过，三次游戏启动后奖励仍一份 | 门禁 (`ValidationEvidence/1f1fdf61/Gates.txt`, pruned)通过 218 项 .NET、31 项 Go。Unity (`ValidationEvidence/1f1fdf61/Editor.txt`, pruned)通过宿主 13+2、样本 51。操作数、宝石和会话从 1/7/1 到 1/7/2，再次启动仍为 1/7/2 |
| T/G Live Ops → Config Lab → V1 → BFF 503 → Fetch → Undo | 超时和 503 保值，正常请求可应用、撤销 | 抖音记录 (`ValidationEvidence/1f1fdf61/Douyin.txt`, pruned)。首次会话 18.63 秒迟到，重试会话 1.89 秒。503 后仍为 Drop 3，200 后为 4，撤销回 3。首连延迟风险保留 |
| T/G Debug Lab → Order Lab → Catalog、DropAck、Reload、Recover、Replay、Check Wallet，再 Mixed、Reload、Mixed | 开发回执和混合奖励各入账一次 | 界面和 SQLite (`ValidationEvidence/1f1fdf61/Douyin.txt`, pruned)。两次验单均 200，Pending 1→0，Ack 1→2，单张测试订单 500。两次履约均 200，权威奖励一份 7，本地星 0→4。开发身份和模拟商店，未验证真实渠道 |

抖音本机调试豁免从关到开，联调后关闭、重开详情确认并重编，配置与备份一致。已停止服务并删除临时私钥。确认测试进程退出且无占用后，只清理 orbit-router.DeGmxrNW/src 两个 PackageCache 副本以及该副本 .NET 项目的 bin、obj。日志、结果、测试库与构建保留。卷可用量 3656564 → 3675288 KiB，净增 18724 KiB。

## 基线 bf25b091

2026-12-27，代码 86e11f4。持久化 BFF 在迁移和监听前核对数据库环境。对比 Editor 输入 (`ValidationEvidence/bf25b091/Editor-inputs.json`, pruned)与 8ca6888f (`ValidationEvidence/8ca6888f/Editor-inputs.json`, pruned)，仅 Go 入口、SQLite 存储和新增的环境测试变化，共 926 项。第一轮重启专项中，T 复用 f0e2ad0c 开发包 (`ValidationEvidence/f0e2ad0c/Douyin-runtime.json`, pruned)，W 未复验。入口见[样本本机联调](README.md#连接本机-go-bff)，升级步骤见[持久库环境隔离](../../Docs/modules/save-and-data.md#go-持久库环境隔离)。

| 操作 | 预期与实测 |
| --- | --- |
| G 在仓库根运行 [node --test Tools/Verification/orbit-bff.test.cjs](../../Tools/Verification/orbit-bff.test.cjs)。创建订单，停止开发服务，关闭开发身份后尝试用原库启动。另建正式模式库反向测试 | 修复前后 (`ValidationEvidence/bf25b091/Isolation.txt`, pruned)。改前错误模式开始监听，改后两个方向均在监听前退出。同模式重启保留会话、存档、钱包和权益。隔离正式模式库未接身份验证器，登录返回 501 |
| G [独立存储回归](../../Server/hcgf-bff/internal/store/environment_test.go) 开启竞态检测重复 20 轮 | 两种环境的旧库声明、文件改名、无关库拒绝、首次并发绑定均通过。允许 SQLite 忙时启动失败，重试只能有一种模式打开 |
| G 只读备份 上轮抖音订单库 (`ValidationEvidence/8ca6888f/Douyin.txt`, pruned)，在副本上演练旧版升级 | 升级记录 (`ValidationEvidence/bf25b091/Upgrade.txt`, pruned)。无声明和错误声明均失败。按原开发模式声明后成功，错误环境即使声明也不能改绑。同模式去掉声明可重启。订单、钱包、撤销记录、会话和权益五表摘要相同，开发回执仍 PAID，推送订单仍 REFUNDED，500 宝石、一次撤销 |
| T/G 新建开发库，Cloud Sync CAS → Live Ops → Save Lab → Restore Board → 返回主盘同步 | 首次鉴权 23.47 秒才 200，客户端先显示 network_unavailable。恢复读取返回无档，本地 105 分、1530 币未变。同步成功写入 v1。首连延迟未关闭 |
| T/G 停服，以正式模式指向该测试库，确认退出后按原模式重启。Restore Board → 同步 → Restore Board | 库与进程记录 (`ValidationEvidence/bf25b091/Douyin.txt`, pruned)。正式模式拒绝启动，存档版本、内容、更新时间摘要不变。开发模式重启后原会话显示 Board matches v1，Cloud synced v2，再读 Board matches v2。库内仅一份 HotProgress v2，两个会话，完整性检查正常 |
| E/G 隔离副本运行 verify_all.sh 和 run_unity_tests.sh all | 门禁 (`ValidationEvidence/bf25b091/Gates.txt`, pruned)通过 218 项 .NET、29 项 Go。Unity (`ValidationEvidence/bf25b091/Editor.txt`, pruned)通过宿主 13+2、样本 51、三进程发奖恢复。最终操作数、宝石和会话为 1/7/2 |

该保护由参考启动程序使用。旧版服务和低层存储构造函数不会自动核对环境。旧库必须先核实来源并备份，不能仅凭声明把测试记录作为真实资产。开发鉴权与本机 HTTPS 不覆盖正式账号或支付。抖音测试项目域名校验恢复后重编译，配置与备份逐字节相同。已停服并移除临时私钥。

核对成功日志、路径及进程占用后仅移除 orbit-dbmode.ZmOSPEt6/src 的两个 Library/PackageCache、Codegen 和对应测试的 bin、obj。保留日志、临时库与备份。卷可用量 3558992 → 3572960 KiB，净增 13968 KiB。

### 同版开发包 bf25b091

2026-12-27，沿用上表 E/G 门禁，重新导出 W/T。比对 E、W、T 输入和依赖 (`ValidationEvidence/bf25b091/Compare.txt`, pruned)一致。W 导出 (`ValidationEvidence/bf25b091/WeChat-summary.txt`, pruned)和 T 导出 (`ValidationEvidence/bf25b091/Douyin-summary.txt`, pruned)排除分包后的主目录分别为 1,247,790 和 854,532 字节。测试 AppID 匹配，W 65 个文件 (`ValidationEvidence/bf25b091/WeChat-runtime.json`, pruned)与 T 12 个文件 (`ValidationEvidence/bf25b091/Douyin-runtime.json`, pruned)均与导出内容一致，排除项目配置。此处只核对磁盘文件。

操作记录和 SQLite 只读结果 (`ValidationEvidence/bf25b091/Joint.txt`, pruned)来自独立开发库和本机 HTTPS。以下为本次实际范围。未重跑的配置故障、停服重启、真实渠道和其余玩法仍按各自版本评估。

| 环境与步骤 | 应观察到 | 实际结果 |
| --- | --- | --- |
| T 主盘 Cloud Sync CAS，超时后人工重试，Live Ops → Save Lab → Restore Board | 能安全重试并读回原盘 | 首次 session 在 22.73 秒返回 200，界面已报 network_unavailable。重试 session 4 ms、save 3 ms，读回 v1 |
| T Save Lab → Race 五步，Cloud Move | 冲突不覆盖，拒写后内容完整，迁移只生效一次 | 409 阻止旧版重写，合并 v2 三徽章。无效证明 403 后 Hot 0、Cold 2。迁移 200/200，旧写 409，读回 200，库内一条迁移 |
| T Debug Lab → BFF，Order Lab → Catalog、DropAck、Reload、Recover、Check Wallet、Replay | 服务端校时，开发订单只入账一次 | ServerAnchored。补单 Pending 1→0，Ack 1→2。重放超时，14.30 秒后验单 200。重载恢复，钱包仍为 0/500，库内仅一张开发订单。真实商店未验 |
| T Mixed → Reload → Mixed，另进 Vault → Sync → Free 1st → Reload | 远端只发一次，本地补齐，模拟体力按顺序扣除 | 远端 7 不变，星 0→4，库内一条奖励。模拟体力 3/2→1/2，Seq 3 |
| W 普通编译，重开 OrbitWeChat，主盘 Cloud Sync CAS | 加载新包、恢复主盘，成功时新增会话及存档 | 首次请求旧 WASM 失败。Project → Open Recent Project 重开后显示 Loaded，105 分、1735 币、200 模拟宝石。仍有 worker not support。未从控制台取得运行哈希。点击一次同步后仍为 Loaded，库内六个会话和三条存档均无新增。W/G 未通过，不能定位为网络错误 |

T 项目临时忽略域名，测试后取消、重开详情核对并重编。W 测试工程原有项目和私有 urlCheck 均为 false，未改动。结束后配置与备份及运行清单均逐字节一致，已停服并移除测试私钥。正式包仍须核验域名与证书。

清理前逐项核对临时路径、导出证据、锁和进程占用。保留构建、运行工程、日志及复现材料。以下为卷可用量（KiB），构建期间有其他写入。

- 6c29a99f 的 w3w1D6Ne、d97Dw0TZ，eeb14372 的 qdS0rdYV、B2390CbK 清理 Bee 和 BurstCache，9fd81c31 的 egkXTtKh 仅清理 BurstCache。3573564 → 4506848。
- 本版 orbit-douyin.dONuIsL3 和 orbit-wechat.tuh8VHzP 只清理 Library 下 WebGL 的 il2cppOutput、GameAssembly 及 Artifacts、PackageCache、BurstCache。分别为 1501512 → 3957064、1069276 → 3299116。
- f0e2ad0c 的 orbit-wechat.QcvOIFxA、orbit-douyin.LVkDF8jJ 核对 66 和 13 个导出文件后清理 Bee 和 BurstCache。3283976 → 3779980。

## 基线 8ca6888f

2026-12-27，02239b4。Editor 输入 (`ValidationEvidence/8ca6888f/Editor-inputs.json`, pruned)与 25e42b20 (`ValidationEvidence/25e42b20/Editor-inputs.json`, pruned) 的 925 项中仅 [SQLite 存储](../../Server/hcgf-bff/internal/store/sqlite_store.go)变化。沿用 f0e2ad0c 抖音客户端 (`ValidationEvidence/f0e2ad0c/Douyin-runtime.json`, pruned)。本轮实测 E/G、T/G，W 未复测，未形成新的统一三端验收。

两个 Go 进程共用同一 WAL 库。改前分别让一个接口并发、其他步骤顺序执行，验单、预订、推送、退款均出现 HTTP 500。修复后四条路径先取得写锁再判断状态，验单在外部验证后重新核对回执绑定。参见[订单写入与重放](../../Docs/modules/monetization-sdk.md#多进程订单重放)。

| 环境和入口 | 预期与实测 |
| --- | --- |
| G 从仓库根运行 [node --test Tools/Verification/orbit-bff.test.cjs](../../Tools/Verification/orbit-bff.test.cjs) | 修复前后 (`ValidationEvidence/8ca6888f/Replay.txt`, pruned)。五个独立库共 80 笔开发回执、80 笔推送订单。相同请求返回同一订单，100 宝石只发一次。两个退款请求只有一个首次撤销。重启后查单仍为 REFUNDED，迟到推送不还原权益，两处权益视图一致，钱包为 0 |
| G 同一账号跨渠道预订免广告包，推送与退款并发 | 另 80 组均为一笔成功、一笔 409 order_pending。按先后顺序核对 CANCELLED 或 REFUNDED，迟到推送后无残留余额和权益。未分别统计两种时序次数 |
| E/G 隔离运行两个门禁脚本 | 离线门禁 (`ValidationEvidence/8ca6888f/Gates.txt`, pruned)通过 218 项 .NET 和 26 项 Go。Unity (`ValidationEvidence/8ca6888f/Editor.txt`, pruned)宿主 13+2，样本 51，含 OrderLab 回执绑定与丢失确认、迁移后旧账号商业写入拒绝。三进程发奖最终 1/7/2 |
| T/G Live Ops → Debug Lab → [Order Lab](Assets/Game/Bootstrap/OrderLab.cs) → Catalog → TT | 预期目录和鉴权正常，首次均未达到。客户端提示不可用，Network 中 catalog 和 session 分别在 23.05 秒和 12.47 秒后 200。未发奖。重试目录 199 ms，3 件商品，重试鉴权 5 ms |
| T/G TT 重试并再点一次 → Poll，两个本机服务对同一开发订单各模拟一次推送 → Reload → Poll 两次 → Check Wallet | 预订两次为同一订单，Pending 1，推送前为 0。两次推送均返回 PAID，数据库只有一笔。轮询后 Pending 0，客户端与服务端均为 500 |
| T/G DropAck → Reload → Recover → Check Wallet | 第二笔开发回执模拟丢确认，Pending 1、Ack 1。恢复后 Pending 0、Ack 2，钱包 1000 Match |
| T/G 只对第一笔同时发两次相同退款，再发两次迟到推送。Check Wallet → Sync Refunds → Reload → Sync Refunds → Recover → Poll → Replay → Check Wallet | 两次退款均 200，首次标志一真一假，迟到推送均返回 REFUNDED。同步前 500 Mismatch，同步后客户端从 1000 扣至 500。再同步仍为 Rows 1 Handled 1，Poll Refunded，重放后 500 Match。数据库核对 (`ValidationEvidence/8ca6888f/Douyin.txt`, pruned)同一账号两笔订单，只有推送订单被撤销，开发回执仍 PAID，完整性检查正常 |

[样本说明](README.md#order-lab-验单与补单)。实际运行抖音开发者工具和 HTTPS 回环，身份、回执和回调为开发模拟。回调密钥只在本地测试服务和测试驱动中使用。未验证平台扣费、正式签名、可信域名、真机或多机数据库。[首连迟到分段计时](#抖音本机连接计时)见下文。仅本项目临时打开调试豁免，结束后恢复未勾选并重新编译，配置与原备份逐字节一致。两进程均已停止，一次性私钥和回调密钥已删除。

核实临时路径、已完成日志及进程占用后，清理 orbit-order-cas.bBgUoVvO/src 中两份 Library/PackageCache、HCGF.Codegen 及其测试工程的 bin、obj。保留源码、日志、数据库和导出工程。卷可用空间 3498548 → 3517464 KiB，净增 18916 KiB。

### 抖音本机连接计时

2026-12-27。时间线、直连对照与数据库 (`ValidationEvidence/8ca6888f/DouyinTiming.txt`, pruned)。本次只判定本机观测到的等待阶段。**目录和鉴权均超时，重试通过**。两次请求相隔约 14 秒，Go 却几乎同时接到两条连接。由此推断主要等待发生在 Go 接入前。无法仅凭这次记录区分宿主排队、代理、开发工具网络实现或系统网络栈。没有证据说明真机或正式域名存在相同延迟。

| UTC 时间 | 开发者工具或对照操作 | 服务端记录 |
| --- | --- | --- |
| 02:02:08、02:02:41 | 首次操作前和首个请求等待期间，curl 只信任临时证书、直连同一目录，分别 2.652、2.398 ms 返回 200 | 两次都能及时接入，目录处理 161、66 µs |
| 02:02:33–02:02:47 | Order Lab → Catalog 报 network_unavailable，Check Wallet 报不可用。Timing 分别为 Stalled 23.05 秒和 8.92 秒，第二笔排队起点比第一笔晚 14.13 秒 | 这期间只有直连对照进入 Go |
| 02:02:56 | 两笔均迟到返回 200 | 两个 StateNew 时间相差 75 µs，随后才记录 ClientHello。目录、登录处理分别为 22、654 µs。此处处理时间不含响应传输 |
| 02:03:03–02:03:05 | 重新点 Catalog 和 Check Wallet，目录和登录各 3 ms。商品数 3，钱包 0/0 Match | 复用连接，目录、登录处理分别为 29、679 µs。库中同一账号 2 条会话，订单、钱包行数均为 0 |

复验时在 [Go 启动入口](../../Server/hcgf-bff/cmd/hcgf-bff/main.go) 的临时副本中，给 http.Server.ConnState 记录 StateNew、Active、Idle 和 Closed，用 tls.Config.GetConfigForClient 记录 ClientHello 并返回 nil、nil 以保留原配置。在 router.ServeHTTP 前后记录白名单路径和耗时，不记录正文、请求头和身份。使用独立空库、回环 HTTPS、开发身份和同机 UTC 时间。抖音编译后从 Live Ops → Debug Lab → Order Lab 操作，记录点击起止与 Network Timing。首个请求仍等待时直连同一端点作对照。此处只为诊断增加临时计时，未改交付服务或延长客户端期限。

本次 微信 (`ValidationEvidence/f0e2ad0c/WeChat-runtime.json`, pruned) 65 个和抖音 (`ValidationEvidence/f0e2ad0c/Douyin-runtime.json`, pruned) 12 个运行文件在操作前后均重新核对，结果与归档一致。抖音项目调试豁免已取消，重新编译后配置与原件一致。服务已停，私钥已移除。微信现有会话点击 Samples 后仍在主盘，未执行本轮订单联调，未继续自动化排查。两端客户端来自 f0e2ad0c，服务端使用 02239b4 的临时计时副本，不能据此关闭统一版本验收。

正式复验需启用域名校验、受信证书和正式授权测试域名。对照开发者工具及两种真机系统，冷启动与停服恢复均须在客户端期限内完成。迟到写入应先核对远端版本和内容，重试不得重复发放或覆盖其他进度。

## 基线 25e42b20

2026-12-27，d5f8662。对比 Editor 输入 (`ValidationEvidence/25e42b20/Editor-inputs.json`, pruned)和 f0e2ad0c (`ValidationEvidence/f0e2ad0c/Editor-inputs.json`, pruned)，925 项中仅 [SQLite 存储](../../Server/hcgf-bff/internal/store/sqlite_store.go)变化。客户端未改。抖音复用 f0e2ad0c 导出，微信本轮未操作，三端统一基线仍待验。

| 复验方法 | 通过标准与实测 |
| --- | --- |
| G 在仓库根执行 `node --test Tools/Verification/orbit-bff.test.cjs`。两个进程共享临时 SQLite，使用同一编号并发迁移同一游客 | 修复前后 (`ValidationEvidence/25e42b20/Replay.txt`, pruned)。改前一个请求返回 500。改为在事务内先按迁移编号条件写入，避免先读后写升级旧快照。五轮独立库，每轮 16 对请求都返回 200。更换目标或旧游客续写返回 409。被拒的新编号可由正确目标使用。重启重放后目标存档 v1、钱包 7/4，源 v0、钱包 0/0 |
| G 单独故障注入。临时库预置游客存档和奖励，执行 `CREATE TRIGGER reject_last BEFORE INSERT ON migrated_guests BEGIN SELECT RAISE(ABORT,'fixture'); END`，迁移后删除触发器，由另一进程复用原编号再试 | 预期失败时不留部分迁移。实测 500，guest_migrations、migrated_guests、cloud_saves_v2、wallets、authoritative_rewards 逐行与操作前一致。重试 200，服务重启再重放，五表不变。此项为独立实验，未把触发器写入发布库或常规测试 |
| E/G 隔离运行 verify_all.sh 与 run_unity_tests.sh all | 离线门禁 (`ValidationEvidence/25e42b20/Gates.txt`, pruned)通过 218 项 .NET、26 项 Go。Editor (`ValidationEvidence/25e42b20/Editor.txt`, pruned)宿主 13+2、样本 51、发奖三进程通过，包含迁移重放、账号隔离和旧游客商业操作拒绝 |
| T/G 在 [Save Lab](Assets/Game/Bootstrap/SaveLab.cs) 选择 Cloud Move，首次失败后等鉴权返回，再点两次 | 控制台显示 DouyinMiniGame，WASM 65c0f60de4d229fd、数据 6dfa2bf0e5836e42 与导入清单 (`ValidationEvidence/f0e2ad0c/Douyin-runtime.json`, pruned)对应。首次提示 BFF guest write failed，Network 仅见 session，23.70 秒后 200，Timing 显示 Stalled 23.70 秒。重试鉴权 3 ms、写入 4 ms。两轮均见迁移及重放 200、旧写入 409、两次读取 200。界面均显示 guest v0, member v1, replay OK, stale blocked。数据库 (`ValidationEvidence/25e42b20/Douyin.txt`, pruned)仅一条迁移、一条退休记录、一份目标 HotProgress v1，载荷与样本相符 |

仅限开发身份和本机 HTTPS。抖音本项目临时忽略域名校验，结束后恢复未勾选并重新编译，项目配置与备份逐字节一致。已停止服务并移除一次性私钥。首登延迟仍未解决，Stalled 分类不能单独确定根因。未验证正式域名、平台身份、真机或多机部署。

磁盘记录（KiB）。逐项比对历史 Editor 输入归档、成功日志、物理路径和进程占用，仅清理下列副本 Tools/DotNet 下的 bin、obj。卷可用量 3806204 → 3848572，净增 42368。另清理本轮 orbit-migrate-cas.00fn6oZz/src 的两份 Library/PackageCache，3637520 → 3649156，净增 11636。共享块和同期写入影响实际空间。保留所有验证日志、源码、运行工程和导出包。

| 历史临时副本（/private/tmp 下） | 对应输入 |
| --- | --- |
| orbit-move.uI0qyjDx/final/pass、orbit-buffer.lYwGdWXE/fixed | c7fd8ed4、dc50e133 |
| orbit-consent.erYd1bZz/prompt/pass 和 prompt/config-check | 0e55b016 |
| orbit-pool.wZwM0rrc/pass、orbit-headers.FQJJjkyy/src | fd11fbb1、9fd81c31 |
| orbit-deadline.1IbYcp6C/src、orbit-adguard.RQmCRoNW/src | eeb14372、64e36d5f |

## 基线 f0e2ad0c

2026-12-27，代码 472fd62。三端比较 (`ValidationEvidence/f0e2ad0c/Compare.txt`, pruned)确认 925 项输入及依赖锁一致。与 6c29a99f 相比只变更六个样本脚本及测试文件，框架与 Go 未改。离线门禁 (`ValidationEvidence/f0e2ad0c/Gates-summary.txt`, pruned)通过 218 项 .NET 和 26 项 Go 测试。Unity 隔离运行 (`ValidationEvidence/f0e2ad0c/Editor-summary.txt`, pruned)通过宿主 13+2、样本 51 和三次独立进程发奖验证，最终操作数、钻石、会话为 1/7/2。包含本机 Go 测试及 Vault 回拨、扣回、过期和切号用例。小游戏本轮只测本地功能，联网沿用[前版记录](#基线-6c29a99f)。

[操作说明](README.md#vault-双账本与离线恢复)与[组合根实现](Assets/Game/Bootstrap/VaultLab.cs)。切换 PlayerSessionService 后按会话重新加载同一内存存储中的独立账本。时间由按钮推进，余额按免费/模拟付费列出。不验证真实登录、进程退出后持久化或远端付费资产。

| 抖音开发者工具操作 | 预期 | 实际界面读数 |
| --- | --- | --- |
| Samples → Store → Economy，A 扣免费、领钥匙、加 30 秒 | 只改 A | 从 300 秒 3/2 到 330 秒 1/2，钥匙 1，Seq 3 |
| 切 B，Paid only，加 30 秒，Sync，Audit | B 从切入时开始计时，未满一分钟 | 初始 3/2、钥匙 0、Seq 1。360 秒 3/0，恢复 0，流水只扣付费 2 |
| 切 A，Reload、Sync、Prune | 按 A 原起点恢复，钥匙过期 | 360 秒 2/2，恢复 1，清除 1 把钥匙，Seq 5 |
| 切 B，加 30 秒，Sync，再选 B | 恢复一次，不重复发放 | 390 秒 4/0，Seq 4 不变 |
| 切 A，返回后由 Live Ops → Vault 重进，Reset AB，再选 B | 保留 A，重置清空两档，不影响主盘 | A 仍为 2/2，钥匙 0。重置后两档均为 300 秒 3/2、Seq 1。主盘仍为 105 分、1530 币、100 PaidGems、NoAds True，T1 T1 T3 T2 |

- 抖音导出 (`ValidationEvidence/f0e2ad0c/Douyin-summary.txt`, pruned)与导入核对 (`ValidationEvidence/f0e2ad0c/Douyin-runtime.json`, pruned)匹配 12 个运行文件。项目 urlCheck 保持 true。
- 微信导出 (`ValidationEvidence/f0e2ad0c/WeChat-summary.txt`, pruned)与导入核对 (`ValidationEvidence/f0e2ad0c/WeChat-runtime.json`, pruned)匹配 65 个运行文件。项目和私有 urlCheck 原值均为 false，未改。Stable 2.01.2510280 重载显示 105 分、1735 币、200 PaidGems，仍见 worker not support。点击 Live Ops 后界面位置变化，菜单未打开。入口操作失败，以上切号步骤未执行。保留 P1，未重试或补偿输入，不据此推断真机影响。
- 清理前核对临时工程路径和占用，仅删除已结束的 orbit-douyin.LVkDF8jJ、orbit-wechat.QcvOIFxA 中的 WebGL il2cppOutput、GameAssembly、Artifacts 和 PackageCache，以及 orbit-vault.VZ3dtlfI/src 的 PackageCache 与 Codegen bin、obj。磁盘可用量依次为 2088328 → 4468388、1629712 → 3795452、3788604 → 3799968 KiB，各次净增约 2.27 GiB、2.07 GiB、11 MiB。保留日志、导出、导入工程与备份。

## 基线 6c29a99f

2026-12-27。使用 5272dac 中的门禁脚本、隔离工程和重建分析器。三端比较 (`ValidationEvidence/6c29a99f/Compare.txt`, pruned)通过，925 个输入和解析依赖锁相同。对照 Editor (`ValidationEvidence/6c29a99f/Editor-inputs.json`, pruned)、微信 (`ValidationEvidence/6c29a99f/WeChat-inputs.json`, pruned)、抖音 (`ValidationEvidence/6c29a99f/Douyin-inputs.json`, pruned)。[Editor 实测](#分析器可重复构建)覆盖样本 PlayMode、回环 HTTP 和独立临时库。两端为 IL2CPP 开发包，均使用本机 HTTPS 49690、开发身份和模拟商业提供者，SDK、桥接选择和场景参数有平台差异。仅以下路径计入本轮。离线非开发包沿用 [7c6bb8f2](#非开发-il2cpp-导出与无地址降级)。

| 工具 | 导入和运行核对 | 环境边界 |
| --- | --- | --- |
| 微信 Stable 2.01.2510280，基础库 3.18.1 | 导出 (`ValidationEvidence/6c29a99f/WeChat-summary.txt`, pruned)主目录 1,247,790 字节。运行目录 (`ValidationEvidence/6c29a99f/WeChat-runtime.json`, pruned)匹配 65 个文件和测试身份，完整重载。仍见 worker not support | 原开发工程项目及私有 urlCheck 均为 false，全程未改。微信首触 P1 未关闭 |
| 抖音，运行时 4.27.0.1 | 导出 (`ValidationEvidence/6c29a99f/Douyin-summary.txt`, pruned)主目录 854,532 字节。运行目录 (`ValidationEvidence/6c29a99f/Douyin-runtime.json`, pruned)匹配 12 个文件和测试身份，控制台 WASM e526e68b9f25b204、数据 38698963aa324e38 | 项目 urlCheck 原为 true，两次本地对照仅临时勾选本项目免校验。各轮完成后取消，复核界面及文件均已恢复 |

主目录字节数不含分包。匹配依据为微信清单 (`ValidationEvidence/6c29a99f/WeChat.json`, pruned)、抖音清单 (`ValidationEvidence/6c29a99f/Douyin.json`, pruned)及工具实际导入路径，配置文件单列。以下界面、耗时、状态码为开发者工具现场观察，服务与数据库分段记录 (`ValidationEvidence/6c29a99f/Saves.txt`, pruned)为独立核对。未改变系统信任，测试后停止服务并移除一次性私钥。

| 入口与复验步骤 | 预期与实测 |
| --- | --- |
| T Merge Pair → Cloud Sync CAS，首次失败后重试 | 1455 → 1485 币。首次 network_unavailable，初查会话 0。Network 面板会话请求 21.16 秒后 200。重试登录 4 ms、写入 19 ms，Cloud synced v1。首次连接未达预期 |
| T 停止本轮 Go，合并至 105 分、1530 币，同步后原库重启并重试 | 停服时 ECONNREFUSED，库仍 v1。本地棋盘未回滚。重启后首次提示不可用，健康检查正常。Network 显示一笔迟到写入 20.81 秒后 200，下一笔 409。Live Ops → Save Lab → Restore Board 显示 Board matches v2，再同步到 v3。验证人工恢复，未证明自动恢复或网络稳定 |
| W 用[同一开发身份](README.md#跨设备恢复合成棋盘)合并至 135 分并同步 | 已领合并奖励未再发，1735 币。409 → Restore Board 显示 Local board differs. Kept both. → 再提交 restore_required。库保持 v3。Undo 至 105 分，核对 Board matches v3 后上传 v4，T 重载后反向读回 Board matches v4。库中 76 字节，3 次合并，首行 1/1/3/2，剩余格为空。两端经济数据未同步 |
| W/T [Race](README.md#race-双客户端存档冲突) 各执行五步 | 各自在 v1 仅将本轮独立实验账号的一条会话设为过期。两端均见 401 后续期，旧版本 409、Retry blocked，合并 v2 三徽章，离线读回 2/0。无效证明 403 后 Hot 0 Cold 2。库中两份徽章掩码均为 7 |
| W/T Save Lab → Cloud Move | 各见 guest v0、member v1、replay OK、stale blocked。数据库迁移计数从 0 到 1 再到 2，两个会员档各 v1 |
| W/T Live Ops → Config Lab → BFF 503 → Fetch，再到 Debug Lab → BFF | 两端 503 均保留静态 2，重试 Drop 4、go-4，游戏时钟 ServerAnchored，实验时钟仍为 0。抖音重载后前两次登录分别耗时 20.57 和 7.46 秒，界面先显示不可用，迟到请求均为 200。第三次登录 3 ms 后才进入预期 503 分支 |
| W/T Debug Lab → Order Lab → Catalog → DropAck → Reload → Recover → Replay | 开发回执实走本机服务，各从 Pending 1、Ack 1 到 Pending 0、Ack 2，重放后仍为 500。库中两名所有者各一笔 PAID、钱包各 500。没有平台扣款或商店验签 |
| W/T Order Lab → Mixed → Reload → Mixed → 再点 Mixed | 远端 7、本地 0 中断，重载后恢复为 7/4，重复不变。数据库先一笔后两笔，两个账号各一笔 vip_gems 7，完整性检查 ok。未验证真实广告回调 |

**残余风险**。抖音回环登录和重连出现超过客户端期限的响应。超时无法判定远端写入未发生。先读回并比较内容与版本，禁止无条件覆盖。[后续目录与鉴权对照](#抖音本机连接计时)显示该次延迟主要发生在 Go 接入之前，未对历史写入请求单独计时。正式环境须开启校验，在受信服务与真机核对首登和重连耗时、迟到写入后的读回及防重。不能据本轮宣称全量玩法同版通过。

**空间记录**。核实工作目录、日志与无进程占用后，仅清理两份旧抖音专项副本 rYHQxncC 和 5rz86R6u 中与现有依赖逐文件一致的 PackageCache。可用 KiB 分别为 1,559,720 → 3,203,132 和 3,453,708 → 5,084,840。保留失败工程和日志。新包导出和文件核对完成后，仅清理 w3w1D6Ne、d97Dw0TZ 的 Library 下 il2cppOutput、GameAssembly、Artifacts、PackageCache。可用 KiB 分别为 1,786,764 → 4,156,632 和 3,113,056 → 5,264,400。包含同期写入，最终约 5 GiB。保留最新双端导出、导入工程、运行副本备份和数据库。

## 分析器可重复构建

2026-12-27。用相同源码在两个目录执行 [verify_all.sh](../../Tools/Scripts/verify_all.sh) 的首阶段，旧脚本产物不同。固定编译输入顺序并启用确定性编译后，两份产物和第三个目录全量门禁生成的 DLL 逐字节相同。在第四个副本增加独立类型后摘要变化。见前后指纹 (`ValidationEvidence/6c29a99f/Analyzer.json`, pruned)与[复验命令](../../Docs/runbooks/verification-and-ci.md)。仅在本机同一工具链验证。取新分支后先执行全量门禁重建分析器，当前工作区原有的 DLL 改动未纳入提交。

门禁 (`ValidationEvidence/6c29a99f/Gates-summary.txt`, pruned)通过 218 项 .NET、26 项 Go（允许测试缓存），BaselineGate 零违规。Editor 与本机 Go (`ValidationEvidence/6c29a99f/Editor-summary.txt`, pruned)主工程 13+2、样本 50、重启发奖 3 阶段通过。会话 1 → 2，发奖保持 1 笔、余额 7。925 个输入 (`ValidationEvidence/6c29a99f/Editor-inputs.json`, pruned)相对 7c6bb8f2 仅门禁脚本和分析器不同。本轮输出 (`ValidationEvidence/6c29a99f/Editor.json`, pruned)记录 Editor 测试输出，后续已用同一分析器[补齐双端开发导出与联调](#基线-6c29a99f)。

分别在两次隔离回归结束后核对路径和占用，清理这两份临时副本内主工程和样本的 PackageCache、HCGF.Codegen 的 bin 和 obj。卷可用空间先后为 3,244,240 → 3,146,724 KiB 和 3,512,592 → 3,523,224 KiB，首次与另一隔离工程导入重叠，无法单独计量释放量。保留 SDK 工程、导出物、复现实验和日志。

## 非开发 IL2CPP 导出与无地址降级

源码 `faa8df3`，见[本地复验流程](PlatformVerification.md#非开发-il2cpp-本地验收)。离线门禁 (`ValidationEvidence/7c6bb8f2/Gates-summary.txt`, pruned)通过 218 项 .NET 和 26 项 Go 测试。Unity 与本地 Go (`ValidationEvidence/7c6bb8f2/Editor-summary.txt`, pruned)主工程 13+2、独立样本 50、跨进程恢复 3 阶段通过。覆盖鉴权、校时、云存档冲突与隔离、迁移后旧账号拒绝、订单确认丢失和配置重试。发奖始终一笔，余额 7。使用本机开发身份与测试凭据。

输入清单 (`ValidationEvidence/7c6bb8f2/Editor-inputs.json`, pruned)与 9cc0889d 相比变动为 UnityHttpService、分析器重建与两个纹理脚本。两端最终导出使用相同网络实现和分析器，SDK、场景输入适配、条件选择和临时构建驱动有差异。以下为平台增量证据，未执行开发包的三端统一快照比较。

2026-12-27。复用[显式选择平台桥](#双端非开发脚本复验)的独立 SDK 副本。将场景恢复为源工程版本，开发 BFF 端口为 0。只在隔离副本的测试驱动中将抖音 isDevBuild 设为 false、buildOptions 设为 None，微信 DevelopBuild 设为 false，CDN 使用不可解析的占位地址。两个测试 ID 都按环境变量核对。未使用签名发布流程或正式后端。

1. 预期原始导出满足主包限制。实测两端外置符号表都进入主目录，原始包未通过 4 MiB 检查。保留原件和离线符号表，仅在待导入副本移出抖音 webgl.symbols.json、微信 webgl.wasm.symbols.unityweb 和同名 .br。微信模板默认关闭域名校验，导入副本显式改为开启。未修改 SDK 模板。
2. 原版纹理适配器在压缩输出上报 Review Unity upload for texImage3D。用 `b011ac6` 的 [texture-depth.cjs](../../Tools/Verification/WebGL/texture-depth.cjs) 对各自副本执行适配，复跑不应再次写入。用 [微信](../../Tools/Verification/WeChat/check-export.cjs) 和 [抖音](../../Tools/Verification/Douyin/check-export.cjs) 校验器对照分包与原始 Player。主目录大小排除分包，不能用于认定真机包体或内存通过。
3. 抖音工具 4.5.6 首次加载修复前的 WASM 874ba3805e3d8fc2、数据 ccb5bf9e33fd2e5d。启动与点击 Cloud Sync CAS 均见 InvalidOperationException，缺失 baseOrigin 的 /v1/auth/session 请求抛出异常。Merge Pair 加 30 币，点击同步后提示仍停在合成。未配置服务时预期拒绝同步、保留棋盘，不发送网络请求。
4. [UnityHttpService](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs) 对没有基地址的相对请求返回状态 0 和 base_origin_missing。[回归用例](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs)先复现抛异常，修复后验证无传输和退避、取消仍生效、公共 HTTPS 请求不带默认凭据。
5. 抖音工具重新编译，看到新 WASM e5944b8e3372f12c、数据 3a042b434165ad7c。棋盘和 30 币保留。Cloud Sync CAS 提示 network_unavailable，Merge Pair 得 60 币，再同步仍 60 币。Samples → Systems → Trail → Load，场景和引用各 1，Unload 后各 0。控制台显示 8 条警告，未再看到原异常。主目录 510,538 字节，TTSDK 测试配置未压缩 WASM。裁剪与分包 (`ValidationEvidence/7c6bb8f2/Douyin-fixed.json`, pruned)及导入核对 (`ValidationEvidence/7c6bb8f2/Douyin-runtime.json`, pruned)匹配 12 个运行文件和测试身份。
6. 微信工具 Stable 2.01.2510280 新建本地工程 OrbitIL2CPP-W，未启用云开发。观察到 Platform ready: WeChatMiniGame。主界面 0 币，Cloud Sync CAS 返回 network_unavailable，Merge Pair 后得 30 币，棋盘出现 T2。控制台仍有一条 [worker] Uncaught (in promise) Error: not support，栈指向 index.js:5，另有 12 条警告。未阻断上述流程，尚未确认对真机的影响。首触 P1 保留。主目录 901,337 字节，分包清单 (`ValidationEvidence/7c6bb8f2/WeChat-fixed.json`, pruned)和导入核对 (`ValidationEvidence/7c6bb8f2/WeChat-runtime.json`, pruned)匹配 65 个运行文件及测试身份。新工程项目与私有配置 urlCheck 均为 true。抖音未改域名开关，配置文件未声明此字段。

补验导入副本。对以上原始包、待导入副本和离线归档运行[只读检查](../../Tools/Verification/orbit-release.cjs)，WASM 和数据指纹与上一轮实测一致。微信归档 (`ValidationEvidence/7c6bb8f2/WeChat-stage-proof.json`, pruned)含 62,672 项，原表、解压后的 Brotli 表与 Player 一致。抖音归档 (`ValidationEvidence/7c6bb8f2/Douyin-stage-proof.json`, pruned)含 86,656 项，索引与 Player 一致，1,973 项名称有差异，例如末尾的 const 或 .1。保留两份原件，SDK 归档与 SDK 输出逐字节一致。未实测故障堆栈还原。未重新启动开发者工具。命令见[本地验收](PlatformVerification.md#非开发-il2cpp-本地验收)。

Node 22 执行 orbit-baseline、orbit-runtime、orbit-release、WebGL/texture-depth 和 WeChat/check-export 的测试共 38 项全过。新增 7 项覆盖双端正常转换、校验关闭、归档错误、压缩表错配、私有配置、额外文件、框架脚本改动与符号引用。标识缺省不推断为已开启。检查通过后仍需在工具中核对本地调试设置和真实表现。

编译记录 (`ValidationEvidence/7c6bb8f2/Export.txt`, pruned)列出失败及修复后用例、平台宏、桥接引用和 Player 分包对比。导入核对仅证明磁盘文件匹配，操作和控制台结果为现场观察。正式打包前须在流水线验证符号归档、域名校验、主包与分包配额，并用配置了受信服务的实际发布候选包复验。

磁盘清理逐项核对本轮副本来源、实际路径和进程占用，保留原始导出、独立运行目录、失败记录及离线符号。卷可用空间变化如下，单位 KiB，受共享块和同期写入影响。

| 已结束的临时任务 | 清理范围 | 清理前 → 后 |
| --- | --- | --- |
| 首次双端导出 | 两份 il2cppOutput | 3,124,548 → 3,710,076 |
| playercheck、releasecheck、bridgeguard、consent、ack、budget、slots、sidebar | 已核实的 .NET 子工程 bin 和 obj | 3,707,228 → 3,746,280 |
| 回归主工程和样本 | PackageCache | 3,703,324 → 3,712,696 |
| 抖音修复版 | il2cppOutput、GameAssembly、Artifacts、PackageCache | 2,419,768 → 3,141,136 |
| 微信修复版 | 同上 | 3,334,208 → 3,819,176 |

## 双端非开发脚本复验

离线门禁 (`ValidationEvidence/9cc0889d/Gates-summary.txt`, pruned)通过 217 项 .NET、26 项 Go 测试。Editor 回归 (`ValidationEvidence/9cc0889d/Editor-summary.txt`, pruned)主工程 13+2、独立样本 50、跨进程恢复三阶段通过。Go 仍只有一次发奖，余额 7。Editor 差异记录 (`ValidationEvidence/9cc0889d/Editor.json`, pruned)对应本轮隔离工程。与 2cebbf1e 对照，输入变化限于 ModulePlanEngine、TransactionalPlanExecutor、重建的分析器和新增预检脚本。

完成验证并核对路径与占用后，两次清理本轮隔离项目的 6 份 PackageCache 及两个 SDK 副本的 Library/Artifacts。卷可用空间 5,384,132 → 5,544,132 和 5,715,592 → 5,730,512 KiB，两次观测净增约 171 MiB，受共享块和同期写入影响。保留 Player 程序集、失败日志、最新导出和开发者工具项目。未清理其他仍有活动或保留复现材料的工程。

源码 `7628975`。使用已有 SDK 工程的独立副本，保留原导出与 IDE 工程。执行[预检步骤](PlatformVerification.md#小游戏非开发脚本预检)。Unity 2022.3.62f3 先编译 Editor，再通过 PlayerBuildInterface 编译 WebGL Player 脚本。见两端日志摘要与程序集指纹 (`ValidationEvidence/9cc0889d/Player.txt`, pruned)。

| 对照 | 微信 | 抖音 |
| --- | --- | --- |
| 未选平台实现 | Player 报 HCGF004，平台与震动冲突 | Player 报 HCGF004，另有录屏、侧边栏冲突 |
| 老版 CLI 对上述契约直接切换 | Editor 报 HCGF005，未进入 Player 编译 | Editor 同样拒绝全部四项。此前独立 Stage B 编译未覆盖此步骤 |
| 新版 CLI 对旧选择重新预览、逐项应用 | Editor 和 Player 均通过。只含微信 Bridge | 均通过。只含抖音 Bridge |
| 修复后再次提交旧预览令牌 | 拒绝，生成文件与锁文件哈希未变 | 同样拒绝。两端 lock --verify、doctor --release 均通过 |

两端最终复验使用与 Editor 输入 (`ValidationEvidence/9cc0889d/Editor-inputs.json`, pruned) 相同的分析器和预检脚本。Game 下除平台装配生成代码外的 C# 一致。SDK、场景、程序集引用和导入元数据存在平台差异。两端 Player 编译参数均含对应渠道宏和 UNITY_WEBGL，均未定义 DEVELOPMENT_BUILD 或 UNITY_EDITOR。输出含 Game.Core、Game.Features 和 Game.Bootstrap，未含 Online、Monetization 的 Simulation 程序集。DLL 中的渠道标识仅用于核对静态选择。此步骤没有执行 IL2CPP、首包、真机或平台服务验证，未改开发者工具域名校验。

## 发布组合根复验

输入 (`ValidationEvidence/2cebbf1e/Editor-inputs.json`, pruned)与 9fd81c31 比对，924 个文件中仅重建的分析器 DLL 不同。Editor 记录 (`ValidationEvidence/2cebbf1e/Editor.json`, pruned)的依赖锁与前版一致。全量离线门禁 (`ValidationEvidence/2cebbf1e/Gates-summary.txt`, pruned)通过 216 项 .NET 和 26 项 Go 测试。Unity 隔离回归 (`ValidationEvidence/2cebbf1e/Editor-summary.txt`, pruned)通过主工程 EditMode 13、PlayMode 2、独立样本 PlayMode 50 和跨进程恢复 3 阶段。Go 发奖流水始终 1 笔、余额 7，重启后会话从 1 变为 2。两端原导出物与实际导入工程重新比对，均与 9fd81c31 的运行清单一致。本次没有重新导出或操作两端开发者工具。

清理前核实本轮创建的三个 CLI 对照副本和两份 PackageCache 的路径与进程占用。卷可用空间分别为 8,585,736 → 8,849,344 KiB 和 9,753,156 → 9,763,932 KiB。包含并行测试和克隆共享块的影响。保留原导出物、实际导入工程、回归输入和日志。

源码 `3909aff`。从仓库根运行 `./Tools/Scripts/verify_all.sh` 重建分析器后再打开 Unity。沿用旧 DLL 无法获得本次修复。不要将测试工程直接转为发布包。

| 检查 | 复验与预期 | 实测与边界 |
| --- | --- | --- |
| [非开发编译](../../Tools/DotNet/HCGF.Codegen/HcgfBootstrapGenerator.cs) | [HCGF003 用例](../../Tools/DotNet/Tests/HCGF.Codegen.Tests/Program.cs)注册自定义 sim.assets，分别用 Android、iOS、微信、抖音符号编译。额外定义 HCGF_DEV_TEST 仍应拒绝模拟实现，Editor 与 Development Build 允许 | 修复前漏报，修复后四组通过。Unity 2022.3.62f3 自带 csc 另测 W/T，见编译与提供者清单 (`ValidationEvidence/2cebbf1e/Composition.txt`, pruned)。未观察到内置模拟程序集进入正式包 |
| Doctor | 对独立样本运行 `doctor` 和 `doctor --release`。仅有模拟广告和购买渠道时，预期两条警告升级为两条错误 | 符合。装入对应平台桥的 W/T 副本预检均通过，但预检不能证明目标平台选择唯一 |
| 单一契约多候选 | 在上述 W/T 工程读取 Game.Bootstrap.asmdef 引用和 Library/ScriptAssemblies，编译 CompositionSelection 与 MiniGameDevelopment。非开发组去掉两个仅开发可用的 Simulation 引用，使用 WECHAT_MINIGAME 或 DOUYIN_MINIGAME，开发组加 DEVELOPMENT_BUILD 并保留模拟引用 | 非开发组复现 HCGF004。按下表选定后两端各 13 项均为 Production，其中微信侧边栏与录屏为 null 降级。开发组广告、购买和验单仍模拟。两组显式选择前后分别比对新旧生成器，成功组的生成源码逐字节相同。仅验证 Stage B，未做正式 Player 构建或签名 |

在各自独立、已安装对应 SDK 和桥的副本按[切换配方](../../Docs/recipes/manage-modules-and-platforms.md)执行 `modules switch-provider <契约> <提供者> --project <副本>`。逐项核对预览后追加该次 `--apply-token <TOKEN>` 执行。完成后重跑严格 Doctor 和对应平台非开发编译，核对生成清单。不要手改生成文件。生产验收仍需实际渠道和[真机复验](#渠道与真机复验)。

| 契约 | 微信 | 抖音 |
| --- | --- | --- |
| IPlatformService | hcgf.platform.wechat | hcgf.platform.douyin |
| IHapticsDriver | hcgf.haptics.driver.wechat | hcgf.haptics.driver.douyin |
| ISidebarService | 保留默认降级 | hcgf.sidebar.douyin |
| IGameRecorderService | 保留默认降级 | hcgf.recorder.douyin |

## 抖音宿主内存告警

2026-12-26，复用 [eeb14372](#基线-eeb14372) 开发包，抖音 4.27.0.1、iPhone 15 Pro 67%。[复验步骤](README.md#从宿主触发内存告警) · 控制台摘录、HUD 与系统输出峰值 (`ValidationEvidence/eeb14372/HostMemory.txt`, pruned)。结束后重算 W、T 的运行副本报告，均与原归档一致。此项不依赖 Go。

开发工具模拟系统压力，实际走 [DouyinLifecycle.Handle](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) 和 [MemoryPressureService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/MemoryPressureService.cs)。未按样本 Low Mem。LOW 与 CRITICAL 分别出现 level 10 和 15，适配器均转成 1。以下结果不证明真机内存峰值、操作系统真实告警或分档策略。

| 操作与通过标准 | 实际观察 |
| --- | --- |
| [Sound Lab](Assets/Game/Features/OrbitMerge/SoundPanel.cs) 手动持有 Pop，告警应只清理闲置缓存 | 两档各从 Cache/Refs 2/1 到 1/1。Free 后 1/0，再发 CRITICAL 后 0/0。重新预热 2/0 |
| [音频服务](../../Packages/com.hcgf.framework/Modules/Audio/AudioServices.cs) 循环播放中发 CRITICAL，应释放已播完的短音并保留音乐 | 2/2 → 1/1 → Drop 后 0/0。系统回录每半秒取峰值，前 21 段非零，最后 4 段为零。未改系统音量。只确认采样窗口有输出，不能排除瞬时断音 |
| [Trail](Assets/Game/Bootstrap/TrailStage.cs) 告警后在用标记保留，可继续移动并卸载 | 走到格 1 时 Pool 1/3。告警后 HUD 未即时更新，再走到格 2 为 2/0、Refs 1，两枚标记可见。卸载后全部归零 |
| 重载，按 1、2、3、7、6、10，发 CRITICAL，再按 9、8、12、13、14、15、11 | Tiles 7/14 → 14/14，Pool 6/0 → 13/0，任务 +1、XP +50、活动分 +1。Restart 后 0/6，再发 CRITICAL 并走到格 1 为 1/0。卸载、重载为 0/4，再卸载 Scenes、Pool、Refs 全零 |

T 胶囊仍连续触发 onHide 与 onShow，未取得足够长的隐藏窗口，持续后台静音未验。W 的 Actions → event simulate 可选 memory warning，打开时显示等级 5，未发送。本轮未能进入 W 资源面板，沿用其样本按钮历史证据，平台告警链路未验。微信 P1 输入兼容性状态不变。

## 基线 9fd81c31

2026-12-26，1176383。以 8d82c1b 干净副本叠加本次四个文件并重建分析器，排除主工作区已有的包锁和项目设置差异。对比 82789233，输入变化为 [BffSessionClient](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs)、[PlayMode 用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs)和重建的分析器。开发身份、模拟广告与本地 HTTPS，未验证真实身份或平台验奖。

- 改前失败 (`ValidationEvidence/9fd81c31/Before.txt`, pruned)与改后门禁 (`ValidationEvidence/9fd81c31/Gates-summary.txt`, pruned)。[合成传输测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs)在首次登录与 401 续期等待期间各修改一次调用方字典。两次发送均应使用最初的附加凭证，只有登录头更新。直接传入混合大小写 Authorization 时不登录、不上传。修复后 .NET 216、Go race 26、Node 31 (`ValidationEvidence/9fd81c31/Node-summary.txt`, pruned) 通过。
- Editor (`ValidationEvidence/9fd81c31/Editor-summary.txt`, pruned) Host 13+2、Samples 50、Grant 三次各 1 通过。LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation 用本机 Go 签发两个开发会话。附带另一账户登录头的 POST 在客户端返回 reserved_authorization_header。原账户正常写入 v1，另一账户仍为空。
- 抖音 (`ValidationEvidence/9fd81c31/Douyin-summary.txt`, pruned) → [Race](README.md#race-双客户端存档冲突) → 数据库 (`ValidationEvidence/9fd81c31/Saves.txt`, pruned)。前两次 A read failed，随后两次鉴权到达，尚无存档。重试 A v1 Red+Gold。在临时库仅将此实验账号三条会话的 created_at_ms 设为 0。B 续期后提示冲突，重复写被阻止。合并并复读 v2 三徽章，Hot 0、离线 2/0。再次将新会话设为过期，C/D 策略拦截、无效证明拒绝、读回 Hot 0 Cold 2，重复一次仍一致。控制台可见 401、409、403，库中一条新会话，ColdArchive v2 解码为 7，其他桶无行。此处注入过期，未等待自然到期。临时忽略域名已关闭，重新编译后 Cloud Sync CAS 再现 21100 和 url not in domain list。
- 微信 (`ValidationEvidence/9fd81c31/WeChat-summary.txt`, pruned)重载后进入 Live Ops → Save Lab → Race。按上述同一顺序在 v1、v2 各使微信实验账号的一条会话过期，另一账号不变。两次续期后分别验证冲突和无效凭证，控制台见 401、409、403，重复第 4、5 步读回一致。两端各一个 ColdArchive v2，均为三徽章。Cloud Move 显示 guest v0、member v1、replay OK、stale blocked，库中一次迁移，无旧游客存档。启动时仍见 worker not support，未阻断本轮流程，微信首触 P1 不关闭。
- W Samples → Store → Fulfillment → Mixed 在远端 7、本地 0 中断，停服后 Reload → Mixed 返回 PendingRecovery network_unavailable。同库重启后补发至 7/4，Reload 后再点两次仍 7/4，库中一笔。仅开发验奖，未验证广告平台证明。W 返回 Merge 同步 v1，按[棋盘恢复步骤](README.md#跨设备恢复合成棋盘)用第二个本地 HTTPS 客户端提交相同 v2、不同 v4、原样恢复 v5。两次旧版上传均提示冲突。确认 v2 后可保存 v3，分歧时保留两份，上传返回 restore_required，库中仍 v4。匹配 v5 后保存 v6，库中载荷与备份 v3 逐字节相同。
- Editor (`ValidationEvidence/9fd81c31/Editor-inputs.json`, pruned)、W (`ValidationEvidence/9fd81c31/WeChat-inputs.json`, pruned)、T (`ValidationEvidence/9fd81c31/Douyin-inputs.json`, pruned) 经 orbit-baseline.cjs compare 核对 924 项输入和解析依赖一致。W 65 文件 (`ValidationEvidence/9fd81c31/WeChat-runtime.json`, pruned)、T 12 文件 (`ValidationEvidence/9fd81c31/Douyin-runtime.json`, pruned)及测试 ID 匹配，主目录分别 1,247,790 和 854,532 字节。运行副本核验覆盖磁盘文件，未独立验证工具内存缓存。W 项目和私有配置保持原有 urlCheck=false，T 恢复 true，三份文件与原件一致。服务已停，临时私钥已删除。本版 T 已补测 [Mixed、Cloud Move 和棋盘 v1–v6](#抖音同版恢复复验)，前版证据见 [809a35a5](#基线-809a35a5)、[82789233](#基线-82789233)。未复测玩法及渠道仍按各行历史版本判定。

磁盘清理仅限已核对成功日志、路径和文件占用的副本。保留工程、导出包、运行副本和日志。以下为各阶段可用 KiB，构建并行期间也有其他写入。

| 清理内容 | 清理前 → 后 |
| --- | --- |
| 旧微信副本 LY8YOfh2、9WdPxMZ1、GEQRLB8A，旧抖音 jS6PtLWT、f9wKTPl3 的 Library | 4,161,456 → 5,435,968 |
| 旧微信 jw4OUyWI、FiB5leMf、FmEirq74 的 Library | 3,450,952 → 4,161,284 |
| FQJJjkyy 两份隔离 PackageCache | 3,453,676 → 3,463,888 |
| 抖音 10ep1KtV 的 PackageCache、Bee、Artifacts | 3,463,812 → 5,909,304 |
| 微信 egkXTtKh 同上 | 3,144,812 → 5,413,184 |

### 抖音跨日远征复验

2026-12-27 00:29–00:31 UTC。运行前后核对 T (`ValidationEvidence/9fd81c31/Douyin-runtime.json`, pruned) 与 W (`ValidationEvidence/9fd81c31/WeChat-runtime.json`, pruned)，磁盘文件报告与 9fd81c31 归档一致。沿用上一个 UTC 日的宿主本地存档，未修改设备时间，未清缓存。观察的是跨日后再进入的状态，不是午夜时刻保持窗口打开的刷新。

Samples → [Play Forge Expedition](README.md#forge-expedition-综合示例)。对照 [每日进度与结算](Assets/Game/Features/Expedition/ExpeditionUseCase.cs)、[持久化字段](Assets/Game/Features/Expedition/ExpeditionProgress.cs)、[界面交互](Assets/Game/Features/Expedition/ExpeditionPresenter.cs) 和同版 Editor 三项回归 (`ValidationEvidence/9fd81c31/Editor-summary.txt`, pruned)。

| 操作 | 抖音开发者工具实测 |
| --- | --- |
| 跨日进入。累计进度应保留，今日胜场归零 | 第 9 轮第 1 关，24 胜，1285 免费币，护甲 3/3，体力 3/3，Daily hunt 0/2。点未解锁宝箱及满级 Armor，余额不变 |
| 按攻略打前两关。未达两胜不发奖，达标后仅领一次 | 第一关后 1305 币、25 胜，1/2 时点宝箱余额不变。第二关后 1345 币、26 胜。领取后 1395，重复点仍 1395 |
| 第三关 Fight → Charge → Fire → Shield，点工具 Refresh，再次进入 | 刷新前后 Boss 20、HP 13、能量 0、体力 0、1395 币，显示 Battle resumed 和 Daily chest collected |
| 两次 Charge → Shield → Fire → Charge → Fire，再点宝箱。Compile 后重新进入再点宝箱 | 通关加 60 至 1455，第 10 轮第 1 关、27 胜、护甲 3/3。两次均未重复发放，今日总增 170。Compile 后体力 0/3，窗口中随后回升至 1/3 |

W 普通编译后主界面仍为 1735 币，点击 Samples 未进入远征。W 本轮未验证跨日和结算，沿用[旧版续战记录](#基线-6d64a876)，首触 P1 保留。未触发视频或支付，未验证真机、跨设备同步或服务端防重。

### 抖音同版恢复复验

2026-12-26，9fd81c31。复用 1176383 的 IL2CPP 开发包和相同 Go 二进制，另开空库。测试前后 W、T 运行文件报告与归档一致。对应 SQLite 分段观察 (`ValidationEvidence/9fd81c31/Douyin-recovery.txt`, pruned) 只记录计数、版本与内容比对结果。两条 HotProgress 分别属于迁移后的成员账号和主棋盘账号。

| 入口与步骤 | 通过标准和实测 |
| --- | --- |
| Live Ops → Save Lab → [Cloud Move](Assets/Game/Bootstrap/SaveLab.cs) 连点两轮 | 两轮均为 guest v0、member v1、replay OK、stale blocked。每轮均重放同一迁移号，拒绝旧游客写回。数据库一笔迁移、一名已迁出游客、零条旧游客存档，成员一条 v1。仅云端实验账号，不包含本地文件迁移 |
| [主棋盘同步与恢复](README.md#跨设备恢复合成棋盘) | 首次 network_unavailable，迟到的鉴权产生一条会话、零条存档。重试 v1。第二客户端原样保存 v2，旧版提交提示 cloud_version_conflict，确认 Board matches v2 后可保存 v3。对方改为初始棋盘 v4，旧版提交仍冲突。Restore Board 保留双方，上传返回 restore_required，库中仍 v4。对方恢复备份 v5，T 确认后保存 v6，库中载荷与 v3 逐字节相同 |
| Samples → Store → Fulfillment → [Mixed](Assets/Game/Bootstrap/OrderLab.cs) | 首次 PendingRecovery network_unavailable 无奖励行。同账号重试 Interrupted Remote 7 Stars 0，库中一笔。停 G，Reload → Mixed 仍待恢复。同库重启 G 后 Applied Remote 7 Stars 4，Reload 后再点两次仍 7/4，数据库一笔、余额 7。实验异常和开发验奖，不含真实平台回调 |
| 环境复原 | T 调试开关从关闭到启用再关闭，项目文件与原件一致，重编译后 Cloud Sync CAS 返回 21100、url not in domain list，库中记录不变。G 已关闭，临时私钥已移除。W 另测宿主内存告警时未进入资源面板，未发送告警，P1 不变 |

## 基线 82789233

2026-12-26，6652cc0。Editor 输入 (`ValidationEvidence/82789233/Editor-inputs.json`, pruned) 共 924 项，与 809a35a5 相比仅 Go 存储及重建的分析器 DLL 有差异。W (`ValidationEvidence/eeb14372/WeChat-runtime.json`, pruned)、T (`ValidationEvidence/eeb14372/Douyin-runtime.json`, pruned) 运行文件报告与 eeb14372 一致。复用开发包连接新版 G，未重建小游戏。W 点击同步仍显示 Loaded，未取得本轮 W 写入证据，不重试首触专项。

| 环境与预期 | 操作及实测 |
| --- | --- |
| G 同版双写只能有一个成功，冲突方应得到当前记录 | 改前 POST 500 (`ValidationEvidence/82789233/Before.txt`, pruned)。[条件写入](../../Server/hcgf-bff/internal/store/sqlite_store.go) 后，[双进程](../../Tools/Verification/orbit-bff.test.cjs) 共享 SQLite，空桶带版本 3 返回 409 和 v0。64 轮 PUT 与 POST 分别提交不同内容，每轮一笔 200、一笔 409，remote 等于成功响应。重启读回 v64，另一账户和 ColdArchive 未变。Node 31 项 (`ValidationEvidence/82789233/Node-summary.txt`, pruned) |
| E+G 现有存档与商业流程不回退 | 隔离运行 (`ValidationEvidence/82789233/Editor-summary.txt`, pruned) Host 13+2、Samples 50、Grant 三次各 1 通过，含本地 Go 冲突与账号隔离。门禁 (`ValidationEvidence/82789233/Gates-summary.txt`, pruned) .NET 215、Go race 26 |
| T+G 同一棋盘出现较新版本时不得直接覆盖 | [操作入口](README.md#跨设备恢复合成棋盘) · [实现](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) · 数据库分段记录 (`ValidationEvidence/82789233/Saves.txt`, pruned)。空库首次 Cloud Sync CAS 报 network_unavailable，重试 v1。第二个本地 HTTPS 客户端用同一开发账号原样写 v2。T 连点两次同步均 cloud_version_conflict，仍 v2。Live Ops → Save Lab → Restore Board 提示 Board matches v2，返回 Merge 同步至 v3 |
| T+G 不同棋盘保留双方进度，核对一致后解除保护 | 第二客户端备份 v3，写入初始棋盘 v4。T 同步期间切页尝试恢复提示不可用，后续一次读取 network_unavailable，重试显示 「Local board differs. Kept both.」。回到 Merge 同步提示 restore_required，库仍 v4。第二客户端写回备份成为 v5。T 恢复提示 Board matches v5，同步至 v6，库中载荷与 v3 逐字节一致。只验证拒绝覆盖和重新确认，未自动合并两个棋盘 |

T 临时忽略域名后已恢复，重新编译再现 21100 和 url not in domain list，库仍 v6。两端配置均与原件一致。临时 G 已停止，私钥已删除。仅清理 orbit-cas.k8NlTIYR 隔离工程内两个无占用的 Library/PackageCache，可用空间从 4,245,740 到 4,255,564 KiB，净增约 9.6 MiB。保留日志与复现数据。正式域名、真实身份和长时间锁竞争未验。

## 基线 809a35a5

2026-12-26，859a3c4。Editor 输入 (`ValidationEvidence/809a35a5/Editor-inputs.json`, pruned) 与 eeb14372 相比，924 项中差异为 Go 存储、两个回归文件、会话迁移和重建的分析器 DLL。复核 W (`ValidationEvidence/eeb14372/WeChat-runtime.json`, pruned) 与 T (`ValidationEvidence/eeb14372/Douyin-runtime.json`, pruned) 运行文件报告均与 eeb14372 逐字节一致。仅 T 用原开发包接新版 G，本轮未重建小游戏。

| 操作与预期 | 实测与范围 |
| --- | --- |
| G 两连接在验奖间隙交错写同一操作号，同单回原记录，异单报冲突 | 改前四例均报 UNIQUE (`ValidationEvidence/809a35a5/Before.txt`, pruned)。[修复](../../Server/hcgf-bff/internal/store/sqlite_store.go) 后 [四种交错](../../Server/hcgf-bff/internal/store/reward_replay_test.go) 通过。全量门禁 (`ValidationEvidence/809a35a5/Gates-summary.txt`, pruned) .NET 215、Go race 26 |
| G [双进程 HTTP](../../Tools/Verification/orbit-bff.test.cjs) 共库 16 次并发，只能新增一笔 | Node 12 通过 (`ValidationEvidence/809a35a5/Node-summary.txt`, pruned)。重启后回原记录，换账户、来源、明细顺序或金额均 409。两钱包分别 7/4、0/0 |
| E+G 远端入账后跨进程恢复，重复启动不增发 | Host 13+2、样本 50、Grant 1+1+1 通过 (`ValidationEvidence/809a35a5/Editor-summary.txt`, pruned)。三阶段均 1 笔、余额 7 |
| T+G Samples → Store → Fulfillment → [Mixed](Assets/Game/Bootstrap/OrderLab.cs)，开发身份，HTTPS 回环，预期远端一次、本地一次 | 首次超时 PendingRecovery network_unavailable，库中无会话和奖励 (`ValidationEvidence/809a35a5/Rewards.txt`, pruned)。原页重试 Interrupted Remote 7 Stars 0。停 G，Reload → Mixed 仍待恢复。同库重启 G 后 Mixed 显示 Applied Remote 7 Stars 4。Reload 后再点两次仍 7/4，数据库一笔。Reset 后新实验账户依次 7/0、7/4、7/4，数据库两账户各 7。Reload 只重读内存，未杀客户端 |
| 调试设置与未验范围 | T 临时忽略域名后已关闭，配置与原件一致，重编译后 Cloud Sync 再现 21100、url not in domain list 和 network_unavailable。W 配置未变，点击 Samples 仍停留首页，本轮未复验 W Mixed，保留 P1。未验正式域名、真实广告验奖、跨库和第三方副作用防重，两个进程可能都调用验奖方 |

临时服务已停止，临时私钥已移除。仅清理本轮 orbit-reward.EZ4nwA9Q 隔离副本中 Host、Samples 两个无占用的 Library/PackageCache。可用空间从 4,378,924 到 4,390,576 KiB，净增约 11 MiB，保留日志和运行工程。

## 基线 6e7fa710

2026-12-26，ab8d21d。仅修改 Go 存储与迁移、测试和说明。对比 Editor 输入 (`ValidationEvidence/6e7fa710/Editor-inputs.json`, pruned) 与 [eeb14372](#基线-eeb14372)，923 项中仅存储实现、会话回归、0005 SQL 和重建分析器 DLL 存在差异。W/T 沿用 eeb14372 开发包，复核 W 65 文件 (`ValidationEvidence/eeb14372/WeChat-runtime.json`, pruned) 和 T 12 文件 (`ValidationEvidence/eeb14372/Douyin-runtime.json`, pruned) 的运行报告与原归档逐字节相同。这里验证旧客户端与升级后服务端的兼容性，不计作三端重新构建。

[复验步骤](README.md#开发会话过期与设备共存) · [客户端续期](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) · [SQLite 签发](../../Server/hcgf-bff/internal/store/sqlite_store.go) · [索引升级](../../Server/hcgf-bff/migrations/0005_session_expiry.sql) · 数据库观察 (`ValidationEvidence/6e7fa710/Expiry.txt`, pruned)

| 环境与操作 | 预期与实测 |
| --- | --- |
| G 未交付的令牌过期后重启，再签发 | 修复前 (`ValidationEvidence/6e7fa710/Before.txt`, pruned) 仍留 1 条。[回归测试](../../Server/hcgf-bff/internal/store/session_test.go) 现通过。单次签发最多清理 64 条。65 条过期记录时注入插入失败，事务回滚仍有 65 条。成功签发剩 1 条，剩余过期令牌不能使用 |
| G 复制上轮回环库，5 条会话创建时间设为 0，保留云档，启动新版服务 | 迁移记录 4 → 5。查询计划使用 sessions_by_created_at。启动后仍有 5 条，符合登录时回收的设计 |
| W 不重新加载，Live Ops → Config Lab → Fetch | 旧配置 go-5 变为 go-4。过期会话 5 → 0，总数 1。保存有效会话快照供比对 |
| T 编译并 Fetch，首次超时后手动重试 | 首次保留 Drop 2，重试后 go-4。数据库变为同一开发身份的 3 条会话，含 W 有效会话。仅将 T 新增两条的创建时间置为 0 |
| G 同库重启并改间隔为 5，T 先 Fetch 再重复，W 再 Fetch | 两端都显示 go-5。T 操作后总数 2、过期 0。W 读取后两条会话与读前快照的令牌、身份、签发时间均相同。原 W 会话不变。云档始终一行 HotProgress v2，最终载荷与 W 续期后的快照一致 |

使用专用库调整时间戳，未等待自然过期。依据界面、过期注入及数据库变化判断续期成功，未单独抓取中间 401 报文。W 维持工程原有调试配置，T 撤销临时豁免后编译，确认 21100 和 network_unavailable。复核配置与原备份一致。临时服务已关闭、私钥已移除。清理无占用的两份隔离 PackageCache，卷可用 KiB 4,593,768 → 4,606,160。真实平台身份、生产库建索引耗时及并发容量未验。24 小时内有效的迟到会话仍可能共存，长期无登录时不主动清库。

门禁 (`ValidationEvidence/6e7fa710/Gates-summary.txt`, pruned) 215 项 .NET 和 25 项 Go -race 通过。Editor (`ValidationEvidence/6e7fa710/Editor-summary.txt`, pruned) 主工程 13 + 2 项、Samples 50 项通过，三次独立进程发奖保持一笔 7 宝石。工具测试 (`ValidationEvidence/6e7fa710/Node-summary.txt`, pruned) 12 项通过。

## 基线 eeb14372

2026-12-26，4c78fc5。相对上一基线，输入变化为 [UnityHttpService](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs)、[样本测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs)、[门禁](../../Tools/Scripts/run_unity_tests.sh)和重建的分析器。内置传输按单次尝试检查真实时间，截止后首次观察到的完成也丢弃。自定义 IHttpTransport 仍须自行实现时限。见[时限与限制](../../Docs/modules/platform-matrix.md)。

- 门禁 (`ValidationEvidence/eeb14372/Gates-summary.txt`, pruned) 215 项 .NET、23 项 Go -race 通过。工具 (`ValidationEvidence/eeb14372/Node-summary.txt`, pruned) 12 项通过。Editor (`ValidationEvidence/eeb14372/Editor-summary.txt`, pruned) 13 + 2 + 50 项通过，跨进程发奖保持一笔、7 宝石。Network_StalledLoopback_Timeout_And_Cancel_While_Paused 在 timeScale 为零时向本机只监听不响应的服务请求，单次 1 秒、无重试，断言 0.75–3 秒返回失败、状态 0。第二次请求主动取消得到 OperationCanceledException。Editor 此项不区分原生与兜底超时。
- 抖音导出 (`ValidationEvidence/eeb14372/Douyin-summary.txt`, pruned) 主目录 854,532 字节。运行副本 (`ValidationEvidence/eeb14372/Douyin-runtime.json`, pruned) 12 文件、测试 ID 一致。工具 subpackage ready 确认数据 a4ac1801731c36a5、Wasm fb486e11d4d564ec。两次对照前后都核对工程原值 urlCheck=true，仅本机联调临时关闭，结束取消豁免并编译，文件与原始备份逐字节相同。

- 微信导出 (`ValidationEvidence/eeb14372/WeChat-summary.txt`, pruned) 主目录 1,247,790 字节。运行副本 (`ValidationEvidence/eeb14372/WeChat-runtime.json`, pruned) 65 文件及测试 ID 一致，项目与私有配置均维持校验关闭。完整重载后普通业务操作有效。P1 首触专项暂停，不据此关闭。
- Editor (`ValidationEvidence/eeb14372/Editor-inputs.json`, pruned)、微信 (`ValidationEvidence/eeb14372/WeChat-inputs.json`, pruned)、抖音 (`ValidationEvidence/eeb14372/Douyin-inputs.json`, pruned) 经冻结副本 orbit-baseline.cjs compare 复核 921 项输入和解析依赖相同。基于 b342097 干净副本叠加 4c78fc5 的四个文件并重建分析器。工作区其余差异不在验证范围。

### 抖音请求时限对照

在独立的本机 [Go 入口](../../Server/hcgf-bff/cmd/hcgf-bff/main.go) 副本加计时中间件。仅无查询参数的 GET /v1/dev/meteor 在转发给原路由前等待 9 秒或上下文取消。鉴权、503、存档不注入延迟。Go 监听回环 HTTPS 49690，开发身份、初始空库、间隔 6。两包单次时限 5 秒、重试 0。下表时间是工具点击到界面采样的间隔，非帧级耗时。Go 时间记录与 SQLite 汇总 (`ValidationEvidence/eeb14372/Deadline.txt`, pruned) 仅含路径、耗时及计数。

| 操作 | 结果 |
| --- | --- |
| Live Ops → Config Lab → BFF 503 | 旧包 77ec2e4a 在 19.9 秒仍等待，23.5 秒看到 503。新包首次请求 4.5 秒仍等，8.4 秒已提示 BFF unavailable，第二次也退出等待。两次超时的鉴权随后均到达 Go。再次手动请求得到 503，旧配置保持 Drop 2 |
| 已鉴权后按 Fetch，等待超过 9 秒 | 旧包 Go 耗时 9.001 秒，约 12 秒采样已应用 go-6，超时保护失败。新包 Go 耗时 9.001 秒，4.3 秒仍在等，7.4 秒显示 BFF unavailable，10.6 及 17.6 秒仍是 Drop 2。通过 |
| 移除等待后 Fetch → BFF 503 → Back to Merge → Cloud Sync CAS 两次 | go-6 生效，503 保留 6。云档 v1 → v2。恢复校验后再同步，21100、network_unavailable。两轮累计会话 4，HotProgress 仅一行 v2 |

此修复限制客户端等待，未消除开发工具首次连接延迟。超时不等于远端取消，迟到的鉴权会话也可能落库。不得无条件重发非幂等交易。真实登录、正式域名与真机仍待复验。其余历史平台交互未按此版全部重跑。

### 微信请求时限与跨端冲突

同一 Go 临时服务及数据库，服务与 SQLite 记录见对照日志 (`ValidationEvidence/eeb14372/Deadline.txt`, pruned)。W 正常进入大厅，Cloud Sync CAS 返回 cloud_version_conflict。前一轮微信未进 Config Lab 的缺口在本版补测。

| 操作 | 结果 |
| --- | --- |
| Live Ops → Config Lab → BFF 503 → 延迟 9 秒的 Fetch | 明确 503 时保留 Drop 2。慢请求 3.9 秒仍在等，Go 在 5.0003 秒观察到取消，6.7 秒界面 BFF unavailable，17.8 秒仍为 2。未区分宿主原生超时与客户端兜底 |
| 撤除延迟再 Fetch → 关闭服务再 Fetch → 同库以间隔 5 重启再 Fetch | 首次 go-6。停服显示 BFF unavailable，保留 go-6，未误报 HTTP 500。重启后 go-5 生效 |
| Live Ops → Save Lab → Restore Board → Back to Merge → Cloud Sync CAS | Local board differs. Kept both. 本地 105 分、1735 币、200 模拟付费币。再同步得到 restore_required，未再向 Go 写入。会话总计 5，HotProgress 仍一行 v2，未覆盖 T 的版本 |

临时服务已停、私钥已删除，W 两份配置及 T 工程配置与各自原始备份一致。逐文件核对已归档输出哈希、运行证据、原导出和物理路径，并检查进程和打开文件后，仅删除 16 份冗余抖音校验克隆，保留原导出和工具工程。涉及 520d52e2、64e36d5f、7f0c7b45、0e4b1e3f、dc50e133、77ec2e4a、86a55d41、aa53ee33、7c62098f、fd11fbb1、dfe2d9c7、a2f66de6、d827c633、a2966ca3、7ef1a6d6、6d64a876。卷可用 KiB 从 4,254,600 到 5,393,040，约增加 1.09 GiB。导出退出后清理无锁无占用的 PackageCache、Artifacts 与 Bee/artifacts，T 2,699,824 → 5,119,260，W 2,631,500 → 4,816,744。隔离源码副本两份 PackageCache 为 4,815,140 → 4,833,180。仅统计清理窗口卷变化，最后约 4.58 GiB 可用。

## 基线 77ec2e4a

2026-12-26，提交 5a35d64。取 81d354a 的干净副本叠加该提交的两处 C# 修改并重建分析器。和 [7ef1a6d6](#基线-7ef1a6d6) 相比输入差异仅为分析器 DLL、[MeteorSource](Assets/Game/Bootstrap/MeteorPolicy.cs)、[PlayMode 测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs)。旧版存档、账号迁移、订单与奖励记录仍按原版引用。本轮不重计这些平台路径。

[Config Lab 复验步骤](README.md#config-lab-本机-go-配置分发)。开发接口只声明 401、404、503 三种错误。小游戏断连也可能合成 500，因此其他失败统一提示 BFF unavailable。真实的未约定 500 同样只显示通用提示，需对照网络与服务日志。未修改通用 HTTP 状态码、鉴权或支付语义。

- 离线门禁 (`ValidationEvidence/77ec2e4a/Gates-summary.txt`, pruned) 215 项 .NET 和 23 项 Go -race 通过。工具测试 (`ValidationEvidence/77ec2e4a/Node-summary.txt`, pruned) 12 项通过。首次 Go 缓存受限，切换临时缓存复跑。
- Editor (`ValidationEvidence/77ec2e4a/Editor-summary.txt`, pruned) 首次在进入 PlayMode 时停在 FindXcodeApplications → MDQueryExecute。隔离副本的 Unity 可执行文件与原安装逐字节一致，仅保留 Mac 与 WebGL 模块，输入复核相同。重跑 all 通过 13 + 2 + 49 项，含本地 Go 503 完整提示、重试、冻结与玩法。三次独立进程的发奖记录、宝石、会话依次为 1/7/1、1/7/2、1/7/2。
- 微信导出 (`ValidationEvidence/77ec2e4a/WeChat-summary.txt`, pruned) 主目录 1,247,790 字节。运行副本 (`ValidationEvidence/77ec2e4a/WeChat-runtime.json`, pruned) 65 文件和测试 ID 一致，原有两处域名校验均关闭。Stable 2.01.2510280、iPhone 12/13 Pro 75% 完整重载见 Loaded、1735 币。窗口位置变化，复点 Live Ops 仍未进入。普通编译也未进入，Config Lab 的新提示未验。保留 [P1 兼容性限制](#本地退出检查)。

- 抖音导出 (`ValidationEvidence/77ec2e4a/Douyin-summary.txt`, pruned) 主目录 854,532 字节。运行副本 (`ValidationEvidence/77ec2e4a/Douyin-runtime.json`, pruned) 12 文件和测试 ID 一致。控制台 subpackage ready 读到数据 142aa50b9526a31e、Wasm 4b6e12ae94b2a4bf。三端 E (`ValidationEvidence/77ec2e4a/Editor-inputs.json`, pruned)、W (`ValidationEvidence/77ec2e4a/WeChat-inputs.json`, pruned)、T (`ValidationEvidence/77ec2e4a/Douyin-inputs.json`, pruned) 经冻结副本 orbit-baseline.cjs compare 核对，921 项输入及解析依赖相同。仅代表本轮冻结输入。

抖音开发者工具 → Live Ops → Config Lab，本机 HTTPS 49690，开发身份，独立 SQLite。下表为人工可见的界面、工具日志及进程观察。用 SELECT count(*) FROM sessions 检查会话数。服务仅记录启动日志，未以此推断每个 HTTP 响应。

| 操作 | 预期与实际 |
| --- | --- |
| 开启工程调试豁免后编译，按 BFF 503 | 初始 Drop 2。首次请求等待数十秒，等待期间会话 0。随后 HTTP 503. Kept previous values.，仍为 2。首连耗时待查 |
| Fetch，核对后关闭回环服务 | BFF applied，go-6、Drop 6，会话 1。核对进程退出 |
| 停服再 Fetch | 工具 ECONNREFUSED，界面 BFF unavailable. Kept previous values.，go-6、Drop 6 不变，无 HTTP 500 误报 |
| 同库以间隔 5 重启，Fetch，再按 BFF 503 | 成功更新 go-5、Drop 5。再次 503 保留 5 |
| 取消豁免并编译，Cloud Sync CAS | 工具 21100、url not in domain list，界面 network_unavailable，会话仍为 1。此项只验证拒绝路径 |

本次接手时 T 校验关闭，与上次归档不同。确认仅 urlCheck 变化后先通过工具恢复开启并与原始文件逐字节比较，再进行上述操作。结束复核复选框为 0、工程文件与原始开启值相同，W 两份配置未变。未改全局设置。临时服务已停、私钥已移除。正式域名与受信证书未验。

本次仅清理确认归属、退出、无锁和无打开文件的缓存，保留运行工程、导出、失败栈、日志和数据库。卷可用 KiB 在历史 Studio 第三副本、W、T 三次清理 PackageCache、Artifacts、Bee/artifacts 前后分别为 3,263,888 → 3,393,584、3,138,788 → 5,342,224、2,249,700 → 4,653,744。冻结副本两份 PackageCache 为 4,577,776 → 4,587,420。清理窗口合计净增约 4.53 GiB，受并行写入与共享块影响。结束约 4.38 GiB 可用。

## 基线 7ef1a6d6

2026-12-26，提交 e8b619b 对应的构建输入。使用 50cfdc0 的干净副本，加上两个导出脚本、共享纹理处理与基线采集变更，隔离重建分析器。用该副本的 orbit-baseline.cjs compare 对照 Editor (`ValidationEvidence/7ef1a6d6/Editor-inputs.json`, pruned)、微信 (`ValidationEvidence/7ef1a6d6/WeChat-inputs.json`, pruned)和抖音 (`ValidationEvidence/7ef1a6d6/Douyin-inputs.json`, pruned)，921 项输入和解析依赖一致。当前工作区另有未提交的 Unity 设置、锁、分析器和资源差异，直接对工作区比较不匹配，结论限于冻结副本。与 6d64a876 相比，除工具与重建 DLL 外仅改 Forge 测试。沿用原玩法和可选安装器的专项记录，W/T 本轮主要复验启动、存储和网络。

- 全量门禁 (`ValidationEvidence/7ef1a6d6/Gates-summary.txt`, pruned) 的 .NET 215 项及 Go race 23 项通过。导出与基线检查 (`ValidationEvidence/7ef1a6d6/Node-summary.txt`, pruned) 30 项通过。Unity 回归 (`ValidationEvidence/7ef1a6d6/Editor-summary.txt`, pruned) 主工程 13 + 2，样本 49 通过。E/G 包括会话隔离、校时、归档冲突、游客迁移、开发订单丢确认、配置失败重试。发奖三次启动为 1/7/1、1/7/2、1/7/2。
- W 首轮导入停在回收阶段，采样见 fork 锁等待。核对路径与进程树后停止该隔离实例。新副本仅为构建进程设置 MallocXzone=0 后成功，未证明因果。微信转换后与抖音旧问题一致，4×3 RGBA8 三层视图实测仅 48 字节，应为 144。[共享修复](../../Tools/Verification/WebGL/texture-depth.cjs) 只改导出脚本的已知三维视图。W (`ValidationEvidence/7ef1a6d6/WeChat-textures.txt`, pruned)、T (`ValidationEvidence/7ef1a6d6/Douyin-textures.txt`, pruned) 各 12 种长度及偏移通过，空指针和缓冲区偏移也复核。非默认跨层布局未验。
- W 导出 (`ValidationEvidence/7ef1a6d6/WeChat-summary.txt`, pruned) 主目录 1,247,790 字节，运行副本 (`ValidationEvidence/7ef1a6d6/WeChat-runtime.json`, pruned) 65 文件及测试 ID 匹配。数据 9f7e3a4900cb1430，8,009,014 字节。完整重载首点 Live Ops 成功，日志筛选未见 texImage3D，尚有 GL_TEXTURE_RECTANGLE_ARB。前版原包首触失败仍未排除。微信原有工程及私有域名校验均为关闭，本轮未改。
- T 导出 (`ValidationEvidence/7ef1a6d6/Douyin-summary.txt`, pruned) 主目录 854,532 字节，运行副本 (`ValidationEvidence/7ef1a6d6/Douyin-runtime.json`, pruned) 12 文件及测试 ID 匹配。工具实际加载数据 999916749f7cf0a5，Wasm f1a01cfe514747b3。仅该临时工程启用调试域名豁免，结束撤销并 Compile，复核 checkbox 0、项目文件与原值相同、回环鉴权 21100、界面 network_unavailable，数据库无变化。两端均未验证正式域名、真机首包和真机内存。

### 同版双端本地服务

[复验入口与配置](README.md#本机-https-联调) · 服务端 SQLite 汇总与查询 (`ValidationEvidence/7ef1a6d6/Go.txt`, pruned)。本机 HTTPS 49690，开发身份，W 使用空库，T 从前版独立库 (`ValidationEvidence/6d64a876/Douyin-Go.txt`, pruned)升级。只比对各实验作用域的增量。真实平台登录、支付、广告验签均不在本组结果内。

| 操作与预期 | 实测与限制 |
| --- | --- |
| Live Ops → Save Lab → Host Slots，重建模型读回 | W 14 → 15，10218 KiB。T 16 → 17，unknown。前版[双槽故障注入](#双槽故障注入)已验证拒写和静默丢写 |
| Cloud Sync CAS、Restore Board、Race 六步、Cloud Move | W 同步 v1，客户端及服务端分别重启后 Board matches v1。T 读回旧包棋盘 v1。两端均收到冲突禁止直接重试、合并三徽章、错误凭证拒绝、再次读回 v2。每轮新实验各增加一对游客和正式实验身份关联，重放不重复迁移。T 首次连接曾等待数十秒，未关闭超时体验 |
| Debug Lab → BFF，Config Lab → BFF 503 → Fetch | 两端 ServerAnchored。503 保持 Drop2，随后 W go-6、T go-5。W 真停服后保留 go-6，服务同库重启改为 go-5 后生效。T 停服对照见[前一轮](#抖音本机联调补测)。两端断连时 HUD 都显示 HTTP 500，不能据此判定服务器实际返回 500 |
| Order Lab → Reserve Pack、Poll、Check Wallet、Catalog、Bundle、DropAck、Recover 两次、Check Wallet | 两端同键复用、跨渠道拒绝，待推送钱包 0/0。开发回执 2000/50，丢确认恢复后 2000/550，Pending 1、Ack 3。各新增一笔待推送、两笔开发已支付 |
| Mixed 三次，Resume Grant 后重启 | 两端 Mixed 从 7/0 到 7/4 再到 7/4。W 远端 7 本地 0 后重编两次，先 Auto Recovered 7/4，再 Already applied Stars 4。T 旧版已完成两次重编，本次升级仍 Already applied。各数据库 resume_v1 只有一行，未重发 |

本轮清理仅涉及经路径、进程和打开文件核验的临时缓存。停滞 W 导入副本保留锁、日志和栈，移除失效缓存，卷可用 KiB 4,958,792 → 6,727,468。完成后 W、T 的 Library/PackageCache、Artifacts 与 Bee/artifacts 分别为 4,022,028 → 6,205,520、3,520,960 → 5,936,204。门禁副本两份 PackageCache 清理为 5,924,124 → 5,935,900。最后约 5.66 GiB 可用。保留导出和工具工程。临时服务已停，私钥已删除。

## 基线 6d64a876

2026-12-26，冻结源码 `eeb4f2b`，用相同的重建分析器导出。对比 E (`ValidationEvidence/6d64a876/Editor-inputs.json`, pruned)、W (`ValidationEvidence/6d64a876/WeChat-inputs.json`, pruned)、T (`ValidationEvidence/6d64a876/Douyin-inputs.json`, pruned) 的 921 项输入和依赖锁一致。平台 SDK、项目设置和输出不同。门禁 (`ValidationEvidence/6d64a876/Gates-summary.txt`, pruned) 复用已核对的 919 项输入对应的离线结果，.NET 215 项、Go race 23 项。新增的两个抖音脚本另随导出验证。相对 a2966ca3，另四处变化为分析器、Go 路由和测试、抖音导出脚本。重测两个宿主、存档和图形。未重测的录制、侧边栏、振动和 Device 降级只保留原版本的证据。

| 路径与复验 | 本次观察 | 边界 |
| --- | --- | --- |
| Unity 隔离运行 (`ValidationEvidence/6d64a876/Editor-summary.txt`, pruned) 与 49 项样本用例 (`ValidationEvidence/6d64a876/PlayMode-cases.txt`, pruned) | 主工程 EditMode 13、PlayMode 2，样本 49 全过。E/G 发奖三次启动，操作数、宝石、会话数依次 1/7/1、1/7/2、1/7/2 | 开发订单，不含商店验证 |
| W 导出 (`ValidationEvidence/6d64a876/WeChat-summary.txt`, pruned) 与 运行目录 (`ValidationEvidence/6d64a876/WeChat-runtime.json`, pruned) | 测试 ID 和 65 文件一致，主目录 1,247,774 字节。Stable 2.01.2510280 换包普通编译报 fileSize=0、mismatch data size。Reload This Project 后日志为 8,009,014 字节，Loaded 首击 Live Ops 成功。同包普通编译再次加载成功，首击 Samples 成功 | 均未预触或切后台。换包后须重载并核对数据量。保留 GL_TEXTURE_RECTANGLE_ARB 告警。两次成功不能排除历史首触失败 |
| T 导出 (`ValidationEvidence/6d64a876/Douyin-summary.txt`, pruned) 与 运行目录 (`ValidationEvidence/6d64a876/Douyin-runtime.json`, pruned) | 测试 ID 和 12 文件一致，主目录 854,532 字节。清编译缓存后仍见旧包，Refresh 后数据 a744cdedf3a09428、Wasm f1a01cfe514747b3，首击 Live Ops 成功。自动调整纹理深度，12 项视图检查 (`ValidationEvidence/6d64a876/Texture.txt`, pruned)，未见 texImage3D 错误 | 仍有 6 条 getInternalformatParameter 告警。不代表平台审核包体或真机 |
| W/T Cargo、Slide，按[同一序列](#微信重载与三端玩法对照) | 5 → Undo → 0 → Redo 后 P=0、1 步、Redo no。两关分别 2、5 步 Delivered。Slide 依次点 1、4、5、8 后 Solved，返回 Merge | 本地玩法，未请求 G |
| W/T Samples → Play Forge Expedition，第三关 Charge → Fire → Shield 后 W 普通编译、T Refresh | 两端均恢复 Boss 20、HP 13、能量 0、体力 0。蓄力两次、防御、开火、蓄力、开火，三关分别加 20、40、60。W 第 9 轮 1615 → 1735 币，24 → 27 胜。T 第 8 轮 1165 → 1285 币，21 → 24 胜 | 宿主本地恢复，未验证写满和真机强杀 |
| W/G Live Ops → Save Lab → Race 连按六次，SQLite 复核 (`ValidationEvidence/6d64a876/WeChat-Go.json`, pruned) | A v1、B 冲突且禁止原样重试、合并 v2、读回 3 枚、C/D 错误凭据拒绝、再次读回 v2。完整性 ok，1 会话，仅 ColdArchive v2，HotProgress 和 CommercialLedger 各 0 行 | 本机 HTTPS、开发身份、W 原有调试配置。服务已停并移除临时私钥。T 后续见[调试联调](#抖音本机联调补测) |
| [可选安装器补丁](../../Tools/Verification/Patches/YooAssetProviders.patch) 按 [说明](README.md#trail-切换到-yooasset) 分别执行离线和本机远程模式 | 两次各 49 项及安装器标记 (`ValidationEvidence/6d64a876/YooAsset.txt`, pruned)，资源和场景契约由生成安装器注册并共享租约。热缓存复用，主备 503 后仅恢复缺失的 marker 包 | 额外源码差异见 881d6f7，SDK 2.3.18。仅 E 专项，默认工程仍走 Local。未验 Player 自动选择和公网 CDN |

清理前确认本次隔离工程退出、无锁、路径与打开文件。仅删除 T、W 的 Library 构建缓存及冻结副本主工程、样本、可选变体的 PackageCache。卷可用 KiB 分别从 5,106,972 到 7,709,652、5,007,396 到 7,195,460、7,202,920 到 7,221,960。三次窗口净增合计约 4.59 GiB，最后约 6.89 GiB 可用。卷同时有其他写入，未按目录大小推算。保留导出、开发者工具工程、日志、源码和失败复现。

### 抖音本机联调补测

2026-12-26，T 4.27.0.1，iPhone 15 Pro 67%，运行包 (`ValidationEvidence/6d64a876/Douyin-runtime.json`, pruned) 6d64a876 对照同版 G，本机 HTTPS 49690，独立 SQLite，开发身份和模拟渠道。仅为该项目临时开启调试豁免，完整 Compile 后生效。关闭豁免并重编后复现 21100，项目配置与操作前逐字节一致，12 个运行文件和测试 AppID 复核一致。未改系统信任。见查询及结果 (`ValidationEvidence/6d64a876/Douyin-Go.txt`, pruned)。

| 路径 | 检查和观察 |
| --- | --- |
| Cloud Sync CAS → Save Lab → Restore Board | 校验开启或只 Refresh 时 /v1/auth/session 被 21100 拒绝，库内 0 会话。完整编译后首次等待较长，重复点显示 busy。最终 HotProgress v1 长度 104，客户端重编和服务重启后均 Board matches v1 |
| Save Lab → Race 六次，Cloud Move 两次 | A v1 → B 冲突禁止原样重试 → 合并 v2 → 三徽章 → C/D 错误凭据拒绝 → 再次验证 v2。ColdArchive v2 为 Bw==。迁移显示 guest v0、member v1、replay OK、stale blocked。库内只有一次迁移和一个关联 |
| Debug Lab → BFF | 游戏时钟显示 ServerAnchored。该面板的独立练习时钟仍要求 Anchor，不能据此推断服务端领取防重 |
| Order Lab → Reserve Pack、Poll、Check Wallet、Catalog、Bundle、DropAck、Recover 两次 | 同键复用，竞争渠道 order_pending，待推送无发奖。开发回执 2000/50，丢确认后 2000/550，恢复后 Pending 1、Ack 3，复点不变，钱包匹配。数据库一笔预订单待支付，两笔模拟收据已支付 |
| Mixed 三次 → Resume Grant → 完整编译两次 | 混合奖励从 7/0 到 7/4，再次仍 7/4。启动恢复先 Auto Recovered 7/4，再 Already applied Stars 4。bonus 和 resume_v1 各一行，两个独立钱包各 7 |
| Config Lab → BFF 503 → Fetch → 停服再 Fetch → 同库改间隔重启 → Fetch | 503 保持 Drop2。成功切到 go-6。真实停服时控制台 ECONNREFUSED，旧值保留。界面显示 HTTP 500，无法据此区分连接拒绝和真实服务器错误，需改进诊断。重启切到 go-5 |

### 双槽故障注入

W/T 使用 6d64a876 测试目录的临时副本差异，只针对 [Host Slots](README.md#host-slots-操作步骤) 的 com.studio.savelab、probe、slots_v1，HotProgress 双槽。诊断仅改变导出副本中的一次调用。复验后还原两端原包并逐文件比对。未填满设备，未模拟其他玩家的写入。

- T 在 _StarkStorageSetStringSync 只跳过探针第二次写入，其他调用正常。11 → 12 走槽 0，跳过槽 1 后 Indeterminate / save_recovery_required，重新打开模型后 12 → 13 走槽 1，13 → 14 走槽 0。撤销诊断并刷新，14 → 15 → 16。诊断读到 tt.getStorageInfoSync 的 currentSize/limitSize 为 14/10240，TTSDK 6.9.4 的 PlayerPrefs 适配仍显示 unknown。
- W 在探针读取的同一调用栈仅一次把 GetStorageInfoSyncOption 的 currentSize 改为 limitSize，原始为 22/10240。首点 NotCommitted / storage_capacity_exceeded，未见写入。再次点击依次写槽 1、0，12 → 13 → 14，剩余 10218 KiB。另一次原包重载后首击 Live Ops 和小幅拖动均未进入，仍保留首触失败。

### Forge 逐招回滚

按[连招回滚与重试](README.md#连招回滚与重试)复验。W 和 T 沿用 6d64a876，操作后重跑 orbit-runtime.cjs，两份报告均与归档逐字节一致。E 的增量仅更改 PlayMode 测试及重建分析器，未更改玩家运行代码。战斗为本地逻辑，G 不适用。

| 复验 | W 和 T 现场观察 |
| --- | --- |
| Samples → Arcade → Forge Duel。能量不足分别发生在首招、第二招、末招 | 三次均显示 Low energy 和 Turn undone，计划顺序保留，Boss 18、You 8、Energy 1、Block 0、Hit 4。第二招失败前可见 Block 5，结算后归零 |
| Back → Shield → Fight → Stop，再点 Fight | 取消时计划 Charge、Fire、Shield 保留。重放后 Boss 8、You 8、Energy 0、Block 0、Hit 7，槽位清空。只核对了一次停止，未精确定位停止帧 |
| 第二回合 Cut、Shield、Shield 失败，Clear 后 Charge、Charge、Fire | 回退到第二回合的 8、8、0 与 Hit 7，未重置关卡。重试击败首领 |
| 从 Live Ops 再开一局，按两回合通关顺序获胜，连点两次 Fight，返回 Live Ops | W 任务 83 → 84、经验 5000 → 5050、活动 100 → 101，金币 1735。T 任务 81 → 82、经验 4250 → 4300、活动 85 → 86，金币 1285。各只结算一次 |

E 增量 163af9a9，基于 69fc6d6 的[按钮回归](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs#L427)。三招分别失败，三次在指定招式 Casting 期间点 Clear、Fight、Stop，逐次核对计划和五个战斗数值，再验战败、重试、三关与退出。见结果和变更输入 (`ValidationEvidence/163af9a9/Forge.txt`, pruned)。只覆盖该玩法能触发的能量不足和取消，未注入撤销实现自身抛错。

### 历史证据复用

对比 a2966ca3 输入 (`ValidationEvidence/a2966ca3/Editor-inputs.json`, pruned) 与 7f0c7b45 (`ValidationEvidence/7f0c7b45/Editor-inputs.json`, pruned) 有 5 个变动，涉及抖音桥、Device、HUD、测试及分析器。故采用本次回流、录制、降级和首触结果。对比 7c62098f (`ValidationEvidence/7c62098f/Editor-inputs.json`, pruned) 有 11 个变动，还包括组合根、网络、云档和 Go 路由等。Cargo 核心与命令历史未变，可参考双端玩法结果，界面和网络不外推。fd11fbb1 (`ValidationEvidence/fd11fbb1/Editor-inputs.json`, pruned) 相差 40 项，YooAsset 仅保留专项记录。

历史缓存复核覆盖 consent、budget、move、pool、adguard、native 六个专项。核对各自 Editor 证据、隔离测试结束记录、工程路径、锁及打开文件，只移除 7 对主工程与旗舰副本内部的 Library/PackageCache，保留所有源码、日志、复现材料、当前构建和独立编辑器。14 份缓存目录合计 23,878,120 KiB，卷可用空间从 8,661,976 到 8,762,476 KiB，净增加约 98 MiB，余约 8.36 GiB。目录统计不代表实际释放量。仍在写日志、留锁或来源不确定的副本及共享缓存均未动。

### 微信重载与三端玩法对照

2026-12-26，W Stable 2.01.2510280，iPhone 12/13 Pro 75%。运行目录 (`ValidationEvidence/a2966ca3/WeChat-runtime.json`, pruned) 在原包操作前后及撤销诊断后均重新比对，65 个文件和测试 AppID 匹配。日志数据包 8,009,014 字节。保留原有工程配置。T 使用[纹理增量包](#抖音三维纹理增量回归)，E 见用例 (`ValidationEvidence/a2966ca3/PlayMode-cases.txt`, pruned)。本组走本地游戏和宿主存储，未请求 Go，未切 Home。

| 入口 | W 原包实测 | 对照 |
| --- | --- | --- |
| Cargo 从 0 编号 | 5、Undo、0、Redo 后 1 步，P 在 0、Redo no。Undo、5、6 两步交付。Next Level → 9、13、14、10、6 第二关五步交付 | T 同路径，E StandaloneFlagshipScene 另断言重复交付不增进度 |
| Live Ops → Trail → Slide | 依次点数字 1、4、5、8 后 Solved。Merge 恢复合成棋盘，再进为首关初始局面 | T 同路径，E Trail_Slide_Single_RoundTrip |
| Samples → [Play Forge Expedition](README.md#forge-expedition-综合示例) | 原存档第 8 轮第 1 关，甲 3、体力 3、21 胜、1495 币。按表连过两关，1515 → 1555 币。第三关 Charge、Fire、Shield 后体力 0，Boss 20、HP 13、能量 0。退回大厅再进与重新编译再进都显示 Battle resumed，未重复扣体力。Charge、Charge、Shield、Fire、Charge、Fire，+60。再编译读回第 9 轮第 1 关、24 胜、1615 币、甲 3 | T 另验战败与自动恢复，E Expedition 三项。两端均为已有档，未覆盖新手购买护甲 |

**首触仍不稳定。** 坐标为本次工具窗口的观察值。无预触、无后台切换，等待 Loaded 再操作。

| 对照 | 结果 |
| --- | --- |
| W 普通编译，Live Ops 可见中心按住 170 ms 释放 | 仍为 Home 3。同按钮内横拖 5 px 进入。另两次编译后首次分别用 1 px 和起止同点的拖动动作，均进入。不能用拖动替代单击验收 |
| 追加本地诊断脚本两轮 | 首轮输入控制台过滤词后点，第二轮编译后直接点。均进入，原生 down/up 0/0 → 1/1，show 1、hide 0。撤销诊断并普通编译，首次单击同样进入 |
| 原包 Project → Reload This Project 两轮 | 可见中心约 (277,228)，单击后仍是 Home 3。宿主模拟器上沿与按钮一起上移约 20 px，中心变为 (281,209)，再点进入。第二轮多次截图确认首点前画面已稳定 |
| 第三次完整重载，仅在加载中点工具标题栏 | 窗口图像顶部原有约 23 px 系统栏，聚焦后不再包含该栏。Loaded 后按当前可见中心首次单击进入。无画布预触。与[此前窗口激活后仍失败](#侧边栏与录屏)并存 |

窗口取景变化可以解释部分坐标偏差，不能解释[独立原生画布零事件](#w-原生画布对照)。保留真实鼠标、真机首触复验。禁止按此偏移修正游戏输入。

### 双端触感回归

Samples → Puzzles → Prism。[玩法](Assets/Game/Features/Stages/PrismUseCase.cs) 先发送结果，再按反射次数发送轻反馈。[服务](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) 在调用驱动前累加 PlayedCount，Buzz 只证明服务接受的次数。以下另查宿主。测试结束恢复 W Off/Strong、T On/Normal 及控制台筛选。

- W 原包首关 On/Strong，先漏射再转末镜通关，均为 Hits 3、Buzz 1/4。为确认[微信驱动](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs)，仅在 IDE 临时副本 game.js 末尾追加 [OrbitInput](../../Tools/Verification/WeChat/input-trace.js) 和观察器。对 wx.vibrateShort、wx.vibrateLong 转发原参数，记录方法、强度和 success/fail 并转发原回调。未记录触点、身份或平台返回内容。原文件 SHA-256 为 `c529ad617bd405f4b4cb148552b1e600449b49b2e7a36fc09a19d6561be342a2`，恢复后逐字节与导出一致并重编译。
- W 观察副本按说明转镜。Off 首关 Buzz 0/4，无宿主调用。开启时另有一次 heavy 成功。第二关通关 1/6，medium 成功。第三关不转镜连发两次，依次 heavy 短振与长振成功，Out of shots。Retry 后八反射 1/9，medium 成功。Strong 将 Success 映射为 Medium。
- T [驱动](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) 用 TT.Vibrate 传时长。控制台过滤 vibrate，首关 On 1/4，一条 vibrateShort:ok。关闭后第二关 0/6，日志无新增。再开启，第三关两次漏射后 Out of shots，新增两条短振成功。Retry 后 1/9，Beam complete。未验证物理振感、精确时长或后台振动行为。

### 抖音三维纹理增量回归

修复提交 `4acdef0`。隔离副本执行 verify_all.sh 通过 215 项 .NET、22 项 Go -race。run_unity_tests.sh all 通过主工程 13 + 2 项、独立工程 49 项，逐项与既有清单 (`ValidationEvidence/a2966ca3/PlayMode-cases.txt`, pruned)一致。三进程发放记录、宝石、会话分别为 1/7/1、1/7/2、1/7/2。Node 验证 11 项通过。进程退出并确认无占用后清理本次两个 PackageCache 克隆，卷可用空间 8,483,128 → 8,494,056 KiB。

2026-12-26，在 原始抖音开发导出 (`ValidationEvidence/a2966ca3/Douyin.json`, pruned) 的独立副本上运行[导出后处理](../../Tools/Verification/WebGL/texture-depth.cjs)和 [check-export](../../Tools/Verification/Douyin/check-export.cjs)，未重新编译 IL2CPP。增量校验 (`ValidationEvidence/a2966ca3/Douyin-texture-depth.json`, pruned) 仅替换 webgl.framework.js 哈希后重新计算输出摘要，用 orbit-runtime 比对 12 个文件和测试 AppID，域名校验保持开启。原始清单仅对应修改前的导出。W/E 未使用此转换。

- Unity 原始调用使用 heap 和偏移。TTSDK 6.9.4 转换后调用二维视图函数，忽略 depth。取导出函数在 Node 中以模拟 GL 接收数据。RGBA8 4 × 3 × 3、偏移 64，修前 48 字节，预期 144，修后 144。对 texImage3D 与 texSubImage3D 分别验证深度 1、3、0，单通道元素 1 和 4 字节，另验 null 和缓冲区偏移。此对照只验证传参。支持范围见[平台说明](../../Docs/modules/platform-matrix.md#抖音开发包)。
- T 清编译缓存再 Compile。数据分包 36a30386c26dfbdf，代码分包 e67f1f96d5e8cc93，平台就绪。按 INVALID 筛选，未再见 texImage3D INVALID_OPERATION。余 6 次 INVALID_ENUM 均位于 webgl.framework.js 第 14323 行。短暂记录 getInternalformatParameter 返回 null 时的实参，target 36161、pname 32937，internalformat 依次 36756、36757、36759、36760、36761、36763。对应 Unity 自带 GLES 头文件的 GL_RENDERBUFFER、GL_SAMPLES 和 R、RG、RGBA 的 8 位及 16 位 SNORM。Unity 原始导出同样有该查询，返回 null 即退出。未屏蔽告警或伪造支持。移除日志并复编，仍为六条。未确认真机支持或像素正确性。
- T 首点 Cargo → 5、Undo、0、Redo，P 仍在 0，1 步、不可重做。Undo、5、6 后 Delivered，Next Level → 9、13、14、10、6，第二关 5 步 Delivered。Samples → Systems → Trail → Slide，点 1、4、5、8 后 Solved。Merge 返回，重入首关可见初始布局，再次退出。未观察到画面缺失或新增 INVALID 告警。
- T [综合远征](README.md#forge-expedition-综合示例) 从第 7 轮、18 胜、1045 币、3 体力出发。前两关获得 20 和 40 币。第三关不防御战败，1105 币、20 胜，体力 0 时 Fight 提示 Resting。停留至 Stamina restored，1 体力重战，按说明两次 Shield 后通关，获得 60 币。Compile 再进入，仍为第 8 轮第 1 关、21 胜、1165 币、护甲 3。使用已有存档，未触发广告或购买。

## Go 存档必填字段与权益对照

2026-12-26。Go 服务修复 `3a10b52`，独立 HTTP 回归 `f08310d`。原 a2966ca3 微信包 (`ValidationEvidence/a2966ca3/WeChat-runtime.json`, pruned) 未重新导出。服务端代码有变化，本节是增量证据，不能替代同一源码全平台验收。

修复前 (`ValidationEvidence/bff-3a10b52/before.txt`, pruned)，对已保存 AQID 的 v1 只传 expectedVersion=1，PUT 和 POST 都返回 200 并覆盖成空 v2。省略版本也会误建冷档。[处理器](../../Server/hcgf-bff/internal/httpapi/router.go) 现在区分缺字段和显式零值。已覆盖的旧数据不会自动恢复，需从有效副本找回。此检查不判断有效业务内容，显式空字符串仍可写入。

| 复验 | 预期与观察 |
| --- | --- |
| [Go 回归](../../Server/hcgf-bff/internal/httpapi/router_test.go) → TestSaveRequiredFieldsPreserveLastGoodVersion | 两种写法均拒绝漏传、null、负版本，旧档仍为 v1。冷档显式 0 和空字符串成功，热档正常更新。见门禁 (`ValidationEvidence/bff-3a10b52/after.txt`, pruned) |
| [本地联调](README.md#本机-go-联调) → [独立 HTTP 客户端](../../Tools/Verification/orbit-bff.test.cjs) | Node 22 通过回环 TCP 连接实际 Go 进程。A 先 PUT 再 POST，B 反向。无会话 401，缺字段等 400，账本与无效凭证 403，读回 v1 未变。旧版本 409 返回原文档，按 v1 写入成功。重启服务后 A、B 分别读回 Bw==、BQ== 的 v2。热档和账本 v0 |
| 同一脚本核对 /v1/account/entitlements 与 /v1/monetization/state | 两路未授权均 401。逐次比较完整响应。开发收据授予 no_ads，重启仍有权益和 100 宝石。缺回调凭证退款 403，权益未变。两次合法开发退款后仅一条撤销，余额 0，B 始终无权益或撤销。见实测输出 (`ValidationEvidence/bff-3a10b52/loopback.tap`, pruned)。未使用商店沙箱、真实验签或平台登录 |
| W → Live Ops → Save Lab → Race 六次 | 原包 65 文件与测试 AppID 相符。使用原微信调试设置和独立 HTTPS 开发库。Red+Gold v1 → Retry blocked → Red+Gold+Blue v2 → Verified 3 badges、Hot v0、Offline 2/0 → C/D blocked、Proof rejected → 再次 Verified。SQLite (`ValidationEvidence/bff-3a10b52/WeChat-Go.json`, pruned) 完整性 ok，仅冷档 v2。服务已停，临时私钥已移除 |
| E → run_unity_tests.sh all | 主工程 13 + 2 通过，Samples 49 项与原用例清单 (`ValidationEvidence/a2966ca3/PlayMode-cases.txt`, pruned)逐项一致。三进程重启确认仅发放一次。游戏走 POST，PUT 与两个权益别名的直接对照由独立客户端完成。T 的域名条件未变，未复测 |

本次全量门禁通过 215 项 .NET、23 项 Go -race，工具测试 31 项。验证结束仅清理本轮两份无占用的 PackageCache 克隆，卷可用空间 8,141,940 → 8,153,044 KiB。

## 基线 a2966ca3

2026-12-26。抖音桥 [DouyinSdkBridge](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) 修复于 `3c96833`，样本 [DevicePanel](Assets/Game/Features/OrbitMerge/DevicePanel.cs) 和 [HUD](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 接线见 `8d834a8`。[操作说明](README.md#device-与-number-rush) · [来源判定与平台文档](../../Docs/modules/platform-matrix.md)。

### 侧边栏与录屏

原实现把 homepage 的其他入口、字符串局部匹配和单独的 021036 都当作回流，并在普通回前台后保留旧结果。修复前 (`ValidationEvidence/a2966ca3/Sidebar-before.txt`, pruned) 注入 homepage 和 other 即复现误报。现在只信任初始化环境及最近一次 OnShow 的来源与位置组合。导航能力、导航成功与实际回流分别处理。[桥接测试](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/Program.cs) 还注入了冷启动、生效后清空、缺失或部分匹配、高价值区、宿主不支持和取消后迟到的能力回调。这些是模拟测试。

| 入口与预期 | 本轮开发者工具实测 |
| --- | --- |
| T 普通启动 → Live Ops → Device → Sidebar，未确认来源 | iPhone 15 Pro 67%，基础库 4.27.0.1。首点进入，原 1045 金币保留。显示 Sidebar entry unconfirmed |
| T 点 Open Bar，仅在支持时跳转。点侧边栏本项目卡片返回，主动点 Sidebar 核实 | checkScene:ok、isExist=true、onHide、navigateToScene:ok。实际打开侧边栏。回流 onShow 日志中 scene 为 021036、launch_from 为 homepage、location 为 sidebar_card。HUD 先提示返回后查询，点击后显示 Sidebar entry confirmed。模拟器重启后第二轮同样通过 |
| T 通过右上角胶囊触发普通前后台，再查来源，应不沿用前次结果 | 看到 onHide、onShow，scene 为 990001，未带侧边栏字段。Sidebar 再次显示 unconfirmed。模拟器工具栏 Pause 后重启属于另一次冷启动，不计入本项 |
| T Record → Status → 按 1 到 8 完成挑战 → Stop → Status → Discard → Status | RECORD_STARTED，Win，RecordComplete 返回非空临时 WebM 路径，HUD 为 Ready，丢弃引用后 Discarded。未分享、未播放文件，不能证明真机可用 |
| E/W 同一入口应降级，不阻断玩法 | E 的 Device_UnsupportedRecording_AndNumberRush 通过。W 显示 Rec N/A，Open Bar 返回 Sidebar unavailable，数字挑战 Win |
| W 从 Device → Live Ops → Save Lab → Race 六步，复验 [冲突和权限拒绝](#基线-7f0c7b45) | 新库 HTTPS 回环，v1 → 409 → 合并并读回 v2 → 403 → 再读三枚徽章。SQLite (`ValidationEvidence/a2966ca3/WeChat-Go.json`, pruned) 仅冷档 v2，热档和账本零行。服务已停止，单日私钥已移除 |

**微信首触未通过**。Stable 2.01.2510280，iPhone 12/13 Pro 75%，工程重开，窗口先激活，Loaded 后读到 1495 币。此前校准点与按钮中心均未进入。Home → 1001 后直接点可见中心成功。未给业务加坐标补偿。T 启动期间另见 WebGL INVALID_ENUM 和 texImage3D INVALID_OPERATION 警告，未阻止本次交互，真机图形兼容性待验。

### 同版检查与限制

- 门禁 (`ValidationEvidence/a2966ca3/Gates-summary.txt`, pruned) .NET 215 项、Go -race 22 项通过。复用独立单测目录时曾缺 runtimeconfig.json，改用干净副本重新跑全量门禁。Unity 摘要 (`ValidationEvidence/a2966ca3/Editor-summary.txt`, pruned) 主工程 13 EditMode、2 PlayMode，Samples 49 项 (`ValidationEvidence/a2966ca3/PlayMode-cases.txt`, pruned)通过。三次发奖进程各通过一项，Go 发放记录、宝石和会话数依次 1/7/1、1/7/2、1/7/2。
- E (`ValidationEvidence/a2966ca3/Editor.json`, pruned)、W (`ValidationEvidence/a2966ca3/WeChat.json`, pruned)、T (`ValidationEvidence/a2966ca3/Douyin.json`, pruned) 输入和依赖锁比对通过。与上版相比，919 项输入中只有抖音桥、DevicePanel、HUD、PlayMode 测试及重建的分析器 DLL 变化。第一次 T 导出沿用旧工作目录，分析器不同的 94c103db 只作编译对照。按物理目录复核 919 项后重新导出，模拟器载入数据分包 36a30386c26dfbdf。
- W 主目录 (`ValidationEvidence/a2966ca3/WeChat-summary.txt`, pruned) 1,247,774 字节，T 主目录 (`ValidationEvidence/a2966ca3/Douyin-summary.txt`, pruned) 854,516 字节，均排除分包。W 65 个文件 (`ValidationEvidence/a2966ca3/WeChat-runtime.json`, pruned)、T 12 个文件 (`ValidationEvidence/a2966ca3/Douyin-runtime.json`, pruned) 与导出一致，另核对测试 AppID。W 沿用测试工程原有调试豁免。T 域名校验保持开启，未重复尝试受阻的回环请求。
- 开发集成可参考上述范围。**生产发布未通过**。真机测试账号须分别从抖音首页卡片冷启动、热回流，再普通回前台，逐次对照来源与 HUD。高价值区另验。录屏须在真机确认可播放、中断恢复及平台文件寿命。入口标记不用于发奖。其余未复测范围和外部条件见[渠道与真机复验](#渠道与真机复验)。

仅清理本次工程已退出且物理路径、占用均已核实的缓存。T 对照工程 Library 2,916,920 KiB，W 的 Library/PackageCache、Artifacts 和 Bee/artifacts 合计 2,359,156 KiB，T 验收工程 Library 2,915,584 KiB，共约 7.81 GiB。各次可用空间分别为 4.6 → 7.1、4.7 → 6.4、5.7 → 8.3 GiB，受并行构建影响。保留两端导出、开发者工具项目、日志和对照记录。

## 基线 7f0c7b45

2026-12-26，`eb74423` 修复客户端写入权限检查，`ae5e929` 扩展 Save Lab。三端共用的 919 项输入 (`ValidationEvidence/7f0c7b45/Editor-inputs.json`, pruned) 中，918 项与 ae5e929 的 Git 对象逐字节相同，另 1 项 HCGF.Codegen.dll 由门禁重建。没有覆盖工作区的同名文件。

### 云存档权限与失败恢复

[接入约定](../../Docs/modules/save-and-data.md) · [路由](../../Server/hcgf-bff/internal/httpapi/router.go) · [Go 用例](../../Server/hcgf-bff/internal/httpapi/router_test.go) · [客户端接线](Assets/Game/Bootstrap/CloudRace.cs) · [操作说明](README.md#race-双客户端存档冲突)

- 修复前，未配置验证器时带无效凭证的写入和 URL 中带空格的商业账本桶名都能落库。现在先规范化桶名，拒绝客户端写 CommercialLedger。未配置验证器时仍支持普通 CAS，提交权威凭证不能降级成普通写入。启用验证器后所有写入都要通过校验。Go 测试注入验证器，绑定账号、桶、版本和内容，验证有效写入 200、重放 409、无效或缺失凭证 403。正式签发、轮换、撤销及有效凭证的端到端流程待接。Unity 的敏感请求头限制见 EditMode (`ValidationEvidence/7f0c7b45/HostEditMode-cases.txt`, pruned)。
- E+G、W+G 进入 Live Ops → Save Lab，每次等状态更新再点 Race。A 写入 v1，B 的旧版写入 409，直接重试被拦截。合并后三枚徽章，复读 ColdArchive v2、HotProgress v0，离线读回 2/0。第五步在客户端拦截商业账本和缺凭证请求，另向独立热档提交无效测试凭证。应见 Proof rejected，版本仍为 0/2。第六步再次核对三枚徽章及离线状态。离线为实验内注入，不代表物理断网。
- W 使用已有测试项目的调试设置，HTTPS 回环 49690，控制台见 409 和 403。第六步后只读 SQLite 摘要 (`ValidationEvidence/7f0c7b45/WeChat-Go.json`, pruned)为一个会话，冷档 v2 的 Bw== 对应三个徽章位，热档与账本均零行。已停止服务并移除单日测试私钥。未验证正式域名或证书。
- W Stable 2.01.2510280 首次同步后 Compile 仍引用旧的 66d40edd9a002a4b，出现 wasm not found 和 mismatch data size。磁盘 game.js 引用 0c1f1377a5ba37f9，关闭工程后从项目列表重开解决，未清除存档。恢复 1395 金币、200 模拟宝石、免广告及 Consent False。窗口激活时位置变化，随后点可见按钮及校准点均停留 Home 3。Actions → Home → 1001 后同一校准点可进入 Live Ops。**微信免切后台首触仍未通过**。

### 两端操作与适用范围

| 步骤及预期 | 微信开发者工具 | 抖音开发者工具 |
| --- | --- | --- |
| Live Ops → [Save Lab](Assets/Game/Bootstrap/SaveLab.cs) → Unsure、+10、Retry 两次、Reload。写入不确定时锁定，重放不得重复加分 | LOCK 后 Seq 2、20 分 | LOCK 后 Seq 2、20 分 |
| 接着 Upgrade、+10、Damage、Reload。应回退上个有效槽。再 +10、Reload 应可恢复写入 | CRC failed，v2、Seq 2、20 分、2 星，再读 Seq 3、30 分 | CRC failed，v2、Seq 2、20 分、2 星，再读 Seq 3、30 分 |
| Samples → [Play Forge Expedition](README.md#forge-expedition-综合示例)，按攻略通关。重复点已领取的宝箱不增发。第三关 Charge、Fire、Shield 后返回大厅重进，恢复原战斗再结算 | 第七轮第二关 1395 币、19 胜，结算 1435。重复领奖后仍 1435，续战 Boss 20、HP 13、能量 0，胜后第八轮第一关 1495 币、21 胜 | 第六轮第二关 945 币、16 胜，重复领奖后 985。续战 Boss 20、HP 13、能量 0，胜后第七轮第一关 1045 币、18 胜 |

Save Lab 两行使用内存存储注入故障，未向真实宿主写入损坏数据。远征为本地进度，没有服务器防作弊。T iPhone 15 Pro 67%，基础库 4.27.0，控制台分包 fa49821fc5945210 与导出匹配，首次点击 Live Ops 成功。保持域名校验开启，21100 的白名单条件无变化，本轮未重试网络。

### 证据与结论

- 门禁 (`ValidationEvidence/7f0c7b45/Gates-summary.txt`, pruned) .NET 214、Go -race 22 通过。Editor (`ValidationEvidence/7f0c7b45/Editor-summary.txt`, pruned) 主工程 13 EditMode、2 PlayMode。样本 49 项 (`ValidationEvidence/7f0c7b45/PlayMode-cases.txt`, pruned)通过。首次样本导入 300 秒超时，复跑前保留旧输入清单，隔离串行重跑输入完全相同。GrantStart、GrantResume、GrantDone 三个独立进程各通过一项，Go 发放记录数 / 宝石数 / 会话数为 1/7/1、1/7/2、1/7/2。
- E (`ValidationEvidence/7f0c7b45/Editor.json`, pruned)、W (`ValidationEvidence/7f0c7b45/WeChat.json`, pruned)、T (`ValidationEvidence/7f0c7b45/Douyin.json`, pruned) 输入与依赖锁 compare 通过。微信导出 (`ValidationEvidence/7f0c7b45/WeChat-summary.txt`, pruned) 19/19，主目录 1,247,774 字节。抖音导出 (`ValidationEvidence/7f0c7b45/Douyin-summary.txt`, pruned) 主目录 854,516 字节。均不含分包。开发者工具工程 W (`ValidationEvidence/7f0c7b45/WeChat-runtime.json`, pruned) 65 个和 T (`ValidationEvidence/7f0c7b45/Douyin-runtime.json`, pruned) 12 个运行文件与导出一致，配置单独核对测试 AppID。
- **开发集成**可参考本节已验证的冲突处理、拒绝路径和本地存档恢复。**生产发布未通过**。默认 Go 启动程序不能用作 Mode D 权威服务。微信首触、抖音联网和[渠道与真机复验](#渠道与真机复验)仍有缺口。此前其他基线的记录仅供追溯，未据此计算全框架通过率。

磁盘不足时暂停后续导出。逐个核实物理路径和进程占用后清理本次微信隔离工程的 Library/PackageCache、Artifacts、Bee/artifacts（2,359,000 KiB，可用从 4.9 到 7.0 GiB），已结束门禁的独立源码副本（115,592 KiB），以及抖音隔离工程 Library（2,916,600 KiB，可用从 6.9 到 9.4 GiB）。共移除约 5.14 GiB。并行进程会影响可用空间净变化。保留原始导出、IDE 工程、失败日志和证据。

## 基线 7c62098f

2026-12-26，`60dbf77` 修复远征窗口停留时体力与日期不刷新，`1b844c0` 修复命令监听器异常干扰执行结果。以本节为本轮范围，其余沿用各自标注的历史版本。不能据此推算全框架通过率。

### 命令结果与恢复

[生命周期约定](../../Docs/architecture/lifecycle.md) · [直接故障注入](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/Program.cs) · 离线门禁 (`ValidationEvidence/7c62098f/Gates-summary.txt`, pruned) · PlayMode (`ValidationEvidence/7c62098f/PlayMode-cases.txt`, pruned)

- 原 Queue_BrokenObserver 只测 SerialAsyncQueue。新用例 Commands_FailingListenersCannotChangeOutcome 在修复前报 listener，Runtime 40/41。修复后 41/41。队列保留业务异常，重新 Drain 只执行剩余命令。历史变化和命令结果的首个监听器抛错，后续监听器仍收到通知。过期监听器可安全退订。抛异常的监听器只在 .NET 注入。
- Live Ops → [Forge Duel](Assets/Game/Bootstrap/Gameplay/ForgeTurn.cs) → Charge、Fire、Fire、Fight。低能量应回滚，Back 换 Shield 后 Fight、Stop 取消也应保留计划。再次 Fight，首领和玩家各剩 8，能量 0。Charge、Charge、Fire、Fight 后胜利。E 覆盖失败、取消、战败、三次胜利和退出。
- [Cargo](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 首关按行从 0 编号。5、Undo 显示 0 步且可重做，Redo 后 P 在 5、B 在 6。Undo、0、Redo 后旧分支失效，P 仍在 0。Undo、5、6 后两步交付。对应 [CommandHistory](../../Packages/com.hcgf.framework/Runtime/Commands/CommandHistory.cs)。
- Live Ops → [Debug Lab](Assets/Game/Bootstrap/DebugLab.cs) → Buffer 三次。实验时钟推进后 B、C 分别过期，Pending 应为 2 → 1 → 0，Last 为 - → A → D。实际使用 [CommandBuffer](../../Packages/com.hcgf.framework/Runtime/Commands/CommandBuffer.cs)，时间模拟。

### 远征窗口与本机服务

[玩法](README.md#forge-expedition-综合示例) · [窗口生命周期](Assets/Game/Features/Expedition/ExpeditionPresenter.cs) · [体力与日期](Assets/Game/Features/Expedition/ExpeditionUseCase.cs) · [测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs)

E 手动时钟推进 60 秒，缓存关闭期间推进一天，关闭时不改隐藏视图，重开恢复满体力且每日胜场清零。W/T 用本机时钟，Samples → Play Forge Expedition → Fight、Charge、Fire，停留跨分钟，不切后台、不重新进入。预期体力自动回升，首领 8、HP 14、盾 0、能量 0、距攻击 1 步及 Your move 均不变。再 Charge 两次、Fire 两次，末次不重复结算。

W 在 iPhone 12/13 Pro 75% 自动重载后，首次点 Cloud Sync CAS 可见中心却打开 Privacy。点 Decline 保持 Consent False。沿用模拟器坐标校准，无需 Home 即可同步。此次没有证明全新冷启动触点准确。控制台仍有微信插件启动上报提示。界面 Cloud synced v1，独立 SQLite (`ValidationEvidence/7c62098f/WeChat-Go.json`, pruned) 会话 0 → 1，HotProgress 76 字节，105 分、3 次合并、首行 1/1/3/2，与画面一致。回环 HTTPS 49690、开发鉴权，沿用微信测试工程已有的域名调试设置。服务已停止，临时私钥已删除。

| 开发者工具实测 | W | T |
| --- | --- | --- |
| 远征原窗口静置后继续结算 | 2/3 → 3/3，战况不变。1375 → 1395 金币，18 → 19 胜 | 2/3 → 3/3，战况不变。925 → 945 金币，15 → 16 胜 |
| Forge Duel 失败、停止、重试 | 两次均回到 18/8/1，计划保留。重试 8/8/0，次回合胜 | 同样回到 18/8/1，重试 8/8/0，次回合胜。控制台 vibrateShort:ok，未验实际触感 |
| Cargo 首关 | 撤销、重做、改走 0 后旧分支失效，2 步 Delivered | 同路径 2 步 Delivered，旧分支未重放 |
| 两次胜局前后 Quest / XP / Event | 72/4450/89 → 74/4550/91 | 71/3750/75 → 73/3850/77 |
| Buffer | 窗口 240 ms，2/-、1/A、0/D | 窗口 400 ms，2/-、1/A、0/D |

### 同版核对和适用范围

- Editor (`ValidationEvidence/7c62098f/Editor.json`, pruned)、微信 (`ValidationEvidence/7c62098f/WeChat.json`, pruned)、抖音 (`ValidationEvidence/7c62098f/Douyin.json`, pruned) 输入与依赖锁 compare 通过。独立副本取自 Git，叠加这两次提交的文件，逐一 cmp 核对，分析器由门禁重建。未包含工作区内无关的编辑器自动改动。
- Editor 摘要 (`ValidationEvidence/7c62098f/Editor-summary.txt`, pruned) 主工程 12 EditMode、2 PlayMode，Samples 49 PlayMode，GrantStart、GrantResume、GrantDone 各 1。GrantStart 启动较慢，在超时前自行完成。三次运行 Go 发放操作数 / 宝石数 / 会话数依次 1/7/1、1/7/2、1/7/2。Go 开发鉴权和模拟交易不能验证渠道收款。离线 .NET 214 项、Go -race 20 项通过。
- 微信导出 (`ValidationEvidence/7c62098f/WeChat-summary.txt`, pruned) 检查 19/19，主目录 1,247,774 字节。抖音导出 (`ValidationEvidence/7c62098f/Douyin-summary.txt`, pruned) 主目录 854,516 字节。均不含分包，未测真机包体和内存。W 65 文件 (`ValidationEvidence/7c62098f/WeChat-runtime.json`, pruned)、T 12 文件 (`ValidationEvidence/7c62098f/Douyin-runtime.json`, pruned) 与导出一致，项目配置另核对测试 AppID。T 保留域名校验，iPhone 15 Pro 67%、基础库 4.27.0.1，重新 Compile，控制台数据分包 2315e61d301ffef1，首点 Samples 打开大厅。合规域名条件未变化，未重试 21100，未再次关闭校验。
- 开发集成可按本节复用，生产发布未通过。真实登录、商业回调、分析 SDK、受信域名、CDN、原生与真机仍按[渠道与真机复验](#渠道与真机复验)执行。

磁盘从约 13 GiB 起步，导出期间低至 3.7 GiB。按实际路径和进程占用逐项核对后，删除本轮旧隔离源码与两个命令测试副本（287 MiB）、微信导出工程空闲的 Library/PackageCache、Artifacts、Bee/artifacts（2.25 GiB）与抖音导出工程 Library（2.79 GiB），合计约 5.32 GiB。保留编译器占用文件、导出结果、开发者工具工程与日志。并行构建与测试脚本退出也会改变净空间，最后约 12 GiB 可用。

## 基线 dfe2d9c7

2026-12-26，样本提交 72e9318。输入清单 (`ValidationEvidence/dfe2d9c7/Editor-inputs.json`, pruned)包含异步授权修复、配置取消保护与 Test Refs。重新用 Roslyn 检查了 [107 个接口](SourceIndex.md)的声明、成员、派生类型所在文件及样本引用。34 个未直接命名，不据此计算实测通过率。

### Test Refs 和游戏配置隔离

[操作说明](README.md#config-lab-跨表引用与取消恢复) · [加载和校验](Assets/Game/Bootstrap/ReferenceTrial.cs) · [注入](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) · [功能入口](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) · [按钮测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs)

| Live Ops → Config Lab | 预期 | E 隔离 PlayMode |
| --- | --- | --- |
| 连点 Test Refs 三次 | 先因奖励缺失拒绝发布，再于校验中取消。两次都保留原道具和关卡表。最后用新令牌同时替换 | 连跑两轮，每轮 Bad ref blocked 50 coins → Canceled 50 coins → Retry applied 90 coins。状态取自实际生效的表，服务检查两个对象的引用 |
| 再点 Table 三次 | 游戏实例和试验实例不共享配置写入 | 游戏的两张表实例未变，50 coins → 80 coins → 5 gems |
| V1 → BFF 503 → Fetch，冻结与重试 | 网络失败保留旧值，有效载荷可重新应用 | LocalGoBff_ConfigLab_Failure_Retry_Freeze_And_Play 通过。G 参与远程配置，不参与内存表校验 |

门禁 (`ValidationEvidence/dfe2d9c7/Gates-summary.txt`, pruned)通过 213 项 .NET、20 项 Go。Editor 实测 (`ValidationEvidence/dfe2d9c7/Editor-summary.txt`, pruned)主工程 12+2、独立样本 48 项 (`ValidationEvidence/dfe2d9c7/PlayMode-cases.txt`, pruned)、三次冷启动恢复通过。静态表候选数据为内存注入，广告为模拟，延迟隐私桥只有测试入口。

### 微信配置和实战

Stable 2.01.2510280、基础库 3.18.1、iPhone 12/13 Pro 75%。完整重载见数据包 8005274 字节、Cloud transport: loopback BFF、Platform ready。**首触失败**。点可见 Live Ops 中心 (283,210) 与校准点 (310,157) 均未进入，Home → 1001 后同一校准点才进入。下面均为校准后实测。另见 [原生触点对照](#微信原生坐标对照)。仍有 GL_INVALID_ENUM、ReportGameStart 开发提示与 worker 上报不支持，不能依据本机自动化认定人工或真机输入结果。

| 操作 | 预期与 W 实测 |
| --- | --- |
| Config Lab → Test Refs 三次 → Table 三次 | 试验显示故障保留 50、取消保留 50、重试生效 90，正式表仍为 50 coins、80 coins、5 gems |
| V1 → BFF 503 → Fetch → 再 Fetch 后 Undo | 本机 [MeteorSource](Assets/Game/Bootstrap/MeteorPolicy.cs) 走 [Go 开发接口](../../Server/hcgf-bff/internal/httpapi/router.go)。控制台和界面均为 HTTP 503，保留 Drop 3 v1。重试显示 BFF applied、Drop 6 go-6。再取同版后回滚到 Drop 3 v1 |
| Privacy → Decline → Watch Rewarded Ad → Fetch → Play | 激励返回 consent_required。陨石第一关显示 Drop in 6。按从左到右 1–4 号炮台射击 11244，第五发后剩 1，第六发点 4 后新一波出现，计数恢复 6。再射 223444、334111、441，8/8 Sector clear。Continue 到第二关，仍为 6 |
| Merge → Cloud Sync CAS | 微信显示 Cloud synced v1、105 分、首行 1/1/3/2、金币 1255、Consent False。SQLite 脱敏核对 (`ValidationEvidence/dfe2d9c7/WeChat-Go.json`, pruned)会话 0 → 1，HotProgress v1 解码为 76 字节，105 分、3 次合并，棋盘一致，完整性检查通过 |

本轮服务只监听 127.0.0.1:49690，开发鉴权，独立空库，HCGF_DEV_METEOR_INTERVAL=6，单日临时证书。微信沿用已有测试配置，未改系统信任。联调后已停止服务、移除私钥。此项证明本地开发网络可用，仍待正式域名、受信证书及真实登录验收。

### 抖音配置和实战

iPhone 15 Pro 67%，基础库 4.27.0.1。Compile 启动页短暂显示「名称过期」，进入 Platform ready，账号名称状态需在发布前确认。未切后台，首次点 Live Ops 即进入。Config Lab → Test Refs 依次显示 Bad ref blocked 50 coins、Canceled 50 coins、Retry applied 90 coins。Table 三次仍为 50 coins、80 coins、5 gems。Privacy → Decline → Watch Rewarded Ad 返回 consent_required。

本地模拟 V1 → Freeze → V2 显示 Drop 3 v2 Frozen。Thaw → Undo → Play 后为每三发落石。按 112、223、334、441 清除 2/8、4/8、6/8、8/8，Continue 进入第二关。返回 Merge 仍为 805 金币，Consent False。控制台有 vibrateShort:ok，仅为工具回执。域名校验开启，未重复申请豁免或重试既有 21100 阻塞，T+G 本版未验。复验须配置受信且获准的服务域名、切换测试端点，再按上表核对 503、恢复、落石间隔和棋盘。

### 三连棋与远征同版复测

沿用上面的 W/T 工程与存档，操作后两份 runtime 清单逐字节匹配，compare 仍为 dfe2d9c7。以下为开发者工具画面读数，W 沿用恢复后的输入坐标，未解决冷启动。E 对照 PlayMode 用例 (`ValidationEvidence/dfe2d9c7/PlayMode-cases.txt`, pruned) 中 Duel 和 Expedition 各两项。

- Live Ops → Line Duel（[规则](Assets/Game/Core/LineDuel.cs)、[结算](Assets/Game/Features/Duel/DuelUseCase.cs)）。4×4 按行从 0 编号，依次点 1、2、3、9，首行 OXXX 获胜。再点空格 9，New Round 后点 0、1、3、10，电脑在 5、2、8 斜线获胜，再点 10。两端终局均锁定，只有玩家胜局记一次。返回后 Quest / XP / Event 在 W 从 71 / 4400 / 88 到 72 / 4450 / 89，在 T 从 70 / 3700 / 74 到 71 / 3750 / 75。
- Samples → Play Forge Expedition（[操作](Assets/Game/Features/Expedition/ExpeditionPresenter.cs)、[交易](Assets/Game/Features/Expedition/ExpeditionUseCase.cs)、[存档](Assets/Game/Features/Expedition/ExpeditionProgress.cs)）。护甲已满、今日宝箱已领、未授权。双击 Fight，尝试 Fire，再 Charge、Fire，回 Samples 重进。两端均显示 Battle resumed，Boss 8、HP 14、盾 0、能量 0、距攻击 1 步，体力 2/3。依次 Charge 两次、Fire 两次，末次不重复发奖。第二关 Fight 后 Charge、Fire、Charge 两次、Fire、Cut。第三关 Fight 后 Charge、Fire、Shield、Charge 两次、Shield、Fire、Charge、Fire。
- 每关预期分别加 20、40、60。W 金币 1255 → 1275 → 1315 → 1375，胜场 15 → 18，Tour 7。T 金币 805 → 825 → 865 → 925，胜场 12 → 15，Tour 6。均回第一关，返回 Live Ops 余额一致，三项运营进度未额外增长。再点满级护甲、已领宝箱无增扣，Video 显示 Unavailable，未测真实广告。
- T 体力耗尽后 Fight 显示 Resting。保留缓存 Compile，余额 925、胜场 15、护甲 3、体力 0 保留。**显示缺陷**：停留跨分钟仍为 0/3，回 Samples 再进才显示 2/3。Fight 后连续 Charge 12 次，显示 Defeat，体力 1/3，余额、胜场与关卡不变。此处仅覆盖本地时间恢复。

### 构建和磁盘核对

Editor (`ValidationEvidence/dfe2d9c7/Editor.json`, pruned)、微信 (`ValidationEvidence/dfe2d9c7/WeChat.json`, pruned)、抖音 (`ValidationEvidence/dfe2d9c7/Douyin.json`, pruned) compare 通过，输入和已解析依赖一致。两端各自测试 AppID 以及 W 65 个文件 (`ValidationEvidence/dfe2d9c7/WeChat-runtime.json`, pruned)、T 12 个文件 (`ValidationEvidence/dfe2d9c7/Douyin-runtime.json`, pruned)匹配。排除分包后微信主目录 (`ValidationEvidence/dfe2d9c7/WeChat-summary.txt`, pruned) 1247774 字节，抖音主目录 (`ValidationEvidence/dfe2d9c7/Douyin-summary.txt`, pruned) 854516 字节。两端 websockify 均记录 54998 占用。未验证调试连接、平台最终包体、真机内存及全玩法同版回归。

仅移除本轮 orbit-wechat.ISUt6DPn 与 orbit-douyin.Khyrdb8F 下独立样本的 Library。已核对导出日志、物理路径、进程、Unity 锁和文件占用，清理前后复核导出包和运行副本。保留工程、导出与日志。可用空间 8959592 → 14036976 KiB，净增约 4.84 GiB。

## 基线 3d23bb15

### 取消跨表校验后保留可用配置

2026-12-26。本次输入 (`ValidationEvidence/3d23bb15/Editor-inputs.json`, pruned)与 0e55b016 相比，仅 [ConfigService](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs) 和重建的分析器发生变化。服务在等待加载器后、替换配置前检查取消令牌。

| 入口和步骤 | 预期与证据 |
| --- | --- |
| [.NET 回归](../../Tools/DotNet/Tests/HCGF.Engine.Tests/Program.cs) Config_CanceledReloadPreservesSnapshot。发布 v1，在校验器读到暂存 v2 时取消。捕获取消后用新请求重试 | 应收到取消异常，IsLoaded 仍为真，继续读到 v1，重试后才读到 v2。旧版失败 (`ValidationEvidence/3d23bb15/Before.txt`, pruned)，修复后通过 (`ValidationEvidence/3d23bb15/Gates-summary.txt`, pruned)，共 213 项 .NET、20 项 Go 通过 |
| [样本注册](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) → Live Ops → Config Lab → [Table](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) | 正常路径读取已校验的关卡与奖励道具。样本使用生成表的 ValidateReferences 委托，尚无玩家可操作的坏引用和校验取消注入。上述失败恢复仅在 .NET 验证，W/T 尚未重建，Go 不参与静态表校验 |

隔离 Editor 结果 (`ValidationEvidence/3d23bb15/Editor-summary.txt`, pruned)主工程 12+2 和独立样本 48 项 (`ValidationEvidence/3d23bb15/PlayMode-cases.txt`, pruned)通过，包含本机 Go 联调。三次独立启动后仍只有一笔发放，余额 7，未重复到账。

## 基线 0e55b016

2026-12-26，提交 5b00ecc。输入清单 (`ValidationEvidence/0e55b016/Editor-inputs.json`, pruned)相对 86a55d41 更新了 [LocalConsentService](../../Packages/com.hcgf.framework/Runtime/Privacy/LocalConsentService.cs)、样本 PlayMode 测试及门禁重建的分析器。此版只复验 E 和 G，以下 W/T 包未包含这次异步修复。

### 授权提示返回晚于拒绝或取消

[.NET 复现](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs)的两个测试在修复前 (`ValidationEvidence/0e55b016/Before.txt`, pruned)均错误开放了 SDK。运行 [PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) 的 Privacy_LateNativeReply_CannotOverrideDenialOrCancellation，用延迟桥模拟平台提示。调用 EnsureConsentAsync 后先明确拒绝，或取消请求，然后让桥返回允许。预期旧响应不能重新开放 SDK，后续新请求仍可用。实现检查决定版本及取消令牌。此入口仅用于测试，不会在游戏内调用真实隐私 SDK。

离线门禁 (`ValidationEvidence/0e55b016/Gates-summary.txt`, pruned)两个回归用例均通过，共 212 项 .NET、20 项 Go 通过。Editor 结果 (`ValidationEvidence/0e55b016/Editor-summary.txt`, pruned)主工程 12+2、样本 48 项 (`ValidationEvidence/0e55b016/PlayMode-cases.txt`, pruned)和三次独立进程恢复均通过，含本地 Go 存档冲突和重放。G 不参与授权判断。接入真实平台桥后仍需复验原生弹窗延迟、撤回和取消期间零 SDK 调用。

## 基线 86a55d41

2026-12-26。样本提交 786b19e。917 项输入 (`ValidationEvidence/86a55d41/Editor-inputs.json`, pruned)包含独立样本、框架、BFF 及导出脚本。相对 c7fd8ed4 变化集中在微信校准工具、隐私选择、PlayMode 测试和门禁重建的分析器。下述点击使用样本显式决定，不经过异步平台提示桥。

### 防止误触授权

[主页](Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs) → Privacy → [PrivacyChoicePresenter](Assets/Game/Features/OrbitMerge/PrivacyChoice.cs) → [用例](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) → IConsentService。由[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)注册独立 Popup。选择页不缓存，关闭时解绑两个按钮。仅针对误点一次便授予权限的风险，微信原生首触问题见[独立对照](#微信原生坐标对照)。

旧实现 (`ValidationEvidence/86a55d41/Before.txt`, pruned)在打开选择时即允许 SDK。修复后在[主场景 PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.EndToEnd.cs)执行 StandaloneFlagshipScene_EndToEnd_RealButtons_RoslynBootstrap_And_DiskPersistence。实际按钮通过 EventSystem 射线命中，旧按钮回调由测试显式触发。

| 步骤 | 预期 | E 开发模拟实测 |
| --- | --- | --- |
| 首次点 Privacy → 返回 → 再触发旧 Allow 回调 | 仅打开不能授权，返回后旧回调无效 | 打开时 runtime_gate_closed，返回后仍不允许，遮罩已关闭 |
| Privacy → Decline → Privacy | 拒绝写入 Denied，再次打开不授予权限 | Denied，门控关闭 |
| Allow → Withdraw Consent → 激励广告 | 仅授予非个性化权限，撤回立即生效，不能到账 | GrantedNonPersonalized → Denied，奖励前后余额相同 |
| 再次允许，模拟展示前同步撤回，再次允许并完成观看 | 中途撤回应阻止发奖，新的有效请求才可获奖 | consent_required，重新允许后模拟观看到账。真实 SDK 和平台授权流程未测 |

Editor 结果 (`ValidationEvidence/86a55d41/Editor-summary.txt`, pruned)主工程 12+2、独立样本 47 项 (`ValidationEvidence/86a55d41/PlayMode-cases.txt`, pruned)、三次独立进程恢复通过。离线门禁 (`ValidationEvidence/86a55d41/Gates-summary.txt`, pruned) 210 项 .NET 和 20 项 Go 通过。

### 双端授权弹窗

同一 86a55d41 输入，分别在开发者工具运行开发包，已核对测试 AppID。广告和统计为样本模拟。重新加载后等 Platform ready，再点 Privacy，重复点击原位置应保持弹窗，Decline 后点 Watch Rewarded Ad 应拒绝且不得到账。再从 Privacy 选 Allow，应显示 Non-Personalized 和 Consent True。点 Withdraw Consent 后应立即变为 False。

| 环境及导出证据 | 首次点击 | 遮罩、拒绝、允许、撤回实测 |
| --- | --- | --- |
| W 65 个文件 (`ValidationEvidence/86a55d41/WeChat-runtime.json`, pruned)，Stable 2.01.2510280，iPhone 12/13 Pro 75%，下载数据 8002500 字节 (`ValidationEvidence/86a55d41/WeChat-summary.txt`, pruned) | **失败**。冷启动点窗口 (111,549) 无反应。Home 返回后中心仍未打开，改用校准位置 (100,611) 打开 | 重复点 (100,611) 仍显示两项选择。Decline 后 consent_required，金币 1255 不变。明确允许才变 True，撤回后 False。只确认校准后的流程 |
| T 12 个文件 (`ValidationEvidence/86a55d41/Douyin-runtime.json`, pruned)，基础库 4.27.0.1，iPhone 15 Pro 67%，导出摘要 (`ValidationEvidence/86a55d41/Douyin-summary.txt`, pruned) | Compile 加载 d7f7bcc2700958c5 数据包，首次点 (138,577) 打开，未切后台 | 重复点原位未授权。Decline 后 consent_required，金币 805 不变。Allow 后 True，撤回后 False。域名校验开启 |

微信清单 (`ValidationEvidence/86a55d41/WeChat.json`, pruned)与抖音清单 (`ValidationEvidence/86a55d41/Douyin.json`, pruned)记录分包。两次导出均有 websockify 端口 54998 占用，未验证调试连接。微信启动控制台有一条错误未归因。以上不涵盖真实 SDK、真机、平台网络或发布包体。

核对导出日志、物理路径、Unity 锁、进程和打开文件后，只移除本次 orbit-wechat.GJFtI0Pr 与 orbit-douyin.XtP85gOa 隔离工程的样本 Library。磁盘可用 10.26 → 15.10 GiB，净增 4.84 GiB。保留导出包、工具项目与日志，清理前后两端运行文件校验一致。

## 基线 c7fd8ed4

2026-12-26。交易与存档修复 `8e4342a`。共同输入 (`ValidationEvidence/c7fd8ed4/Editor-inputs.json`, pruned) · [迁移规则](../../Docs/modules/save-and-data.md#游客迁移的顺序与恢复) · [交易恢复](../../Docs/modules/monetization-sdk.md#游客迁移后的交易恢复) · [Go 契约](../../Server/hcgf-bff/api/openapi.yaml)

### 迁移中及迁移后的交易

修复前 (`ValidationEvidence/c7fd8ed4/Before.txt`, pruned)，旧游客预下单、验单、权威发奖均返回 200，迁移中的验单和验奖也能回写。迁移旧订单与数据库不可用都可能返回 404，导致客户端终止订单。只改网关后，购买服务仍可能把账号变更当作普通等待，返回恢复成功。

| 入口与适用环境 | 验证步骤与通过条件 | 实测与边界 |
| --- | --- | --- |
| [Go HTTP 和 SQLite](../../Server/hcgf-bff/internal/httpapi/router_test.go)，TestGuestMigrationDuringVerification、TestGuestMigrationRetires | 两条连接在验证回调内完成迁移，再返回验单或验奖成功。另一组先预下单，再迁移，旧账号重试写入；原订单重复推送两次 | Go race (`ValidationEvidence/c7fd8ed4/Gates-summary.txt`, pruned) 两次迟到写入均拒绝，钱包未写入。旧端三种写入及查单返回 409，未调用验证器，目标只到账 500 |
| G，TestStorageErrorsNeverReportEmptyWalletOrState | 暂时让测试库订单表不可用，轮询原订单，恢复表后再查 | 先 503 storage_unavailable，后 200。活跃的无关账号仍不可读他人订单 |
| [.NET + G](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs)，RealGoBff_SubprocessHttpLoopback | 保留原玩家会话和待处理推送单，另一账号迁移后调用 RecoverPendingAsync，重新加载原玩家商业账本 | 返回 PendingRecovery、OwnerChanged，订单仍 StorePending，未确认。使用本机 HTTP 与内存桶 |
| [独立样本 E + G](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs)，LocalGoBff_RetiredGuest_CannotResumeCommerce | 运行 run_unity_tests.sh sample。旧端尝试下新单、询单、验单、发奖，目标账号查询原单并重放迁移 | PlayMode (`ValidationEvidence/c7fd8ed4/PlayMode-cases.txt`, pruned) 新预下单拒绝，后三项待恢复，错误均为 owner_changed。目标持有待支付订单。Save Lab → Cloud Move 的面板仅演示存档迁移 |

Unity 结果 (`ValidationEvidence/c7fd8ed4/Editor-summary.txt`, pruned)主工程 12+2、样本 47 项、跨进程三阶段均通过。最终干净副本全量门禁 210 项 .NET、20 项 Go 通过。中间版本曾因 Roslyn 内部 MissingMethodException 中断，不计入最终结果。仅使用开发身份及测试订单。升级前确认旧客户端可识别 409 guest_already_migrated，避免把待恢复订单误取消。

### 小游戏与第二客户端

样本测试提交 13d2c27。三端共同输入与解析依赖一致。开发者工具运行目录在操作前后均与导出逐文件比对，另核对测试 AppID 和配置差异。两个导出日志均报调试端口 54998 已占用，未验证远程调试。下列主目录大小不含分包，不代表真机包体或内存通过。

- 微信运行目录 (`ValidationEvidence/c7fd8ed4/WeChat-runtime.json`, pruned) 65 个文件，主目录 (`ValidationEvidence/c7fd8ed4/WeChat-summary.txt`, pruned) 1,247,774 字节。Stable 2.01.2510280，iPhone 12/13 Pro 75%。沿用开发工具现有域名和证书调试设置。
- 抖音运行目录 (`ValidationEvidence/c7fd8ed4/Douyin-runtime.json`, pruned) 12 个文件，主目录 (`ValidationEvidence/c7fd8ed4/Douyin-summary.txt`, pruned) 854,516 字节。iPhone 15 Pro 67%，日志中的 data 9886b922c797321a、wasm 0cd86ec969bd3510 与产物 (`ValidationEvidence/c7fd8ed4/Douyin.json`, pruned)一致。域名校验开启。此前 21100 所需受信 HTTPS 和白名单条件未变，本轮未复测 T + G，不沿用临时豁免结果。

**W + G 交易隔离通过**。Live Ops → Debug Lab → [Order Lab](Assets/Game/Bootstrap/OrderLab.cs)。使用独立 SQLite、本机回环 HTTPS、开发身份和测试商店。迁移与钱包记录 (`ValidationEvidence/c7fd8ed4/WeChat-migration.txt`, pruned)中 target=1 表示目标账号。只模拟渠道回调，未触发真实购买。

| 步骤 | 通过条件 | 实测 |
| --- | --- | --- |
| WX → Poll，保持旧端在线。另一客户端向 Go 重放同号迁移 | 一笔待支付订单随迁移转给目标，未发奖 | wechat_midas created → Waiting for push。迁移记录 0 → 1，PENDING 一条，target 0 → 1 |
| 旧端 Poll → TT → Mixed → Reload → Poll | 不能查询原单、另下新单或落账，也不能误删原单 | 查单、预下单和发奖均 409。Poll 与 Mixed 显示 PendingRecovery owner_changed，TT 显示 douyin_pay Rejected。重载后 Pending 1、Ack 0，金币和宝石均 0。此处 TT 为微信样本内的测试按钮 |
| 第二客户端重复提交同一迟到回调，再由旧端 Poll → Check Wallet | 仅目标到账一次 | 目标接口与数据库均为 PAID、500 宝石。旧端仍待恢复，Server 0/0 Match。结束后已关闭临时服务并移除本轮测试私钥与回调密钥 |

**输入与进度**。两端分别在 Line Duel 点 1、2、3、3，返回 Live Ops，再编译读回。期望只结算一次。

- W **首触失败**。完整重载及普通编译后点 Live Ops 中心仍停在 Home 3。iPhone 5 的 75% 和 100% 中心点击也未进入，已恢复原机型与缩放。首次导航过程中误触样本模拟 Consent，已撤回并在重新编译后核对 False。该窗口内点 (111,614) 实际触发位于约 (111,549) 的撤回按钮。再次编译后先点 (309,170) 再点可见中心 (282,209) 均失败，模拟 Home → 1001 后 (309,170) 可进入。此为复现坐标，不能据此给真机增加固定偏移。恢复后 Quest/XP/Event 从 69/4300/86 变为 70/4350/87，金币 1255，重新编译并恢复后读回一致。上线前须排除冷启丢触与误触，验证无需切后台直接命中可见控件。
- T 两次 Compile 均首次点击进入。68/3600/72 → 69/3650/73，金币 805，重新编译后读回一致。vibrateShort:ok 仅表示模拟器回调成功。

**空间**。核对导出日志、实际路径、锁、进程和打开文件后，仅清理本次临时导出 HkoQ2ZDK 和 zMg1aOjs 的样本 Library。可用空间依次为 11,508,388 → 13,948,480 和 13,953,420 → 16,628,844 KiB，合计净增约 4.88 GiB。清理前后运行目录核验一致。另核对并清理旧隔离副本 orbit-ack.o2SujLsq/pass 和 orbit-move.uI0qyjDx/pass 中主工程与样本的四份 PackageCache 克隆，构建同时进行时可用空间 17,037,952 → 16,745,436 KiB，不单计释放量。保留导出、日志及复验数据。

### 微信原生坐标对照

2026-12-26，Stable 2.01.2510280，基础库 3.18.1，iPhone 12/13 Pro 75%，窗口和画布均为 390×844。本机自动化。使用[独立校准入口](PlatformVerification.md#微信原生触点校准)生成的 game.js 和竖屏 game.json，在原临时 IDE 目录做对照，保留原配置及未引用的 SDK 文件。未加载 Unity。坐标为开发工具窗口内读数，client 值四舍五入到小数点后两位。

| 运行条件 | 操作与预期 | 实测 |
| --- | --- | --- |
| 完整重载，点击编辑区后，H0 S1 | 依次点右上 (272,218)、左下 (96,597)、中下 (184,471)，应累计三次 | D0 U0 C0，未收到事件 |
| 同轮 Home → 1001，H1 S2 | 点右上及左下，应接近逻辑中心 (312,169)、(78,675) | D2 U2，上报 (272.24,218.00)、(96.25,596.99)，加号偏离。点窗口 (312,169) 后收到 (312.25,169)，加号才落入右上方块 |
| 普通编译，H0 S1 | 点窗口 (312,169) | D0 U0。下一轮编译首点可见右上也为 D0 U0 |
| 前一轮普通编译后 Actions → Return → 1001，H1 S2 | 直接点右上、左下 | (312.33,169.33)、(77.66,674.66)，两个加号均命中。仍经历隐藏与显示，不能算首触成功 |

恢复原始入口并逐文件核对，完整重载，data download size 8000230。加载期间激活窗口，平台就绪后直点 Live Ops 仍失败。Return → 1001 后可见中心仍失败，点 (309,170) 才恢复，进度 70/4350/87。**原生层可独立复现丢事件和偏移，两者均未解决**。仅凭本机结果不能区分自动化、开发者工具与系统窗口行为。复验须在人工鼠标和真机分别确认原生校准及干净样本冷启直接命中，切换前后台再测，无误操作和重复事件。

## 基线 520d52e2

2026-12-26，修复提交 `caf5299`。对照 Editor 输入 (`ValidationEvidence/520d52e2/Editor-inputs.json`, pruned)，与 0e4b1e3f 的差异仅为 MiniJsonReader、HTTP 奖励端口和重建的分析器。以下只计本轮复测。旧证据保留在对应基线。

### 权威奖励回执与本地提交

[Order Lab 操作说明](README.md#order-lab-验单与补单) · [端口](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/HttpRemoteRewardFulfillmentPort.cs) · [服务端契约](../../Server/hcgf-bff/api/openapi.yaml) · [测试代码](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs)

| 环境与入口 | 操作和通过条件 | 实测 |
| --- | --- | --- |
| .NET 模拟传输 Mixed_HttpReceiptMustMatchBeforeLocalCommit | 用同一操作号提交本地金币和两项权威奖励。空白、错账户、错号、错来源、错类型、乱序或缺失等 16 种 HTTP 200 及 202 均不得提交本地账本或调用奖励回调。随后提供有效重放回执 | 修复前 (`ValidationEvidence/520d52e2/Receipt-before.txt`, pruned)首个空白回执即失败。修复后 (`ValidationEvidence/520d52e2/Gates-summary.txt`, pruned)均为待恢复，两个有效重放只入账 4，回调 1 次 |
| .NET + G，RealGoBff_SubprocessHttpLoopback | 实际启动 Go，在客户端测试传输层丢弃一次成功响应正文。先查服务端钱包和本地领取账本，再以相同操作号重试两次 | 第一次远端 7、本地 0、未领取。重试后远端 7、本地 4、已领取。开发身份，不含平台验奖 |
| E + G，Live Ops → Debug Lab → Order Lab | Mixed → Reload → Mixed → Mixed，在已确认后中断本地提交，应先显示 7/0，再稳定为 7/4。另用 Resume Grant 跨进程恢复 | 46 项 PlayMode (`ValidationEvidence/520d52e2/PlayMode-cases.txt`, pruned)含实际按钮操作。独立进程 Start、Resume、Done (`ValidationEvidence/520d52e2/Editor-summary.txt`, pruned)均只有一笔远端奖励、7 宝石。此处未模拟错误响应正文 |

离线门禁 (`ValidationEvidence/520d52e2/Gates-summary.txt`, pruned) 210 项 .NET、18 项 Go 含 race，Unity 主工程 12 项 EditMode、2 项 PlayMode 通过。先前增量构建临时目录缺少 runtimeconfig.json，换同源码干净副本完成验证。自定义 BFF 需先补全回执中的账本、权威标记和重放字段，缺项会持续待恢复。不能用新操作号代替重试。

### 小游戏运行与异常回执

**微信 + Go**。Stable 2.01.2510280，iPhone 12/13 Pro 75%。微信运行目录 (`ValidationEvidence/520d52e2/WeChat-runtime.json`, pruned)核对 65 个文件和测试 AppID，分包 (`ValidationEvidence/520d52e2/WeChat-summary.txt`, pruned)匹配 Player。完整重载期间先激活编辑区。Loaded 后第一次点 Live Ops 和随后按钮内短拖均停留 Home 3，**首触失败**。模拟 Home → 1001 才进入。恢复后读回 Quest 68、XP 4250、Event 85。完成下述实验后 Line Duel 点 1、2、3、3 返回运营页，计数变为 69、4300、86，金币仍 1255。未改微信网络调试选项。

复验使用全新 SQLite 和开发登录，临时 HTTPS 代理仅监听 127.0.0.1，转发至本机 Go 服务。只改写成功的 /v1/monetization/rewards/fulfill 响应中 source 为 rewarded_ad:bonus 的前三次回执，保持 HTTP 200。不要修改请求或数据库。逐次转发记录与数据库查询 (`ValidationEvidence/520d52e2/WeChat-receipts.txt`, pruned)。

| Live Ops → Debug Lab → Order Lab | 服务端与客户端实测 |
| --- | --- |
| 连续三次分别点 Mixed，等每次返回。第一次清空正文、第二次换成其他 scopeId、第三次将 grants 第一项数量从 7 改为 8 | 三次均显示 Mixed PendingRecovery verification_failed。Go 首次 newlyGranted 为 true，其余为 false |
| 第四次点 Mixed，放行原回执 | 触发样本预设的本地写入中断，Interrupted Remote 7 Stars 0 |
| Reload → Mixed → Mixed，不重置账户 | 后两次均 Applied Remote 7 Stars 4。六次请求在库中仅一条权威奖励，vip_gems 合计 7。测试服务、代理已停止，临时私钥已移除。未连接真实广告渠道 |

**抖音**。iPhone 15 Pro 67%，运行目录 (`ValidationEvidence/520d52e2/Douyin-runtime.json`, pruned)核对 12 个文件和测试 AppID。两轮 Compile 均加载 a1b59d7407a092f2 数据包，平台就绪后首击进入 Live Ops。Line Duel 同样点 1、2、3、3，Quest、XP、Event 从 67/3550/71 到 68/3600/72，金币保持 805，控制台收到三次 vibrateShort:ok。重编后进度一致。域名校验开启，缺已登记受信 HTTPS 服务，未测本轮 T+G 成功路径。

Editor、W、T 输入和解析依赖一致。抖音分包 (`ValidationEvidence/520d52e2/Douyin-summary.txt`, pruned)匹配 Player。两端导出均有 websockify 54998 端口占用，未验调试器附加。仅验证上述开发包路径，**生产发布仍受阻**，见[外部条件](#渠道与真机复验)及[能力追踪](#源码能力追踪)。

清理前核对隔离日志、真实路径、Unity 锁、进程和打开文件，清理后复核运行文件。仅删除 orbit-wechat.HWPVljbY 和 orbit-douyin.YrYQ77X9 样本 Library，保留构建、测试数据与日志。可用空间依次从 12,786,556 到 15,222,888 KiB、15,221,416 到 17,899,628 KiB，共净增约 4.88 GiB。

## 基线 0e4b1e3f

2026-12-26，修复提交 `a2e327a`。914 个输入 (`ValidationEvidence/0e4b1e3f/Editor-inputs.json`, pruned)与 aa53ee33 相比只变更 WebGL 构建预检、EditMode 测试和门禁重建的分析器。重新解析 185 个实现与契约文件，107 个公开接口的成员名、派生匹配和样本引用与 fd11fbb1 一致。分平台证据按实际构建分开记录。

### Studio 和资源预算

| 验收入口 | 操作与标准 | 实测与限制 |
| --- | --- | --- |
| [WebGL 构建预检](../../Packages/com.hcgf.framework/Tools/Editor/HcgfBuildPreprocessor.cs) → [WebGL_ResourcesBudget](../../Packages/com.hcgf.framework/Tests/Editor/UnityEngineEditModeTests.cs) | 根 Resources 与 Game/Resources 合计 4 MiB 应允许，TextMesh Pro/Resources 再加 1 字节应报错，移除后恢复。Editor、.meta 和 ResourcesBackup 不计，超大 OTF 只警告一次 | 修复前 (`ValidationEvidence/0e4b1e3f/Resources-before.txt`, pruned)超限未报错。修复后 (`ValidationEvidence/0e4b1e3f/Editor-summary.txt`, pruned) 12 项 EditMode 通过，Android 对照无该预算错误。样本两处 Resources 共 12 个非 meta 文件、2,704,994 源字节，仍要测最终首包 |
| 独立样本 [Studio 探针](../../Tools/Verification/Studio/OrbitStudioProbe.cs) | Unity 菜单创建 Studio、建项、模块三个窗口实例并检查标题。WebGL 开发预检应警告，Release 预检应拒绝模拟广告和支付 | 批处理记录 (`ValidationEvidence/0e4b1e3f/Studio.txt`, pruned) 13 模块、30 提供者，开发错误 0、Release 错误 2。直接调用 ValidateBuild，未生成正式发布包。无图形设备，窗口实例不证明渲染 |
| 主工程 Unity 2022.3.62f3 图形界面，Boot → HCGF → Studio | 打开仪表盘和 Manage Modules，Create Game Wizard 查看五页并刷新预览。Doctor 勾选 Strict Release Mode 后运行检查 | Starter 仪表盘 Minimal、1/13、30。模块窗口发现 13 个。向导默认 Casual、Json、四平台，预览含 runtime.core、config、ui、audio、haptics。Doctor 0 错误 0 警告。默认宽度下部分标签截短。只预览，未执行应用、升级、自动修复或改主工程装配 |
| 默认 E+G | 运行全量离线和隔离 Unity 门禁 | 209 项 .NET、18 项 Go (`ValidationEvidence/0e4b1e3f/Gates-summary.txt`, pruned)，主工程 12+2、独立样本 46 项 (`ValidationEvidence/0e4b1e3f/PlayMode-cases.txt`, pruned)，跨进程三阶段 1 笔、7 宝石。并发启动曾在 Unity 原生回收及 fork 等待，串行重跑通过，未判定系统根因 |

复验探针时，仅在独立干净副本中将 [cs 和 asmdef](../../Tools/Verification/Studio/) 一起复制到 `Samples/OrbitMergeFlagship/Assets/Editor/`。从副本根目录执行下方命令，确保该副本未打开且无 UnityLockfile。只复制 cs 会因 Tooling.Core 不自动引用而报 CS0234。探针不随正常构建装配。

```sh
sample="$PWD/Samples/OrbitMergeFlagship"
test ! -e "$sample/Temp/UnityLockfile" &&
  "$UNITY_BIN" -batchmode -nographics -quit -projectPath "$sample" \
    -executeMethod OrbitStudioProbe.Verify -logFile -
```

两份已停用 Studio 实验的 Library 经路径、日志、进程和打开文件核对后移除。可用 KiB 分别从 16,684,456 到 16,580,920、16,584,412 到 16,906,044。同期仍在构建，不能据此推算独占字节。第三份因 dotnet 仍持有 Bee 文件跳过。

### 双端与 Go 故障恢复

**开发集成可继续，生产发布受阻。** 同基线输入和依赖比对通过。微信运行目录 (`ValidationEvidence/0e4b1e3f/WeChat-runtime.json`, pruned) 65 个文件、抖音运行目录 (`ValidationEvidence/0e4b1e3f/Douyin-runtime.json`, pruned) 12 个文件与对应导出一致，项目配置另核，测试 AppID 均匹配。开发包不含分包的目录分别为微信 1,247,774 字节 (`ValidationEvidence/0e4b1e3f/WeChat-summary.txt`, pruned)、抖音 854,516 字节 (`ValidationEvidence/0e4b1e3f/Douyin-summary.txt`, pruned)。两份导出日志均有 websockify 54998 端口占用，未验证调试器附加。未测平台审核包和真机峰值。

| 操作与通过标准 | W · Stable 2.01.2510280，iPhone 12/13 Pro 75% | T · iPhone 15 Pro 67% |
| --- | --- | --- |
| Loaded 后不切后台，首次点击 Live Ops 即进入 | Project → Reload This Project 成功。随后普通编译首击仍在 Home 3，**失败**。控制台可见平台就绪、ReportGameStart 提示，未见本轮分包哈希，不能认定原因 | 两次 Compile 后首击均成功。首次日志 data 03e2f80465d4304a、Wasm d66b6e2977a9b562 与导出匹配 |
| Line Duel 按格号 1、2、3、3，返回 Live Ops。任务、XP、活动仅增加 1、50、1 | 67/4200/84 → 68/4250/85，金币 1255 不变。普通编译后未读回运营页 | 66/3500/70 → 67/3550/71，金币 805 不变，重编后读回一致，收到 vibrateShort:ok |
| Trail → Abort → Load → 走一步 → Low Mem → Unload，活动引用应保留，卸载清零 | 模拟低内存后 Scenes 1、Tiles 2/14、Pool 1/0、Refs 1，卸载后 Scenes 0、Pool 0/0、Refs 0 | 相同，控制台见 OrbitTrail Additive。未触发系统内存压力 |

W+G 在完整重载后进入 Live Ops → Debug Lab → Order Lab。使用空 SQLite、回环 HTTPS、开发登录和模拟收据，微信沿用调试配置。T 保持域名校验开启，缺已登记的受信 HTTPS 服务，本轮未复测 T+G。以下仅验证本地服务真实通信与幂等恢复。

1. Catalog 显示 3 个 SKU，含 starter.ios。Bundle → Reload → Replay → Alias，别名冲突返回 409，Check Wallet 为 2000/50、Match、Ack 1。
2. DropAck → Reload，Fulfilled、Bundle True、2000/550、Pending 1、Ack 2。Recover 两次后 Check Wallet 为 Match、Pending 0、Ack 3，余额不变。
3. Mixed 在 Remote 7、Stars 0 中断。停本次 Go 服务，Reload → Mixed 得 PendingRecovery、network_unavailable。用原库重启 Go 再点 Mixed，Applied、Remote 7、Stars 4。Reload 后再点两次保持 7/4。数据库前后快照 (`ValidationEvidence/0e4b1e3f/WeChat-recovery.txt`, pruned)一致，两个商品各一笔 PAID，远端奖励一笔。此处客户端只重载数据，未杀进程，也未验证渠道扣款。

仅移除本次导出副本 orbit-wechat.FBfYirWB、orbit-douyin.FIu0Xtqc 的样本 Library。已查构建日志、真实路径、锁、进程及打开文件，清理前后复核导出和运行目录。可用空间分别从 13,732,176 到 16,175,744 KiB、16,172,940 到 18,895,532 KiB，整体净增约 4.92 GiB。

## 原生收据确认回归

2026-12-26，修复提交 `a04e36d`。默认 Editor 输入为 `aa53ee33`，相对 fd11fbb1 的 914 个输入 (`ValidationEvidence/fd11fbb1/Editor-inputs.json`, pruned)仅变更 NativePlatformAdapters.cs 和门禁重建的分析器 DLL。可选实验 `0c409301` 在默认输入上仅改组合根和程序集引用。差异哈希 (`ValidationEvidence/aa53ee33/inputs.json`, pruned)按顺序覆盖原 files 同名键后重新计算 SHA-256，两次均与记录相符。小游戏默认装配另见[运营与奖励对照](#aa53ee33-运营与奖励对照)。本次未接入真实商店、签名或原生平台登录。

| 环境 | 验收步骤与标准 | 实测 |
| --- | --- | --- |
| .NET [适配器用例](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/PaymentBridgeTests.cs) | 只提供购买委托，新购应禁用，直接调用也不得扣款。补齐委托后使确认失败，再只保留确认委托恢复原交易 | 修复前 (`ValidationEvidence/aa53ee33/before.txt`, pruned)缺少确认委托仍返回成功。修复后 (`ValidationEvidence/aa53ee33/gates.txt`, pruned)一次结账、两次确认，缺委托时零次结账。209 项 .NET、18 项 Go 含竞态检查通过。首次全量门禁因隔离目录缺少 runtimeconfig 中断，移开中间产物后重跑通过 |
| E+G [原生通道实验](README.md#原生商店确认实验) | 在独立副本应用补丁，Live Ops → Debug Lab → Order Lab。Catalog、Bundle、Replay、Alias、错单、取消、DropAck、Reload、Recover 两次。丢确认只能重试确认 | 实验结果 (`ValidationEvidence/aa53ee33/variant.txt`, pruned) 46 项通过。ReceiptBinding_AndLostAck 从 2000/50、Pending 0、Ack 1 到 2000/550、Pending 1、Ack 2，重读为 Fulfilled。恢复两次后又建两笔推送待单，此时 2000/550、Pending 2、Ack 3。真实本机 HTTP，模拟商店。移除确认委托的负向对照仅在 .NET 执行 |
| E+G 默认装配 (`ValidationEvidence/aa53ee33/normal.txt`, pruned) | 回归默认 TestStore、服务端验单、丢确认、跨进程补发 | 主工程 11+2、独立样本 46 项通过。两种装配跨进程均只记 1 笔、7 颗宝石。默认 (`ValidationEvidence/aa53ee33/Editor.json`, pruned)和可选 (`ValidationEvidence/aa53ee33/NativeLab.json`, pruned)分别保留 Unity 导入差异及依赖锁 |

核对物理路径、锁和进程后，仅清理实验副本克隆的 PackageCache。清理前后可用空间 21,668,820 → 21,671,904 KiB，增加 3,084 KiB。默认副本仍保留。

### aa53ee33 运营与奖励对照

补测日期为 2026-12-26。微信 (`ValidationEvidence/aa53ee33/WeChat.json`, pruned)和抖音 (`ValidationEvidence/aa53ee33/Douyin.json`, pruned)均从默认装配导出，三端输入及 UPM 锁一致。开发者工具前后分别核对微信 65 个文件 (`ValidationEvidence/aa53ee33/WeChat-runtime.json`, pruned)和抖音 12 个文件 (`ValidationEvidence/aa53ee33/Douyin-runtime.json`, pruned)，测试 AppID 匹配。T 保持域名校验开启。下表使用本机存档、[本地奖励](Assets/Game/Bootstrap/LiveOpsBindings.cs)和模拟活动时间，不调用渠道或 G。

| 入口及操作 | 预期与实测 |
| --- | --- |
| T Compile → Live Ops，W 完整重载 → Live Ops | 两端均首点进入。T 控制台见数据 f426cd6307827495，初始 700 金币。W 见 Platform ready、Loaded，初始 1220 金币，仍有 GL_INVALID_ENUM。未用模拟 Home，未证明 W 普通编译首触已修复 |
| Early → Prize → Grace → Prize → End → Prize → Open | T 首次 event_closed，宽限期发 40 至 740，结束后重领提示 Prize already claimed。W 旧档宽限期提示已领，仍为 1220 |
| Daily、Quest、Pass、Gift 各连点两次，VIP → Stats，再点前四项和 Prize、Stats | W 最终 1255，签到 2、当日礼包 1。T 最终 805，签到 1、当日礼包 1。再次领取两端余额、次数不变。只记录累计结果，旧档领取状态不同，不推断各项都首次发奖 |

两次导出都有 54998 端口占用提示，调试代理未验。核实临时工程来源、进程、锁与文件指纹后，仅清理这两份导出副本的 Library。W 可用 KiB 14,163,632 → 16,570,328，T 16,525,648 → 19,091,340，合计增加约 4.74 GiB。保留导出及验证材料。

## 基线 fd11fbb1

2026-12-26，修复提交 `10e32b5`。与 [dc50e133](#基线-dc50e133) 相比，914 个输入 (`ValidationEvidence/fd11fbb1/Editor-inputs.json`, pruned)中仅两个池实现、PlayMode 测试和门禁重建的分析器 DLL 变化。除 DLL 外均与 Git 提交相同。重点复验 Snake 数据池和 Trail 预制体池。以下区分同版实测、前版沿用和未验证项。

| 路径 | 正常与异常标准 | 结果 |
| --- | --- | --- |
| [数据池](../../Packages/com.hcgf.framework/Runtime/Pooling/BoundedObjectPool.cs) → [回调测试](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/Program.cs) | 首次租借、预热复用和归还时抛错。活动与空闲数均应归零，旧句柄失效。归还中嵌套租借不得取走仍在清理的对象 | 修复前 (`ValidationEvidence/fd11fbb1/Pool-before.txt`, pruned)首次租借异常导致活动计数泄漏。修复后 (`ValidationEvidence/fd11fbb1/Offline-cases.txt`, pruned)通过。208 项 .NET、18 项 Go 含竞态检查通过，模拟支付和广告警告 (`ValidationEvidence/fd11fbb1/Gates-summary.txt`, pruned)仍在 |
| [预制体池](../../Packages/com.hcgf.framework/Runtime/Pooling/GameObjectPool.cs) → [PoolCallback](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs) | 在真实 GameObject 上注入 OnRent、OnReturn 异常。回调时位置已设置，坏实例下一帧销毁。再租还应有一个可用实例 | E Pool_CallbackFailure 通过，含旧句柄拒绝、复用恢复。只在测试组件中注入异常，玩家不需要手动制造异常 |
| Unity 与本地 Go (`ValidationEvidence/fd11fbb1/Editor-summary.txt`, pruned) | 关卡重启、存档、跨账号隔离、退款、重复确认、故障重试 | E 主工程 11 + 2、Samples 46 项 (`ValidationEvidence/fd11fbb1/PlayMode-cases.txt`, pruned)通过。跨进程三阶段账本仍为 1 次、7 颗宝石。开发身份和模拟商店不覆盖生产回调 |

### 双端对象回收与重启

**可继续开发集成，不能放行生产。** 微信运行文件 (`ValidationEvidence/fd11fbb1/WeChat-runtime.json`, pruned) 65 个、抖音运行文件 (`ValidationEvidence/fd11fbb1/Douyin-runtime.json`, pruned) 12 个与导出一致，项目配置另核，测试 AppID 均匹配。扣除分包后微信 (`ValidationEvidence/fd11fbb1/WeChat-summary.txt`, pruned) 1,247,774 字节、抖音 (`ValidationEvidence/fd11fbb1/Douyin-summary.txt`, pruned) 854,516 字节，仅为目录统计。两端导出日志均报调试代理端口 54998 占用，游戏实际进入，未验证调试代理。以下为开发者工具现场读数，格子从左上角 0 开始按行编号。

| 操作与标准 | W / T 实测 |
| --- | --- |
| Live Ops → Trail，Abort 不保留资源，再 Load，点 2、1 后 Low Mem 只清空闲对象 | 两端 Cancelled，场景、池和引用清零。加载后池 0/4，模拟低内存后 2/14，池 1/0，引用 1 |
| 继续 2、3、7、6、10、9、8、12、13、14、15、11，胜利后 Unload | 两端 14/14，池 13/0，引用 1。卸载后场景 0、池 0/0、引用 0 |
| Live Ops → Snake，2、1 碰撞，New Round 后 2、3、7、6、5、9、8、12、13、14，重复末格 | 两端重开复用 2，最终果实 5/5、长度 7、复用 7 |
| Line Duel 点 1、2、3、3，再进 Live Ops。三胜合计任务 +3、XP +150、活动 +3，重启应保留 | W 64/4050/81 → 67/4200/84，金币 1220。T 63/3350/67 → 66/3500/70，金币 700。重启均保留 |
| Debug Lab → Buffer 连点三次，过期命令不得执行。Vault 点 0、10、7、13、1、3 核账 | W 240 ms、T 400 ms，均从 Pending 1 Last A 到 0 Last D。模拟 Vault 均 600s、Free 3、Paid 0、Seq 4、Recovered 0 |

- W Stable 2.01.2510280，iPhone 12/13 Pro 75%，加载数据包 b99e6cc1ca94305b。首次完整重载，Loaded 后直点 Live Ops 成功。普通编译后点同一位置停留 Home 3。再次完整重载时窗口激活前后位置变化，首次坐标落在按钮下方，不计入首触样本。校正位置后不用切后台即可进入。还观察到 GL_INVALID_ENUM，真机待查。**微信普通编译首次触摸未通过**，根因仍未确定。勿自动重放点击，避免重复交易。
- W+G 复用工具原有网络调试豁免，隔离 SQLite 初始会话、云档、订单均为零。Cloud Sync CAS → Save Lab → Restore Board，显示 Board matches v1。Race 第二次返回 409 并阻断旧写，第五次 Verified v2、3 badges。数据库 (`ValidationEvidence/fd11fbb1/WeChat-cloud.txt`, pruned)确认两个开发身份，热档 v1、归档 v2、订单 0。只验证同档读回和冲突合并。服务已停止，临时私钥已清除。
- E 可选 YooAsset 2.3.18 与默认本地资源分开验证。离线 (`ValidationEvidence/fd11fbb1/YooAsset-offline.txt`, pruned)和本机 HTTP (`ValidationEvidence/fd11fbb1/YooAsset-remote.txt`, pruned)各 46 项通过，含缺包拒绝、恢复、Slide 往返。HTTP 主地址 503 后切备用，重启无包请求，主备同时失败后只补缺失标记。未测公网 CDN 或小游戏 YooAsset。
- T iPhone 15 Pro 67%，数据 a91475e5ddf8c7fe、Wasm 61eb3abe93b46c35。两次编译后直点 Live Ops 均进入，控制台多次 vibrateShort:ok。域名校验开启，无私有覆盖。前版 21100 域名名单限制未解除，本轮未重试 T+G，历史调试豁免不能证明正式联网。
- 对照[源码能力追踪](#源码能力追踪)和[渠道与真机复验](#渠道与真机复验)。本轮未逐一重玩所有玩法，真实登录、广告、支付及验签、统计 SDK、合规域名、真机资源指标和人工接入验收仍待完成。

### 临时缓存清理记录

按任务日志核对隔离路径和用途，排除锁与进程占用，保留导出、复现和证据。下列为各次操作前后磁盘可用 KiB，差值合计约 12.42 GiB，受 APFS 共享和同期写入影响。

| 隔离缓存 | 清理前 | 清理后 |
| --- | ---: | ---: |
| a2f66de6 两份 PackageCache | 19184924 | 19196288 |
| dc50e133 微信 Library | 13751436 | 16223060 |
| 抖音离线输入不匹配的旧副本 Library | 13148616 | 15872972 |
| dc50e133 两份 PackageCache | 15336924 | 15340476 |
| dc50e133 抖音 Library | 15336516 | 18026680 |
| fd11fbb1 微信 Library | 17456892 | 19900160 |
| fd11fbb1 抖音 Library | 19899652 | 22574880 |

## 基线 dc50e133

2026-12-26，源码 `3bb570a`。逐项核对914 个输入 (`ValidationEvidence/dc50e133/Editor-inputs.json`, pruned)，913 个与提交一致，仅分析器 DLL 由门禁重建。**开发集成可继续，生产发布仍受阻**。详见[源码能力追踪](#源码能力追踪)和[外部条件与复验](#渠道与真机复验)。接口命中、提供者注册和测试数均不折算功能通过率。

| 路径 | 结果 | 限制 |
| --- | --- | --- |
| Live Ops → [Debug Lab](Assets/Game/Bootstrap/DebugLab.cs) → Profile、Buffer | B 后入队却比 A 先过期。旧版 Commands_MixedExpiry 报 expired middle entry not reclaimed。[修复](../../Packages/com.hcgf.framework/Runtime/Commands/CommandBuffer.cs)后先回收过期项再入队，保留 A。离线 (`ValidationEvidence/dc50e133/Offline-cases.txt`, pruned) 207 项 .NET、18 项 Go 测试通过，含竞态检查 | 手动推进实验时钟，不改变游戏帧率。开发覆盖只在实验设置中展示 |
| Unity (`ValidationEvidence/dc50e133/Editor-summary.txt`, pruned) 与本地服务 | 主工程 11 + 2，独立样本 45 项 (`ValidationEvidence/dc50e133/PlayMode-cases.txt`, pruned)通过。跨进程补发三阶段均通过，SQLite 操作数 1、宝石 7，重启不增发 | 本地开发身份与模拟商店。门禁 (`ValidationEvidence/dc50e133/Gates-summary.txt`, pruned)仍提示广告和支付模拟 |
| G 关闭开发鉴权，使用测试证书访问 HTTPS | 健康检查、校时 200，开发接口 404，登录 501，零会话 (`ValidationEvidence/dc50e133/Bff-closed.txt`, pruned) | 只验证未配置身份验证器时拒绝，不能用开发身份上线 |

### 可选资源装配与微信实测

- 在同一份源码的隔离副本中启用 YooAsset 2.3.18，配置区别于默认三端包。离线实体包 (`ValidationEvidence/dc50e133/YooAsset-offline.txt`, pruned)和本地 HTTP 包 (`ValidationEvidence/dc50e133/YooAsset-remote.txt`, pruned)各通过 45 项和三次补发启动。缺包时未进入场景，恢复后场景和标记正常加载。主地址 503 后备用地址提供两个包，重启零包请求。删除缓存中的标记包并制造主备 503，恢复后只下载标记。未验证公网 CDN 或小游戏资源压力。
- W Stable 2.01.2510280，iPhone 12/13 Pro 75%。Player 与分包一致 (`ValidationEvidence/dc50e133/WeChat-summary.txt`, pruned)。Project → Reload This Project，Loaded 后直点 Live Ops 一次进入。普通编译后首次直点失败，另按 180 ms 仍停在 Home 3，模拟 Home → 1001 才能进入。**首触不稳定，未解决**。未改输入桥，不把偶发成功归因于命令队列修复。
- W Live Ops → Debug Lab → Buffer 三次，实装 240 ms，Pending/Last 依次 2/-、1/A、0/D。再入队，点 Profile 四次为 Douyin Dev 400 ms、0/-。Vault → Reset → Free only → +300s → Recall → Reload → Sync 为 600 秒、3/0、Seq 4、Recovered 0。Line Duel 点 1、2、3、3 后任务/经验/活动 从 63/4000/80 变为 64/4050/81，金币 1220，重启保留。
- W+G 使用工具既有网络调试豁免和全新 SQLite，Cloud Sync CAS 返回 v1，Save Lab → Restore Board 返回 Board matches v1。Race 第二步 409、Retry blocked，第五步 Verified v2、3 badges。服务端读回 (`ValidationEvidence/dc50e133/WeChat-cloud.txt`, pruned)两个开发身份、热档 v1、归档 v2、订单 0。仅验证同档读取与冲突合并，未换真实账号。

### 抖音与三端比对

微信 65 文件 (`ValidationEvidence/dc50e133/WeChat-runtime.json`, pruned)、抖音 12 文件 (`ValidationEvidence/dc50e133/Douyin-runtime.json`, pruned)及测试 AppID 均匹配。Editor 和双端输入、依赖锁一致，双端开发配置同为 HTTPS 49690 和模拟广告。抖音主目录 (`ValidationEvidence/dc50e133/Douyin-summary.txt`, pruned)不含分包，854516 字节。第一次 Configure 卡在进程创建，单独重试漏传服务配置的离线包被比对拒绝，已排除。正确配置重建后调试代理端口 54998 占用，未验远程调试。工具实际加载数据 be61ee3b6582153b 和 Wasm 5ba8fa1610749adf。

- T iPhone 15 Pro 67%，两次 Compile 后 Loaded → Live Ops 首次点击均进入。Debug Lab → Buffer 三次，400 ms 下依次 2/-、1/A、0/D。再入队，Profile 三次切到 Douyin 300 ms、0/-。Vault 同微信路径，600 秒、3/0、Seq 4、恢复 0。
- T Line Duel 1、2、3、3 后任务/经验/活动由 62/3300/66 变为 63/3350/67，金币 700，重启保留。三次 vibrateShort:ok 只证明工具回调。域名检查开启，21100 的条件无变化，未重复放宽校验，T+G 成功路径仍未验。

## 基线 a2f66de6

2026-12-26，修复提交 `2e48612`。914 个输入 (`ValidationEvidence/a2f66de6/Editor-inputs.json`, pruned)逐项核对，仅门禁重建的分析器 DLL 与提交不同。**开发集成可继续，生产发布仍受阻**。本轮范围见[模块与提供者索引](#模块与提供者源码索引)。[生产验收待办](#生产验收待办)继续有效。

| 场景 | 本轮结果 | 边界 |
| --- | --- | --- |
| [Vault](README.md#vault-双账本与离线恢复) | E 复测[双端发现的扣回差异](#forge-expedition-与-vault-双端对照64e36d5f)。Reset → Free only → +300s → Recall → Reload → Sync，与 Recall 前先 Sync 均为免费 3、付费 0、恢复 0 | 本地模拟燃料。[模型](../../Packages/com.hcgf.framework/Modules/Economy/DualLedgerInventoryModel.cs)先按原容量恢复。90 秒场景保留 30 秒进度，300 秒场景重新计时 |
| Unity (`ValidationEvidence/a2f66de6/Editor-summary.txt`, pruned) | 主工程 11 + 2、独立样本 45 项 (`ValidationEvidence/a2f66de6/PlayMode-cases.txt`, pruned)、跨进程补发 3 项均通过。E+G 会话隔离、云档冲突、丢确认、退款重放与配置重试通过。重启两次后仍为 1 次发奖、7 颗宝石 | 本地 Go 服务和开发身份。商业渠道为模拟，未验证商店扣款或平台账号 |
| 门禁 (`ValidationEvidence/a2f66de6/Gates-summary.txt`, pruned) | 206 项 .NET、Go 竞态检查通过。Regen_ClawbackAfterIdle 修复前失败，修复后通过 | 样本 Doctor 仍提示广告与支付依赖开发模拟 |

### a2f66de6 微信、抖音与本地服务

E/W/T 基线、依赖锁和开发配置已比对。W、T 均在开发者工具实测，模拟燃料、开发身份及本地成长数据不涉及真实扣费。开发包主目录排除分包，不能代替平台上传统计和真机内存验收。

| 操作与标准 | 微信 Stable 2.01.2510280 | 抖音 iPhone 15 Pro 67% |
| --- | --- | --- |
| 完整导出后核对测试 AppID、运行文件和 Player | 主目录 1247774 B (`ValidationEvidence/a2f66de6/WeChat-summary.txt`, pruned)，65 文件 (`ValidationEvidence/a2f66de6/WeChat-runtime.json`, pruned) | 主目录 854516 B (`ValidationEvidence/a2f66de6/Douyin-summary.txt`, pruned)，12 文件 (`ValidationEvidence/a2f66de6/Douyin-runtime.json`, pruned)。加载数据 dfbafdcf6a15ecad 和 Wasm 9e60fe083c68cbe9 |
| Loaded 后直接点 Live Ops 应进入 | **失败**。iPhone 12/13 Pro，重载 75%、普通编译 100%、再编译 75% 均未进入。第三次编译期间切换工具。模拟 Home → 1001 后进入，后续测试在恢复后执行 | 两轮编译后均首次点入，第二轮编译期间切换工具 |
| Vault 按上表两条路径，再用 +60s、+30s 代替 +300s，扣回后 Reload → Sync → +30s → Sync → Reload → Audit | 600 秒均免费 3、付费 0、恢复 0，Seq 4 和 5。部分周期在 420 秒显示 offline_regen 免费 +1，余额 3/0 | 两条路径及部分周期与微信一致 |
| Line Duel 从 0 编号点 1、2、3、3，Live Ops 查任务、经验、活动，重编译再查 | 62/3950/79 → 63/4000/80，金币 1220，重启保留 | 61/3250/65 → 62/3300/66，金币 700，重启保留。三次 vibrateShort:ok，未验振感 |

- 微信替换运行文件后首次普通编译报 Fatal Error，仍请求旧 Wasm 2488e7ae7f2ede07。磁盘 game.js 与新文件均指向 1a848c7f04214b94。Project → Reload This Project 后启动成功。更换导出时需核对加载版本，不能只看磁盘。首触仍未解决，本次未添加原生监听器，根因未定。
- 微信复用工具既有网络调试豁免。Cloud Sync CAS → Live Ops → Save Lab → Restore Board，写入并比对同档 v1。Race 五次，第二次 409、Retry blocked，最后 Verified v2、3 badges、Hot v0、Offline 2/0。新库查询 (`ValidationEvidence/a2f66de6/WeChat-cloud.txt`, pruned)确认两个身份、热桶 v1 和独立归档 v2。抖音保持域名校验开启，未重复临时豁免，本轮无成功链路。
- 抖音 Live Ops → Device → Record，依次点 1 至 8 得 Win，Stop → Status → Discard。控制台收到 start、complete 和临时 WebM 路径，界面 Ready → Discarded，未分享或验播放。Sidebar 返回 checkScene:ok、isExist=true，仍提示 Sidebar entry unconfirmed，不能计作进入成功。

## 基线 64e36d5f

2026-12-26，代码 `f0f2ab9`。914 个输入中 913 个与提交逐字节一致，唯一差异为门禁重建的 `HCGF.Codegen.dll`。当前结论为**可继续开发集成，暂不放行生产发布**。以[模块与提供者源码索引](#模块与提供者源码索引)逐项复验。未列入本轮的小游戏流程及可选装配沿用历史记录定位，不计本轮通过。

| 范围 | 已验证 | 使用边界 |
| --- | --- | --- |
| 核心、存档、UI、玩法 | Editor 输入 (`ValidationEvidence/64e36d5f/Editor-inputs.json`, pruned)与45 项独立样本测试 (`ValidationEvidence/64e36d5f/PlayMode-cases.txt`, pruned)。含大厅路由、远征进度、账号隔离、附加和单场景往返 | 可作为本地玩法和工程接入参考。移动端性能、资源上限及真实系统回调仍需[真机复验](#渠道与真机复验) |
| 广告、支付、隐私 | 离线门禁 (`ValidationEvidence/64e36d5f/Gates-summary.txt`, pruned)共 205 项 .NET 通过，Go 竞态测试通过。Doctor 保留两个商业化警告 | 样本选用广告与购买模拟提供者。禁止把模拟发奖、开发验单或本地观察器当作广告填充、支付、归因上线证据 |
| 客户端与服务端 | Unity 结果 (`ValidationEvidence/64e36d5f/Editor-summary.txt`, pruned)宿主 11+2、样本 45、分进程补发 3。E+G 会话、归档冲突、配置重试、订单与退款。补发三次启动后操作 1、钻石 7、会话 2 | Go 使用回环地址、测试身份及临时库。正式账号、支付验签和公网证书未验 |

### 展示前撤权与切号

[回归用例](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) `AdDispatch_ConsentAndOwnerAtAudioBoundary` 修复前在直接调用未授权展示时失败，55 通过、1 失败。修复[展示协调器](../../Packages/com.hcgf.monetization/Runtime/Ads/Presentation/AdPresentationCoordinator.cs)后该套件 56 项通过。对激励与插屏各执行一遍。未授权、音频中断时撤权、音频中断时切号均为零次渠道展示。恢复音频时切号得到 OwnerChanged，新用户可单独展示。

[旗舰场景测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.EndToEnd.cs) `StandaloneFlagshipScene_EndToEnd_RealButtons_RoslynBootstrap_And_DiskPersistence` 中，经 HUD 授权后监听 AudioInterruptEvent，在中断时撤权，再检查中断和恢复配对、consent_required、余额不变、运行门关闭。解除监听、重新授权并完整观看模拟广告，增加 200 金币。此处撤权由测试监听器触发，用户手动点按可验证展示前拒绝与重新授权。

### 小游戏模拟实验

本次 E/W/T 输入和解析依赖一致。开发包与各自 Player 的 Wasm、数据一致，运行文件和测试 AppID 在操作前后两次核对。以下均为开发者工具实测，广告仅使用独立模拟账本。

| 步骤与预期 | 微信 iPhone 12/13 Pro 100% | 抖音 iPhone 15 Pro 67% |
| --- | --- | --- |
| 核对导出、加载与运行文件 | 主目录 1247774 B (`ValidationEvidence/64e36d5f/WeChat-summary.txt`, pruned)，加载 7997394 B，65 文件相符 (`ValidationEvidence/64e36d5f/WeChat-runtime.json`, pruned) | 主目录 854516 B (`ValidationEvidence/64e36d5f/Douyin-summary.txt`, pruned)，数据 c693158b7c365712，12 文件相符 (`ValidationEvidence/64e36d5f/Douyin-runtime.json`, pruned) |
| 平台就绪后，首次直接点 Live Ops 应进入 | Stable 2.01.2510280，Reload This Project 时先点编辑区，普通编译后直接点，两轮均进入。切到抖音再切回，Back to Merge 有效。未用 Home 或短拖，结束恢复 75% | 两轮 Compile 后首点均进入 |
| Line Duel，从 0 编号点 1、2、3、3，终局只结算一次。重载再查 Live Ops | 任务 56→57，XP 3650→3700，活动 73→74，金币 1100。普通编译后保留 | 任务 55→56，XP 2950→3000，活动 59→60，金币 580。Compile 后保留，vibrateShort:ok |
| Live Ops → Debug Lab → Ad Lab，依次执行下列操作 | 符合下列结果，返回主界面仍为 1100 金币、200 付费币 | 符合下列结果，返回主界面仍为 580 金币、100 付费币 |

1. Banner、Watch 得 consent_required，余额与事件均为 0。Allow、Banner、Lost、Quote 后横幅开启，Frozen 20 Unconfirmed。
2. Deny、Retry 后横幅关闭，拒绝发奖。Allow、Retry、Quote 后 Frozen 20 Fulfilled，余额 20、事件 1。Replay 增量 0。
3. Dup Rev、Replay 后余额 40、事件 3，重放增量 0。Banner、NoAds、Banner 后显示 Banner blocked。Reset 返回主界面，点 Watch Rewarded Ad 仍为 consent_required。

微信沿用工具已有域名及证书豁免，回环 HTTPS 连接新库。Cloud Sync CAS 写入 v1，Live Ops → Save Lab → Restore Board 在普通编译前后均为 Board matches v1。仅比对同档。Race 五次，第二次 409、Retry blocked，最后 Verified v2、3 badges、Hot v0、Offline 2/0。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)为 [Race](Assets/Game/Bootstrap/CloudRace.cs) 创建独立身份，数据库 (`ValidationEvidence/64e36d5f/WeChat-cloud.txt`, pruned)确认两个范围，主棋盘热桶 v1 与竞态归档 v2 分离。抖音保持域名校验，本版未取得 T+G 成功证据。

微信控制台出现 GL_INVALID_ENUM、worker reportRealtimeAction 不支持等提示。可完成上述交互，未证明控制台无错或历史首触问题已消除。

### 双端音频与场景回归

运行包在操作前后均与 64e36d5f 的运行报告相符。W 100%，T 67%，结束将 W 恢复至 75%。低内存由样本按钮触发，未模拟系统杀进程。

| 操作和通过条件 | 微信开发者工具 | 抖音开发者工具 |
| --- | --- | --- |
| Live Ops → [Sound Lab](Assets/Game/Features/OrbitMerge/SoundPanel.cs)，Warm、Hold 两次、Low Mem。重复持有不增加租约 | Cache 1、Refs 1 | Cache 1、Refs 1。首次播放前出现两条音频未加载即查询长度的提示 |
| Loop、Pop、Status、Pop。系统录音确认能听到循环音和短音。Stop、Free、Low Mem 应全部释放 | 游戏内两个音量均为 50%，能听到两类声音。Cache/Refs 2/3 → 0/0 | 第一次播放后测试工具未能执行完整停止操作。再次播放并录音，音量均为 100%，两类声音可辨，2/2 → 0/0。仍需在目标设备复查预热和首次解码 |
| Live Ops → [Trail](Assets/Game/Bootstrap/TrailStage.cs)，Abort、Load，格子从 0 编号。1、2、3、7、11 不得提前出关 | Save EXIT for last，5/14、Pool 4/0、Refs 1 | 相同结果，控制台显示 Additive |
| 6、10、9、8、12、13、14、15、11、11。终局只结算一次，再 Unload | 14/14、Pool 13/0、Refs 1，卸载后场景、池、引用均为 0 | 同样归零，振动回调成功，未验真机振感 |
| [Slide](Assets/Game/Features/OrbitMerge/SlideView.cs) 按九格位置从 1 编号。4747、Undo、4589 后应耗尽。Retry，按 4589、63214589、78963214589 通关，关间点 Next | Out of moves 后重试，最终 All three solved | 相同结果，控制台显示 Single |
| Merge → Live Ops，核对 Trail 结算及单场景返回 | 任务 57→58，XP 3700→3750，活动 74→75，金币仍为 1100 | 任务 56→57，XP 3000→3050，活动 60→61，金币仍为 580 |

### 双端存档、会话与配置

64e36d5f 两端运行文件和测试 AppID 在操作前后均与报告一致。W 使用 100% 并在结束后恢复 75%，T 使用 67%。以下各行按执行顺序排列。只有 Host Slots 使用平台存储。损坏与不确定写入在内存中注入，Sessions 使用本地实验身份，配置版本由按钮注入。本组未做平台登录、真机配额测试或线上分发。

| 操作及预期 | 微信、抖音开发者工具实测 |
| --- | --- |
| Live Ops → Save Lab → [Host Slots](Assets/Game/Bootstrap/SaveLab.cs)。独立探针提交后重建模型并核对值和序号 | W 11→12 verified，显示剩余 10221 KiB。T 10→11 verified，剩余容量 unknown |
| Seed、Upgrade、+10、Reload、Damage。新槽损坏后应从旧槽恢复并保留迁移结果 | 两端均为 CRC failed. Older slot restored，A v2、Seq 1、Score 10、Stars 1 |
| Unsure、+10、Retry 两次，不能重复加分 | 两端均为 Nothing pending，Seq 2、Score 20、Stars 1 |
| [Sessions](Assets/Game/Bootstrap/SessionLab.cs) → Watch、Hold、Wait、B、Finish、Deliver，拒绝 A 的批次和延迟回调 | 两端均先报 owner_changed，再报 Stale callback blocked。B Epoch 2，Saved 0、Points 0 |
| B 点 Hold、Finish、Wait、Deliver。再 Wait、A、B、Deliver，重登同名玩家后拒绝旧回调 | 两端均为 B Epoch 4，Saved 2、Points 11，Stale callback blocked |
| Watch、Hold、Wait、Exit、Finish、Deliver、Check，退出实验后不处理过期回调，释放全部作用域 | 两端均显示 Closed、Stale callback blocked。Check 列出 Player、Game、Run、Scene、UI、Tx、App 均已停止 |
| Live Ops → [Config Lab](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) → V1、Freeze、V2、Kill、Play，冻结时仍应停用 | 两端留在配置页，Drop 3、v2、Frozen、OFF，提示 Meteor disabled |
| Allow、Thaw、Undo，启用新值后回滚。再点 99、NaN、Play，实际玩法应保留有效间隔 | 两端解冻为 Drop 4 v2 Live ON，回滚后 Drop 3 v1 Live ON，进入 [Meteor](Assets/Game/Core/PuzzleRounds.cs) 每三发下落一次 |
| 炮台从左到右 A 至 D。首关 AAB BBC CCD DDA。第二关先连点 A 九次，Continue 重试。每关将上一关成功序列循环右移一列，末关通关后再点 A，返回 Live Ops 核对四次结算 | 两端第一关前三发清除 2/8，第二关失败时 1/8，最后均为 Sector 4/4、8/8。W 任务 58→62、XP 3750→3950、活动 75→79，金币仍为 1100。T 任务 57→61、XP 3050→3250、活动 61→65，金币仍为 580 |

### Forge Expedition 与 Vault 双端对照（64e36d5f）

- W / T 开发者工具，Samples → [Forge Expedition](README.md#forge-expedition-综合示例)，沿用满级护甲、已领日箱的本地档。[进入战斗](Assets/Game/Features/Expedition/ExpeditionUseCase.cs)后重复 Fight、能量不足时 Fire、两次 Shield，返回大厅再进入。两端均保留体力 2/3、HP 14、盾 10、能量 1、敌人 HP 18。连续三胜后再点 Fight、升级和日箱，均停在 Resting 0/3。W 第 5 轮进入第 6 轮，胜场 12→15，免费币 1100→1220。T 第 4 轮进入第 5 轮，9→12，580→700。Live Ops 余额一致，未授权视频不可用。首次升级、首次领奖仅引用 E 的 Expedition_Suspend_Settle_Upgrade_AndDailyChest。
- W / T [Vault](Assets/Game/Bootstrap/VaultLab.cs) 模拟燃料发现异常。Reset → Free only → +300s → Recall → Reload → Sync，600 秒时均显示 Free 5 / Paid 0、Recovered 4。仅在 Recall 前加一次 Sync，两端均为 Free 3 / Paid 0、Recovered 0。按扣回前上限只应补 2，扣回后应从 600 秒重新计时。此版本未通过该项，未触发真实退款。

### 生产验收待办

- **首触与生命周期**。微信旧版本出现丢触。保留两端原始包，分别在单工具和双工具运行下完整重载，Loaded 后首点 Live Ops。记录触摸事件、面板变化及前后台。要求每次首点即进入，短拖和 Home 恢复均计失败。再以独立鼠标和真机复验。
- **本地网络与正式网络**。抖音本地 HTTPS 受域名校验限制。临时测试豁免须限定单次并恢复。正式验收使用平台已登记的受信 HTTPS 地址，打开校验后执行校时、云档上传、冲突和恢复。须同时核对客户端、服务端和数据库版本。回环豁免通过仅证明开发链路。
- **商业化和账号**。见[渠道与真机复验](#渠道与真机复验)。未取得渠道条件前，广告、支付和正式登录不可标记为生产通过。正式包还需执行 Release Doctor，确认无开发模拟提供者。
- **设备资源**。在目标真机用平台工具记录首包、存储和内存峰值。首包不超过 4 MB、存储不超过 10 MB，内存按[平台预算](../../Docs/modules/platform-matrix.md)复核。观察预热、播放、低内存和重新加载，排除静音、阻塞与活动资源被释放。

## 基线 d827c633

2026-12-26，`52bb683`。默认装配，三端输入 (`ValidationEvidence/d827c633/Editor-inputs.json`, pruned)及解析依赖一致。914 项中只有门禁重建的分析器与提交不同。离线门禁 (`ValidationEvidence/d827c633/Gates-summary.txt`, pruned) 204 项 .NET 与 Go 竞态测试通过。第一次启动前遗漏证据目录，补建后 Unity (`ValidationEvidence/d827c633/Editor-summary.txt`, pruned) 宿主 11+2、样本 44 (`ValidationEvidence/d827c633/PlayMode-cases.txt`, pruned)、补发跨进程 3 通过。停用调试模块另见[独立副本](#停用调试模块的独立对照)。

| 操作与预期 | 微信开发者工具 | 抖音开发者工具 |
| --- | --- | --- |
| 核对临时运行工程及首触 Live Ops | 65 个文件匹配 (`ValidationEvidence/d827c633/WeChat-runtime.json`, pruned)，加载 7997750 字节，iPhone 12/13 Pro 100%。首次直点无响应，短拖再点进入 | 12 个文件匹配 (`ValidationEvidence/d827c633/Douyin-runtime.json`, pruned)，加载 `55368d6bf010fc48`，iPhone 15 Pro 67%。两次 Compile 后首点都进入 |
| Live Ops → [Debug Lab](Assets/Game/Bootstrap/DebugLab.cs) → Modules，Bind、Run、Swap、Run、Drop、Run，Boot。Reset 后点两次 Modules | 13 注册、0 停用、Ad gate Ready，6 分，13 个提供者。重置后 0 分，首项 hcgf.runtime.core Enabled | 同样 13/0、Ready、6 分、13 个提供者。释放后 Tick not bound。重置后首项 hcgf.runtime.core Enabled |
| 三连棋 1、2、3 → 关灯 0、10 → 推箱 5、6 → Undo、Redo → Next Level → 9、13、14、10、6。格子从 0 开始，四胜只结算四次 | You win、All lights off、两次 Delivered。任务 51→55，XP 3400→3600，活动 68→72，金币 1100 不变 | 同样四胜。任务 50→54，XP 2700→2900，活动 54→58，金币 580 不变。vibrateShort:ok 仅为模拟器回调 |
| 重载后再读 Live Ops，主棋盘与运营进度保留 | Reload This Project 后仍为 105 分，任务 55、XP 3600、活动 72 | Compile 后仍为 30 分，任务 54、XP 2900、活动 58 |

微信 Stable 2.01.2510280，两轮均未用 Home。首轮 Loaded 后直接点 Live Ops 无效，短拖再点可用。第二轮先在按钮内短拖，画面未切换，随后直接点进入。已恢复 75%。旧版 12b58bb1 在同机 100% 下，普通编译后等到检测报告出现再点也失败。隐藏另一工具、短拖均未稳定恢复。仍须独立鼠标和真机复验，不在业务中补发点击。

微信沿用工具原有的域名和证书调试豁免，连接本地开发身份的 Go HTTPS。Debug Lab → +Day → BFF，游戏 ServerAnchored，实验时钟 86400s、LocalUnverified。Save Lab → Race 五次，第二次 409 且禁止重试，最终归档 v2、三徽章、Hot v0、Offline 2/0。数据库摘要 (`ValidationEvidence/d827c633/WeChat-cloud.txt`, pruned)显示此时无热桶。Cloud Move 两次仅一次迁移，主棋盘上传后和重载后 Restore Board 都显示 Board matches v1。抖音保持域名校验，本轮没有联网成功证据。两端广告与购买继续使用模拟渠道。

### d827c633 资源与场景复验

再次比对两端运行文件后，在上述开发者工具执行下表。微信从 75% 改回 100% 后，主界面直点、短拖再点和重试均未进入 Live Ops，模拟 Home → 1001 后才可继续。结束已恢复 75%。前两轮的短拖无法稳定复现，首触仍未通过。

| 入口、步骤和预期 | 微信 | 抖音 |
| --- | --- | --- |
| Live Ops → [Sound Lab](Assets/Game/Features/OrbitMerge/SoundPanel.cs) → Drop、Fail、Retry、Drop、Cancel。注入失败和预取消不留缓存，重试可用 | Injected load failure、Probe ready、Cancelled before load，Cache/Refs 依次 0/0、1/0、0/0 | 同样三个提示和计数 |
| [资源租约](Assets/Game/Bootstrap/SoundBindings.cs) Warm、Hold、Low Mem，Free 后再 Low Mem。仅回收空闲资源 | 1/1 → 0/0 | 1/1 → 0/0 |
| Loop、Pop、Status，短音结束后 Low Mem、Status，最后 Drop。检查声音、缓存和引用 | 系统录音可听到两种声音，2/2 → 1/1 → 0/0 | 系统录音可听到两种声音，2/2 → 1/1，另一次 Drop 已见 0/0。控制台多次提示 `Trying to get length of sound which is not loaded.`，仍需检查解码时序 |
| Live Ops → [Trail](Assets/Game/Bootstrap/TrailStage.cs) → Abort、Load，点 0、1 后 Low Mem。只清空闲标记 | Cancelled 后 Scenes 0，加载后 1，Pool 1/3 → 1/0，Refs 1，标记仍在 | 同样取消可重试，Pool 1/3 → 1/0，Refs 1 |
| 接着点 2、3、7、11，拒绝提前退出。再点 6、10、9、8、12、13、14、15、11，通关后 Unload | Save EXIT for last，14/14、Pool 13/0、Refs 1，卸载后场景、池、引用全零 | 相同拦截、通关和归零，控制台记录 Additive |
| [Slide](Assets/Game/Features/OrbitMerge/SlideView.cs) 九格按位置从 1 编号。4、7、4、7 耗尽步数，Undo、Retry。依次走 4589、63214589、78963214589，关间按 Next | Undo 恢复一步，前两关 Solved，末关 All three solved | 同样恢复一步并过三关，控制台记录 Single |
| Replay、Merge → Live Ops，核对仅 Trail 结算一次，再进 Trail → Load | 105 分、1100 金币，任务 55→56、XP 3600→3650、活动 72→73。重入 1/14，Refs 1 | 30 分、580 金币，任务 54→55、XP 2900→2950、活动 58→59。重入 1/14，Refs 1 |

Low Mem 为样本模拟通知，表内数值为运行时 HUD 观察值。真机系统内存压力、峰值和音频表现仍待验。

### d827c633 抖音设备回归

复核导出文件匹配后，iPhone 15 Pro 67%，Live Ops → [Device](Assets/Game/Features/OrbitMerge/DevicePanel.cs)。[录屏服务](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs)负责超时和回调，[SDK 桥](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs)判断入口。

| 操作及预期 | 开发者工具观察 |
| --- | --- |
| Area，核对底部坐标和像素倍率。普通启动点 Sidebar，不应确认侧边栏来源 | 宿主窗口 393×852，安全区 top 59、bottom 818、倍率 3。HUD 为 0,102 和 1179×2277。checkScene:ok、isExist=true，显示 Sidebar entry unconfirmed |
| Record → Status → Stop → Status → Discard → Status，核对静音录屏状态 | Idle → Recording → Ready → Discarded。控制台收到 RecordComplete 和临时 WebM 路径 |
| 再次 Record 后立即返回 Merge，重进 Device。若停止缺回调，期限后应解除等待 | stopRecord called，重进 Stopping。先点数字 5 显示 Wrong order，依次点 1 到 8 仍能 Win。超过 10 秒点 Status 得到 Recording failed (-4) |
| 再开 Device，录制一次完整数字挑战，Stop 后返回并重进 | 收到 RECORD_STARTED、Win、RecordComplete 和新路径，Ready。重进为 Discarded、Tap 1 |

未分享。Discard 仅说明服务放弃路径。未验文件内容、平台文件删除、真机录制或侧边栏正向进入。

### Editor 默认提供者补验

2026-12-26，从 `8d6bdf7` 导出干净副本，仅修改[场景测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs)与[执行脚本](../../Tools/Scripts/run_unity_tests.sh)。[检查摘要和文件指纹](ValidationEvidence/EditorDefaults.txt)单列，未重建 W/T，不计入原 44 项。执行 `./Tools/Scripts/verify_all.sh` 和 `./Tools/Scripts/run_unity_tests.sh all`。脚本必须在样本 XML 中找到 `EditorDefaults_DeviceFallbacks_AndSimulatedCloudCas` 且结果通过。

- 新用例保留临时文件存档，取消测试夹具对云传输的 HTTP 覆盖。加载旗舰场景后确认 Editor、非小游戏、区域等于 Screen.safeArea，本地登录 guest_local。默认振动驱动接收 None 和 Heavy，未验证物理振感。
- Live Ops → Device → Sidebar 由 Device_UnsupportedRecording_AndNumberRush 验证不可用提示。新增契约检查确认未从侧边栏进入，导航返回 PlatformUnsupported。
- 主界面 Cloud Sync CAS 经开发模拟提供者写入 v1，按当前玩家读回可解码棋盘。用期望版本 0 再写，传输完成但业务返回冲突。重读仍是 v1，载荷逐字相同。其余 BFF 测试继续使用本地 Go 服务。广告、内购仍有两条开发模拟警告。

## 基线 12b58bb1

2026-12-26，`1d02dd5`。[云同步](../../Packages/com.hcgf.online/Runtime/CloudSave/CloudSaveSyncService.cs) 离线推送原先总返回主进度版本。修复前用主进度 v1、未写归档复现，预期归档 0，实际 1。修复后从当前账号和指定桶取版本，登出返回 0。离线成功表示跳过网络，不能标记已上传。

- 三端输入 (`ValidationEvidence/12b58bb1/Editor-inputs.json`, pruned) 与解析依赖相同，914 项只有门禁重建的分析器与提交不同。门禁 (`ValidationEvidence/12b58bb1/Gates-summary.txt`, pruned) 首次遇到单独测试残留的运行配置问题，移出临时副本中相应项目的 bin、obj 后重跑通过。Unity (`ValidationEvidence/12b58bb1/Editor-summary.txt`, pruned) 宿主 11+2、样本 44 项 (`ValidationEvidence/12b58bb1/PlayMode-cases.txt`, pruned)、补发跨进程 3 项通过。
- 微信 (`ValidationEvidence/12b58bb1/WeChat-runtime.json`, pruned) Stable 2.01.2510280，iPhone 12/13 Pro 75%。完整重载，下载和默认大小均为 7997630，读回 105 分、1100 金币、200 宝石。Loaded 后先点缩放换算位置，再按 Live Ops 中心 180 ms，均未切页。仅 Home → 1001 后换算位置可用。仍有 GL_INVALID_ENUM 和 ReportGameStart 提示。
- [归档对照](Assets/Game/Bootstrap/CloudRace.cs) 在微信恢复后走本机 Go HTTPS，使用开发身份和开发工具已有域名证书豁免。Live Ops → Save Lab → Race 五次。第二步出现 409、Retry blocked，合并后连续两次显示 Verified v2、3 badges、Hot v0、Offline 2/0。数据库 (`ValidationEvidence/12b58bb1/WeChat-cloud.txt`, pruned) 只有归档一行 v2，未产生热桶写入。
- Cloud Move 两次提示 replay OK、stale blocked，数据库只有一条迁移记录。主棋盘 Cloud Sync CAS → Restore Board → 再上传，依次为 v1、Board matches v1、v2。重启服务后点 Restore Board，显示 Board matches v2，会话和版本数量不变。本轮只确认相同棋盘，异机恢复见 Editor。
- [Debug Lab](Assets/Game/Bootstrap/DebugLab.cs) → Modules 实测 13、Off 0、Ad gate Ready。BFF 校时成功后停服再点，显示 BFF unavailable、Game: ServerAnchored。实验时钟 Anchor → Claim 两次，Claims 1、Already claimed or older day。服务重启后校时再成功，实验计数仍为 1。实验奖励只在内存中，未验证服务端奖励防重。
- 抖音 (`ValidationEvidence/12b58bb1/Douyin-runtime.json`, pruned) iPhone 15 Pro 67%，Compile 后看到 `fd8b46f4d8f4cde4` 加载与 Platform ready。读回 30 分、580/100，首触 Line Duel 生效。按 1、2、5 格，AI 在 3、6、9 斜线取胜，控制台 vibrateShort:ok。New Round → Merge → Live Ops → Device，误点 5 后提示 Wrong order，再点 1 到 8 得到 Win。Debug Lab → Modules 为 13、Off 0、Ad gate Ready。未放宽域名校验，未验本版抖音联网成功。两端仍选模拟商业渠道，未验真机。

## 基线 f63cd76e

2026-12-26，`d83c86f`。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 接入平台安全区，[HUD](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 预留顶部空间。输入 (`ValidationEvidence/f63cd76e/Editor-inputs.json`, pruned) 914 项中仅门禁重建的分析器与提交不同。三端输入与解析依赖一致。

- 门禁 (`ValidationEvidence/f63cd76e/Gates-summary.txt`, pruned) 和 Unity (`ValidationEvidence/f63cd76e/Editor-summary.txt`, pruned) 通过。宿主 11+2，样本 44，补发跨进程 3。逐例结果 (`ValidationEvidence/f63cd76e/PlayMode-cases.txt`, pruned)。
- 微信 (`ValidationEvidence/f63cd76e/WeChat-runtime.json`, pruned) Stable 2.01.2510280，75%。重新加载后 iPhone 12/13 Pro 胶囊下沿约 y=147，首排 y=198–222。Loaded 后点 Live Ops 中心与缩放换算点均未打开。Home → 1001 后换算点可用。Nexus 5 胶囊下沿 y=122，首排从 y=164 开始，首触无响应，切回再点也未证实恢复。已还原 iPhone。布局通过，首触失败。
- 微信长屏恢复后，Live Ops → Save Lab → Race 连点五步，A 写 v1 红金，B 过期冲突且阻止重试，合并至 v2 红金蓝，回读 3 枚徽章、热桶 v0。Cloud Move 两次均提示重放成功、旧写入被拒，主棋盘 Cloud Sync CAS 返回 v1。隔离 Go HTTPS 数据库汇总 (`ValidationEvidence/f63cd76e/WeChat-cloud.txt`, pruned) 显示归档一行 v2、热桶两行 v1、迁移一次、订单零。开发工具原有域名和证书豁免，未验正式域名。
- 抖音 (`ValidationEvidence/f63cd76e/Douyin-runtime.json`, pruned) 重新编译加载 `ddaca5599500a1e4` 数据包。SE 2 72% 与 15 Pro 67% 胶囊下沿约 y=253、229，首排上沿约 y=281、265。两机首次点 Live Ops 成功，Device → Area 长屏读到 (0,102) 1179 × 2277。保持域名校验，本版未验网络成功。
- 微信长屏与抖音 SE 2 进入 Number Rush，依次点 1 到 8（从零编号 9、14、11、8、13、10、15、12），均显示 Win。微信 Area 为 (0,102) 1170 × 2289。坐标为窗口观察值，安全区为游戏读数。商业渠道仍为模拟，未验真机。

## 基线 9b78fb0b

2026-12-26，`c954151` 修复样本主界面最上排被宿主菜单遮挡的问题。[布局与复验方法](PlatformVerification.md#短屏与宿主菜单) · [HUD 源码](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) · [PlayMode 断言](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs)

微信 Stable 2.01.2510280，Nexus 5（360 × 640，DPR 3，75%）。旧包 f0dde0c4 切换机型后读回 105 分、1100 金币、200 宝石。画布顶边在工具窗口约 y=91，按钮行占 y=104–126，微信胶囊占 y=99–122，Live Ops 与 Flush 被遮挡。无遮挡的 Samples 首次点击也没有打开。两项分开验收。

- 输入清单 (`ValidationEvidence/9b78fb0b/Editor-inputs.json`, pruned) 914 项中 913 项与提交一致，分析器由门禁重建。相对 f0dde0c4 仅分析器、HUD 和 PlayMode 测试变化。
- 门禁 (`ValidationEvidence/9b78fb0b/Gates-summary.txt`, pruned) 首次在 Roslyn 内部出现 MissingMethodException，设 DOTNET_PROCESSOR_COUNT=2、DOTNET_TieredCompilation=0 后全量重跑，203 项 .NET、BaselineGate、CLI、Go -race 通过。广告和支付渠道仍为开发模拟。
- Unity 隔离报告 (`ValidationEvidence/9b78fb0b/Editor-summary.txt`, pruned) 主工程 11+2、样本 44 项 (`ValidationEvidence/9b78fb0b/PlayMode-cases.txt`, pruned) 和发奖三阶段通过。新增 Hud_ReservesMenuClearance_WhenSafeAreaChanges 在真实场景设置安全区宽 1080、高 1920、1800、2220，核对六个按钮的四角和长屏复位，恢复原尺寸后射线点击 Live Ops 成功。此测试未模拟宿主原生事件。

### 小屏与首触分别复验

| 运行条件 | 可见区域和触摸结果 |
| --- | --- |
| W Nexus 5，75%，Reload This Project | Loaded 后首排 y≈131–152，胶囊底边 y≈122，底栏 y≈539–560，在画布结束 y≈571 以内。Live Ops 首触未打开，画布外聚焦再点 Samples 也无效。Home → 1001 后「更多游戏」展开也未遮挡，按按钮中心仍未进入 |
| W Nexus 5，100%，普通编译 | 控制台 data download size=7997242。首排从 y≈144 开始，胶囊至 y≈132，底栏结束在 y≈716，画布至 y≈731。Live Ops 首触及 Home → 1001 后中心点击均未进入 |
| W 恢复 iPhone 12/13 (Pro)，75% | 上下栏位置恢复，读回 105 分、1100/200。首触 Live Ops 未进入。Home → 1001 后用缩放映射位置进入 Live Ops，点 Merge → Samples → Line Duel，按从零编号的 1、2、3，显示 You win |

短屏遮挡修复得到画面验证。微信首触仍未通过，短屏按钮命中仍待独立鼠标及真机复验。既往[原生画布对照](#微信切窗与原生触摸对照)曾在无 Unity 时复现丢触，本轮没有采集原生回调，不能由画面反推事件是否送达。游戏代码不补发点击、不引入设备坐标偏移。

抖音开发者工具加载数据分包 2b34c2f56aa8e232。iPhone 15 Pro 67% 读回 30 分、580/100，首次点 Live Ops 成功，但胶囊底边 y≈229，按钮上沿 y≈226。切 iPhone SE 2 72% 后胶囊至 y≈253，按钮从 y≈249 开始。Line Duel 按 1、2、3 获胜，出现 vibrateShort:ok，返回后可再进入 Live Ops。两种机型仍有约 3 至 4 像素重叠，需要进一步修复。未复验 T 网络成功路径。

三端输入和依赖一致。主目录不含分包，微信 (`ValidationEvidence/9b78fb0b/WeChat-summary.txt`, pruned) 1247774 字节，抖音 (`ValidationEvidence/9b78fb0b/Douyin-summary.txt`, pruned) 854516 字节。运行目录已核对测试 AppID 及项目配置以外的 W 65 个文件 (`ValidationEvidence/9b78fb0b/WeChat-runtime.json`, pruned)、T 12 个文件 (`ValidationEvidence/9b78fb0b/Douyin-runtime.json`, pruned)。

## 基线 f0dde0c4

2026-12-26，提交 `0c25347` 修复了[上一轮查单后未发奖](#测试商店退款与推送后余额差异)。从 Live Ops → Debug Lab → Order Lab 进入。该页面为开发测试商店，实验账号、账本与主游戏隔离。开发者工具使用测试 AppID、回环 HTTPS 和开发身份。没有发起真实支付。

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 把 PurchaseService 使用的同一订单处理器传给 [OrderLab](Assets/Game/Bootstrap/OrderLab.cs)。预下单成功后先确认账号仍有效，再按服务端订单号写入 StorePending。重试时核对账号、渠道、商品、协议族，保留原状态。Poll 与 Recover 共用 [RecoverPendingAsync](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs)。Poll 展示最后选中的推送订单状态，实际会检查全部待处理订单。见[接入与操作](README.md#order-lab-验单与补单)。

- 输入清单 (`ValidationEvidence/f0dde0c4/Editor-inputs.json`, pruned) 共 914 项，913 项与提交一致，另一个是门禁从源码重建的分析器。相对 e8264bad 仅变更分析器、组合根、订单样本、PlayMode 测试和隔离脚本。之前各专题的结果保留原版本。
- 门禁 (`ValidationEvidence/f0dde0c4/Gates-summary.txt`, pruned) 203 项 .NET、BaselineGate、CLI 和 Go -race 通过。广告与支付渠道仍为开发模拟。Unity 隔离报告 (`ValidationEvidence/f0dde0c4/Editor-summary.txt`, pruned) 主工程 EditMode 11/11、PlayMode 2/2、样本 43/43 (`ValidationEvidence/f0dde0c4/PlayMode-cases.txt`, pruned)，另有发奖跨进程三阶段各 1/1。
- E+G 的 LocalGoBff_OrderLab_ReceiptBinding_AndLostAck 先完成合成收据与丢确认恢复，再重复预订 WX、TT 和 Reserve Pack。待处理数为 3。[测试脚本](../../Tools/Scripts/run_unity_tests.sh) 向临时 G 对每单发送两次推送。Reload → Poll 后钱包从 2000/550 到 2000/1650，Pending 0，Ack 3。再 Reload → Poll → Recover → Check Wallet 仍一致。存储故障、退款重放、重新购买用例也通过。

### 双端订单回归

三端输入及解析依赖一致。以下为开发导出体积，单位为字节，主目录不含分包。运行副本均核对测试 AppID，排除项目配置后逐文件一致。

| 平台 | 主目录 | 数据包 | 运行副本 |
| --- | --- | --- | --- |
| 微信 (`ValidationEvidence/f0dde0c4/WeChat-summary.txt`, pruned) | 1247774 | 7997186 | 65 个文件 (`ValidationEvidence/f0dde0c4/WeChat-runtime.json`, pruned) |
| 抖音 (`ValidationEvidence/f0dde0c4/Douyin-summary.txt`, pruned) | 854516 | 7919794 | 12 个文件 (`ValidationEvidence/f0dde0c4/Douyin-runtime.json`, pruned) |

**W 首触失败。** 重新加载项目出现 Platform ready 和 Loaded，点击 Live Ops 中心和映射位置均无响应。Home → 1001 后才完成下表。工具提示未校验域名和证书。以下 WX、TT 均为 W 内模拟的支付渠道。G 使用隔离数据库，见推送返回码、退款和钱包快照 (`ValidationEvidence/f0dde0c4/WeChat-orders.txt`, pruned)。预期每笔只到账或撤销一次，金币保持 2000，未收到推送时不发货。

| 操作 | W 实测 | G 实测 |
| --- | --- | --- |
| Catalog → Bundle → DropAck → Reload → Recover 两次 → Check Wallet | 宝石 550，Pending 1 → 0，Ack 2 → 3，Match | 合成收据两单，550 |
| Reserve Pack 两次 → Poll | Waiting for push，Pending 1，550 | 跨渠道预订返回 409，仅一笔 no_ads_pack 待支付 |
| G 对该单先缺认证再推送两次，W Reload → Check Wallet → Poll → Reload → Poll → Recover → Check Wallet | 先显示 550 对 650 不一致，Poll Completed 后 650，Pending 0，Ack 3，Match | HTTP 403、200、200，650 |
| WX 和 TT 各点两次 → Poll，G 逐单重复上述推送，W Reload → Poll → Recover → Poll → Check Wallet | 先 Pending 2，后 Pending 0，Ack 3，1650，Match | 两单 gems_500，各 403、200、200，1650 |
| G 撤销 no_ads_pack，重发原通知并更换通知号再发，W Sync Refunds 两次 → Poll → Recover → Check Wallet | 首次 Rows 1 Handled 1，最终 1550，Match。返回主游戏仍为 105 分、1100/200 | newlyRevoked 依次 true、false、false，1550 |

**T 只通过失败保护。** 编译时看到 texImage3D 缓冲区大小警告，随后 Platform ready，读回 30 分、580/100。直接进入 Order Lab → Reserve Pack，HTTPS 回环请求 /v1/auth/session 被域名白名单拦截（21100，url not in domain list）。界面显示 network_unavailable，Poll 提示先选 WX 或 TT，余额、Pending、Ack 均为零。G 仍只有一个会话和五笔订单。已停止 G 并清除临时私钥。待允许的 HTTPS 域名和可信证书就绪，保持校验开启复测上表。平台沙箱、真机输入及正式支付仍待验。

## 基线 e8264bad

### 配置重复下发丢失回滚点

2026-12-26，修复 `68a7335`。从 Live Ops → Config Lab 进入，格号从左上起按行从 0 编号。[ConfigPanel](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) 的 V1、V2 在本机应用载荷。Fetch 通过 [MeteorPolicy](Assets/Game/Bootstrap/MeteorPolicy.cs) 访问本机 Go 开发路由，校验账号与参数。两条路径都调用 [FiveLayerRemoteConfigService](../../Packages/com.hcgf.framework/Modules/Config/FiveLayerRemoteConfigService.cs)。

修复前在 4b67f257 复现。T 点 V1 → V2 → V2 → Undo，提示 Remote version restored，但仍为 Drop 4、v2，第二次 Undo 已无历史。W 先在 G 关闭时拉取，显示 BFF unavailable，保留 Drop 3、v1。启动临时 HTTPS G 并设置 HCGF_DEV_METEOR_INTERVAL=5。Freeze → Fetch 显示 Drop 3、go-5、Frozen，Thaw 后再次 Fetch，Undo 仍是 Drop 5、go-5。旧实现每次接收载荷都覆盖唯一的回滚记录。

现在先校验和整理完整载荷，再比较版本、远程键值和紧急开关。完全相同的重放保留回滚记录，也会使旧的在途响应失效。仅版本变化或同版本修改参数、开关仍可回滚。见[配置契约](../../Docs/modules/resource-and-config.md)和修复前后测试 (`ValidationEvidence/e8264bad/Replay-regression.txt`, pruned)。

本轮代码为 `2724891`，新增 [PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) 的 LocalGoBff_ConfigLab_Failure_Retry_Freeze_And_Play 断言。914 项输入 (`ValidationEvidence/e8264bad/Editor-inputs.json`, pruned) 中 913 项与提交一致，另一个是门禁从源码重建的 HCGF.Codegen.dll。与 4b67f257 仅有该 DLL、配置服务和 PlayMode 测试不同。

- 离线门禁 (`ValidationEvidence/e8264bad/Gates-summary.txt`, pruned) 通过 203 项 .NET、BaselineGate、CLI 和 Go -race。模拟广告与支付警告仍在。
- Unity 2022.3.62f3 (`ValidationEvidence/e8264bad/Editor-summary.txt`, pruned) 主工程 EditMode 11/11、PlayMode 2/2，独立工程 43/43 (`ValidationEvidence/e8264bad/PlayMode-cases.txt`, pruned)，发奖三段跨进程测试通过。E+G 重复拉取后模拟 503 仍能撤销回 V1，再次撤销无历史。
- Editor (`ValidationEvidence/e8264bad/Editor.json`, pruned)、微信 (`ValidationEvidence/e8264bad/WeChat.json`, pruned)、抖音 (`ValidationEvidence/e8264bad/Douyin.json`, pruned) 的输入与依赖锁通过 compare。两端为 HTTPS 回环端口 49690 开发包，沿用各自测试项目配置，核对测试 AppID。微信导出 (`ValidationEvidence/e8264bad/WeChat-summary.txt`, pruned) 18/18，主包 1,247,930 字节。抖音导出 (`ValidationEvidence/e8264bad/Douyin-summary.txt`, pruned) 主包 854,672 字节。项目配置外 W 运行文件 (`ValidationEvidence/e8264bad/WeChat-runtime.json`, pruned) 65 个、T 运行文件 (`ValidationEvidence/e8264bad/Douyin-runtime.json`, pruned) 12 个与导出一致。

**W 首触仍受阻。** Reload 后已 Loaded，点击 Live Ops 中心和映射位置均无响应，以下 W 操作在 Home → 1001 后完成。控制台另有启动上报提示和 GL_INVALID_ENUM，未确认与输入问题相关。微信工具提示未校验合法域名和证书，G 使用本机临时证书和开发身份，不能证明生产鉴权或证书链有效。

| 平台和步骤 | 预期 | 实测 |
| --- | --- | --- |
| W+G 新库，V1 → Freeze → Fetch | 新版已到达，冻结期间保留旧值 | Drop 3、go-5、Frozen |
| Thaw → Fetch → BFF 503 | 重放不改值，异常保留配置 | Drop 5、go-5、Live，控制台 503，HUD 提示 Kept previous values |
| Undo → Undo | 只有一个有效回滚点 | 首次 Drop 3、v1、Remote version restored，第二次 No previous version |
| V2 两次 → Undo → Fetch → Play → 格 12 | 使用服务器间隔 5 | Meteor Defense 首发后 Drop in 4 |
| Merge → Cloud Sync CAS | 首次同步得到 v1 | Cloud synced v1，SQLite 单会话，HotProgress v1 解码为 OM、分数 105、Home 3、首行 1/1/3/2，与界面一致 |
| T 编译 → Live Ops → Config Lab → V1 → V2 → V2 → Undo 两次 | 第一次回到 V1，第二次无历史 | 首次直接进入，Drop 3、v1、Remote version restored，再点 No previous version |
| T Freeze → V2 两次 → Fetch | 请求失败仍保留冻结值 | Drop 3、v2、Frozen，BFF unavailable，控制台会话请求 url not in domain list，21100 |
| T Thaw → Undo → Play → 格 12 | 回到 V1 间隔 3 | 首发后 Drop in 2，控制台 vibrateShort:ok，真机触感待验 |

重载 W 和 T 时均显示 Loaded、Home 3、Consent False，W 金币 1100，T 金币 580。只证明读取既有档。T 保持 urlCheck 开启，G 仍只有 W 的一个会话。取得平台允许的 HTTPS 测试地址后须重跑 T 的 Fetch、503、回滚和云同步，核对独立会话和云档版本。本次 G 已关闭，临时私钥已移除。

### 本地资源回收与跨场景结算

2026-12-26，操作前后重新比对 W (`ValidationEvidence/e8264bad/WeChat-runtime.json`, pruned) 与 T (`ValidationEvidence/e8264bad/Douyin-runtime.json`, pruned) 的运行文件和项目设置，均与本基线一致。W 在进入 Trail 前再次需要 Home → 1001 恢复输入。入口为 Live Ops → Trail，接入见 [TrailStage](Assets/Game/Bootstrap/TrailStage.cs)、[TrailMarkers](Assets/Game/Bootstrap/TrailMarkers.cs)、[LeaveTrail](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 和 [SlideView](Assets/Game/Features/OrbitMerge/SlideView.cs)。

| 操作 | 预期 | W、T 实测 |
| --- | --- | --- |
| Abort → 等待结束 | 取消后可重试，无残留租约 | Cancelled，Scenes 0、Pool 0/0、Refs 0 |
| Load → 依次点 1、2、3、7、11 | 没走完不能进出口 | Save EXIT for last，Scenes 1、Tiles 5/14、Pool 4/0、Refs 1 |
| Restart → 1 → Low Mem | 仅回收空闲对象 | Low memory simulated，首格标记保留，Tiles 2/14、Pool 1/0、Refs 1 |
| 继续走 2、3、7、6、10、9、8、12、13、14、15、11 | 重新扩容，完成一局 | Tiles 14/14、Pool 13/0、Refs 1，提示 Quest +1、XP +50、Event +1 |
| 再点一次 11 → 直接点 Live Ops → Trail | 不重复结算，离开时自动释放 | 两端重进均显示 Scenes 0、Pool 0/0、Refs 0，结算见下表 |
| Load → 1 → Unload → Slide | 重新加载再显式卸载，可切单场景 | T 单独观察到 Unloaded 和三项归零。W 连续点击进入 Slide，未单独读取 Unloaded |
| 九宫格从 1 编号，按 4589、63214589、78963214589，中间两次 Next，最后 Merge | 三关解完，返回合成 | 两端 All three solved，返回均有 Loaded，T 日志依次出现 OrbitTrail Additive、OrbitTrail Single、OrbitMergeFlagship Single |

回到 Merge 后打开 Live Ops，对比进 Trail 前的数据。两端 Home 3、NoAds True、Consent False，分数、棋盘和钱包不变，任务、经验与活动进度仅计一次。

| 平台 | Quest / XP / Event 前后 | 棋盘首行 | 分数 / 金币 / 模拟钻石 |
| --- | --- | --- | --- |
| W | 48 / 3250 / 65 → 49 / 3300 / 66 | 1、1、3、2 | 105 / 1100 / 200 |
| T | 48 / 2600 / 52 → 49 / 2650 / 53 | 1、2、1、2 | 30 / 580 / 100 |

本次 W/T 仅验证场景重建与本地资源，Low Mem 为应用内模拟。并发加载同一预制体、取消首个请求后第二个仍可用的断言来自 E 用例 (`ValidationEvidence/e8264bad/PlayMode-cases.txt`, pruned) Assets_ConcurrentPrefabLoad_CancelFirst_KeepSecond_AndEvict。真机内存压力、进程重启及 YooAsset 另验。

### Pop 播放和重复持有

2026-12-26，在上述场景往返后进入 Live Ops → Sound Lab，见 [SoundPanel](Assets/Game/Features/OrbitMerge/SoundPanel.cs) 和 [SoundBindings](Assets/Game/Bootstrap/SoundBindings.cs)。计数按 Cache / Refs 排列。录音采集电脑系统输出，未调整系统音量。

| 操作 | 预期 | W、T 本次结果 |
| --- | --- | --- |
| Drop → Cancel | 加载前取消不创建引用 | Cancelled before load，0/0 |
| Pop → Status → Pop → Status | 冷加载与缓存命中分别出声 | W 游戏音效 50%，1.32 秒内两声。T 100%，2.08 秒内两声。均为 1/1、No manual lease |
| Hold 两次 → Status → Low Mem → Status | 同一资源只增加一个手动租约，模拟回收保留它 | 1/2 → 1/1，Holding a manual Pop lease |
| Free 两次 → Trim → Fail → Retry → Drop | 重复释放不报错，失败可恢复 | Injected load failure 0/0 → Probe ready 1/0 → Stopped and released 0/0 |

T 控制台在两次播放期间仍出现两条 `Trying to get length of sound which is not loaded.`，声音可辨，提示仍待解决。本次没有复验循环播放、静音或真机音频焦点。

### 账号切回、存档恢复和游客迁移

2026-12-26，沿用 e8264bad 两个运行包，前后核对运行文件及项目设置一致。W 沿用已恢复的输入。进入 Live Ops → [Save Lab](Assets/Game/Bootstrap/SaveLab.cs)。Host Slots 读写开发者工具的独立探针桶。Damage、Unsure 只向实验内存存储注入故障。[Sessions](Assets/Game/Bootstrap/SessionLab.cs) 使用独立生命周期和本地模拟账号。对应 E 用例 (`ValidationEvidence/e8264bad/PlayMode-cases.txt`, pruned) 为 SaveLab_Migration_Crc_Rollback_Retry_Reset_AndOwnerIsolation 和 SessionLab_DelayedResults_Scopes_AndOwnerFences。

| 操作 | 预期 | W、T 观察 |
| --- | --- | --- |
| Host Slots | 宿主序号递增，重建模型读回一致 | W 10 → 11，T 9 → 10，均 verified。T 未提供剩余容量 |
| Seed → Upgrade → +10 → Reload → Damage | 新槽损坏时读取旧槽，保留升级结果 | CRC failed. Older slot restored，A v2、Seq 1、Score 10、Stars 1 |
| Unsure → +10 → Retry → Retry | 锁定时拒绝后续写入，重试不重复加分 | LOCK、Write uncertain，第二次 Retry 显示 Nothing pending，Seq 2、Score 20、Stars 1 |
| Sessions → Watch → Hold → Wait → B → Finish → Deliver | 拒绝 A 的旧批次与回调 | owner_changed、Stale callback blocked，B Epoch 2，Saved 0、Points 0 |
| B 执行 Hold → Finish → Wait → Deliver | 当前批次与回调各入账一次 | Callback saved 1，Saved 2、Points 11 |
| B 再 Wait → A → B → Deliver | 账号名相同，先前会话的回调也应失效 | B Epoch 4，Stale callback blocked，仍为 2、11 |
| Watch → Reenter → Check → Exit | 阻止取消回调内嵌套登录，按层释放 | Nested sign-in blocked，A Epoch 5、0 分。先停止 Player Game Run，Exit 后另停 Scene UI Tx App。返回 Merge 保留原分数和余额 |

**W 与 G 的真实 HTTPS 请求，使用开发身份。** 从本基线首轮 v1 数据库备份启动隔离 G。以下前两步在 W 点 Host Slots 后、注入本地故障前执行。见[客户端迁移](Assets/Game/Bootstrap/SaveLab.cs)、[会话客户端](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs)、[服务端过期检查](../../Server/hcgf-bff/internal/store/sqlite_store.go)及脱敏 SQLite 查询结果 (`ValidationEvidence/e8264bad/WeChat-cloud.txt`, pruned)。

1. Restore Board 显示 Board matches v1。仅验证同档比对，空设备覆盖恢复尚未在该基线复测。
2. 两次点 Cloud Move，每次等待结束。两次均显示 BFF guest v0, member v1, replay OK, stale blocked，旧游客写入返回 409。相同迁移编号共执行四次，数据库只有一条迁移和一条对应的游客失效记录。游客无云档，会员仅一份 v1，内容与样本固定载荷一致。
3. 退出 Sessions，回到 Merge 点 Cloud Sync CAS，显示 v2。确认主档内容与 v1 一致，再仅将副本中该主账号的两条会话创建时间提前 25 小时。单击同步，控制台出现 401，界面随后显示 Cloud synced v3。最终主账号两条会话中一条在有效期内，v3 内容仍与 v1 一致，数据库完整性检查通过。

G 已停止，临时私钥已移除。T 保持域名校验开启，未在此批重复发起已知会被拒绝的请求。此批未验 T 在线迁移，后续已补[开发身份迁移](#抖音同版恢复复验)。生产平台登录和身份绑定仍待验。

### 测试商店退款与推送后余额差异

2026-12-26，W 保持已恢复的输入。Live Ops → Debug Lab → [Order Lab](Assets/Game/Bootstrap/OrderLab.cs)，使用全新本地 HTTPS G、空 SQLite、开发身份、合成 Apple 收据和模拟商店确认。仅由隔离服务测试端发出模拟通知，未调用任何真实商店。见[路由](../../Server/hcgf-bff/internal/httpapi/router.go)、[按订单去重](../../Server/hcgf-bff/internal/store/sqlite_store.go)及脱敏响应和数据库快照 (`ValidationEvidence/e8264bad/WeChat-orders.txt`, pruned)。快照 refunds 计不同通知编号，客户端 Rows 按订单去重。

| 操作与预期 | W+G 实测 |
| --- | --- |
| Catalog → Bundle → Reload → Replay → Alias，同收据不能发两次 | 一单 PAID，2000/50、Ack 1，异单 409，Check Wallet 匹配。Sync Refunds 为 0/0 |
| 同一礼包退款，依次缺认证、首次、同号、异号，预期只扣一次 | 403、200、200、200，仅首次有效请求 newlyRevoked 为真。钱包先 0/0 Mismatch，Sync Refunds 两次均 Rows 1、Handled 1、Bundle False，最终 0/0 Match。Reload 的 Last Cancelled 对应最后一笔 Alias，原礼包在 G 为 REFUNDED |
| 重新买 Bundle → 同步旧退款 → DropAck → Reload → Recover 两次 | 新权益保留，Ack 2。丢确认后 Fulfilled、Pending 1、Ack 3，恢复后 Pending 0、Ack 4，2000/550 Match |
| 再次 DropAck → Reload，此时测试端退最新钻石订单，再 Sync Refunds → Reload → Recover 两次 → Sync Refunds | 1050 钻回到 550，Last Refunded、Bundle True、Pending 0、Ack 5，Rows 2、Handled 2，2000/550 Match，未重复发奖 |
| Mixed → Reload → Mixed → Mixed，重试不重复入账 | Remote / Stars 从 7/0 到 7/4，再次仍 7/4，数据库一条远端奖励 |
| Reserve Pack 两次 → Poll，预期跨渠道排斥 | 微信同单，抖音 order_pending，只有一个 PENDING，等待推送无奖励 |

**推送履约未通过。** 本地测试端向该预订单发送无认证、有效、重复推送，响应 403、200、200。服务端只加 100 钻。Poll 显示 Completed，再 Poll → Recover → Check Wallet 仍为服务端 2000/650、本地 2000/550。此版本只调用网关查询，未登记本地待处理订单。测试端退款后 Poll Rejected，Sync Refunds 显示 Rows 3、Handled 3，钱包回到 2000/550 Match。该结果只证明未误扣其他奖励。G 已退出，临时密钥已清理。T 同基线网络仍受限。

## 基线 4b67f257

2026-12-26，代码提交 `3f90cb7`。本轮拆分 Memory 和 Lights Out。对照 914 项输入 (`ValidationEvidence/4b67f257/Editor-inputs.json`, pruned)，913 项与该提交的 Git 对象逐字节一致，另一个是门禁重建的 HCGF.Codegen.dll。相对 3edecd5e，除分析器外仅 11 个样本文件有变更。下方旧矩阵仍按各列基线解读，不能将旧包的结果计入本轮。

- 离线门禁 (`ValidationEvidence/4b67f257/Gates-summary.txt`, pruned) 通过 202 项 .NET、BaselineGate、CLI 与 Go -race。广告、支付仍有两个模拟渠道警告。
- Unity 2022.3.62f3 (`ValidationEvidence/4b67f257/Editor-summary.txt`, pruned) 主工程 EditMode 11/11、PlayMode 2/2，独立工程 43/43，跨进程发奖三段均通过。XML 用例摘要 (`ValidationEvidence/4b67f257/PlayMode-cases.txt`, pruned) 中 StandaloneFlagshipScene_EndToEnd_RealButtons_RoslynBootstrap_And_DiskPersistence 增加胜利后直接退出不跳关、重新发牌、关卡保留、步数清零和钱包不变断言。独立工程真实连接临时 G 的会话、配置、订单和云档冲突用例通过。
- Editor (`ValidationEvidence/4b67f257/Editor.json`, pruned)、微信 (`ValidationEvidence/4b67f257/WeChat.json`, pruned)、抖音 (`ValidationEvidence/4b67f257/Douyin.json`, pruned) 在隔离源码目录执行 compare 通过。两端均为开发包、模拟商业渠道、HTTPS 回环 49690。保留开发者工具原有的项目配置，分别核对测试 AppID 与 W 运行文件 (`ValidationEvidence/4b67f257/WeChat-runtime.json`, pruned)、T 运行文件 (`ValidationEvidence/4b67f257/Douyin-runtime.json`, pruned)。微信导出检查 (`ValidationEvidence/4b67f257/WeChat-summary.txt`, pruned) 18/18，主包 1,247,930 字节。抖音导出检查 (`ValidationEvidence/4b67f257/Douyin-summary.txt`, pruned) 主包 854,672 字节。除项目配置外，W 65 个文件、T 12 个文件与各自原包一致。

### 双端切换与发牌

从合成棋盘上方按钮进入。格号从 0 起，按行递增。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注入触感契约，玩法通过 [IStageGame](Assets/Game/Features/Stages/Contracts/IStageGame.cs) 接收开局和点击，[StagePresenter](Assets/Game/Features/Stages/StagePresenter.cs) 渲染。纯核规则见 [PuzzleRounds](Assets/Game/Core/PuzzleRounds.cs)。

**微信首触未通过。** 重新加载项目后出现 Platform ready 与 Loaded。窗口取得焦点时画面位置变化，随后按前台按钮中心和缩放映射分别点 Lights Out 都未进入。Home → 1001 恢复后才完成下表 W 项。控制台另见 GL_INVALID_ENUM、worker reportRealtimeAction 不支持，未确认与首触相关。

| 入口与接入 | 步骤和预期 | 运行观察 |
|---|---|---|
| [Lights Out](Assets/Game/Features/Stages/LightsUseCase.cs) | 0,10 全灭后直接退出再进，重复 0,10 后选 Next Level。点 3，切 Memory 通关再回来。应停在第二关 0 步。13,12,1 过关，Next 后 0,13,15,8 | W、T 第一关 Moves 2，重进第二关 Moves 0，第三关 Moves 4、全灭、Next Level |
| [Memory](Assets/Game/Features/Stages/MemoryUseCase.cs) | 0,1 错配后点 8,13,10,14,1,7,0,9,5,11,6,12,2,15,3,4，追加 0 应锁盘。切回 Lights 后再进 Memory，点 7,9,0,5,11,12,1,8,10,14,3,4,6,13,2,15 应换牌并通关 | W、T 两局均 8/8，牌序 DCGHHEFCADBEFABG 和 BDHFFBGADAECCGEH。返回合成 W 仍为 105 分、980 金币、200 付费币，T 仍为 30 分、480 金币、100 付费币 |
| Samples → Puzzles → [Pulse](Assets/Game/Features/Stages/PulseUseCase.cs) | 0,1 耗尽后重试。各关 2,7 和 0,0,2 和 0,0,1,12，通关后 Next | W、T 末关 Shots 0、Left 0、Chain 2，Cleared |
| 同页 [Prism](Assets/Game/Features/Stages/PrismUseCase.cs) | 0,0 耗尽后重试。各关 2,11,0 和 1,9,10,0 和 3,4,9,11,13,0，应收齐且末关反射 8 次 | W、T 末关 4/4、Hits 8、Beam complete，W 关闭触感时 Buzz 0/9，T 开启时 1/9，vibrateShort:ok。未验证真机触感 |

### 微信 HTTPS 会话恢复

用此次构建对应源码启动独立 G，临时 SQLite 初始 0 会话、无云档。W 原有调试配置不校验域名和证书。完成两个玩法后点 Cloud Sync CAS，界面显示 Cloud synced v1。数据库出现 1 个会话和 HotProgress v1。将这条临时会话创建时间调早 25 小时，单击同步，控制台可见 save 返回 401，界面随后显示 Cloud synced v2。数据库只有 1 条新鲜会话，HotProgress v2，前后载荷一致。SQLite 抽取结果 (`ValidationEvidence/4b67f257/WeChat-cloud.json`, pruned) 的 76 字节解码为 OM 版本 1、105 分、3 次合成、棋盘 1/1/3/2 后跟 12 个零。未改变系统信任。此项只验证开发鉴权与真实回环请求。

### 抖音 HTTPS 域名拦截

T 重新编译，首触 Lights Out 有效。两副牌结束后回合成，点 Cloud Sync CAS。会话请求 https://127.0.0.1:49690/v1/auth/session 被开发者工具拒绝，错误 21100、url not in domain list。界面显示 network_unavailable，仍能进大厅通关 Pulse 和 Prism。T 保留 urlCheck=true。G 仍为 1 个会话、v2，无新增写入。已关闭临时 G 并删除私钥。允许的 HTTPS 域名及受信证书就绪后，复验登录、读写、重启读回和过期续期。本轮仅失败保护通过，历史临时关闭校验的结果不计入本轮。

### 远征战中重载和整轮结算

入口为 Samples → Play Forge Expedition。两端均使用已有本地测试存档，开始时体力 3/3、当日宝箱已领、Consent False。W 每次重新加载后沿用 Home → 1001 的处理。两次重载分别用微信 Reload This Project 和抖音 Compile，不清缓存，不改系统时钟。运行前后用 orbit-runtime.cjs 对照本批开发包。

| 操作与预期 | W 实测 | T 实测 |
|---|---|---|
| 连点 Armor 两次再点 Daily chest。护甲最多三级，已领宝箱不发币 | 护甲 3/3，980 币不变 | 护甲 2 → 3，起始 HP 12 → 14，480 → 460 币，只扣一次 |
| 首关 Fight → Fire → Shield → Shield。能量不足的 Fire 不占动作。保留战斗直接重载再从大厅进入 | Battle resumed，体力 2/3、Boss 18、HP 14、Shield 10、Energy 1/5，距 4 点反击还有一步 | 同 W，护甲 3/3 和 460 币也保留 |
| Charge 后护盾抵消反击。再 Fire → Charge → Charge → Fire，胜后追加 Fire、Armor 和宝箱，只应加 20 | 护盾归零、HP 14、能量 3，下次攻击 7 点。结算 1000 币，10 胜 | 相同战斗状态。结算 480 币，7 胜 |
| 第二关连续 Charge 九次，应战败且不跳关。重试按[三关打法](README.md#forge-expedition-综合示例)完成，点宝箱，再挑战第三关 | Defeat 后 1000 币、10 胜、体力 1/3。重试胜后 1040 币、11 胜。进入第三关后体力 0/3 | Defeat 后 480 币、7 胜、体力 1/3。重试胜后 520 币、8 胜。先见 Resting，稍后再点 Fight 成功，体力 0/3 |
| 第三关胜后立即再战应提示休息。点 Video 后回合成，检查奖励和钱包 | Resting、consent_required。1100 币，105 分、200 模拟付费币不变 | Resting、consent_required。580 币，30 分、100 模拟付费币不变 |
| 再次重载并复点满级 Armor 和已领宝箱，应保留结算且不再扣发 | 第 5 轮首关、12 胜、1100 币，体力回到 1/3 | 第 4 轮首关、9 胜、580 币，先见体力 0/3，再次从大厅进入为 1/3 |

两端各三胜一败，各发 120 免费币。T 另花 20 升级，净增 100。体力按[用例 Read](Assets/Game/Features/Expedition/ExpeditionUseCase.cs)的时间锚点恢复，每次进入或操作刷新。双端操作并非同时，未测真机计时边界。战斗进度由 [ExpeditionProgress](Assets/Game/Features/Expedition/ExpeditionProgress.cs) 保存，结算与钱包同属 HotProgress，主界面刷新由[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)注入 [Presenter](Assets/Game/Features/Expedition/ExpeditionPresenter.cs)。本批 [E 用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs) Expedition_Reload_Rollback_AndOfflineStamina 用 ManualClock 验证 59999/60000 ms 和写满回滚，Expedition_Suspend_Settle_Upgrade_AndDailyChest 覆盖首次领取。双端这次仅测已领保护、激励拒绝和本机读档，未测首次领取、真实广告或跨设备迁移。

## 基线 3edecd5e

2026-12-26，微信零字节帧修复 0360bf8。输入清单 (`ValidationEvidence/3edecd5e/Editor-inputs.json`, pruned) 910 项中 909 项与该提交相同，分析器由源码重建。相对 fa0df684 只变更微信桥、桥接回归测试和重建的分析器。[覆盖矩阵](#模块与提供者源码索引)的 3edecd5e 列保留本批结果。

- 全量门禁 (`ValidationEvidence/3edecd5e/Gates-summary.txt`, pruned) 通过 202 项 .NET、CLI、BaselineGate 和 Go -race。两个商业化模拟警告仍在。
- Unity 2022.3.62f3 (`ValidationEvidence/3edecd5e/Editor-summary.txt`, pruned) 隔离主工程 11/11、2/2，独立样本 43/43。XML 用例名与结果 (`ValidationEvidence/3edecd5e/PlayMode-cases.txt`, pruned) 包含事件、远征、账号切换、云端冲突、回执绑定及场景释放。G 跨进程三轮各 1/1，单笔发放 7 宝石，操作数保持 1。使用开发凭据和本地 SQLite。
- 微信导出 (`ValidationEvidence/3edecd5e/WeChat-summary.txt`, pruned) 18/18。新增用例在旧脚本上 17/18，首次空帧读回失败。修复只在[微信存储桥](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/HcgfWeChatStorage.jspre)区分空帧与缺键，保留原有逐字节读回要求，静默丢写仍失败。见[存储约定](../../Docs/modules/save-and-data.md#小游戏同步存储)。

已在隔离源码根执行 orbit-baseline.cjs compare。Editor (`ValidationEvidence/3edecd5e/Editor.json`, pruned)、W (`ValidationEvidence/3edecd5e/WeChat.json`, pruned)、T (`ValidationEvidence/3edecd5e/Douyin.json`, pruned) 的源码指纹和 UPM 锁一致，两端均用开发 HTTPS 回环配置、模拟商业化，分别核对测试 AppID。沿用同版本的隔离 Unity 编辑器，只挂载 WebGL 模块。主目录扣除分包后 W 1247930 字节、T 854672 字节。均已核对分包与各自播放器输出。未测真机包体和进程峰值。本轮 G 已覆盖 Editor 和微信，T 域名限制未解除。

### 运行副本复核

2026-12-26，广告和双账本回归结束后，使用[只读检查](../../Tools/Verification/orbit-runtime.cjs)重新核对两端原始导出和实际 IDE 目录。见[操作方法](PlatformVerification.md#核对开发者工具运行副本)。两个测试 AppID 均匹配。此次复核只证明检查时磁盘上的内容，不追溯此前每次加载的内存状态。

| 环境 | 除项目配置外的导出文件 | 配置与验收限制 |
| --- | --- | --- |
| W (`ValidationEvidence/3edecd5e/WeChat-runtime.json`, pruned) | 65/65 一致 | 原始、打开后、私有配置的 urlCheck 均为 false。packOptions 保留三条 ignore，新增空 include。工具还补入编译设置等字段。仍需正式域名和证书校验 |
| T (`ValidationEvidence/3edecd5e/Douyin-runtime.json`, pruned) | 12/12 一致 | 导出未指定 urlCheck，IDE 显式为 true，无私有覆盖。未放宽域名校验，未证明当前版本 HTTPS 成功路径 |

独立复跑使用 0d058be 的 git archive。verify_all.sh 通过 202 项 .NET、BaselineGate、CLI 和 Go -race。run_unity_tests.sh all 退出码 0，主工程 11/11、2/2，样本 XML 中 43 个用例名称与结果逐个匹配上方 PlayMode 清单。GrantStart、GrantResume、GrantDone 各 1/1，操作数、宝石、会话为 1/7/1 → 1/7/2 → 1/7/2。复跑没有重新导出小游戏。单独提交的只读工具 1c079ea 与基线脚本合计 9/9 Node 测试通过，覆盖额外脚本、分包替换、私有配置覆盖和软链接。

### 音频首次加载与循环播放

2026-12-26，基线 3edecd5e。Samples → Systems → Audio，参见[操作步骤](README.md#sound-lab-资源租约与音频)、[资源加载](Assets/Game/Bootstrap/SoundBindings.cs)、[租约和取消](Assets/Game/Features/OrbitMerge/SoundPanel.cs)。W 沿用已恢复的输入，T 在还原播放器并自动重载后由主界面首次点击进入。两端均采集系统输出，未改系统音量。原包复测后再次运行 orbit-runtime.cjs，结果与两份运行清单一致。

| 原包步骤 | 预期 | W、T 实际结果 |
| --- | --- | --- |
| Drop → Cancel → Pop → Status → Pop → Status | 取消不占资源，首次和缓存命中各出声一次 | Cancelled before load，Cache 0、Refs 0。W 游戏音量 50%，4.54 秒录音有两次短音效。T 音量 100%，2.44 秒也有两次，控制台仍报两条长度提示。均为 1/1、No manual lease |
| Hold → Low Mem → Status，再 Free → Low Mem → Fail | 低内存时保留手动引用，注入失败不留缓存 | 两端先显示 Holding a manual Pop lease，1/1，随后 Injected load failure，0/0。仅模拟低内存 |
| Retry → Trim → Retry | 重试可加载，未持有时可移除并重建 | Trim 后 Unused assets evicted，0/0。再 Retry 后 Probe ready，1/0 |
| Loop → Status → Drop，再从空缓存单独播放超过 8 秒并 Drop | 能听到音轨，释放后归零，跨过素材末尾可重复播放 | 短测停止后均为 0/0。长测 W 10.92 秒、T 10.02 秒，均听到开头再次播放。源 WAV 24 kHz 单声道、192000 帧。未量化循环接缝或真机延迟 |

**抖音诊断副本**。先在原包 Drop → Hold，单独加载 Pop 就新增两条 `Trying to get length of sound which is not loaded.`。重复 Hold 没有新增。Free → Trim → Loop 没有新增。随后只在临时 IDE 副本的播放器导入表记录 UnitySoundAdapter 音频调用返回值。相同操作的连续相同记录会折叠，不能用于统计调用次数。未改 SDK、WASM、数据包或原始导出。下面摘录控制台顺序。

```text
Hold
[OrbitAudio] Load clip -> 1
Trying to get length of sound which is not loaded.
Trying to get length of sound which is not loaded.
[OrbitAudio] GetLength 1 -> 0
[OrbitAudio] GetLoadState 1 -> 1
[OrbitAudio] GetLoadState 1 -> 0
Warm
[OrbitAudio] Load clip -> 2
[OrbitAudio] GetLength 2 -> 0
[OrbitAudio] GetLoadState 2 -> 0
Pop
[OrbitAudio] GetLength 1 -> 22463.4375
[OrbitAudio] Play 1 -> undefined
Loop
[OrbitAudio] GetLength 2 -> 0
[OrbitAudio] Play 2 -> undefined
Drop
[OrbitAudio] ReleaseInstance 1 -> undefined
[OrbitAudio] ReleaseInstance 2 -> undefined
```

释放后直接点 Pop，实例 4 再次出现两条提示、长度 0、状态 1 → 0、长度 22463.4375、Play。可定位到冷加载短音效时的首次长度查询，发生在第一次播放之前。Loop 长度返回 0 仍能播放。保持按加载状态等待的现有策略，不以长度大于零作为播放条件。尚未确认插件内部原因，需在真机和后续 SDK 版本复查，不能把告警记为已消除。

### 微信宿主队列修复回归

对照[修复前证据](#音频资源与本地事件)。开发者工具 2.01.2510280，库 3.18.1。检查测试 AppID、运行文件和构建副本后 Reload This Project。Platform ready、Loaded 后直接点击 Samples 中心仍无响应，偏移位置也无响应。以下操作在 Home → 1001 恢复并校准后完成。GL_INVALID_ENUM、worker 提示和 ReportGameStart 提示仍出现。

1. Samples → Online → Analytics → Host / RAM，Allow → Burst → Pause → Inspect。Queue 8，Masked，Errors 0。经 Systems → Trail → Slide → Merge 重建场景。重新进入 Host，Track → Inspect 确认授权关、A/B 均为 0，原数据仍为 Masked。
2. Allow → Send → Send → Inspect，A/B 各 8，Batches 1，Stored 0 B、Write errors 0。再 Deny → Inspect，错误仍为 0。旧版相同步骤为 2 → 3。
3. Reset → Allow → Queue → Pause → Inspect，读回 60 B、Masked、Errors 0。Reload → Deny → Allow → Reload → Send → Inspect，A/B、批次、字节、写入错误全部为 0。说明在读取前撤权也能清空，重新授权不会重放。最后 Deny 返回主界面，Consent False。只使用 [EventLab](Assets/Game/Bootstrap/EventLab.cs) 合成事件和本地观察器。仍待真机强退和 SDK 实测。

### 抖音宿主队列对照

在抖音开发者工具重新 Compile。日志中的代码包 a6602d35bdf1240b、数据包 aaa21a2dbdaf1460 与导出目录一致，分别 64349223 和 7917382 字节。首次点击 Samples 生效。重复上述三步，480 B 脱敏队列在 Slide 往返后仍在，授权关闭时 A/B 均为 0。授权后连续发送两次，A/B 各 8，1 批，Stored 0 B、Write errors 0，撤权后仍为 0。再写 60 B，重建管线后先撤权，再授权重建发送，A/B、批次、字节和写入错误均为 0。退出后主游戏 Consent False。两端均未更改开发工具的域名和证书校验选项。

### 微信与本地 Go BFF 的棋盘冲突及恢复

2026-12-26，沿用上述 W 运行包，开发者工具已有本地调试设置，未校验合法域名和 HTTPS 证书。G 使用同一隔离源码、全新 SQLite、开发鉴权和回环 HTTPS。独立客户端为本机 Node，显式信任本次临时证书。未验证平台账号、正式域名或真机。入口为 Samples → Online → Cloud。参见[棋盘编解码与恢复](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs)、[版本冲突保护](../../Packages/com.hcgf.online/Runtime/CloudSave/CloudSaveSyncService.cs)及[服务端路由](../../Server/hcgf-bff/internal/httpapi/router.go)。

| 操作 | 预期 | W 界面与 G 记录 |
| --- | --- | --- |
| 空库 Restore Board，返回 Merge 点 Cloud Sync CAS | 无存档时不覆盖本地，首次上传生成 v1 | No cloud board → Cloud synced v1。HotProgress v1，Base64 长 104，解码 76 字节，105 分、3 次合并 |
| 仅将临时库主账号的唯一会话调早 25 小时。另一开发会话 GET /v1/save 保存原档，再按 v1 PUT 初始棋盘。W 连点同步两次 | 续期后仍应拒绝过期版本 | 第二客户端读写均 200。W 显示 409 和 cloud_version_conflict，库中主账号有两条会话，仍为 v2、0 分。未单独捕获首次请求的 401 |
| Restore Board → 返回 Merge → 同步 | 不覆盖已有进度，也不因读过远端而放开上传 | Local board differs. Kept both. → restore_required。本地 105 分，远端仍为 v2 |
| 第二客户端按 v2 PUT 最初保存的原档，W 再次恢复和同步 | 相同棋盘解除冲突，版本只增加一次 | PUT 200，Board matches v3 → Cloud synced v4。SQLite v4，长 104。此次由独立客户端协调两份进度，未验证游戏内手动选档 |
| [Cloud Move](Assets/Game/Bootstrap/SaveLab.cs) | 重放只迁移一次，旧游客不能写回 | BFF guest v0, member v1, replay OK, stale blocked。guest_migrations 和 migrated_guests 各一行，会员 v1 长 8，游客无档，主棋盘仍为 v4 |
| [Sessions](Assets/Game/Bootstrap/SessionLab.cs) 中 A 点 Hold、Wait，切 B 后 Finish、Deliver，B 再做 Hold、Finish、Wait、Deliver | 旧回调失效，新操作入账 | 本地模拟账号。B Epoch 2，Stale callback blocked，Saved 0 Points 0 → Saved 2 Points 11 |
| 模拟空设备，Reload This Project → Restore Board → Back to Merge → 再次重载 | 仅恢复棋盘并持久化，不继承本地资产或授权 | 初始 0 分，Restored board v4. Score 105.。重载后首行 T1、T1、T3、T2，105 分，金币及付费宝石均 0，NoAds 与 Consent 均 False。库内仍为 v4 |

空设备仅在 IDE 临时副本给 HcgfWeChatStorage 键加独立前缀，未动 WASM、分包或原始导出。切换后首次点击 Samples 中心和偏移位置均无响应，Home → 1001 后执行恢复。测试结束已逐字节还原运行脚本、重载、停止 G 并删除临时私钥。原空间重载后仍有 980 金币、200 付费宝石、NoAds True、Consent False。上述过程不计入首次触摸通过。

### 两端模拟广告与双账本

2026-12-26，W 和 T 在上述开发者工具运行同一基线，W 首次点击 Samples 无响应，沿用 Home → 1001 后校准的坐标。两端均从 Samples → Store 进入。E 同版用例记录 (`ValidationEvidence/3edecd5e/PlayMode-cases.txt`, pruned)中 AdLab_Consent_Banner_FrozenRetry_AndReplay 和 Vault_Rollback_Recall_DualSpend_AndExpiry 已通过。下表记录本次 W、T 的界面观察，包含额外的撤权重试和余额耗尽对照。两端使用独立内存钱包和模拟渠道，无真实扣费、归因上报或广告素材。

| 入口与操作 | 预期 | W、T 结果一致 |
| --- | --- | --- |
| [Ads](Assets/Game/Bootstrap/AdLab.cs) → Watch → Allow → Banner → Lost | 未授权拒绝，回调超时后不发奖 | consent_required → Banner On、PendingRecovery ad_unconfirmed、Ignored 1，金币和 Events 都为 0 |
| Deny → Retry → Allow → Retry → Quote | 撤权阻止重试，重新授权后按原报价发放 | Banner Off，consent_required，Ignored 1，余额 0。随后 Frozen 20 Fulfilled，余额 20，Events 1 |
| Replay → Cancel → Failed → NoFill → Offline，随后 Dup Rev → Replay 两次 | 失败路径无新增奖励，重复收入通知只对应一次奖励 | 首组结束 network_unavailable，余额 20、Events 1、Ignored 4。次组结束 Paid +0，余额 40、Events 3、Ignored 5。Events 统计原始通知，未验证归因渠道去重 |
| Banner → NoAds → Banner → Deny → Back to Merge | 免广告阻止横幅，实验不改变主游戏 | Banner blocked。主钱包 W 980 金币和 200 模拟宝石，T 480 和 100，均与进入前相同，Consent False |
| [Economy](Assets/Game/Bootstrap/VaultLab.cs) → Reset → −90s → Free only → Reload → +60s → +30s → Sync，随后 +60s → Sync → Reload → Audit | 回拨不提前恢复，实际经过一分钟才补 1 | 300 秒 Recovered 0，Free 1 Paid 2 Seq 3。360 秒 Free 2 Paid 2 Seq 4，流水 offline_regen Free 1 Paid 0 |
| Reset → +300s → Recall → Reload → Sync，再两轮 +30s → Sync 后 Gift 4 | 满额时间不积攒，赠送不超限 | 600 秒 Recovered 0，Free 3 Paid 0。660 秒 Free 5 Paid 0，Overflow 3 |
| Reset → Free 1st → Free only，再 Free 1st → Reload → Audit | 仅免费不足拒绝，优先免费可扣两类本地燃料 | No charge，Free 1 Paid 2 Seq 2。随后 Free 0 Paid 1 Seq 3，流水 −1、−1 |
| 接上行 Key 两次 → +30s → Prune → +30s → Reload → Prune | 同编号只过期一次 | 360 秒 Expired keys 1，Keys 0 Seq 6 |
| Reset → Paid 1st → Audit。再 Reset → Paid only → Reload → Audit → Paid only → Paid 1st → Reload → Audit | 付费余额耗尽后，只有优先策略能改扣免费 | 两种首次流水均为 0、−2。第二次仅付费 No charge，Free 3 Paid 0 Seq 2。改用优先策略后 Free 1 Paid 0 Seq 3，流水 −2、0 |

## 基线 fa0df684

2026-12-26，源码节点 d74e9ba。隔离目录从 82a7b64 加入本次关卡拆分、测试及脚本。910 项输入中 909 项与提交逐字节相同，分析器由源码重建。三端清单 compare 通过，见 Editor (`ValidationEvidence/fa0df684/Editor.json`, pruned)、微信 (`ValidationEvidence/fa0df684/WeChat.json`, pruned)、抖音 (`ValidationEvidence/fa0df684/Douyin.json`, pruned)。保留各平台的导出差异。以下为开发者工具操作记录，真机另验。

- 离线门禁 (`ValidationEvidence/fa0df684/Gates-summary.txt`, pruned) 通过 202 项 .NET、CLI、BaselineGate 和 Go -race。广告聚合和支付渠道仍为模拟，Doctor 两条商业化警告未消除。
- Unity 2022.3.62f3 (`ValidationEvidence/fa0df684/Editor-summary.txt`, pruned) 主工程 11/11、2/2，样本 43/43，三次跨进程各 1/1。G 的操作数、宝石、会话为 1/7/1 → 1/7/2 → 1/7/2。早期试跑期间脚本被修改，出现语法错误，即使退出码为零也已排除。此处使用固定脚本重跑到最终通过标记，含具名用例核对。
- iOS 模块在 FindXcodeApplications 查询卡住。T 保留已完成的配置与选择，仅重启卡住的导出步骤。W 和 T 导出使用同版隔离 Editor，Unity 可执行文件相同，仅挂载 WebGL 支持。两端 websockify 端口 54998 已占用，未验调试转发。核对测试 AppID、加载产物与各自 WASM 和数据文件。W 导出检查 17/17，主包估算 1247699 字节，T 854441 字节。真机分包、内存和性能未验。

### 关卡与对战实操

W 在下述恢复输入后执行，T 编译后首次点击 Samples 成功。格子从左上角按行从 0 编号。关卡入口 Samples → Puzzles，接入见 Features/Stages 下 StageContracts（Contracts 子目录）、PulseUseCase、PrismUseCase 和 StagePresenter。

| 操作 | 通过条件 | W 与 T 观察 |
|---|---|---|
| Pulse 点 0,1，Retry 点 2,7，Next 点 0,0,2，Next 点 0,0,1,12 | 先耗尽次数，再逐关清空 | 两端三关均 Cleared，剩余目标和次数均 0，Chain 15/16/2 |
| 从胜利页经 Samples 切 Prism，直接 Fire 两次，Retry 后依次 2,11,0 和 1,9,10,0 和 3,4,9,11,13,0，每关后 Next | 先失败，再逐关收齐 | 两端 Beam complete，收集 2/2、3/3、4/4，Hits 3/5/8。T 震动 API 返回成功，W 关闭震动，未验物理反馈 |
| 从 Prism 第三关胜利页切回 Pulse | 不沿用结算状态 | 两端 Stage 1/3、Shots 2、Left 16、Chain 0 |
| Line Duel 点 1,2,3，New Round 点 0,1,4 | 分别玩家胜和电脑胜 | 两端 You win → AI wins |

### 远征续战、升级与钱包回归

两端使用已有本地进度，宝箱当日均已领取。Samples → Play Forge Expedition，按[三关打法](README.md#forge-expedition-综合示例)执行，见 [Expedition](Assets/Game/Features/Expedition/) 和 [ForgeRound](Assets/Game/Core/ForgeRound.cs)。W 沿用校准操作。首关 Charge、Fire 后退至大厅再进入，两端显示 Battle resumed，Boss 8、能量 0、体力 2/3。首胜后升级一次护甲，开局前和第二胜后各点一次已领宝箱。三胜后尝试第四场，均为 0/3、Resting。未授权点 Video 后退出至 Merge，均返回 consent_required，主界面余额与远征一致。

| 平台 | 轮次 | 胜场 | 护甲 | 免费金币 | 模拟付费钻石 |
| --- | --- | --- | --- | --- | --- |
| W | 3 → 4 | 6 → 9 | 2 → 3 | 880 → 980 | 200 不变 |
| T | 2 → 3 | 3 → 6 | 1 → 2 | 380 → 480 | 100 不变 |

净增 20 + 40 + 60 − 20 = 100，未重复领取 50 或额外获得 200。本轮不覆盖首次领取、真实广告回调或远征跨设备恢复。

### 本地资源和场景往返

W 使用恢复后的输入，T 直接操作。两端均从 Samples → Systems → Trail 进入。接入见 [TrailStage](Assets/Game/Bootstrap/TrailStage.cs)、[TrailMarkers](Assets/Game/Bootstrap/TrailMarkers.cs) 和 [SlideView](Assets/Game/Features/OrbitMerge/SlideView.cs)。路线见 [Trail](README.md#trail-一笔走遍附加场景) 和 [Slide](README.md#slide-数字滑块与单场景替换)。

| 步骤 | 预期 | W、T 本次观察 |
| --- | --- | --- |
| Abort 后重新 Load，按 2,1,2,3,7,11 | 取消后可重试，不能提前退出 | Cancelled，Scenes 0、Refs 0。重试后 Save EXIT for last，Scenes 1、Tiles 5/14、Pool 4/0、Refs 1 |
| Restart，点 1 再点 Low Mem，继续走完路线 | 保留活动标记，能再扩容 | 提示模拟低内存，Tiles 2/14、Pool 1/0、Refs 1。通关 14/14、Pool 13/0、Refs 1，Quest +1、XP +50、Event +1 |
| Unload，再点 Slide，按 4、8、11 步逐关解出 | 附加场景释放后可替换主场景 | Unloaded，Scenes 0、Pool 0/0、Refs 0。第三关均 All three solved，T 控制台先后见 Additive 和 Single |
| 点 Merge 重建主场景 | 远征结算保留，原局不变 | 两端 Platform ready、Loaded、NoAds True、Consent False。W 首行 1/1/3/2，105 分、980 币、200 模拟钻石。T 首行 1/2/1/2，30 分、480 币、100 模拟钻石 |

计数来自样本 HUD。未触发系统内存警告，未测真机峰值、跨多次切场景的泄漏或 YooAsset 导出。

### 音频资源与本地事件

W 沿用恢复后的输入，T 直接操作。两端均在上述 Single 往返后进入 [Sound Lab](Assets/Game/Bootstrap/SoundBindings.cs) 和 [Events](Assets/Game/Bootstrap/EventLab.cs)。事件实验只使用合成记录和两个本地观察器，授权独立于主游戏。

| 入口及步骤 | 预期 | W、T 观察 |
| --- | --- | --- |
| Samples → Systems → Audio，Drop → Warm → Hold → Low Mem | 保留手动租约 | 均为 Cache 1、Refs 1。Free → Low Mem → Fail → Retry 后 Probe ready，Cache 1、Refs 0 |
| Cancel → Drop → Loop → Pop → Status，待音效结束后 Low Mem → Drop | 只保留循环租约，最后全部释放 | 两端缓存和引用 2/2 → 1/1 → 0/0。另分别采集冷、热加载的 Pop 系统输出，均可听到短音效。未逐击确认播放次数 |
| Samples → Online → Analytics，RAM 下 Track，然后 Allow → Bad → Filter → Track → Check | 拒绝时不投递，授权后脱敏 | Track blocked、A/B 0/0，随后 1/1，both masked, mode preserved |
| Reset → Allow → Queue → FailIO，再 Quit → Reload → Send | 失败保留事件，退出时重试并恢复一条 | 两端 Queue 1、Stored 0 B、Write errors 1。重建后 Flushed 1、Batches 1、A/B 1/1、Queue 0 |
| Reset → Allow → Queue 两次 → Revoke | 首个回调撤权后中止 | 两端 Consent Off、Queue 0、A/B 1/0 |
| Reset → Host / RAM → Inspect 确认空槽，Allow → Burst → Pause → Inspect | 宿主仅保留 8 条脱敏事件 | 两端 Queue 8、A/B 0/0、Masked、Errors 0。经 Systems → Trail → Slide → Merge 重建主场景，再进 Analytics → Host → Track → Inspect，均仍为 Off、A/B 0/0、Masked。这是容器重建，未重启进程 |
| Host 下 Allow → Send 两次 → Inspect → Deny → Inspect | A/B 各 8，仅一批，清空必须可确认 | 均为 8/8、1 批、0 B。**W 未通过**，写入错误从 0 增至 2，撤权后为 3。T 始终 0。仅检查 0 B 无法判定写入成功 |

T 预热期间出现两条 Trying to get length of sound which is not loaded.，后续重新加载仍出现。对照 BuildTT/webgl/Build 与 tt-minigame 的 webgl.framework.js，导出后 JS_Sound_GetLength、JS_Sound_GetLoadState 由 UnityNamespace.UnitySoundAdapter 接管。原 WebGL 脚本的近似提示带 yet，不能据其断言实际报错点。待用 SDK 调用栈和设备音频比对首播时序。未修改第三方 SDK 或过滤日志。

### 输入、存档与联网

- W 普通编译曾读到旧数据大小 7990599，Reload This Project 后核实 7994508。Platform ready 后直接点 Samples 未响应。分离和重新嵌入模拟器也无效。75% 及 100% 编译复验仍失败，已还原 75%。控制台另有 worker 不支持、GL_INVALID_ENUM 与 ReportGameStart 提示。Actions → Home → 1001 后可用偏移坐标操作，按钮中心 (85,202) 仍失败，(63,149) 生效。一次拟同步操作误中模拟授权，立即撤回，确认 Consent False。禁止将这个窗口的坐标写入产品。修复验收要求冷启动后直接点可见按钮中心，首击命中且无相邻操作。
- W → Merge → Cloud Sync CAS 写入独立 HTTPS G，SQLite 的 HotProgress 为 v1、104 字节。重编译后 Samples → Online → Save Lab，Host Slots 9 → 10 verified，剩余 10223 KiB。Restore Board 返回 Board matches v1，仅证明相同棋盘读回。回 Merge 同步到 v2。仅将隔离库两条测试会话创建时间提前 25 小时，点击一次同步，控制台出现 401，随后 Cloud synced v3。SQLite 确认新增有效会话、同一桶 v3、104 字节。开发环境未校验域名及证书，未验证生产身份和信任链。
- T → Host Slots 8 → 9 verified，容量未知。Merge 同步时 HTTPS /v1/auth/session 被 21100（url not in domain list）拦截，客户端显示 network_unavailable，余额与权益未变。未放宽本轮校验。待配置允许的 HTTPS 域名后复测会话、同步、重启读回及过期恢复。HTTPS-1 的临时联调仅属历史证据。

## 只含版本库文件的回归

2026-12-26 从本地提交 82a7b64 导出全新目录，不带工作区的 Library、未跟踪的 UPM 锁、URP 设置、TextMesh Pro 目录元数据及已重建的分析器。依次执行 verify_all.sh 和 run_unity_tests.sh all。前者重建分析器并通过 202 项 .NET、BaselineGate、CLI 和 Go -race。后者在 Unity 2022.3.62f3 通过 EditMode 11/11、PlayMode 2/2、独立样本 42/42，跨进程发放三次各 1/1，操作数 1、宝石 7、会话数 1 → 2 → 2。使用本机已安装的工具与全局依赖缓存。这里没有重建两个小游戏，不能将 63eca473 的平台结果视为此次干净检出的结果。

## 基线 63eca473

2026-12-26，Unity 2022.3.62f3。此处编号为输入摘要前缀。运行 orbit-baseline.cjs compare，三端输入与解析依赖一致。导出后的平台差异和实际运行按下表单列。输入清单 (`ValidationEvidence/63eca473/Editor-inputs.json`, pruned) · Editor (`ValidationEvidence/63eca473/Editor.json`, pruned) · 测试摘要 (`ValidationEvidence/63eca473/Editor-summary.txt`, pruned) · 微信 (`ValidationEvidence/63eca473/WeChat.json`, pruned) · 抖音 (`ValidationEvidence/63eca473/Douyin.json`, pruned)

### 宿主存档与换设备恢复

入口为 Samples → Online → Cloud。Host Slots 使用独立探针存档。对照 [同步存储](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs)、[微信桥](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) 和 [微信同步入口](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/HcgfWeChatStorage.jspre)。原 SDK 的同步包装先改缓存再异步写盘。注入写失败后仍能从缓存读到 YWJj，宿主为空。改为同步调用宿主并读回，桥测试从 16/17 到 17/17，旧导出缺少入口时校验器拒绝。

| 环境 | 操作与预期 | 本轮观察 |
|---|---|---|
| E + G | 隔离运行 all，跨进程重入不得重复发放 | EditMode 11/11，PlayMode 2/2，样本 42/42，三次独立发放测试均通过，操作数 1，宝石 7。verify_all 共 202 项 .NET 通过，另跑 go test -count=1 -race ./... 通过 |
| W | 连点 Host Slots，重编后再点，应延续上次计数 | 5 → 6 → 7，重编后 7 → 8，恢复原始导出后 8 → 9，显示 verified。旧档 105 分，880 金币，200 付费币，已免广告，未授权 |
| W + G | Merge → Cloud Sync CAS 后核对 SQLite。新设备只应恢复棋盘 | 开发账号经 HTTPS 写入本地 Go，HotProgress v1，Base64 长 104，解码 76 字节，105 分，首行 T1/T1/T3/T2。开发工具本地调试，未验正式证书与域名 |
| W + G，模拟新设备与静默丢写 | 仅 IDE 临时副本给存储键加独立前缀，跳过探针桶写入但返回成功。点 Host Slots，再点 Restore Board | 新空间起始 0 分。写入报 Indeterminate / save_recovery_required。恢复 v1 得 105 分且首行一致，金币及付费币均 0，无免广告、无授权。服务端一份 v1，两个会话。未更改 WASM、数据包或原始导出 |
| W，断网 | 停 Go，保留前缀并解除丢写，重载后再读并恢复 | 棋盘仍为 105 分，探针 0 → 1，Restore 返回 network_unavailable。已还原临时副本并比对运行文件。此实验未使用第二台真机 |
| T | 两次 Host Slots，Compile 后再入，预期序号连续 | 5 → 6 → 7，重编后 7 → 8，verified，Free unknown。旧档 30 分，380 金币，100 付费币，已免广告，未授权 |
| T + G，受阻 | 返回 Merge → Cloud Sync CAS，保持域名校验 | HTTPS 请求 /v1/auth/session 被 IDE 以 21100 url not in domain list 拦截，画面 network_unavailable。此基线未验证抖音成功路径，须用允许的域名和服务再测 |

微信首触仍有失败。临时副本自动重载后首触可进入 Samples。抖音编译后重载微信项目，聚焦时按钮中心从约 (82,220) 移至 (85,202)，按新位置仍无响应。前台固定尺寸普通编译后点 Samples 和长按 410 ms 也未进入。另一次调缩放时误触样本授权，已立即撤回并确认 Consent False。不得在游戏里硬编码偏移。参见[原生回调对照](#微信切窗与原生触摸对照)。

本轮工作树分批提交。BFF 9ccba03，资源服务 d94aa97，生成器 1352a02，加载器 93e40ae，JSON 67b1a5a，存档与账号 7f83925，生命周期 fb05603，引擎 b87c932，履约与隐私 9f245a4，小游戏桥 5c7e454。独立工程工具 c515b2d，规则与运营模板 deb8b54，三连棋及远征切片 1670a37，大厅和场景 7f33a45，Unity 与导出回归 711f717。结果覆盖组合后的工作树，未分别检出每个提交重跑。

## 基线 91bf6397

2026-12-26，Unity 2022.3.62f3。对比 8f797c45 的 909 项输入，变化仅在 [AdLab.Run](Assets/Game/Bootstrap/AdLab.cs) 和 [PlayMode 测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 的 AdLab_Consent_Banner_FrozenRetry_AndReplay。旧版的[双端实测](#双端广告实验回归)单独保留。

共同输入 (`ValidationEvidence/91bf6397/Editor-inputs.json`, pruned) · Unity 结果摘要 (`ValidationEvidence/91bf6397/Editor-summary.txt`, pruned) · Editor (`ValidationEvidence/91bf6397/Editor.json`, pruned)。verify_all.sh 全量门禁通过，含 .NET 201 项及 Go -race（缓存）。隔离执行 run_unity_tests.sh all，Host EditMode 11/11、PlayMode 2/2、SampleFlagship 42/42、GrantStart/Resume/Done 各 1/1。跨进程发放次数保持 1、宝石 7，会话数 1 → 2 → 2。

### 广告等待期间重置和退出

- 复现时先 Allow，再 Lost，同帧 Reset。等 0.6 秒后核对新钱包没有金币、授权、事件及冻结报价。再 Allow、Lost，同帧返回 Merge，等 0.6 秒核对原余额和授权。
- 修复前在隔离样本运行 42 项，40 通过，2 失败。两次超时均记录存档归属异常，第二次延迟日志影响后续 Beacon 用例。RewardedAdService.ShowQuotedAsync 在记录 Unconfirmed 前发现实验账号已被释放。
- 现在重置或退出会立即断开旧页面、横幅和收入订阅。旧请求在自己的内存存档内完成报价写入后，才释放展示协调器、故障源与会话。无需放宽存档归属校验。该处理只适用于每次单独创建内存存档的模拟实验，不允许主游戏账号切换后继续向新账号写入。

### 同一输入的开发者工具复验

微信导出 (`ValidationEvidence/91bf6397/WeChat.json`, pruned) · 抖音导出 (`ValidationEvidence/91bf6397/Douyin.json`, pruned)。三端 compare 通过，两个 IDE 的 AppID 与对应测试导出一致。保留 IDE 项目配置和缓存，逐文件对比其余内容一致。HTTPS 本地端口 49690，广告为开发模拟，下面的结果不覆盖真实广告、支付、联网或真机。

| 工具 | 主目录扣除分包 / WASM / 数据（字节） | 启动与实点结果 |
| --- | --- | --- |
| 抖音 | 853486 / 64335800 / 7913100 | Compile 后点 Samples → Store → Ads。Lost 后重置两次，操作间隔约 315、331 ms，退出约 320 ms。无存档归属异常。Merge 仍为 30 分、380 金币、100 付费币 |
| 微信 | 1246744 / 7693700 / 7990411 | 等抖音编译结束后 Reload This Project，Loaded 后首次点 Samples 直接进入大厅，无 Home。Lost 后重置约 312 ms，退出约 337 ms。无存档归属异常。Merge 仍为 105 分、880 金币、200 付费币 |

两端均核对原始 Player 与分包内容。Allow、Banner、Lost、Reset 后横幅关闭、授权关闭、金币和事件归零，Quote 显示 No frozen quote。另一次 Allow、Lost 等到 ad_unconfirmed，再 Retry、Replay、Dup Rev、Replay，余额 40、Events 3、末次 Paid +0、Ignored 3。间隔为自动操作返回时间差，精确同帧覆盖见 PlayMode。

微信中途再次加载，控制台两轮各有一条 [worker] Error: not support。重载时一次点击落到 Merge Pair，已 Undo，核对恢复 T1/T1/T3/T2 后重做实验。此处只确认本次重载首次输入有效，未排除[抖音重新编译对微信焦点的影响](#微信切窗与原生触摸对照)。

### 本地 HTTPS 联调 91bf6397

本轮启动独立 Go BFF，使用空 SQLite、回环地址 127.0.0.1:49690、临时证书、开发鉴权。未改系统信任和工具校验选项。结束后关闭服务并删除临时私钥。以下为真实网络请求，不能替代平台正式登录和受信域名验收。

| 入口与步骤 | 预期和实测 |
| --- | --- |
| T 主界面 Cloud Sync CAS | 保持域名校验。/v1/auth/session 被开发工具拒绝，21100 url not in domain list，HUD 显示 network_unavailable。成功分支受阻，不能沿用 HTTPS-1 的通过结论 |
| W 主界面 Cloud Sync CAS | 工具已有本地调试设置。Cloud synced v1，SQLite 中 flagship_p1 的 HotProgress 版本 1，payload_base64 长度 104 |
| W 仅将该临时库旗舰会话创建时间提前 25 小时，再按一次同步 | 开发者工具记录 POST /v1/save 401，自动恢复，HUD 显示 Cloud synced v2。库内仍为该账号一个会话，时间已刷新，HotProgress 版本 2，长度 104 |
| W Samples → Online → Cloud → Restore Board，随后点 Race 四次 | 显示 Board matches v2。独立 [CloudRace](Assets/Game/Bootstrap/CloudRace.cs) 的旧版本写入收到 /v1/save 409，最终 BFF Verified v2、3 badges、Hot v0。库内 scratch 的 ColdArchive v2，主账号仍为 v2 |
| W 返回主棋盘 Merge Pair，再进 Cloud → Restore Board | 棋盘从 105 分变为 135 分，提示 Local board differs. Kept both.，未覆盖本地进度。Undo 回到 105 分。差异保护已验，空设备实际下载恢复仍须另验 |

## 基线 8f797c45

2026-12-26，Unity 2022.3.62f3。此前 GuestFence-1 复用的两个开发构建目录均缺少 ProjectSettings/HCGF 和 Sources，还残留旧版 NativePlatformAdapters.cs。旧结果只作各自版本的记录。此次按[统一输入验收步骤](PlatformVerification.md#同一输入基线验收)重新隔离，使用八包、样本全部游戏资产、场景、配置、依赖、验证脚本和服务端等 909 个输入文件。初始 SHA-256 为 `8f797c4542562a138f34b6c1b11482b811fd2fb5e4635af3f7809f756467e470`。校验不覆盖系统环境、SDK 服务可用性、设备状态或真机性能。

| 环境 | 操作和预期 | 观察结果 |
| --- | --- | --- |
| E+G | [隔离脚本](../../Tools/Scripts/run_unity_tests.sh) all，验证启动、玩法、存档、分桶、商业履约、账号隔离及重启补发 | Host EditMode 11/11、PlayMode 2/2，样本 42/42。13 个模块已注册，Slide 4/8/11 步通关，旧场景释放。真实本机 Go HTTP、临时 SQLite，开发鉴权及模拟渠道。三阶段恢复 3/3，操作数/宝石/会话为 1/7/1 → 1/7/2 → 1/7/2 |
| W+G | 重载 OrbitWeChat，画布外聚焦，Loaded 后首次触摸 Cloud Sync CAS，临时库仅将主账号会话时间调早 25 小时后再点。第二次重载后首触 Samples → Online → Cloud → Restore Board | 两次都无需切后台。v1 → 会话过期后 v2，重启后 Board matches v2。库中 HotProgress v2 长 104，主账号一条会话。沿用 IDE 本地调试配置，非正式域名及证书验证 |
| W+G | 同一 Cloud 页点 Cloud Move 两次、Race 四次，验证重放、旧账号拒写和并发归档合并 | guest v0，member v1，replay OK，stale blocked。迁移仅 1 条，源无档。Verified v2，3 badges，Hot v0。隔离归档 ColdArchive v2 |
| W+G | Samples → Store → IAP。Catalog、Bundle、Check Wallet、DropAck、Recover 两次、Check Wallet，WX 和 TT 各两次再 Poll，Mixed 三次 | 模拟收据。2000/50 Match → 2000/550 Pending 1 Ack 2 → Pending 0 Ack 3，服务端一致。SQLite 两个模拟 Apple 商品各 1 条 PAID，wechat_midas 和 douyin_pay 各 1 条 PENDING，混合奖励远端 7、本地 4。无真实扣款或渠道回调 |
| T+G 受阻 | 抖音 Compile，核对已加载 128cec46901e3607 数据包，点 Cloud Sync CAS | HTTPS 认证 21100 url not in domain list，正确显示 network_unavailable。未改域名校验。此前 HTTPS-1 的成功不能替代本版成功路径 |
| W、T 三连棋 | [Duel](Assets/Game/Features/Duel/DuelUseCase.cs) 依次点第 1、2、5 格，AI 应以第 3、6、9 格斜线取胜。New Round 后回 Merge | 两端均 AI wins，W 回到 T1/T1/T3/T2、105 分，T 回到 T1/T2/T1/T2、30 分。T 在网络错误后仍可玩，控制台 vibrateShort:ok，仅代表开发工具回调。W 用下述恢复步骤后才完成 |
| W 切窗未通过 | 微信 Order Lab 操作成功后切到抖音，回微信试 Line Duel 与 Samples。再次从三连棋终局切到抖音窗口再回微信，点 New Round | 两次无响应。首次排查误停模拟器，普通编译后 Loaded 再点 Line Duel 仍未响应。两轮均经 Actions → Home → 1001 恢复。两次 Reload This Project 首触成功不能说明普通编译和切窗都正常，应在原生对照页、带触摸日志副本及真机复验，尚未确定根因 |

共同输入 (`ValidationEvidence/8f797c45/Editor-inputs.json`, pruned) · Unity 结果摘要 (`ValidationEvidence/8f797c45/Editor-summary.txt`, pruned) · Editor (`ValidationEvidence/8f797c45/Editor.json`, pruned) · 微信 (`ValidationEvidence/8f797c45/WeChat.json`, pruned) · 抖音 (`ValidationEvidence/8f797c45/Douyin.json`, pruned)。三端 compare 通过，依赖锁 SHA-256 为 `4d429b2fe1af4540de638992a4c987afab5462fe488f8e61c9029ec4008463d3`。两端均用本地 HTTPS 49690，平台存储、触感和宿主适配器，模拟广告、模拟购买渠道及默认模拟验单。Order Lab 单独连接本地 Go 服务。各自 AppID 已核对。IDE 工程保留自身项目配置与缓存，加载前比对其余游戏文件与导出目录一致。

| 开发包 | 主目录扣除分包，字节 | WASM 对照原始 Player，字节 | 数据对照原始 Player，字节 | 导入与生成差异 |
| --- | ---: | ---: | ---: | --- |
| W | 1246744 | 7680631 | 7990323 | 648 路径，含微信 SDK、模板、输入覆盖、开发设置、平台桥接与生成代码 |
| T | 853486 | 64335364 | 7913020 | 177 路径，含 TTSDK、WebGL 2、256 MB 内存设置、平台桥接与生成代码。开发包未压缩，不能据此判断可发布 |

两端各有 4 个 Assets/Game 路径发生变化，分别为启动场景、Bootstrap 程序集、MiniGameDevelopment.g.cs 及其 meta。该次记录仅证明本节列明的回归，其他历史玩法、广告支付沙箱、真机包体及内存均未在此版本完成全量验收。

### 双端解谜回归

沿用 8f797c45 原包，W、T 开发者工具交替操作，不重新编译，不按 Home。以下格号从左上按行由 0 至 15。前三项依次从主棋盘及顶部快捷键进入，后两项从 Samples → Puzzles 进入。操作经 [HUD](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 和 [UseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 执行。两端观察值如下，未验证真机马达。

| 玩法 | 复现步骤与预期 | W、T 实测 |
| --- | --- | --- |
| [Memory](Assets/Game/Core/PuzzleRounds.cs) | 0,1 错配，再按 8,13,10,14,1,7,0,9,5,11,6,12,2,15,3,4 配齐，追加 0 应锁盘。New Round 后点 7,9,0,5,11,12,1,8,10,14,3,4,6,13,2,15 | 首次 0/8、Attempts 1，终局 8/8。两局分别为 DCGHHEFCADBEFABG 和 BDHFFBGADAECCGEH。第二局 8 次配齐，均显示 All pairs found |
| [Lights Out](Assets/Game/Core/PuzzleRounds.cs) | 首关 0,10 后再点 0，进第二关点 3 后重开，13,12,1，第三关 0,13,15,8。应全灭 | 均到 Level 3，Moves 4，16 格全灭，All lights off! |
| [Cargo](Assets/Game/Core/PuzzleRounds.cs) | 5 → Undo → 0，应清除重做。Undo → 5 → Undo → Redo → 6，换关后 9,13,14,10,6 | 步数 0 时 Redo yes，改走后 1 步 Redo no。两关分别 2、5 步 Delivered! |
| [Prism](Assets/Game/Core/PrismRound.cs) | 0,0 耗尽，Retry 后 2,11,0，第二关 1,9,10,0，第三关 3,11,13,0 后修正 4,9,0。核对反射和触感节流 | Out of shots 后重试成功，第二关 3/3 星、Hits 5，末关 4/4 星、Hits 8，Beam complete! W 关闭触感时分别 0/6、0/9，T 开启时 1/6、1/9 |
| [Pulse](Assets/Game/Core/PulseRound.cs) | 0,1 耗尽，Retry 后分关输入 2,7 和 0,0,2 和 0,0,1,12。通关再点 Next Stage 应回首关 | 首次 Shots 0、Left 16，末关 Shots 0、Left 0、Chain 2，Cleared! Last: 13 14。再进首关 Shots 2、Left 16、Chain 0 |

Samples → Puzzles → Orbit Merge 返回。两端主棋盘、分数、Coins 和 PaidGems 均与进入前一致。W 为 T1/T1/T3/T2、105、880、200，T 为 T1/T2/T1/T2、30、380、100。这里只核对主棋盘与余额，任务进度另计。

### 双端 Arcade 回归

8f797c45，W、T 各从 [Samples → Arcade](Assets/Game/Features/SampleMenu/SampleCatalog.cs) 进入。两端开发者工具交替实点，格号从 0 起按行编号。下表按执行顺序记录，未触发真实支付或广告。

| 玩法和代码 | 操作与预期 | 两端实测 |
| --- | --- | --- |
| [Snake](Assets/Game/Core/PuzzleRounds.cs) 与 [SnakeBody](Assets/Game/Bootstrap/Gameplay/SnakeBody.cs) | 2,1 撞身，New Round 后 2,3,7,6,5,9,8,12,13,14，应吃满并复用尾节 | Collision 时果实 1/5、长度 3、复用 0。Feast complete 时 5/5、长度 7、复用 7 |
| [Beacon](Assets/Game/Bootstrap/Gameplay/BeaconSession.cs) | 点 0 → Samples → Back，点 1 应无效。Resume 后 1,2,3,7,11,15,14。New Round 后连点 12 三次 | 大厅保留 Arcade，Back 后 Paused、1/8、3 命。恢复后 Signal locked、8/8、3 命。重开三次失误 Signal lost、0/8、0 命。此项验证大厅暂停，系统前后台另测 |
| [Meteor](Assets/Game/Core/PuzzleRounds.cs) | 默认 Drop in 2，底行从左到右 A 至 D。先 D 六次，Continue 后按 AAB BBC CCD DDA 打第一关。每关 Continue 后炮台序列循环右移一列 | 失败时 Impact、1/8。第二、四关均 Sector clear、8/8。第四关追加点 A 仍为 4/4、8/8 |
| [Summit](Assets/Game/Features/OrbitMerge/SummitPanel.cs) | 8 → Climb 应拒绝，预选 4 改 0，再依次走 5,6,11。每段点 Climb | Fog，0/15、绳索 3、信号弹 1。改选并通关后 15/15、营地 4/4、两项余额 0 |
| [Summit 单局补给](README.md#summit-登山与机会选择) | Retry → Sim Mode → Sim Shop 两次，应拒绝。再点 Sim Mode → Sim Shop 两次 → Sim Ad 两次，应互斥。按 4,5,10,7 分段 Climb | 模拟 Rejected 时仍有 3 根绳索。第二次兑换后有 6 根，广告提示 Supply already taken。终局 17/15、绳索 1、信号弹 0。Back to Merge 后 W 分数/金币/宝石 105/880/200，T 为 30/380/100，与进入前一致 |
| [Rail Yard](Assets/Game/Core/RailYard.cs) | 按[调度路线](README.md#rail-yard-装货调度)先尝试发错货并耗尽移箱，Retry 后注入 Fault 发 A，再装 B，连续 Switch 两次，依次完成两关 | 首次 Blocked、Moves 0、订单仍 ABCD。故障后 Sent 1、Listeners 1、Errors 2、Pending 5。切回 A 后 Listeners 1、Canceled 1、Pending 7。两关均 Pending 0，剩余移动 1、0，末关 All eight delivered。Switch 为样本内作用域切换 |
| [Number Rush](Assets/Game/Features/OrbitMerge/DevicePanel.cs) | Area，点数字 1、4 应重置，再按 1 至 8 完成 | 两端均 Wrong order 后 Tap 1，按序后 Tap Win。安全区原点均为 (0,102)，W 宽 1170、Rec N/A，T 为 1179 × 2277、Rec Idle，控制台逻辑尺寸 393 × 759、像素比 3。此轮未启动录屏 |
| [Forge Duel](Assets/Game/Bootstrap/Gameplay/ForgeTurn.cs) | Charge、Fire、Fire → Fight。Back 改 Shield，Fight 后立即 Stop。Clear 后连续两回合只充能，再 Continue 按[三关路线](README.md#forge-duel-三步连招)挑战 | Low energy 与 Turn cancelled 均恢复首领/玩家/能量 18/8/1，保留各自计划。纯充能 Defeat，18/0/5。三关胜利分别 0/8/1、0/5/0、0/3/0。每关显示 Quest +1、XP +50、Event +1 |

战后进入 Live Ops，W 显示 Quest 27/2、XP 2200、Event 44，T 显示 Quest 27/2、XP 1550、Event 31。两端沿用各自旧档，未采集首领战前累计值，不能据此断言持久化增量。未点击 +Run。

### 双端资源与场景回归

基线 `8f797c45`，微信和抖音开发者工具各自运行导出包，从 Samples → Systems 进入。下表记录两端共同结果。Low Mem 和 Fail 由样本注入，计数来自 HUD，不能据此推断真机内存峰值、系统低内存通知或远程 YooAsset 加载结果。

| 入口与代码（相对 Assets/Game） | 操作及预期 | 两端实测 |
| --- | --- | --- |
| Audio · Bootstrap/SoundBindings.cs、Features/OrbitMerge/SoundPanel.cs | Drop → Warm → Hold → Low Mem → Free → Low Mem。只回收无引用资源 | Cache/Refs 从 0/0 预热至 2/0，第一次清理后 1/1，释放再清理为 0/0 |
| Audio · 同上 | Fail → Retry → Cancel。失败可恢复，取消不增加引用 | Injected load failure 时 0/0，重试 Probe ready 为 1/0，Cancelled before load 后仍为 1/0 |
| Audio · 同上 | Drop → Warm → Loop → Pop → Status → Stop → Drop。应有循环音乐与短音效，停止后释放 | 各端分别监听系统输出，均可听到两种声音。微信游戏内音量 50%，抖音 100%。播放读数 2/2，无手动持有，最后 Stopped and released 为 0/0。抖音每次预热仍见两条 `Trying to get length of sound which is not loaded.`，原因待查 |
| Trail · Bootstrap/TrailStage.cs、TrailMarkers.cs | Abort → Load → 点格 2、1 → Low Mem。取消后可重载，只清空闲标记。格号按行从 0 起 | Cancelled 后 Scenes 0、Pool 0/0、Refs 0。加载后 1、0/4、1。走一步后 1/3，清理后 1/0 且 Refs 1，已用标记仍显示。抖音日志有 OrbitTrail (Additive) |
| Trail · Core/TrailRound.cs | 继续 2、3、7、11 应拒绝提前出场。Restart 后走 1、2、3、7、6、10、9、8、12、13、14、15、11，再点 11。应只结算一次 | 提前退出提示 Save EXIT for last，停在 5/14。完成为 14/14、Pool 13/0。Restart 后 0/6，走一步再 Unload，Scenes、Pool 两项和 Refs 全归零 |
| Slide · Core/SlideRound.cs、Features/OrbitMerge/SlideView.cs | 点 Slide 进入独立场景，九宫格按位置从 **1** 起。4、1、4、1 耗尽步数，Undo 后应恢复一步。Retry 后依次走 4589、63214589、78963214589，关间点 Next | 两端 Out of moves → 1 move left → All three solved! → Replay 回到第一关 4 步。抖音记录 OrbitTrail 和返回的 OrbitMergeFlagship 均为 Single |
| Merge → Live Ops · Features/OrbitMerge/OrbitMergeUseCase.cs | 比较 Trail 前、卸载后、Slide 返回后。应只增加一次 Quest/XP/Event，保留原棋盘和余额 | 微信 27/2200/44 → 28/2250/45，抖音 27/1550/31 → 28/1600/32，返回后各自不变。微信首行 T1/T1/T3/T2，分数、金币、付费钻石为 105/880/200。抖音 T1/T2/T1/T2，30/380/100 |

### 双端弹窗调试与配置回归

基线 `8f797c45`。从主界面 Live Ops 进入下列页面，在微信、抖音开发者工具分别操作。路径相对 Assets/Game。调试时钟、领奖计数及配置载荷为本地实验，弹窗队列、模块查询和配置读取走框架服务。没有修改系统时间，也没有发起广告请求。

| 入口和接入代码 | 操作与预期 | 微信与抖音实测 |
| --- | --- | --- |
| Popup Tour · Features/OrbitMerge/GuideView.cs | 点遮罩外侧对应的 Merge 位置，再按 Got it 三次。重新进入后 Skip tour，再次打开应从首张开始 | 点击卡片外未切换模式，依次为 01 Live Ops、02 Config Lab、03 Sound Lab。跳过后重开为 01，再次跳过可进入 Debug Lab |
| Debug Lab · Bootstrap/DebugLab.cs | Bind → Run → Swap → Run → Drop → Run。替换后旧句柄释放不应移除新命令，主动注销后不能运行 | 两端累计 Points 6，最后 Tick not bound |
| Debug Lab · 同上 | +10s → -120s → Claim。Anchor → Wall+1 → Claim 两次。+Day → Claim → -Day → Clear → Claim。应拒绝未校时和重复领取 | 两端 T 10s、RollbackDetected、Claims 0。模拟校时后 ServerAnchored，双击仅 1 次，跨日后共 2 次，回拨重试提示 Already claimed or older day |
| Debug Lab → Modules、Boot · Bootstrap/OrbitMergeLifetimeScope.cs、DebugLab.cs | 查未授权时的能力门控、首个模块及装配数量 | 两端 Modules 13、Off 0、Ad gate Ready，1/13 hcgf.runtime.core Enabled，Providers 13。Slide 返回主场景后 Boot 的 Platform/Config/HUD/Commercial 累计毫秒为微信 2/2/3/3、抖音 1/1/3/3。只代表本次场景重新装配，未逐页核验全部提供者 |
| Config Lab · Features/OrbitMerge/ConfigPanel.cs、Bootstrap/MeteorPolicy.cs | Table 三次查奖励引用。V1 → 99 → NaN 应保留有效值，Empty 应恢复静态值 | 两端第三条为 Level 3、Target 500、Reward 5 gems。异常序列后 Drop 3 bad，Empty 后 Drop 2 empty |
| Config Lab · Features/OrbitMerge/OrbitMergeUseCase.cs 的 SelectMode 和 NavigateToSample | V1 → Freeze → V2 → Kill。分别尝试 Play、顶栏 Meteor、Samples → Arcade → Meteor，每次间隔点 Info 刷新提示。开关应优先于冻结值且所有入口一致 | 两端均在三个入口提示 Meteor disabled，留在 Drop 3 v2 Frozen OFF。Allow → Thaw 后为 Drop 4 v2 Live ON，Undo 后 Drop 3 v1，提示 Remote version restored |
| Config Lab → A/B · Bootstrap/MeteorPolicy.cs、Core/PuzzleRounds.cs | First → Play → 开左列一炮 → Live Ops → Config Lab → First。Exit AB 后再开局打一炮，对比节奏 | 两端 B 组一炮后 Drop in 5，退出实验用 v1 后为 Drop in 2。微信进局前已有 First B Sector 1，重玩保留原记录。抖音从 No exposure recorded 变为 First B Sector 1。本次未跑 A 组。两端均点 Empty 返回 Merge，余额未变 |

再次验证跨启动读取。抖音 Compile 后从 Unity 加载页进入 Loaded，Live Ops → Config Lab → First 显示 Drop 2 static-v0、未参加实验，保留刚写入的 First B Sector 1。再次参加、开局、返回后首次曝光 UTC 值不变，已 Exit AB。微信在抖音 Compile 后再次无法响应 Live Ops 和 Samples，按下节的 Reload This Project 重载，画布外聚焦，Loaded 后首触 Live Ops → Config Lab → First 正常，静态值 2 和原有首次记录均可读取。未使用 Home。重载首触通过，跨工具编译后旧窗口输入仍失败。

对应的 Editor PlayMode 用例见 [分组用例索引](Verification/PlayMode.md) 中的 `PopupTour_Priority_Mask_Back_Skip_AndReopen`、`DebugLab_CommandOwnership_AnchoredTime_AndIsolation` 和 `ConfigLab_RealInputs_Freeze_Stop_Rollback_AndStickyExposure`。大厅禁用路径在本轮额外手动覆盖。Fetch 与 BFF 503 的真实网络结果需单独核对。

### 双端广告实验回归

基线 `8f797c45`，W、T 开发者工具分别实点 [Samples → Store → Ads](README.md#ad-lab-广告与奖励)。两个构建均使用 ads=sim。下列结果来自 [AdLab](Assets/Game/Bootstrap/AdLab.cs) 的私有钱包和模拟广告，不代表平台广告收入或支付。

| 操作 | 双端实测 |
| --- | --- |
| Banner、Watch，随后 Allow、Banner、Deny、Allow | 未授权时 blocked 和 consent_required。授权后横幅可见，撤回时隐藏，重新同意后保持隐藏 |
| Cancel、Quote、Failed、NoFill、Quote、Offline | 冻结 20 后取消，随后 sim_ad_failed、sim_ad_no_fill、无报价、network_unavailable。余额 0 |
| Lost、Quote、Retry、Quote、Replay | ad_unconfirmed，Ignored 3，报价 Unconfirmed。重试输入 999，按原报价到账 20，Ignored 4，Events 1，报价 Fulfilled。重放 +0 |
| Dup Rev、Replay 两次、Banner、NoAds、Banner | 余额 40、Ignored 5、Events 3。两次重放均 +0，Events 不变。免广告后横幅被拦截 |
| Reset、Allow、Lost、在 350 ms 内 Reset | **失败**。两端均出现 Loaded save owner no longer matches active PlayerSession，栈进入 ShardedSaveService.BeginBatch。新钱包为 0。返回 Merge 后 W 880 金币、200 付费币，T 380 金币、100 付费币，均与进入前一致 |

### 微信切窗与原生触摸对照

2026-12-26，沿用 8f797c45。微信 Stable 2.01.2510280，iPhone 12/13 (Pro)，75%。[复验步骤](PlatformVerification.md#微信与抖音开发者工具同时打开时的触摸排查) · [微信原生计数](../../Tools/Verification/WeChat/native-input.js) · [Unity 包外层计数](../../Tools/Verification/WeChat/input-trace.js)。本机自动化操作。在同一临时 IDE 工程依次使用带计数的入口、原生入口和原始导出入口，保持 AppID 和 IDE 私有设置。原生入口仅执行画布脚本，未加载其余 Unity 和 SDK 文件。下表按 down/up 记录。

| 条件 | 实测 |
| --- | --- |
| Unity 诊断副本，抖音已启动，不重新编译 | 重载后首点 Line Duel 1/1。抖音空白区切窗、抖音行棋再切回，微信完成一局 4/4。抖音窗口前台超过一分钟，回微信 New Round 成功，5/5，show 1 hide 0 |
| 抖音 Compile 并行棋后回微信 | 95 ms 点击、450 ms 长按、画布外聚焦后再点均停在 5/5，cancel 0，show 1 hide 0。tick 重复数从 4 到 5，日志仍在执行。Actions → Home → 1001 后同一位置 6/6，show 2 hide 1 |
| 原生画布第一轮 | 完整重载首触 1/1，仅切窗后 2/2。抖音 Compile 后等 Platform ready，不在抖音画布行棋，回微信连点三次仍为 2/2，hide 0 show 1。普通编译后画布重置，点两次仍为 0/0 |
| 原生画布第二轮 | Reload This Project 后首触 1/1。抖音 Compile 后立即回微信，点击、等抖音加载完成后再点两次，均停在 1/1。Home → 1001 后 2/2，hide 1 show 2 |
| 干净包交替运行 | 恢复并逐字节检查 game.js、game.json，清除筛选，校验原始分包。先完成抖音编译，再完整重载微信。Loaded 后首触进入 Line Duel，按从零编号 1、2、3。切到抖音同样操作，两边均 You win。交替 New Round 后按 0、1、4，两边均 AI wins。此轮未用 Home。返回原合成盘，微信 105 分、880 金币，抖音 30 分、380 金币 |

本次失败发生在微信原生触摸回调之前，脱离 Unity 也可复现。触发条件与本机另一开发工具执行 Compile 相关，无法由此区分自动化输入、宿主 IDE 或系统窗口行为。保持两份运行实例不重编译时可以交替测试。仍需人工鼠标和真机独立复验。不得把 Home 恢复或重载后的成功记成原失败轮通过。

## GuestFence-1 游客迁移与旧客户端

入口为 LiveOps → Save Lab → Cloud Move。连续执行两次。每次用相同编号重放，再以原游客身份和版本 0 写回。期望目标 v1 且内容一致，游客 v0，重放成功，旧写入被拒。见 [SaveLab](Assets/Game/Bootstrap/SaveLab.cs)、[迁移服务](../../Packages/com.hcgf.online/Runtime/CloudSave/GuestAccountMigrationService.cs)、[HTTP 传输](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs)和[升级顺序](../../Docs/modules/save-and-data.md#游客迁移的顺序与恢复)。

| 环境 | 验证步骤与预期 | 实际证据 |
| --- | --- | --- |
| 协议模拟 | [Bff_MigrationProof](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 注入游客证明过期、持续拒绝、残缺或错配回执。不刷新会员凭证，最多补发一次，回执异常保留本地档 | 修复前凭证刷新和目标会话校验各失败一项。修复后专项 54/54，含真实 Go 子进程迁移及旧写入返回 OwnerChanged |
| G | [Go 路由测试](../../Server/hcgf-bff/internal/httpapi/router_test.go) 迁移后尝试旧游客写入和反向迁移，两者均应返回 409 | 修复前均返回 200，修复后均为 409，Go -race 通过。全量 .NET 201/201，基线与 CLI 通过 |
| E+G | [SaveLab_MoveGuest_KeepExisting_RejectCorruption_AndReplay](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs) 连按两次，核验旧写入被拒及读回内容 | Unity 2022.3.62f3 样本 42/42。隔离 SQLite 库中面板和协议用例各产生一条迁移，共两条，两个目标 HotProgress 均 v1、b3JiaXQ=，关联迁出账号的云档数为 0。另跑跨进程恢复 3/3，Host EditMode 11/11、PlayMode 2/2 |
| W+G | 开发者工具 2.01.2510280，库 3.18.1。重载 OrbitWeChat 后首触 Samples → Online → Cloud，点两次 Cloud Move。将隔离库内唯一实验游客会话创建时间调早 25 小时，第三次重放 | 未切后台即打开大厅。三次显示 BFF guest v0, member v1, replay OK, stale blocked。第三次实测 migrate-guest 401，随后旧写入 save 409。游客会话时间从 1798261585029 刷新到 1798261602768，会员保持 1798261585078。迁移和迁出记录各 1，会员 v1，游客无档。沿用微信本地调试配置及开发身份，启动仍有 Worker-1 所列的 not support。未验证原生登录或正式证书 |
| T 本地模拟 | Samples → Online → Cloud，Seed、Device、Archive、Ledger，Move A to B 两次，切回 User A。进度与玩家桶应转移，设备偏好应共享 | 开发者工具实跑。B v2、Seq 1、Score 10、Stars 1，Device/Archive/Ledger 为 1/1/1。切回 A 后 Seq、Score、Stars 均为 0，三个计数为 1/0/0。仅隔离内存测试身份 |
| T+G 受阻 | 已核对测试 AppID，Compile 后显示 loopback BFF。保持域名校验，点 Cloud Move。预期认证失败时不执行迁移 | 认证请求被 IDE 拒绝，21100 url not in domain list，界面显示 BFF guest write failed。未验证本版抖音网络成功路径。需接入获准的 HTTPS 测试域名或经单独确认在临时工程调试，再按微信步骤复验。启动时有 WebGL texImage3D 告警，未核验真机 |

本轮样本、微信、抖音隔离目录与工作区选定的 220 个 C# 源文件聚合 SHA-256 为 `493378569a4a445117c708fb617e93dd1a90f7b2ce0080f31025364f662dec59`。此指纹仅用于核对源码，未包含平台 SDK、生成文件和构建设置。

## OrderBinding-1 下单与结算校验

2026-12-26。入口为 [Order Lab](README.md#order-lab-验单与补单)，对应[样本逻辑](Assets/Game/Bootstrap/OrderLab.cs)、[HTTP 网关](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs)、[履约处理器](../../Packages/com.hcgf.monetization/Runtime/Purchases/Pipeline/PurchaseOrderProcessor.cs)及[接入约束](../../Docs/modules/monetization-sdk.md)。商业化服务端使用本地开发凭据和 SQLite，没有真实扣费。

| 环境 | 验证方法与预期 | 实际证据 |
| --- | --- | --- |
| SDK 模拟 | [PaymentBridgeTests](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/PaymentBridgeTests.cs) 使用两端实际桥接类，空订单号、未映射及纯数字 SKU 不得进入直付。显式数量 60 和 120 绑定服务端订单，重复回调只认第一个 | 修复前两端都将错误参数交给模拟 SDK，修复后 16/16。仅模拟，不代表支付沙箱通过 |
| 协议模拟 | [Monetization.Tests](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 注入缺失绑定的预下单、外部客户端订单、错误退款和部分异常的礼包。应拒绝启动支付或保留待恢复，整包不发奖 | 修复前 50 通过、3 失败，修复后 53/53。预检失败不占服务端订单，SKU 移除后仍可恢复已付订单。全量 .NET 200/200，Go -race、CLI 和基线通过 |
| E/G | [PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 两个渠道各创建一单。同键重试，错商品和错渠道查单，最后核对原订单 | Unity 2022.3.62f3 样本 42/42。两次错误查询均 PendingRecovery 无奖励，正确查询等待推送，跨账号被拒。另跑三阶段恢复 3/3，最终一笔、7 枚宝石、2 个会话 |
| W/G | Reload，画布外聚焦后从 Samples → Systems → Runtime and debug → Order Lab 进入。WX 两次 → Poll → TT 两次 → Poll → Reserve Pack → Poll。再 Catalog → Bundle → Replay → SwapSKU | 无需切后台。WX 显示 same order，Poll 等待推送，无发奖。测试礼包重放后 2000 金币、50 宝石、Ack 1。换商品被拒 verification_failed，余额不变。SQLite 由零变为一会话，两个渠道的 gems_500 各一笔 PENDING，微信 no_ads_pack 一笔 PENDING，另有 apple 测试收据 starter_pack 一笔 PAID。这里 TT 是微信内选择的渠道参数 |
| T 保持校验 | 模拟器断连后在项目列表按完整路径重开。进入同一 Order Lab，点 TT | 平台就绪，登录请求被域名白名单拒绝，21100 url not in domain list，HUD douyin_pay Unavailable，测试余额与 Ack 均为 0。SQLite 仍为上行四笔和一个会话。未重新放宽校验，不能将历史 HTTPS-1 计为本轮成功 |

主工程 EditMode 11/11、PlayMode 2/2。按 AdProbe-1 口径，工作区与 E/W/T 的 220 个源码文件摘要为 `7c9cb338fe9bdc5ace3665edd278201e1756376a807252fe3f8a5c7b607f7e20`。小游戏均用相应测试 AppID，模拟商业渠道，云档和 Order Lab 指向 HTTPS 回环 49690。导出校验与 Player 匹配，扣除分包的主目录 W 1,246,749 B、T 853,486 B。未验证真机包体或内存。测试结束后已关闭回环服务并删除临时私钥。

## AdProbe-1 平台广告缺配置保护

2026-12-26。Unity 2022.3.62f3，开发包使用 [ORBIT_AD_MODE=probe](PlatformVerification.md#平台广告开发包)，不设置 BFF 端口。平台提供者和游戏实际运行，广告位留空，支付、验单和云档保持模拟。不能据此推断广告填充、完整播放、奖励结算或平台收入上报成功。

[配置](Assets/Game/Editor/OrbitMergeSceneBuilder.cs) → [ToolingCore 生成选择](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/TransactionalPlanExecutor.cs) → [注册设置](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) → [主界面请求](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs)。初次微信导出虽记录 probe，生成文件仍选模拟，已排除此包。改为直接根据指定模式选择提供者，生成后校验目标 ID，缺失则停止。离线 verify_all.sh 通过，.NET 195/195，含空配置、单格式、点位覆盖、平台切换和模拟支付保留。

| 平台 | 操作与预期 | 证据 |
| --- | --- | --- |
| W Stable 2.01.2510280 | Reload This Project，画布外聚焦，Loaded 后第一触 Watch Rewarded Ad，应拒绝。Grant Consent 后连点两次，空广告位不得发奖。撤回后 Samples → Systems → Runtime and debug → Boot 查看提供者，再进 Ad Lab | 未切后台，首触 consent_required，授权后 not_ready，金币保持 880，免广告权益已持有，撤回后恢复 Grant Consent。Boot 第 4/13 项 Prod hcgf.ads.wechat，Ad Lab 显示 Requires development ad simulation。主目录扣除分包 1,246,715 B，wasmcode 7,686,296 B，数据 7,995,499 B |
| T 4.5.6 | 加载后首触 Watch Rewarded Ad，授权后重复两次，额外点 Show Interstitial，再撤回授权并查 Boot 和 Ad Lab | 首触 consent_required，连续两次激励后 not_ready，金币保持 380。已有免广告权益，插屏返回 policy_suppressed，不能据此判断插屏广告位可用。Boot 第 4/13 项 Prod hcgf.ads.douyin，Ad Lab 拒绝模拟，已恢复 Grant Consent。主目录扣除分包 853,733 B，wasmcode 64,742,393 B，数据 7,982,529 B |
| W/T 导出前检查 | 将 ORBIT_AD_MODE 设为 platform，清空两个平台的测试广告位变量并运行 ConfigureDevelopmentPlayer，应在写入前终止 | 两端均以 InvalidDataException 中止，分别指出缺失 ORBIT_WECHAT_REWARDED_UNIT 和 ORBIT_DOUYIN_REWARDED_UNIT，场景与生成的提供者选择文件 SHA-256 均未变化 |
| E/G | run_unity_tests.sh 分别运行 sample、edit、play，默认模拟广告，联调本机 BFF | 样本 42/42，三阶段恢复 3/3，最后账本一笔、7 枚宝石、2 个会话。主工程 EditMode 11/11、PlayMode 2/2 |

两个平台均使用测试 AppID，导出物与 Player 比对通过。抖音首次构建副本有两份微信适配器旧文件，补齐后重建再实测。工作区和 E/W/T 隔离副本的 220 个 C# 文件摘要均为 `8c6999442d4cc9e4eb573795ae097bcb3aa98032847acdf1e40cec424a689b12`。口径为样本 Assets/Game、framework 的 Kernel、Contracts、Runtime、Modules、Tools/ToolingCore、online、monetization、两端适配器的 Runtime，排除 Bootstrap/Generated 和 *.g.cs，按相对路径排序，每行以路径、NUL、文件 SHA-256 小写十六进制和 LF 拼接后取 SHA-256。未包含场景、SDK、程序集设置等差异项，此摘要仅说明所列源码一致。

## AdGuard-1 广告展示去重

2026-12-26。运行 `dotnet run --project Tools/DotNet/Tests/HCGF.PlatformStudio.Tests -c Release`。[测试入口](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/AdBridgeTests.cs) 编译并调用两端实际桥接类，通过[模拟 SDK](../../Tools/DotNet/HCGF.BridgeCompileStubs/BridgeCompileStubs.cs) 注入回调。套件修复前 10 通过、3 失败，修复后 13/13。以下数字为调用次数。

| 桥接入口 | 注入与预期 | 离线证据 |
| --- | --- | --- |
| WeChatRewarded | Show 失败回调两次，Load 成功回调两次，只能重试一次。取消后加载完成不得重试。关闭参数为空、提前关闭或错误不得返回成功 | Load 2 → 1，Show 3 → 2。另验点位映射、缺配置不创建、完整关闭成功及解绑 |
| WeChatInterstitial | 首次 Show 失败，Load 连续成功两次，只重试一次，关闭后销毁 | Show 3 → 2，解绑及销毁通过 |
| DouyinInterstitial | 一次 Load 连续收到两次 OnLoad，只展示一次，关闭后销毁 | Show 2 → 1，解绑及销毁通过 |
| DouyinRewarded | 预取消不创建，错误后完成不得成功，提前关闭与完整关闭分开判断 | 修复前后均通过，Show 1，回调已解绑 |

同轮回归通过。verify_all.sh 的 .NET 194/194，Go BFF -race、基线与 CLI 检查通过。Unity 2022.3.62f3 隔离样本 PlayMode 42/42，另跑三阶段 BFF 恢复 3/3，操作数、宝石数、会话数从 1/7/1 变为 1/7/2 并保持。主工程 EditMode 11/11、PlayMode 2/2。此组 Unity 检查未调用平台广告 SDK。

样本内 Ad Lab 仍用开发模拟。该回归未经过平台广告服务器，未验证真实填充、点击、结算或实际播放次数。待取得两端测试广告位后按[渠道与真机复验](#渠道与真机复验)执行。

## Scope-1 账号绑定与空档保护

2026-12-26。[客户端协议与迁移](../../Docs/modules/save-and-data.md) · [登录](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) · [云档](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs) · [故障用例](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) · [Go 测试](../../Server/hcgf-bff/internal/httpapi/router_test.go)

| 场景 | 操作与判据 | 证据 |
| --- | --- | --- |
| 登录、取消、401 重试 | Bff_RejectsUnboundSessionBeforeDataAccess、Bff_CancelledLoginCannotSeedCache、Bff_RefreshRejectsForeignOwner。注入缺字段、类型错误、其他账号、迟到响应，禁止缓存、访问存档及跨账号重发 | 模拟传输，修复前 46 通过 3 失败，修复后 49/49 |
| 回执校验 | Bff_CloudDocumentsRequireMatchingOwnerBucketAndVersion 对读、写、409 注入错账号、错桶、非整数版本及无效载荷类型，写入另验版本跳变和回显不一致 | 模拟传输，修复前 49 通过 1 失败，修复后 50/50。仅校验协议，业务层仍需校验解码结果 |
| SQLite 故障 | TestStorageErrorsNeverReportEmptyWalletOrState 在独立临时库改名云档表，读 ColdArchive，恢复表再读 | Go httptest + SQLite，修复前错误返回 200 空档，修复后 503 storage_unavailable，恢复后 200 |
| 空桶 409 | TestEmptyBucketConflictIncludesOwner 对不存在的 ColdArchive 用期望版本 2 写入 | Go httptest + SQLite，修复前 remote.scopeId 为空，修复后返回当前账号、ColdArchive 和版本 0。以上两项 go test -race 通过 |

### Scope-1 三端构建与运行

2026-12-26，Unity 2022.3.62f3，分支 codex/samples-runtime-validation。工作区及三份隔离副本按路径排序，每个文件以“相对路径 + NUL + 文件 SHA-256 小写十六进制 + LF”串联再取 SHA-256，均为 `0fc90288c0e5ad3dc6b88147b628ca7343e72e314285bb8b6b0f3ce9ab4f2c64`。覆盖 Assets/Game、framework 的 Kernel、Contracts、Runtime、Modules、online 与 monetization 的 Runtime 共 201 个 C# 文件，跳过 Bootstrap/Generated 与 .g.cs。未涵盖所有平台配置、资源、SDK 与工具。E 使用隔离 HTTP，W/T 使用同一台机器的开发 HTTPS 端口 49690，测试身份由样本指定。

| 范围 | 操作与标准 | 结果 |
| --- | --- | --- |
| E+G | [LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs) 空 ColdArchive 期望版本 2 → 409 空档 → 期望版本 0 重试 → 读回 v1；HotProgress 独立从 0 开始 | 样本 42/42，补发 3/3，宿主 Edit 11/11、Play 2/2。verify_all 的 .NET 190 项及 Go race 通过。Doctor 仍提示广告和内购仅有开发模拟。临时日志 /tmp/orbit-auth-owner-{gates,unity}.log |
| 构建 | 各自测试 AppID 和导出文件逐一核对 | W 主目录 1,246,749 B、WASM 7,689,025 B、数据 7,988,525 B。T 主目录 853,486 B、WASM 64,319,435 B、数据 7,911,203 B。主目录均不含分包。T 的 appConfig 正确，模拟器 launchInfo 仍为另一标识 |
| W+G 登录刷新 | Reload This Project，Loaded 后首点 Cloud Sync CAS → v1。只在一次性 SQLite 库将唯一会话创建时间调早 25 小时，再点一次 | 控制台 POST /v1/save 401，自动重登并显示 Cloud synced v2，SQLite 仅一条有效会话，HotProgress v2 长 104。模拟过期时间，实际请求。IDE 提示已有网络校验关闭配置，未更改，不代表正式 TLS 验收 |
| W+G 冲突 | Live Ops → Save Lab → Race 连续四步 | A v1、B 409 Retry blocked、合并、Verified v2，三徽章，Hot v0。SQLite 独立作用域 ColdArchive v2 为 Bw== |
| W+G 恢复 | 再次重载，首点 Live Ops → Save Lab → Restore Board。临时改名该次隔离库的云档表后再读，恢复表名再试 | Board matches v2 → GET /v1/save 503，Restore: network_unavailable → Board matches v2。两条存档均保留。两次冷启动首操作均成功，无 Home。属同盘校验，未覆盖空设备恢复 |
| T 保持校验 | 首点 Cloud Sync CAS，检查拒绝路径与服务器状态 | HTTPS /v1/auth/session 报 21100 url not in domain list，HUD network_unavailable，SQLite 未新增会话或写入。未将 HTTPS-1 的成功记录计为本版通过 |

## Worker-1 微信开发者工具对照

2026-12-26，微信开发者工具 Stable 2.01.2510280，基础库 3.18.1。沿用 Forge-2 微信测试 AppID 和模拟器。[复验步骤](PlatformVerification.md#微信-worker-异常对照) · [对照生成](../../Tools/Verification/WeChat/input-copy.cjs) · [原生画布](../../Tools/Verification/WeChat/native-worker.js)

| 工程与入口 | 预期 | 实际 |
| --- | --- | --- |
| 原生对照，导入后不触摸 | 未创建 worker，仅输出 ready | 蓝色，8 条消息，0 错误，2 警告 |
| 同一工程点一次画布 | 仅调用 createWorker 和消息接口，不调用网络或文件 API。收到 pong 变绿 | 绿屏，start → pong。19 条消息，1 错误，10 警告。出现 getNetworkType、getPermissionBytes、getABTestConfig、readFile 不支持和 `[worker] Uncaught (in promise) Error: not support` |
| 比较两组错误的第一帧 | 点击各自的 index.js:5，检查 sourceURL 与实际位置 | 两组均为 `ide:///extensions/worker/implement/index.js` 第 5 行第 376976 列。控制组加载 workers/echo.js，Unity 包加载 workers/response/index.js |

该版本 IDE 在无框架、无 Unity、无插件的最小 worker 上即可触发同一错误。将此签名归入模拟器兼容性跟踪，保留原始日志，不据此忽略其他异常。仅证明消息往返，未证明真机或插件文件写入成功。WX.ReportGameStart 是另一条插件提示，不属于本次对照。未开启 CLI 服务端口。已关闭临时工程，回到 OrbitWeChat。

校验器新增拦截去掉注释的诊断日志。两项新增测试均先失败，修复后 Node 15/15。复查 Forge-2 原始导出，WASM 7,690,771 B、数据 7,988,836 B 与 Player 匹配，主目录扣除分包 1,246,993 B。

## Forge-1 综合参考游戏

2026-12-26，Unity 2022.3.62f3。Samples → Play Forge Expedition。[三关步骤](README.md#forge-expedition-综合示例) · [规则](Assets/Game/Core/ForgeRound.cs) · [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) · [用例、存档、Presenter、View](Assets/Game/Features/Expedition/) · [PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Expedition.cs)

E 隔离副本与工作区 Assets/Game 下 69 个文件的路径与内容摘要为 `670619e68e1fee277f1675a8d776b5d5f3944dc63699add4c87765dc9f886ef4`。不含 Bootstrap/Generated、.meta、.asmdef、.unity、.g.cs，不能代表平台配置或整个仓库。日志 /tmp/orbit-forge2.log 与 /tmp/orbit-gates-forge.log 仅在当前机器临时留存。

| 能力 | 操作、判据与代码 | 实际证据 |
| --- | --- | --- |
| 大厅、战斗、体力 | ExpeditionPresenter.Press → ExpeditionUseCase.Start / Move。第一关 Charge、Fire 后返回大厅，再进不得重复扣体力，续战三关后不能立即开第四局 | E 的 Expedition_Suspend_Settle_Upgrade_AndDailyChest 通过。首轮误将 2 能量当作足够释放 Fire，实得 0 金币。修正打法，保留 20 金币断言 |
| 结算、商店、每日活动 | Commit 共批写入背包与进度，Upgrade 兑换护甲，Claim 当日两胜可领一次。首关 +20，购买 -20，次关 +40，宝箱 +50，末关 +60 | E 逐项断言余额、护甲和重复提交无收益，净增 150。仅本地免费币 |
| 恢复与空间不足 | ExpeditionProgress.Deserialize。关中重建服务，令最终一击写入 CapacityExceeded，余额应为 0，再试并重载为 20。失败两次耗尽体力，59999 ms 拒绝，60000 ms 允许 | E 的 Expedition_Reload_Rollback_AndOfflineStamina 通过。内存双槽与 ManualClock 注入，不代表真实设备磁盘或账号云恢复 |
| 激励 | ExpeditionPresenter.WatchAsync → 主界面 WatchRewardedDoubleCoinsAsync。拒绝不得发币，同意并完成应 +200 | Forge-2 的 W、T 拒绝和模拟成功均已测。真实广告仍需平台广告位、授权与真机回调 |
| 工程回归 | verify_all 与隔离 sample，包括独立 Go 服务重启补发 | 离线门禁 186 项 .NET 通过，Go race 通过（含缓存）。E 42/42，另 3/3 补发阶段 G 的操作数、宝石、会话为 1/7/1 → 1/7/2 → 1/7/2。远征结算本身不请求 G |

### Forge-2 双端回归与余额修复

2026-12-26，Unity 2022.3.62f3，沿用 Forge-1 的 69 文件口径，工作区、E、W、T 均为 `2e9223e748f7bc765e58a66b38e6c0ab65918fb533613d75238ac925a0405f60`。平台分别走各自开发构建与测试 AppID，均已核对。主目录扣除分包 W 1,246,993 B、T 853,486 B。T 的 wasmcode 64,405,004 B，未验证上传压缩、真机包体及内存。两端未启用开发 BFF 端口，不能用本次客户端结果代替 HTTPS-1 的联调或正式网络验收。

| 项目 | 操作与预期 | 结果 |
| --- | --- | --- |
| W 发现问题 | Forge-1 从 430 打完三关，含一级护甲和一次宝箱，返回主界面 | 远征 580，主界面仍为 430。重新加载读出 580。修复为 ExpeditionPresenter.Press 在免费币变化时经组合根调用 OrbitMergeUseCase.RefreshWallet，保留原局 |
| E 回归 | Expedition_Suspend_Settle_Upgrade_AndDailyChest 校验两种返回，分别净增 150 和再升级后净增 130 | 42/42，另 G 补发 3/3，宿主 EditMode 11/11、PlayMode 2/2，verify_all 通过。临时日志 /tmp/orbit-forge3.log、/tmp/orbit-gates-forge3.log |
| W 冷启 | Reload This Project → Loaded，在游戏区域外聚焦 IDE，再首次点击 Samples。不切后台 | 修复版 1/1 直接进入。上一版激活窗口时 Samples 中心从 y=220 移至 202，原坐标未打开，重新定位后成功。不能推断所有冷启场景已修复 |
| W 跨版本 | 继续第二轮，首关中途离开再进，升级一次，重复点当日已领宝箱，三胜后再开 | 初始 580、护甲 1、体力 3、3 胜；最终 680、护甲 2、体力 0、6 胜，Resting。主界面 680。控制台仍有 worker 的 not support（index.js:5，后续见 Worker-1），另有插件 WX.ReportGameStart 开发提示 |
| T 新进度 | 同一三关序列，首关离开再进，升级一次，领取宝箱两次，耗尽体力再开 | 30 → 180，3 胜、护甲 1、体力 0、宝箱已领，Resting。主界面 180 |
| W、T 模拟激励 | 先在未同意时点 Video，再由主页 Grant Consent 进入远征点 Video，返回撤回 | 两端先 Unavailable，主页 consent_required，无收益。开发模拟分别 680 → 880、180 → 380，主页均已同步并恢复 Consent False。未请求真实广告 |

## Menu-1 示例大厅

2026-12-26，Unity 2022.3.62f3。点标题左侧 Samples，选择分类和示例。[操作](README.md#samples-示例大厅) · [目录](Assets/Game/Features/SampleMenu/SampleCatalog.cs) · [弹窗](Assets/Game/Features/SampleMenu/SampleMenuPresenter.cs) · [视图](Assets/Game/Features/SampleMenu/SampleMenuView.cs) · [场景测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs)。

| 项目 | 操作与判定 | 结果 |
| --- | --- | --- |
| 编译边界 | 组合根不应依赖字体实现 | 首轮 CS0012，视图改用自身程序集的默认 TMP 字体，未改 Bootstrap.asmdef |
| E 射线命中 | 打开 Samples → 选择页签，按钮中心的最上层命中必须是目标按钮 | 首轮场景测试 39/40。同帧打开并关闭、再开后立即点击 SamplesTab0 命中下层 BtnMode。改为等待弹窗及切页各渲染一帧后再点，保留射线断言。未验证同帧连续合成输入 |
| E 导航 | SamplesMenu_CachedPopup_AllRoutes_AndPausedRound 遍历五类，验证源码文件存在、标题与路径无 TMP 溢出、点选后关闭弹窗 | 40/40。33 行覆盖全部 25 个 BoardMode，含重复目标。Slide 从 Trail 再进。导航覆盖不代表每项功能均在本轮完整验收 |
| E 返回和状态 | 首次打开用系统返回，再开验证同一缓存视图。三连棋下 X 并重选当前页，Beacon 打开大厅后关闭，最后返回合成 | 保留 X，Beacon 显示 Paused，手动 Resume 后继续。合成统计与进入前一致。补发三阶段 3/3，宿主 EditMode 11/11、PlayMode 2/2，全量离线门禁通过 |

### Menu-1 小游戏实测

两端均重新构建 IL2CPP 开发包，未设置 ORBIT_BFF_PORT，沿用已有测试存档。各自测试 AppID、WASM 与 data 分包和原始 Player 一致。比对 E、W、T 的 Assets/Game 下 65 个共同输入文件，含脚本、测试、运行时表与资源，内容一致。排除场景、asmdef、meta、Bootstrap/Generated、*.g.cs。该比对不含平台设置或所有框架包，不能代替发版基线。

| 开发工具 | 主目录字节（不含分包） | WASM / data 字节 | WASM 文件 SHA-256 |
| --- | ---: | --- | --- |
| W Stable 2.01.2510280 | 1246867 | 7681387（br） / 7981464 | `61e8404818092223335995fc929730cfa180f93684b1c408edc5d853b697f318` |
| T iPhone 15 Pro 模拟器 | 853360 | 64372074 / 7904489 | `7f2b062f39761d1893a364e59db2165157d3619c12e3ed8ffb86f325b1a3b6bb` |

| 操作 | W、T 实际结果 |
| --- | --- |
| 首次点击 | W 两次 Reload This Project，Loaded 后首点 Samples 均打开大厅。再普通编译一次，首点 Live Ops 成功。三轮均未切后台。控制台仍有 worker not support。此前原生画布丢触原因未确定，真机待验。T 自动加载新包后第一次点 Samples 打开大厅 |
| Puzzles → Line Duel | 两端都下 1 后重选当前玩法，X 保留。下 2、3 显示 You win!，New Round 后下 0、1、3 显示 AI wins.。T 记录 vibrateShort:ok，仅证明回调 |
| Arcade → Beacon | 两端进入后立即开大厅，关闭后均为 Hits 0/8、Lives 3、Paused。点 Resume 再操作 |
| Systems → Runtime and debug → Modules | 两端 Modules 13、Off 0、Ad gate Ready。此时 Consent False，Ready 不能当作激励可用 |
| Store → Live Ops，Online → Accounts → A | 两端切到本地会话均为 A Epoch 2。W 运营页显示 Quest 4/2、XP 1050、Event 21，重编译后相同。T 显示 Quest 4/2、XP 400、Event 8。历史档数值不同，单次结算增量由 E 新档验证 |
| Puzzles → Orbit Merge，Watch Rewarded Ad，再 Store → Ads → Deny → Watch | 两端主界面 consent_required，Ad Lab 显示 consent_required、Coins 0、Events 0。W 合成盘仍为 105 分、430 金币，T 为 30 分、30 金币。广告为模拟，未请求真实广告或支付 |

## HTTPS-1 本机联调与首触

2026-12-26，Unity 2022.3.62f3。W、T 用同一轮源码、各自测试 AppID 和 [本机 HTTPS 配置](README.md#本机-https-联调)，端口 54891。下面的 SHA-256 标识具体产物，不代表全量统一验收。主包按文件字节估算，不含分包，真机体积和峰值内存待测。

| 构建 | 主包字节 | WASM 文件字节 | WASM SHA-256 |
| --- | ---: | ---: | --- |
| W Stable 2.01.2510280 | 1246864 | 7665140（br） | `b00902de39a900b772cd35e5fd6620db010a2bff2c8b07b9a18a153ca5ba4eb2` |
| T 运行库 4.27.0.1 | 853357 | 64254546 | `0e0746b169991384e055676ec301aa8d4a7a25e3fbf7d96e6bc3f23556f1c44d` |

[客户端装配](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) · [订单演练](Assets/Game/Bootstrap/OrderLab.cs) · [Go 入口](../../Server/hcgf-bff/cmd/hcgf-bff/main.go)。G 是真实本机进程和 SQLite，身份为开发凭据，收据和广告为模拟。以下 T 成功项仅在经许可临时关闭该测试项目域名校验期间成立。结束后已恢复、重新编译并复现拒绝，未安装根证书。正式域名、受信证书、平台登录和真实支付仍待验。

| 平台与入口 | 操作和预期 | 实际证据 |
| --- | --- | --- |
| G 独立探针 | 默认信任应拒绝自签证书，单进程指定测试 CA 后检查健康、会话、预下单、冲突及查询 | 默认拒绝。指定 CA 后健康和会话均 200，同键两次 200，竞争请求 409，查询 200。下列订单统计排除 orbit_tls_probe |
| T 开启校验 | Live Ops → Debug Lab → Order Lab → Reserve Pack，失败不得发奖 | 开始和恢复后均在 /v1/auth/session 遭 21100 url not in domain list，界面 network_unavailable。此前 HTTP 的协议错误另见旧记录 |
| T+G 同一入口 | Reserve Pack → Poll → Check Wallet，待支付时拦截第二渠道 | WX retry same，TT blocked: order_pending，Waiting for push，0/0 Match。首次鉴权等待较久，超时边界待验 |
| T+G 模拟验单 | Catalog → Bundle → Check Wallet → DropAck → Recover 两次，预期漏确认可补且不重发 | 2000/50 Ack1 → lab_ack_lost 2000/550 Pending1 Ack2 → Pending0 Ack3，余额匹配。SQLite starter_pack、gems_500 各一条 PAID |
| T+G 混合奖励 | Mixed 中断后重复两次，再以 Resume Grant 中断，连续重编译两次 | Mixed 从 Remote7 Stars0 到 7/4，重启演练从 7/0 到 Auto: Recovered 7/4，再到 Already applied。两作用域各 7，bonus、resume_v1 各一条权威奖励 |
| T+G 云档 | Back to Merge → Cloud Sync CAS → 重编译 → Live Ops → Save Lab → Restore Board，预期读回同一棋盘 | Cloud synced v1，Board matches v1，HotProgress v1 的 Base64 长 104。未证明换机或空档恢复 |
| T+G 配置 | Live Ops → Config Lab → BFF 503 → Fetch，失败保留旧值，成功切换版本 | Drop2 保留，随后 Drop6、go-6、BFF applied |
| W+G 诊断副本 | 首触成功后进入 Order Lab → Reserve Pack，核对跨渠道冲突 | 收到 409。W、T 合计两条 wechat_midas/no_ads_pack PENDING，未发生真实扣款 |
| E 隔离工程 | run_unity_tests.sh 分别跑 sample、edit、play | 样本 38/38，补发 3/3，宿主 Edit 11、Play 2 通过。E 联调走 HTTP。verify_all.sh 和 Go TLS 测试通过 |

**W 首触未通过。** 重载项目或普通编译后等 Loaded，首次点击 Live Ops 应直接打开活动页，全程不按 Home。完整[诊断副本](../../Tools/Verification/WeChat/input-copy.cjs)前两轮 down/up 为 1/1，show/hide 为 1/0。第三轮在 Platform ready 附近点击后仍为 0/0，再点进入。原包重载和普通编译均出现停留在棋盘的情况，改点 Memory 也未切换。只记录 start/end 的临时副本在控制台收起和展开两轮，点击后消息数分别保持 339 和 445，未见回调。证据不足以定位为 Unity、平台或模拟器焦点问题。临时脚本已移除，game.js 与导出文件逐字节一致。复验须分别记录原包首触、诊断副本事件和真机结果，重试成功不计首触通过。

### W 原生画布对照

2026-12-26，沿用 HTTPS-1 临时测试项目，基础库 3.18.1、iPhone 12/13 (Pro)。用 wx.createCanvas 画出触摸及显示计数，未启动 Unity、框架或业务代码。操作方式见[原生对照](PlatformVerification.md#微信首触与弹窗诊断)。普通编译曾仍显示旧 Unity 内容，因此仅采信重载后可见 Native canvas 的轮次。

| 条件 | 观察 |
| --- | --- |
| 保留原 game.json | 首触 Live Ops 同坐标、画布中部点击、拖拽、75% 改 100% 后再点均为 Down 0 Up 0，Hide 0 Show 1 |
| 恢复 75% 后 Home → 1001 | Hide 1 Show 2，同位置点击后背景变绿，Down 1 Up 1。再编译首触仍为 0/0 |
| game.json 仅声明竖屏 | 重载后首触仍为 0/0，分离模拟器窗口也未改善。结束时已恢复内嵌窗口、原 game.js 和 game.json，cmp 一致，重新加载看到合成棋盘，首次点击 Line Duel 仍未进入 |

该现象能脱离 Unity、插件初始化和游戏逻辑复现。尚不能区分本机自动化输入与开发工具行为，也不能推断真机表现。测试时沿用临时目录，未删除未加载的 SDK 文件。后续将同一对照方法封装为仅生成三个文件的 `--native` 模式，Node 测试由 12 通过、1 失败变为 13/13。

## Duel-1 三连棋拆分回归

2026-12-26，Unity 2022.3.62f3。[操作与代码分层](README.md#三连棋与-utility-ai) · [隔离测试](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs)。先在拆分前加入胜利回归，再将落子、状态与棋格显示迁到 Features/Duel。两轮 SampleFlagship 均 39/39 通过。拆分后另验补发 3/3、宿主 EditMode 11/11 和 PlayMode 2/2，verify_all.sh 通过（含 .NET 186 项，Go 竞态测试命中缓存）。测试用 EventSystem.RaycastAll 检查按钮中心命中，随后调用指针点击处理器，不覆盖宿主原生触摸投递。

拆分后局部源码指纹为 `79211e22977c780aa4170aeabf22f8f18254d6e774e7bc4a00068b398f0b8be7`。这条命令只适用于该历史版本的 Assets/Game 目录，保留当时的原路径。当前测试已拆分，见[用例索引](Verification/PlayMode.md)。范围限以下文件，不包括包依赖、平台配置和构建产物。

```sh
shasum -a 256 Core/LineDuel.cs Features/Duel/Contracts/DuelContracts.cs \
  Features/Duel/{DuelUseCase,DuelPresenter}.cs \
  Features/OrbitMerge/OrbitMerge{UseCase,HudPresenter,HudViewBehaviour}.cs \
  Bootstrap/OrbitMergeLifetimeScope.cs Tests/PlayMode/OrbitMergePlayModeTests.cs | shasum -a 256
```

| 测试 | 验收结果 |
| --- | --- |
| Duel_WinOnce_Restart_AndReturn_ThroughHud | Line Duel → 1、2、3，AI 下 5、0，玩家胜。16 格锁定。New Round 后空位可点击，Merge 返回后状态栏与进入前相同。Live Ops 显示 Quest 1/2 和 XP 50，空局进出后任务仍为 1/2 |
| Duel_BlocksLine_ThenWinsAcrossDiagonal | 非法位置和占用格不消耗步数。AI 拦截、沿斜线获胜后拒绝落子 |
| StandaloneFlagshipScene_EndToEnd_RealButtons_RoslynBootstrap_And_DiskPersistence | 0、1、3 触发 AI wins，未落子格禁用，重开后可操作，退出不增加合成金币 |
| W、T | 旧版胜负记录保留。拆分后的两端 IL2CPP 胜负、重开与重选见 [Menu-1](#menu-1-小游戏实测) |

## Reserve Pack 跨渠道预下单

2026-12-26。Live Ops → Debug Lab → Order Lab → Reserve Pack，等结果后重复，再点 Poll 和 Check Wallet。[样本步骤](README.md#order-lab-验单与补单) · [客户端](Assets/Game/Bootstrap/OrderLab.cs) · [网关](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs) · [SQLite 事务](../../Server/hcgf-bff/internal/store/sqlite_store.go) · [接口契约](../../Server/hcgf-bff/api/openapi.yaml)。

预期同一账户、同一权益的微信请求同键重试复用原单，另一渠道的新请求返回 409 order_pending。等待服务端确认期间无奖励。界面 Pending 是客户端待补单数，直接预下单产生的服务端 PENDING 记录要用 Poll 或查库确认。

| 环境 | 实际证据 |
| --- | --- |
| Go | [并发与重启测试](../../Server/hcgf-bff/internal/httpapi/router_test.go) 修复前并发返回两个 200，修复后 TestPrecreateReservation 和 TestPrecreateReservationRestart 带竞态检测各跑 20 轮通过。覆盖异账户、消耗品、重复确认、取消、退款后再购和重启找回原单。 |
| .NET | 旧网关接收已支付订单并丢失冲突原因，新增断言后 44/46。修复后 46/46。全量门禁首次 Roslyn 内部 MissingMethodException，禁用共享编译后全量重跑通过。 |
| E+G | 独立样本 37/37。LocalGoBff_OrderLab_ReceiptBinding_AndLostAck 两次 Reserve Pack 均返回 WX retry same. TT blocked: order_pending，Poll 无奖励，原 2000/550 与 Ack 3 不变。宿主 EditMode 11/11、PlayMode 2/2，三次独立履约恢复各通过。 |
| W+G | 主目录扣除分包 1,246,864 字节。首次 Live Ops 未响应，Home 后经 1001 返回才恢复。两次 Reserve Pack 均显示同键复用及另一渠道被拒。Poll 显示 Waiting for push. No grant.，Check Wallet 显示 Server 0/0 Match。新 SQLite 库从空库变为 1 个会话、1 张 wechat_midas 的 no_ads_pack 待支付订单、0 个钱包、0 个权益。 |
| T | 主目录扣除分包 853,357 字节，SDK Test 与项目 AppID 匹配。Reserve Pack 的 POST /v1/auth/session 被开发工具拒绝，21100 仅支持 HTTPS。显示 Reserve: network_unavailable，库仍为 1/1/0/0。失败处理通过，联调成功路径未通过。 |

渠道名为开发测试参数，未发起真实平台支付。并发验证来自 Go 的两个 HTTP 请求。微信客户端按顺序发送两种渠道请求，未证明两台真机并发。缺少可信取消或对账时，未支付订单可能长期阻塞新购，详见[恢复要求](../../Docs/modules/monetization-sdk.md#family-b-跨渠道预下单)。

## 免广告包重复购买与取消

2026-12-26。[操作说明](README.md#免广告包与重复点击) · [业务入口](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) · [按钮复用](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) · [渠道入口](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs)。

- 复现。W 旧包在已有免广告权益时再次发放 100 模拟钻石。E 的 StandaloneFlagshipScene 测试加入第二次直接请求后 36/37，期望 already_owned，实际原因为空。修复后预期首次发放 100，重复请求被拒绝，重载仍禁用商品，Live Ops 仍可进入 Save Lab。
- [商业化测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 在直接传入已取消令牌时从 45/46 到 46/46。验证没有渠道 SKU、没有订单、没有发奖。全量门禁中 WindowCloseDoesNotCancelCommercialTransaction 仍通过，交易中途关闭窗口不阻断结算。Go 的 TestRefundIdentityAndRepurchase 覆盖两张历史订单先后退款，仅最后一笔撤销权益。
- E 新版 37/37。第二次请求被拒绝，余额只增加一次，重载后商品禁用，切到 Live Ops 恢复 Save Lab 入口。宿主 11+2 通过。G 履约恢复另跑三阶段，发放次数、余额、会话依次为 1/7/1、1/7/2、1/7/2。
- W 新版主目录扣除分包 1,246,864 字节。读取原来的 105 分、430 金币、200 模拟钻石，按钮显示 No-Ads Owned，重复点按后余额不变。Live Ops → Save Lab → Host Slots 从 4 到 5 verified。一次快速返回未切页，重新聚焦模拟器后经 Live Ops 返回主页，再点已拥有入口仍为 200。控制台仍有一条错误，未认定无错误启动。
- T 新版主目录扣除分包 853,357 字节。SDK Test 与项目 AppID 匹配，模拟渠道和模拟网关。初始 30 分、30 金币、0 钻石，NoAds False。连续点击三次 Buy No-Ads Pack 后仅增加 100 钻石，NoAds True。Compile 后显示 No-Ads Owned，再点后进 Save Lab，Host Slots 4 → 5 verified，返回主页再点仍为 100 钻石，分数及金币不变。
- 本项只限制本地已知权益的再次下单，不调整历史余额。跨设备的并发购买资格和真实支付仍待验。

## Host Slots 平台双槽读写

2026-12-26，进入 Live Ops，确认标题已切换再点 Save Lab → [Host Slots](README.md#host-slots-平台双槽读写)。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注入当前平台存储，[CheckHost](Assets/Game/Bootstrap/SaveLab.cs) 在专用账户上重建模型核对序号和值。空槽连写三次，保留本地数据重新加载，再点一次应从 3 到 4。已有数据则从上次序号继续。

| 环境 | 实际结果 |
| --- | --- |
| E | SaveLab PlayMode 包含读回和隔离检查，样本 37/37，宿主 EditMode 11/11、PlayMode 2/2。另跑 G 履约恢复三阶段各 1/1，Host Slots 本身不联网。 |
| W | 首次 0 → 1 verified，Free 10228 KiB。2 → 3 后 Reload This Project，再次 3 → 4 verified，Free 10227 KiB。返回主棋盘 105 分、430 金币、200 模拟钻石。首次进入前误点主页模拟购买，钻石从 100 增至 200，无真实交易。 |
| T | 首次 0 → 1，继续到 2 → 3，Compile 后 3 → 4 verified。PlayerPrefs 未提供容量，Free unknown。返回主棋盘 30 分、30 金币、0 钻石。项目和 SDK Test 的 AppID 匹配，模拟器 launchInfo 仍不同。 |

[平台存储](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs) 预检键名与 Base64 长度，写后读回不符时保留待确认帧。[Engine 测试](../../Tools/DotNet/Tests/HCGF.Engine.Tests/Program.cs) 28/28，Platform_MiniGame_EncodedQuotaAndSilentLoss 模拟差 1 字节、刚好足够、超限、静默丢写及重试。微信导出校验 12/12。两端开发包剔除分包的目录大小分别为 1,246,864 和 853,357 字节。微信导出配置 maxStorage 8 MiB，releaseMemorySize 1 MiB，监控开启，建议弹窗关闭。目录大小、缓存配置和同步存储报告分别计量，真机首包、总存储、内存及断电持久化仍待实测。

## 微信优化建议弹窗对照

2026-12-26，微信 Stable 2.01.2510280。[导出设置](../../Tools/Verification/WeChat/OrbitWX.cs) 使用 SDK 的 showMonitorSuggestModal。[校验器](../../Tools/Verification/WeChat/check-export.cjs) 要求 enableMonitor 保持开启，默认不弹窗，对照模式见[诊断说明](PlatformVerification.md#微信首触与弹窗诊断)。

- 开启时，Slide 版关闭弹窗后未能点击 Live Ops，切到 Home 再以 1001 返回才恢复，详见下节。
- 关闭时，用 SDK DoExport(false) 重打同一份 Player。递归比较两份 minigame 只有 unity-namespace.js 的 showSuggestModal 从 true 改为 false。WASM 7,679,130 B，数据 7,969,456 B，两个分包均与 Unity 原始产物匹配。10:16:07.999 启动，首触进入 Live Ops 并返回。10:17:08.006 控制台出现监测报告与 ReportGameStart 提示，没有优化建议弹窗。点击 Live Ops → Trail → Slide，四步通关并回到 Merge，未使用 Home 恢复。
- 随后完整编译微信包并验证相同监测配置。校验器初始 9 项通过，新增弹窗和停用监测反例先失败后通过。进一步增加缓存上限与清理目标反例，最终 12/12。此对照规避开发期遮挡，未证明原生焦点问题已修复，也未解决 worker、WebGL texImage3D 警告或 WX.ReportGameStart 提示。

## Slide 数字滑块与单场景替换

2026-12-26。[Live Ops → Trail → Slide](README.md#slide-数字滑块与单场景替换)。[TrailStage.SlideAsync](Assets/Game/Bootstrap/TrailStage.cs) 发起 Single 切换，[TrailMap.OpenSlide](Assets/Game/Bootstrap/TrailMap.cs) 在新场景创建[界面](Assets/Game/Features/OrbitMerge/SlideView.cs)，[规则](Assets/Game/Core/SlideRound.cs) 只允许空位相邻格移动。预期第一关来回移动耗尽步数后可撤销，Retry 恢复 4 步，三关按说明通关后可重玩，Merge 返回主场景。

| 环境 | 复现 | 实测 |
| --- | --- | --- |
| E 本地 | [Trail_Slide_Single_RoundTrip](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs)，默认 sample 隔离运行 | 37/37。旧 HUD 和组合根已销毁，原场景令牌取消。场景数与输入系统数均为 1。失败、撤销、重试后分别 4、8、11 步过关，Replay 后 4 步。返回后重新到达 CommercialReady，附加加载显示 Tiles 1/14，卸载后剩 1 个场景 |
| E YooAsset | 设置 HCGF_YOOASSET_SOURCE 和 HCGF_YOOASSET_REMOTE=1，启动脚本的本机资源服务器 | 37/37。同一组操作通过，日志确认 YooAsset。首次主地址 503 后从备用地址下载，另跑 TrailWarm、TrailRepair 各 1/1，仅重取缺失的标记包。返回的 Merge 使用 Build Settings 本地场景 |
| W 本地 | 重载 OrbitWeChat。首关点位置 2、1、2、1，再 Undo、Retry。按说明通关并重玩，点 Merge，再进 Trail 走一步 | Out of moves → 1 move left → 三关 All three solved → Replay 回到 4 步。返回前后首行均 T1/T1/T3/T2，105 分、430 金币、100 付费宝石。附加加载后 Tiles 2/14、Pool 1/3、Refs 1。另次显式 Unload 后 Scenes 0、Pool 0/0、Refs 0 |
| T 本地 | 重新 Compile，执行相同的失败、撤销、重试、通关、重玩和返回路径 | 三关通过，返回前后 T1/T2/T1/T2，30 分、30 金币、0 付费宝石。控制台依次记录 OrbitTrail (Single)、OrbitMergeFlagship (Single)、OrbitTrail (Additive)。走一步后 Tiles 2/14、Pool 1/3、Refs 1，Unload 后均归零 |

W 在首轮已返回主盘后弹出优化建议，关闭后点击 Live Ops 无响应，点击编辑区再回到画布也未恢复。Actions → Home → 1001 后可进入 Trail 和卸载。此为恢复操作，触控问题仍未解决。T 项目配置与测试 ID 一致，先前观察到的模拟器启动标识差异仍待核实。

本轮两端 WASM、数据均与 Unity 产物匹配，排除分包后的主目录 W 1,246,866 B、T 853,357 B。宿主 EditMode 11/11、PlayMode 2/2，verify_all 通过。两组样本测试的 Go BFF 授权发放恢复均通过三次启动。Slide 不涉及网络请求。小游戏未启用可选 Editor 的 YooAsset 模式，未验证真机包体、内存或公网分包。

## Summit 单局补给与多选一

2026-12-26。[Live Ops → Debug Lab → Summit](README.md#summit-登山与机会选择)。[CreateExpedition](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 装配只供本局使用的开发模拟渠道与验单网关。[SupplyAsync](Assets/Game/Features/OrbitMerge/SummitPanel.cs) 在二次点击时重新评估，订单履约与付费余额兑换分开提交。下表广告与商店均为模拟，无真实扣费、广告回调或远端验单。

| 环境 | 操作与预期 | 观察 |
| --- | --- | --- |
| E | [Summit_Routes_Exclusion_Fog_Budget_AndRetry](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs) 初始禁用，切换一次取消广告及拒绝购买，再切换模拟成功。换项不发奖，三条路径分局领取，重复点无效 | PlayMode 36/36。取消或拒付后仍为 3 根，免费、广告和商店分别得到 4、5、6 根。商店补给后按 R、R、F1、R 登顶，高度 17，余绳 1、信号弹 0 |
| .NET | [商机回归](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 使用已取消令牌调用编排器与直接策略，预期取消且无领取、扣费或渠道购买 | 修复前 45/46，修复后含四种直接策略检查 46/46 |
| W | 重载项目后切换 Sim Mode，先取消广告、拒绝购买，再逐局领取并重复点击，商店局登顶后返回 Merge | WeChatMiniGame。Cancelled 和 Rejected 均保留 3 根。三局分别为 4、5、6 根，均显示 Supply already taken。17/15，余绳 1，信号弹 0，返回主盘 105 分 |
| T | Compile 后执行同一路径，另重开一局从免费预选改为广告再确认 | DouyinMiniGame。取消、拒绝后仍为 3 根。分局 4、5、6 根且重复领取被拒。17/15，余绳 1，信号弹 0。换选后 5 根，返回主盘 30 分 |

本轮隔离宿主 EditMode 11/11、PlayMode 2/2，样本另跑 GrantStart、GrantResume、GrantDone 各 1/1，Go BFF 的发放记录与余额三次均为 1 和 7。全量 verify_all 通过。补给本身不走 BFF。

两端导出的 WASM、数据均与对应 Unity Player 逐字节一致。排除分包后 W 主目录 1,246,743 B，T 主目录 853,234 B。T 的未压缩 WASM 为 64,302,607 B，需另验发布包和真机内存。两端项目配置均匹配指定测试 AppID。T 运行时 appConfig 匹配，但模拟器 launchInfo 仍为另一标识，尚不能确认渠道身份。W 在基础库 3.18.1 启动后看到一条 `[worker] Uncaught (in promise) Error: not support`，调用栈指向 index.js:5，来源待查。

## 合成棋盘云端恢复

[操作步骤](README.md#跨设备恢复合成棋盘)。主界面 Merge Pair → Cloud Sync CAS。另一台设备 Live Ops → Save Lab → Restore Board → Back to Merge。[HUD](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 复用 Save Lab 下的购买按钮，不调用商店。[OrbitBoardCheckpoint、RestoreBoardAsync](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 对应 v1 布局验证、CAS 版本保护和 HotProgress 本地提交。[PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.EndToEnd.cs) 的 StandaloneFlagshipScene 与 CloudBoard 用例可复跑。

- E+G，隔离脚本。设备 A 在合成、撤回、重放、模拟广告与购买后同步。设备 B 复用演示身份，使用独立 FileBucketStore 目录和新 HTTP 会话，恢复 v1 后逐格核对，得分 30，合成 1 次，无法 Undo，金币不增加，付费余额 0，无免广告权益且未同意隐私。再次恢复显示匹配。重建组合根后加载相同棋盘，继续合成得 60 分。恢复 v1 被拒，上传返回 restore_required，服务端仍为 v1。另一个客户端写入畸形 v2 后，再次恢复和上传均被拦截，读回 v2 内容仍为 AQID。旧摘要、截断、超长、版本、计数、得分及首尾格篡改均拒绝。
- W+G，开发包主目录扣除分包 1,246,743 字节。空库 Restore Board 提示 No cloud board。105 分同步至 v1，匹配时显示 Board matches v1。继续合成至 135，恢复提示 Local board differs. Kept both.，再次上传提示 restore_required。SQLite 仍为 v1，76 字节，头 4f4d0100，105 分、3 次合成，第一行 1、1、3、2，其余 12 格为 0。Undo 后再匹配并同步，SQLite v2，内容未变。主动停掉本轮 BFF，恢复提示 network_unavailable，105 分与棋盘保留。合成所得 30 金币随本地账本保留，余额 400 → 430。微信优化建议弹窗关闭后曾丢失触控，Actions → Home → 1001 返回后恢复，仍需排查。
- T，开发包主目录扣除分包 853,234 字节。使用进程内模拟云端，初始 0 分，合成至 30 分和 30 金币并上传 v1。Undo 后点击 Restore Board 显示 Restored board v1. Score 30.。返回 Merge，第一行 T1、T2、T1、T2，金币 30。重新 Compile 后同一棋盘、分数和余额保留。此项证明恢复后的本地持久化，未连接 G。
- 全量门禁通过。E 样本 36/36、三次补发启动各 1/1，宿主 EditMode 11/11、PlayMode 2/2。此处只恢复合成棋盘，尚未恢复其他游戏模式、账本或整份账号。

## Prism 镜面光路与触感节流

[Live Ops → Save Lab → Prism](README.md#prism-镜面光路) 从左上角向右发射。每关两发，点镜面旋转，集齐星星后到达 X，第三关要求至少 8 次反射。[PrismRound](Assets/Game/Core/PrismRound.cs) 记录光路经过的格号及方向。[PrismUseCase](Assets/Game/Features/Stages/PrismUseCase.cs) 先向 IHapticsService 发出结果反馈，再逐次请求反射触感，将 IHapticsDiagnostics 的计数差交给 [HUD](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs)。Buzz 显示服务接受次数与请求次数。真实设备马达仍需人工验收。

- E · [Prism_AllMirrorLayouts_HaveOneSolutionPerStage 与 Prism_Mirrors_BurstThrottle_And_Three_Stages](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs) 通过。枚举 8、32、128 种布局，各有一种解。实点场景按钮验证空发两次失败、锁定、重开、关闭反馈首关 0/4、开启反馈第二关 1/6、第三关四次反射失败后调整两面镜子，八次反射获胜 1/9。继续回第一关，返回主界面基线未变。样本 35/35、三次启动各 1/1，宿主 EditMode 11/11、PlayMode 2/2。
- W、T · 两端重新导出、核对测试 AppID 并在开发者工具内操作。连发两次出现 Out of shots，重试关闭反馈后首关 Hits 3、Buzz 0/4。开启后第二关 Hits 5、Buzz 1/6。第三关收齐四星但 Hits 4 时提示 Miss，再调整两面镜子，最后一发 Hits 8、Buzz 1/9，显示 Beam complete。Next Stage 回到第一关，恢复原开关并经 Live Ops 返回 Merge。T 控制台收到 `vibrateShort:ok`。W 只确认服务计数，基础库 3.18.1 控制台两条错误分别为 `[worker] Uncaught (in promise) Error: not support`（index.js:5，原因待定位）和插件 `WX.ReportGameStart` 开发阶段提示（plugin.js:5）。未启用额外数据上报。两端此次不连接 G。
- 离线门禁 · `verify_all.sh` 通过。Engine 测试确认上次触发后 49 ms 拦截、50 ms 放行。两端导出目录扣除分包后 W 为 1,246,743 字节，T 为 853,234 字节，最终上传包大小和真机内存另验。

## Resume Grant 启动时自动补发

进入 [Live Ops → Debug Lab → Order Lab](README.md#order-lab-验单与补单) 点一次 Resume Grant。首次只发放远端奖励。重新启动后等待商业阶段完成，直接查看订单页底部，不点补发按钮。再次重启检查已完成状态。[启动代码](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 调用 [OrderLab.RecoverOnBootAsync](Assets/Game/Bootstrap/OrderLab.cs)，沿用原操作号和持久化明细。此入口仅在已配置本地 BFF 的开发构建中启用。

[隔离脚本](../../Tools/Scripts/run_unity_tests.sh) 依次运行完整样本与三个独立 Editor 进程。每次均执行 [LocalGoBff_GrantIntent_SurvivesPlayerRestart](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs)。四次共用同一 Go 进程和隔离的 FileBucketStore，SQL 仅统计本实验的会话、发奖操作和 vip_gems。

| E+G 阶段 | 检查动作与实际显示 | 发奖笔数 | 远端余额 | 累计鉴权会话 |
| --- | --- | ---: | ---: | ---: |
| SampleFlagship 33/33 | 空存档打开订单页，Test store | 0 | 0 | 0 |
| GrantStart 1/1 | 点 Resume Grant，Restart now Remote 7 Stars 0 | 1 | 7 | 1 |
| GrantResume 1/1 | 重启进入订单页，Auto: Recovered Remote 7 Stars 4 | 1 | 7 | 2 |
| GrantDone 1/1 | 重启进入订单页，Auto: Already applied Stars 4 | 1 | 7 | 2 |

每个新进程没有上次进程内存中的 BFF 令牌。最后一次会话数保持为 2，结合已完成分支的本地检查，确认没有发起重复的鉴权发奖。只检查一个独立合成账户的固定 v1 奖励，不证明多玩家并发、真实平台验奖或写盘过程中强杀的安全性。

- W+G · 在 57239 新建独立回环库，首次启动没有会话。点一次 Resume Grant 后提示 Restart now Remote 7 Stars 0，一条奖励、一个会话。Reload This Project 后，在进入订单页之前查询 SQLite，已是两个会话，只有一行 `resume_v1:resume_WeChatMiniGame_57239` 和钱包 `vip_gems=7`。进入订单页显示 Auto: Recovered Remote 7 Stars 4。再重载一次看到 Auto: Already applied Stars 4，仍是一笔、7 钻、两个会话。两次重载均未再次点击 Resume Grant。
- T · 空存档首屏未看到本实验鉴权请求。点一次后显示 Saved. Retry network_unavailable。重新编译后加载耗时 2756 ms，尚在 Merge 主界面时开发工具已记录自动请求 /v1/auth/session，因只支持 HTTPS 返回 21100。进入订单页显示 Auto: Saved. Retry network_unavailable。[存储键](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs) 按实验作用域计算，刷新后仅见 `hcgf_afe7cf6fafb5ee0ab178da871055e583_2_s1`，无 HotProgress 或 CommercialLedger 槽。Go 库无抖音会话。自动重试与失败保护已实测，成功补发仍待验证。
- 两端测试 AppID 与 IL2CPP 导出内容核对通过。排除分包后主目录微信 1,246,737 字节、抖音 853,228 字节。宿主 EditMode 11/11、PlayMode 2/2，verify_all 通过，包含 185 项 .NET 测试，Go 竞态测试使用缓存。

## Resume Grant 跨启动补发（旧版手动触发记录）

入口 [Live Ops → Debug Lab → Order Lab → Resume Grant](README.md#order-lab-验单与补单)。[按钮路由](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 发送动作 18。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 给每次点击重新创建独立会话、存档和履约服务。[GrantIntent 和 ResumeAsync](Assets/Game/Bootstrap/OrderLab.cs) 先写 ColdArchive，再请求权威钻石。首次刻意在远端确认与本地暂存之间停止。保持平台、端口和库不变，重启后同一操作号再次提交，补齐星星并重放。此入口只用于合成账户和开发奖励，不需要真实广告或购买。

- E+G · [运行脚本](../../Tools/Scripts/run_unity_tests.sh) 的 sample 模式连续启动两个独立 Unity 进程，保持同一 Go 服务。[LocalGoBff_GrantIntent_SurvivesPlayerRestart](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 在首个进程点一次看到 Restart now Remote 7 Stars 0，样本 33/33。第二个进程从隔离工程 Library/OrbitGrantLab 的文件存档重建，点两次分别看到 Recovered Remote 7 Stars 4 和 Replay Remote 7 Stars 4，过滤用例 1/1。两次退出后均核对 SQLite，resume_v1 奖励与钱包联查为一笔、余额 7，原商店金币、宝石及 Ack 均为零。宿主 EditMode 11/11、PlayMode 2/2，verify_all 通过。
- W+G · 本机 51521 新库初始无会话。微信点 Resume Grant 显示 Restart now Remote 7 Stars 0。执行 Reload This Project，回到同一入口再次点击为 Recovered Remote 7 Stars 4，再点为 Replay Remote 7 Stars 4。再次重载后仍显示 Replay Remote 7 Stars 4。只读 SQL 在首发、恢复加重放、第二次重载后分别查到 1、3、4 个会话，始终仅一条操作 `resume_v1:resume_WeChatMiniGame_51521`，唯一钱包行 `vip_gems=7`。SQLite 完整性检查 ok。这是开发者工具重建游戏上下文，未强杀宿主进程。
- T · 首次进入及重新编译后重试，均显示 Saved. Retry network_unavailable。POST /v1/auth/session 被开发工具以 21100 拒绝，仅支持 HTTPS，未改变网络校验。按 [MiniGameSyncStorage.MakeKey](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs) 与合成账户计算键，在 Storage 面板刷新确认启动前后该账户均仅有 `hcgf_21f0ecc5b9c51cf23e83ef996b4a0454_2_s1`（ColdArchive），重试后没有 HotProgress 或 CommercialLedger 槽。SQL 无抖音会话。仅验证待处理记录持久化和鉴权失败保护，联网补发未通过。
- 两个 IL2CPP 导出包均核对测试 AppID、WASM 和数据文件。排除分包后微信主目录 1,246,734 字节，抖音 853,225 字节。此值不含真机内存与平台压缩结果。
- 范围 · 仅一次固定奖励，重启后手动点击恢复。测试进程正常退出，未覆盖写盘中断、存档被清除、并发多设备、真实广告验奖和运营环境自动补偿。

## Order Lab 存储故障与 Go 进程重启

入口为 [Live Ops → Debug Lab → Order Lab](README.md#order-lab-验单与补单)。用新账户依次点 Catalog、Bundle、Check Wallet，确认 2000/50 Match。仅在专用临时库模拟故障。[路由](../../Server/hcgf-bff/internal/httpapi/router.go) 在 [SQLite](../../Server/hcgf-bff/internal/store/sqlite_store.go) 读失败时返回 503。[样本](Assets/Game/Bootstrap/OrderLab.cs) 应保留余额及权益，服务恢复后允许重新同步。

- E+G · [运行器](../../Tools/Scripts/run_unity_tests.sh) 为合成礼包完成测试退款，再临时改名隔离库的 wallets、revocations。[场景用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 检查 Check Wallet、Sync Refunds、Reload 的结果，先恢复表再断言。初跑错误码大小写不符，且嵌套枚举提前退出导致后续两项迁移失败。调整后 32/32 通过，日志包含 Storage outage preserved paid balance and rights 和 Refund replay retained repurchase and wallet matched。恢复后先检测 0/0 Mismatch，再同步真实存在的测试退款，重载为 0/0 Match。
- W+G · 复用 Check Wallet 导出包，换用新编译的 Go 和全新库，未发退款。两表暂时不可用时，依次看到 Wallet unavailable、Refunds Unavailable network_unavailable、Last Completed Bundle True，Coins 2000 Gems 50 Pending 0 Ack 1。恢复后 Rows 0 Handled 0 Bundle True、Server 2000/50 Match。停止 Go 进程后再次提示 Wallet unavailable。原端口、原库启动新进程，微信点 Replay 显示 Verify Completed，再对账仍为 2000/50 Match、Ack 1。SQL 确认一个会话、一笔 PAID、一份权益、零撤销，完整性检查 ok。未重启微信客户端。
- [Go HTTP 测试](../../Server/hcgf-bff/internal/httpapi/router_test.go) · TestStorageErrorsNeverReportEmptyWalletOrState 对钱包、撤销、权益三张表分别模拟不可读，修复前返回 200 和零值或空数组，修复后 503，恢复后 200。TestWalletOverflowRollsBackWholeRewardAndMigration 验证多项奖励第二项溢出时整体回滚，原操作号重试成功，到达 Int64 上限后合并游客余额返回 409，两账户均不变。未用小游戏发放极限数值。
- 隔离宿主 EditMode 11/11、PlayMode 2/2，verify_all 全部通过，包括 185 项 .NET 测试及 Go -race 下的两项新增 HTTP 用例。
- T · 本地 HTTP 鉴权受限，未执行此组联调。以上使用开发认证和合成收据，服务端重启不覆盖客户端中途退出或多设备一致性。

## Check Wallet 退款后的双账本对账

入口 [Live Ops → Debug Lab → Order Lab → Check Wallet](README.md#order-lab-验单与补单)。在新实验账户依次点 Catalog、Bundle、Check Wallet。服务端测试退款后，先只读对账，再点 Sync Refunds、Reload、Check Wallet。重新购买后再同步旧退款并对账。[ReadWalletAsync](Assets/Game/Bootstrap/OrderLab.cs) 读取当前账户的 coins 和 gems。顺序读取只能核对静止期间的余额，不能替代原子快照。

- E+G · [LocalGoBff_OrderLab_ReceiptBinding_AndLostAck](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 通过。测试脚本向独立 Go 进程发送合成订单的同号及异号重复退款。购买后 Server 2000/50 Match，退款未同步时 Server 0/0 Mismatch 且本地仍为 2000/50。同步、重载后 Coins 0 Gems 0 Ack 1，Server 0/0 Match。重新购买并同步旧事件后 Coins 2000 Gems 50 Ack 2，Server 2000/50 Match。样本 PlayMode 32/32，未跳过。
- [Go 验单和退款](../../Server/hcgf-bff/internal/store/sqlite_store.go) 从成交明细提取 localPaid。[客户端同步](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs) 校验账户与明细，[ReversePaidOrder](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/MonetizationFulfillmentService.cs) 将退款标记和[整份礼包扣回](../../Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs) 在 HotProgress 同批提交。原发奖尚未提交时，锁定该订单的发奖键，避免后续积压队列重新发放。余额不足只扣到零。真实退款凭据、多设备同步、已消费部分的追偿及升级旧数据仍需验证。

- W+G · 新包 Test store only，真实本地 HTTP 配合合成收据。Catalog 3，Bundle 后 Check Wallet 为 Server 2000/50 Match，SQLite 一笔 PAID、一份权益。同号两次和异号一次 webhook 的 newlyRevoked 依次为 true、false、false。SQLite 一笔 REFUNDED、两条撤销记录、零权益，余额 0/0。微信显示 Server 0/0 Mismatch，本地仍为 2000/50。切换开发工具后微信画布一度不响应点击，模拟 Home → 1001 恢复后 Sync Refunds 显示 Rows 1 Handled 1 Bundle False。Reload 后 Server 0/0 Match。再同步、复购并重放后 1/1/True，Ack 2，重载后 Server 2000/50 Match。SQLite 各一笔 PAID 和 REFUNDED，余额 2000/50，一份权益。未验证进程重启，画布失去响应原因待查。
- T · IL2CPP 导出与测试 AppID 核对通过。开发工具显示 Platform ready: DouyinMiniGame。点 Check Wallet 后 POST /v1/auth/session 因 HTTP 协议被拒绝（21100），提示 Wallet unavailable，余额、Pending 和 Ack 仍为零。只验证了失败路径，未放宽域名或证书校验。
- 本轮 verify_all 通过（185 项 .NET 测试和 Go 竞态检测），隔离宿主 EditMode 11/11、PlayMode 2/2。小游戏主目录不含分包，微信 1,246,034 字节，抖音 852,785 字节。目录大小不代表真机下载量、内存或平台审核结果。

## Sync Refunds 退款与权益重放

[Live Ops → Debug Lab → Order Lab → Sync Refunds](README.md#order-lab-验单与补单) 使用 [OrderLab.Run](Assets/Game/Bootstrap/OrderLab.cs)、[BffRevocationSyncService](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs) 和 [PurchaseService.ProcessRefundAsync](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs)。钱包由 BFF 扣回。以下为加入 Check Wallet 前的旧版证据，当时本地演示只撤销权益和更新订单。测试不登录真实商店，不发起真实退款。

- E+G · [隔离脚本](../../Tools/Scripts/run_unity_tests.sh) 启动临时 SQLite 与回环 BFF，在 [LocalGoBff_OrderLab_ReceiptBinding_AndLostAck](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 的新实验账户中点击 Catalog → Bundle → Sync Refunds，看到 Rows 0 Handled 0 Bundle True。脚本从测试库定位合成订单，发送三次鉴权 webhook（同号两次，异号一次）。再同步为 1/1/False，Reload 显示 Refunded，重复同步仍为 1/1/False。重新购买后同步为 1/1/True，Reload 为 Completed。日志确认 Refund replay retained repurchase，样本 32/32 无跳过。
- G · [TestRefundIdentityAndRepurchase](../../Server/hcgf-bff/internal/httpapi/router_test.go) 修改前同一事件号换订单或账户仍成功，另一事件号重复退款会误报撤销仍由第二笔购买授予的 no_ads。修复后冲突被拒绝，首笔退款只返回一个带本地订单号、不带权益名的撤销事件，最后一笔退款才撤销权益。
- [商业测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 三个 RefundSync 用例先失败，修复后通过。校验响应所属账户、客户端订单映射、通知引发切号后停止剩余回调与事件。回调以已提交状态为准，未验证进程中断后的副作用补偿。

- W+G · 微信开发工具实测，独立库。Catalog → Bundle → Sync Refunds 为 0/0/True，服务端 PAID 1，钱包 2000/50。测试 webhook 同号两次、异号一次，newlyRevoked 依次 true、false、false。SQLite 变为 REFUNDED 1、钱包 0/0、权益 0、事件审计 2。Sync Refunds 为 1/1/False，Reload 为 Last Refunded Bundle False。再次同步、重新购买、再同步为 1/1/True。SQLite 同时有一笔 PAID 和一笔 REFUNDED，权益 1，钱包 2000/50。导出主目录 1,246,034 B，数据 7,927,683 B。
- **旧构建曾出现余额差异，修复与复验见上方 Check Wallet**。微信 Order Lab 本地 Coins/Gems 在退款后仍显示 2000/50，重新购买显示 4000/100。不能将此实验的本地累计发放当作实际玩家的可用余额。
- 本次隔离 Unity 样本 32、主工程 EditMode 11、PlayMode 2 全过，verify_all 183 项 .NET 与 Go race 通过。

- T · 本轮 IL2CPP 构建成功，测试 AppID 与导出一致，主目录 852,785 B，数据 7,871,718 B。开发者工具出现 Platform ready: DouyinMiniGame，实际点击 Sync Refunds 后显示 Refunds Unavailable network_unavailable。鉴权 POST 被 21100 拒绝，要求 HTTPS 和域名白名单。未改变网络设置，成功路径待验。

## Mixed 混合履约与重放

[Live Ops → Debug Lab → Order Lab → Mixed](README.md#order-lab-验单与补单) 由 [CreateOrderRun](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注入当前实验账户和 HTTP 端口，[MixedAsync](Assets/Game/Bootstrap/OrderLab.cs) 调用 [FulfillRewardAsync](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/MonetizationFulfillmentService.cs)。操作号在当前实验账户内固定。Reload 同时承担原 State 的订单状态查询。

- E+G · [LocalGoBff_OrderLab_ReceiptBinding_AndLostAck](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 隔离样本 PlayMode 32/32，4 项本机 BFF 均运行。真实 HTTP 请求，开发验奖，模拟本地提交中断。Mixed 第一次返回 Interrupted Remote 7 Stars 0，Reload 仍显示 Bundle True，随后两次 Mixed 均为 Applied Remote 7 Stars 4。付费金币 2000、付费钻石 550、Pending 0、Ack 3 没有变化。Reset 后新账户为 0，返回 Merge 主存档统计未变。
- [商业回归用例](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 修改前缺端口、远端失败、回调串单三项均失败。修复后先确认远端，切号时拒绝把奖励写给新玩家，回调只跟随当前操作。进程恰在远端确认之后、本地暂存之前退出仍需上层保存原操作号与奖励。此实验未覆盖真机广告验奖、平台付费、断电或真实进程重启。

- G · [HTTP 回归](../../Server/hcgf-bff/internal/httpapi/router_test.go) 确认旧实现同一操作号换来源仍返回 200。[SQLiteStore](../../Server/hcgf-bff/internal/store/sqlite_store.go) 修复后，更换来源、数量、来源账本或物品分别返回 409，原余额保持 25。同内容重放为 200 且 newlyGranted=false。verify_all 二次运行全过（180 项 .NET 和 Go race）。首次并行执行遇到磁盘写满，已改为串行。Unity 依赖缓存用 HCGF_CLONE_PACKAGE_CACHE=1，宿主 EditMode 11/11、PlayMode 2/2。

- W+G · 微信开发者工具重新加载独立导出包，未改已有网络设置。使用新实验账户直接点 Mixed 显示 Interrupted Remote 7 Stars 0，再两次执行 Reload → Mixed，均为 Applied Remote 7 Stars 4，订单统计保持四项全零。只读查询本轮独立 SQLite，authoritative_rewards 只有一条 rewarded_ad:bonus 的 vip_gems（Free、Authoritative、数量 7），wallets 也只有 vip_gems 余额 7。导出主目录 1,246,034 B，数据 7,926,623 B。未触发实际广告或支付。

- T · 主目录 852,785 B，数据 7,870,658 B，导出与 Unity 数据一致，项目测试 AppID 匹配。首次导入 ByteGame 时 Unity AssemblyUpdater 报 Newtonsoft.Json 13 解析异常，最终 IL2CPP 构建成功。开发工具启动有 texImage3D 警告，随后出现 Platform ready: DouyinMiniGame。Mixed 的 POST /v1/auth/session 在开发工具被拦截，21100，仅允许 HTTPS 且本机地址不在白名单。界面显示 Mixed PendingRecovery network_unavailable，订单四项均为零，独立库仍只有微信那一条。未改安全设置。抖音成功路径和上述导入、渲染问题仍待验证。

## Cancel UI 异步弹窗取消

[Live Ops → Debug Lab → Cancel UI](README.md#cancel-ui-取消打开中的弹窗) 使用 [GuideTour.Probe](Assets/Game/Features/OrbitMerge/GuideView.cs) 和 [UIService](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs)。第一个窗口在收到取消后延迟完成，模拟不抛取消异常的回调。第二个排队窗口报告重复打开与取消结果。此实验使用真实窗口队列和程序构建的遮罩，不请求网络，也不触发广告或支付。

[引擎回归](../../Tools/DotNet/Tests/HCGF.Engine.Tests/Program.cs) 修改前 23 通过、4 失败。原实现会让第二次打开绕过进行中的请求，返回操作后迟到的回调可能报告成功，已打开窗口刷新不清理旧订阅，服务释放后在途窗口仍可回写。修复后 27/27，另检查输入阻塞计数、首次取消的视图销毁以及复用缓存。全量 verify_all 通过（176 项 .NET，Go race 使用缓存）。

E 的 [PopupProbe_Back_Close_DelayedCompletion_AndReuse](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs) 交替操作 Got it 和 Skip tour 共四轮。首轮取消后原遮罩销毁，新队列页出现。后续三轮复用同一实例。每次打开时共两个窗口，关闭后只留 HUD，GuideMask 不可见，回到正常 Popup Tour 仍显示第一张。样本 PlayMode 32/32，包含 4 个本机 G 用例。

W、T 均在开发者工具加载新导出包，核对各自测试 AppID。进入 Cancel UI，出现 Opening 时点击遮罩后的 Live Ops 未切页。点 Got it 触发 HandleBackPressed，下一页显示 Queue resumed 和 Duplicate blocked. Open canceled.。关闭结果页再进，改点 Skip tour 触发显式 Close，得到相同结果。这里用按钮调用返回处理，未测试设备物理返回键。两端均使用本地模式，未联调 G。

- W 重新打开 Popup Tour，从 01 Live Ops 连点两次 Got it 到 03 Sound Lab，关闭后回到无弹窗的 Live Ops。控制台两条错误为 worker 的 not support 和插件的 WX.ReportGameStart 开发提示，仍待排查。导出主包计数 1,246,034 字节，数据 7,925,812 字节。
- T 重新打开 Popup Tour，从 01 到 02 Config Lab，Skip tour 后剩余页不再出现，遮罩消失。导出主包计数 852,785 字节，数据 7,869,812 字节。文件计数不代表平台上传审核或真机内存实测。

## Boot 编译选择与启动时间

[Live Ops → Debug Lab → Boot](README.md#boot-启动时间与提供者) 提供四个启动里程碑、提供者契约和 ID。源码见 [生成器](../../Tools/DotNet/HCGF.Codegen/HcgfBootstrapGenerator.cs)、[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 和 [DebugLab](Assets/Game/Bootstrap/DebugLab.cs)。按同一按钮翻页到摘要，核对生产声明、开发模拟和平台差异。[生命周期说明](../../Docs/architecture/lifecycle.md#诊断编译选择和启动里程碑) 说明计时边界。

核对 Packages 源码中 13 个 HcgfModule、30 个 HcgfProvider 声明，均已在文末索引列出。每个构建只安装其中适用的提供者。编译选择不证明对应服务完成初始化、凭据有效或外部系统可用。

[Roslyn 测试](../../Tools/DotNet/Tests/HCGF.Codegen.Tests/Program.cs) 新增多选、模拟标记、优先覆盖断言，修改前 25 通过 3 失败，修改后 28/28。E 的 [DebugLab_CommandOwnership_AnchoredTime_AndIsolation](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) 验证时间非负且不倒退，逐页读取 12 项，检查唯一性、hcgf.save.file、模拟广告和循环回到摘要。该次场景加载四个时间点都为 0 ms，不能据此估算整包冷启动时间。Modules 显示 13 个注册项，0 个禁用项。

T 开发者工具加载数据标识 0151d75131748f27，SDK 显示游戏加载 2,710 ms。Boot 显示 Platform 22、Config 28、HUD 35、Commercial 37 ms，13 个提供者。抽查第 4 项 IAdMediationProvider 为 Sim hcgf.monetization.ads.sim，第 13 项 ISaveBucketStore 为 Prod hcgf.save.douyin。点 +Day 再点 Boot 回到同一组时间。已清除实验偏移。SDK 计时和样本时间范围不同，均为单次观测。

W 开发者工具重载后，Live Ops 保留上轮 Pulse 的 Quest 17、Event 17 和 XP 850。Boot 显示 Platform 6、Config 23、HUD 40、Commercial 46 ms，13 个提供者。第 4 项同样为模拟广告，第 13 项为 Prod hcgf.save.wechat。点 +Day 再点 Boot，时间不变。已清除偏移。控制台仍有 1 条错误，未作无错误启动认定。

首轮并发导出期间磁盘空间耗尽，T 无法写入 Bee 缓存，W 缺少 Brotli 文件。新副本只同步源码未重新配置平台时，T 被 HCGF005/006 阻止。后续使用独立副本顺序执行源码同步、ConfigureDevelopmentPlayer、SDK 导出。两端核对测试 AppID 和 Unity 二进制通过。W、T 主目录排除分包后分别为 1,246,034 和 852,785 字节。verify_all 通过（172 项 .NET，Go race 使用缓存），Unity 样本 31/31 含 4 项本机 G、宿主 EditMode 11/11 和 PlayMode 2/2。

## Pulse 连锁引爆

入口及路线见 [Live Ops → Save Lab → Pulse](README.md#pulse-连锁引爆)。[纯核](Assets/Game/Core/PulseRound.cs) 用固定队列传递伤害，用 BoundedRingBuffer 保存最后四次引爆。[PulseUseCase](Assets/Game/Features/Stages/PulseUseCase.cs) 处理过关、重试和触感，宿主记录 Live Ops 进度。[StagePresenter](Assets/Game/Features/Stages/StagePresenter.cs) 禁用已熄灭和终局格，显示剩余步数与最后一手的传播顺序。

E 首次编译发现棋盘选择表达式 CS1026，修复后样本 PlayMode 31/31，含 4 个本机 G 用例。见 [Pulse_Chain_Loss_Retry_And_Three_Stages 和 Pulse_Exhaustive_Budget_And_Ring_History](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs)。真实场景按钮验证第一关失败、重试、三关通关并回到第 1 关。枚举 256、4,096、65,536 个固定长度输入，遇到熄灭格即停止该序列。检查最短解、剩余格、消耗次数和历史记录上限。另用独立推演得到各关有效通关序列 72、171、1,232 条。没有提前通关的路线。

W、T 开发者工具均运行新导出的 IL2CPP 包，测试 AppID 和 Unity 产物核对通过。首关 1、2 显示 Out of shots，Retry 后 3、3、8 成功，重复点击已熄灭格未扣步。第二关 1、1、3，第三关 1、1、2、13。三次终局 Chain 分别为 15、16、2，末尾记录为 9/16/5/1、1/5/9/13、13/14。Next Stage 回到第一关 2 步 16 格。

W 保持 Buzz Off，前后 Live Ops 的 Quest 和 Event 均由 14 增至 17，XP 从 700 增至 850，Coins 保持 400。T 加载数据标识 4bdccd7626b8531c，Buzz On / Normal。首轮失败两次点击后见两条 vibrateShort:ok，重试三次点击后合计四条。该结果不证明真机振幅或 50ms 冷却边界。两端这轮均为本地玩法，不涉及在线发奖。

本轮宿主 EditMode 11/11，PlayMode 2/2，verify_all 通过（172 项 .NET，Go race 缓存）。微信、抖音导出目录排除分包后分别为 1,245,881 和 852,632 字节，数据包分别为 7,919,488 和 7,863,444 字节。

## Race 双客户端存档冲突

2026-12-26。入口 [Live Ops → Save Lab → Race](README.md#race-双客户端存档冲突)。[CloudRace](Assets/Game/Bootstrap/CloudRace.cs) 使用[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)注入的两个 [CloudSaveSyncService](../../Packages/com.hcgf.online/Runtime/CloudSave/CloudSaveSyncService.cs)。模拟两个客户端共享一个实验身份，独立维护版本。仅合并永久徽章，不修改玩家钱包。重复金色徽章按集合去重，不证明支付发奖幂等。

[CloudFence 回归](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 首轮 31 通过、5 失败。修复 KeepRemote 第二次提交覆盖、退出后冲突仍可见、拉取中切号返回旧文档、旧传输混桶、覆盖重试再次 409 仍显示第一次冲突。另加在途操作防重、取消后释放、旧传输不能丢弃权威令牌的断言。该组复测 37/37。主界面 Cloud Sync CAS 使用 KeepRemote。新版支持恢复合成棋盘，见文首。

E+G 隔离 PlayMode 要求 [LocalGoBff_ArchiveRace_Conflict_Union_And_Replay](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs) 通过。逐次点 Race，A 写 ColdArchive v1，B 旧版本被拒，重试被拦截，重新拉取合并为 v2。连续两次读回均显示 3 badges、Hot v0。Save Lab 本地统计、主会话和主进度序号不变。样本 29/29，包含 4 个本机 G 测试。

W+G 微信开发者工具重新加载 IL2CPP 包，连接本机 54650 的独立测试库。第二次点 Race 显示 `BFF B conflict. Retry blocked.`，此时只读 SQL 确认一个会话，实验作用域仅有 `ColdArchive|1|Aw==`。第三次点击显示 Red+Gold+Blue，接着两次均为 `BFF Verified v2. 3 badges. Hot v0.`。同一查询仅有 `ColdArchive|2|Bw==`，证明冲突未覆盖 v1，合并只写一次，热桶未创建。微信开发者工具 2.01.2510280、基础库 3.18.1 的 Console 中，收起设置面板后筛选 Errors。07:12:30 的两条记录分别为 `POST /v1/save 409 (Conflict)` 和插件的 `xhr_onload: save下载失败: statusCode=409`。它们分别来自请求层和插件层，不能据此推断发生两次写入。07:13:15 新增一条 WX.ReportGameStart 开发提示，本轮未新增数据上报。

启动时独立出现 `[worker] Uncaught (in promise) Error: not support`，栈指向 index.js:5。此前依次可见 getNetworkType、getPermissionBytes、getABTestConfig、readFile 不支持。当前导出的 workers/response/index.js 只处理配置和写文件，未发现直接读取调用。尚不能确定异常来自哪个 worker，也未证明真机可复现。保留为启动兼容性待查项。

T 抖音开发者工具实跑 IL2CPP，端口 0，使用模拟传输。按同样顺序显示 Sim A v1、B conflict / Retry blocked、v2 Red+Gold+Blue，重复读取后为 `Sim Verified v2. 3 badges. Hot v0.`。不计入 T+G，之前的 HTTP 21100 仍待解决。

本轮 verify_all 通过（172 项 .NET，Go race 使用缓存），Unity 隔离宿主 EditMode 11/11、PlayMode 2/2。微信与抖音导出目录排除分包后分别为 1,245,881 和 852,632 字节，非真机包体或内存数据。

## Config Lab 通过本地 BFF 更新 Meteor

2026-12-26。[操作步骤](README.md#config-lab-本机-go-配置分发) · [面板](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) · [数据源与账号校验](Assets/Game/Bootstrap/MeteorPolicy.cs) · [框架加载与回滚](../../Packages/com.hcgf.framework/Modules/Config/FiveLayerRemoteConfigService.cs) · [Go 开发路由](../../Server/hcgf-bff/internal/httpapi/router.go)。

[Engine 回归](../../Tools/DotNet/Tests/HCGF.Engine.Tests/Program.cs) 首轮 19 通过、4 失败。无源误报成功、取消后写入、旧请求覆盖新请求、切号后旧响应写入均已复现并修复。复跑 23/23，全量离线门禁通过（.NET 166 项）。Go 竞态测试 TestDevMeteorConfig 验证生产路由 404、无凭据 401、两账号身份隔离、故障 503、恢复后按服务器配置下发 5。测试账号由开发鉴权签发，未验证平台真实身份。

E+G 隔离脚本要求 [LocalGoBff_ConfigLab_Failure_Retry_Freeze_And_Play](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Online.cs) 实际通过。V1 → BFF 503 保持 Drop 3，Freeze → Fetch 为 Drop 3、go-4，Thaw 后 4。再次 503 后 Undo 回到 v1。在途 Fetch 后立即按 V1 保持本地值。重试成功后 Play，底行发射一次，Drop in 4 → 3。样本 PlayMode 28/28，包含 3 个 G 用例。

宿主 EditMode 11/11、PlayMode 2/2。W、T 均使用新导出的开发包。主目录扣除分包后 W 为 1,245,754 字节、T 为 852,505 字节。已核对 AppID、Wasm、数据文件。该统计不能代替平台首包计费口径和真机测量。

| 环境与操作 | 预期 | 实际结果 |
|---|---|---|
| T → V1 → Fetch → Play → 发射 | 鉴权失败时保留旧配置 | POST /v1/auth/session 被开发者工具拦截，21100 提示只支持 HTTPS，回环域名不在白名单。SQLite sessions 仍为 0。HUD 显示 BFF unavailable，Drop 3、v1，发射后剩 2。只验证降级，未通过 T+G |
| W+G → V1 → BFF 503 → Freeze → Fetch → Thaw | 失败不覆盖，冻结保留 3，解冻采用服务端 6 | 开发者工具实际 GET 返回 503，仍为 v1。随后 Drop 3、go-6、Frozen → Drop 6、go-6、Live。首个独立测试库中只有一条旗舰账号会话 |
| W+G → BFF 503 → Undo → Fetch → Play | 故障不消耗回滚历史，重试后玩法更新 | 失败仍为 go-6，Undo 为 v1、Drop 3。重试后发射一次 Drop in 6 → 5 |
| W → 关闭本机 BFF 后 Fetch | 连接失败保留配置 | 微信控制台 net::ERR_CONNECTION_REFUSED，HUD 保留 go-6、Drop 6。HUD 显示 HTTP 500，无法据此推断服务器实际响应了 500 |
| W+G → 同一端口换空库、间隔改成 5，保持游戏运行只按一次 Fetch | 旧会话失效后刷新，再次获取配置 | 控制台 GET /v1/dev/meteor 返回 401，随后 HUD 显示 BFF applied、go-5，新库同一账号 sessions 为 1。Play 后按 12、12、13、14、15，第五发出现第二波，Cleared 2/8、Drop in 5 |

重现断连和失效会话时使用单独临时库，保留原库，重启时更换 HCGF_SQLITE_PATH 与 HCGF_DEV_METEOR_INTERVAL。[BffSessionClient](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) 针对 401 刷新被拒令牌并重试一次。没有修改开发者工具的域名或 HTTPS 校验设置。

## Beacon 前后台回切与音频

2026-12-26。[操作步骤](README.md#beacon-限时追踪与暂停) · [抖音 SDK 回调](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) · [生命周期桥](../../Packages/com.hcgf.framework/Runtime/Lifecycle/ApplicationLifecycleBridge.cs) · [玩法订阅](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) · [音频订阅](../../Packages/com.hcgf.framework/Modules/Audio/AudioServices.cs)。

T 修复前控制台已有 onHide、onShow，返回后 Beacon 仍在计时，Lives 3 降到 1。适配器原先只用 OnShow 判定侧边栏入口。修复后 OnHide 和 OnShow 都通知框架，容器释放时注销。W 修复前已能暂停，继续使用 Unity 回调。两端重新导出 IL2CPP，已核对测试 AppID 及玩家数据与 Wasm。W 日志 fileSize=7906155，T 加载 a5717af2603a541b 对应的 Wasm。

| 操作与预期 | W 微信开发者工具 | T 抖音开发者工具 |
|---|---|---|
| Live Ops → Beacon → 胶囊圆圈，回前台后应冻结。点 GO 不得计分 | 选 1001 返回，Paused，0/8，Lives 3，点击无效 | 日志 onHide → onShow，Paused，0/8，Lives 3，点击无效 |
| Resume → 点左上角 → 再次回切，保留首击。恢复后按 1、2、3、7、11、15、14 通关 | 1/8 暂停，最终 8/8、Lives 3、Signal locked | 1/8 暂停，最终 8/8、Lives 3、Signal locked |
| Live Ops → Sound Lab → Loop → 回切 → Drop，返回后应有声音，释放后引用归零 | 音乐 50%，选择场景期间静音，返回后有输出，Drop 后 0/0 | 音乐 100%，开发者工具立即回前台，有输出，Drop 后 0/0。未形成足够长的后台静音窗口 |

E 的 [Beacon 与音频回归](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs) 用合成平台事件和 Unity 焦点消息检查恢复顺序。平台已显示但未获焦点、已获焦点但平台仍隐藏时均保持暂停。广告音频中断结束时若平台仍隐藏，循环音乐仍静音。首次宿主 EditMode 通过 SendMessage 模拟焦点触发 ShouldRunBehaviour 断言。将焦点消息移至 PlayMode，[EditMode](../../Packages/com.hcgf.framework/Tests/Editor/UnityEngineEditModeTests.cs) 保留重复、交错、切换事件总线等断言。重跑样本 27/27（含 G 的两个用例），宿主 EditMode 11/11、PlayMode 2/2。全量离线门禁通过，.NET 162 项，Go 竞态测试命中缓存。

系统回录 24 kHz 双声道，按 WAV 数据段每 0.5 秒取 16 位绝对峰值。W 为 4134 → 连续五段 0 → 4672、4155、3720、4450、4259。T 七段峰值在 7435–9335。两端 Drop 后对照三段均为 0。回录涵盖系统输出，无法据此证明真机音频焦点和后台行为。W 仍见 WebGL 纹理告警。本玩法无需 BFF。

## Low Mem 跨模块内存回收

从 Live Ops 进入 [Trail 或 Sound Lab](README.md#low-mem-跨模块内存回收)。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 启动时解析内存服务并注册 [TrailStage](Assets/Game/Bootstrap/TrailStage.cs)。[Low Mem 按钮](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 模拟一级告警，执行真实的对象池、音频与资源回收。本项不访问 BFF。

| 操作 | 预期 | W、T 分别实测的 HUD 结果 |
|---|---|---|
| Trail → Load → 走到 1 → Low Mem → 走到 2 → Unload | 只清空闲标记，能继续移动，卸载后无引用 | Pool 0/4 → 1/3 → 1/0 → 2/0，菱形保留，Refs 1。卸载后 Scenes 0、Pool 0/0、Refs 0 |
| Sound Lab → Drop → Warm → Hold → Low Mem → Free → Low Mem | 有租约的资源保留，释放后可清空 | Cache/Refs 从预热后的 2/0 到两次告警后的 1/1、0/0 |
| 开启音乐和音效，Loop → Pop → 等音效结束 → Low Mem → Drop | 单次告警回收闲置音效，保留循环音乐 | Cache/Refs 2/2 → 1/1 → 0/0 |

E 的 [PlayMode 用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs) 还检查重开后 Pool 1/5 → 1/0、同一在用标记和音频中断期间保留两份引用。手动停止短音效后再清理，剩循环音乐一份。隔离工程样本 27/27、宿主 EditMode 11/11、PlayMode 2/2。先复现 4 项失败，修复回收过程中重新取得资源、异常上报失败、销毁后继续通知及音频清理顺序后，Runtime 38/38、Engine 19/19，全量 .NET 162 项通过，Go 竞态测试命中缓存。

W、T 均运行新导出的 IL2CPP 包。T 启动日志出现一次 `OnMemoryWarning Registered`，预热和重新加载仍有 `Trying to get length of sound which is not loaded.` 提示。W 未取得同类注册日志。按钮验证只覆盖告警处理逻辑和引用计数，系统实际派发、真机内存峰值及音频表现仍待验收。

## Rail Yard 装货调度

2026-12-26。入口 [Live Ops → Save Lab → Rail Yard](README.md#rail-yard-装货调度)。按[箱栈规则](Assets/Game/Core/RailYard.cs)移动顶层货物。[RailLab](Assets/Game/Bootstrap/RailLab.cs) 通过[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)取得独立事件总线、每次登录的串行任务队列和会话服务。Switch 切换模拟账号，Fault 人为触发监听和通知异常。玩法不访问 BFF，订单只指游戏货物。

[Runtime 回归](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/Program.cs) 先复现 4 项失败，修复后 35/35。全量 .NET 159 项通过。Go 竞态测试命中缓存。

- [StructEventBus](../../Packages/com.hcgf.framework/Runtime/Events/StructEventBus.cs) 按订阅实例释放。注册 A、B、A 后释放最后一个 A，实测从 BA 修复为 AB。诊断回调抛错也不再中断后续监听器。
- [SerialAsyncQueue](../../Packages/com.hcgf.framework/Runtime/Lifecycle/SerialAsyncQueue.cs) 在释放后不再上报旧任务的迟到异常。第一个 StepFailed 观察器失败时，后一个仍收到一次通知。

| 环境 | 操作、预期与实测 |
| --- | --- |
| E | [RailYard_QueuedShipments_AndOwnerSwitch](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs) 在实际场景点击按钮。错装 B 被拒，移箱两次后 Blocked。Retry → 移开 B → Fault → 装 A 显示 Sent 1、Errors 2、Pending 5。连续切号十次，均只有一个监听器、取消一个等待任务、余下七个新任务。两关按说明通关，第二关用完三次移动后仍能发完 BCD，最终 Pending 0。离开后主游戏会话未变。样本 27/27，含两项 Go 联调。主工程 EditMode 11/11，PlayMode 2/2 |
| W | 微信开发者工具中选 B 错装被拒，C 来回移箱后 Blocked。Retry 后 Fault 发 A，显示 Sent 1、Listeners 1、Errors 2、Pending 5。Switch 两次回到 A，Listeners 1、Canceled 1、Pending 7。再次触发 Fault 后继续完成 ABCD。Next 后 Pending 15，按说明移三次，剩余 BCD 时 Moves 0，装完显示 All eight delivered、Pending 0 |
| T | 抖音开发者工具 tt-minigame 执行同一路线。错装与死局重试生效，注入故障后 Sent 1、Errors 2、Pending 5。切回 A 后只有一个发货监听器，取消一个等待任务。再次注入异常后第一关交付完毕。第二关从 ACBDABCD、Moves 3 开始，剩余 BCD 时 Moves 0，最后清空全部箱子和任务 |

两端均校验测试 AppID 与导出二进制一致性。排除分包后的本地主目录为微信 1,245,751 字节、抖音 852,502 字节。此次模拟器回归不覆盖真机内存、正式账号或外部服务。

## Sessions 切号与延迟写入

2026-12-26。入口 [Live Ops → Save Lab → Sessions](README.md#sessions-切号与延迟写入)。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 创建隔离内存存储、会话和作用域。[SessionLab](Assets/Game/Bootstrap/SessionLab.cs) 的 Hold 开启真实存档批次。Wait 启动异步方法，Deliver 通过 UniTaskCompletionSource 恢复执行。登录身份与异步响应来自本地模拟，无真实平台登录或 BFF 请求。预期仅当前会话可写，窗口、单局或账号结束不提前取消交易。

[Runtime 测试](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/Program.cs) 先以 29 通过、2 失败复现。旧服务 Dispose 后 Commit 仍可写入，取消回调嵌套登录会替换新账号。[PlayerSessionService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/PlayerSessionService.cs) 现在先使旧快照失效，再取消并释放。切换期间禁止嵌套切号。修复后 Runtime 31/31，全量 .NET 155 项通过，Go 竞态测试命中缓存。

| 环境 | 实测操作和结果 |
| --- | --- |
| E | [SessionLab_DelayedResults_Scopes_AndOwnerFences](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs) 使用实际按钮，跨帧切号。旧批次返回 owner_changed，切号、重登、登出或释放前挂起的回调均被拒绝。当前会话写入后 Saved 2、Points 11，切回 A 仍有 11 分。Reenter 被拒绝。Exit 后全部七个令牌取消，离开面板时未改变主游戏账号。独立样本 26/26，另含两项本地 Go 联调。主工程 EditMode 11/11、PlayMode 2/2 |
| W | Watch → Hold → Wait → B → Finish 显示 owner_changed。Deliver 显示 Stale callback blocked，B 为 0 分。Reenter 被拒绝，当前 A、Epoch 3。正常写入两次后 B → A，Epoch 5、Saved 2、Points 11。重新 Watch → Hold → Wait → Close 后旧批次和回调均被拒绝。Check 显示 Player Game Run，Exit 增加 Scene UI Tx App。微信插件提示 IndexedDB 不可用，实验不依赖 PlayerPrefs |
| T | tt-minigame 执行同一序列。B、Epoch 2 的旧写入返回 owner_changed，异步结果被拦截。Reenter 显示 Nested sign-in blocked。切回 A、Epoch 5 后回读 11 分、序号 2。Close 后旧批次与回调均被拒绝。Check 仅三项取消，Exit 七项全部取消 |

两端均核对测试 AppID 及导出二进制。微信、抖音排除分包后的主目录分别为 1,245,748 和 852,499 字节。以上未覆盖真实账号登录、外部订单回调或真机生命周期。

## Events 跨启动存储

2026-12-26。按[操作说明](README.md#events-埋点与撤权)进入 Events → Host / RAM。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 在开发环境解析平台存储。[EventLab](Assets/Game/Bootstrap/EventLab.cs) 使用独立作用域。授权、本地观察器、输入和暂停及退出通知仍为模拟，不向第三方或 BFF 传输。Inspect 对非空内容逐条比对两处脱敏值和保留的玩法字段。期望重启后授权关闭，重新允许后只发送一条，再次启动时先拒绝则旧队列不得回放。

| 环境 | 实测操作和结果 |
| --- | --- |
| E | [EventLab_Privacy_Retry_Reload_AndBatch](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) 解析 FileBucketStore。Pause 后重载整个场景，Track 被拒绝，Inspect 仍为 Masked、Errors 0。Allow → Send 发送 1 条，检查后存储 0 B。Burst → Quit 后切回内存再进入 Host，先 Deny 再授权发送 0 条。Reset 后存储 0 B。25/25 通过。此项未退出 Editor 进程 |
| W | MiniGameSyncBucketStore。Deny → Allow → Queue → Pause 保存 60 B，Masked、Errors 0。重新编译后 Host Consent Off，A/B 均为 0，仍有 60 B。Allow → Send 显示 Flushed 1、Batches 1，A/B 各 1，Inspect 为 0 B。Burst → Quit 后 480 B，再次编译仍为 480 B，Deny → Allow → Send 显示 Flushed 0、Batches 0，Inspect 为 0 B |
| T | tt-minigame 重新编译两次，使用 MiniGameSyncBucketStore。第一次重新进入 Host 仍有 60 B，授权关，A/B 均为 0。允许后发送 1 条，1 批，Inspect 为 0 B。第二次从 480 B 开始，先拒绝再允许，发送 0 条，0 批，Inspect 为 0 B。两次非空检查均为 Masked、Errors 0 |

本次导出校验通过，微信和抖音排除分包后的主目录分别为 1,245,745 和 852,496 字节。微信替换产物期间旧日志出现 mismatch data size，清编译缓存后重新加载的 fileSize 和 defaultSize 均为 7,892,343。仍可见 worker readFile:fail not support、未处理的 not support 和 GL_INVALID_ENUM 警告。两端启动早期首触可能未进入 Live Ops，重试前应核对页面。上述实验未验证真机杀进程、平台审核包体、实际内存或真实 SDK 送达。

## Events 埋点、归因与追踪

2026-12-26。入口 [Live Ops → Debug Lab → Events](README.md#events-埋点与撤权)。[EventLab](Assets/Game/Bootstrap/EventLab.cs) 在默认内存模式下只生成合成数据，由[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注入私有授权、两个本地观察器、模拟生命周期和内存存储。实际执行框架管线，不访问 BFF 或第三方服务，不代表真实 SDK、宿主落盘或操作系统杀进程恢复。

[.NET 回归](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs) 先复现六项失败，再验证以下修复。全量门禁 153 项 .NET 通过，含商业化等套件 31 项。

| 代码入口 | 触发条件 | 修复后证据 |
| --- | --- | --- |
| [AnalyticsPipelineService](../../Packages/com.hcgf.framework/Modules/Analytics/AnalyticsPipelineService.cs) | 单条或批量分发时第一个观察器撤权，或冷启动未加载时撤权 | 后续观察器接收 0 条。内存和可写存储清零，重新授权不发旧事件 |
| 同上 | 导入带旧字段的事件，暂停写入返回 Failed 或 Indeterminate | 重新应用事件过滤和脱敏。模拟退出后重试保留原顺序。连续写入失败并强退仍须实测 |
| [RevenueAttributionBridge](../../Packages/com.hcgf.monetization/Runtime/Core/Revenue/RevenueAttributionBridge.cs) | 首个提供者在广告或购买归因期间撤权 | 后续提供者对应调用均为 0 |
| [OperationTracer](../../Packages/com.hcgf.framework/Runtime/Diagnostics/OperationTracer.cs) | 同一段详情包含模拟授权头、收据、访问字段和普通阶段名 | 三项合成敏感值均不再可见，保留 stage=verified |

- E · [EventLab_Privacy_Retry_Reload_AndBatch](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) 在隔离场景执行上述按钮序列。未授权拒绝，非法名称和过滤各计 1。队列容量 8，连续写 10 条丢弃 2 条。回调内撤权后显示 A 13、B 11、待发送 0，重置后归零。退出未改主游戏授权。独立样本 25 项全过，包含两项回环 Go 联调。
- W · Trace 显示两阶段、已遮蔽并保留阶段信息。Revenue 授权前 0/0，授权后 1/1。仅 A 故障时 B 仍接收，全失败后 Queue 1、A 2、B 1。恢复后 Queue 0、A 3、B 2，Check 确认两项脱敏。Burst → Pause → Deny 显示存储 0 B，再授权、重载和发送为 0 条。排队两次后 Revoke，A 4、B 2，B 未再接收。
- T · Trace 同样通过。Revenue 正常 1/1，分别在广告和购买回调中撤权后为 0/0、1/0。FailIO 后存储 0 B、写错误 1，Quit → Reload → Send 恢复 1 条且脱敏正确。Burst 后再次重载，发送 8 条，累计 2 批。排队两次后 Revoke 显示授权关闭、A 10、B 9、队列 0。
- W、T 导出检查均通过，排除分包的主目录分别为 1,245,745 B 和 852,496 B。两次构建的 websockify 调试代理仍因端口占用未启动。T 使用 SDK 导出目录直接编译，基本信息选中项、导出配置和 SDK 日志均与指定测试 AppID 相符。模拟器 launchInfo.appId 和 refererInfo.appId 显示另一标识，未确认来源，不能据此证明真实渠道身份。网络校验选项未修改。

## Summit 登山与机会选择

2026-12-26。入口 [Live Ops → Debug Lab → Summit](README.md#summit-登山与机会选择)。[组合根 CreateExpedition](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 装配独立内存账户，[SummitPanel](Assets/Game/Features/OrbitMerge/SummitPanel.cs) 批量评估、预选和执行，[SummitRoutes](Assets/Game/Core/PuzzleRounds.cs) 给候选路线排序。FreeOnly 和 PaidOnly 使用同一物品的两类练习余额，基础路线不调用渠道、广告、真实付款或 BFF。

| 环境 | 操作与预期 | 实际证据 |
| --- | --- | --- |
| E | [Summit_Routes_Exclusion_Fog_Budget_AndRetry](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs) 逐格测试三选一、重复确认、重开和返回 | 81 种输入逐段核对，51 种遇到不可选路线被拦截，30 种可走完，1 种达到 15。交换前换选不扣费，已选列及重复确认锁定，Hint 连续四次达到 15。主游戏余额未变 |
| E 诊断 | 退出练习应保留原账本查询委托 | 首次运行重现预期委托变 null。修复 [EconomyService.Dispose](../../Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs) 后相同引用断言通过。一次隔离运行在场景初始化遇到原生锁等待，终止该副本后串行重跑，样本 24 项全过，包括两项 Go 联调 |
| T | 首段选信号弹，再走步行、信号弹、步行、步行。Retry 后四轮 Hint → Climb | 浓雾拒绝。第二段用完信号弹后再选被拒，仍为高度 4、绳索 3、信号弹 0。四段结束 6/15，重试后 15/15，装备均为 0 |
| W | 首段先选绳索再改步行，第二段 R2，第三段 R1，第四段先试 R2 再用 F1 | 浓雾拒绝。高度 8、绳索 0、信号弹 1 时 R2 返回 insufficient_balance。F1 后 15/15，四段完成，装备均为 0 |

两端导出与 Unity 的 Wasm、数据一致，主目录排除分包后 W 1,246,022 B，T 852,493 B。T 工具首次编译报 wasmcode 缺 game.js，在工程树确认入口后重新编译通过。[导出检查](../../Tools/Verification/Douyin/check-export.cjs) 现核对两个分包的 game.js，实际导出通过，缺入口反例被拒。W 重新打开临时项目并编译后可点击，控制台两条 worker “Error: not support” 的来源尚未定位。两次构建的 websockify 端口 54998 被占用，未验证调试器连接。未验证真机包体、触控及性能。

## Order Lab 验单与恢复

入口为 [Live Ops → Debug Lab → Order Lab](README.md#order-lab-验单与补单)。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 创建隔离账户与 [TestStore](Assets/Game/Bootstrap/OrderLab.cs)，[场景用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 为 LocalGoBff_OrderLab_ReceiptBinding_AndLostAck。商店收据和确认是模拟信号。目录、鉴权、验单、查单和预下单使用本地 Go HTTP 服务，开发环境接受模拟收据。真实商店验签、支付回调和退款仍待验收。

- G · 2026-12-26。[TestReceiptBoundToFirstClientOrder](../../Server/hcgf-bff/internal/httpapi/router_test.go) 在修复前复现换单号和清空单号均返回 200，查单返回原始收据。修复 [SQLiteStore.VerifyReceiptFamilyA](../../Server/hcgf-bff/internal/store/sqlite_store.go) 和 OrderRecord 的序列化后，同单重试响应一致，另两个请求均为 409，响应不再返回收据。Go race 回归通过。

- E+G · 2026-12-26。隔离 Unity 2022.3.62f3 全量运行，主工程 EditMode 11、PlayMode 2，样本 PlayMode 23 全过，未跳过。实际点击 Catalog 读到 `com.studio.orbitmerge.starter.ios`。Bundle 到账 2000 金币、50 钻石与权益。Replay 成功，Alias、Other、SwapSKU、Empty 拒绝，Cancel 取消，确认次数仍为 1。DropAck 后重载仍为 Fulfilled，550 钻石、1 笔待处理、确认 2 次。连续 Recover 两次后 550 钻石、0 笔待处理、确认 3 次。WX 和 TT 同键各预下单两次分别返回同单，Poll 等待推送，无额外发货。重置后返回 Merge 主钱包未变。

- W+G · 2026-12-26。微信 Stable v2.01.2510280，平台就绪，加载数据 7,883,586 B。沿上述路径点击，Bundle 显示 Completed、Bundle True、2000/50、Ack 1。Alias 返回 HTTP 409，错误商品和空收据分别返回 403 和 400。DropAck → Reload 显示 Fulfilled，2000/550、Pending 1、Ack 2。两次 Recover 后两渠道分别重复预下单、轮询，最终显示 Waiting for push、2000/550、Pending 0、Ack 3。独立 SQLite 按 product_id、status、store_id 分组，apple 的 starter_pack 与 gems_500 各一笔 PAID，wechat_midas 和 douyin_pay 各一笔 gems_500 PENDING，均由微信客户端发起。返回 Merge 保持金币 400、付费钻石 100。开发工具原有调试配置未校验域名及证书。
- T · 2026-12-26。抖音开发者工具加载 DouyinMiniGame，面板可操作。Catalog 的 GET /v1/monetization/catalog 和 TT 的 POST /v1/auth/session 均被工具拒绝，21100，仅支持 HTTPS。页面显示 Unavailable，钱包、Pending、Ack 均为零。失败分支符合预期，T+G 成功路径未通过。未关闭安全校验。
- 两个 SDK 的本地测试 AppID 与目标项目一致，导出数据与 Wasm 均与各自 Unity 产物匹配。排除分包后微信主目录 1,245,610 B，抖音 852,361 B，未测平台上传审核包体或真机内存。两次 Unity 构建的 websockify 调试代理均因 54998 被占用而未启动。开发工具内直接运行成功，未验证调试器连接。

## Ad Lab 广告故障与冻结报价

2026-12-26，入口为 [Live Ops → Debug Lab → Ad Lab](README.md#ad-lab-广告与奖励)。[组合根 CreateAdRun](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 连接[独立模拟渠道](../../Packages/com.hcgf.monetization/Runtime/Simulation/MonetizationSimulationProviders.cs)、内存存档、权益与履约服务。[实验操作](Assets/Game/Bootstrap/AdLab.cs) 向[微信和抖音共用的回调处理器](../../Packages/com.hcgf.framework/Modules/Platform/AdCallback.cs) 注入重复、迟到或缺失的完成信号。每次模拟广告结束后额外送入一次成功信号，Ignored 为被忽略的次数，Events 为渠道收入通知次数。无需 BFF。

| 环境 | 操作与预期 | 实际证据 |
| --- | --- | --- |
| .NET | 检查[不支持横幅、撤回授权与销毁](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs)及[超时、重复、取消](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/Program.cs) | 147 项通过，含 Banner_Unsupported_Withdrawal_And_Disposal 与 AdCallbacks_FirstSignalAndTimeout。Go 8 项通过，本轮复用缓存 |
| E | [AdLab_Consent_Banner_FrozenRetry_AndReplay](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs) 按操作表逐个点击 16 个按钮，检查主游戏状态与实验隔离 | 宿主 EditMode 11/11、PlayMode 2/2，样本 22/22（含本机 Go BFF）。横幅未授权拒绝，允许后开启，撤回、Hide 或 NoAds 后关闭。取消、渠道失败、无填充、断网和超时均未发奖。Lost 后 Unconfirmed，Ignored 3。Retry 按原价到账 20，Ignored 4。Replay 增量 0。Dup Rev 后余额 40、Events 3。回主界面原统计和授权不变，实时故障源未激活 |
| T 4.5.6，模拟广告 | 从未授权开始按表点击，核对 Banner、Cancel、Lost、Retry、Dup Rev、Replay、NoAds 和返回主游戏 | consent_required。横幅 On → Off。Frozen 20 Cancelled。超时余额 0，Ignored 3，Frozen 20 Unconfirmed。重试 Paid +20，Ignored 4。最后 Paid +0，Ignored 5，Coins 40，Events 3。免广告后 Banner blocked。返回主游戏 355 金币，100 宝石，授权关闭 |
| W Stable 2.01.2510280，模拟广告 | 清编译缓存后加载新包，按同样路径检查 | consent_required。横幅 On → Off。Frozen 20 Cancelled。超时余额 0，Ignored 3，Frozen 20 Unconfirmed。重试 Paid +20，Ignored 4。最后 Paid +0，Ignored 5，Coins 40，Events 3。免广告后 Banner blocked。回到主游戏 400 金币，100 宝石，授权关闭 |

两个开发者工具均运行重新导出的 IL2CPP 开发包，校验测试 AppID、WASM 与数据文件。抖音导出 WASM 63,655,402 字节，数据 7,813,512 字节，排除分包后目录 852,358 字节。微信对应 7,577,634、7,872,369 和 1,245,607 字节。微信启动仍出现 texImage3D 和 GL_INVALID_ENUM 图形警告。本地目录统计不代表真机包体。两端本轮均未连接广告服务器。

修复前无横幅接口时仍返回显示成功，已显示的横幅也不会随撤回或销毁自动关闭。微信、抖音广告桥原先缺少回调时限，现默认 180 秒。样本将时限缩短为 350 毫秒。商业测试未使用正式广告位，仍需确认真实渠道的关闭、报错、后台恢复、曝光和归因行为。

## YooAsset 版 Trail

2026-12-26，Unity 2022.3.62f3，YooAsset 2.3.18。按[切换步骤](README.md#trail-切换到-yooasset)启用可选 Editor 菜单，或在隔离脚本设置 HCGF_YOOASSET_SOURCE。代码见[采集和初始化](Assets/Game/Optional/YooTrail/YooTrail.cs)、[适配器](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs)、[场景与取消](Assets/Game/Bootstrap/TrailStage.cs)、[预制体池](Assets/Game/Bootstrap/TrailMarkers.cs)、[两项 Trail 用例](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Resources.cs)。此路径按包名显式组装两个服务，不切换全局默认提供者。

| 环境 | 操作与预期 | 实际证据 |
| --- | --- | --- |
| E，未安装 SDK | 在默认工程重跑全套，确认可选程序集不引入硬依赖 | 主工程 EditMode 11/11、PlayMode 2/2，独立样本 21/21，含本地 Go BFF，脚本正常退出。离线门禁 145 项 .NET 与 Go 竞态检查通过 |
| E，SDK 已安装但未切换 | 先跑原测试，检查可选包引入后是否破坏本地加载 | 原 21/21。此时只有桥编译证据，不能计入 SDK 加载通过 |
| E，SDK EditorSimulate | Live Ops → Trail。Abort 后场景数恢复。Load 后应出现标记，走完 14 格、重开、Unload、重进、切走 | 21/21。SDK 虚拟清单含 trail 标签两项，Abort 后场景数归位，通关 Pool 13/0。卸载后 Yoo 0、Pool 0/0、Refs 0，重进 Yoo 1。未使用远程下载 |
| E，SDK 直接契约检查 | 预先取消标签预载和标记加载。复制租约并释放两次。用无扩展名地址重复加载同一场景，取消卸载，再正常卸载 | Trail_PathCancellation_Retry_Duplicate_Unload 通过。取消后计数 0，载入 1，释放 0。别名重复请求被拒绝，取消卸载保留场景，按别名卸载后场景数归位 |
| E，StandaloneOSX 实体包 | [构建步骤](README.md#trail-离线实体包)。生成 LZ4 场景与预制体包，再用新进程启动。移开标记包并点 Load 应拒绝打开。恢复后执行 Abort → Load → 通关 → Unload → 重进 | 样本 21/21。标记包 3,721 字节，场景包 5,652 字节。确认 Missing Trail bundle rejected before opening scene，场景数不变，Yoo 0。恢复后 Unity 的已加载 AssetBundle 列表中同时找到 OrbitTrail.unity 与 OrbitTrailMarker.prefab，清单两项均含 trail 标签。取消、重试、别名去重、租约与通关检查通过 |
| E，HostRemote 冷启动 | 按[本机下载步骤](README.md#trail-本机下载与缓存)启动[独立 Go 资源服务](../../Server/hcgf-bff/cmd/trail-assets/main.go)。隔离脚本移走内置目录，预期主地址故障后备用下载两包，加载与通关成功 | 35/35，含独立 Go BFF 联调。服务记录版本、哈希和清单请求，场景与标记各一次 primary 503，随后各一次 backup serve，分别 5,652 与 3,721 字节。Unity 检查标签、缓存状态和已加载分包通过 |
| E，HostRemote 重启 | 保留同一隔离工程的缓存，重启 Editor 运行 Trail 通关用例，预期两包均不再下载 | TrailWarm 1/1。Unity 输出 cache reused，检查到场景和预制体。两轮累计分包请求仍为 4 次 |
| E，HostRemote 双地址失败与恢复 | [隔离测试脚本](../../Tools/Scripts/run_unity_tests.sh) 移出标记缓存，创建 backup.offline。Load 失败时应提示重试，场景数不变且无租约。恢复备用地址，直接点 Load，应只补回标记并能通关 | TrailRepair 1/1。主、备、主依次 503。HUD 显示 Trail download failed. Tap Load to retry.，不含 URL，未生成 TrailMap，Yoo 0、Pool 0/0、Refs 0。重试主地址 503，备用返回 3,721 字节。Unity 报告 one bundle restored，核实场景与预制体实体包、通关、卸载和重进。三次启动共 9 次分包请求，场景只在首次下载 |
| W、T、G | 小游戏构建仍用本地加载路径，当前 SDK 示例仅用于 Editor | 小游戏专用文件系统、真实远程下载、断网恢复、缓存和版本切换未验。此资源路径无需 BFF |

首轮使用内置构建管线，StandaloneOSX 资源编译触发 HCGF006。代码生成器将未指定移动平台的非开发构建归入 Android，样本缺少正式广告和支付提供者。现使用 Unity Scriptable Build Pipeline，仅在资源类型编译任务设置 DevelopmentBuild，未改 PlayerSettings 或正式发布检查。此项不证明独立桌面发布构建可用。

## Device 与 Number Rush

2026-12-26，Live Ops → Device。[操作](README.md#device-与-number-rush)、[面板](Assets/Game/Features/OrbitMerge/DevicePanel.cs)、[PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs)、[录屏回归](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/Program.cs)。不涉及 BFF。位置按棋盘左上起 0 到 15 编号。先点 8 应重置，再点 9、14、11、8、13、10、15、12 应获胜。Area 显示安全区，Sidebar 只查询来源。帧率为请求值。

| 环境 | 预期 | 实际 |
| --- | --- | --- |
| .NET 模拟 | 开始去重，丢弃期间停止一次，旧回调不能恢复片段，只有 Ready 允许分享 | 初测 6/7，重复开始失败。修复后平台套件 8/8，含会话隔离、平台拒绝、静音上限与分享拦截。全量 145 项 .NET 与 Go 竞态门禁通过 |
| E | 录屏禁用，Sidebar 不可用，挑战结束后合成盘统计不变 | 通过。Device_UnsupportedRecording_AndNumberRush 验证不可用分支、Area、错序重置、Win 和合成统计。独立样本 21/21，含本地 Go BFF 测试，主工程 11/11 和 2/2 |
| W | 录屏禁用，Sidebar 不可用，安全区可读 | 微信 Stable 2.01.2510280，载入 7,862,417 字节数据包。Area 0,102，宽 1170。Sidebar unavailable，点击 Record 后仍为 Rec N/A。按序完成显示 Win，Inbox 仍为 2。控制台保留 GL_INVALID_ENUM 警告 |
| T | 以 SDK 返回值为准，支持时请求无声录制，检查停止及丢弃 | 首次进入时 TTSDK 6.9.4 调用 GetEnabled 导致模拟器报告 getGameRecorderEnabled 不存在。Area 0,102，1179 × 2277。checkScene 返回 isExist=true，界面仍显示 Sidebar entry unconfirmed，未将场景存在误判为侧边栏来源。移除探测后，Record → Recording，录制数字挑战直到 Win，Stop → Ready。控制台 RecordComplete 给出临时 WebM 路径，Discard → Discarded。立即再次录制并丢弃时收到 stopRecord called，未收到第二次完成回调，卡在 Stopping。加入超时后重编抖音 4.5.6。WASM 63,602,997 字节、数据包 7,803,528 字节均与 Player 一致。立即丢弃后仍能通关，10 秒后 Status 显示 Failed (-4)。再次录制收到 RECORD_STARTED，点 Area、Sidebar、30 FPS、60 FPS 后 Stop 收到 RecordComplete，状态 Ready。退出重进显示 Discarded 和 Tap 1。无分享、未验证文件可播放性或真机行为。 |

## Trail 预制体与资源回归

2026-12-26，Live Ops → Trail → Load。[操作步骤](README.md#trail-路径标记与预制体池)、[TrailMarkers](Assets/Game/Bootstrap/TrailMarkers.cs)、[预制体](Assets/Game/Resources/OrbitTrailMarker.prefab)、[GameObjectPool](../../Packages/com.hcgf.framework/Runtime/Pooling/GameObjectPool.cs)。Refs 为本关持有的租约数，Pool 为活动数和空闲数。使用 Unity Resources 和本地资源服务，不涉及后端或 YooAsset。

首轮独立 PlayMode 17/19。Pool_ParentlessRent_EscapesInactiveRoot_AndDoesNotReusePreviousParent 复现租用时父节点残留。Pool_DisposeDuringPrewarm_DoesNotRepopulateIdle 在第一次让出主线程时 Dispose，预期池空，实际新建 3 个对象。修复后无父节点租用时解除原父节点，跨帧预热恢复时检查释放状态，活动模板在停用节点下实例化。

| 环境 | 操作与预期 | 证据 |
| --- | --- | --- |
| E | 检查实例引用复用、旧句柄拒绝、租约诊断。另对同一预制体发起两个请求，取消第一个，第二个仍可用，释放并清缓存后能重载 | 通过。重开复用同一 Transform，归还旧句柄失败。资源诊断中 trail/marker 的引用从 1 归零，重进恢复 1，切出归零。并发测试只调用一次加载器，保留 second，最后释放后驱逐一次，再加载时累计调用两次。样本 20/20，主工程 EditMode 11/11、PlayMode 2/2，全量门禁通过，含 143 项 .NET 和 Go 竞态测试 |
| W | 首步、裁剪、重开、通关、卸载并重进，观察菱形和池数量 | 微信 Stable 2.01.2510280。Pool 0/4 → 1/3 → 1/0，裁剪保留菱形。通关显示 13/0，重开 0/6。走一步卸载后 Scenes 0、Pool 0/0、Refs 0。重载 0/4、Refs 1 |
| T | 首步、裁剪、重开、通关、卸载并重进，观察菱形和池数量 | 抖音 4.5.6。预热 0/4，移动 1/3，裁剪 1/0，路径保留。通关显示 13 个菱形和 13/0，重开 0/6。走一步卸载回到 0/0、Refs 0，重载 0/4、Refs 1 |

微信和抖音均校验测试 AppID、Wasm 与数据文件，数据文件分别为 7,855,909 和 7,794,648 字节。微信清编译缓存后在初始化时聚焦，首次连续操作只进入 Live Ops，分步点 Trail、Load 后通过。仍见 GL_INVALID_ENUM，两端调试代理 54998 占用。小游戏验证了界面和逻辑计数。实例身份与并发取消由 Editor 验证，真机内存回收未测。

## Trail 附加场景回归

2026-12-26，Live Ops → Trail。[玩法与路线](README.md#trail-一笔走遍附加场景)、[场景数据](Assets/Game/Scenes/OrbitTrail.unity)、[加载适配](Assets/Game/Bootstrap/TrailStage.cs)、[路径规则](Assets/Game/Core/TrailRound.cs)、[框架场景服务](../../Packages/com.hcgf.framework/Runtime/Assets/LocalSceneService.cs)。本地玩法不使用 BFF。

首轮独立 PlayMode 15/16。Trail_PathCancellation_Retry_Duplicate_Unload 在进度回调内取消，返回时 Unity 场景计数预期 1，实测 2。原实现启动后台清理后立刻返回，并用场景名查询完整路径。修复后按完整路径查询，等待卸载完成才释放切换锁，加载前检查名称别名，卸载前检查取消令牌。

| 环境 | 操作与预期 | 证据 |
| --- | --- | --- |
| E | 取消后立即加载，按别名重复加载应拒绝。预先取消卸载应保留场景。正常卸载后 Unity 场景计数回到基线 | 通过。按钮回归另验实际 TrailMap 实例创建和卸载、拒绝跳格、提前到达和通关后切出。主工程 EditMode 11/11、PlayMode 2/2、独立样本 PlayMode 17/17，全量门禁通过，含 143 项 .NET 与 Go 竞态回归 |
| W | Abort 后 Load，抵达出口后 Unload 再 Load，核对 Tiles 和活动进度 | 取消后 Scenes 0，5/14 提前退出被拒，重开达 14/14，卸载后 Scenes 0，重进 1/14。Quest 11→12、XP 550→600、Event 11→12 |
| T | Abort 后 Load，抵达出口后 Unload 再 Load，核对 Tiles 和活动进度 | 控制台记录 OrbitTrail 加载方式 Additive。取消后 Scenes 0，5/14 提前退出被拒，重开达 14/14，卸载后 Scenes 0，重进 1/14。Quest 11→12、XP 550→600、Event 10→11 |

已核对测试 AppID、Wasm、数据文件与 Unity 构建。微信 Stable 2.01.2510280 清编译缓存重开后连续两次触控无响应，重新编译并在初始化中聚焦画布后可操作，fileSize 与 defaultSize 同为 7,848,586，仍有 GL_INVALID_ENUM。抖音 4.5.6 数据文件为 7,787,379 字节。两端调试代理端口 54998 占用。该回归覆盖本地附加场景，未验证冷启动触控稳定性、单场景替换或 YooAsset。

## Vault 双账本与离线恢复

2026-12-26，入口 Live Ops → Vault。见[按钮顺序与预期余额](README.md#vault-双账本与离线恢复)、[VaultLab](Assets/Game/Bootstrap/VaultLab.cs)、[按钮回归](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs)、[恢复起点实现](../../Packages/com.hcgf.framework/Modules/Economy/OfflineRegenTracker.cs)。真实运行本地双账本和 HotProgress 编解码。账号、时间和付费燃料均为模拟，Reload 在内存中重载，不涉及 BFF 退款、设备重启或真实支付。

新增 Regen_RollbackSpend 和 Regen_ClawbackFromFull。修复前经济所在套件 22 通过、2 失败。前者在满额时回拨并消费，后者在满额停留 5 分钟后扣回，重载均能提前恢复。修复后 24/24，起点后 59,999 毫秒均恢复 0，60,000 毫秒均恢复 1。

| 环境 | 实测 |
| --- | --- |
| E | Vault_Rollback_Recall_DualSpend_AndExpiry 通过。四种扣费顺序、回拨重载、扣回后 30 秒和 60 秒、溢出、唯一钥匙重复添加与清理、退出不改变合成盘余额。主工程 EditMode 11/11、PlayMode 2/2，样本 PlayMode 15/15。全量门禁通过，含 143 项 .NET、7 项 Go HTTP 回归 |
| W | Stable 2.01.2510280。回拨后 300 秒 Free 1、Paid 2、Recovered 0。360 秒流水 offline_regen 增加免费 1。满额扣回后 600 秒 Free 3、Paid 0、Recovered 0。660 秒 Gift 4 溢出 3。Free only 拒绝后 Seq 2，Free 1st 流水各扣 1，重载后清除 1 把过期钥匙 |
| T | 4.5.6。300 秒恢复 0，360 秒流水增加免费 1。600 秒扣回重载后恢复 0，660 秒 Gift 4 溢出 3。Free only 拒绝后 Free 1、Paid 2、Seq 2。Free 1st 后 Free 0、Paid 1，流水各扣 1。360 秒清除 1 把过期钥匙 |

两端测试 AppID、Wasm 和数据文件均已匹配。微信清编译缓存后运行，数据文件 7,836,999 字节。抖音重新编译，数据文件 7,775,766 字节。微信启动仍出现 texImage3D 和 GL_INVALID_ENUM 警告。两端调试代理 54998 端口占用。未验证真机运行和调试器附加。

## Forge Duel 三步连招

Live Ops → Forge Duel。[操作与通关顺序](README.md#forge-duel-三步连招)，[战斗规则](Assets/Game/Core/ForgeRound.cs)，[异步组合命令和反击](Assets/Game/Bootstrap/Gameplay/ForgeTurn.cs)，[按钮回归](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs)。本地对局不调用 BFF。

2026-12-26，新增 Commands_LastStepCancellationRollsBack 和 Commands_ThrowingGuardIsIsolated。修复前 Runtime 27/29，末步执行中收到取消没有撤销，条件抛错导致后续命令无法继续。修复后 29/29。参见[生命周期说明](../../Docs/architecture/lifecycle.md)。

| 入口 | 操作与预期 | 运行证据 |
| --- | --- | --- |
| E | 第三招能量不足或第二招停止应回到 HP 18、You 8、Energy 1。战败重试、三关获胜、再次施法退出后任务只增加 3 | 通过，Quest 3/2、XP 150、Event 3。主工程 EditMode 11/11、PlayMode 2/2，样本 PlayMode 14/14。全量门禁通过，含 141 项 .NET 和 Go 竞态回归 |
| W | 取消与能量不足保留计划，获胜只计一次 | 两次撤销均回到 18、8、1，重放计划并完成三关。Quest 8→11，XP 400→550，Event 8→11，金币仍为 400 |
| T | 取消与能量不足保留计划，获胜只计一次 | 两次撤销均回到 18、8、1，重放计划并完成三关。Quest 8→11，XP 400→550，Event 7→10，金币仍为 355。胜利收到 vibrateShort:ok |

微信 Stable 2.01.2510280、抖音 4.5.6 各自核对测试 AppID 和导出文件。微信仅清编译缓存并在初始化时聚焦，fileSize 和 defaultSize 均为 7,833,559，仍见 GL_INVALID_ENUM。抖音重新编译，数据文件 7,772,322 字节。排除分包的目录分别为 1,243,137 和 849,869 字节，抖音开发版 Wasm 仍达 63,431,964 字节。两端调试代理均报 54998 已占用，未验证调试器附加。目录大小不能替代平台发布包体和真机内存验收。

## Save Lab 游客迁移

2026-12-26，入口 Live Ops → Save Lab。操作见 [样本说明](README.md)，实现见 [SaveLab.MoveAsync](Assets/Game/Bootstrap/SaveLab.cs)、[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)、[框架迁移服务](../../Packages/com.hcgf.online/Runtime/CloudSave/GuestAccountMigrationService.cs)、[Go 存储](../../Server/hcgf-bff/internal/store/sqlite_store.go)。

FitnessAndConsumers.Tests 首次 13/14，跨游戏请求未被拦截。拦截后再次 13/14，远端拒绝时已把游客进度复制到目标账号。将本地写入移至远端确认之后并检查会话代次。Go 的 TestGuestMigration_SamePlatformAllowed_CrossPlatformRejected 复现把相同编号用于不同目标仍返回 200。修复后同一对账号重试 200，换目标 409。

全量离线验证通过，139 项 .NET，Go 竞态测试首轮 7 项通过、第二轮命中缓存。FitnessAndConsumers 14/14，补测了远端拒绝前不写入目标、同账号重新登录隔离旧回调、写入结果不确定时保留游客档并按原编号重试。独立样本首轮 12/13，新用例误把脚本注入的 HTTP 传输当作内存模拟，未等响应就断言。改为按实际传输标识来源并等待结果。Unity 复跑主工程 EditMode 11、PlayMode 2、独立样本 13 项通过，见 [SaveLab_MoveGuest_KeepExisting_RejectCorruption_AndReplay 与 LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs)。

| 操作与预期 | 实际证据 |
| --- | --- |
| Seed → Device → Archive → Ledger → Move A to B 两次，B 接收，A 不再持有进度 | E、W 2.01.2510280、T 4.5.6，B v2 序号 1、10 分 1 星，三个计数 1/1/1。回 A 序号 0、0 分，计数 1/0/0 |
| Seed → Upgrade → +10 → User B → +10 → Move A to B，保留 B 自有进度 | E/W/T，B 序号 1、10 分，未被 A 的 20 分覆盖 |
| Seed → Damage → Move A to B，禁止清除损坏游客档 | E/W/T，Kept A，B 序号 0 |
| Seed → Ledger → User B → Ledger 两次 → Move A to B，不应覆盖或合并账本 | E/W/T，Kept A，A 10 分、账本 1，B 0 分、账本 2 |
| Cloud Move 两次，每次用相同编号发起迁移及重放，检查源和目标 | E+G、W+G 显示 BFF guest v0, member v1, replay OK。微信专用 SQLite 起初为空，实测 guest_migrations 1 行、migrated_guests 1 行、目标 HotProgress 版本 1，载荷 b3JiaXQ=，来源档 0 行。T 显示 Sim guest v0, member v1, replay OK，仅内存模拟 |

两端已核对测试 AppID、WASM 和数据包。W、T 本地目录扣分包后分别为 1,242,854 和 849,866 字节。本次测试使用独立实验身份和本地开发鉴权，未迁移实际玩家或支付权益。仍需验证抖音 HTTPS、真实平台身份及重启后待恢复任务。

## Debug Lab 模块就绪与授权

2026-12-26，入口为 [Live Ops → Debug Lab → Modules](README.md#查看模块与广告能力)。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 从生成器输出读取注册、停用与能力绑定。此前样本只有 InstallAll，未向 [CapabilityReadinessService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/CapabilityReadinessService.cs) 写入这些元数据。现在分阶段启用并在查询广告能力时实时读取授权。[DebugLab.NextModule](Assets/Game/Bootstrap/DebugLab.cs) 逐项展示，Clocks 合并显示故障偏移。

| 环境 | 步骤与预期 | 实际证据 |
| --- | --- | --- |
| E | [PlayMode](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) 点击 Modules 遍历后回到总览，核对核心与配置可用。点击授权及撤回，检查激励广告能力的查询结果 | Debug Lab inspected 13 registered and 0 disabled modules。13 项均为 Enabled。广告能力 runtime_gate_closed → 可用 → runtime_gate_closed。主工程 EditMode 11/11、PlayMode 2/2，样本 21/21 含本地 Go 联调。145 项 .NET、8 项 Go 通过，Go 本次复用缓存 |
| T 4.5.6 | 启动后查看总览和首项。回主界面切换授权，每次重进总览。最后按 +Day → Clocks | Platform ready 为 DouyinMiniGame。Modules 13，Off 0，首项 hcgf.runtime.core Enabled。Ad gate 依次 Ready、Enabled、Ready。Fault 86400s。导出校验 WASM 63,620,232 字节，数据 7,806,216 字节，排除分包后本地目录 851,951 字节 |
| W Stable 2.01.2510280 | 清编译缓存后重新编译，按抖音相同步骤查询并切换授权 | Platform ready 为 WeChatMiniGame。Modules 13，Off 0，首项 hcgf.runtime.core Enabled。Ad gate 依次 Ready、Enabled、Ready。Fault 86400s。导出校验 WASM 7,571,512 字节，数据 7,865,093 字节。仍有 WebGL GL_INVALID_ENUM 与 IndexedDB 不可用提示 |

当前构建没有禁用项，非空禁用列表仍待验证。此处只查询样本授权和模块状态，未验证广告库存、第三方 SDK 或真机首包。无需连接 BFF。

## Debug Lab 与本机 Go 校时

入口 Live Ops → Debug Lab → BFF。见 [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)、[DebugLab.SyncAsync](Assets/Game/Bootstrap/DebugLab.cs)、[BffSessionClient](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) 和 [Go 路由](../../Server/hcgf-bff/internal/httpapi/router.go)。该按钮读取真实游戏时钟。Anchor、Wall+1 和 ±Day 则只修改实验时钟。请求前和返回时分别检查取消状态，离开页面或 Reset 取消未完成的请求。

2026-12-26，Monetization.Tests 的 Bff_LateTimeResponseDoesNotRewindClock 复现第二次请求的 20000 被迟到的 10000 覆盖，修复前 21/22。修复后 22/22，过期响应被丢弃，取消和无效时间不能替换锚点。回环 GET /v1/time 实测 HTTP 200、Cache-Control 为 no-store，serverUtcMs 为 1798229097537。

全量门禁共 139 项 .NET 通过，Go HTTP API 竞态测试 7 项通过（未命中缓存）。Unity 主工程 EditMode 11、PlayMode 2、独立样本 PlayMode 12 项通过。W 和 T 的 AppID、WASM、数据文件均核对一致。扣除分包的本地目录分别为 1,242,854 和 849,866 字节。

| 环境和步骤 | 预期 | 2026-12-26 实测 |
| --- | --- | --- |
| E+G [DebugLab_LocalGoTime_AnchorsGameWithoutMutatingLab](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) | 模拟 +Day 后按 BFF 两次，两次游戏锚点均在本机请求时间范围内 | 通过。实验钟保持 86400 秒 LocalUnverified，模拟 Anchor、Reset 和离开面板不改变游戏锚点 |
| W+G 2.01.2510280，+Day → BFF → BFF | 两次真实校时，实验时间不变 | 两次显示 Game: ServerAnchored，毫秒值递增，实验时间保持 86400 秒。临时工程原有网络校验豁免生效，不代表正式域名通过 |
| W+G 停止服务 → BFF → 同端口重启 → BFF | 离线保留信任状态，恢复后能刷新 | 控制台 ERR_CONNECTION_REFUSED，界面 BFF unavailable. Game: ServerAnchored。服务恢复后再次显示服务器毫秒值，全程未重启客户端 |
| W+G Back to Merge → Cloud Sync CAS 两次 | 写入独立 SQLite | 界面 v1 → v2，数据库一个会话，cloud_saves_v2 的 HotProgress 版本 2，解码为 score=105、merges=3 |
| T+G 4.5.6，+Day → BFF，返回后 Cloud Sync CAS | 与 W 使用同一回环服务 | 未通过。GET /v1/time 和 POST /v1/auth/session 均被工具以 21100 拒绝，仅支持 HTTPS。游戏时钟保持 LocalUnverified，云同步显示 network_unavailable，未改网络校验设置 |

## Debug Lab 调试命令与可信时间

入口为 Live Ops → Debug Lab，操作说明见 [README](README.md)。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 使用当前容器的调试命令表和独立的时钟、故障源。[实验逻辑](Assets/Game/Bootstrap/DebugLab.cs) 的改时和领取为本地模拟，BFF 按钮另见上节。面板退出后释放命令并清除实验偏移。

[PlatformStudio.Tests](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/Program.cs) 复现旧注册句柄释放时移除新命令，修复前 4/5，修复并增加非开发装配检查后 6/6。分组调用不会误选同名命令。非开发上下文只安装空实现。实际 Release 包待验。

2026-12-26 全量门禁 138 项 .NET 通过，Go 竞态测试命中缓存。Unity 主工程 EditMode 11、PlayMode 2、独立样本 PlayMode 11 通过。E 的 [DebugLab_CommandOwnership_AnchoredTime_AndIsolation](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs) 还断言面板重置后回到 0 分、0 次、0 秒，主游戏的诊断桥没有被解绑或注入偏移。

| 操作 | 预期 | W Stable 2.01.2510280、T 4.5.6 开发包实测 |
| --- | --- | --- |
| Bind → Run → Swap → Run → Drop → Run | 替换生效，释放后不能执行 | 两端 Points 6，Tick not bound |
| +10s → -120s → Claim | 回拨保护，拒绝未校时领取 | T 10s、RollbackDetected、Anchor required |
| Anchor → Wall+1 → Claim ×2 | 忽略墙钟变化，同日一次 | T 10s、ServerAnchored、Claims 1，第二次提示 Already claimed or older day |
| +Day → Claim → Clocks | 新一天可领，偏移一天 | T 86410s、Claims 2、旧版 Fault offset 86400s，新版合并到 Clocks |
| -Day → Claim → Clear → Claim | 清除偏移后拒绝重领 | T 10s、Claims 2，提示 Already claimed or older day |
| Reset → Bind → +Day → Back to Merge | 主游戏货币不变 | W 保持 400 金币，T 保持 355 金币，均为 100 模拟宝石 |

两端已核对测试 AppID、WASM 与数据包。扣除分包后本地目录 W 1,242,569 字节、T 849,615 字节。W 清编译缓存并编译后出现二次加载，等待 Platform ready 后从首页重做以上操作。仍可见 WebGL 图形警告。没有上传或进行真机包体测量。

## Save Lab 存档故障回归

2026-12-26，使用 [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注入的隔离会话和内存存储。[SaveLab](Assets/Game/Bootstrap/SaveLab.cs) 不操作玩家文件或小游戏平台存储。容量和写入结果为模拟，二进制帧编码、双槽选择、CRC 校验、迁移、回滚、重放和清档调用真实框架实现。A/B 是演示账号，Ledger 是独立计数器。

[Runtime 回归测试](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/Program.cs) 首次 24 通过、3 失败，修复后 27/27。全量门禁通过，.NET 共 137 项。Unity 主工程 EditMode 11 项、PlayMode 2 项和独立样本 PlayMode 10 项均通过，含 [SaveLab_Migration_Crc_Rollback_Retry_Reset_AndOwnerIsolation](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Persistence.cs)。另跑 `go -C Server/hcgf-bff test -race -count=1 -v ./...`，HTTP API 7 项通过。此项仅验证后端，不覆盖抖音到本机的网络连接。

| 用例 | 复现与修复后预期 |
| --- | --- |
| Save_FailedAccountLoadBlocksWrites | 当前账号归档 77，切换到缺少迁移器的旧档。应清除上个账号的归档，拒绝提交和重置，原 v1 分数 42 未被覆盖 |
| Save_MigrationBeyondTargetRejected | 运行时目标 v2，只有 v1→v3 迁移。应拒绝加载，不能以 v3 数据冒充 v2 |
| Save_DualSlotCorruptionSelfHeals | 顺序写 10、20，损坏最新帧。应读到 10，并设置 LastLoadHadCorruption |

### Live Ops → Save Lab 回归记录

E 隔离 PlayMode、W Stable 2.01.2510280 和 T 4.5.6 均运行本轮版本。W、T 使用 IL2CPP 导出并在开发者工具手动逐项操作。下表记录两端相同的界面读数。

| 按顺序操作 | 预期 | W、T 实测 |
| --- | --- | --- |
| Seed → Upgrade → +10 → Reload | 迁移保留旧分数并计算星级 | A v1 序号 1、10 分 0 星 → v2 序号 2、20 分 1 星 |
| Damage | CRC 失败后选择旧槽并迁移 | Older slot restored，序号 1、10 分 1 星 |
| Full → Fail | 拒写并回滚 | 分别为 NotCommitted storage_capacity_exceeded 和 NotCommitted unknown，仍为 10 分 |
| Unsure → +10 → Retry → Retry | 写锁阻止新操作，原帧只提交一次 | LOCK 序号 1、20 分，重试后序号 2、20 分，第二次 Nothing pending |
| Reload → Device → Archive → Ledger → User B → +10 → User A | 只共享设备桶 | B 序号 0、0 分，三个计数 1/0/0。回 A 序号 2、20 分，1/1/1 |
| Reset → Reload → Inspect → User B → Damage | A 清档保留设备和账本，B 没有可回退副本 | A 序号 3、0 分，1/0/1。B 序号 0、0 分，No valid slot |
| Back to Merge | 主游戏不受实验影响 | W 400 金币、T 355 金币，两端均保留 100 模拟宝石 |

E 另校验主游戏账号、存档序号和统计值。两端导出文件与 Unity 产物核对一致，按目录扣除分包后 W 1,242,071 字节、T 849,327 字节。此数值不代表平台上传审核结果。仍有图形警告和调试代理 54998 端口冲突，W 提示补充启动上报。未验证真机存储故障和调试器连接。

## 微信首触与导出一致性

### 合成棋盘恢复版的弹窗对照

2026-12-26，Stable 2.01.2510280，基础库 3.18.1，75% 缩放。操作见[微信首触与弹窗诊断](PlatformVerification.md#微信首触与弹窗诊断)。本轮在临时开发者工具工程加入[计数脚本](../../Tools/Verification/WeChat/input-trace.js)，随后使用[副本工具](../../Tools/Verification/WeChat/input-copy.cjs) 生成相同 game.js 并逐字节比对。Unity 导出物和 SDK 保持原样。

| 测试 | 预期与实际 |
| --- | --- |
| 未预触画布 | 重载诊断包、再编译诊断包、还原原始包后重载共三轮，均在 Loaded 后第一次点击成功进入 Live Ops。前两轮 down/up 从 0/0 变成 1/1。之前版本有失败记录，不能据此认定所有冷启动稳定 |
| 第一轮关闭优化建议后立即点击 | 预期 5/5 → 6/6。实际停在 5/5，未进入 Live Ops。后续点击恢复，最终 10/10 并进入 Live Ops。期间 show 1、hide 0、cancel 0 |
| 第二轮确认弹窗消失后再点击 | 2/2 → 3/3 并进入 Live Ops。模拟器 Actions → Home → 1001，hide 0 → 1、show 1 → 2。再点 Back to Merge，计数 4/4，成功返回 |
| 还原原始导出包 | 确认弹窗消失后，Back to Merge 与右上角 Merge 均未生效。先点击工程空白处再点 Merge 成功，随后进入 Cargo 并返回成功。等待本身不保证恢复 |
| 工具回归 | Node 首轮原六项通过、新三项失败。补齐后 9/9 通过，覆盖诊断标记拒绝、原包不变、副本内容、事件参数不读取和定时器停止。恢复后 cmp 校验通过，原始包主目录 1,246,743 字节，两个分包均匹配，控制台布局及过滤已还原 |

一次丢失点击时微信触摸计数未变化，弹窗未产生平台隐藏事件。尚无法区分自动化输入、模拟器焦点或插件影响，未据此修改 Unity 暂停逻辑或补发点击。待人工用鼠标与真机对照。

### Beacon 版本的先前记录

2026-12-26，Stable 2.01.2510280，iPhone 12/13 Pro 75%，使用 Beacon 版本，无真机证据。仅在临时开发者工具副本使用微信公开事件监听器打印事件名，未记录触点数据。对照如下。

| 操作 | 实际观察 |
| --- | --- |
| 不预触画布，Loaded 后依次点击 Cargo、Live Ops、Cargo | 控制台已见监听器挂载、onShow。三个操作都没有 onTouchStart / onTouchEnd，仍在 Merge |
| 从模拟器外拖入底部空白区，再点击 Cargo 和第 5、6 格（从 0 编号） | 一次恢复。三对 down/up，Cargo 两步显示 Delivered |
| 再编译后重复直接点击、跨边界拖入、长按 | 再次出现无原生事件，拖动不能稳定恢复。此现象发生于 Unity 按钮处理之前，尚不能确定是自动化输入、开发者工具还是插件造成 |
| 移除临时监听器并比对原始 game.js，清编译缓存，在初始化时聚焦画布 | 数据包尺寸 7,806,412，WeChatMiniGame 就绪，进入 Live Ops。重启后 Quest 8、XP 400、Event 8，保留上次 Cargo 的一次胜利 |

[校验脚本回归](../../Tools/Verification/WeChat/check-export.test.cjs) 旧版 2/6，新版 6/6。实际导出数据包和解压后的 Wasm 均与 Unity 输出相同，启动脚本、工程和指定测试 AppID 一致。检查只覆盖磁盘文件，不能识别 IDE 仍在运行的旧缓存。全量 verify_all.sh 和隔离 Unity 11 + 2 + 9 通过。冷启动不预触画布仍是未通过项。

## Beacon 限时追踪回归

2026-12-26，Runtime 的 TimerService_ScaledUnscaled_Repeat_Pause_Cancel_And_ZeroGc 新增槽位复用断言。首次 24 通过、1 失败。1 秒到期的回调取消后面一个槽位并新建 0.5 秒定时器，新回调在同一次 Tick 提前触发。记录创建时的 Tick 后，原用例和稳态分配断言通过，Runtime 25/25。全量 verify_all.sh 通过，含 Go 竞态测试（缓存命中）。Unity 宿主 11 + 2、独立样本 9/9。见 [Beacon_RealFrameTimeout_Pause_Restart_Win_AndExit](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Gameplay.cs)。

| 环境 | 操作与实测 |
| --- | --- |
| E | 桥接组件注入暂停与恢复，推进 5 秒仍处于暂停。手动恢复并等待 4.1 秒，超时剩 2 命，再错两次失败。重开、暂停、重开仅多一个定时器。胜利或离开后计数回到基线，切出后推进 10 秒仍为 Quest 1/2 |
| T 4.5.6 | 首次命中后暂停，暂停期间点下一格，再恢复并依次命中至 8/8，剩 3 命。Quest 7→8，XP 350→400，Event 6→7，金币 355 不变。另一局连错两次剩 1 命，自然超时显示 Signal lost，重开并切出未增加进度。主目录扣除分包后 849,324 字节 |
| W Stable 2.01.2510280 | 首次命中后暂停，暂停时点击未改变结果。恢复后 8/8、3 命，Quest 6→7，XP 300→350，Event 6→7，金币 400 不变。两次误点加一次自然超时显示 Signal lost，重开后切回活动页未加进度。主目录扣除分包后 1,241,814 字节 |

两端均已核对测试 AppID、Wasm 和数据文件。微信初次编译沿用旧尺寸 7,798,824 报 mismatch data size。仅清理编译缓存后第一次启动点击无响应，再编译并在初始化期间聚焦画布后可操作，日志确认 fileSize=7806412。微信仍有 GL_INVALID_ENUM 警告，两端调试代理 54998 均被占用。上述操作不证明冷启动触控稳定或真机前后台事件已验证。Beacon 的任务进度来自本地 Live Ops，本轮 Go BFF 联调通过独立工程原有测试执行。

## Popup Tour 与队列重入回归

2026-12-26，Engine 组新增断言复现 Clear 后旧弹窗尚未退出，新提示永久滞留（18 通过、1 失败）。切换取消源后再取消旧委托，在旧委托退出时调度新队列。相同用例重跑 19/19。全量 verify_all.sh 通过，含 135 项 .NET 测试和 Go 竞态测试（缓存命中）。Unity 隔离宿主 11 + 2、独立工程 8/8 含本地 Go BFF。见 [PopupTour_Priority_Mask_Back_Skip_AndReopen](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs)，射线命中 GuideMask，验证窗口计数 1 → 2 → 1、缓存按钮实例复用和 HUD 不处理返回。

微信 Stable 2.01.2510280 与抖音 4.5.6，导出主目录扣除分包后分别为 1,241,746 和 849,186 字节，Wasm、数据包和测试 AppID 匹配。微信自动重载日志显示 fileSize=7798824，控制台有 GL_INVALID_ENUM 警告。两端点击遮罩下方的 Merge 未切换模式。依次看到 Live Ops、Config Lab、Sound Lab，关闭、重开并跳过后能返回 Merge。小游戏用本地说明文本，本轮未连接支付或广告。两端导出有调试端口 54998 占用，未验证调试代理连接。

## Config Lab 与 Meteor 联动回归

2026-12-26，`RemoteConfig_InvalidValuesAndEligibilityChanges` 先后复现 NaN 覆盖导致有效值丢失、实验资格失效后仍覆盖参数。修复后 Engine 组 19/19。全量 `verify_all.sh` 通过，含 135 项 .NET 测试和 Go 竞态测试（缓存命中）。隔离 Unity 首轮新增配置用例通过，原端到端用例加载场景后首次点击 BtnLive 未命中。保留 GraphicRaycaster 断言，等一帧再点击，`run_unity_tests.sh all` 重跑宿主 11/11 和 2/2、样本 7/7，含本地 Go BFF。见 [ConfigLab_RealInputs 与 Meteor_EachConfiguredIntervalIsPlayable](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Services.cs)。

微信 Stable 2.01.2510280 和抖音 4.5.6 的测试 AppID、Wasm 和数据包均已比对。排除分包后的导出目录分别为 1,241,421 和 848,931 字节。两次导出均有 Unity 调试代理 54998 端口占用日志，监听者属于其他工程，未停止。开发者工具运行正常不代表调试代理连接通过。微信仍在初始化中先点击画布。

| 操作 | 两端实际观察 |
| --- | --- |
| Table 三次 | 目标 100、250、500，奖励 50 coins、80 coins、5 gems |
| V1 → 99 → NaN → Empty | 非法值后为 Drop 3、版本 bad。空载荷后 Drop 2 |
| V1 → Freeze → V2 → Kill → Play | Drop 3、v2、Frozen、OFF，提示 Meteor disabled，无法开局 |
| Allow → Thaw → Undo | 解冻采用 v2 的 4，回滚恢复 v1 的 3 |
| A/B → First → Play → 左侧第一炮 | 选到 B。开局前无曝光，首炮后 Drop in 5，返回 First 显示 B、Sector 1 及 UTC 毫秒时间。Exit AB 恢复 3 |
| 微信编译重启、抖音刷新 | 当前载荷恢复 static-v0、间隔 2，首次记录保留。重新参与 B，第一关从左到右用 A–D 表示炮台，依次按 AABDDD、BBCAAA、CCDBBB、DDA，显示 Cleared 8/8 和 Sector clear!。再次查看 First，首次记录未改。Exit AB 恢复 2 |

V1/V2 和错误载荷均为样本内注入。两个本地玩家使用同一标识，分别持有设备存档。线上配置拉取、跨账户隔离、曝光送达分析后台和真实流量分布仍待验证。

## Sound Lab 解码回归

2026-12-26，SoundBindings 在交付租约前调用 LoadAudioData 并核对 Loaded，等待超时 10 秒。PlayMode 新增音频状态断言。重新执行全部门禁，134 项 .NET、Go 竞态测试（缓存命中）、Unity 宿主 11 + 2 和样本 5 项通过。开发者工具项目与导出 AppID 一致，Wasm、数据文件匹配 Unity 输出。

| 开发者工具 | 排除分包后的目录字节数 | 冷启动后实测 |
| --- | ---: | --- |
| 微信 Stable 2.01.2510280 | 1,241,418 | 初始化时点画布，核对加载 7,784,220 字节数据包。两路 50%，Pop → Loop → Hold 后 Cache 2、Refs 3。Pop → Stop → Drop 后为 0/0。录音听到两次音效与中间的音乐 |
| 抖音 4.5.6 | 848,928 | 相同操作和录音结果。冷加载两段素材产生两条时长日志。Drop 后只点 Warm 也增加两条，再播放已热素材没有继续增加 |

抖音时长日志仍可复现，定位到加载阶段，具体来源待查。微信构建时 Unity 调试代理端口 54998 被占用，导出和模拟器运行成功，调试代理连接未验证。以上目录统计不能代替最终平台打包和真机内存数据。

## Sound Lab 首轮实测

2026-12-26，原始版本先用新增 .NET 回归用例复现同步加载器卸载后复用旧对象，运行时组 23 项通过、1 项失败。修正共享加载表后该组 24/24，再补充并发取消、空值重试和取消清理，25/25。全量门禁共 134 项 .NET 通过，Go 竞态测试通过（缓存命中）。隔离 Unity 11 + 2 + 5 项通过，样本 PlayMode 检查了实际 AudioSource、模拟的 AudioInterruptEvent 和 Prefs 场景重载。

微信 Stable 2.01.2510280 和抖音 4.5.6 在各自开发包执行以下操作。均核对测试 AppID、Wasm 与数据文件。本轮不含本地云服务，开发包其他能力沿用前次记录。

| 操作 | 微信与抖音观察结果 |
| --- | --- |
| Warm → Hold → Trim → Free → Trim → Fail → Retry | 持有时 1 个缓存、1 个引用。释放并注入失败后为 0/0，界面提示 Injected load failure。重试后 Probe ready，1/0 |
| Trim → 两路调至 50% → Pop → Loop → Pop → Hold | 系统输出录音中听到短促音效与背景音乐。两段素材、三个引用 |
| Free → 关闭两路 → Stop → Drop | 停止出声，缓存与引用均归零 |
| 微信重新编译、抖音刷新，再进面板 | Music、SFX 都为 off。打开后两路均恢复 50%。Cancel 显示 Cancelled before load，缓存与引用仍为零 |

微信首次采集时模拟器重载，回到合成页，该次静音结果已排除。重新进入 Sound Lab 后成功采集。抖音直接播放及先 Warm 再播放均出现两条 `Trying to get length of sound which is not loaded.`，Warm 本身无此日志。

## 七玩法构建回归记录

2026-12-26，`verify_all.sh` 的 8 组 .NET 共 133 项通过，包括五个模板与 Samples 源码一致性、说明索引和本地兑换拒绝混合奖励。Go 竞态测试通过（缓存命中）。`run_unity_tests.sh all` 的宿主 EditMode 11/11、PlayMode 2/2、独立工程 PlayMode 5/5 通过，含本地 Go 联调。样本新增断言在 [分组用例索引](Verification/PlayMode.md)。

微信 Stable 2.01.2510280 与抖音 4.5.6 均核对了测试 AppID 和 Unity 产物。扣除分包后的导出目录分别为 1,240,426 和 847,936 字节，仅作本地预检。两端本次运行使用本地模拟云服务。下表为从已有存档读到的 Quest / XP / Event。复走按 Cargo 首关 5、6、Undo、6 操作，再返回 Live Ops。

| 开发者工具 | Snake 前 | 撞身、重开并通关后 | Cargo 通关并复走后 | 金币 |
| --- | --- | --- | --- | --- |
| 微信 | 3 / 150 / 3 | 4 / 200 / 4 | 5 / 250 / 5 | 400 不变 |
| 抖音 | 4 / 200 / 3 | 5 / 250 / 4 | 6 / 300 / 5 | 355 不变 |

微信首次启动后两次点 Live Ops 无响应。重新编译并在初始化中点画布后可玩。首次尝试复走时模拟器再次显示 Unity 启动画面，原因未定。重载后确认进度仍为 4 / 200 / 4，再完成复走。常规冷启动稳定性仍待验收。

## Live Ops 构建回归记录

2026-12-26，隔离 Unity 回归通过 11 + 2 + 5 项。样本在切换 Cargo 后等待一次画布更新再检查按钮射线命中。场景重载后逐项断言七次重复领取均返回 `already claimed`。

微信 Stable 2.01.2510280 与抖音 4.5.6 分别核对测试 AppID、Wasm 和数据文件。两端使用既有本地存档，云服务为模拟。微信编译重启、抖音刷新后重试 Daily、Quest、Pass、Gift、Prize、Free、Swap，末项显示 `Swap already claimed`。Bag 仍为微信 400 金币、抖音 355 金币，均为 3 体力。再进 Cargo，点 5、Undo、Redo、6，两端均显示 Delivered 和 2 步。微信初始化时先点画布，普通启动后的首次输入仍需排查。

## 前一版六玩法构建回归记录

2026-12-26 在 Unity 2022.3.62f3 隔离工程中运行 `./Tools/Scripts/run_unity_tests.sh all`。宿主 EditMode 11/11、PlayMode 2/2，样本 PlayMode 5/5，无跳过。另运行 `./Tools/Scripts/verify_all.sh`，8 组 .NET 共 132 项通过，Go 竞态测试和门禁通过。样本 Doctor 仍有广告、支付模拟渠道两项警告。

本次导出在微信开发者工具 Stable 2.01.2510280 和抖音开发者工具 4.5.6 分别复测 Meteor。开发包的 Wasm 和数据文件已与 Unity 输出比对，微信先解压 Brotli。除分包外的导出目录分别为 1,237,413 和 844,899 字节。该统计不能证明平台打包、真机内存和 10 MB 存储配额达标。其他入口保留各自版本的实测记录。

## 玩家可直接操作的入口

优先使用 [Samples 示例大厅](#menu-1-示例大厅)。当前基线见[解谜回归](#双端解谜回归)、[七项街机玩法回归](#双端-arcade-回归)、[资源与场景回归](#双端资源与场景回归)和[弹窗、调试与配置回归](#双端弹窗调试与配置回归)。以下保留原有入口及历史构建证据，便于回归原有按钮。

| 玩法或入口 | 接入代码 | 测试步骤及预期 | 实测与缺口 |
| --- | --- | --- | --- |
| 合成与回退 | Core/OrbitMergeBoard.cs，Features/OrbitMerge/OrbitMergeUseCase.cs | 新档合成、撤回、再合成。分数 30，金币只发一次，领用记录随 HotProgress 提交 | E 通过。T 从已有 30 分档继续合成、撤销重放后为 60 分、60 金币。W 在 12/13 mini 模拟器合成两次，60 分、60 金币。Pro 机型从 260 金币合成后撤回，60 分、305 金币，重放为 105 分、305 金币，未重复发奖 |
| Line Duel | [Duel-1](#duel-1-三连棋拆分回归)、Core/LineDuel.cs，HCGF.Algorithms.UtilityAI | 按行从零编号，下 0、1、3。AI 下 5、2、8 后胜出，禁止再落子。New Round 重开 | [8f797c45 双端玩家胜与 AI 胜](#微信切窗与原生触摸对照)，E 见 Duel-1 |
| Memory | [MemoryUseCase](Assets/Game/Features/Stages/MemoryUseCase.cs) 和 MemoryPairs | 翻开 16 张牌，按相同字母配对。错配留到下一次点击，八对后锁盘，重开重新洗牌 | [8f797c45 双端回归](#双端解谜回归)。历史记录见下述结果。E 通过。T 首局错配 1 次后 9 次尝试配齐 8 对，显示 All pairs found。W 8 次配齐 8 对 |
| Lights Out | [LightsUseCase](Assets/Game/Features/Stages/LightsUseCase.cs) 和 SwitchGrid | 点击左上及第三行第三列，全灭后进第二关。重试重置步数，边缘不跨行 | [de2f2c3e T 第一关及进阶通过，W 入口未触发](#同版渲染复验-de2f2c3e)。[8f797c45 双端回归](#双端解谜回归)。历史记录见下述结果。E、T 两步通过首关，第二关重置后为 0 步。W 2 步显示 All lights off |
| Cargo 推箱子 | Core/PuzzleRounds.cs 的 CargoRound，[MoveHistory](Assets/Game/Bootstrap/Gameplay/MoveHistory.cs)，Runtime/Commands/CommandHistory.cs | 首关点 5、Undo、Redo、6，Next Level 后点 9、13、14、10、6。两次显示 Delivered!。撤销后改走应清除 Redo | [8f797c45 双端回归](#双端解谜回归)。历史记录见下述结果。E 覆盖跨行、分支、换关及两次交付。T 实测 2 步和 5 步，vibrateShort:ok。W 在 mini 上两关 2 步和 5 步，Pro 首关 2 步，均在初始化时先点过画布 |
| Meteor 陨石防线 | Core/PuzzleRounds.cs 的 MeteorDefense，OrbitMergeUseCase.PlayCell | 首关点最右炮台 6 次应失败。Continue 后从左到右 A 至 D，点 AAB、BBC、CCD、DDA，清场后进入第 2 关，回到 Merge 分数不变 | E 四关各 12 发通过，终局拒绝输入。E、W、T 实测首关失败、重试、8/8、进入第 2 关，返回后 W 保留 105 分、305 金币，T 保留 60 分、260 金币 |
| Live Ops → Popup Tour | Features/OrbitMerge/GuideView.cs、Bootstrap/OrbitMergeLifetimeScope.cs | 点击遮罩外层的 Merge 不穿透，Got it 依次显示 01、02、03，重开后 Skip tour 直接返回 | E/W/T，见 Popup Tour 回归 |
| Live Ops → Config Lab 表引用 | Features/OrbitMerge/ConfigPanel.cs、Core/Configs/Generated | Table 连点三次，核对 50 coins、80 coins、5 gems | E/W/T 核对三行，见 Config Lab 回归记录 |
| Config Lab 配置覆盖 | Bootstrap/MeteorPolicy.cs、Modules/Config/FiveLayerRemoteConfigService.cs | V1、99、NaN、Empty 得 3、3、3、2。V1、Freeze、V2 仍为 3。Kill 后无法进入，Allow、Thaw 得 4，Undo 得 3 | E/W/T 通过本地模拟载荷验证。另见文首本机 BFF 回归 |
| Config Lab 分组与首次曝光 | Bootstrap/MeteorPolicy.cs、OrbitMergeUseCase.StartRound、Core/PuzzleRounds.cs | A/B 分组后 Play，观察 5 或 6 发下落。First 显示首次记录，Exit AB 回退。重启再参加，记录不变 | E 验证 2–6 发间隔均可通关。W/T 均以 B 组通关，重启保留首次记录 |
| Live Ops → Sound Lab 资源租约 | Bootstrap/SoundBindings.cs、Features/OrbitMerge/SoundPanel.cs | Warm、Hold、Trim、Free、Trim，缓存和引用依次为 2/0、2/1、1/1、1/0、0/0。Fail 后 Retry 成功，Cancel 在加载前取消 | E 全序列通过。W/T 见两轮实测。并发取消仅 .NET |
| Sound Lab 音频 | Features/OrbitMerge/SoundPanel.cs、Modules/Audio/AudioServices.cs | Loop、Pop 播放，M Vol、S Vol 各调低一档，Music、SFX 关闭。重开后恢复开关和音量。Stop 仅停音乐，Drop 释放全部音频 | E 验证组件与偏好，W/T 实际录音和重启验证见两轮记录。真实系统中断和后台恢复待验 |
| Trail → Trim Pool | Bootstrap/TrailMarkers.cs、Resources/OrbitTrailMarker.prefab | 首步 Pool 1/3，清理后 1/0，重开复用，卸载后租约归零 | E/W/T，见 Trail 预制体回归 |
| Live Ops → Trail | Core/TrailRound.cs、Bootstrap/TrailStage.cs、Scenes/OrbitTrail.unity | 取消、加载、一笔覆盖 14 格、卸载和重进 | E/W/T，见 Trail 附加场景回归 |
| Live Ops → Vault | Bootstrap/VaultLab.cs、Bootstrap/OrbitMergeLifetimeScope.cs | 回拨消耗、满额扣回、余额不足、溢出、流水与限时钥匙。恢复间隔 60 秒 | E/W/T 旧版单账号，新增[切号 E/T 通过，W 未验](#基线-f0e2ad0c) |
| Live Ops → Debug Lab → BFF | Bootstrap/DebugLab.cs、Bootstrap/OrbitMergeLifetimeScope.cs | 加一天模拟偏移后联网校时，实验时钟保持不变，游戏时钟更新 | 见本机 Go 校时 |
| Live Ops → Debug Lab | Bootstrap/DebugLab.cs、Features/OrbitMerge/OrbitMergeUseCase.cs | Bind、Run、Swap、Run 累计 6 分，Drop 后无法调用。校时后修改墙钟不能重复领取 | 见 Debug Lab 回归 |
| Save Lab → Move A to B | Bootstrap/SaveLab.cs | Seed、Device、Archive、Ledger 后迁移。B 升级到 v2，A 只保留共享设备计数 | 见游客迁移 |
| Save Lab → Cloud Move | Bootstrap/SaveLab.cs | 同编号重放，游客 v0、目标 v1，载荷一致，旧写入被拒 | [E/T 与 G 迁移重放](#基线-25e42b20)、[GuestFence-1](#guestfence-1-游客迁移与旧客户端) |
| Live Ops → Save Lab → Rail Yard | Core/RailYard.cs、Bootstrap/RailLab.cs | 四轨移箱，按 ABCD、ACBDABCD 分别通关并清空任务 | 见 Rail Yard 回归 |
| Live Ops → Save Lab → Sessions | Bootstrap/SessionLab.cs、Runtime/Lifecycle/PlayerSessionService.cs | Hold → Wait → B → Finish → Deliver 两次均拒绝，Check 检查 Watch 后取消的作用域 | 见 Sessions 回归 |
| Live Ops → Save Lab | Bootstrap/SaveLab.cs、Bootstrap/OrbitMergeLifetimeScope.cs | Seed、Upgrade、+10、Reload、Damage 应从 20 回到 10，Stars 1 | E/W/T 见 Save Lab 回归 |
| Live Ops → Forge Duel | Core/ForgeRound.cs、Bootstrap/Gameplay/ForgeTurn.cs | Charge、Fire、Fire 撤销，改为 Shield 后重试。按 README 挑战三关 | [E/W/T 本轮回滚](#forge-逐招回滚)与[历史三关](#forge-duel-三步连招) |
| Live Ops → Beacon | Core/BeaconRound.cs、Bootstrap/Gameplay/BeaconSession.cs、Bootstrap/OrbitMergeLifetimeScope.cs | 0、1、2、3、7、11、15、14 命中获胜，暂停禁用棋盘，三次超时或误点失败 | E/W/T，见 Beacon 回归 |
| Live Ops → Snake | Core/PuzzleRounds.cs 的 SnakeRound、[SnakeBody](Assets/Game/Bootstrap/Gameplay/SnakeBody.cs) | 2、1 撞身，New Round 显示 Reused 2。2、3 后点 4 不跨行，再点 7、6、5、9、8、12、13、14。预期 Fruit 5/5、Length 7、Reused 7，完成后停止移动 | E/W/T 撞身后显示 Collision，重开复用 2 节，通关显示 Feast complete!。W/T 实测 5/5、长度 7、复用 7 |
| Live Ops 入场与玩法 | Bootstrap/LiveOpsBindings.cs、Features/OrbitMerge/LiveOpsPanel.cs、OrbitMergeUseCase.PlayCell | 选 Live Ops 看进度，通关后返回看 Quest、XP 和 Event。+Run 模拟一次进度 | E/W/T。两端均实玩 Lights Out，按 0、10 通关。W 另用一次 +Run，T 另用两次（其中一次 Early） |
| Daily 与 Gift | Features/CheckIn/CheckInFeature.cs、Features/Offer/OfferFeature.cs | 每 UTC 日各领一次 10 和 5 金币，Stats 显示两项计数，再领不增加 | E/W/T。W 305→320，T 260→275，Stats 两项均为 1 |
| Quest、Pass、VIP | Features/Quest/QuestFeature.cs、Features/BattlePass/BattlePassFeature.cs | 进度不足时拒领，通关两次领 20 和 30 金币。无对应付费战令权益时 VIP 被拒 | E 进度不足拒领。E/W/T 达标后领取，已有免广告权益仍返回 premium_required |
| Early、Open、Grace、End 和 Prize | Features/LimitedEvent/LimitedEventFeature.cs | Early 的 +Run 不计活动分。Open 得 2 分。End 拒领，Grace 可领一次 40 金币 | E/T Early 返回 event_not_active。E/W/T End 返回 event_closed，Grace 领取成功 |
| Free、Swap、Bag | Features/OrbitMerge/LiveOpsPanel.cs 的 TapAsync、OpportunityOrchestrator.cs | 无金币时拒兑。Free 得 1 体力，Swap 扣 10 免费金币得 2 体力。重启后重复点击不重复扣发 | E 空余额返回 insufficient_balance。E/W/T 七项合计净增 95 金币和 3 体力，重启无重复扣发 |
| 主界面和输入 | Editor/OrbitMergeSceneBuilder.cs，Features/OrbitMerge/OrbitMergeHudPresenter.cs 和 OrbitMergeHudViewBehaviour | 点击各模式并返回，合成进度不变。窄屏不裁切，事件只触发一次 | E 七玩法中心射线测试通过。T 可操作。W 两机型在初始化时点击画布后可操作，六玩法版本在 Loaded 后首次点击 Meteor 及轻拖均无响应，重编并在初始化中点击后可进入 |
| 中英切换 | Bootstrap/OrbitMergeLifetimeScope.cs，Configs/Localization | 切换后标题出现「金币」，切回 Coins。表和语言使用序列化 TextAsset | 旧版本 W 重启回英文。改用 OrbitPreferences 后 E、W、T 重新加载保留中文，E 再次切回英文。仅展示局部翻译 |
| Privacy → Allow、Watch Rewarded Ad | [PrivacyChoicePresenter](Assets/Game/Features/OrbitMerge/PrivacyChoice.cs)、OrbitMergeUseCase.GrantPrivacyConsent、WatchRewardedDoubleCoinsAsync | 同意前不初始化三方服务，授权后完整模拟观看增加 200 金币 | E、T、W 开发模拟到账。T 未同意返回 consent_required，授权后 60 → 260。E、W、T 撤销后再次点击未发奖，W、T 显示 consent_required。Ad Lab 已验模拟重复回调，真实渠道待验 |
| Show Interstitial | OrbitMergeUseCase.TryInterstitialAsync | 对照广告频控、免广告权益和拒绝原因 | T 激励后立即点击显示 policy_suppressed。待查策略追踪、各规则命中 |
| Buy No-Ads Pack | Bootstrap/OrbitMergeLifetimeScope.cs 内 FlagshipProductCatalogSource，OrbitMergeUseCase.BuyNoAdsPackAsync | 从表加载 SKU，模拟订单生效并重载，权益保留 | [重复购买回归](#免广告包重复购买与取消)。E、T、W 模拟通过。T 刷新后 NoAds=True 且 PaidGems=100。退款、补单及真实渠道待验 |
| Save Lab → Race | Bootstrap/CloudRace.cs | 连续点击观察分桶冲突、重试拦截、徽章合并与核验 | [六步与权限拒绝](#基线-7f0c7b45) |
| Cloud Sync CAS | OrbitMergeUseCase.SyncCloudAsync，Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.EndToEnd.cs | 通过脚本启动本地 BFF。点击同步后读回 score=30 和 merges=1。旧版本冲突，另一账号不可见 | E+G 六玩法构建通过。T 显示 Cloud synced v2，W 显示 Cloud synced v1，均使用开发模拟。新版合成棋盘恢复见文首 |
| Buzz 和强度 | OrbitMergeUseCase.ChangePreference，Modules/Platform/DefaultPlatformServices.cs | Normal 切换 Strong，关闭振动，重启。开启时请求触感 | E、W、T 重启保留 Strong。T 关闭后解谜无振动日志，再开启收到 vibrateShort:ok。真机触感待验 |
| Inbox、News | OrbitMergeUseCase.ChangePreference，Modules/UI/RedDotService.cs | 点 Inbox、News、Inbox，Home 从 3 归零，子项变灰。再点空项新增 1 | E、W、T 清零，E 重新新增。W、T 重启恢复演示初值 3 |
| Queue、Flush | Features/OrbitMerge/OrbitMergeUseCase.cs 的 ChangePreference，Bootstrap/OrbitMergeLifetimeScope.cs 的 LocalEventMonitor | 未授权 Queue 应被拒绝。授权后排队两次，Flush 显示 2 条、脱敏 2 条，再次 Flush 两项归零 | E、W、T 通过。另排队 16 次并重载场景或刷新模拟器，Flush 后 16 条均脱敏，撤销后拒收。本地接收器模拟离线，未接第三方服务 |
| 本地 HTTP 开发包 | Editor/OrbitMergeSceneBuilder.ConfigureDevelopmentPlayer，Bootstrap/OrbitMergeLifetimeScope，Tools/ToolingCore/Modules/TransactionalPlanExecutor | 按 README 指定回环端口并点 Cloud Sync CAS，核对数据库版本和内容 | W+G 成功，空库写入 HotProgress v1，score=60 和 merges=2。W 重启后再合成，提交旧版本收到 HTTP 409，PreferLocalOverwrite 重试成功，界面显示 Cloud synced v2，SQLite 读回 score=105 和 merges=3。T 首次鉴权被工具拒绝，21100 仅允许 HTTPS，未写入 |
| 冷启动恢复 | Bootstrap/OrbitMergeLifetimeScope.cs，Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs | 合成后重启，验证钱包、棋盘、隐私和已领取状态 | E 场景重载通过。T 旧 FileBucketStore 刷新丢档，切换抖音 KV 后刷新恢复 60 分、260 金币、授权和模拟权益。W 切换模拟机型重启后同样为 60 分、260 金币、100 付费钻石，授权和免广告均为 True |

## 停用调试模块的独立对照

2026-12-26，独立副本，实验后采集的输入指纹为 `051d90c4`。与默认 `d827c633` 的输入差异 (`ValidationEvidence/051d90c4/Input-delta.txt`, pruned)为分析器构建、装配选择、生成测试、档案和依赖锁。未更改默认样本装配。[预览与操作步骤](README.md#复验停用调试模块) · [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) · [Debug Lab](Assets/Game/Bootstrap/DebugLab.cs)

| 检查 | 预期 | 实测 |
| --- | --- | --- |
| CLI 预览停用 runtime.core 和 monetization.core | 拒绝停用核心和破坏广告依赖的变更 | 两者均 BLOCK，后者点名 ads 所需的 MonetizationFulfillmentService。仅预览 |
| CLI 应用停用 hcgf.debug，Unity 进入 Debug Lab → Modules | 停用项只在末尾显示，Boot 仍能翻页 | PlayMode 日志 (`ValidationEvidence/051d90c4/Editor-summary.txt`, pruned) 为 12 registered、1 disabled。逐项核查 Enabled 和 Deactivated，Boot 显示编译选择 |
| Bind、Run、BFF、返回 Merge | 调试服务关闭，校时锚点不变，棋盘不变 | 44 项样本测试 (`ValidationEvidence/051d90c4/PlayMode-cases.txt`, pruned)和三阶段补发通过。停用分支断言 Debug off、时钟锚点 0、故障读取委托为空。此分支不计作联网校时成功 |

该变体只在 Editor 运行。小游戏与正式渠道未验停用装配。

## 源码能力追踪

[5f03bf4 增量回归](ValidationEvidence/5fdfec5a/Runtime.txt)覆盖 D070、D073 所在桥的构建与加载检查。[三端输入及依赖一致](ValidationEvidence/5fdfec5a/Compare.txt)，[Samples 和 Go](ValidationEvidence/5fdfec5a/Editor.txt)通过 57 项及 3 次发奖重启。[抖音](ValidationEvidence/5fdfec5a/Douyin-summary.txt)与[微信](ValidationEvidence/5fdfec5a/WeChat-summary.txt)均完成 IL2CPP 导出及分包校验。两端均打开示例大厅。[同版双端与 Go 联调](ValidationEvidence/5fdfec5a/CloudSync.txt)中，微信写入 v1，抖音超时重试后遇到版本冲突，读回匹配后写入 v2。正式登录和分享未验。

2026-12-28 桥接基线 `d7fff3a`，抖音导出配置 `7fb4b90`。按[137 项行为](DevelopmentCoverage.md)核对用法与断言，按[185 个文件](CapabilitySources.md)反查公开类与方法。[CLI 实录](ValidationEvidence/DevelopmentIntegration/CLI.txt)含建项、功能生成、规划、令牌校验、恢复、升级拒绝、同步、导表与锁校验。以下旧表的时间与平台范围不扩大。

[c7fd8ed4 迁移保护](#基线-c7fd8ed4)补测旧账号商业写入、待处理订单和迟到回调。[520d52e2 回执修复](#基线-520d52e2)补测权威奖励与本地提交顺序。[0e4b1e3f 补测](#基线-0e4b1e3f)覆盖 Studio、资源预检、默认门禁、双端首触、三连棋、Trail 和微信本地服务故障恢复。下表保留 10e32b5 / fd11fbb1 的逐项记录，未列入补测的路径不算本轮通过。

[接口、派生类型和实现文件](SourceIndex.md)按源码反查，[注册项](#模块与提供者源码索引)按装配反查，[操作手册](README.md)按玩家路径反查。以下按机制分组。分组内只认已描述的断言，不把单条路径扩展成同组所有方法通过。可在证据中搜索列出的用例前缀。

- 历史 ea6b97f2 Unity 汇总 (`ValidationEvidence/ea6b97f2/Editor.txt`, pruned)列出脚本实际核对的用例，完整离线结果按名称查阅 218 项 .NET 与 33 项 Go 测试 (`ValidationEvidence/ea6b97f2/Offline-cases.txt`, pruned)。源码索引核对只证明引用可定位。
- 以下表内未单列版本的行沿用 fd11fbb1。E 指该版 Editor 样本用例 (`ValidationEvidence/fd11fbb1/PlayMode-cases.txt`, pruned)，跨进程及服务端观测见 Unity 日志 (`ValidationEvidence/fd11fbb1/Editor-summary.txt`, pruned)。W、T 指[该版开发者工具](#基线-fd11fbb1)，G 指本机 Go。N 指离线用例 (`ValidationEvidence/fd11fbb1/Offline-cases.txt`, pruned)，只证明指定测试通过。开发登录、模拟支付和实验时钟不等于生产环境。
- 运行期未列出的 E、W、T 均未在本轮对该项作断言。G 只适用于网络、服务端和远端数据交互，本地机制无服务调用。平台专属行只验对应宿主，原生平台须另构建。编辑器、CLI、构建门禁和服务端单测无小游戏内入口。旧记录用于复现，版本未对齐时不算本轮实测。

### 启动、底层机制与可选实现

| 能力与实现 | Samples 接入或缺口 | 正常、异常与恢复标准 | 本轮证据和限制 |
| --- | --- | --- | --- |
| [模块与提供者](SourceIndex.md#module)、生成清单、DI | [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) → Debug Lab | 查模块和启动阶段，在隔离副本停用 Debug，缺依赖时须阻断 | E ActiveModules、DebugLab 确认 13/0。N DeactivateModule、HCGF013。停用版见[历史](#停用调试模块的独立对照) |
| [平台设置覆盖](../../Packages/com.hcgf.framework/Runtime/Settings/RuntimeSettingsRegistry.cs) | [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注册基础值与覆盖，Live Ops → Debug Lab → Profile | 顺序切换基础、微信、抖音、抖音开发和实际设置，核对 150、240、300、400 ms 及平台回退。切换时清空队列 | E DebugLab、N RuntimeSettingsRegistry。W/T 本轮只核对实装值，逐档预览见 [dc50e133](#基线-dc50e133)。另见 [D014](DevelopmentCoverage.md)，E 外部资产保存、卸载、重读、优先级与空项回退通过 |
| [分阶段启动](../../Packages/com.hcgf.framework/Runtime/Bootstrap/StagedBootPipeline.cs)、就绪状态 | [启动入口](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)、Debug Lab | 正常显示启动耗时。未授权不应启动三方 SDK。注入依赖环应拒绝并报告 | E DebugLab。N StagedBoot、CapabilityReadiness。无真实三方初始化证据 |
| [会话、生命周期、事件](SourceIndex.md#lifecycle) | [Sessions](Assets/Game/Bootstrap/SessionLab.cs)、[Rail Yard](Assets/Game/Bootstrap/RailLab.cs) | Hold、Wait、切 B、完成旧回调，不能改 B。运输途中切号，旧订阅与排队任务应释放 | E SessionLab、RailYard。W 完整重载首触成功，普通编译失败，重载后可操作。N MultiProviderFanout、ShutdownCoordinator，退出故障隔离仅离线 |
| [定时器与状态机](Assets/Game/Bootstrap/Gameplay/BeaconSession.cs) | Live Ops → Beacon，连续点 0、1、2、3、7、11、15、14 | 暂停冻结，超时重开可胜，退出不得残留计时。回调中移除并新建定时器不得提前执行 | E Beacon。N TimerService。真机系统挂起未验 |
| [可信时钟与调试命令](Assets/Game/Bootstrap/DebugLab.cs) | Live Ops → Debug Lab，Bind、Run、Swap、Run、Drop | 累计 6，释放后命令不可执行。BFF 校时不能改变独立实验时钟 | E DebugLab，E+G DebugLab_LocalGoTime。N TrustedClock、Debug_CommandRegistry。未验生产鉴权 |
| [命令历史](../../Packages/com.hcgf.framework/Runtime/Commands/CommandHistory.cs) | Cargo → 5、Undo、Redo、Undo、0 | 还原移动，新分支使旧重做失效。事务取消须回滚 | a2966ca3 E 旗舰用例 (`ValidationEvidence/a2966ca3/PlayMode-cases.txt`, pruned) 断言越行无效、改走后 Redo no、重复交付不增进度、两关 Delivered。[W/T 同一玩法基线两关](#微信重载与三端玩法对照)，[W/T 7c62098f](#基线-7c62098f) 首关两步交付，改走后旧分支失效。N Commands_Composite |
| [异步组合与队列](Assets/Game/Bootstrap/Gameplay/ForgeTurn.cs) | Forge Duel → Charge、Fire、Fire，改用 Shield 重试，再试 Stop | 能量不足回滚整个回合，取消保留计划，不能执行遗留反击 | [E/W/T 逐招回滚与重试](#forge-逐招回滚)。N Commands_LastStep、Commands_ThrowingGuard。Queue_BrokenObserver 仅覆盖 SerialAsyncQueue，CommandQueue 故障另见 [7c62098f](#命令结果与恢复) |
| [命令结果与监听器](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs) | 正常入口为 Forge Duel、Cargo、Debug Lab → Buffer。异常注入见 [Commands_FailingListenersCannotChangeOutcome](../../Tools/DotNet/Tests/HCGF.Runtime.Tests/Program.cs) | 首个监听器抛错，次个仍收到实际结果。失败命令原异常不变，续跑仅执行剩余命令。历史可撤销和重做，过期通知中退订后不再收到执行通知 | 7c62098f 离线回归。E/W/T 玩家入口未注入监听器故障，无 Go 依赖 |
| [输入缓冲](../../Packages/com.hcgf.framework/Runtime/Commands/CommandBuffer.cs) | [Debug Lab](Assets/Game/Bootstrap/DebugLab.cs) → Buffer 三次 | 满队列 A/B，短期 B 到期，加入 C 仍应执行 A。C 到期后只执行 D，待处理数依次 2、1、0。换 Profile 或 Reset 清空 | E DebugLab，N Commands_MixedExpiry 修复前错误淘汰 A，修复后通过。使用可控时钟 |
| [回退、确定性、饱和计数](SourceIndex.md#kernel) | [棋盘](Assets/Game/Core/OrbitMergeBoard.cs)、[关卡](Assets/Game/Core/PuzzleRounds.cs)、LimitedEvent | 合成后撤销，重复种子重开，活动计数接近上限不可翻负 | E StandaloneFlagshipScene 主流程。N D003、D007–D009、D099–D103 补测非法范围、零快照和饱和边界 |
| [Utility AI](Assets/Game/Core/LineDuel.cs) | Line Duel。点 1、2、3，重复末格 | 玩家胜利只结算一次。另构造需防守的局面检查 AI，评分异常应允许重试 | E Duel 两项，W/T 三局累计值和持久化通过。N GameplayKit_UtilityAI 检查异常重试与分配 |
| [资源、场景和池](SourceIndex.md#asset) | [Trail](Assets/Game/Bootstrap/TrailStage.cs)、[标记池](Assets/Game/Bootstrap/TrailMarkers.cs)、Slide、Snake | 并发取同一预制体，取消一方，另一方可用。卸载再进，预热中释放后不得回填 | E Assets_Concurrent、Pool、Trail。N ObjectPool。E IPoolable 回调异常与再租恢复通过。W/T Trail 与 Snake，[T 工具派发内存告警](#抖音宿主内存告警)。真机压力未验 |
| [YooAsset](Assets/Game/Optional/YooTrail/YooTrail.cs) | [可选装配](README.md#trail-离线实体包)与[本机服务](README.md#trail-本机下载与缓存) | 预载标签、暂停、恢复。使主备返回 503，再恢复服务，只补缺失包并重启复用 | [本轮安装器实测](#基线-6d64a876)。E 另装 2.3.18，历史离线 (`ValidationEvidence/fd11fbb1/YooAsset-offline.txt`, pruned)、本机 HTTP (`ValidationEvidence/fd11fbb1/YooAsset-remote.txt`, pruned)实测。N YooAsset_InitProfileSelector。未验公网 CDN |
| [存档、迁移、幂等](SourceIndex.md#save) | [Save Lab](Assets/Game/Bootstrap/SaveLab.cs) → Seed、Upgrade、+10、Reload、Damage、Retry，另走 Move A to B | 坏槽回退，写入不确定时只允许原事务重试，迁移不能覆盖已有目标 | E SaveLab 两项为实验存储，N Save_Indeterminate、Save_UnknownModuleKey。W/T 重启保留三局进度，非容量耗尽测试 |
| [IConfigReferenceValidator](../../Packages/com.hcgf.framework/Contracts/ConfigContracts.cs#L8) | Live Ops → Config Lab → [Test Refs](Assets/Game/Bootstrap/ReferenceTrial.cs) 连点三次 | 坏引用、校验中取消均保留两张旧表。修复后重试一起切换。Table 仍读游戏配置 | [dfe2d9c7](#基线-dfe2d9c7) 隔离内存载荷。G 不参与 |
| [配置与本地化](SourceIndex.md#config) | [Config Lab](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) → V1、BFF 503、Fetch 两次、Undo，主界面切语言 | 失败保留旧值，同版重放不挤掉回滚点。切语言后刷新文案 | E ConfigLab、E+G LocalGoBff_ConfigLab，N Config_AtomicLoad。跨表失败恢复见 Test Refs，未复测全部文案 |
| [UI 与表现层](SourceIndex.md#ui) | [大厅](Assets/Game/Features/SampleMenu/SampleMenuPresenter.cs)、Popup Tour、Cancel UI | 缓存重开，取消异步打开后不得弹出旧窗口。调整安全区检查按钮可点 | E SamplesMenu、PopupProbe、PopupTour、Hud。N UI_Fullscreen。E D048–D055、D127 已验证两种转场、绑定、裁剪和 R3。物理返回键待真机 |
| [音频与触感](Assets/Game/Bootstrap/SoundBindings.cs) | Sound Lab 循环、静音、中断、释放，Line Duel 连击 | 中断配对，无重复播放。节流后仍可触发 | E 主流程和 Prism。[W/T 触感回执](#双端触感回归)。N Audio_DualFlag。未验证真机听感与振感 |
| [运营模板](../../Tools/Templates/Features) | [Live Ops](Assets/Game/Bootstrap/LiveOpsBindings.cs) → Daily、Gift、Quest、Pass、VIP、Prize | 每日奖励不重领，未达标和无权益拒绝，活动从 Open 切 Grace 再 End，结算一次 | N LiveOps_SixRetainedKits 验证五类领取、同号和换号重试及余额，详见 D099–D103。W/T 当轮仅成长计数 |

### 商业、平台和服务

| 能力与实现 | Samples 入口与复验步骤 | 关键判断与本轮证据 |
| --- | --- | --- |
| [授权、归因与追踪](SourceIndex.md#analytics) | [Events](Assets/Game/Bootstrap/EventLab.cs) → 拒绝、Queue、允许、断网、Flush、重载、撤权 | E EventLab 观察本地批次，N Analytics_Revocation、OperationTracer。应脱敏、重放不重复，撤权清队列。真实接收端与 SDK 受阻 |
| [广告策略与报价](SourceIndex.md#monetization) | [Ad Lab](Assets/Game/Bootstrap/AdLab.cs) → 拒绝 Watch，授权后 Lost、Retry、Replay | E AdLab 模拟报价与横幅，N AdDispatch。撤权不得开始展示，重复回调只领一次。缺真实广告位 |
| [机会编排](Assets/Game/Features/OrbitMerge/SummitPanel.cs) | Summit → 选择补给后改选，余额不足时重试 | E Summit 验证互斥与预算，商店结算为模拟。未证明平台购买闭环 |
| [双账本](Assets/Game/Bootstrap/VaultLab.cs) | Vault 双路径见文首，另试 Paid only 超余额、Gift 4 溢出、Key 重复和 Prune | E Vault，W/T 复验扣回后重载。N Regen_Clawback。真实付费余额必须经远端权威接口 |
| [录制、侧边栏、登录与分享](Assets/Game/Features/OrbitMerge/DevicePanel.cs) | Device → Record、Stop、Status、Discard、Sidebar，检查不支持时返回和退出清理 | E Device 为不支持路径。[T 模拟器录制、侧边栏跳转与回流通过，W 不可用降级](#基线-a2966ca3)。[双端桥接专项](ValidationEvidence/DevelopmentIntegration/Bridge.txt)验证已取消的登录与分享不发起宿主请求，迟到回调不影响重试。[调用代码](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/PlatformRequestTests.cs)使用替身，缺真实登录、分享与真机文件复验 |
| [原生渠道](../../Packages/com.hcgf.adapter.native/Runtime/NativePlatformAdapters.cs) | [可选实验](#原生收据确认回归)使用模拟商店委托，默认未装配 Android/iOS 商店和平台委托。注入前查登录、分享、商品元数据、购买就绪状态，再接测试商店 | 无委托应返回 NotReady 或 NotInstalled。N Adapters_Native 只覆盖协议与能力。需原生构建、签名、授权账号、渠道 SDK 与回执验证 |
| [HTTP 与会话](SourceIndex.md#network) | [本机 Go 联调](README.md#本机-go-联调)，检查 /healthz、/v1/time、/v1/auth/session 和 /v1/dev/meteor。切号再请求，禁用开发接口后重试 | E+G LocalGoBff_Session、ConfigLab，W+G 回环测试，[T+G 调试通过，正式域名受阻](#抖音本机联调补测)。N Network_SameOrigin、TestDevMeteorConfig。G 另验健康检查和缺验证器拒绝，未验生产身份和公网配置 |
| [云存档](SourceIndex.md#cloudsave) | [Race](Assets/Game/Bootstrap/CloudRace.cs) 经 /v1/save 读写，旧版本提交后合并再读。Save Lab → Cloud Move 经 /v1/account/migrate-guest 重放 | E+G 冲突及隔离通过，[W/T 同版迁移、冲突与恢复](#基线-6c29a99f)通过。N TestGuestMigration、TestCloudSaveCAS。[本轮](#基线-7f0c7b45)补验 C/D 拒绝。[PUT/POST 对照](#go-存档必填字段与权益对照)通过，正式凭证、完整迁移仍待验 |
| [预下单与验单](Assets/Game/Bootstrap/OrderLab.cs) | Order Lab → Catalog、Bundle。GET /v1/monetization/catalog，/v1/iap 下 precreate、verify-receipt、webhook/push、orders/:orderId、refund。试错单回执、丢确认、退款重放 | E+G OrderLab 与隔离脚本确认推送和退款，N TestReceiptBound、TestRefund。未接商店签名、真实支付回调或预下单渠道 |
| [履约与权益](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/MonetizationFulfillmentService.cs) | Order Lab → Mixed、Resume Grant。核对 /v1/monetization/rewards/fulfill、/v1/wallet/:itemId、/v1/monetization/state 和 /v1/account/entitlements。远端确认后重启 | E+G GrantStart、Resume、Done 只发 1 次。N Mixed_RemoteRetry、TestMonetizationV2。[两个权益别名对照](#go-存档必填字段与权益对照)通过，真实订单来源受阻 |

[Go 路由](../../Server/hcgf-bff/internal/httpapi/router.go)与[数据层](../../Server/hcgf-bff/internal/store)用相同基线构建。上述服务行列出复验路径，未逐请求捕获的接口不据此单独判为联调通过。

### 开发工具

| 源码与入口 | 在隔离副本操作与预期 | 证据边界 |
| --- | --- | --- |
| [Codegen](../../Tools/DotNet/HCGF.Codegen)、[门禁](../../Tools/DotNet/HCGF.BaselineGate) | verify_all.sh 重建分析器，注入循环依赖、跨层引用，预期诊断，恢复后重新编译 | N Codegen、BaselineGate。E 启动读生成注册表。其他 IDE 不适用 |
| [平台选择](../../Packages/com.hcgf.framework/Tools/ToolingCore/Modules/TransactionalPlanExecutor.cs)、[预检脚本](../../Tools/Verification/WebGL/OrbitPlayerPreflight.cs) | 隔离 SDK 工程缺选择时复现 HCGF004，旧版全局选择触发 Editor HCGF005。重新预览并应用带条件的选择，核对编译参数与输出 | [9cc0889d 双端非开发脚本](#双端非开发脚本复验)通过。仅验证 Unity 编译，不涉及开发者工具运行或 Go 网络 |
| [CLI](../../Tools/DotNet/HCGF.Cli/Program.cs)、[ToolingCore](../../Packages/com.hcgf.framework/Tools/ToolingCore) | 对副本运行 scan、modules、config check、lock --verify、ownership、doctor、platform validate。篡改锁和配置应阻断，恢复后再验 | 本轮脚本验证 Samples 锁、归属、配置、Doctor、平台。N GenericModuleEngine、LockManifest、Platforms_FourProfiles。未逐个执行 CLI 子命令 |
| [建项与升级](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding) | create-game、create-feature 后检查模板与归属。upgrade 制造冲突应停止，回滚后检查用户文件。平台同步不得覆盖受保护内容 | [CLI 与 E 功能生成](#基线-ce805c20)，[Samples 升级与回滚](#独立工程升级演练)，[四端目标与旧引用拦截](#四端同步与目标工程)，[发布检查与恢复](#目标工程发布检查)，N Scaffolding、Upgrade_Shadow、Platforms_FourProfiles。未验用户工程原地升级 |
| [Studio](../../Packages/com.hcgf.framework/Tools/Editor) | 在隔离工程打开建项和模块窗口，对照 CLI 计划。验证构建预处理拒绝 Release 模拟渠道，再用正式配置复验 | 见[Studio 和资源预算](#studio-和资源预算)。主工程可视化预览，Samples 菜单和发布预检已验，签名与平台后处理待验 |
| [隔离脚本](../../Tools/Scripts)、[导出核验](../../Tools/Verification) | 跑 all，再按 README 导出两端，比较输入、依赖、Player 和工具副本。哈希不一致时停止验收 | 三端已比对。W/T 已核对工具副本与 Player。仍须核对平台实际首包和真机资源 |

### 间接使用和未接入的接口

[源码反查](SourceIndex.md)中样本非测试代码未直接命名的 34 个接口按路径归组。第一列链接到契约，具体实现见反查表第三列。第二列含待执行步骤，第三列限定已取得的证据。需要注入故障或替换实现的步骤只在隔离测试中执行。

| 契约 | 入口、验证与失败恢复 | 已验证范围和缺口 |
| --- | --- | --- |
| [IModuleInstallContext](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L88)、[IHcgfModuleInstaller](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L95)、[IHcgfProviderInstaller](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L100)、[IHcgfAssemblyManifest](../../Packages/com.hcgf.framework/Contracts/ModuleContracts.cs#L109) | Debug Lab → Modules，核对生成清单与启动服务。隔离副本停用被依赖模块，重新生成时应报告 HCGF006 | E ActiveModules 及 N StageAB、DeactivateModule。未逐项替换每个提供者 |
| [IBootStep](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L23)、[IDependentBootStep](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L36) | Debug Lab → Boot 核对启动阶段。为带依赖步骤构造环并拒绝未授权启动 | N StagedBoot。E 只看启动结果，未在小游戏注入依赖环 |
| [ICapabilityReadiness](../../Packages/com.hcgf.framework/Contracts/LifecycleContracts.cs#L84)、[IDebugCommandRegistry](../../Packages/com.hcgf.framework/Contracts/DebugContracts.cs#L24) | Debug Lab 查询广告就绪状态。Bind、Swap、Drop 后旧命令不可执行，发布版不允许开发绑定 | E DebugLab、N Debug_ReleaseInstaller。渠道就绪未验 |
| [IAsyncCommand](../../Packages/com.hcgf.framework/Runtime/Commands/CommandContracts.cs#L26) | Forge Duel 通过 ForgeTurn.Step 实现 IAsyncUndoableCommand。执行中停止再重开，撤销后状态一致 | [E 逐招失败和停止、W/T 回滚与重试](#forge-逐招回滚)。N 0cecc25 注入同步和异步补偿异常，前序继续撤销，保留原执行异常。失败步骤的影响仍存在 |
| [IHttpService](../../Packages/com.hcgf.framework/Contracts/NetworkContracts.cs#L25)、[IPerRequestHeaderHttpService](../../Packages/com.hcgf.framework/Contracts/NetworkContracts.cs#L36)、[IHttpTransport](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs#L33)、[IServerTimeSyncSink](../../Packages/com.hcgf.framework/Contracts/TimeContracts.cs#L15) | Debug Lab → BFF，校时不改变实验时钟。错误来源不应带出凭据，断网再恢复 | E+G DebugLab_LocalGoTime，N Network_SameOrigin。[无地址降级](#非开发-il2cpp-导出与无地址降级)。[暂停、取消与迟到响应](#基线-eeb14372)。未验公网 |
| [IBucketedCloudSaveTransport](../../Packages/com.hcgf.framework/Contracts/CloudSaveContracts.cs#L64) | Save Lab → Race，旧版本写入失败后合并，归档递增且不覆盖热档 | [E/W+G 409 后合并，403 后复读](#基线-7f0c7b45)，[W/T 续期与徽章合并](#基线-9fd81c31)，独立账号隔离见 E+G。未验跨真机 |
| [ISyncStorageBridge](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs#L25) | 三连棋胜利后重启。Host Slots 注入丢写检查旧槽，恢复写入再读 | 本轮宿主持久化见文首，[T 静默丢写与 W 容量拒绝](#双槽故障注入)，T 适配器未提供剩余空间 |
| [IPreloadService](../../Packages/com.hcgf.framework/Contracts/AssetContracts.cs#L69) | 可选 Trail，按标签加载，暂停后恢复，缺包重试 | E 可选装配已验缺包恢复。N TagPreloadPauseResume 用本地服务检查暂停积压两项、恢复清空，未在真实 CDN 断言暂停期间零请求 |
| [IPoolable](../../Packages/com.hcgf.framework/Runtime/Pooling/GameObjectPool.cs#L11) | Trail 使用 GameObjectPool。另需带回调的组件，检查租出时父级和位置已设置，归还只清理一次 | [fd11fbb1](#基线-fd11fbb1) 增加测试组件检查定位、回调失败、销毁和恢复。玩家路径展示租还，未挂载异常组件 |
| [IWindowPresenter](../../Packages/com.hcgf.framework/Contracts/UIContracts.cs#L52)、[IFullscreenCullable](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs#L18)、[IViewAttachablePresenter](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs#L26)、[IViewTransition](../../Packages/com.hcgf.framework/Modules/UI/IViewTransition.cs#L11) | Popup Tour → Back、关闭后重开、Cancel UI。全屏关闭应恢复下层，取消不得残留视图 | E PopupTour、PopupProbe 覆盖队列与复用。[IntegrationCoverageTests](Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs) 已验证全屏裁剪、挂接拒绝、内置及 PrimeTween 转场取消和恢复 |
| [IConsentChangeSource](../../Packages/com.hcgf.framework/Contracts/PrivacyContracts.cs#L21)、[IAdPolicyRule](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L164)、[IInterstitialAdService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L226)、[IBannerAdService](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L239) | Ad Lab 撤权、重新授权，检查横幅隐藏和拒绝结果。主界面免广告权益下请求插屏 | E AdLab 模拟、N Ads_NoviceProtection。真实 SDK 与策略组合待验 |
| [IProductCatalog](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L423)、[IStoreProductMetadataProvider](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L415)、[IStoreCheckoutPreflight](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L446)、[IPurchaseOrderQuery](../../Packages/com.hcgf.framework/Contracts/MonetizationContracts.cs#L489) | Order Lab → Catalog、Bundle，检查商品映射和 Pending。缺 SKU 应在渠道调用前拒绝，重启后只补一次 | E+G OrderLab、N ProductCatalog。原生商品信息与两端真实结账预检待验 |
| [ILocalRefundPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L122)、[IEconomyClawbackPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L128)、[IRemoteRewardFulfillmentPort](../../Packages/com.hcgf.framework/Contracts/EconomyContracts.cs#L136) | Order Lab 重放退款，复购权益保留。权威奖励重复请求只入账一次 | [T/G 双进程重复退款与迟到推送](#基线-8ca6888f)，E+G 退款回放，G TestMonetizationV2。[520d52e2](#基线-520d52e2) 已测客户端丢回执与 E+G 中断恢复，未验渠道证明 |
| [IHapticsDriver](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs#L52)、[IDouyinRecorderBridge](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs#L191) | Prism 连续落子检查节流，Device 开始录制再停止或放弃。无能力时应拒绝 | E Prism、Device 降级。[T 录屏和侧边栏](#基线-a2966ca3)。开发工具回执不代表真机振感和可播放文件 |

## 框架能力缺口

每次增加入口时把步骤、预期、结果移入上表。检查来源为 `Packages/com.hcgf.framework/Contracts`、八个包的 Runtime、模块属性以及 Tools/Templates/Features。模块能编译或已注册不能作为交互通过的证据。

| 模块或能力 | 接入位置 | 还需补齐的入口和验收 |
| --- | --- | --- |
| hcgf.runtime.core / 模块装配 | Bootstrap/OrbitMergeLifetimeScope.cs，Runtime/DI、Bootstrap、Settings | Debug Lab 已展示模块、广告能力、编译选择和启动时间。[停用对照](#停用调试模块的独立对照)覆盖非空列表和依赖阻断。Debug Lab → Profile 演示代码注册的覆盖与回退 |
| 会话和生命周期 | Runtime/Lifecycle、Events | Sessions 覆盖本地切号、重登、七级作用域和旧回调。Rail Yard 覆盖释放旧订阅和排队任务。Low Mem 已验样本模拟，[T 工具告警已验](#抖音宿主内存告警)。Beacon 已验 W/T 开发者工具前后台。待测真实平台切号、真机前后台与系统告警 |
| 时间与命令 | Runtime/Time、Commands、StateMachine | Cargo 已覆盖同步命令撤销重做。Beacon 已接定时器和状态机。Debug Lab 已接模拟校时和 E/W 本机校时。Forge Duel 已接命令队列和异步组合撤销。[停服复联](#基线-12b58bb1)已验游戏校时和实验时钟重复领取，[同操作号防重已验](#基线-809a35a5)，[换号与刷新凭据的 G 模拟资格演练](#基线-1f1fdf61)通过，线上活动资格待验 |
| 资源与对象池 | Runtime/Assets、Pooling，com.hcgf.adapter.yooasset | Snake 演示数据池，Trail 接入预制体池。Editor 模拟包及离线实体包已验标签、附加场景、复用与取消。已验离线缺包恢复、本机 HTTP 主地址故障切换与重启缓存。已验主备 503 后重试只补缺失包。待验真机压力、公网 CDN 与设备断网恢复 |
| 存档与迁移 | Runtime/Save | Save Lab 默认采用内存存储，Host Slots 直连 W/T 宿主。[63eca473](#宿主存档与换设备恢复) 已覆盖宿主跨启动和 W 注入丢写。另见[双槽故障注入](#双槽故障注入)、[确认丢失与撤销](#存档确认与撤销)。待测实际平台容量耗尽、真实账号迁移及旧版本玩家数据升级 |
| hcgf.config | Modules/Config | Config Lab 已接本机 Go 分发和故障重试。待验真实平台账号切换、线上分发与灰度回滚 |
| hcgf.ui | Modules/UI | Cancel UI 已覆盖异步打开取消、返回路由与缓存复用。安全区与设备物理返回键仍需真机验收 |
| hcgf.audio | Modules/Audio | Sound Lab 已验 W/T 回前台输出，W 已验后台静音。待测 T 持续后台静音、真机系统音频中断和恢复 |
| hcgf.haptics | Modules/Platform | T 解谜落子和胜利收到 vibrateShort:ok。Prism 已验服务节流，真机触感待确认 |
| hcgf.debug | Modules/Debug | Debug Lab 已接命令和时钟偏移。继续覆盖其余故障域和实际发布包 |
| hcgf.analytics | Modules/Analytics，Runtime/Diagnostics | Events 覆盖撤权、脱敏、离线重试、批量、归因及追踪。E 文件存储和 W/T 模拟器平台存储见文首。待验真实 SDK、宿主写入错误和进程中断 |
| hcgf.economy | Modules/Economy | Vault 已接本地扣费、扣回、恢复、唯一物品。[Mixed 停服重试已验](#基线-809a35a5)，[Vault 本地切号恢复](#基线-f0e2ad0c)在 E/T 通过，W 未验，真实身份与远端付费资产待验 |
| hcgf.monetization.core | com.hcgf.monetization/Runtime/Core | Order Lab → Mixed 和 Resume Grant 见上。待验真实权益撤销、强制退出及多设备恢复 |
| hcgf.monetization.ads | com.hcgf.monetization/Runtime/Ads | [双端广告实验回归](#双端广告实验回归)。Ad Lab 已接横幅、冻结报价、超时、取消、迟到与重复回调。待验实际广告位、后台中断及长视频时限 |
| hcgf.monetization.iap | com.hcgf.monetization/Runtime/Purchases | Order Lab 展示目录、丢失确认后的恢复、收据重放和 [Sync Refunds 开发退款](#基线-8ca6888f)，可对照[未付款取消](#未付款取消-a572c4d9)。待验真实商店元数据、支付回调、退款和撤权 |
| hcgf.monetization.opportunities | com.hcgf.monetization/Runtime/Opportunities | Summit 已验资格、自定义排序、互斥、免费与双账本交换。广告与内购候选项见文首单局补给实测 |
| hcgf.online.cloud / HTTP | com.hcgf.online/Runtime，Modules/Network | 超时、取消、离线、分桶同步和整档恢复见专项记录。[W、T 开发会话过期注入与续期](#基线-6e7fa710)已验，凭据自然过期待测。Race 已覆盖 ColdArchive 冲突合并。W+G 已验换库后旧会话 401 自动重登 |
| 平台桥 | com.hcgf.adapter.wechat、douyin、native | Device 已接安全区、目标帧率、抖音录屏和侧边栏来源查询。待验真实登录、分享、实际帧率、真机安全区、侧边栏回流和录屏文件，原生平台另验 |
| 签到 | [CheckInFeature](../../Tools/Templates/Features/CheckIn/CheckInFeature.cs) | Daily 已接入。ClaimToday 后重启，重复领取不入账。推进测试时钟跨日，再验证补签 |
| 任务 | [QuestFeature](../../Tools/Templates/Features/Quest/QuestFeature.cs) | Quest 已接入。AddProgress 达标后 Claim 一次，重开仍已领，日任务跨日归零 |
| 战令 | [BattlePassFeature](../../Tools/Templates/Features/BattlePass/BattlePassFeature.cs) | Pass 已接入。AddPoints 后领取免费档，验证权益生效和撤销对高级档的影响 |
| 限时活动 | [LimitedEventFeature](../../Tools/Templates/Features/LimitedEvent/LimitedEventFeature.cs) | Prize 已接入。在活动开始前、进行中和结束后尝试 RecordScore 与 ClaimMilestone，验证窗口和里程碑防重 |
| 礼包 | [OfferFeature](../../Tools/Templates/Features/Offer/OfferFeature.cs) | Gift 使用 RedeemOffer，检查奖励及限领次数。免费礼包不扣款，兑换见 Swap |
| 开发工具 | Tools/ToolingCore，Tools/DotNet | 建项、切换模块、回滚、同步、导表、升级、Doctor 与生成代码门禁，按独立工程复验 |

## 渠道与真机复验

以下入口是切换提供者后的验收路线。先从 Debug Lab → Boot 确认实际选择，未配置时保留模拟标识。注册声明只用于查找适配实现。外部条件未就绪的项目不计通过。

| 条件 | 操作 | 合格标准与风险 |
| --- | --- | --- |
| 列入平台请求白名单的受信 HTTPS 测试服务 | W/T 保持证书和域名校验开启，校时、登录、拉取配置、同步云档，再断网重试 | 请求须到达服务端并与客户端版本一致，断网不丢本地进度。T 的 21100 和关闭校验的历史结果都不能证明正式可达 |
| 生产身份验证器、订单验签实现和激励凭据验证端 | 关闭开发身份，分别提交有效、过期、跨账号和重复的测试凭据，核对服务端会话、订单与奖励流水 | 缺验证器时拒绝。有效凭据只作用于对应用户一次，重放不增发。[G 模拟资格与路由隔离](#基线-1f1fdf61)不证明真实平台凭据有效 |
| 统计和归因 SDK、测试应用与可查询的后台 | 清除授权后启动，先拒绝再授权，断网产生事件后恢复，再撤回同意 | 对照后台事件及设备网络记录。授权前零初始化零上报，恢复后脱敏且不重复，撤回后停止 |
| 资源 CDN、版本清单与可回退内容 | Trail 首装下载、缓存命中、缺包和坏包、切回可用版本，在两平台冷启动复查 | 错包不得进入场景，恢复后可重新进入，核对下载量及存储预算。本机回环不能证明 CDN 与平台缓存行为 |
| Android/iOS 签名工程、平台委托与 Google/Apple 测试商店 | 先移除委托核对不可用状态，再注入真实桥，查询商品、取消、购买、恢复、退款 | 无委托不得宣告就绪。商店、服务端和本地权益一致。仅[可选实验](#原生收据确认回归)接入模拟商店委托，未验真实 SDK |
| W/T 测试广告位与授权 | 拒绝同意 → Watch Rewarded Ad，再授权并分别中断、看完、重复回调，最后 Show Interstitial | 拒绝时零 SDK 初始化与上报，中断不发奖，完整播放仅一份奖励，免广告用户不弹插屏。须核对平台日志与账本 |
| W/T 测试商品、支付沙箱、服务端凭证和回调地址 | Buy No-Ads Pack，依次覆盖取消、待确认、重启补单、重复通知、退款 | 取消零发奖，平台验签后仅一次到账，退款后权益与钱包一致。开发收据不能证明防重放或真实退款 |
| 平台登录凭据、受信域名、两个测试账号 | 接入平台 LoginAsync 换取服务端会话，A 上传后切 B，清空隔离测试目录再登录 A 恢复 | B 不能读写 A 的档，过期写入拒绝，A 的棋盘与版本匹配。现有 [Sessions](#sessions-切号与延迟写入) 和 [云档](#合成棋盘云端恢复) 仅作分段证据 |
| [REQ-20.1 与 REQ-22.3](../../Docs/RTM_IDEAL_FRAMEWORK.md) 的设备与首次使用者 | 固定版本、设备和网络，记录四端冷启动、首包、峰值内存与存档延迟。另请首次接触框架的开发者完成七项任务，逐项记录时间、求助与失败 | 对照[发布清单](../../Docs/runbooks/release-checklist.md)核验预算与原始测量记录。缺真机或真人计时仍保持 In Progress |
| 原生与小游戏真机 | Boot → Device → Trail → Beacon，首次点击、旋转或切安全区、后台恢复、内存告警后重进 | 检查首触、遮挡、震动、音频、计时、资源释放与内存峰值。对照 [Low Mem](#low-mem-跨模块内存回收) 与 [前后台](#beacon-前后台回切与音频)，人工核对 Prefab 绑定、首包和存储上限 |

## 模块与提供者源码索引

注册 ID 链接到 C# 声明。第三列按[本轮三端与 G](#同版双端本地服务)和[前轮玩法](#基线-6d64a876)合并。前轮E 用例 (`ValidationEvidence/6d64a876/PlayMode-cases.txt`, pruned)与本轮 E/G (`ValidationEvidence/7ef1a6d6/Editor-summary.txt`, pruned) 分列。标注 a2966ca3 的子项沿用[平台专项](#基线-a2966ca3)，触感见所链接的历史版本。状态定义见[退出条件](#验收状态与退出条件)。史项按所列基线查阅 [7c62098f](#基线-7c62098f) 与 [fd11fbb1](#基线-fd11fbb1)。第四列查看[7f0c7b45 实测范围](#基线-7f0c7b45)及隔离 PlayMode 用例 (`ValidationEvidence/7f0c7b45/PlayMode-cases.txt`, pruned)，再按样本代码和操作入口复验。已选仅表示导出配置选择了该提供者，未列出结果的平台均待验。开发模拟与真实渠道分行。G 使用开发身份。微信首触需单独记录首次直点。

操作入口列中的既往观察及历史证据保留原测试日期和版本，不能替代当轮复验。缺少产物哈希的记录无法追溯具体版本。参见[历史对照表](#模块与提供者历史记录)。

| 注册 ID | 类型或契约 | 7ef1a6d6 主状态与最近有效范围 | 7f0c7b45 历史范围 | fd11fbb1 历史范围 | 样本代码 | 操作入口、预期与既往观察 | 历史证据 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| [`hcgf.ads.douyin`](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | IAdMediationProvider | 阻 T 广告位 | T 缺真实广告位 | T 缺真实广告位 | [开发包接入](PlatformVerification.md#平台广告开发包) | 主界面 Watch Rewarded Ad 验证未授权和空广告位，待真实播放与中断 | [平台拒绝](#adprobe-1-平台广告缺配置保护) · [回调模拟](#adguard-1-广告展示去重) · [待验](#渠道与真机复验) |
| [`hcgf.ads.wechat`](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) | IAdMediationProvider | 阻 W 广告位 | W 缺真实广告位 | W 缺真实广告位 | [开发包接入](PlatformVerification.md#平台广告开发包) | 主界面 Watch Rewarded Ad 验证未授权和空广告位，待真实播放与中断 | [平台拒绝](#adprobe-1-平台广告缺配置保护) · [回调模拟](#adguard-1-广告展示去重) · [待验](#渠道与真机复验) |
| [`hcgf.analytics`](../../Packages/com.hcgf.framework/Modules/Analytics/AnalyticsPipelineService.cs) | 模块 | 模 E EventLab 队列与撤权，缺接收端 | E EventLab，模拟发送与重试 | E EventLab 隐私、重试与回放，仅本地观察 | [EventLab](Assets/Game/Bootstrap/EventLab.cs) | Events 见文首。Queue、Flush。E、W、T 已验拒绝、离线排队与脱敏批次。T 原先在 LifetimeScope.Awake 读取 ColdArchive 导致 IOException，改为授权后按需读取，重启恢复 16 条。接收端故障和归因已验本地模拟，真实 SDK 待验 | [模拟](#events-埋点归因与追踪) |
| [`hcgf.assets.local`](../../Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs) | IAssetService | 实 E Assets 并发、取消与回收，[T 租约回收](#抖音宿主内存告警) | E Assets 并发、取消与释放 | E 并发与取消，W/T Trail 标记释放 | [TrailMarkers](Assets/Game/Bootstrap/TrailMarkers.cs) | Sound Lab 的 Hold、Pop 加载相同地址两次，分别释放，最后一次释放前仍可用。另见 Trail 预制体回归 | [历史](#trail-预制体与资源回归) |
| [`hcgf.assets.yooasset`](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs) | IAssetService | 实 E [可选安装器与分包](#基线-6d64a876)，CDN 待验 | 可选包未启用 | E 另装 2.3.18，离线和 HTTP 补包 | [TrailStage](Assets/Game/Bootstrap/TrailStage.cs) | E 可选 YooAsset 版 Trail。实体包、清单、标签预载、缺包恢复、取消、租约计数、本机 HTTP 下载、故障切换、主备同时失败后重试和跨进程缓存见上表，公网未验 | [E历史](#yooasset-版-trail) |
| [`hcgf.audio`](../../Packages/com.hcgf.framework/Modules/Audio/AudioServices.cs) | 模块 | 实 E 主工程暂停恢复，[T 告警中播放](#抖音宿主内存告警)，真机听感待验 | E 主工程 AudioService 双重暂停与恢复 | E 中断配对、循环播放和静音 | [SoundBindings](Assets/Game/Bootstrap/SoundBindings.cs) | Sound Lab 切换静音和音量并重启，核对缓存释放与偏好恢复 | [历史](#sound-lab-解码回归) |
| [`hcgf.config`](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs) | 模块 | 实 [de2f2c3e T/G 503、冻结与同库重启](#抖音同库重启联调-de2f2c3e)，[T/G 503 恢复及撤销](#基线-1f1fdf61)，[W/T 503 保值与重试](#基线-6c29a99f)，E/G ConfigLab [故障重试](#基线-77ec2e4a)，远端发布待验 | E ConfigLab，E+G 失败重试与冻结 | E 冻结、停用及回滚，E+G 故障重试 | [ConfigPanel](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) | 标题切换中英文，合成目标分取自关卡表。E、W、T 已见中文，分层覆盖见 Config Lab | [W+G 与 T 域名拒绝](#宿主存档与换设备恢复) · [T+G 历史](#https-1-本机联调与首触) |
| [`hcgf.debug`](../../Packages/com.hcgf.framework/Modules/Debug/DebugCommandRegistry.cs) | 模块 | 实 [de2f2c3e T/G 校时](#抖音同库重启联调-de2f2c3e)，[T/G 校时](#同版开发包-bf25b091)，E/G DebugLab 命令隔离与校时 | E DebugLab，E+G 校时 | E 设置覆盖和校时，W/T 实装输入缓冲 | [DebugLab](Assets/Game/Bootstrap/DebugLab.cs) | Live Ops → Debug Lab。非开发装配见 PlatformStudio.Tests，实际发布包待验 | [历史](#debug-lab-模块就绪与授权) |
| [`hcgf.economy`](../../Packages/com.hcgf.framework/Modules/Economy/EconomyService.cs) | 模块 | 实 [T Vault 重载](#同版开发包-bf25b091)，[E/T Vault 本地切号](#基线-f0e2ad0c)、E Expedition，[T 跨日与防重](#抖音跨日远征复验)、[W/T 远征](#基线-6d64a876)，付费权威账待验 | E Vault，E/W/T Expedition 结算 | E/W/T Vault，E 远征成长 | [VaultLab](Assets/Game/Bootstrap/VaultLab.cs) | 合成、撤销、重放后只领一次。E、T 已验，W 验证合成，付费钻石为模拟。双账本操作另见 Vault | [历史](#vault-双账本与离线恢复) |
| [`hcgf.haptics`](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) | 模块 | 实 E Prism 节流，真机振感待验 | E Prism 节流，未验真机 | E Prism 节流，真机待验 | [PrismUseCase](Assets/Game/Features/Stages/PrismUseCase.cs) | 解谜落子和胜利调用不同强度。T 收到成功回调，W、T 重启保留强度，Prism 展示节流 | [历史](#prism-镜面光路与触感节流) |
| [`hcgf.haptics.driver.default`](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) | IHapticsDriver | 实 E EditorDefaults 降级 | E EditorDefaults 降级 | E 默认驱动 None、Heavy，未验振感 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | E 落子走默认驱动，未证明设备振动 | [E默认](#device-与-number-rush) |
| [`hcgf.haptics.driver.douyin`](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | IHapticsDriver | 实 T [短振回执与关闭](#双端触感回归)，振感待验 | T 未单验振动 | T 多次 vibrateShort:ok，真机未验 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | T 落子收到 vibrateShort:ok，待真机强弱对照 | [T回调](#prism-镜面光路与触感节流) |
| [`hcgf.haptics.driver.wechat`](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) | IHapticsDriver | 实 W [观察副本长短振回执](#双端触感回归)，振感待验 | W 未单验振动 | W 待验 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | W 已核对 Strong，真机强弱待验 | [历史](#prism-镜面光路与触感节流) |
| [`hcgf.iap.douyin`](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | IPurchaseChannel | 阻 T 支付沙箱 | T 缺支付沙箱 | T 缺沙箱 | [SKU 配置](../../Docs/recipes/add-iap-product.md) | 待平台沙箱。验证取消、补单和退款，未发起真实订单 | [桥接模拟](#orderbinding-1-下单与结算校验) · [外部待验](#渠道与真机复验) |
| [`hcgf.iap.wechat`](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) | IPurchaseChannel | 阻 W 支付沙箱 | W 缺支付沙箱 | W 缺沙箱 | [SKU 配置](../../Docs/recipes/add-iap-product.md) | 待平台沙箱。验证支付可用性、取消和补单，未发起真实订单 | [桥接模拟](#orderbinding-1-下单与结算校验) · [外部待验](#渠道与真机复验) |
| [`hcgf.monetization.ads`](../../Packages/com.hcgf.monetization/Runtime/Ads/AdsModule.cs) | 模块 | 模 E AdLab 授权、横幅和重试 | E AdLab，模拟横幅、重试与重放 | E 展示前撤权、模拟横幅、重试与重放 | [AdLab](Assets/Game/Bootstrap/AdLab.cs) | Ad Lab 见上表。Watch Rewarded Ad 授权前拒绝，授权后模拟加 200。E、T 已验，W 已验到账 | [模拟](#ad-lab-广告故障与冻结报价) |
| [`hcgf.monetization.ads.sim`](../../Packages/com.hcgf.monetization/Runtime/Simulation/MonetizationSimulationProviders.cs) | IAdMediationProvider | 模 E 旗舰激励 | E 旗舰场景模拟激励 | E 模拟撤权拒绝，重新允许后 +200 | [AdLab](Assets/Game/Bootstrap/AdLab.cs) | 模拟激励和插屏。E、W、T 激励到账，T 紧接插屏被频控 | [模拟](#ad-lab-广告故障与冻结报价) |
| [`hcgf.monetization.core`](../../Packages/com.hcgf.monetization/Runtime/Core/MonetizationCoreModule.cs) | 模块 | 实 [de2f2c3e T/G 混合奖励重放](#抖音同库重启联调-de2f2c3e)，[G 模拟资格换号与 T/G 混合奖励](#基线-1f1fdf61)，[T/G Mixed 恢复](#同版开发包-bf25b091)，[W/T Mixed 中断与重放](#基线-6c29a99f)，E/G Grant 重启只发一次，[W/T 与 G 的 Mixed 停服恢复](#基线-9fd81c31) | E+G Grant 三进程一次发放 | E+G 跨进程补发，[T+G 停服恢复与双进程防重](#基线-809a35a5) | [OrderLab](Assets/Game/Bootstrap/OrderLab.cs) | Buy No-Ads Pack 后重载，权益保留。E、W、T 模拟，跨桶中断待验 | [T+G模拟收据](#https-1-本机联调与首触) |
| [`hcgf.monetization.iap`](../../Packages/com.hcgf.monetization/Runtime/Purchases/PurchasesModule.cs) | 模块 | 模 E/T 终态恢复 [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt)。[终态写入失败](#终态写入失败-031adcb4)、[未付款取消](#未付款取消-a572c4d9)， [轮询失败与等待](#轮询错误恢复-f2a5e42b)，[取消与迟到推送](#取消订单与迟到推送-a46e4962)，[订单失联与重试](#撤销与原单失联-f52aaf45)，[E/T 与 G 礼包缺项恢复](#礼包清单缺项-cdb5d801)，[de2f2c3e T/G 丢确认补单](#抖音同库重启联调-de2f2c3e)，[E/T 与 G 退款及复购](#基线-f1c817b5)，[T/G 丢确认补单](#基线-1f1fdf61)，[T/G 补单](#同版开发包-bf25b091)，[E/T 与 G 订单重放及退款](#基线-8ca6888f)，缺商店验签 | E+G OrderLab 开发回执与丢确认 | E+G 回执、推送、退款和丢确认 | [OrbitMergeUseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) | 商品表和模拟购买。E、W、T 获得免广告与 100 钻石 | [模拟](#免广告包重复购买与取消) |
| [`hcgf.monetization.iap.channel.sim`](../../Packages/com.hcgf.monetization/Runtime/Simulation/MonetizationSimulationProviders.cs) | IPurchaseChannel | 模 E 旗舰免广告 | E 旗舰场景模拟免广告 | E 模拟免广告与 100 付费币 | [OrderLab](Assets/Game/Bootstrap/OrderLab.cs) | 模拟商店。E 商品价格 $2.99，未知 SKU 被拒绝 | [模拟](#order-lab-验单与恢复) |
| [`hcgf.monetization.iap.gateway.sim`](../../Packages/com.hcgf.monetization/Runtime/Simulation/MonetizationSimulationProviders.cs) | IPurchaseVerificationGateway | 模 E 旗舰交易 | E 旗舰场景模拟交易 | E 主流程模拟验单 | [OrbitMergeUseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) | 模拟校验。E、W、T 已验到账，重复回调与退款待验 | [模拟](#免广告包重复购买与取消) |
| [`hcgf.monetization.iap.http`](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs) | IPurchaseVerificationGateway | 模 T/G 一次验单 [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt)。[异常撤销 503](#撤销与原单失联-f52aaf45)，[T/G 缺项重放 503](#礼包清单缺项-cdb5d801)，[de2f2c3e T/G 开发回执与钱包读回](#抖音同库重启联调-de2f2c3e)，[E/G 迁移后查单](#基线-ea6b97f2)，[G 订单号边界](#基线-f1c817b5)，[T/G 重放读回](#基线-1f1fdf61)，[T/G 迟到回执](#同版开发包-bf25b091)，[E/T 与 G 开发验单](#基线-8ca6888f)，[G 开发退款](#go-存档必填字段与权益对照)，未接商店 | E+G OrderLab 开发验单 | E+G 开发验单，未接商店 | [OrderLab](Assets/Game/Bootstrap/OrderLab.cs) | [回执绑定](#orderbinding-1-下单与结算校验)、[Reserve Pack](#reserve-pack-跨渠道预下单)、Order Lab 的 E+G、W+G 和 T 失败分支见下方历史记录，T+G 成功条件见 [HTTPS-1](#https-1-本机联调与首触)。Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Commerce.cs 的 LocalGoBff 用例。执行 run_unity_tests.sh sample，E+G 已验 wechat_midas、douyin_pay 同键预创建返回同一单、同键换商品被拒，待支付不发奖，异账号查询和空收据被拒。未接真实商店或平台验签 | [W/T+G](#https-1-本机联调与首触) |
| [`hcgf.monetization.opportunities`](../../Packages/com.hcgf.monetization/Runtime/Opportunities/OpportunitiesModule.cs) | 模块 | 实 E Summit 互斥与预算，商店模拟 | E Summit 互斥与预算 | E Summit 排斥与预算 | [SummitPanel](Assets/Game/Features/OrbitMerge/SummitPanel.cs) | Live Ops 的 Free 和 Swap 分别展示免费与金币策略。Summit 三选一及排序已在 E、W、T 实测，见文首 | [历史](#summit-单局补给与多选一) |
| [`hcgf.network.unity`](../../Packages/com.hcgf.framework/Modules/Network/UnityHttpService.cs) | IHttpService | 实 [T 停服重连与 W 接续](#基线-6c29a99f)，[E 暂停超时、W/T 迟到响应](#基线-eeb14372)，[W/G、T/G 历史 HTTPS](#同版双端本地服务) | E 请求头保护，E+G HTTP，W+G 调试 HTTPS，T 受阻 | E+G HTTP，W+G 回环 HTTPS 调试豁免 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | E+G 用 UnityHttpService 访问回环地址，鉴权与云档通过。W+G 已写入，T+G 临时调试联通，恢复校验后域名受限，见 [HTTPS-1](#https-1-本机联调与首触) | [W/T+G](#https-1-本机联调与首触) |
| [`hcgf.online.bff.http`](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs) | IBffHttpClient | 实 [E/G、T/G 会话存储异常恢复](#会话存储故障-e1ab79f1)，[G 路由隔离与 T/G 开发会话](#基线-1f1fdf61)，[T/G 首登重试，W 未触发](#同版开发包-bf25b091)，[T/G 同环境重启](#基线-bf25b091)、[W/T 续期及 403 读回](#基线-6c29a99f)，[E/G 请求头隔离及 W/T 续期](#基线-9fd81c31)、[W/T 开发会话续期与共存](#基线-6e7fa710) | E+G 会话隔离，W+G 开发会话，T 受阻 | E+G 账号隔离，W+G 两个开发身份 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | E+G、W+G 校时及开发凭据联调。T+G 开发会话见 [HTTPS-1](#https-1-本机联调与首触)。失效并发重试仅有 .NET 测试证据 | [W/T+G](#https-1-本机联调与首触) |
| [`hcgf.online.cloud`](../../Packages/com.hcgf.online/Runtime/OnlineModules.cs) | 模块 | 实 [de2f2c3e T/G 冲突合并与迁移](#抖音同库重启联调-de2f2c3e)，[T/G 迁移与旧写拦截](#同版存档复验-7b694658)，[E/T 与 G 迁移订单冲突](#基线-ea6b97f2)，[T/G 迁移](#同版开发包-bf25b091)，[E/T 与 G 迁移重放](#基线-25e42b20)，[W/T Race、棋盘保护与游客迁移](#基线-6c29a99f)，E/G、W/G Race 合并及拒绝，[T/G 调试通过](#同版双端本地服务) | E/W+G Race 冲突与权限拒绝，T 受阻 | E/W+G 归档冲突与合并 | [SaveLab](Assets/Game/Bootstrap/SaveLab.cs) | Cloud Sync CAS 后读取同一账号。E+G 已验冲突、隔离与新目录恢复合成棋盘，其他玩法仍待验 | [E+G历史](#合成棋盘云端恢复) |
| [`hcgf.online.cloud.http`](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs) | ICloudSaveTransport | 实 T/G 重试 v2，W 未触发 [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt)。[de2f2c3e T/G 拒写与复读](#抖音同库重启联调-de2f2c3e)，[T/G v2 拒写与复读](#同版存档复验-7b694658)，[T/G 冲突解除后迁移](#基线-ea6b97f2)，[T/G 冲突与拒写](#同版开发包-bf25b091)，[W/T 与 G 同版冲突、拒绝、迁移](#基线-6c29a99f)，[E/G 复读](#基线-6d64a876) | E/W+G 409、403 与复读，T 受阻 | E+G 恢复，W+G 同档 v1、冲突合并 v2 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | E+G 测试注入 HttpCloudSaveTransport，读回 score=30 和 merges=1。W+G 使用生成选择，SQLite 读回 v1、v2。T+G 重启核对 v1 见 [HTTPS-1](#https-1-本机联调与首触) | [T+G](#https-1-本机联调与首触) |
| [`hcgf.online.cloud.sim`](../../Packages/com.hcgf.online/Runtime/Simulation/OnlineSimulationProviders.cs) | ICloudSaveTransport | 模 E EditorDefaults CAS | E EditorDefaults 模拟 CAS | E 模拟 v1，旧写冲突后原值保留 | [OrbitMergeUseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) | Cloud Sync CAS。W 显示 v1，T 显示 v2。仅内存模拟 | [模拟](#七玩法构建回归记录) |
| [`hcgf.platform.default`](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) | IPlatformService | 实 E EditorDefaults 降级 | E EditorDefaults 设备降级 | E Editor、安全区、本地游客 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | E 加载场景到 FirstInteractive 和 CommercialReady，未验证真机 | [E历史](#boot-编译选择与启动时间) |
| [`hcgf.platform.douyin`](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | IPlatformService | 实 T 场景与联调 [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt)。T 首触、a2966ca3 普通前后台、[工具告警](#抖音宿主内存告警)，真机待验 | T 首触进入 Live Ops | T 两次首触均进入 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | T 启动日志 DouyinMiniGame。登录和分享待验 | [T启动](#boot-编译选择与启动时间) |
| [`hcgf.platform.native`](../../Packages/com.hcgf.adapter.native/Runtime/NativePlatformAdapters.cs) | IPlatformService | 阻 原生签名和设备。N D075 登录分享委托、D076 收据确认仅为模拟 | 未选用，缺原生接入和设备 | 未选用 | 未接入 | 未验。需 Android 或 iOS 工程确认安全区和平台回调 | [真机待验](#渠道与真机复验) |
| [`hcgf.platform.wechat`](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) | IPlatformService | 败 W 加载后同步未触发 [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt)。[de2f2c3e 仍为 Loaded](#同版渲染复验-de2f2c3e)，[7b694658 仍为 Loaded](#同版存档复验-7b694658)，[W 同步未触发](#同版开发包-bf25b091)，W 工具首触与偏移，P1 兼容性待确认。[历史失败](#微信重载与三端玩法对照)及[两次成功](#基线-6d64a876) | W 重开后首触未通过，Home 恢复 | W 重载首触成功，普通编译失败，重载恢复 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | W 启动日志 WeChatMiniGame。首触时序问题见验证记录 | [W首触失败](#https-1-本机联调与首触) |
| [`hcgf.recorder.douyin`](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | IGameRecorderService | 实 a2966ca3 T 静音录制至 Discard，未播放或分享 | T 未单验录屏 | T 待验 | [DevicePanel](Assets/Game/Features/OrbitMerge/DevicePanel.cs) | [Device → Record、Stop、Status、Discard](#基线-a2966ca3)。T 模拟器通过，分享未验 | [T部分](#device-与-number-rush) |
| [`hcgf.recorder.null`](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) | IGameRecorderService | 实 a2966ca3 E/W 不支持降级 | E Device 不支持录屏 | E Device 录屏不可用 | [DevicePanel](Assets/Game/Features/OrbitMerge/DevicePanel.cs) | Device → Status，检查 Rec N/A 和录屏按钮禁用 | [默认](#device-与-number-rush) |
| [`hcgf.runtime.core`](../../Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs) | 模块 | 实 E ActiveModules、SessionLab，W/T 启动 | E ActiveModules、SessionLab、SaveLab，W/T 存档故障注入 | E 13 注册、0 停用，场景重入、会话切换与过期回调隔离 | [OrbitMergeLifetimeScope](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | 组合根启动、Debug Lab → Modules、Forge Duel 连招、Beacon 暂停与 Save Lab 故障演练见上表。真实平台存储异常待验 | [历史](#boot-编译选择与启动时间) |
| [`hcgf.save.douyin`](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | ISaveBucketStore | 实 [T 宿主跨编译 17→20](#同版存档复验-7b694658)，[T 恢复 1530 币](#同版开发包-bf25b091)，T [恢复 1225 币、23 胜](#基线-6d64a876)，未测写满 | T 重载读回 945 金币、16 胜 | T 重启保留 66/3500/70 | [SaveLab](Assets/Game/Bootstrap/SaveLab.cs) | T 重启后恢复棋盘、260 金币、100 模拟钻石及权益。另见 [Host Slots](#host-slots-平台双槽读写) | [T 宿主](#宿主存档与换设备恢复) · [历史](#host-slots-平台双槽读写) |
| [`hcgf.save.file`](../../Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs) | ISaveBucketStore | 实 E [文件回滚与读回](#存档确认与撤销)，故障注入 | E 旗舰场景磁盘持久化 | E 旗舰场景重载、磁盘持久化 | [SaveLab](Assets/Game/Bootstrap/SaveLab.cs) | E 临时目录重载，验证钱包、授权和权益 | [E历史](#save-lab-存档故障回归) |
| [`hcgf.save.wechat`](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) | ISaveBucketStore | 实 [W 本轮旧档可见](#同版存档复验-7b694658)，[W 恢复 1735 币](#同版开发包-bf25b091)，W [重编续战、1675 币](#基线-6d64a876)，未测写满 | W 重开保留 1395 金币 | W 重启保留 67/4200/84 | [SaveLab](Assets/Game/Bootstrap/SaveLab.cs) | W 切换机型重启后恢复棋盘、260 金币、100 模拟钻石及权益。另见 [Host Slots](#host-slots-平台双槽读写) | [W 宿主与注入故障](#宿主存档与换设备恢复) · [历史](#host-slots-平台双槽读写) |
| [`hcgf.scenes.local`](../../Packages/com.hcgf.framework/Runtime/Providers/CoreRuntimeModule.cs) | ISceneService | 实 T Trail 卸载与 Slide 往返 [031adcb4 运行记录](ValidationEvidence/031adcb4/Runtime.txt)。E Trail 取消及重入，[W/T Slide 往返](#基线-6d64a876) | E Trail 取消、重试与 Slide 往返 | E/W/T Trail 附加与卸载，E Slide 单场景 | [TrailStage](Assets/Game/Bootstrap/TrailStage.cs) | Live Ops → Trail，见附加场景回归。Single 切换见文首 Slide | [历史](#trail-附加场景回归) |
| [`hcgf.scenes.yooasset`](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs) | ISceneService | 实 E [可选安装器与分包](#基线-6d64a876)，CDN 待验 | 可选包未启用 | E 另装 2.3.18，Trail 与 Slide | [TrailStage](Assets/Game/Bootstrap/TrailStage.cs) | E 可选 YooAsset 版 Trail。本地和本机 HTTP 分包的附加场景取消、重试、别名去重、卸载见上表，Single 切换见文首 Slide | [E历史](#yooasset-版-trail) |
| [`hcgf.sidebar.douyin`](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) | ISidebarService | 实 a2966ca3 T 卡片回流两次，普通恢复清零 | T 未验真实回流 | T 待验 | [DevicePanel](Assets/Game/Features/OrbitMerge/DevicePanel.cs) | [Device → Open Bar → 卡片 → Sidebar](#基线-a2966ca3)。模拟器回流与状态重置通过，真机待验，样本不发奖 | [T部分](#device-与-number-rush) |
| [`hcgf.sidebar.null`](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) | ISidebarService | 实 a2966ca3 E/W 不可用降级 | E EditorDefaults 降级 | E 降级提示与拒绝导航 | [DevicePanel](Assets/Game/Features/OrbitMerge/DevicePanel.cs) | Device → Sidebar，显示 Sidebar unavailable | [默认](#device-与-number-rush) |
| [`hcgf.ui`](../../Packages/com.hcgf.framework/Modules/UI/UIService.cs) | 模块 | 实 E PopupTour、SamplesMenu，W/T Device a2966ca3 | E PopupTour、SamplesMenu，W/T 大厅与远征续战 | E 大厅路由、弹窗、间距与点击命中 | [OrbitMergeHudPresenter](Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs) | [Samples 大厅](#menu-1-示例大厅)、Passive MVP、红点树与 Popup Tour 见上表。设备安全区待验 | [历史](#popup-tour-与队列重入回归) |

## 模块与提供者历史记录

本表按注册 ID 对照历史验证范围。[4b67f257](#基线-4b67f257) 的解谜、远征与会话回归另有记录。

| 注册 ID | [fa0df684](#基线-fa0df684) | [3edecd5e](#基线-3edecd5e) | [e8264bad](#基线-e8264bad) | [f0dde0c4](#基线-f0dde0c4) | [9b78fb0b](#基线-9b78fb0b) | [f63cd76e](#基线-f63cd76e) | [12b58bb1](#基线-12b58bb1) | [d827c633](#基线-d827c633) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `hcgf.ads.douyin` | 未验真实广告位 | T 未选用，缺测试广告位 | T 未选用，缺广告位 | T 未选用，缺广告位 | T 未选用，缺广告位 | T 未选用，缺广告位 | T 未选用，缺广告位 | T 未选用，缺广告位 |
| `hcgf.ads.wechat` | 未验真实广告位 | W 未选用，缺测试广告位 | W 未选用，缺广告位 | W 未选用，缺广告位 | W 未选用，缺广告位 | W 未选用，缺广告位 | W 未选用，缺广告位 | W 未选用，缺广告位 |
| `hcgf.analytics` | W/T 本地脱敏与撤权，W 空帧写入异常 | E EventLab，W/T [脱敏、清队列与撤权](#微信宿主队列修复回归)，本地观察器 | E EventLab 隐私、重试、回放，仅本地观察 | E EventLab 隐私、重试、回放，仅本地观察 | E EventLab 隐私、重试、回放，仅本地观察 | E EventLab 隐私、重试、回放，仅本地观察 | E EventLab 隐私、重试、回放，仅本地观察 | E EventLab 隐私、重试、回放，仅本地观察 |
| `hcgf.assets.local` | E 本地 Slide，W/T 低内存模拟与卸载 | E Assets 并发取消与释放，W/T [音频租约与回收](#音频首次加载与循环播放) | E 并发取消与回收，W/T Trail 模拟低内存、扩容与释放 | E Assets 并发加载、取消与回收 | E Assets 并发加载、取消与回收 | E Assets 并发加载、取消与回收 | E Assets 并发加载、取消与回收 | E 并发加载、取消与回收，W/T [失败重试、租约与模拟低内存](#d827c633-资源与场景复验) |
| `hcgf.assets.yooasset` | 未选用 | 未单独验证 | 未验 | 未验 | 未验 | 未验 | 未验 | 未验 |
| `hcgf.audio` | W/T 实测 Pop 与释放，T 仍有长度提示 | W/T [首次播放和循环](#音频首次加载与循环播放)，T 长度提示仍在 | W/T [Pop 和重复持有](#pop-播放和重复持有)，T 长度提示仍在 | 未单验 | 未单验 | 未单验 | 未单验 | W/T [播放和释放](#d827c633-资源与场景复验)，T 有加载警告，偏好待复验 |
| `hcgf.config` | E+G 失败重试与冻结 | E ConfigLab 冻结和回滚，E+G 失败重试 | E/W+G 重复 Fetch、503、撤销，T 本地重放与请求拒绝 | E ConfigLab 与 E+G 重复请求、503 和回滚 | E ConfigLab 与 E+G 重复请求、503 和回滚 | E ConfigLab 与 E+G 重复请求、503 和回滚 | E ConfigLab 与 E+G 重复请求、503 和回滚 | E ConfigLab 与 E+G 重复请求、503 和回滚 |
| `hcgf.debug` | E 检查 13 个模块 | E DebugLab 注册与校时 | E DebugLab 命令与 G 校时 | E DebugLab 命令与 G 校时 | E DebugLab 命令与 G 校时 | E DebugLab 命令与 G 校时 | E/W/T 模块列表，W+G 停服及恢复校时 | E/W/T 模块、命令与重置，W+G 校时 |
| `hcgf.economy` | W/T 远征结算净增 100 | E Vault，W/T [双账本与恢复](#两端模拟广告与双账本) | E Vault 双账本与 Expedition 升级 | E Vault 双账本与 Expedition 升级 | E Vault 双账本与 Expedition 升级 | E Vault 双账本与 Expedition 升级 | E Vault 双账本与 Expedition 升级 | E Vault 双账本与 Expedition 升级 |
| `hcgf.haptics` | E Prism 节流，T 回调，W 关闭 | 待真机 | E Prism 节流，T Meteor 调用，真机待验 | E Prism 节流，真机待验 | E Prism 节流，真机待验 | E Prism 节流，真机待验 | E Prism 节流，真机待验 | E Prism 节流，真机待验 |
| `hcgf.haptics.driver.default` | 未验设备反馈 | 未核实驱动输出 | 未单验 | 未单验 | 未单验 | 未单验 | 未单验 | [E 补验](#editor-默认提供者补验) 默认驱动 None、Heavy，未验振感 |
| `hcgf.haptics.driver.douyin` | T vibrateShort 成功 | T 已选，待真机 | T Meteor 触发 vibrateShort:ok，真机待验 | T 已选，真机待验 | T 三连棋 vibrateShort:ok，真机待验 | T 已选，未单验 | T 三连棋 vibrateShort:ok，未验真机 | T 三连棋 vibrateShort:ok，未验真机 |
| `hcgf.haptics.driver.wechat` | W 关闭，未验调用 | W 已选，待真机 | W 已选，真机待验 | W 已选，真机待验 | W 已选，真机待验 | W 已选，真机待验 | W 已选，真机待验 | W 已选，真机待验 |
| `hcgf.iap.douyin` | 待支付沙箱 | T 未选用，缺支付沙箱 | T 未选用，缺沙箱 | T 未选用，缺沙箱 | T 未选用，缺沙箱 | T 未选用，缺沙箱 | T 未选用，缺沙箱 | T 未选用，缺沙箱 |
| `hcgf.iap.wechat` | 待支付沙箱 | W 未选用，缺支付沙箱 | W 未选用，缺沙箱 | W 未选用，缺沙箱 | W 未选用，缺沙箱 | W 未选用，缺沙箱 | W 未选用，缺沙箱 | W 未选用，缺沙箱 |
| `hcgf.monetization.ads` | W/T 拒绝授权不发奖 | E AdLab，W/T [模拟重试及重放](#两端模拟广告与双账本) | E AdLab 同意、重试与重放（模拟） | E AdLab 同意、重试与重放（模拟） | E AdLab 同意、重试与重放（模拟） | E AdLab 同意、重试与重放（模拟） | E AdLab 同意、重试与重放（模拟） | E AdLab 同意、重试与重放（模拟） |
| `hcgf.monetization.ads.sim` | 未验模拟成功播放 | E/W/T [模拟](#两端模拟广告与双账本)，未验证渠道归因 | E 模拟，W/T 已选 | E 模拟，W/T 已选 | E 模拟，W/T 已选 | E 模拟，W/T 已选 | E 模拟，W/T 已选 | E 模拟，W/T 已选 |
| `hcgf.monetization.core` | E 模拟退款重放与余额 | E+G GrantIntent，W/T 模拟冻结报价 | E+G GrantIntent 跨进程补发，W+G Mixed 重试 | E+G GrantIntent 跨进程补发 | E+G GrantIntent 跨进程补发 | E+G GrantIntent 跨进程补发 | E+G GrantIntent 跨进程补发 | E+G GrantIntent 跨进程补发 |
| `hcgf.monetization.iap` | E 模拟回购及权益保护 | E+G OrderLab，W/T 待验 | E/W+G 合成回执、补确认、退款，W 推送后缺少本地发奖 | E/W+G 丢确认、推送补发、退款重放，T 预订受阻 | E+G 回执、推送、退款与丢确认 | E+G 回执、推送、退款与丢确认 | E+G 回执、推送、退款与丢确认 | E+G 回执、推送、退款与丢确认 |
| `hcgf.monetization.iap.channel.sim` | 待单独复验 | E 主流程模拟，W/T 仅确认选择 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 |
| `hcgf.monetization.iap.gateway.sim` | 待单独复验 | E 主流程模拟，W/T 仅确认选择 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 | E 主流程模拟，W/T 已选 |
| `hcgf.monetization.iap.http` | E+G 开发回执与丢确认 | E+G OrderLab 开发验单，非商店 | E/W+G 开发验单，W 推送查询与退款，未接商店 | E/W+G 开发验单与查单，未接商店 | E+G 开发验单，未接商店 | E+G 开发验单，未接商店 | E+G 开发验单，未接商店 | E+G 开发验单，未接商店 |
| `hcgf.monetization.opportunities` | 待验策略排序 | E Summit，W/T 待验 | E Summit 排斥与预算 | E Summit 排斥与预算 | E Summit 排斥与预算 | E Summit 排斥与预算 | E Summit 排斥与预算 | E Summit 排斥与预算 |
| `hcgf.network.unity` | E/W 实际请求，T 域名拒绝 | E+G 本地 HTTP，W+G [开发 HTTPS](#微信与本地-go-bff-的棋盘冲突及恢复)，T 受阻 | E+G HTTP，W+G HTTPS，T 域名拒绝 | E+G HTTP，W+G 开发 HTTPS，T 21100 | E+G 本地 HTTP | E+G HTTP，W+G 开发 HTTPS | E+G HTTP，W+G 开发 HTTPS | E+G HTTP，W+G 开发 HTTPS |
| `hcgf.online.bff.http` | E 隔离与校时，W 401 恢复，T 受阻 | E+G 校时和隔离，W+G [开发会话](#微信与本地-go-bff-的棋盘冲突及恢复)，T 受阻 | E+G 鉴权与切号，W+G 会话过期后 401 恢复，T 21100 | E+G 鉴权与切号，W+G 测试商店会话，T 白名单受阻 | E+G Session 鉴权与切号 | E+G 鉴权切号，W+G 游客迁移重放 | E+G 鉴权切号，W+G 游客迁移重放 | E+G 鉴权切号，W+G 游客迁移重放 |
| `hcgf.online.cloud` | E 恢复与冲突，W 读回，T 受阻 | E+G ArchiveRace，W+G [CAS 和游客迁移](#微信与本地-go-bff-的棋盘冲突及恢复)，T 受阻 | E+G ArchiveRace 冲突与合并，W+G CAS v1 至 v3、游客迁移重放 | E+G ArchiveRace 冲突与合并 | E+G ArchiveRace 冲突与合并 | E/W+G 归档冲突、合并和热桶隔离 | E/W+G 归档合并、离线 2/0、重复读 | E/W+G 归档合并、离线 2/0、重复读 |
| `hcgf.online.cloud.http` | E+G 与 W+G，T 域名拒绝 | E+G，W+G [v1 至 v4](#微信与本地-go-bff-的棋盘冲突及恢复)，T 已选但受阻 | E/W+G 会话与存档，W 迁移后旧写入 409，T 受阻 | E+G 会话与存档，W/T 已选 | E+G 会话与存档，W/T 已选 | E/W+G 读写，T 已选未验 | E/W+G 写入，W 重启服务回读 v2，T 未验 | E/W+G 写入，W 重载读 v1，T 未验 |
| `hcgf.online.cloud.sim` | 未用作网络通过证据 | W/T 未选，E 待单验 | W/T 未选用，E 未单验 | W/T 未选用，E 未单验 | W/T 未选用，E 未单验 | W/T 未选用，E 未单验 | W/T 未选用，E 未单验 | W/T 未选用，[E 补验](#editor-默认提供者补验) 模拟 v1、旧写冲突、原值保留 |
| `hcgf.platform.default` | E 启动进入样本 | E 启动，待单验 | E 启动，未单验 | E 启动，未单验 | E 启动，未单验 | E 启动，未单验 | E 启动，未单验 | [E 补验](#editor-默认提供者补验) Editor、安全区及本地游客 |
| `hcgf.platform.douyin` | T 首触成功，登录未验 | T 平台就绪并操作，真机待验 | T 启动，真机待验 | T 启动，真机待验 | T 活动与三连棋，真机待验 | T 两机 Live Ops、Area，短屏数字通关 | T 首触三连棋、数字挑战、模块页 | T 两轮首点成功，三种玩法四胜 |
| `hcgf.platform.native` | 未选用 | 未选用 | 未选用 | 未选用 | 未选用 | 未选用 | 未选用 | 未选用 |
| `hcgf.platform.wechat` | W 首触失败，恢复后有偏移 | W 平台就绪，首触未通过 | W 启动，首触仍失败 | W 启动，首触失败，切前台后可用 | W 首触失败，长屏切回后可操作 | W 首触失败，长屏切回后 Area、数字通关 | W 首触失败，切回后实测存档与校时 | W 首点失败，[短拖恢复不稳定](#d827c633-资源与场景复验)，有一轮需 Home |
| `hcgf.recorder.douyin` | 待验录制分享 | T 已选，录屏待验 | T 录屏待验 | T 录屏待验 | T 录屏待验 | T 录屏待验 | T 录屏待验 | T [停止、丢弃、超时后重录](#d827c633-抖音设备回归)，真机待验 |
| `hcgf.recorder.null` | 待验禁用提示 | E Device 不支持录屏 | E Device 不支持录屏 | E Device 不支持录屏 | E Device 不支持录屏 | E Device 不支持录屏 | E Device 不支持录屏 | E Device 不支持录屏 |
| `hcgf.runtime.core` | E 13 个模块，W/T 续战 | E ActiveModules，W/T 启动 | E ActiveModules，W/T 启动、模拟切号与作用域释放 | E ActiveModules 及 W/T 启动 | E ActiveModules 及 W/T 启动 | E ActiveModules 及 W/T 启动 | E ActiveModules 及 W/T 启动 | E/W/T 默认注册 13、停用 0，首项 Enabled。W/T 模拟低内存保留活动实例 |
| `hcgf.save.douyin` | T 双槽 8 → 9 | T [宿主队列](#抖音宿主队列对照) | T 场景重建保留任务、580 金币及原棋盘，Host 9 → 10 | T 读回 30 分、580/100 | T 读回 30 分、580/100 | T 读回 30 分、580/100 | T 读回 30 分、580/100 | T 重编译后 30 分、XP 2900、活动 58，Trail 后跨场景 XP 2950、活动 59 |
| `hcgf.save.file` | E 跨进程补发 | E 主流程磁盘持久化 | E StandaloneFlagshipScene 磁盘重读 | E StandaloneFlagshipScene 磁盘重读 | E StandaloneFlagshipScene 磁盘重读 | E StandaloneFlagshipScene 磁盘重读 | E StandaloneFlagshipScene 磁盘重读 | E StandaloneFlagshipScene 磁盘重读 |
| `hcgf.save.wechat` | W 双槽 9 → 10 | W [宿主队列](#微信宿主队列修复回归)和[模拟换机重载](#微信与本地-go-bff-的棋盘冲突及恢复) | W 场景重建保留任务、1100 金币及原棋盘，Host 10 → 11 | W 读回 105 分、1100/200 | W 读回 105 分、1100/200 | W 读回 105 分、1100/200 | W 读回 105 分、1100/200 | W 重载后 105 分、XP 3600、活动 72，Trail 后跨场景 XP 3650、活动 73 |
| `hcgf.scenes.local` | E/W/T Single 往返与附加重试 | E Trail 与 Slide，W/T 队列跨场景 | E/W/T Trail 取消、离场和 Slide 三关往返 | E Trail 与 Slide 切场景 | E Trail 与 Slide 切场景 | E Trail 与 Slide 切场景 | E Trail 与 Slide 切场景 | E/W/T Trail 与 Slide，W/T [取消、卸载与重入](#d827c633-资源与场景复验) |
| `hcgf.scenes.yooasset` | 未选用 | 未单独验证 | 未验 | 未验 | 未验 | 未验 | 未验 | 未验 |
| `hcgf.sidebar.douyin` | 待验真实回流 | T 已选，侧边栏待验 | T 侧边栏待验 | T 侧边栏待验 | T 侧边栏待验 | T 侧边栏待验 | T 侧边栏待验 | T [普通启动未误判](#d827c633-抖音设备回归)，正向待验 |
| `hcgf.sidebar.null` | 待验降级提示 | 待单验 | 未单验 | 未单验 | 未单验 | 未单验 | 未单验 | E Device 不可用，[E 补验](#editor-默认提供者补验) 导航拒绝 |
| `hcgf.ui` | W/T 大厅与关卡切换，W 有偏移 | E PopupTour 与 SamplesMenu，W/T 大厅导航 | E PopupTour、SamplesMenu，W/T Config Lab 与 Meteor | E PopupTour、SamplesMenu，W/T 订单页 | E HUD 四角与点击，W 短屏不遮挡，T 仍有重叠 | E HUD，W/T 长短屏避开胶囊，W 首触失败 | E HUD，W/T 长屏无重叠，W 首触失败 | E HUD，W/T 长屏无重叠，W 首触失败 |
