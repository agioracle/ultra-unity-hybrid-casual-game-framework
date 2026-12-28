# OrbitMergeFlagship 开发集成验收报告

2026-12-28 · [性能复测与限制](Performance.md) · [137 项开发用法与实测](DevelopmentCoverage.md) · [能力与操作矩阵](Validation.md) · [源码索引](SourceIndex.md) · [生产发布待办](ReleaseGates.md)

**开发集成阶段已完成。** 可按下列实测范围开展游戏开发和本地联调。[同版双端大厅和本地云存档](ValidationEvidence/5fdfec5a/CloudSync.txt)已通过，微信首触 P1 仍待人工和真机确认。**生产发布未通过。** 10 组外部条件未关闭，不给出全框架通过率。

## PR #1 本地候选复审

本地候选 `fea0853` 完整门禁通过，.NET 254、Go 竞态 41、Node 50、Unity 主工程 14 + 2、Samples 61，三进程恢复为 1 次发奖、7 宝石、2 个会话。针对 `8bb6e2e` 的独立审查，按[逐项整改表](PR1Review.md)复核 10 个 P1 和 18 个 P2。验收基线和实际输出见[回归摘要](ValidationEvidence/DevelopmentIntegration/PR1Regression.txt)。本轮以开发集成与本地合并前检查为范围，沿用下文的小游戏历史证据，不将其计为当前候选实测。远端 Ubuntu 作业需在获得推送授权后重新核对。

## 合并前增量回归

2026-12-28，运行时 `fc6b2ce`，工作流 `38f1d9b`。[失败复现、回归和构建指纹](ValidationEvidence/DevelopmentIntegration/MergeReview.txt)按本轮执行范围记录。历史 137 项沿用各条证据，未逐项重跑。

- D063。`f961b2d` 修复撤权写入失败后继续允许 SDK 的问题。[故障注入](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs#L571)覆盖写失败、超容量、结果不确定、空间不足，断言横幅关闭、埋点停止、重试保存并重新读回。[Samples](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L3159)占用存档后点击撤权，检查提示和重试。若未写入就退出，重启仍可能读回旧授权。
- D078。`fc6b2ce` 在广告加载、展示和重试前核对授权。[SDK 替身](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/AdBridgeTests.cs#L22)验证抖音迟到加载和重新授权、微信激励与插屏重试被拦截，已展示且满足条件的奖励仍可结算。
- 严格门禁通过，.NET 232 项、Go 竞态 39 项、Node 49 项。Unity 主工程 EditMode 13 项、PlayMode 2 项、Samples PlayMode 59 项全部通过，包含本地 Go 联调。三进程恢复最终 1 笔发奖、7 宝石、2 个会话。
- Editor、微信、抖音的 949 项输入和依赖锁一致，基线 `5ac1222b`。双端用官方 SDK 和 `probe` 配置完成 IL2CPP 开发导出，分包与播放器匹配。本轮未在开发者工具重新交互，未验证真实广告库存或真机。
- 在 macOS 干净快照逐步执行 [CI](../../.github/workflows/hcgf-ci.yml) 的 .NET 作业脚本，核对 Roslyn 引用摘要、样本五项检查及模拟广告和支付的发布拒绝。远端 Ubuntu 作业仍需在合并前核对。

## 本次交付

以下为 `93fee3e` 交付时的范围。[五项接入补充](DevelopmentCoverage.md#五项接入补充)已完成，详见[复验记录](ValidationEvidence/DevelopmentIntegration/FiveChecks.txt)。仅改测试、测试程序集依赖和文档，未新增玩法或改变游戏运行时。

| 基线或提交 | 可采用的结论 |
|---|---|
| `214fd34` / `031adcb4` | 原冻结版，保留当时的验证与失败记录 |
| `5f03bf4` / `5fdfec5a` | Editor、微信和抖音历史共同版本。双端本地联调沿用该版证据 |
| `3dcaad1` | Trail 清理与批处理退出增量。保留原生终结时序限制，详见下文 |
| `bfee7ea`、`9a7b285` | 依赖锁与场景列表整理。后者干净检出通过 .NET 228、Go 39、Host 13+2、Samples 57 和三阶段发奖恢复 |
| `60083ec` | Runtime 42/42，验证会话通知及启动历史。PlatformStudio 24/24，验证 GC 委托与托管降级 |
| `93fee3e` | 开发集成交付代码，包含上行测试。Samples 新增资源表与语言包 PlayMode 2/2，使用真实导出资源与本地资源服务 |

`60083ec` 和 `93fee3e` 合计补齐五项，`6aeb29d` 汇总验收记录。其余行为复用对应版本已有证据。本次未重新执行全部 59 项 Samples 测试、Go 联调、YooAsset 专项或双端发布构建，未做真机测试。平台 GC 委托为 .NET 计数回调，不能据此评价设备内存。微信首触与偏移按 P1 留待人工和真机对照。外部条件已单列在[生产发布待办](ReleaseGates.md)，不阻塞本阶段结项。

## 开发集成专项结论

按[公开类型、方法和实现](CapabilitySources.md)反查的 137 项本地可执行行为，正确用法 **137/137**，有验证记录 **137/137**，两者兼有 **137/137**。清单内尚缺证据 0 项。本轮开发集成专项覆盖 **137/137**，仅有历史证据的项目 **0**。各行沿用本轮不同阶段的实测版本。D123 已核对 5fdfec5a 双端开发包的完整导出及分包。模拟仅证明可接入和可恢复。分母不含外部条件，也不按成员数量、所有分支或平台矩阵格数统计。

在 f707c6c 补测 [D038 YooAsset 下载与缓存](ValidationEvidence/DevelopmentIntegration/YooAsset-f707c6c.txt)、[D105 Studio 面板](ValidationEvidence/DevelopmentIntegration/Studio-f707c6c.txt)。YooAsset 首次远程恢复断言通过后 Unity 退出异常（134），随后在无并发 Studio 探针时复现。[Trail 退出排查与复验](ValidationEvidence/DevelopmentIntegration/TrailExit-3dcaad1.txt)确认终结线程销毁场景操作时物理管理器已关闭。Studio 主工程严格检查通过，独立样本按预期拒绝两项模拟渠道。

`3dcaad1` 修正 Samples 场景包清理顺序。单独修正顺序后仍能复现退出异常。远程 PlayMode 批处理现先断言场景、租约、池和内存资源包已释放，再等待终结操作完成。连续 6 次单独恢复通过，进程退出均为 0。最终默认和远程配置各 57/57，三进程发奖恢复、远程缓存重启和缺包修复均正常退出。离线组在加入远程专用收尾前通过 57/57。没有更改框架或 SDK，未将强制 GC 引入游戏运行时。未确定触发崩溃的具体原生操作实例。

| 本地提交 | 验证与影响 |
|---|---|
| `12e43a0` | 真实 PrimeTween 1.5.3 安装后出现 CS0246，修复 HCGF.UI 对可选程序集的引用。安装和不安装各 3/3 PlayMode，覆盖外部 Profile 重载、窗口挂接及裁剪、暂停下取消与恢复、语言与红点。未改运行时 C# 或依赖清单 |
| `473c0b3` | 确定性、回退和饱和边界，五个模板奖励与防重，原生委托传参及拒绝。Fitness 15/15，PlatformStudio 21/21 |
| `1f358c9` | 延后授权、文件配置、账本容量、商业扩展及撤权。受影响五组 173/173。Host EditMode 11/11，独立菜单和 R3 探针各 1/1 |
| `0cecc25` | Runtime 41/41。同步和异步命令均保留最初异常并继续回退。撤销自身失败的副作用仍在，不能把命令回退当作持久化原子事务 |

[离线门禁与专项结果](ValidationEvidence/DevelopmentIntegration/Runs.txt)包括 226 项 .NET、39 项 Go 顶层测试及真实本机 Go 子进程交互。复验不重复计数。[CLI](ValidationEvidence/DevelopmentIntegration/CLI.txt) 的预期失败包括覆盖保护、错误令牌、缺备份和未安装升级包。新建工程缺表与平台资料时 Doctor 报错，补资料并导表后通过。

保留原冻结包。桥接修复后已用 5f03bf4 重导微信和抖音，[949 项输入与提交一致](ValidationEvidence/5fdfec5a/InputsAndLink.txt)。可选转场尚未在真机运行。微信 P1、正式网络、身份、商业 SDK 和设备验收仍见[发布待办](ReleaseGates.md)。另有 [RTM](../../Docs/RTM_IDEAL_FRAMEWORK.md) 的真机性能和真人新手任务计时待采集。

### 双端桥接增量复验

`d7fff3a` 修复两个平台收到已取消请求后仍初始化、登录，以及抖音仍发送普通和录屏分享的问题。[修复前后记录](ValidationEvidence/DevelopmentIntegration/Bridge.txt)包括两个新增测试，平台套件 23/23，整套门禁更新为 228 项 .NET 和 39 项 Go 顶层测试通过。两个隔离 Samples 分别加载微信、抖音 SDK，在 Unity Editor 中各通过 1 项预取消 PlayMode 测试。零调用和迟到回调隔离由 SDK 替身验证。已提交给 SDK 的操作不能靠取消令牌撤回。

[5f03bf4 增量回归](ValidationEvidence/5fdfec5a/Runtime.txt)覆盖 D070、D073 所在桥的构建与加载检查。[三端输入及依赖一致](ValidationEvidence/5fdfec5a/Compare.txt)，[Samples 和 Go](ValidationEvidence/5fdfec5a/Editor.txt)通过 57 项及 3 次发奖重启。[抖音](ValidationEvidence/5fdfec5a/Douyin-summary.txt)与[微信](ValidationEvidence/5fdfec5a/WeChat-summary.txt)均完成 IL2CPP 导出及分包校验。两端均打开示例大厅。[同版双端与 Go 联调](ValidationEvidence/5fdfec5a/CloudSync.txt)中，微信写入 v1，抖音超时重试后遇到版本冲突，读回匹配后写入 v2。Go 同库重启后，用户在微信确认 Board matches v2，SQLite 新增同一 scope 的会话，存档版本、写入时间及内容摘要不变。正式登录和分享未验。

抖音首次导入编辑器工具出现 Newtonsoft.Json 13 解析错误。`7fb4b90` 提供[可选 Editor 依赖](README.md#导出开发包)，在 TTSDK 6.9.4 隔离副本复验后更新器通过，Configure 确认插件对 WebGL 禁用，UPM 清单和锁文件未变。缺该依赖时原错误仍可能出现。TT.Vibrate 的弃用提示仍在，未改变振动行为。生产依赖仍按发布待办单列。

## 可复现版本

历史三端共同回归使用 5f03bf4，输入摘要 5fdfec5a。下列 214fd34 为保留的历史冻结版，结论仅适用于其注明的范围。

分支 `codex/samples-runtime-validation`。订单终态修复 `68f8ffa`，冻结提交 `214fd34`，证据提交 `14a553b`。使用冻结提交的隔离副本复验。[947 项输入与提交一致](ValidationEvidence/031adcb4/Freeze.txt)。当时工作区另有分析器、URP 元数据和工程设置差异，未纳入冻结包。

[三端输入与解析依赖一致](ValidationEvidence/031adcb4/Compare.txt)，摘要为 `031adcb4fefce1005a84bfba621848369a974c839290087052aeb82f07b9a21d`。按平台分别核对 [Editor](ValidationEvidence/031adcb4/Editor.json)、[微信](ValidationEvidence/031adcb4/WeChat-summary.txt) 和[抖音](ValidationEvidence/031adcb4/Douyin-summary.txt)。两端代码、数据分包均匹配各自 Player。排除分包的主目录分别为 1,247,790 和 854,532 字节，正式首包仍需平台测量。

[冻结版发布检查](ValidationEvidence/031adcb4/ReleaseCheck.txt)中，根工程 Release Doctor 退出 0，独立 Samples 退出 1，明确拦截模拟广告和模拟购买。两工程的配置、锁、归属与四端配置均通过。微信 WASM 可按 Brotli 解压，抖音开发包为未压缩 WASM，不能直接用于发布。

## 冻结版回归

| 环境 | 实测结果 | 边界 |
| --- | --- | --- |
| [离线门禁与 Unity](ValidationEvidence/031adcb4/Terminal.txt) | .NET 225、Go -race 39、主工程 EditMode 13、PlayMode 2、独立 Samples PlayMode 54 通过。另三次启动的发放次数、钻石、会话依次为 1/7/1、1/7/2、1/7/2 | 隔离 Editor 无图形运行，覆盖行为断言 |
| [Editor 与本地 Go](Validation.md#终态写入失败-031adcb4) | 确认后写满，重载保留 Fulfilled，恢复后 Completed，数据库与钱包一致。未付款取消及退款后复购回放通过 | 商店和故障模拟，回环 HTTP 和 SQLite 实际运行 |
| [抖音与本地 Go](ValidationEvidence/031adcb4/Runtime.txt) | 开启校验时网络不可用。测试工程忽略域名后首次会话 20.41 秒迟到，未带出存档。重试同步 v2。订单写满后恢复两次，仅一次验单和发货，服务器与本地均为 500 钻石 | 开发身份、开发收据。空库与 Editor 复购账号余额不同。首连延迟未定位 |
| [微信开发者工具](ValidationEvidence/031adcb4/Runtime.txt) | 显示 Home 3、棋盘和既有余额。一次同步操作后仍为 Loaded，数据库无新增会话 | 本版未证实同步、场景往返或补单。worker 不支持提示与启动上报提示保留。P1 首触与位置偏移待人工、真机确认，不阻塞开发集成 |

## 图形告警的影响

抖音 [Trail 与 Slide 实测](ValidationEvidence/031adcb4/Runtime.txt)中，加载后能看到标记，低内存操作后继续至 14/14。卸载后标记消失，场景、池和引用计数归零。Slide 解完能返回棋盘。操作前后均有 6 次 getInternalformatParameter 的 INVALID_ENUM，未观察到新增 INVALID_OPERATION、缺块或切换失败。Editor 另有[卸载重进](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L1683)、[往返](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L1876)和[取消重试](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L1944)断言。告警仍在，计数归零不能证明 GPU 内存释放，微信本版及真机格式支持未确认。

## 退出与交接

复现历史三端包请使用 5f03bf4 干净检出。三端验收包均匹配该版 949 项输入。[工作区复核](ValidationEvidence/5fdfec5a/InputsAndLink.txt)发现旧分析器漏报带测试符号的正式构建，已在本机同步随包版本并复测通过。当时的三项 Samples 设置差异已恢复，主工程包锁单独提交于 bfee7ea。9a7b285 清理失效场景后工作区已核对干净。[本机差异版 25df13bf](ValidationEvidence/DevelopmentIntegration/Editor-25df13bf.txt)在隔离 Samples 中通过 57/57 项及三阶段发奖恢复。三次启动后均为 1 笔、7 宝石。此结果只适用于 Editor 和本机 Go。

- [五组本地检查](Validation.md#本地退出检查)中，3 组通过，覆盖输入一致性与门禁、三端大厅和开发存档交互、本机 Go 存档。图形与设备部分通过，微信输入 P1 待确认。以人工和真机对照结果决定是否需修复，未加入输入补偿。
- [13 个模块和 30 个提供者](Validation.md#模块与提供者源码索引)按各行证据计实测 29、模拟 8、失败 1、受阻 5。包含历版专项，未在冻结版逐项重跑全部玩法、账号迁移、冲突、权限、停服、配置同步及可选实现。更换 SDK 或服务后须按对应行复验。
- [发布前置条件](ReleaseGates.md)包括正式网络、身份与验签、统计、CDN、原生桥、广告、支付、账号恢复、性能和设备。按目标渠道逐项关闭，真实支付和广告不得沿用模拟结论。
- 抖音域名校验已恢复，微信公共和私有配置原为 urlCheck=false，保持原值。两端配置与备份一致。专用 Go 已停止。[清理记录](ValidationEvidence/031adcb4/Cleanup.txt)保留逐批范围和容量。早期空间告警后已分三轮清理，末次可用约 29.35 GiB。两端原始导出与开发者工具副本在清理后再次核对一致。
- 2026-12-28 只读复核[五份本地订单快照](ValidationEvidence/031adcb4/LedgerSnapshots.md)，支付、取消和退款账实匹配。其中一份对应冻结版，其余四份沿用各自专项记录。

## 12 月 28 日专项清理

本轮新建的 `ultra-coverage.UJfe8SlC` 已核对无工程锁、无进程引用和打开文件，移除其中的 Unity 与 CLI 副本、临时依赖及扫描编译缓存。保留约 20 MiB 日志、XML 和清单。磁盘可用空间从 30,505,568 KiB 增至 30,605,404 KiB（29.09 → 29.19 GiB），净增约 97.5 MiB。包缓存使用 APFS 写时复制，不能把副本的逻辑大小当作实际释放量。既有双端构建、复现材料和其他工程未动。

另核对 12 月 24 日 `hcgf-ultra-unity-test-35334` 的清理记录。466 个文件与 `0b7008f` 一致，旧版 AssetReleaseOnDestroy.cs 和 Unity 日志另存。目录已移除，导入阶段日志无法证明测试完成。

后续桥接专项检查了两份新建副本的工程锁、打开文件、进程和来源。保留 XML、日志及测试探针，删除专项副本与临时依赖。可用空间从 30,254,312 KiB 增到 30,645,088 KiB。该配置副本只运行到 Configure，无新导出包，历次保留的最新双端构建未改动。
