# OrbitMergeFlagship — HCGF Ultra 权威黄金样板工程

[性能复测与限制](Performance.md) · [137 项开发用法与实测](DevelopmentCoverage.md) · [验收报告](Acceptance.md) · [生产发布待办](ReleaseGates.md) · [能力矩阵](Validation.md)

> 本工程是 `ultra-unity-hybrid-casual-game-framework` 的**独立可运行旗舰样本与权威活代码样板（Canonical Reference Implementation）**。
> AI Agent 与开发者新增 UI 功能、存档模型、配置表或商业接入前，应优先阅读本工程源码，而非凭空猜测框架用法。

使用 Unity 2022.3.62f3 打开 `Samples/OrbitMergeFlagship`。干净检出自带 Roslyn 分析器，可直接运行。若旧工作区出现 DebugLab 的 `CS0117`，缺少 `GetSelectedProviders()`，先检查本地分析器改动。在仓库根运行 `HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh` 可核对随包版本。需要重建时见[分析器复核步骤](../../Docs/runbooks/verification-and-ci.md)。运行验收记录见 [Validation.md](Validation.md)。

## 第一次打开

1. 保留仓库目录结构，在 Unity Hub 添加 `Samples/OrbitMergeFlagship`。打开 [OrbitMergeFlagship.unity](Assets/Game/Scenes/OrbitMergeFlagship.unity) 后点 Play。根工程 [Boot.unity](../../Assets/Game/Scenes/Boot.unity) 用来验证宿主启动。样本还启用了 [OrbitTrail.unity](Assets/Game/Scenes/OrbitTrail.unity)，由玩法切换进入。
2. 点 **Samples**。[大厅](#samples-示例大厅)按五个标签列出 33 行入口，多行可指向同一页面。先试 Merge Pair → Undo → Merge Pair，再用 [Forge Expedition](#forge-expedition-综合示例)走通一局、体力消耗、结算、成长和视频奖励。默认无需架设服务。
3. 对照[能力导航](DevelopmentCoverage.md#按任务查找)查接入代码、失败恢复和实际运行环境。需要真实本机通信时再按[本机 Go 联调](#本机-go-联调)运行。游戏内模拟成功与真实渠道验收分开记录。

| 想学习的内容 | 先看实现 | 再看验证或限制 |
|---|---|---|
| 组合根与配置 | [场景绑定](Assets/Game/Editor/OrbitMergeSceneBuilder.cs#L245) → [表注册](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L335) → [启动](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L626) | [内置资源、按地址加载与文件读取](../../Docs/modules/resource-and-config.md#按数据来源选择加载入口) |
| 新玩法与界面 | [纯逻辑](Assets/Game/Core/ForgeRound.cs) → [用例](Assets/Game/Features/Expedition/ExpeditionUseCase.cs) → [Presenter](Assets/Game/Features/Expedition/ExpeditionPresenter.cs) → [视图](Assets/Game/Features/Expedition/ExpeditionView.cs) | [新增功能](#在样本副本增加功能)和[窗口接线](../../Docs/recipes/add-ui-feature.md) |
| 资源回收 | Systems → Trail → Load → Unload，观察 [TrailStage](Assets/Game/Bootstrap/TrailStage.cs) | [YooAsset 可选模式](#trail-切换到-yooasset)和[退出问题复验](ValidationEvidence/DevelopmentIntegration/TrailExit-3dcaad1.txt) |
| 商业化与恢复 | Store → Ads 或 IAP，Online → Cloud | [广告](#ad-lab-广告与奖励)、[订单](#order-lab-验单与补单)、[云档冲突](#race-双客户端存档冲突) |
| 平台联调 | [双端本机 HTTPS 记录](ValidationEvidence/5fdfec5a/CloudSync.txt) | [正式域名、支付、广告和真机条件](ReleaseGates.md) |

下面的同步、升级和生成步骤供验证工具链使用。直接体验场景可跳到[运行与验证方式](#运行与验证方式)。

## 核对四端同步

在干净仓库副本的根目录执行。首次使用全新 slug，避免覆盖已有目标的业务文件。

```bash
set -e
s=Samples/OrbitMergeFlagship
cli() { dotnet run -c Release --project Tools/DotNet/HCGF.Cli -- "$@"; }
for p in Android iOS WeChatMiniGame DouyinMiniGame; do
  t="$s/TargetPlatforms/OrbitCheck_$p"
  test ! -e "$t"
  cli platform sync OrbitCheck "$p" --project "$s"
  cli scan --project "$t"
  cli lock --verify --project "$t"
  cli platform validate --project "$t"
done
```

每端预期发现 13 个模块、30 个提供者，锁和四份平台配置通过检查。若发现 0 个模块、包名不符或锁内的模块、提供者选择、依赖边、存档结构与源码不一致，立即停止。按[本地包路径规则](../../Docs/modules/platform-matrix.md#独立工程的-upm-引用)排查。重复同步会清理受管子树中的过期文件，保留平台 manifest 和对应的 UPM 锁。

在上面的 shell 中执行 `cli doctor --release --project "$t"` 检查最后一个目标。开发样本应在 CommercialReadiness 拒绝模拟广告和内购，退出码为 1。ModuleDeps 应显示 13 个活动模块，不能把任意失败当成预期拦截。若提示本地包失效，先恢复目标 `Packages/manifest.json` 相对路径和包名，再复跑 `scan` 与 `lock --verify`。确认模块变动符合设计后才能显式重新生成锁，避免把丢失的模块写进基线。

同步仅覆盖图中[五个目录](../../Docs/modules/platform-matrix.md)。要用 Editor 打开新目标，还需初始化同版本 Unity 工程。下例仅适用于刚生成且未打开的空白微信目标，补充样本依赖、字体和项目设置。已有工程请核对差异，保留其平台配置。

```bash
t="$s/TargetPlatforms/OrbitCheck_WeChatMiniGame"
test ! -e "$t/Assets/Packages" && test ! -e "$t/Assets/TextMesh Pro" || exit 1
cp -R "$s/Assets/Packages" "$s/Assets/TextMesh Pro" "$t/Assets/"
cp -n "$s/Assets/Packages.meta" "$s/Assets/Game.meta" "$s/Assets/Settings.meta" "$t/Assets/"
cp -n "$s/Assets/TextMesh Pro.meta" "$s/Assets/UniversalRenderPipelineGlobalSettings.asset" \
  "$s/Assets/UniversalRenderPipelineGlobalSettings.asset.meta" "$t/Assets/"
rsync -a --ignore-existing --exclude HCGF "$s/ProjectSettings/" "$t/ProjectSettings/"
```

用 Unity 2022.3.62f3 打开目标并运行 OrbitMergeFlagship 场景。平台 SDK 安装、IL2CPP 导出、开发者工具联调和真机验收另行执行。

## 核对独立工程升级

OrbitMergeFlagship 用相对路径引用仓库中的八个包。复制时保留目录层级。依照[升级与恢复](../../Docs/recipes/manage-modules-and-platforms.md#独立工程的升级与恢复)在副本上操作，目标目录为 `Samples/OrbitMergeFlagship`。当前包与锁均为 1.0.0。直接指定 1.1.0 应被拒绝，不能只改锁中的版本。验收时先执行 `scan`，再对比升级前后的模块与存档声明，并运行 `./Tools/Scripts/run_unity_tests.sh sample`。本次[隔离演练](Validation.md#独立工程升级演练)只模拟旧版锁，不代表已验证真实旧客户端数据。

## 在样本副本增加功能

从仓库根运行。下面的命令只在临时副本中操作，要求当前提交包含框架包和独立 Samples。请先安装 .NET 9、Go 与 Unity 2022.3.62f3。新建游戏请参阅[建项流程](../../Docs/recipes/manage-modules-and-platforms.md)，已有样本应使用 create-feature。

```bash
set -eo pipefail
scratch=$(mktemp -d)
echo "$scratch"
git archive HEAD | tar -x -C "$scratch"
(
  cd "$scratch"
  cli=Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj
  sample=Samples/OrbitMergeFlagship
  dotnet run --project "$cli" -c Release -- create-feature DailyBonus --with-ui --project "$sample"
  dotnet run --project "$cli" -c Release -- create-feature DailyStreak --project "$sample"
  dotnet run --project "$cli" -c Release -- ownership --project "$sample"
  ./Tools/Scripts/run_unity_tests.sh sample
)
```

在副本的 `Assets/Game/Features` 检查 DailyBonus 的 UseCase、View 接口、ViewBehaviour 和 Presenter，以及 DailyStreak 的 UseCase。在 `Assets/Game/Tests/PlayMode` 应多出两个测试类。以生成前的 SampleFlagship 测试数为基准，生成后应增加 2 项。[5f03bf4 的 57 项](ValidationEvidence/5fdfec5a/Editor.txt)是未生成这两个示例时的实测数。可在 Unity Test Runner 分别筛选 DailyBonusPlayTests 和 DailyStreakPlayTests。两个测试只验证有效操作号，未接入奖励或 UI 交互。修改 Presenter 后重复执行同名生成命令，已存在的文件应保留。要显示窗口还需依照[接线步骤](../../Docs/recipes/add-ui-feature.md)完成组合根注册、视图绑定和入口。用完后仅清理自己创建的临时目录。

## Forge Expedition 综合示例

点 Samples 底部的 **Play Forge Expedition**。每场消耗 1 点体力，上限 3，每分钟恢复 1 点。开战后停留一分钟，无需点击即可看到体力回升，战况不变。窗口打开时每秒检查一次体力和日期，关闭时取消检查，重开按当前时钟重新计算。战斗中可返回大厅，下次进入继续上一步。每做 3 个动作，首领反击一次。Charge 回 2 能量，Cut 花 1 点打 4，Fire 花 3 点打 10，Shield 抵挡本轮 5 点伤害。

| 关卡 | 可复现的打法 | 结算 |
| --- | --- | --- |
| 1 | Fight → Charge → Fire → Charge → Charge → Fire | 获得 20 免费金币，点 Armor 花 20 金币永久增加 2 点起始生命，上限三级 |
| 2 | Fight → Charge → Fire → Charge → Charge → Fire → Cut | 获得 40 金币。同一 UTC 日胜两场后点 Daily chest 领 50 金币，每日一次 |
| 3 | Fight → Charge → Fire → Shield → Charge → Charge → Shield → Fire → Charge → Fire | 获得 60 金币，进入下一轮，保留护甲。首次游玩并按表操作，净增 150 金币 |

Video 复用主界面的激励入口和同意状态，拒绝时不增加金币。开发模拟成功加 200 金币，通关无需观看。返回主界面再进入可检查余额。这里的每日活动和体力基于注入时钟与本地存档，未实现服务器防作弊或跨设备恢复。

从 [ForgeRound](Assets/Game/Core/ForgeRound.cs) 看战斗规则，从 [ExpeditionUseCase](Assets/Game/Features/Expedition/ExpeditionUseCase.cs) 看体力、结算和免费币兑换。[ExpeditionProgress](Assets/Game/Features/Expedition/ExpeditionProgress.cs) 与背包共享 HotProgress 批次。[Presenter](Assets/Game/Features/Expedition/ExpeditionPresenter.cs) 负责事件和异步反馈，[View](Assets/Game/Features/Expedition/ExpeditionView.cs) 负责绘制。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 绑定跨功能回调。

## Samples 示例大厅

运行 OrbitMergeFlagship 场景，点标题左边的 **Samples**。先选分类，再点一行进入对应页面。每行第二行是相对 `Assets/Game` 的源码位置。在同一页面重新选择当前玩法会保留棋局，选择其他玩法会离开当前局。Back 或系统返回键只关闭大厅。Beacon 会暂停，回到原局后点 Resume。进入独立 Slide 场景后，先点 Merge 返回主场景。

| 分类 | 可以直接打开的内容 | 建议先试 |
| --- | --- | --- |
| Puzzles | 合成、三连棋、记忆配对、关灯、推箱、光路、连锁引爆 | Line Duel 点 1、2、3 获胜，再打开大厅切到 Store → Live Ops 查看进度 |
| Arcade | Meteor、Snake、Beacon、Forge Duel、Rail Yard、Summit、Number Rush | Beacon 途中打开大厅，关闭后检查计时仍暂停 |
| Systems | 模块就绪、弹窗、音频、资源与附加场景、单场景切换、配置、触感 | Runtime and debug → Modules 看模块状态，Boot 看选中的提供者。Slide 行打开 Trail 后还需点 Slide |
| Store | 运营活动、双账本、模拟广告、测试订单、混合履约、机会选择 | Ads → Deny，再看激励拒绝结果。Order Lab 的 Mixed 用于测试两阶段履约 |
| Online | 云档、切号、埋点、本机校时、远程配置、存档故障 | 先看构建配置。Accounts 和 Analytics 是本地演示，服务端请求见[本机联调](#连接本机-go-bff) |

[入口目录](Assets/Game/Features/SampleMenu/SampleCatalog.cs) 只描述目标页面、操作提示与源码路径。[视图](Assets/Game/Features/SampleMenu/SampleMenuView.cs) 发送选择事件，[Presenter](Assets/Game/Features/SampleMenu/SampleMenuPresenter.cs) 在关闭弹窗后交给[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)注入的导航回调。由 [NavigateToSample](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 复用既有退出清理流程。大厅不会代点购买、领奖、授权或分享。具体提供者的模拟范围、外部依赖和实测版本见[能力矩阵](Validation.md#模块与提供者源码索引)。

## 从一局游戏走到奖励结算

1. 启动后先点 Merge Pair、Undo、Merge Pair，观察分数和金币。回放相同合成不会重复发放金币。
2. 在棋盘上方选 Lights Out，点左上角和第三行第三格。再选 Cargo，点第二行第二、第三格。两局都获胜后打开 Live Ops，检查 Quest 进度、战令 XP 和活动分。在新档中依次领 Quest、Pass 和 Prize，查看 Bag。
3. 在 Live Ops → Save Lab 点 [Prism](#prism-镜面光路) 体验光线反射，点 [Pulse](#pulse-连锁引爆) 体验限步消除，点 [Rail Yard](#rail-yard-装货调度) 按订单移箱。在 Live Ops → Debug Lab 点 [Summit](#summit-登山与机会选择) 体验登山路线规划。在 Live Ops → Trail 点 Load 体验一笔走遍地图，或点 [Slide](#slide-数字滑块与单场景替换) 挑战限步数字滑块，点 Forge Duel 挑战三关首领，点 Beacon 体验限时追踪。在 Live Ops 右下角点 Snake 观察对象池复用。切到 Meteor 体验分波防守，或在 Line Duel 和 Memory 中分别体验人机对弈与记忆配对。再次点当前玩法位置的 Merge 回到合成盘。Snake 通过 Live Ops 返回。
4. 查阅[逐项验收表](Validation.md)查看各入口的代码、步骤、运行环境和未覆盖项。开发包默认使用本地模拟广告、支付和云服务。连接本地 Go 需要单独启用联调配置。

## Trail 切换到 YooAsset

独立工程默认走 LocalAssetService 和本地场景。要运行可选示例，请在该样本中安装 `com.tuyoogame.yooasset` 2.3.18，在非播放状态选中 **HCGF → Orbit Merge → Use YooAsset for Trail**，再播放 OrbitMergeFlagship 场景。此开关只保留在本次 Editor 会话中。关闭开关再进 Play 可回到本地加载。

1. 打开 Live Ops → Trail。统计栏应有 Yoo。首次点 Abort 会用 SDK 的 EditorSimulate 模式建立清单，查找标记预制体与附加场景，检查 trail 标签含两项，再取消附加场景加载。等 Cancelled，确认 Scenes 0。
2. 点 Load。检查 Scenes 1 和 Pool 0/4，走一步后检查标记。按下文路径通关，再点 Unload。重进关卡并切走，检查附加场景与标记都已释放。
3. [可选 Editor 组合代码](Assets/Game/Optional/YooTrail/YooTrail.cs)临时注册 OrbitTrailDemo 采集包。首次使用时 SDK 可能在 Assets 下创建设置资产。请保留同名采集包给示例使用。[场景切片](Assets/Game/Bootstrap/TrailStage.cs)与[预制体池](Assets/Game/Bootstrap/TrailMarkers.cs)共用本地版的玩法代码。

自动验证无需改动工作工程的 manifest。在仓库根目录将 HCGF_YOOASSET_SOURCE 指向已解包的 YooAsset SDK 根目录，运行 `./Tools/Scripts/run_unity_tests.sh sample`。脚本仅将 SDK 复制到隔离副本。默认验证 Editor 模拟包。若要从实体资源包加载，请使用下方离线模式。

要验证可选提供者的注册，在一次性源码副本根目录执行 `git apply Tools/Verification/Patches/YooAssetProviders.patch`。设置并导出 `HCGF_YOOASSET_SOURCE` 后，分别在干净环境运行以下命令。

```sh
HCGF_YOOASSET_REMOTE=1 ./Tools/Scripts/run_unity_tests.sh sample
HCGF_YOOASSET_OFFLINE=1 ./Tools/Scripts/run_unity_tests.sh sample
```

补丁仅用于 Editor。它用生成的两个安装器在 VContainer 注册服务，校验资源、预加载、内存压力响应与场景契约，再通过原有 Trail 和 Slide 入口使用它们。检查播放日志出现 `YooAsset manifest installers resolved both contracts and shared leases`。远端模式还应验证热缓存和断线补包。默认工程不依赖这个补丁，Player 的提供者选择和线上 CDN 需单独验收。

### Trail 离线实体包

在 Unity Editor 选择与本机匹配的 Standalone 构建目标，保存场景并退出播放模式。选择 **HCGF → Orbit Merge → Build and use offline Trail bundles**。构建完成后播放样本，沿用上面的 Trail 操作。重新构建会替换 Library 下此目标的示例内置包。仅资源包的脚本编译采用 DevelopmentBuild，游戏发布配置不变。取消勾选 Use YooAsset for Trail 返回本地模式，再次勾选进入模拟模式。

隔离验证时，在已设置 HCGF_YOOASSET_SOURCE 的终端执行 `HCGF_YOOASSET_OFFLINE=1 ./Tools/Scripts/run_unity_tests.sh sample`。脚本先生成 LZ4 包，再以新 Unity 进程运行样本。缺包测试临时移走标记文件，预期点击 Load 提示 Trail bundle missing，场景数与租约保持不变。还原后重试，测试直接检查已加载分包内的场景路径和预制体名称，避免本地 Resources 回退掩盖问题。此流程不下载远程资源，不修改 StreamingAssets。

### Trail 本机下载与缓存

先按上节生成实体包。在仓库根目录启动[示例资源服务器](../../Server/hcgf-bff/cmd/trail-assets/main.go)。以下命令适用于 macOS，其他 Standalone 目标请替换目录名。

```sh
go -C Server/hcgf-bff run ./cmd/trail-assets "$PWD/Samples/OrbitMergeFlagship/Library/OrbitTrailBundles/StandaloneOSX/BuiltIn/OrbitTrailDemo"
```

1. 保持终端运行。退出播放模式，选择 **HCGF → Orbit Merge → Connect Trail to local server**，将日志中 127.0.0.1 后的端口填入[连接窗口](Assets/Game/Optional/YooTrail/TrailServerWindow.cs)，点击 **Use server for Trail**。
2. 播放样本，进入 Live Ops → Trail → Load。首次下载时，服务器会刻意让两个包的主地址返回 503。检查终端中每个包各有一行 primary 503 和 backup serve，Unity 输出 Remote Trail two bundles cached。按上节操作通关并卸载。
3. 重启 Editor，重新填写端口并加载同一关。完整缓存会输出 Remote Trail cache reused。允许检查版本，但不应再次请求分包。缺一个包时应仅补齐该包，输出 Remote Trail one bundle restored。测试后取消勾选 Use YooAsset for Trail，用 Ctrl+C 停止服务。重新构建后需要重启资源服务并填写新端口。

**复现主备同时不可用**。首次下载前，在传给资源服务器的目录里新建空文件 `backup.offline`。该文件只控制本机测试服务器的分包响应，清单仍可读取。在 Trail 点 Load，观察主备请求都返回 503，界面提示 Trail download failed. Tap Load to retry.，Yoo、Pool、Refs 均为零。移走刚创建的空文件，再点 Load，应能直接进关。若缓存已完整，请使用下面的隔离脚本，避免清理工作工程缓存。

运行 `HCGF_YOOASSET_SOURCE=/path/to/com.tuyoogame.yooasset HCGF_YOOASSET_REMOTE=1 ./Tools/Scripts/run_unity_tests.sh sample` 可在隔离工程中验证。脚本会将生成的内置包移出工程，用独立进程提供本机 HTTP 下载。此服务与用户数据 BFF 分开运行。请勿同时启用 HCGF_YOOASSET_OFFLINE。此例不覆盖公网 CDN 或小游戏文件系统。

## Device 与 Number Rush

打开 Live Ops，点底部原 Inbox 位置的 Device。下方两排按 1 到 8 依次点击，点错重置，成功显示 Win。点 Merge 返回原棋盘。此挑战不发奖、不写入合成进度。

- Area 显示平台返回的安全区原点和尺寸。Sidebar 查询是否确认侧边栏进入，未确认不代表平台不支持。30 FPS 和 60 FPS 只设置目标值，本次运行中有效。
- 抖音普通启动先点 Sidebar，预期 unconfirmed。点顶部 Open Bar 先检查宿主支持，再尝试跳转，6 秒内没有回调则显示超时。跳转本身不改变来源。用测试账号从抖音侧边栏卡片回到游戏后再点 Sidebar，预期 confirmed。普通切后台再回来应恢复 unconfirmed。未接入时显示 unavailable。按钮不发奖，来源查询结果不能用于服务端验奖。
- 录屏不可用时显示 Rec N/A。抖音允许录屏时，点 Record 主动申请最多 30 秒的静音游戏录制，再体验数字挑战。点 Stop 后用 Status 刷新，只有 Ready 表示收到了非空片段路径。若 SDK 没有返回停止回调，10 秒后再点 Status 应显示 Failed (-4)。Discard 或退出会放弃该路径，不保证删除平台文件。示例不会分享视频。
- [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)注入三个平台契约。[面板](Assets/Game/Features/OrbitMerge/DevicePanel.cs)只调用契约。[录屏适配器](../../Packages/com.hcgf.adapter.douyin/Runtime/DouyinMiniGameAdapters.cs)按会话隔离回调。

### 登录和分享的接入边界

Device 不提供授权和分享按钮。需要接入时，按组合根示例注入 [IPlatformService](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs)，用调用方的取消令牌分别调用 `await platform.LoginAsync(ct)` 和 `await platform.ShareAsync(title, imageUrl, ct)`。两者均应由对应的玩家操作触发。先检查返回状态，取消、不可用或拒绝时停止，不在界面显示或记录登录码。登录码需在服务端核验，微信分享仅返回已发起，不能据此发奖。

在仓库根执行 `dotnet run --project Tools/DotNet/Tests/HCGF.PlatformStudio.Tests -c Release`。[两个双端示例](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/PlatformRequestTests.cs)演示预取消、等待期间关闭、重新发起，以及旧回调迟到。宿主为测试替身，无需真实账号，不会实际分享。平台实测要求见[发布待办](ReleaseGates.md)。

## 架构与核心切片索引

本工程作为独立 Unity 2022.3 LTS 项目通过 `Packages/manifest.json` 引用仓库内 `com.hcgf.*` 包。平台和框架实现集中在组合根，玩法通过契约访问。以下路径相对独立工程。

| 层级 | 权威参考文件 | 演示核心能力 |
| :--- | :--- | :--- |
| **组合根 (`Game.Bootstrap`)** | `Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs` | `HcgfGeneratedBootstrap.InstallAll` + `StagedBootPipeline` + `IAdContextProvider` + `IProductCatalogSource` + JSON 配置表与外键校验注册 |
| **纯核玩法 (`Game.Core`)** | `Assets/Game/Core/OrbitMergeBoard.cs` | `noEngineReferences: true` 4x4 合成棋盘与撤回栈 |
| **生成配置 (`Game.Core`)** | `Assets/Game/Core/Configs/Generated/*.g.cs` | 纯 C# POCO 配置表（`ItemConfig` / `LevelConfig` / `ProductConfig` / `LocalizationKeys`），源文件位于 `Sources/ConfigSource/JSON/` |
| **契约级 UseCase (`Game.Features`)** | `Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs` | `OrbitMergeSaveModel`（`SaveBinaryIO`）、`ILocalClaimLedger` 单桶防重、`IRewardFulfillmentPort`、隐私同意、冻结报价激励广告、12 规则插屏、去广告内购、云存档 CAS、多语言切换与调试面板调度 |
| **Passive MVP + R3 (`Game.Features`)** | `Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs` | `[HcgfWindow]` 元数据、`ReactivePresenterBase`、`WindowScope` 内全量 `BindDisposable` 防泄漏 |
| **Passive View (`Game.Features`)** | `Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs` | uGUI、`TMP_Text`、布局、输入转发与状态渲染 |
| **场景生成 (`Game.Editor`)** | `Assets/Game/Editor/OrbitMergeSceneBuilder.cs` | 以脚本化方式构建 `Assets/Game/Scenes/OrbitMergeFlagship.unity`（避免手改复杂 `.unity` YAML） |
| **Unity PlayMode 测试** | `Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs` | 真实场景启动与端到端交互 PlayMode 验证 |

## 运行与验证方式

### 1. 命令行隔离运行 PlayMode 测试（推荐，不冲突 Editor 锁）
在仓库根目录执行：
```bash
./Tools/Scripts/run_unity_tests.sh sample
```

### 2. 在 Unity Editor 中直接运行
1. 使用 Unity 2022.3 LTS 打开 `Samples/OrbitMergeFlagship/` 工程目录。
2. 打开场景 `Assets/Game/Scenes/OrbitMergeFlagship.unity`（如需脚本重建，点击菜单 **HCGF -> Sample -> Build OrbitMergeFlagship Scene**）。
3. 点击 **Play**，在 Game View 中直接体验合成、撤回、隐私授权、激励广告、插屏决策、去广告内购、云同步与中英切换；配合 **HCGF -> Studio -> Open HCGF Studio**（Simulation & Diagnostics 面板）可实时注入故障并查看 `AdDecisionTrace`。

### 本机 Go 联调

先执行 `node --test Tools/Verification/orbit-bff.test.cjs`（Node 22、Go）。[联调脚本](../../Tools/Verification/orbit-bff.test.cjs) 编译本地 BFF，使用随机回环端口和临时 SQLite。两个测试账号分别按 PUT → POST 和 POST → PUT 写入，故意漏传字段，确认返回 400 且旧档不变，再处理 409 并更新为 v2。服务进程重启后对比两个账号的冷档，并核对开发收据、退款重放及两个权益入口。只使用本机开发身份，不会触发真实交易。

从仓库根运行 `./Tools/Scripts/run_unity_tests.sh sample`，需要 Unity、Go、rsync、curl 和 sqlite3。脚本启动临时 SQLite 实例和只监听 127.0.0.1 的开发服务。PlayMode 用 UnityWebRequest 验证鉴权、校时、版本冲突、账号隔离，并在合成、撤回和重放后通过 Cloud Sync 按钮提交棋盘、分数与合成次数，随后读取服务端数据并核对。重放相同进度只发一次金币。重载场景会检查本地隐私、钱包和去广告权益。

脚本还会执行 [LocalGoBff 用例](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs)，用 HttpPurchaseVerificationGateway 在临时库中对 wechat_midas 和 douyin_pay 预创建 gems_500 订单，重复相同请求须返回同一订单。轮询 PENDING 不得给出可发放奖励，切换账号查询他人订单和提交空收据都应被拒。此测试不拉起支付，不向外部渠道发请求。

直接按 Play 仍使用开发模拟服务。Test Runner 未设置脚本提供的端口时跳过独立 Go 用例。广告与购买使用模拟渠道。开发模拟云档只在当前进程有效。详见[验证范围](../../Docs/AI/UnityProjectContext.md)。

### 跨设备恢复合成棋盘

[微信和抖音共用测试账号的操作记录](Validation.md#基线-6c29a99f)。遇到 network_unavailable 时，服务端可能已完成写入。若重试出现 cloud_version_conflict，先到 Save Lab 点 Restore Board 比对版本。Board matches 表示内容一致，可以继续同步。Local board differs 时请保留两端进度，不要强行覆盖。正式项目应提供冲突选择，并对支付和发奖使用独立的幂等操作号。

[双客户端复验](Validation.md#基线-82789233)使用独立本地测试库。第二个客户端用同一开发身份 GET /v1/save，保存返回的 payloadBase64，再用当前 version 作为 expectedVersion，PUT 原内容推进版本。首个客户端再点 Cloud Sync CAS 应显示 cloud_version_conflict。进入 Save Lab 确认 Restore Board 显示 Board matches 后才能继续上传。若要验证不同进度保护，第二客户端可用 OrbitBoardCheckpoint.Encode(new OrbitMergeBoard()) 保存初始棋盘，测试后按最新版本写回之前备份，再次确认。

1. 在 Merge 点 Merge Pair，再点 Cloud Sync CAS，记录版本号。用空的本地存档、同一测试账号和同一个 BFF 进入 Live Ops → Save Lab → Restore Board。隔离脚本会为第二台模拟设备创建独立文件目录，无须清空现有存档。若只想在模拟服务试用，从初始棋盘合成一次、同步、Undo 回初始棋盘，再点 Restore Board。
2. 恢复成功后点 Back to Merge，首次合成后第一行应为 T1、T2、T1、T2，分数 30。Undo 历史不会跨设备迁移。恢复不发金币，不改付费资产、权益、隐私或其他玩法。继续合成至 60 分，再次恢复旧版时应提示 Local board differs。此后上传会返回 restore_required，防止误覆盖。若两端完全一致，Restore Board 只确认版本，允许后续 CAS 上传。
3. [OrbitBoardCheckpoint 与 RestoreBoardAsync](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 使用 76 字节的 v1 快照。头四字节为十六进制 4F 4D 01 00，随后按小端写入 18 个 Int32，依次为分数、合成次数与按行排列的 16 格。按当前规则回放校验，最多 8192 次合成以限制单次校验耗时。超限、旧版统计摘要或布局不一致时拒绝恢复。更改合成规则须升级格式并提供迁移。
4. [PlayMode 端到端用例](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs) 验证第二个本地目录、重载、继续游戏、拒绝覆盖和畸形远端数据。示例使用固定开发身份，正式项目需要接入真实鉴权与冲突选择。它只恢复合成棋盘，其他玩法与跨设备经济对账另行处理。

### 三连棋与 Utility AI

点击 Line Duel 进入 4×4 棋盘，点空位下 X，横竖或斜线连成三个即获胜。电脑下 O，先选能当场获胜的位置，其次拦截玩家，最后优先占据中心。每格对应一个 Utility AI 动作，已占格子的得分为零。New Round 清空对局，Merge 返回合成。棋局只在当前对局内保留，胜利推进 Live Ops 的任务、战令与活动进度，不直接发放货币。

按从左到右、从上到下的顺序给棋格标 0 到 15。先点 1、2，电脑占 5、0，再点 3 即可获胜。重开后点 0、1、3，电脑占 5、2、8，沿斜线获胜。每局结束后都应锁定所有格子。

| 阅读顺序 | 职责 |
| --- | --- |
| [LineDuel](Assets/Game/Core/LineDuel.cs) | 在纯 C# 棋盘上判断连线、选择 AI 行动，不访问 Unity 或存档 |
| [DuelContracts](Assets/Game/Features/Duel/Contracts/DuelContracts.cs) | IDuelRound 暴露只读局面和落子命令。IDuelPresenter 从只读快照渲染，IDuelView 接收标题和棋格显示指令 |
| [DuelUseCase](Assets/Game/Features/Duel/DuelUseCase.cs) | 每局拥有独立棋盘，提供行动结果、终局状态和胜负提示 |
| [DuelPresenter](Assets/Game/Features/Duel/DuelPresenter.cs) | 把棋格映射为 X、O、+，决定空位是否可点击 |
| [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) | 给宿主注入每局工厂和表现层实现。其他玩法只依赖 Duel.Contracts |
| [宿主](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) → [订阅](Assets/Game/Features/OrbitMerge/OrbitMergeHudPresenter.cs) → [视图](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) | 宿主管理模式切换、首次获胜结算和快照。窗口在 R3 订阅中分发快照，复用原有 uGUI 绑定，避免重开时重复注册按钮事件 |

### 小游戏非开发脚本预检

在已安装对应平台 SDK、已设置渠道宏的独立 Orbit 工程副本中执行。关闭该副本的 Unity，保留原导出工程和实测数据。按[契约表](Validation.md#发布组合根复验)逐项用 [CLI 切换提供者](../../Docs/recipes/manage-modules-and-platforms.md#在独立小游戏工程切换平台桥)，每次核对预览中的 `WHEN` 与平台一致。不要在主工程执行。

从仓库根目录运行以下命令。将 `UNITY_BIN` 设为装有 WebGL 支持的 Unity 2022.3.62f3 可执行文件，将 `PROJECT` 设为隔离副本中含 Assets 的工程绝对路径。微信使用 WeChat，抖音改为 Douyin。

```bash
set -e
test -d "$PROJECT/Assets" && test ! -e "$PROJECT/Temp/UnityLockfile" || exit 1
mkdir -p "$PROJECT/Assets/Editor"
cp Tools/Verification/WebGL/OrbitPlayerPreflight.cs "$PROJECT/Assets/Editor/"
log=$(mktemp /tmp/orbit-player-log.XXXXXXXX)
echo "$log"
ORBIT_MINIGAME=WeChat "$UNITY_BIN" -batchmode -nographics -quit \
  -buildTarget WebGL -projectPath "$PROJECT" -logFile "$log" \
  -executeMethod OrbitPlayerPreflight.Run
grep -F '[OrbitPlayer]' "$log"
```

[预检脚本](../../Tools/Verification/WebGL/OrbitPlayerPreflight.cs)使用 Unity 的非开发脚本编译选项，在全新临时目录核对业务程序集和本端 Bridge。缺少必需程序集、含另一端 Bridge、含在线或商业模拟程序集均失败。未选渠道时检查 HCGF004，旧选择导致 Editor 编译失败时检查 HCGF005。若仅见无输出程序集，请在日志中向前查找编译错误。此检查不生成 IL2CPP 包，不校验场景中的测试身份、凭据、服务地址或真实渠道回调。

### 非开发 IL2CPP 本地验收

使用独立的 SDK 工程副本，按上一节先验证脚本。以下流程用于核对非开发分支、包体和离线降级。测试 AppID 和占位地址不能用于上架。

1. 从源工程复制原始 OrbitMergeFlagship 场景，确认开发 BFF 端口为 0。保留上一步生成的选择。不要再次执行 ConfigureDevelopmentPlayer。
2. 在**隔离副本的测试驱动**中把 OrbitTT.Export 的 isDevBuild 设为 false、buildOptions 设为 BuildOptions.None，或把 OrbitWX.Export 的 DevelopBuild 设为 false、CDN 改为隔离测试地址。仅验本地分包时可用 `https://orbit.invalid`，不依赖远端下载。分别通过 DOUYIN_APP_ID、WECHAT_APP_ID 提供目标测试身份。保持 SDK 本身不变。
3. 执行上一节的 Unity 命令，入口换成 `OrbitTT.Export` 或 `OrbitWX.Export`。使用空输出目录。检查 Build Finished 与进程退出码、Player 的 Game.Bootstrap.rsp 编译宏以及 Library/Bee/artifacts/WebGL/ManagedStripped 下实际保留的程序集。
4. 原始 BuildTT 或 BuildWX 完整保留，复制整个目录做导入准备。核实运行时没有引用外置符号表，单独归档[实测文件](Validation.md#非开发-il2cpp-导出与无地址降级)，导入副本开启域名校验。若渠道要求运行时读取符号，请先调整导出策略并重新构建。
5. 在仓库根对导入副本运行下列命令。将 PLATFORM 设置为 Douyin 或 WeChat，导出对应的测试 AppID 环境变量。RAW_EXPORT 和 EXPORT_COPY 分别指向含 webgl 子目录的 BuildTT 或 BuildWX 原件和副本。SYMBOL_ARCHIVE 是独立的归档目录，保留 SDK 的原始文件名。三个目录不能重合或嵌套。检查通过后再复制其中的 tt-minigame 或 minigame 到独立目录导入开发者工具。

```bash
set -e
node Tools/Verification/WebGL/texture-depth.cjs "$PLATFORM" "$EXPORT_COPY"
node Tools/Verification/orbit-release.cjs "$PLATFORM" "$RAW_EXPORT" "$EXPORT_COPY" "$SYMBOL_ARCHIVE"
```

[只读检查](../../Tools/Verification/orbit-release.cjs)会调用对应平台的 check-export.cjs。若报告 Import copy drift，请重新从原件复制，检查漏移的符号表、私有配置及额外改动。若出现运行时符号引用，暂停移出，核对加载方式。静态检查仅识别直接文件名引用，动态拼接仍需实测。微信要求 urlCheck 为 true。抖音如未声明该字段，报告为 null，仍须核对工具设置。

在未配置服务的包中冷启动，点 Cloud Sync CAS、Merge Pair，再次同步并重载。同步应明确报告不可用，不能清空本地进度或产生未处理异常。再用配置了本地服务的开发包验证正常同步和冲突处理。离线降级通过不能证明生产身份、真实支付或正式域名可用。

### 同一输入基线验收

设置 `ORBIT_EVIDENCE_DIR` 后，三端脚本在构建前后检查样本 URP 全局设置。若报告资产缺失、引用不符或 GUID 重建，先检查 `Assets/UniversalRenderPipelineGlobalSettings.asset`、同名 `.meta` 与 `ProjectSettings/GraphicsSettings.asset`。保留本地改动，在干净副本中恢复三者并重新验证。不要把主工程的图形设置直接复制给独立样本。

在仓库根目录运行。先完成 verify_all，再固定工作区，期间不要重新生成分析器或修改包、配置和脚本。准备两个平台的测试 AppID、SDK、Unity 与 Node.js。下例把小游戏指向本地 HTTPS 开发服务，Editor 会另起临时 HTTP 服务。不要把临时身份、证书或调试设置带入正式环境。

```bash
set -e
node --test Tools/Verification/orbit-baseline.test.cjs Tools/Verification/orbit-runtime.test.cjs
export ORBIT_EVIDENCE_DIR="$(mktemp -d /tmp/orbit-baseline.XXXXXXXX)"
echo "$ORBIT_EVIDENCE_DIR"
./Tools/Scripts/run_unity_tests.sh all
export ORBIT_AD_MODE=sim ORBIT_BFF_PORT=49690 ORBIT_BFF_HTTPS=1
./Tools/Scripts/export_sample_wechat.sh /path/to/minigame.unitypackage
./Tools/Scripts/export_sample_douyin.sh /path/to/com.bytedance.starksdk
node Tools/Verification/orbit-baseline.cjs compare
```

[比对脚本](../../Tools/Verification/orbit-baseline.cjs) 在 Unity 启动前检查隔离副本。每端写入独立的 `*-inputs.json`，包括八个包、样本 Assets、Packages、ProjectSettings、Sources、Go 源码与迁移、验证脚本的文件哈希，另列对应 SDK 指纹。完成后写入 `Editor.json`、`WeChat.json` 或 `Douyin.json`，记录文件差异、实际依赖锁和测试结果或导出文件的哈希。小游戏另列场景端口、HTTPS、广告模式和生成的提供者。每次使用空目录，失败记录不会被覆盖。

比较通过后仍需审查 changes。微信输入覆盖、开发场景参数、适配器引用、编译宏和平台 SDK 属于预期差异。必须另核对实际 SDK 版本、运行时身份、用户操作、服务端结果和包体。清单不保存凭证、原始日志或测试 XML，只凭哈希无法证明功能通过。验收时把运行步骤及结果记入 [Validation.md](Validation.md)。

### 核对开发者工具运行副本

保留原始导出目录，把小游戏目录完整复制到独立测试目录，再用开发者工具打开副本。先执行上面的 compare。将预期的测试 AppID 放在当前进程的 `WECHAT_APP_ID` 和 `DOUYIN_APP_ID` 环境变量中。下面四个路径变量分别指向原始导出和开发者工具实际打开的目录，根目录都应直接包含 `game.js`。在重载前和实测后各运行一次。

```bash
node Tools/Verification/orbit-runtime.cjs "$ORBIT_EVIDENCE_DIR" WeChat "$WX_EXPORT" "$WX_IDE"
node Tools/Verification/orbit-runtime.cjs "$ORBIT_EVIDENCE_DIR" Douyin "$TT_EXPORT" "$TT_IDE"
```

[只读检查](../../Tools/Verification/orbit-runtime.cjs) 会先对照导出清单，再比对副本。缺文件、额外脚本、分包被替换、AppID 错误或私有配置覆盖成其他 AppID 都会中止。忽略 .DS_Store 和微信新增的 .plugincache/codesplit/log/latest.log。开发者工具会改写项目配置，因此单列变化字段、私有设置键和 urlCheck。null 表示未显式设置。需人工复核打包规则、基础库和网络校验状态。检查通过只能确认磁盘副本，仍应在工具内重新编译并检查运行日志，避免命中旧缓存。报告不写入 AppID 值。

### 导出开发包

在仓库根执行，使用本机已有的官方 SDK。脚本生成临时独立工程，保留工程供开发者工具导入和排错。需先安装相应 Unity WebGLSupport，两端分包校验还需要 Node.js。

```bash
./Tools/Scripts/export_sample_wechat.sh /path/to/minigame.202603160259.unitypackage
./Tools/Scripts/export_sample_douyin.sh /path/to/com.bytedance.starksdk
```

微信开发包导出脚本在启动 Unity 前先运行 Node.js 校验器测试（需支持 node --test）。已有导出物可用 `node Tools/Verification/WeChat/check-export.cjs /绝对路径/BuildWX` 复核。脚本比对 game.js、project.config.json 与环境变量中的测试 AppID，检查未压缩数据包的 DATA_FILE_SIZE、旧文件残留及 Unity 二进制内容。若磁盘校验通过而微信仍报 mismatch data size，请对照控制台 fileSize、defaultSize 与本次导出的 data-package 字节数，仅清理编译缓存后重编译。保留存档，以便验证升级。首屏响应问题见[微信首触对照](Validation.md)。

可分别通过 WECHAT_APP_ID、DOUYIN_APP_ID 指定测试项目。未提供时微信默认游客配置，不能加载需要授权的 UnityPlugin。抖音开发脚本优先读取 DOUYIN_APP_ID，其次读取仓库根目录下已忽略的 `.local/orbit/douyin-appid` 单行文本，均未指定时可在导入时选择测试号。指定后核对项目配置与启动脚本中的测试身份。脚本只构建本地开发包，默认模拟广告和购买。未验证渠道服务的构建不可用于发布。

抖音脚本在启动 Unity 前运行[导出检查测试](../../Tools/Verification/Douyin/check-export.test.cjs)。已有导出物可在仓库根设置预期的 `DOUYIN_APP_ID`，执行 `node Tools/Verification/Douyin/check-export.cjs /绝对路径/BuildTT`。使用同一次构建的完整 BuildTT，包含 tt-minigame 和 webgl/Build。不要把新分包单独覆盖到旧工程上。

TTSDK 6.9.4 在首次导入时若出现 `ttsdk_tools.dll` 的 AssemblyUpdater Error 131，并提示缺少 Newtonsoft.Json 13，可只在抖音临时工程给 Editor 提供已验证的 DLL。使用 Unity 官方 `com.unity.nuget.newtonsoft-json@3.2.1` 的 Runtime 目录，勿用 AOT 版本。若项目已经通过 UPM 或其他插件提供该程序集，则不设置此变量。

```bash
ORBIT_TT_EDITOR_JSON_DLL=/path/to/com.unity.nuget.newtonsoft-json@3.2.1/Runtime/Newtonsoft.Json.dll \
  ./Tools/Scripts/export_sample_douyin.sh /path/to/com.bytedance.starksdk
```

脚本校验 DLL 的 SHA-256 并仅写入副本的 Assets/Editor。未知版本、目标文件已存在或 UPM 已锁定同包时停止。Configure 应出现 `[OrbitTT] Newtonsoft.Json verified for Editor, excluded from WebGL.`。未设置变量时保留原导出行为。见[导入与桥接复验](ValidationEvidence/DevelopmentIntegration/Bridge.txt)。此选项未做完整 IL2CPP 包体复测。

- 报 APPID 时核对测试环境变量、project.config.json 和 game.js。不要改正式配置。
- 报 wasmcode 或 data-package 时对照 game.js 的 CODE_FILE_MD5 和 DATA_FILE_MD5 与相应文件名前缀，核对 GAME_NAME、分包加载开关和 DATA_FILE_SIZE。若提示 Stale or incomplete player，说明分包内容与 Unity Player 不匹配。请从同一次构建重新复制完整目录再检查。
- [校验器](../../Tools/Verification/Douyin/check-export.cjs)只读取当前 TTSDK 样板中的静态字段，不执行 game.js。更换 SDK 后若字段格式变化，先复核新模板和加载行为。导入工具后仍需核对实际请求、启动和存档。

### 平台广告开发包

在上面的导出命令前设置 `ORBIT_AD_MODE`。仅对隔离的小游戏开发包生效，支付渠道和收据验证仍为模拟。通过 [Editor 配置](Assets/Game/Editor/OrbitMergeSceneBuilder.cs) 创建本平台设置，由 [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 在安装模块前注册。不要提交临时工程和测试广告位。

| 模式 | 配置与验收 |
| --- | --- |
| `sim` 或未指定 | 主界面和 Ad Lab 使用开发模拟。适合练习故障注入和发奖幂等 |
| `probe` | 选择平台广告提供者，忽略广告位环境变量。检查 Boot 的 IAdMediationProvider 显示 Prod hcgf.ads.wechat 或 hcgf.ads.douyin。主界面同意后点 Watch Rewarded Ad 应返回不可用，金币不变，禁止自动回退到模拟。Ad Lab 应提示需要模拟提供者 |
| `platform` | 微信需同时设置 `ORBIT_WECHAT_REWARDED_UNIT` 和 `ORBIT_WECHAT_INTERSTITIAL_UNIT`，抖音使用 `ORBIT_DOUYIN_REWARDED_UNIT` 和 `ORBIT_DOUYIN_INTERSTITIAL_UNIT`。只使用当前测试 AppID 的测试广告位，缺值时停止导出。测试授权、中断、完整播放和重复回调，见[渠道复验](Validation.md#渠道与真机复验) |

例如 `ORBIT_AD_MODE=probe ./Tools/Scripts/export_sample_douyin.sh /path/to/com.bytedance.starksdk`。两种平台模式均应走主界面广告按钮。Boot 中的 Prod 只说明选择了平台实现。测试前记录已有金币、隐私授权及免广告权益，避免把权益拦截或频控误判成广告位异常。

### 短屏与宿主菜单

打开微信模拟器 Nexus 5（360 × 640），等待 Loaded。检查右上角菜单及「更多游戏」展开时，Flush 和 Live Ops 均完整可见。点 Live Ops → Merge，检查页面能往返。再切回 iPhone 12/13 (Pro)，检查底栏 Buzz、Inbox、News 和顶部按钮。首触失败时先记录当时的机型和入口，再做下方诊断。

[HUD 的 FitControls](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 使用 SafeAreaFitter 子节点的当前尺寸。按 1080 参考宽度计算，最外排中心距中线 862，按钮半高 44。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 初始化平台后调用 SafeAreaFitter.Bind，使用平台返回的安全区。顶部再为宿主菜单留出可用高度的八分之一，底边留出随 HUD 缩放的 48 个设计单位。可用高度充足时保持居中，空间不足时下移或等比缩小。更改行距或按钮高度时同步复核 [Hud_ReservesMenuClearance_WhenSafeAreaChanges](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs)。这些数值属于样本排版，其他项目应按自身布局和目标设备实测。

### 微信首触与弹窗诊断

**P1，待人工和真机确认。** 以下步骤保留用于对照复现。原生 Canvas 也出现过丢事件和偏移，根因未定。普通开发集成无需反复执行首触专项。不要给框架加入自动点击、固定偏移或强制切后台逻辑。发布前按[人工复验要求](ReleaseGates.md#微信输入与图形复核)对照设备与事件。

[微信隔离导出](../../Tools/Verification/WeChat/OrbitWX.cs) 默认通过 SDK 关闭「优化建议」弹窗，保留性能监测和控制台报告。缓存上限设为 8 MiB，清理时额外释放 1 MiB。要对照弹窗行为，在启动导出脚本及后续校验或复制命令时均指定 `ORBIT_WX_SUGGEST_MODAL=1`。默认校验器会拒绝仍启用弹窗、停用监测或缓存超限的旧导出物。正式工程和 SDK 源文件不变。

完整重载后，先记录首次直点 Live Ops 的结果。若首次点击引起整个模拟器和窗口顶栏一起移动，重新读取按钮位置。另做一次仅聚焦工具标题栏、等待 Loaded 后首次直点的对照。记录是否切后台、是否出现原生事件。拖动或再次点击成功只算恢复。见[窗口对照](Validation.md#微信重载与三端玩法对照)。

遇到 Loaded 后第一次点击无响应，或开发者工具弹出「优化建议」后点击失效时，先用可逆的 Live Ops 和 Back to Merge 对照。不要重复点购买或领奖。将指针移到模拟器外并点击工程的空白区域，再回画布点 Live Ops。若仍无效，使用模拟器 Actions → Home → 1001 返回游戏。此操作会引发真实前后台事件，限时玩法应检查是否需要手动 Resume。

要判断是否触发微信原生回调，在仓库根目录执行以下命令，路径为上一步导出的 BuildWX。

```sh
node --test Tools/Verification/WeChat/check-export.test.cjs
node Tools/Verification/WeChat/input-copy.cjs /绝对路径/BuildWX
```

1. [副本工具](../../Tools/Verification/WeChat/input-copy.cjs) 先校验原始包，再复制到临时目录。将终端最后输出的目录导入微信开发者工具。仅供本地调试，禁止上传。工具不修改 Unity 工程和原始包，不复制开发者工具私有配置或插件缓存。
2. 在 Console 过滤 `OrbitInput`。从最近一条 ready 开始计数。等 Loaded 再点 Live Ops，期望 down 和 up 各加一，界面切换。等控制台出现检测报告再重复。若显式启用优化建议弹窗，先关闭弹窗。前 3 分钟每 5 秒输出一次 tick，便于区分事件未送达和日志停更。[计数脚本](../../Tools/Verification/WeChat/input-trace.js) 不读取触点位置、身份或事件参数，仅在本机控制台输出。
3. 若 tick 持续、触摸计数未变，先排查模拟器焦点与输入投递。计数增加但界面未变，再检查 SDK 输入绑定、EventSystem 焦点及遮挡。用 Home → 1001 验证 hide 和 show 计数分别加一。结束后切回原始工程并重编译，清除日志筛选。导出校验器拒绝带有诊断标记的 game.js。

如果需要排除 Unity 的影响，可单独生成微信原生对照工程。

```sh
node Tools/Verification/WeChat/input-copy.cjs /绝对路径/BuildWX --native
```

导入输出的 OrbitNativeInput 临时目录，核对同一 AppID、基础库、机型和缩放。此工程只包含 project.config.json、竖屏 game.json 和[原生画布脚本](../../Tools/Verification/WeChat/native-input.js)。不要上传。必须看到 Native canvas、Down 0、Up 0、Hide 0、Show 1，若仍显示 Unity 则重载项目后重新确认。首次点击画布，预期背景变绿，Down 和 Up 均为 1，Hide 保持 0。单独记录 Home 返回后的结果，不计入首触。若原生对照也失败，保留人工鼠标及真机复验项，不在游戏中补发触摸。

#### 微信原生触点校准

若计数增加却点错按钮，单独执行下列命令。在微信开发者工具导入输出的 OrbitCalibration 目录，只做本地测试。不要上传或复制到游戏包中。

```sh
node Tools/Verification/WeChat/input-copy.cjs /绝对路径/BuildWX --calibrate
```

[校准页](../../Tools/Verification/WeChat/calibration.js)显示窗口与画布尺寸、按下 D、抬起 U、取消 C、隐藏 H、显示 S。仅在本页内存中保留最近触点，隐藏或取消时清除。先点右上青色方块，再点左下。橙色加号应始终落在方块内。以 390×844 窗口为例，两点逻辑中心分别为 (312,169)、(78,675)，与工具显示缩放无关。

- 初始 H0 S1，首点应为 D1 U1 C0。若一直 D0 U0，先检查宿主是否投递事件。分别记录鼠标、自动化和真机结果。
- 若加号偏离，在两种缩放下分别记录可见位置与 client 值，再单独验证切后台恢复。不要根据单个窗口硬编码输入补偿。未确认命中前避免操作同意、支付和领取按钮。参见[原生对照数据](Validation.md#微信原生坐标对照)。

#### 微信与抖音开发者工具同时打开时的触摸排查

在本机自动化测试中，抖音工具执行 Compile 后，已经打开的微信窗口可能不再投递触摸。只切换窗口未稳定复现。建议先完成抖音编译，再在微信选择 Project → Reload This Project，等 Loaded 后首点可逆入口。两端之间切换时先保持两份构建不变。普通编译与完整重载的结果需分别记录。

1. 用上面的原生画布，首点确认 1/1。仅切到抖音窗口再返回，点同一位置，应为 2/2。
2. 在抖音点 Compile，无需触摸抖音画布。回微信点同一位置并记录计数。计数不增时，先按原状态记失败，再分别试普通编译、完整重载、Actions → Home → 1001。后两种操作会改变游戏状态，不能算首触通过。
3. 换带计数的 Unity 副本，保留相同机型、缩放和基础库。确认 tick 正常，再比对 start/end、hide/show 与实际按钮结果。最后切回干净导出包重新验证。详见[同版对照记录](Validation.md#微信切窗与原生触摸对照)。

这项对照只能定位本机丢事件的环节，人工鼠标与真机需单独采证。不要在业务层自动重放触摸，避免重复购买和重复领奖。

### 微信 worker 异常对照

在仓库根目录用相同的 BuildWX 生成独立对照。导入输出目录，选择无云服务，保持测试 AppID、基础库和模拟器版本一致，仅供本地排查。

```sh
node Tools/Verification/WeChat/input-copy.cjs /绝对路径/BuildWX --native-worker
```

1. 确认 [原生画布](../../Tools/Verification/WeChat/native-worker.js) 显示 Tap to start worker，控制台出现 `[OrbitWorker] ready`。此时尚未调用 createWorker，记下错误数量。
2. 点一次画布。应依次出现 start、pong，背景变绿。没有 start 先查触摸投递，有 start 没有 pong 则消息链路未通过。不要只看错误数量。
3. 若有未处理的 Promise 异常，点堆栈首个链接，在 Sources 中记录 sourceURL、行列、基础库版本，和同机 Unity 包比对。不要屏蔽错误。复现记录见 [Worker-1](Validation.md#worker-1-微信开发者工具对照)。真机仍须单独验证资源读写、冷启动和错误回调。

### 连接本机 Go BFF

在仓库根目录执行以下命令。使用一次性的开发账号和新数据库，不接入真实身份或商业凭据。持久库首次启动会绑定环境，切换开发鉴权开关时须使用另一份数据库。出现 SQLite environment mismatch 时先检查库路径与模式。旧库升级见[环境隔离](../../Docs/modules/save-and-data.md#go-持久库环境隔离)。

```bash
dbdir=$(mktemp -d)
(cd Server/hcgf-bff && HCGF_BIND_HOST=127.0.0.1 PORT=18766 HCGF_ALLOW_INSECURE_DEV_AUTH=true HCGF_WEBHOOK_SECRET="" HCGF_CATALOG_PATH="" HCGF_SQLITE_PATH="$dbdir/mini.db" go run ./cmd/hcgf-bff)
```

在另一个终端用同一仓库构建。在上节导出命令前加 `ORBIT_BFF_PORT=18766`。此参数仅用于隔离开发包，指定后生成器选择 `hcgf.online.cloud.http`，组合根把服务地址固定到本机回环。未指定时仍使用 `hcgf.online.cloud.sim`，不需要服务器。模拟器必须能访问本机开发地址，真机上的 127.0.0.1 指向手机。

1. 导入本地导出物，确认测试 AppID。重新编译，合成后点击 Cloud Sync CAS。
2. 将界面显示的版本与数据库 `cloud_saves_v2` 的 `version` 对照。停止服务后可在第一个终端使用 `sqlite3 -readonly "$dbdir/mini.db" 'select bucket,version,payload_base64 from cloud_saves_v2;'`，按下方格式解码 Base64 核对分数、合成次数和棋盘。
3. 两个模拟器使用同一演示账号，主界面采用 KeepRemote，旧版本写入被拒绝，重复点击不会覆盖对方进度。主界面上传合成棋盘，不自动合并两份不同棋盘。冲突处理示例见 [Race](#race-双客户端存档冲突)。网络拒绝要检查开发者工具的域名和协议诊断，不能用模拟成功代替服务端证据。

#### 本机 HTTPS 联调

[5f03bf4 的联调记录](ValidationEvidence/5fdfec5a/CloudSync.txt)使用开发身份和同一份 SQLite。微信写入 v1，抖音首次请求超时，重试后检测冲突，读回再同步。复验同时检查客户端结果、服务端请求与数据库版本。使用域名调试选项时只改授权的测试工程，先记录原值，结束后恢复、重编并复核。正式环境须开启校验。

[Go 服务](../../Server/hcgf-bff/cmd/hcgf-bff/main.go) 支持直接监听 HTTPS。启动前确保有适用于 IP 127.0.0.1、客户端已信任的证书链及对应私钥。文件放在工程外，仅服务端读取。客户端、Unity 资源和导出物不得包含私钥。

```bash
: "${cert_file:?需要证书路径}" "${key_file:?需要私钥路径}"
dbdir=$(mktemp -d)
(cd Server/hcgf-bff && HCGF_BIND_HOST=127.0.0.1 PORT=18766 \
  HCGF_TLS_CERT_FILE="$cert_file" HCGF_TLS_KEY_FILE="$key_file" \
  HCGF_ALLOW_INSECURE_DEV_AUTH=true HCGF_WEBHOOK_SECRET="" HCGF_CATALOG_PATH="" \
  HCGF_SQLITE_PATH="$dbdir/mini.db" go run ./cmd/hcgf-bff)
```

先将 cert_file 和 key_file 设置为文件绝对路径。两项均未设置时监听 HTTP，缺一项或无法加载会退出。确认日志出现 BFF HTTPS enabled。可用 `curl --cacert "$cert_file" https://127.0.0.1:18766/healthz` 验证自签测试服务，这个命令不会把证书安装到开发工具。

- 运行[小游戏导出配置](Assets/Game/Editor/OrbitMergeSceneBuilder.cs) 前，同时设置 `ORBIT_BFF_PORT=18766 ORBIT_BFF_HTTPS=1`。仅指定端口仍使用 HTTP。手动 Editor 联调在启动前设置 `HCGF_TEST_BFF_PORT=18766 HCGF_TEST_BFF_HTTPS=1`，主场景 Editor 默认云存档仍为模拟。隔离测试脚本自建 HTTP 服务，不继承这些证书设置。
- [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 仅在开发模式下连接回环地址。HTTPS 的 Resume Grant 使用独立存档标识。协议切换前先在原服务完成待恢复交易。
- 抖音 4.27.0.1 仅在授权的独立调试工程中使用本机域名豁免。先记录 Details → Project Configuration 中的域名选项及项目文件原值。变更后点 Compile，仅 Refresh 可能仍沿用上次设置。以服务端新增会话和云档读回为准。调试后恢复原值，再次 Compile 并确认预期的域名限制。正式验收使用受信证书与获准域名。
- [超时和取消](../../Docs/modules/platform-matrix.md) 可运行 run_unity_tests.sh sample 中的 Network_StalledLoopback_Timeout_And_Cancel_While_Paused。它用本机无响应监听器检查暂停游戏时的一秒时限与主动取消。小游戏开发配置的单次请求时限是 5 秒，自动重试次数为 0。鉴权和后续业务请求分别计时。首连慢时先检查服务日志，终态失败后可以手动重试 Fetch。涉及发货或扣款时先查原订单，不能因客户端超时推断操作未执行。
- 从 Live Ops → Debug Lab 先检查 BFF 时间，再进 Order Lab 点 Reserve Pack，观察数据库。若控制台拒绝域名或证书且库中无新记录，只能确认失败处理。核对宿主的域名许可、证书信任及 IP 匹配。不要把本机开发鉴权服务暴露到外网。

### 开发会话过期与设备共存

1. 使用专用临时 SQLite 库和开发身份，按[本机 HTTPS 联调](#本机-https-联调)启动服务。微信和抖音分别从 Live Ops → Config Lab → Fetch 获取 go-4。一次请求超时后可能仍会在服务端留下会话。不要共享令牌或把数据库提交到仓库。
2. 仅在可丢弃的测试库中，按登录前后的行号差异定位第二个客户端新建的会话。将这些行的 created_at_ms 置为 0 模拟超过 24 小时。保留第一个客户端的登录记录和两边界面，不调整系统时间。将开发间隔改为 5，同库重启。
3. 第二个客户端按一次 Fetch。预期取得 go-5，旧会话失效，不需重开游戏。第一个客户端再按 Fetch 也应得到 go-5，原有效会话保持不变。用会话行数和云档版本对照，勿记录凭据。见[签发与清理规则](../../Docs/modules/save-and-data.md)和[实测](Validation.md#基线-6e7fa710)。
4. 服务端在 Server/hcgf-bff 下用 `go test -race -count=1 -run TestIssueSession ./internal/store` 复验批量上限、插入失败回滚及同账号多端有效会话保留。恢复开发工具原有设置并复核。

### 记忆配对和关灯解谜

从 Samples 大厅或棋盘上方进入。接入时先看 [纯核规则](Assets/Game/Core/PuzzleRounds.cs)，再看 [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 如何给每个 OrbitMergeUseCase 分配独立的 [MemoryUseCase](Assets/Game/Features/Stages/MemoryUseCase.cs) 和 [LightsUseCase](Assets/Game/Features/Stages/LightsUseCase.cs)。两者都实现 [IStageGame](Assets/Game/Features/Stages/Contracts/StageContracts.cs)。宿主用 StartRound 开局，只对 Tap 返回 true 的操作刷新状态并检查胜利。由宿主记录每局首次胜利，[StagePresenter](Assets/Game/Features/Stages/StagePresenter.cs) 把格值转成标签、颜色和按钮状态。

切换检查可按以下步骤操作。在 Lights Out 过关后直接退出，重进仍在原关。只有 Next Level 才推进关卡。进入第二关后切到 Memory，翻牌再切回，第二关步数应归零。再次打开 Memory 应看到 16 张盖牌，按相同顺序翻开时牌序已更新。局号和关卡只在当前实例内保留。

- 点击 Memory 后，每次翻开两张卡。相同字母保持可见，错配在下次翻牌时盖回。找齐八对后点 New Round 重新洗牌。`Core/PuzzleRounds.cs` 使用 DeterministicRng 和 Fisher–Yates 洗牌，相同种子的牌序一致。
- 点击 Lights Out 后，每次点击切换该格及上下左右的邻格。第一关依次点击左上角、第三行第三列即可全灭，再点 Next Level。未完成时 Restart 还原当局。关卡由可逆动作生成。
- 再点当前模式的 Merge 可返回合成，四个练习模式都不会改写合成钱包。触觉效果通过 IHapticsService 转发，强度与节流在平台层处理。

[按入口、代码和平台查阅实测证据及未覆盖能力](Validation.md)。小游戏开发包使用对应 SDK 的平台和存储实现，购买和广告为模拟，云传输默认模拟。测试环境的 AppID 通过开发脚本的进程环境传入，不需要写入工程。

### Live Ops 运营与经济

点击顶栏 Live Ops。进入后，棋盘换成四行操作。下方 Back to Merge 返回原盘。示例只用本地钱包和设备 UTC 时间，奖励不代表线上资格。

| 按钮 | 操作与结果 |
| --- | --- |
| Daily、Gift | 每个 UTC 日可分别领取 10 和 5 金币。Stats 查看本轮签到天数、当天礼包次数和战令赛季 |
| Quest、Pass、VIP | 在 Lights Out、Memory、Cargo、Meteor、Snake、Beacon、Forge Duel、Trail 或三连棋中获胜会推进进度。也可以点两次 +Run 模拟两次通关。任务满 2 次领 20 金币，战令满 100 XP 领 30 金币。VIP 检查独立的战令权益，免广告不会解锁高级档 |
| Early、Open、Grace、End | 切换活动窗口。只有 Open 允许计分，Open 或 Grace 可领奖。只改变这个活动的时间范围，不修改系统时钟 |
| +Run、Prize | 每次增加 1 点任务和 50 XP，活动开放时计 1 分。活动达到 2 分后可领一次 40 金币。不同模板独立提交，各自显示结果 |
| Free、Swap、Bag | 每天可免费领 1 体力，用 10 免费金币换 2 体力各一次。Bag 查余额。余额不足先领 Daily 再试。右下角 Snake 进入贪吃蛇 |

用空档执行 Daily、Gift、Open、两次 +Run、Quest、Pass、Grace、Prize、Free、Swap，最终净增 95 金币、3 体力。重启再点领取按钮应提示 already claimed，余额不变。活动窗口为演示临时状态，重启重新开放，分数和领取记录保留。

[组合根适配](Assets/Game/Bootstrap/LiveOpsBindings.cs)注册五个模板并将业务接口传给 [LiveOpsPanel](Assets/Game/Features/OrbitMerge/LiveOpsPanel.cs)。模板按各自目录放在 Assets/Game/Features 下，面板不直接依赖兄弟切片。Free 与 Swap 先用 IMonetizationOpportunityService.Evaluate 检查资格，再用稳定操作号执行。Swap 指定 FreeOnly，扣款与奖励在同一 HotProgress 批次内完成。上线前须改用可信时间、服务端活动资格和正式商品配置，移除模拟推进和时段切换。

### Cancel UI 取消打开中的弹窗

从 **Live Ops → Debug Lab → Cancel UI** 进入。[GuideTour.Probe](Assets/Game/Features/OrbitMerge/GuideView.cs) 向框架弹窗队列添加一个延迟完成的窗口和一个结果页。看到 Opening 时，窗口已显示，打开任务还没有返回。此时样本会再请求一次同类型窗口，预期第二个请求被拒绝。

1. 点 Got it 触发 HandleBackPressed。第一个窗口收到取消信号后才返回，模拟迟到的完成通知。结果页应显示 Queue resumed 和 `Duplicate blocked. Open canceled.`。点 Got it 关闭，原 Debug Lab 应可操作。
2. 再次进入，点 Skip tour 触发 `Close<GuidePresenter>`。结果页仍应正常出现。连续重复，两次打开之间不应留下遮罩。
3. 点 Live Ops → Popup Tour。首张应显示 01 / Live Ops。点 Skip tour 后整组退出，不应再显示取消实验的结果页。

普通业务操作应把 windowCt 传给可取消的加载。这里特意延迟返回来验证取消路径，依赖样本未启用全局输入阻塞。若宿主启用 InputBlocker，请用控制器、取消令牌或系统返回事件发起取消，避免等待已被阻塞的按钮。Got it 测的是返回路由，物理按键还需单独验收。

### Popup Tour 弹窗队列

点 Live Ops → Popup Tour。其他模式在同一位置保留原有按钮。

1. 第一张应为 Live Ops。点卡片外的 Merge，遮罩应拦截点击。
2. 连续用 Got it 阅读 Config Lab 和 Sound Lab。第三次确认后回到 Live Ops。
3. 重新打开，点 Skip tour，剩余两张应跳过。再次进入仍从第一张开始。

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 用 UIService 注册缓存窗口，在 Popup 层构建视图。[GuideTour](Assets/Game/Features/OrbitMerge/GuideView.cs) 先排入两张同优先级的说明，再排入高优先级的 Live Ops。Got it 走 HandleBackPressed，Skip tour 关闭指定窗口并令后续条件失效。这里的内容是本地说明，无需网络或隐私授权。

### Low Mem 跨模块内存回收

在 Live Ops 的 Sound Lab 或加载完成的 Trail 中点 **Low Mem**，通过 [OrbitMergeUseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 调用 `IMemoryPressureService.TrimMemoryAsync(1)`。按钮模拟告警来源，执行当前容器里的实际清理逻辑。无需把设备内存耗尽。首次从空闲状态开始，先结束其他音效，避免播放中的租约影响计数。

| 操作 | 预期 |
| --- | --- |
| Sound Lab → Drop → Warm → Hold → Low Mem | 手动租约保留，Cache 1、Refs 1。Free 后再次 Low Mem，两项为 0 |
| Sound Lab → Loop → Pop，待音效结束后 Low Mem | 音乐租约保留，闲置音效和缓存一次清掉。Cache 1、Refs 1。Drop 停止音乐并释放 |
| Trail → Load → 从 0 走到 1 → Low Mem | Pool 1/3 变为 1/0，Refs 1。标记仍在。再走到 2，变为 2/0。Unload 后 Pool 0/0、Refs 0 |

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 在容器建立时解析内存服务，确保首个告警前已订阅。Trail 的 Trim Pool 只裁剪本关空闲标记，Sound Lab 的 Trim 只调用资源卸载。Low Mem 还会通知音频和场景对象池。上述数值描述托管缓存、实例和租约数量，无法据此推算进程内存峰值。

#### 从宿主触发内存告警

抖音开发者工具中，打开模拟器上方的四格菜单 → Memory Warning。保持游戏在前台，分别点击 LOW 和 CRITICAL。此处不要同时按样本内的 Low Mem，以便判断平台回调是否到达。

1. Samples → Systems → Audio，点 Drop、Warm、Hold，再发 LOW。关闭菜单，按 Status 刷新，预期 Cache 1、Refs 1。再 Warm，发 CRITICAL，检查持有的 Pop 仍保留。Free 后再次发 CRITICAL，按 Status 应为 0/0。
2. 点 Loop、Pop，等短音结束后发 CRITICAL。按 Status 应为 1/1，循环音仍在播放。Drop 后应为 0/0。
3. Samples → Systems → Trail，Load 后走到格 1，发 CRITICAL。告警本身可能不刷新 HUD，继续走到格 2 应显示 Pool 2/0、Refs 1。按[验收记录](Validation.md#抖音宿主内存告警)走完整局并检查卸载。

[抖音桥](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) 将两档通知都交给 [MemoryPressureService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/MemoryPressureService.cs) 按级别 1 处理，当前没有分档裁剪策略。工具派发验证的是回调链路，真机系统压力与内存峰值另测。

### Sound Lab 资源租约与音频

从 **Samples → Systems → Audio** 进入，或选择 Live Ops，点击原 Cloud Sync CAS 位置的 Sound Lab。首次测试前按 Drop 清空音频，使用较低的设备音量。只有点 Loop 或 Pop 才请求播放。Back to Merge 保留音乐，可回到面板按 Stop 或 Drop 停止。

| 操作 | 观察内容 |
| --- | --- |
| Warm → Hold → Trim | 预热两段素材，Cache 2、Refs 0。Hold 手动持有 Pop，Trim 只移除未使用的 Loop，剩 1 个缓存和 1 个引用 |
| Pop → Free → Trim → Drop | Pop 先预加载音效再播放，两个持有者共享同一素材。Free 释放手动租约，音效缓存仍持有一个。Drop 停止循环、释放音效和手动租约、清除闲置资源 |
| Fail → Retry → Cancel | Fail 对独立探针注入一次同步加载异常，Retry 再次请求同一地址，应显示 Probe ready。Cancel 传入已取消的令牌，不应新增租约 |
| Loop → Pop → Stop | 播放 8 秒循环与半秒音效。Stop 仅停止循环，音效租约仍在。先 Drop 后再试可检查重新加载 |
| M Vol、S Vol、Music、SFX | 两路音量分别在 100%、50%、25% 之间循环，两路静音独立。重启后检查开关，再打开检查音量。音量偏好保存在 Prefs，重启不自动播放 |

[SoundBindings](Assets/Game/Bootstrap/SoundBindings.cs) 给框架的 LocalAssetService 注册两段短素材和探针。[SoundPanel](Assets/Game/Features/OrbitMerge/SoundPanel.cs) 通过 IAssetService 和 IAudioService 操作。Cache 和 Refs 分别为本地服务全局缓存条目数、活跃租约总数，均不代表物理内存。两段素材由 Sound 原创生成，转换为 24 kHz 单声道 WAV，位于 [Resources](Assets/Game/Resources/)。

排查首次播放漏音时，先 Drop → Hold。这里会加载 Pop，但不会播放。Free → Trim 后单点 Loop，监听至少 10 秒，检查 8 秒后是否重新开始。再 Drop → Cancel → Pop → Status → Pop，分别核对缓存为空和命中缓存时的两次输出。抖音开发工具可能在第一次读取 Pop 长度时打印未加载提示。请同时检查实际声音和引用计数，保留原始提示。参见[调用顺序与两端复验](Validation.md#音频首次加载与循环播放)。

### Trail 一笔走遍附加场景

进入 Live Ops，点顶栏 Trail（合成页同一位置为 Flush）。先点 Abort，等待 Cancelled，附加场景计数应回到 0。点 Load，主界面保持运行，棋盘显示 Tiles 1/14。YOU 为当前位置，# 是墙，青绿色菱形标出已走过的格子。每次沿上下左右走一格，不能重复，最后一步才可到 EXIT。

按行从左到右编号 0 到 15，起点为 0。先点 2 验证不能跳格，再点 1、2、3、7、11，过早进入出口应被拒绝。点 Restart 后按以下顺序走完。

```text
1 → 2 → 3 → 7 → 6 → 10 → 9 → 8 → 12 → 13 → 14 → 15 → 11
```

终局显示 Tiles 14/14，活动开放时增加一次任务进度、50 XP 和 1 活动分。点 Unload 回到场景计数 0，再点 Load 应重新从 1/14 开始。对局中点 Live Ops 也会卸载关卡。

[OrbitTrail.unity](Assets/Game/Scenes/OrbitTrail.unity) 中的 [TrailMap](Assets/Game/Bootstrap/TrailMap.cs) 保存起点、出口和墙。[TrailStage](Assets/Game/Bootstrap/TrailStage.cs) 通过 ISceneService 按完整路径附加加载和卸载，取出地图后交给 [TrailRound](Assets/Game/Core/TrailRound.cs) 判定。用 [OrbitMergeUseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 的 TrailAsync 查看如何在界面退出后忽略旧请求。导出时在 Build Settings 保留主场景第一、OrbitTrail 第二。

#### Slide 数字滑块与单场景替换

**Live Ops → Trail → Slide**。在尚未点 Load 时点第三格。Slide 会卸载主场景，临时对局和未保存的 UI 状态会结束。点空位上下左右的数字，将 1 至 8 排成从左到右、从上到下的顺序，空位留在右下角。绿色表示位置正确。Undo 撤销一步，Retry 重开本关。失败仍可撤销，获胜后可进入下一关，第三关结束后 Replay 回第一关。Merge 随时返回合成主场景。

按九宫格的**位置**点击，左上角为 1，右下角为 9。下表给出各关的一种解法。

| 关卡 | 步数上限 | 点击位置 |
| --- | --- | --- |
| 1 | 4 | 4 → 5 → 8 → 9 |
| 2 | 8 | 6 → 3 → 2 → 1 → 4 → 5 → 8 → 9 |
| 3 | 11 | 7 → 8 → 9 → 6 → 3 → 2 → 1 → 4 → 5 → 8 → 9 |

- [SlideRound](Assets/Game/Core/SlideRound.cs) 由目标盘面逆向移动生成关卡，记录每步空位以供撤销。[SlideView](Assets/Game/Features/OrbitMerge/SlideView.cs) 只接受相邻滑块的点击。
- [TrailStage.SlideAsync](Assets/Game/Bootstrap/TrailStage.cs) 先准备资源，再用 ISceneService 的 Single 模式加载 OrbitTrail。原 HUD 销毁会取消请求令牌，已经派发的替换仍会完成。[TrailMap](Assets/Game/Bootstrap/TrailMap.cs) 仅在单场景入口创建独立界面。返回时使用本地场景服务重新装配 Merge。
- [PlayMode 回归](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs) 检查旧场景令牌取消、步数用尽、撤销、三关通关、重玩、单一输入系统和返回后再次加载附加场景。入口随 Trail 切换 Editor 的 YooAsset 提供者，小游戏默认使用本地场景。

#### Trail 路径标记与预制体池

界面上的 Pool 两个数字依次表示正在使用和空闲的实例数。Refs 表示本关持有的预制体租约数。先按以下步骤验证资源，再按上方路线通关。

| 操作 | 预期 |
| --- | --- |
| 点 Load | 框架按逻辑地址 trail/marker 异步加载预制体，预热 4 个，Pool 0/4，Refs 1 |
| 从 0 走到 1 | 0 出现菱形，Pool 1/3。点错或提前进入出口不会多租实例 |
| 点 Trim Pool | 只清理空闲实例。菱形仍在，Pool 1/0 |
| 点 Restart 再走到 1 | 重开时 0/1，走一步变为 1/0，复用标记 |
| 走完 14 格，点 Restart | 终点用 YOU 表示，所以通关时为 13/0。重开后空闲上限 6，显示 0/6 |
| 走一步后点 Unload | 清理活动和空闲对象，释放租约，Scenes 0、Pool 0/0、Refs 0。再次 Load 重新预热 |

[TrailMarkers](Assets/Game/Bootstrap/TrailMarkers.cs) 负责地址注册、持有 AssetLease、预热、按格子租用和回收。[TrailStage](Assets/Game/Bootstrap/TrailStage.cs) 在附加场景打开后初始化失败和正常退出时共用 ReleaseStageAsync。先归还标记、销毁池并释放租约，再等待 UnloadSceneAsync 完成，最后调用 UnloadUnusedAsync。提前清理时场景仍在使用资源包。退出后应等 Busy 归零，再核对场景、池、租约及内存中的两个包。磁盘缓存保留供下次加载。[OrbitTrailMarker.prefab](Assets/Game/Resources/OrbitTrailMarker.prefab) 由 Unity Editor 生成，两个 Image 均关闭射线命中。并发请求与取消示例见 [Assets_ConcurrentPrefabLoad_CancelFirst_KeepSecond_AndEvict](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs)。

### Vault 双账本与离线恢复

点击 **Samples → Store → Economy**，或进入 Live Ops，点顶栏 Vault。顶栏 User A、User B 切换本地演示账号。Reset AB 清空两个演示账号并从 A 重新开始，显示模拟时间 300 秒、免费燃料 3、付费燃料 2。上限 5，每 60 秒恢复 1 点免费燃料。时间按钮只改变演示时间，Sync 计算恢复，Reload 从内存档读取余额与恢复起点，Audit 查看最后一笔流水。返回合成盘后再次进入保留状态，重启样本后清空。

**交错切号复验**。A、B 共用演示时钟。表中余额顺序为免费、模拟付费。切换时先调用 PlayerSessionService.SignIn，再调用 ShardedSaveService.LoadForCurrentSession。两名玩家复用一个存储和同一个库存模型，按 PlatformScope 隔离 HotProgress。切换时不自动结算离线恢复。

| 操作 | 预期 |
| --- | --- |
| Reset AB → Free only → Key → +30s | A 在 330 秒为 1/2，持有一把钥匙，Seq 3 |
| User B → Paid only → +30s → Sync → Audit | B 初始 3/2、无钥匙、Seq 1。到 360 秒只过了 30 秒，恢复 0，流水仅扣模拟付费 2 |
| User A → Reload → Sync → Prune | A 已过 60 秒，恢复 1 至 2/2，清掉到期钥匙 |
| User B → +30s → Sync → User B | B 在 390 秒恢复 1 至 4/0。重复登录不增加余额或 Seq |
| User A → Reset AB → User B | A 仍为 2/2。重置后 A、B 都从 300 秒、3/2、Seq 1 开始 |

只在可丢弃的内存演示档中按序列号 0 发放初始燃料。真实账号须区分新档、损坏和服务不可用，不能据此补发付费资产。此处不执行平台登录、远端账本迁移或真实交易。

**单账号操作**

| 操作顺序 | 应看到的结果 |
| --- | --- |
| Reset AB → −90s → Free only → Reload → +60s → +30s → Sync | 时间回到 300 秒，免费 1、付费 2，恢复 0 |
| 接上行 → +60s → Sync → Reload → Audit | 360 秒，免费 2、付费 2，流水 offline_regen 增加 1 免费燃料 |
| Reset AB → Free only → +300s → Recall → Reload → Sync | 600 秒，免费 3、付费 0，恢复 0。扣回前已补满 2 点。重做时在 Recall 前先点 Sync，最终余额应相同 |
| Reset AB → +300s → Recall → Reload → Sync | 模拟扣回 2 付费燃料，免费 3，恢复 0。满额期间不积攒恢复次数 |
| 接上行 → +30s → Sync → +30s → Sync → Gift 4 | 两次分别恢复 0 和 1，礼物只入账 1，溢出 3 |
| Reset AB → Free 1st → Free only → Free 1st | 每次消耗 2。第二次免费余额不足，拒绝且 Seq 不变。第三次可混用本地两类燃料，剩免费 0、付费 1 |
| Reset AB → Paid 1st → Audit，另试 Reset AB → Paid only | 两种方式均先消耗模拟付费燃料 2，剩免费 3 |
| Reset AB → Paid only → Paid only → Paid 1st → Reload → Audit | 第一次耗尽付费燃料。第二次拒绝，仍为 Free 3、Paid 0、Seq 2。改用优先付费后可扣免费燃料，剩 Free 1、Paid 0、Seq 3。流水为 Free −2、Paid 0 |
| Key → Key → +30s → Prune → +30s → Reload → Prune | 同一编号只能添加一次。30 秒保留，60 秒到期移除 |

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 装配隔离存储，[VaultLab](Assets/Game/Bootstrap/VaultLab.cs) 展示 DualLedgerInventoryModel 的批次操作和提交结果，[PlayMode](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs) 通过 UI 射线点击复测。这里的 Paid 和 Recall 都是本地演示。涉及真实付费资产时，按[商业履约说明](../../Docs/modules/monetization-sdk.md) 接入服务端确认与幂等补偿。

### Debug Lab 平台覆盖与输入缓冲

Live Ops → Debug Lab。先点 Buffer 看当前编译目标的输入有效期，再点 Profile 循环预览 Android 基础值 150 ms、微信 240 ms、抖音 300 ms、抖音开发掩码 400 ms 和当前目标 Installed。切换会清空模拟队列，不会切换 SDK、修改真实帧率或发起广告。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)只在开发模式注册这些设置。同优先级下抖音比 MiniGame 掩码更具体，开发覆盖另设较高优先级。Installed 取实际编译掩码，预览只验证规则。

在一个配置下连续点三次 Buffer。第一次按顺序排入 A、B，容量 2。第二次模拟经过 50 ms，B 到期，新输入 C 应占用释放的槽位，A 执行，显示 Pending 1、Last A。第三次再走完整有效期，C 过期，D 执行，显示 Pending 0、Last D。若第二次丢失 A，请检查是否仅清理了队首。[实验代码](Assets/Game/Bootstrap/DebugLab.cs)只推进独立单调时钟，Reset 或重新进入后从当前构建的配置开始。

### Debug Lab 命令与可信时间

在开发包中点击 Live Ops → Debug Lab。组合根在开发环境解析调试注册表，给 [DebugLab](Assets/Game/Bootstrap/DebugLab.cs) 单独注入 ManualClock、TrustedClockService 和故障源。离开页面释放命令，重新进入或按 Reset 归零。实验积分和领取计数只保存在内存中。

- Bind → Run 得 1 分。Swap 替换同组同名指令后释放旧句柄，再 Run 得到累计 6 分。Drop 后 Run 应显示 Tick not bound。
- +10s 同时推进墙钟和单调时间，再按 -120s 只回拨墙钟。读数保持 10 秒，Clocks 显示两者差异。未校时前 Claim 拒绝。
- Anchor 使用模拟服务器时间校时。Wall+1 将墙钟往前调一天，可信时间不变。连续 Claim 两次只能成功一次。
- +Day 给可信时钟注入一天偏移。Clocks 同时显示偏移，Claim 可再领一次。-Day 和 Clear 后均不能重领。该防重计数用于演示，生产奖励还需服务端校时和持久化幂等账本。

#### 查看模块与广告能力

点击 Modules 查看注册数、禁用数及激励广告的授权状态。继续点击，按生成的装配顺序显示模块 ID 与当前状态，随后显示禁用项。最后一项之后回到总览。Reset 可从头查看。

在主界面同意隐私授权前，商业阶段已完成时，广告能力应为 Ready。同意后回到此页查验 Enabled，撤回后恢复 Ready。这只表示样本允许调用广告能力。实际广告库存和第三方 SDK 初始化仍需单独验证。查看此页不会请求广告。接入见[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)和[只读查询](Assets/Game/Bootstrap/DebugLab.cs)。

#### 复验停用调试模块

在独立的仓库副本根目录执行，避免改变日常开发用的装配。先跑 `./Tools/Scripts/verify_all.sh` 生成分析器。以下三次预览均不会写入项目。

```sh
orbit_modules() {
  dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- modules deactivate "$1" --project Samples/OrbitMergeFlagship "${@:2}"
}
orbit_modules hcgf.runtime.core
orbit_modules hcgf.monetization.core
orbit_modules hcgf.debug
```

前两次应被阻止。运行核心不可停用，商业履约是广告模块的独占依赖。第三次应只列出 `DEACT=hcgf.debug`。核对后将第三次预览的令牌赋给 `preview_token`，执行 `orbit_modules hcgf.debug --apply-token "$preview_token"`，再跑 `./Tools/Scripts/run_unity_tests.sh sample`。不要编辑生成文件。完成后回原仓库使用默认装配。

在开发版进入 Live Ops → Debug Lab。Modules 应从 13 个注册、0 个停用变为 12 个注册、1 个停用。继续翻到末页可见 `hcgf.debug   Deactivated`。Boot 可查看提供者，Reset 重置翻页。Bind、Run 和 BFF 均应提示 Debug off，校时不会发出请求。这里显示的是[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)提供的只读信息，停用模块后不会另建命令服务。非开发模式不注入这些只读信息，操作返回 Development only。

#### Boot 启动时间与提供者

进入 **Live Ops → Debug Lab**，点底部 **Boot**。第一屏的 Platform、Config、HUD、Commercial 是自 BootAsync 开始的累计毫秒数。相邻时间相减可以估算阶段耗时。0 表示小于计时分辨率或发生在同一毫秒，-1 表示尚未到达。点实验时钟 +Day 后重看，启动时间应保持不变。

继续点 Boot，逐页查看上方契约名、下方提供者 ID 和类型。Sim 表示开发模拟，Prod 表示提供者声明为 Production。核对 ISaveBucketStore 在 Editor 使用 hcgf.save.file，在微信和抖音开发包使用各自的平台存储。遇到广告模拟项时，无需授权即可查看，不应拉起广告。翻完回到摘要，Reset 后从头查看。

[生成器](../../Tools/DotNet/HCGF.Codegen/HcgfBootstrapGenerator.cs) 唯一决定此处的编译选择。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 记录里程碑，[DebugLab](Assets/Game/Bootstrap/DebugLab.cs) 首次查看时读取 GetSelectedProviders()。实验页手动注入的本地 Go 客户端不改变全局选择。需要确认运行状态时再点 Modules，设备支持情况到 Device 检查。

#### Events 埋点与撤权

Events 使用独立的 RAM 与 Host 模拟授权服务。Inspect 检查授权期编号和脱敏后的事件行。实验授权仅存于内存，下方跨启动步骤使用每次启动后第一次 Host 授权产生的合成数据。实际游戏应先加载设备偏好并使用持久的 GrantEpoch，参见[授权和离线队列](../../Docs/modules/economy-and-analytics.md#首次解析前撤权与恢复期间的回调)。

**跨启动存储实验**。从 Live Ops → Debug Lab → Events 进入，默认使用内存。开发包点 Host / RAM 切到组合根注入的 `ISaveBucketStore`。切换会重建管线、重置观察器计数和实验授权，Host 队列独占 `sample.events.host.v1` 的 ColdArchive 槽 0。Inspect 仅核对本实验的合成字节格式与长度，不打印内容。FailIO 只作用于内存。

1. 确认统计行有 Host。点 Deny 清除上次实验，再点 Allow → Queue → Pause。应出现 Masked、Errors 0。
2. 重新启动样本，保留应用数据。回到 Events，点 Host / RAM → Track → Inspect。预期拒绝新事件，原队列仍已脱敏。Allow → Send 应只发送 1 条，Check 验证两处脱敏，Inspect 显示 0 B。
3. 点 Burst → Quit 后重新启动。再次选择 Host，先 Deny 再 Allow → Send，预期发送 0 条。最后在 Host 下 Reset 清空实验。仅切回 RAM 不会清除 Host 数据。

**内存实验**

从 **Live Ops → Debug Lab → Events** 进入。上方显示实验授权、排队条数、A 调用次数和 B 成功接收条数。A 按条处理，B 支持批量。两个接收方都仅在本地计数，使用合成事件，不连接外部 SDK。实验授权与主游戏分离。

| 操作（各行从 Reset 开始） | 预期 |
| --- | --- |
| Trace | 用同一 OperationId 写入两段模拟记录。只显示脱敏检查结果，两段关联且保留普通字段 |
| Revenue → Allow → Revenue | 归因接收方 B 首次显示 Ads 0、IAP 0，授权后分别为 1。每次点击只显示本次结果 |
| Allow → Fault → Revenue → Allow → Fault → Revenue | 第一次在广告归因期间撤权，B 收到 0/0。第二次在购买归因期间撤权，B 收到 1/0。实验授权变为 Off |
| Track → Allow → Bad → Filter → Track → Check | 首次拒绝。非法名称与过滤各计 1。授权后 A、B 各收到 1 条，敏感键和邮箱格式的值已遮蔽，普通玩法名保留 |
| Allow → Queue → FailIO → Quit → Reload → Send | 暂停写入失败计 1，退出时重试后存储字节数大于 0。重建管线后首次发送恢复 1 条 |
| Allow → Burst → Pause → Reload → Send | 10 条进入容量 8 的环形队列，丢弃最旧 2 条。恢复后发送 8 条，B 收到 1 批 |
| Allow → Fault → Track → Fault → Track → Fault → Send | 先仅 A 失败，B 仍收到。再模拟全部失败，队列保留 1 条。第三次切换恢复健康，重发后队列清零 |
| Allow → Queue → Pause → Deny → Allow → Reload → Send | 撤权后储存 0 字节，重授权也不补发旧事件 |
| Allow → Queue → Queue → Revoke | A 收到第一条时撤权。后续逐条投递停止，B 收到 0 条，队列清空 |

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注入 [EventLab](Assets/Game/Bootstrap/EventLab.cs) 的私有授权、可切换的存储、事件总线和接收方。Fault 同时切换归因撤权时机。广告与购买收入数据为本地合成，不调用真实渠道。Pause 和 Quit 发送模拟生命周期事件，Reload 仅在同一进程内重建管线。实际业务通过 [IAnalyticsService](../../Packages/com.hcgf.framework/Contracts/AnalyticsContracts.cs) 接入，见 [OrbitMergeUseCase.ChangePreference](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs)。

#### Summit 登山与机会选择

**Live Ops → Debug Lab → Summit**。从左向右完成四段攀登，累计高度达到 15 即可登顶。只在青色列选一条路线，黄色表示预选，Climb 确认后该路线变绿，同列其他路线锁定。Rules 查看图例，Hint 预选余下路程可达到最高点的选项，Retry 重开。使用独立内存账户，返回 Merge 不改变主游戏经济。

| 路线 | 消耗 | 四段高度增量 | 框架策略 |
| --- | --- | --- | --- |
| Walk | 无 | 1、1、1、1 | FreeOptionStrategy |
| R | 画面标出的 1 或 2 根绳索，初始 3 | 2、4、3、5 | SoftCurrency，FreeOnly |
| F1 | 1 枚信号弹，初始 1 | 5、3、6、7 | HardCurrency，PaidOnly，首段有雾禁用 |

绳索和信号弹分别模拟同一物品 gear 的免费、付费余额，不涉及实际支付。试着先用信号弹，会发现后段无法再用。登顶路线是首段步行，第二段用两根绳索，第三段用一根，最后使用信号弹。

开发模拟模式下，每局还能选择一次补给。第一次点选只预览，再点同一项才提交。换选、点路线或切换 Sim Mode 会取消预览。Retry 会清空本局的模拟账户。

| Sim Mode | Sim Ad +2 | Sim Shop +3 |
| --- | --- | --- |
| 初始 | 未同意广告，不能展示 | 商店不可用 |
| 点一次 | 模拟取消观看 | 模拟验单拒绝 |
| 点两次 | 完成观看后加两根绳索 | 验单入账 500 付费宝石，再兑换三根绳索 |

第三次切换回初始状态。Free +1 在三种状态都可领。任何一项成功都会锁定其他补给。试试领商店补给后依次选 R、R、F1、R，每段点 Climb，最终高度应为 17。样本仅在内存中模拟订单，持久化订单恢复见下方 Order Lab。

- [CreateExpedition](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 组装策略、资格规则、双账本、存档和领取记录。
- [SummitPanel](Assets/Game/Features/OrbitMerge/SummitPanel.cs) 通过契约一次评估三项，提交前重新检查。每段的三个选项共用一个领取键，换选不扣费。
- [SummitRoutes](Assets/Game/Core/PuzzleRounds.cs) 计算各候选项的后续最大高度。排序属于本玩法，框架负责返回每个候选项的资格和拒绝原因。
- [Summit_Routes_Exclusion_Fog_Budget_AndRetry](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs) 从真实场景逐格点击，覆盖失败、重开、提示、通关和退出后的诊断回调。

#### Order Lab 验单与补单

[Order Lab](Assets/Game/Bootstrap/OrderLab.cs) 在 Reserve Pack、WX 和 TT 成功时一起保留服务端订单号、商品和渠道。RememberPush 在独立实验账本登记 StorePending。Poll 调用 [RecoverPendingAsync](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs) 恢复当前账号的所有待处理订单，再显示最近登记订单的状态。每笔推送订单由 [PurchaseOrderProcessor](../../Packages/com.hcgf.monetization/Runtime/Purchases/Pipeline/PurchaseOrderProcessor.cs) 将三者与当前账号传给 HTTP 网关。错商品或错渠道时必须保留待恢复状态，不能发奖或把当前订单标记为已退款。对应的 [PlayMode 测试](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs) 在本机 Go BFF 创建订单后先用错误商品和渠道查同一订单，再按正确绑定查单。接入小游戏直付前请按[商品配方](../../Docs/recipes/add-iap-product.md)显式配置数量映射。

从 **Live Ops → Debug Lab → Order Lab** 进入。按上文启动开发用 Go BFF，使用默认商品表。启动 Unity Editor 前在同一终端设置 `HCGF_TEST_BFF_PORT=18766`，小游戏导出使用 `ORBIT_BFF_PORT=18766`。也可从仓库根目录运行 `./Tools/Scripts/run_unity_tests.sh sample`，脚本分配临时端口并运行场景点击用例。未设端口时入口显示 Local BFF required。

[CreateOrderRun](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 创建私有账户、内存分桶和双账本。[OrderLab.Run](Assets/Game/Bootstrap/OrderLab.cs) 使用 HTTP 拉取目录并鉴权验单。TestStore 模拟 Apple 收据和商店确认，开发服务接受合成收据。WX 和 TT 使用固定请求键演示预订单、轮询与履约。只有隔离测试运行器会模拟渠道推送。整个实验不发起平台支付，不能用作生产验签实现。

| 操作顺序 | 代码路径 | 预期观察 |
| --- | --- | --- |
| Catalog → Bundle → Reload | BffProductCatalogSource → PurchaseService → PurchaseOrderProcessor | 显示 iOS SKU，付费金币 2000、钻石 50、Bundle True，确认一次 |
| Replay → Alias | HttpPurchaseVerificationGateway → Go VerifyReceipt | 同单重试成功。换本地单号重提旧收据被拒。余额和确认次数不变 |
| Other → SwapSKU → Empty → Cancel | Run.ExecuteAsync、TestStore.ExecuteStoreCheckoutAsync | 依次拒绝异账号、错误商品和空收据，模拟商店取消后无待处理订单 |
| DropAck → Reload → Recover → Recover | TestStore.AcknowledgeOrConsumeAsync、ShardedSaveService、PurchaseService.RecoverPendingAsync | 先到账 500 钻石，重读内存桶后状态为 Fulfilled。补确认后 Pending 从 1 降至 0，Ack 从 2 到 3。再次恢复仍为 550 钻石 |
| Reserve Pack 连点两次 → Poll → Check Wallet | [OrderLab.Run](Assets/Game/Bootstrap/OrderLab.cs) → [HTTP 网关](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/HttpPurchaseVerificationGateway.cs) → [预下单](../../Server/hcgf-bff/internal/store/sqlite_store.go) | 每次显示 WX retry same. TT blocked: order_pending。轮询等待推送，余额不变。用一个测试账户模拟两个渠道的独立请求，不唤起支付。Reset 换新测试账户，原预订单仍在本地测试库中 |
| Catalog → Full on ACK → Reload → Recover → Recover → Check Wallet | [TestStore](Assets/Game/Bootstrap/OrderLab.cs) → [订单处理器](../../Packages/com.hcgf.monetization/Runtime/Purchases/Pipeline/PurchaseOrderProcessor.cs) | 新测试账号购买 500 钻石，商店确认后模拟账本容量不足。应提示 PendingRecovery storage_capacity_exceeded，Reload 仍为 Fulfilled。恢复只补一次确认，Pending 0，Ack 2，钱包 0/500 Match |
| WX 连点两次 → Poll，TT 重复此流程 | PrecreateOrderAsync、PollOrderStatusAsync | 每个渠道第二次显示 same order，等待推送期间无奖励 |
| Catalog → Bundle → Sync Refunds → Reload | [BffRevocationSyncService](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs) → PurchaseService.ProcessRefundAsync → OrderLab.RefundObserver | 新账户未退款时显示 Rows 0、Handled 0、Bundle True。发出测试退款后同步显示 1、1、False，Reload 查看 Refunded。再同步回调数仍为 1 |
| TT → Sync Refunds → Reload → Poll | [撤销同步](../../Packages/com.hcgf.monetization/Runtime/Purchases/Gateways/BffMonetizationClients.cs) → [订单账本](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs) | 测试后端取消未付款订单后应显示 Cancelled，Pending 归零。重复同步不增加 Handled，不扣回其他订单的商品 |
| Check Wallet → Sync Refunds → Reload → Check Wallet | [OrderLab.ReadWalletAsync](Assets/Game/Bootstrap/OrderLab.cs) → GET /v1/wallet/{itemId} | 新账户购买一个 Bundle 显示 Server 2000/50 Match。服务端退款后同步前为 Server 0/0 Mismatch，同步并重载后为 Server 0/0 Match。重新购买后再同步为 Server 2000/50 Match |
| Resume Grant → 重启游戏 → 查看 Order Lab → 再次重启查看 | [GrantIntent 和 ResumeAsync](Assets/Game/Bootstrap/OrderLab.cs) → [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) → 宿主存储与本机 Go | 首次 Restart now Remote 7 Stars 0，重启后 Auto: Recovered Remote 7 Stars 4，再次重启 Auto: Already applied Stars 4 |
| Mixed → Reload → Mixed → Mixed | [OrderLab.Run.MixedAsync](Assets/Game/Bootstrap/OrderLab.cs) → [履约服务](../../Packages/com.hcgf.monetization/Runtime/Core/Fulfillment/MonetizationFulfillmentService.cs) → 本机 Go 钱包 | 每次读服务端余额与重新加载后的本地余额。依次应见 Interrupted Remote 7 Stars 0、订单状态、Applied Remote 7 Stars 4、再次 7/4 |
| Reset → Merge | OrderLab.Open、Dispose | 换新实验账户，主游戏钱包不变。重置不删除服务端记录 |

**验证推送发奖**　运行 `./Tools/Scripts/run_unity_tests.sh sample`。场景测试先完成礼包和丢确认补单，余额为 2000 金币、550 钻石。WX、TT 各重复申请一笔 500 钻石订单，再重复点 Reserve Pack，待处理订单应为 3。脚本将其中一笔 TT 测试单暂时置为异常状态。此时 Poll 应显示 PendingRecovery network_unavailable，Reload 后仍有三笔待处理，余额不变。正常等待推送时才显示 Waiting for push。脚本恢复原状态后，只向自己的临时 Go 服务给每笔订单发送两次测试通知。Reload → Poll 后两笔钻石订单和免广告礼包的 100 钻石各发一次，共 1650 钻石，Pending 回到 0。再 Reload → Poll → Recover → Check Wallet，仍为 Server 2000/1650 Match。手动运行时没有推送就会继续等待。Ack 只统计模拟收据渠道的商店确认，推送订单没有收据令牌。

本页为了测试幂等键与跨渠道冲突，显式预下单后登记订单。账本仅支持本次实验内 Reload，Reset 或离开页面会结束该账号的实验。正式接入请通过组合根绑定持久化商业账本与实际渠道，使用 [PurchaseAsync](../../Packages/com.hcgf.monetization/Runtime/Purchases/Services/PurchaseService.cs) 购买并在恢复时调用 RecoverPendingAsync。禁止把测试推送密钥或服务端确认逻辑放进客户端。

**确认成功后写入失败**　从 Samples → Store → IAP 进入 Order Lab。Full on ACK 只在实验内存存档中模拟一次容量不足，不填充磁盘，不修改宿主存档。看到 PendingRecovery 后先点 Reload 确认已发货，再点 Recover。重复点 Full on ACK 会购买新测试商品。已买礼包的账号应在原有余额上增加 500 钻石，恢复不再加钻。真实渠道须另验已消耗凭证的重试应答。

**取消未付款订单**　运行 `./Tools/Scripts/run_unity_tests.sh sample`。隔离测试先买礼包、退款、再买礼包，然后用 TT 新建一笔未付款钻石订单。运行器通过本地 Go 回调取消这一单并核对数据库为 CANCELLED。游戏先点 Sync Refunds 再 Reload、Poll、Check Wallet，重复两轮。两次都应显示 Rows 2、Handled 1、Bundle True，最后一单 Cancelled，钱包 2000/50 Match。两条事件中只有第一笔已付款礼包的退款触发回调。手动复验请使用独立测试账号和已升级的 Go，旧版接口缺少 orderStatus，无法区分两种终态。

**如何复现存储中断**　运行下方隔离脚本。测试运行器在临时库中模拟钱包和退款表不可读，依次点击 Check Wallet、Sync Refunds、Reload。应显示 Wallet unavailable、Refunds Unavailable network_unavailable 和 Last Completed Bundle True，余额仍为 2000/50。表恢复后再同步，才能应用服务器已登记的退款。请勿在真实业务库上执行故障注入。

**礼包清单缺项**　运行 `./Tools/Scripts/run_unity_tests.sh sample`。隔离脚本先用测试账号购买 Bundle 并模拟退款，再在独立测试库中移除成交清单的第二项。此时 Check Wallet 已显示 Server 0/0 Mismatch，Sync Refunds 应显示 Unavailable，Reload 后本地仍为 2000 金币、50 宝石和 Bundle True。脚本恢复原清单后会暂时断开撤销记录与原单的关联。Sync Refunds 应继续提示 Unavailable，Reload 后两项余额和权益均保留。脚本重新关联原单后再暂时移走该单的所有撤销记录。此时同步仍应失败，不能把没有撤销记录当作成功。恢复原始事件后再次同步，两项都扣回，Bundle False。重复同步不再扣款。参见[服务端升级与修复边界](../../Docs/modules/monetization-sdk.md#礼包清单与旧订单升级)。该过程仅使用开发回执，不能替代渠道验签。

**退款编号边界**　[隔离脚本](../../Tools/Scripts/run_unity_tests.sh)先对当前模拟礼包发送带斜杠和 161 位的撤销编号，检查两次 HTTP 400 后订单仍为 PAID。再发 160 位合法编号，重放同号和异号通知。Order Lab 同步只收到一行，重复同步后 Handled 仍为 1，重新购买后 Bundle 保持 True。旧库可按[编号兼容性说明](../../Docs/modules/monetization-sdk.md#订单与撤销编号兼容性)检查。此实验只使用临时回环服务和模拟回执。

**如何复现退款**　从仓库根目录运行 `./Tools/Scripts/run_unity_tests.sh sample`。脚本只对自己创建的回环服务、临时数据库和模拟收据发出退款，另发一次同号和一次异号重复通知。客户端没有发起退款的权限。手动联调时，在测试 BFF 管理端对当前账户的模拟订单发出退款后再点 Sync Refunds。Rows 是本次收到并处理成功的记录数，包含重放。Handled 是打开此页面以来实际收到的撤销回调次数。重新购买后再同步旧事件，应保留 Bundle True。Reload 查看最后一笔订单，Reset 会切换实验账户。

Check Wallet 顺序读取金币和钻石，验证返回的账户、物品和整数余额，只比较本地付费余额。两次读取之间如果发生交易，请在交易结束后重新检查。读失败显示 Wallet unavailable，不能将失败当作余额为零。此按钮不修改本地存档。

Sync Refunds 使用成交订单的 localPaid 明细。整份礼包用同一订单号去重，扣回本地付费余额，免费余额不变。若原奖励仍在待发队列，跳过扣款并阻止迟到发放。余额不足时最低扣至零，示例不记负债。生产接入还需要决定已花费资产如何追偿、跨设备如何归属，以及如何验证平台退款通知。

**跨启动补发**　保持本机 Go 服务、数据库、端口和游戏平台不变。进入 Order Lab 点 Resume Grant，看到 Restart now 后退出并重新启动游戏。重启后进入订单页查看自动补发结果，无需再点 Resume Grant。再次重启应只读本地完成状态。主动点 Resume Grant 可手动重放同一操作，余额仍为 7/4。断网时显示 Saved. Retry，恢复网络后重启或手动重试。若提示 Recovery in progress，请稍后重新进入订单页。这个实验单独使用一个合成账户，顶部 Coins、Gems、Ack 对应原测试商店，不随此实验变化。

每个平台和端口固定一个实验账户及一份 v1 奖励。Reset 只重建测试商店，保留补发记录。要从零重做，用新端口和独立库重新运行或导出。实际游戏必须采用经过认证的玩家身份及每笔业务各自唯一的操作号。实验中的固定键不适用于真实玩家。自动化脚本用隔离工程 Library 下的 FileBucketStore，常规入口用框架注册的宿主存储。

**同一资格换操作号**　Resume Grant 展示客户端如何保存操作号。活动服务还要把一次领取资格绑定到一个稳定、全局唯一的操作号。平台凭据更新时仍取回原编号。服务端核实玩家、资格、来源和完整奖励清单，不能按客户端新传的编号重新生成资格。已入账的同一玩家、操作号、来源和奖励组合会直接读回旧记录，不再次调用验证器。新操作号必须重新验证资格。

从仓库根运行[服务端配套示例](../../Server/hcgf-bff/internal/httpapi/reward_eligibility_test.go)。

```bash
(cd Server/hcgf-bff && go test -race -count=1 -v ./internal/httpapi -run '^(TestRewardEligibilityOverTLS|TestRouterModeIsolation)$')
```

示例在临时 HTTPS 端口和独立 SQLite 库运行。缺凭据、换账号、改来源或追加奖励应返回 403。首次领取 200，换操作号 403，重启换凭据再换号仍为 403。原操作号重放返回 200 且 newlyGranted 为 false。已入账后改来源返回 409，两个钱包分别为 7 和 0。资格记录和会话由测试提供，开发模式默认不检查真实资格。正式接入须用可信平台回执和服务端资格记录实现 SetRewardVerifier，并用平台沙箱复验。

[GrantIntent](Assets/Game/Bootstrap/OrderLab.cs) 在第一次请求前将操作号和两种奖励数额提交至 ColdArchive。v1 固定来源、币种和权威归属。先调用 FulfillAuthoritativeIfNeededAsync，故意停在本地暂存之前。重启后用原记录调用 FulfillRewardAsync，Go 按操作号重放，CommercialLedger 记录待发奖，本地领取凭证与星星同批提交到 HotProgress。[启动入口](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 在商业阶段就绪后执行一次恢复检查，首屏不等待网络。没有记录时不新建奖励。操作已完成、本地有对应领取凭证且星星为 4 时不再联网。已完成记录与本地凭证或星星冲突时显示 Ledger mismatch，需排查存档。该固定余额校验只适用于此独立实验，不能用于会消费星星的真实账户。

若 Mixed 显示 PendingRecovery verification_failed，先检查 [Go 回执](../../Server/hcgf-bff/api/openapi.yaml)是否完整、账户和奖励是否匹配。保持页面和账户，修复服务后再点 Mixed，沿用原操作号。即使服务端已入账，未确认前本地星星仍应为 0。[真实回环测试](../../Tools/DotNet/Tests/HCGF.Monetization.Tests/Program.cs)在首笔成功后丢弃响应正文，再向本机 Go 重试两次，核对远端 7、本地 4。

Mixed 使用独立的星星和免费来源的权威钻石。第一次点击在 Go 确认后、本地 HotProgress 提交前主动抛出实验异常，验证本地回滚。Reload 只重读内存桶。后续点击使用同一操作号和同一份奖励重试。退出页面或 Reset 会更换实验账户，不能用来模拟进程重启。开发 BFF 允许无平台证明的请求，生产环境必须配置服务端验奖，禁止将客户端传入的数量当作可信凭据。

复验 [Mixed 停服补发](Validation.md#基线-809a35a5) 时，在 Interrupted Remote 7 Stars 0 停止本地 Go，点 Reload 和 Mixed。网络失败应保留待恢复状态。保持账户和数据库不变，重启 Go 后再点 Mixed 两次，均应显示 Applied Remote 7 Stars 4。最后用 Reset 换实验账户，核对两个账户各自只有一笔奖励。

#### 原生商店确认实验

在独立的干净副本根目录运行下列命令。可选的[接入补丁](../../Tools/Verification/Patches/NativeReceiptLab.patch)只修改 Game.Bootstrap 的引用与 CreateOrderRun，不改变默认小游戏装配。需要从编译开始观察时，在第二步之后打开 Samples 工程，按上节配置本机 BFF 并进入 Order Lab。

```sh
git apply --check Tools/Verification/Patches/NativeReceiptLab.patch
git apply Tools/Verification/Patches/NativeReceiptLab.patch
./Tools/Scripts/run_unity_tests.sh sample
git apply -R Tools/Verification/Patches/NativeReceiptLab.patch
```

实验使用 [NativeReceiptPullPurchaseChannel](../../Packages/com.hcgf.adapter.native/Runtime/NativePlatformAdapters.cs)。购买委托按 Apple SKU 反查实验商品，将订单号转交 TestStore。确认委托接收原交易令牌。TestStore 生成模拟收据，本地 Go 服务通过 HTTP 验单。运行 ReceiptBinding_AndLostAck 用例，或依次点 Catalog、Bundle，再按上表操作 DropAck、Reload 和两次 Recover。第二次恢复不得再次确认或发奖。

负向对照可在副本里去掉 ackBridge 参数，重新进入实验。预期新购被拒、商店调用数为零。恢复委托后再做正常流程。具体断言见 [NativeReceiptConfirmation](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/PaymentBridgeTests.cs)。发布前替换两个模拟委托和开发验单服务，按[商店验收要求](Validation.md#渠道与真机复验)测试真实回执与补单。

#### Ad Lab 广告与奖励

默认模拟开发包中进入 **Samples → Store → Ads** 或 **Live Ops → Debug Lab → Ad Lab**。使用独立内存账户、模拟渠道、私有故障源和框架实际存档、报价、权益与履约服务。这里的 Allow / Deny 仅改变实验授权，主游戏的广告和支付按钮在实验期间禁用。上方的 Events 统计模拟渠道的收入通知次数。Banner On 表示模拟渠道已接收展示请求。页面不展示真实广告素材。

| 点按顺序 | 检查结果 |
| --- | --- |
| Banner → Watch | 初始未授权，横幅被拦截，激励广告返回 consent_required，金币为 0 |
| Allow → Banner → Deny | 横幅状态 On → Off。再次 Allow 不应自行展示 |
| Allow → Banner → Hide | 主动收起横幅 |
| Cancel → Quote | 未看完，冻结 20 金币，状态 Cancelled |
| Failed → NoFill → Quote → Offline | 分别检查渠道错误、无填充、无报价和网络不可用。金币保持 0 |
| Lost → Quote | 模拟渠道报告无法确认，显示 Unconfirmed，金币保持 0 |
| Retry → Quote → Replay | 同一操作重试，将基础奖励从 10 改为 999，仍按第一次冻结的 10 × 2 发放 20。状态 Fulfilled。重放到账增量 0 |
| Dup Rev → Replay | 一次完整播放产生两次模拟收入通知，金币累计到 40，Events 累计到 3。重放两个计数都不变 |
| Banner → NoAds → Banner | 授予实验免广告权益后自动收起横幅，再次请求受阻 |
| Reset → Allow → Lost → 立即 Reset | 在 Waiting 提示消失前重置。等一秒，仍显示 Private wallet，金币、Events 均为 0，Quote 查不到旧报价 |
| Allow → Lost → 立即 Back to Merge | 等一秒，主游戏余额和授权不变，控制台没有存档归属异常。退出时立即解绑界面，等旧请求写完自己的报价状态后再释放其内存账户 |

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 只在开发模拟提供者可用时创建实验服务。[AdLab](Assets/Game/Bootstrap/AdLab.cs) 展示如何读取冻结报价、复用操作 ID、区分收入通知与发奖。可单独执行 Reset → Allow → Banner → Lost，等待 ad_unconfirmed 后点 Deny → Retry。应返回 consent_required，横幅关闭，钱包与 Events 仍为 0。再点 Allow → Retry → Quote，检查 Frozen 20 Fulfilled，Events 为 1。重试前重新检查授权，保留原报价。

Lost 使用和微信、抖音桥接相同的 [AdCallback](../../Packages/com.hcgf.framework/Modules/Platform/AdCallback.cs)，将超时缩至 350 毫秒。每次模拟播放结束或超时后，实验页再注入一次成功回调。Ignored 表示被拒绝的迟到或重复回调数。Dup Rev 与 Replay 分别演示重复收入通知和相同操作重放。实际渠道是否发送多次关闭回调仍需真机验证。

#### 用本机 Go 服务校时

按上文「连接本机 Go BFF」指定开发端口，进入 Live Ops → Debug Lab，先按 +Day 再按 BFF。上方是实验时钟，保持 T 86400s、LocalUnverified。下方显示游戏时钟 Game: ServerAnchored 和接口返回的 UTC 毫秒数。重复点击 BFF 应读到新的时间。关闭服务再点，预期显示 BFF unavailable 和上次的信任状态。重启同一端口后可重试。Reset 只重置实验数据并取消进行中的请求。

未指定端口的开发包按 BFF 会提示未启用。隔离 PlayMode 脚本以 HCGF_TEST_BFF_PORT 注入临时回环服务。小游戏通过组合根中已装配的 IBffHttpClient 访问 /v1/time。该接口无需鉴权，成功不代表云存档鉴权也成功。

### Prism 与 Pulse 的关卡切片

两种玩法共用 16 格和关卡按钮。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 按模式创建 [PrismUseCase](Assets/Game/Features/Stages/PrismUseCase.cs) 或 [PulseUseCase](Assets/Game/Features/Stages/PulseUseCase.cs)，并注入同一个 IHapticsService。每次进入创建新实例，先调用 StartRound 初始化，再接收 Tap。重试和下一关沿用当前实例。切换玩法时释放引用，重新进入从第一关开始。

[关卡契约](Assets/Game/Features/Stages/Contracts/StageContracts.cs) 将操作和展示分开。宿主通过 IStageGame 处理输入，首次胜利时给 Live Ops 记一次进度。界面只读取已发布的状态。[StagePresenter](Assets/Game/Features/Stages/StagePresenter.cs) 根据通关状态决定操作文字、格子和可点击范围，经 IStageView 更新共享视图。复验时先打通 Pulse 第一关，切到 Prism 确认 Fire 和 Retry，再切回 Pulse 检查 16 个引信与两次机会。

### Prism 镜面光路

从 **Live Ops → Save Lab → Prism** 进入。点镜面切换 `/` 和 `\`。左上角 Fire 向右发射光束。光束必须收集所有 `*` 并到达 X，遇墙 `#` 或出界停止。黄色表示上一发经过的格子。旋转不限次数，每关只可发射两次。第三关还要至少反射 8 次，同一面镜子可以从不同方向经过。Retry 重置本关，Next Stage 进入下一关，第三关后回到第一关。点 Live Ops 再点 Merge 可返回。

按从左到右、从上到下的顺序把格子编号为 1 至 16。下表给出每关从初始布局开始的操作，每个列出的镜面只点一次，最后点 Fire。Buzz 开启且此前 50 毫秒没有其他反馈时，预期同一轮仅接受一次短时间内连续发出的触感请求。

| 关卡 | 旋转格号 | 收集 | Hits | Buzz |
| --- | --- | --- | --- | --- |
| 1 | 3、12 | 2/2 | 3 | 1/4 |
| 2 | 2、10、11 | 3/3 | 5 | 1/6 |
| 3 | 4、5、10、12、14 | 4/4 | 8 | 1/9 |

Buzz 分子是服务接受的请求数，不能代表宿主回调或真机振感。按同一解法分别关闭、开启 Buzz，核对首关 0/4 与 1/4。抖音控制台过滤 vibrate，微信需在诊断副本观察接口回调。参见[双端触感记录](Validation.md#双端触感回归)。

第一关不转镜面连点两次 Fire，检查失败后不能继续发射。点 Retry，关闭 Buzz 后通关应为 0/4。第三关先转 4、12、14，虽集齐星星但只有 4 次反射。再转 5、10，第二发会两次经过第 10 格，完成挑战。

[PrismRound](Assets/Game/Core/PrismRound.cs) 以格号和入射方向判断重复路径，按格去重星星。[PrismUseCase.Tap](Assets/Game/Features/Stages/PrismUseCase.cs) 先请求结果触感，再请求每次反射的轻触感。Buzz 分子是本次调用期间 [IHapticsDiagnostics](../../Packages/com.hcgf.framework/Contracts/PlatformContracts.cs) 的 PlayedCount 增量，分母是请求数。无诊断接口时显示 N/A。计数表示服务接受的次数，真机触感需单独确认。

### Pulse 连锁引爆

在 **Live Ops → Save Lab → Pulse** 进入。数字是每个引信剩余的耐久。点一下减一，降到零时向上下左右各传递一点伤害。熄灭的格子显示圆点，不再传导。用有限的 Shots 清空所有引信。Retry 重开当前关，Next Stage 进入下一关，第三关过后回到第一关。切换玩法会丢弃当前棋局。

从左上到右下按 1–16 编号。第一关试点 1、2，步数用完后重试。依次走以下路线，核对最后一步的结果。

| 关卡 | 点击 | Chain | Last 显示的最近引爆顺序 |
| --- | --- | --- | --- |
| 1 | 3 → 8 | 15 | 9、16、5、1，另有 11 次较早记录 |
| 2 | 1 → 1 → 3 | 16 | 1、5、9、13，另有 12 次较早记录 |
| 3 | 1 → 1 → 2 → 13 | 2 | 13、14 |

[PulseRound](Assets/Game/Core/PulseRound.cs) 在入队前把耐久减至零，保证每格最多入队一次。固定 16 格队列负责传播，[BoundedRingBuffer](../../Packages/com.hcgf.framework/Kernel/BoundedRingBuffer.cs) 仅保留本次操作最后四个引爆位置。DroppedCount 记录被挤出的数量，不能用这个会丢记录的缓冲区驱动传播。

[OrbitMergeUseCase.PlayCell](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 每次有效操作只请求一次触感，优先反馈胜负，其次是四连以上的重触感和普通轻触感。关闭 Buzz 后再玩可对照。过关调用 Live Ops 的 RecordRun，未直接向钱包写入奖励。触感由 IHapticsService 根据偏好和冷却时间决定是否派发，设备效果需真机确认。

### Rail Yard 装货调度

**Live Ops → Save Lab → Rail Yard**，也可从 Sessions 顶部进入。四列轨道最多各放三个箱子。Orders 最左侧字母是当前订单。点任意一列，最上方的箱子出现方括号。再点同列取消，点其他列移箱，点 Ship 装货。移箱消耗 Moves，装货免费。移箱次数归零且没有可装的箱子时失败。Retry 重开，第一关胜利点 Next 进入第二关。

从左到右编号 1–4。「装 1」表示点第一列再点 Ship。

| 目标 | 操作 | 预期 |
| --- | --- | --- |
| 第一关 | 1 移到 4，依次装 1、4、2、3 | 发出 ABCD，Pending 0 |
| 第二关 | 1 移到 4 两次，依次装 1、4、4、4、2。3 移到 1，依次装 3、1、2 | 移箱恰好三次，发出 ACBDABCD，Pending 0 |
| 拒绝错误货物与失败 | 首关选 1，点 Ship，再点 1 取消。2 移到 4，4 移回 2 | 不会发出 B，耗尽次数后提示 Blocked |
| 故障隔离 | 首关 1 移到 4，点 Fault，装 1 | 监听器和通知任务各失败一次，Sent 1、Listeners 1、Errors 2、Pending 5，后续仍可装 B |
| 切号清理 | 尚有订单时点 Switch，连续切换 | 每次只有一个发货监听器。取消一个等待任务，旧排队任务随玩家作用域释放。新玩家从第一关开始，Pending 7 |

[纯核规则](Assets/Game/Core/RailYard.cs) 管理箱栈、顺序和剩余步数。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 给 [RailLab](Assets/Game/Bootstrap/RailLab.cs) 提供私有会话、事件总线和队列工厂。每个订单有等待装货和发送通知两个步骤，Pending 不含正在等待的步骤。Switch 使用本地模拟身份，取消与订阅释放走框架实际实现。玩法不改主游戏账户或经济。参见[按钮回归](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs)。

### Sessions 切号与延迟写入

从 **Live Ops → Save Lab → Sessions** 进入。独立的本地 A、B 账号使用真实的会话服务与内存存档。每次进入或 Reset 都从 A 开始。Epoch 是会话代次，Saved 是当前账号的存档序号，Points 包括未提交的草稿。账号认证与回调来源为模拟，无需联网。

| 先 Reset 再操作 | 预期 |
| --- | --- |
| Hold → Finish → Wait → Deliver → B → A | 批次写入 10 分，异步回调写入 1 分。B 为 0 分，回 A 仍有 11 分，Saved 为 2 |
| Hold → Wait → B → Finish → Deliver | 草稿提交返回 owner_changed，异步回调返回 Stale callback blocked。两个账号均为 0 分 |
| Wait → A → Deliver | 即使账号相同，重新登录后旧回调仍被拒绝 |
| Wait → Out → Deliver | 登出后拒绝回调。再点 A 或 B 可登录 |
| Hold → Wait → Close → Finish → Deliver | 释放会话服务后两次写入均被拒绝。Reset 创建新的服务 |
| Reenter | 切换到 B。A 的取消回调尝试重新登录 A，显示 Nested sign-in blocked |
| Watch → Run → Scene → UI → End → B → Check → Exit | Watch 捕获七个取消令牌。Run、Scene、UI 依次取消本局、场景、窗口。End 结束游戏会话，B 再取消玩家。Exit 关闭实验全部作用域，最后才出现 Tx 和 App |

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 构造实验专属服务。[SessionLab](Assets/Game/Bootstrap/SessionLab.cs) 的 ReceiveAsync 在等待前捕获快照，恢复时先检查 IsCurrent。Hold 和 Finish 故意跨会话保留旧批次来验证底层保护。业务代码应及时释放批次，避免持有批次等待网络。

### Race 双客户端存档冲突

[双端续期复验记录](Validation.md#基线-6c29a99f)。接入自定义服务时，把当前账号标识传给 [BffSessionClient](../../Packages/com.hcgf.online/Runtime/Bff/BffSessionClient.cs)，由它管理登录凭据。参考 [HttpCloudSaveTransport](../../Packages/com.hcgf.online/Runtime/CloudSave/HttpCloudSaveTransport.cs) 只附带本次存档的权威证明。若返回 reserved_authorization_header，移除 extraHeaders 中的 Authorization 并核对会话归属。

从 Live Ops → Save Lab 进入。每次点顶部 **Race** 推进一步，等底部状态更新再继续。该演练使用临时账号，主界面统计值和 Save Lab 本地档不会改变。开发包未指定端口时显示 Sim，在进程内模拟。要访问本机 Go BFF，按上文设置 Editor 的 HCGF_TEST_BFF_PORT 或导出时的 ORBIT_BFF_PORT，确认每一步前缀是 BFF。遇到网络错误可在恢复服务后再点同一按钮。

| 次数 | 操作与结果 |
|---|---|
| 1 | A、B 从同一空的 ColdArchive 开始。A 写入红色和金色徽章，显示 A v1 Red+Gold |
| 2 | B 尝试用旧版本写入金色和蓝色徽章，发生冲突。立即用 KeepRemote 重试仍被拦截，显示 Retry blocked |
| 3 | B 拉取 v1，校验并合并为三枚徽章，按 v1 提交得到 v2。金色只计一次 |
| 4 | A 重新读取两桶，显示 Verified v2. 3 badges. Hot v0. Offline 2/0。A 暂时切到纯离线，分别尝试写入 ColdArchive 和 HotProgress，读到缓存版本 2 和 0 |
| 5 | A 切到 Mode C，客户端拒绝写商业账本。再切到 Mode D，客户端拒绝缺少凭证的写入。接本地 BFF 时额外发送无效测试凭证，须返回 403。恢复原模式，B 复读仍为 Hot 0 Cold 2。Sim 只测本地拒绝，显示 blocked locally |
| 6 及以后 | 重复第 4、5 步，检验两次切换后原模式仍能读取。若显示 Unsafe: proof accepted，停止使用该测试账号，检查 Go 版本及代理是否转发 X-Server-Authority-Token，修复后重启场景再测 |

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 创建两份独立的同步服务和一个临时账号。[CloudRace](Assets/Game/Bootstrap/CloudRace.cs) 用一个字节的三个位表示永久徽章。红金为 3，金蓝为 6，按位或得到 7。只适用于不会被撤回的解锁项。新场景会创建新的演示身份。该示例不发放真实货币或付费权益。详见[存档契约](../../Docs/modules/save-and-data.md)。

### 免广告包与重复点击

在 Merge 主页确认标题和按钮文字，未拥有时点 Buy No-Ads Pack。开发环境模拟首次购买，预期增加 100 Paid Gems、NoAds 变为 True，按钮变为 No-Ads Owned 并禁用。重启后再次检查。再进 Live Ops，原按钮位置应可进入 Save Lab。在 Save Lab 此位置为 Restore Board，Summit 中则为 Sim Shop +3。切换页面后先确认新页面标题再操作。

[UseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 通过 IEntitlementQuery 拦截重复购买，[HUD](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 仅锁定商品入口。已取消的请求不会创建订单。已发起的交易由框架完成结算。Order Lab 使用独立的演示账本，不能借此重置主页权益。真实购买资格、跨设备重复订单与退款以商店和后端结果为准。

### Host Slots 平台双槽读写

**微信接入检查**。保留 [HcgfWeChatStorage.jspre](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/HcgfWeChatStorage.jspre) 的 WebGL 导入设置。用 [WeChatSdkBridge.CreateStorageBridge](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) 通过 WX.CallJSFunctionWithReturn 访问宿主同步存储。部分 SDK 的 StorageSetStringSync 只将数据加入写入队列，随后调用同一 SDK 的 Getter 会读到缓存。不要把这种读回当作写入成功的证据。导出后运行 `node Tools/Verification/WeChat/check-export.cjs <BuildWX目录>`，然后按下列步骤验证重启后的实际数据。仍须在真机上覆盖存储不足和强退。

### Host Slots 操作步骤

进入 **Live Ops → Save Lab → Host Slots**。开发模式下使用组合根提供的 ISaveBucketStore，测试账户只写专用 HotProgress 双槽，保存一个整数，不读写玩家进度。每点一次，从宿主重新加载、提交加一、再创建新模型读回。初次显示 Host 0 → 1 verified，连点两次应至 3。保留本地数据，重新编译小游戏，再点一次应从 3 到 4。旧测试槽已有数据时，从原序号继续。Free 显示宿主返回的剩余 KiB，未提供容量时显示 unknown。遇到失败应先检查宿主日志，避免重复支付或发奖。

[SaveLab.CheckHost](Assets/Game/Bootstrap/SaveLab.cs) 与下方内存故障演练分开。小游戏版 [MiniGameSyncBucketStore](../../Packages/com.hcgf.framework/Modules/Platform/MiniGameSyncStorage.cs) 写前检查编码后容量，写后逐字比对，读回不符会返回 Indeterminate。同步读回只能证明当前宿主可见，持久化要通过重新启动验证。此实验不会填满或清空宿主存储。

### 确认丢失后的磁盘检查

运行 `./Tools/Scripts/run_unity_tests.sh sample`，查看 [SaveLab_ClaimRecovery_AfterDiskWriteAndLostAcknowledgement](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs)。测试用独立临时目录写入真实 FileBucketStore，在返回时模拟确认丢失和空间不足，每次用新存档实例读回。第一次撤销后应无领取记录。重领后即使剩余空间为零也能确认原帧，不再写盘。第二笔撤销失败时必须保持锁定，恢复可写后再次撤销，只保留第一笔。详见[存档恢复规则](../../Docs/modules/save-and-data.md)。此用例不会占满开发机或小游戏存储。

### Save Lab 存档恢复

点 Live Ops → Save Lab。A、B 均为演示身份，数据只保存在隔离内存中。Cloud Move 使用单独的一对云端实验身份。Seed 清空两个演示账号并重建 A 的旧档。Reset 只重置当前演示账号的普通进度。原游戏存档与内购权益不参与演示。退出面板再进入可以继续，重新加载场景则从头开始。

| 按顺序操作 | 应看到的变化 |
| --- | --- |
| Seed → Upgrade → +10 → Reload | A 的 v1 分数 10 迁移到 v2，新增 Stars 1。写入第二槽后 Seq 2、Score 20，重读仍为 1 星 |
| Damage → Full → Fail | 破坏最新帧，回退 Seq 1、Score 10。模拟容量为零、写入失败，两次加分都回滚 |
| Unsure → +10 → Retry → Retry → Reload | 首次写入结果不确定，LOCK 期间拒绝再加。读回与原帧完全一致，无须再写。Seq 2、Score 20，重复重试无待处理项 |
| Device → Archive → Ledger → User B → +10 → User A | 三个计数各加一。B 只共享设备计数，B 的 10 分不会覆盖 A 的 20 分 |
| Reset → Reload → Inspect → User B → Damage | A 的分数和归档清零，设备及账本计数仍为 1。B 仍有 10 分，损坏唯一槽后无有效帧 |

[SaveLab](Assets/Game/Bootstrap/SaveLab.cs) 中的 Record 与 AddStars 展示版本化读写与迁移。[存档指南](../../Docs/modules/save-and-data.md) 说明各桶归属及失败后的处理。此模式验证框架算法，不能代替平台真实的磁盘故障和容量测试。

#### 迁移实验账号

打开 Live Ops → Save Lab。Seed 重建内存实验，A 为游客，B 为已认证目标。两个操作都不会使用当前游戏账号。

- **Move A to B** 只在内存执行。Seed → Device → Archive → Ledger → Move A to B。B 应读到 v2、10 分、1 星，设备、归档、账本各 1。再次执行不加分。切回 User A，设备仍为 1，进度、归档和账本为 0。
- **目标保护**。Seed → Upgrade → +10 → User B → +10 → Move A to B。B 仍为 10 分。Seed → Damage → Move A to B 应显示 Kept A。Seed → Ledger → User B → Ledger 两次 → Move A to B 也应保留 A。两份冲突的账本不自动合并。
- **Cloud Move** 在开发包使用独立云端测试账号对，首次点击写入固定测试载荷，再执行两次同编号迁移，用旧游客身份按版本 0 尝试写回，然后读回双方数据。成功显示 guest v0、member v1、replay OK 和 stale blocked。旧版服务缺少双方身份回执时，先升级服务端，再按相同编号重试。Sim 使用开发模拟，BFF 使用隔离本机服务。重复点击沿用同一编号，关闭重开样本会新建账号对。Seed 仅重置本地内存，不会清理云账号。云迁移不传送面板上的本地计数。
- **迁移前有同号订单**。在仓库根运行 `./Tools/Scripts/run_unity_tests.sh sample`。用例 [LocalGoBff_MigrationPreservesConflictingOrders](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs) 用两个实验账号分别以相同幂等键预下单，确认两笔订单不同。迁移应返回 Rejected / VerificationFailed，双方仍可查到原单。另用空白测试账号证明失败未占用编号，随后重放仍只有一笔迁移。这里更换目标只用于隔离实验。正式玩家需要对账，不要把资产转给其他人。另运行 [双进程脚本](../../Tools/Verification/orbit-bff.test.cjs) 检查两笔已支付订单冲突，重启后核对原档、权益与钱包，再退款核实归属。Cloud Move 默认不创建订单。
- **迁移后旧设备的交易**。Cloud Move 面板只检查存档。运行 `./Tools/Scripts/run_unity_tests.sh sample` 查看 [LocalGoBff_RetiredGuest_CannotResumeCommerce](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs)。测试使用本机开发服务，在游客预下单后迁移，保持旧会话。旧端发起新订单应被拒绝，旧单轮询、验单及权威奖励应提示 owner_changed，目标账号仍可查询迁移前的待支付订单。没有调用支付 SDK。详见[交易恢复](../../Docs/modules/monetization-sdk.md#游客迁移后的交易恢复)。
- [SaveLab.cs](Assets/Game/Bootstrap/SaveLab.cs) 展示作用域、操作编号和读回检查，[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 注入迁移服务工厂和传输。真实项目须持久化未完成操作的编号和来源、目标，使用真实身份凭据。

### Forge Duel 三步连招

在 Live Ops 点 Forge Duel。第二行显示三个计划槽和本回合敌方伤害 Hit。每回合选三招，点 Fight 依序施放。Charge 补 2 点能量，上限 5。Cut 消耗 1 点打 4，Fire 消耗 3 点打 10，Shield 抵挡本回合 5 点伤害。首领存活才会反击。Back 删除最后一招，Clear 清空计划。

先试 Charge、Fire、Fire。第三招能量不足，检查双方生命和能量恢复到 18、8、1，计划保留。点 Back 改用 Shield，再点 Fight，在第二招施放中点 Stop，结果应相同。连续两回合只充能会战败。点主按钮重试，胜利后点主按钮进入下一关。

#### 连招回滚与重试

每行从第一关初始状态开始，点 Clear 清空上次保留的计划。失败后检查 Boss 18、You 8、Energy 1、Block 0、Hit 4，三个计划槽应保留原来的招式。

| 依次选择后点 Fight | 要观察的变化 |
| --- | --- |
| Fire、Charge、Shield | 首招能量不足，后两招不会执行 |
| Shield、Fire、Charge | 第二招失败，上一招增加的 5 点护盾撤销 |
| Charge、Fire、Fire | 第三招失败，已造成的 10 点伤害与能量变化一起撤销 |

第三行失败后点 Back，再选 Shield。点 Fight，在任意一招施放时点 Stop。取消后直接点 Fight，计划应能重新执行一次。完成后 Boss 8、You 8、Energy 0、Block 0、Hit 7，三个槽清空。此时选 Cut、Shield、Shield 再点 Fight，失败应恢复到本回合起点，不能重置整场战斗。

点 Clear，执行 Charge、Charge、Fire 击败首领。重复点 Fight，再回 Live Ops 核对 Quest 和 Event 各增加 1，XP 增加 50。参见[回合编排](Assets/Game/Bootstrap/ForgeTurn.cs)、[战斗快照](Assets/Game/Core/ForgeRound.cs)与[异步组合命令](../../Packages/com.hcgf.framework/Runtime/Commands/CompositeCommand.cs)。单招只在校验成功后提交状态，组合命令按相反顺序撤销已完成的招式。队列在故障时停止，并在退出回合时移除未执行的反击。

| 首领 | 第 1 回合 | 第 2 回合 | 第 3 回合 |
| --- | --- | --- | --- |
| 18 HP | Charge、Fire、Shield | Charge、Charge、Fire | 已胜 |
| 24 HP | Charge、Fire、Shield | Charge、Shield、Cut | Charge、Fire、Shield |
| 30 HP | Charge、Fire、Shield | Charge、Charge、Shield | Fire、Charge、Fire |

第三关结束后可从第一关再玩。点 Live Ops 返回。活动开放时三场胜利合计增加 3 次任务进度、150 XP 和 3 点活动分。战斗状态仅在当前对局有效。

[ForgeRound](Assets/Game/Core/ForgeRound.cs) 计算伤害与能量。[ForgeTurn](Assets/Game/Bootstrap/ForgeTurn.cs) 用 AsyncCompositeCommand 执行三招，再由 CommandQueue 调用有条件的反击。[OrbitMergeUseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 通过 IForgeTurn 调用，退出后忽略旧回合结果。

### Beacon 限时追踪与暂停

点 Live Ops → Beacon（平时为 Show Interstitial）。从左上角的黄色 GO 开始，每次只点 GO。青色 NEXT 提示下一格。首步限时 4 秒，每次命中后缩短 0.25 秒。点错或超时会扣一条命并跳到下一格。命中 8 次获胜，失误 3 次失败。仅胜利推进一次 Live Ops 任务。

- 无失误路线从第一行左端向右走完四格，沿最右列向下三格，再向左一格。
- 点 Pause，等待超过 4 秒，剩余生命应不变。Resume 从剩余时间继续。收到应用暂停事件后也要手动恢复。
- 测试平台回调时点 New Round，立即点开发者工具模拟器右上角胶囊的圆圈。微信选择场景 1001 返回，抖音观察控制台 onHide 和 onShow。回到关卡后等 5 秒，预期显示 Paused、Lives 3。点击 GO 应无效。点 Resume 再点 GO，命中数变为 1。
- 点 New Round 重置，或点 Live Ops 切出。切出后等 4 秒，原局超时不应覆盖当前提示。

[BeaconRound](Assets/Game/Core/BeaconRound.cs) 负责命中、扣命和终局判定。[BeaconSession](Assets/Game/Bootstrap/BeaconSession.cs) 把 StateMachine 与 ITimerService 接到玩法契约上，[OrbitMergeUseCase](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 处理暂停事件与胜利记录。[计时与暂停接入说明](../../Docs/architecture/lifecycle.md) 解释了为什么整个场景只需一个计时驱动。

### Snake 贪吃蛇与对象池

点 Live Ops → 右下角 Snake。H 是头，o 是身体，F 是果实。每次点头部上下左右一格，不可越界或斜走。吃果实长一节，空格移动时尾巴会让出位置，撞身结束。点 New Round 重开，或点 Live Ops → Back to Merge 返回合成盘。

按从左到右、从上到下的 0–15 编号，先点 2、1 撞身，再点 New Round。观察 Reused 为 2。再点 2、3、7、6、5、9、8、12、13、14，吃满五颗后长度为 7，同一局只记一次通关。Reused 是本局复用次数，包含重开时拿到的旧节段。

[SnakeRound](Assets/Game/Core/PuzzleRounds.cs) 只通过 ISnakeBody 访问身体。[组合根中的 SnakeBody](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 持有 BoundedObjectPool 和环形句柄数组。移动先归还尾节，再租用头节。归还时清空格号，离场时归还全部并仅保留两个空闲对象。这是纯数据对象池示例，预制体实例需另用 GameObjectPool。

### Config Lab 跨表引用与取消恢复

点 Live Ops → Config Lab → Test Refs。此按钮在独立的内存配置实例中演示一次更新，状态栏显示当前生效的奖励和下一步。无需登录或连接 BFF。

| 点击次数 | 候选配置 | 应看到的结果 |
| --- | --- | --- |
| 1 | 先装入 50 coins，再让 90 的奖励引用不存在的道具 missing | Bad ref blocked，仍为 50 coins |
| 2 | 修正道具为 coins，在校验完成时取消加载 | Canceled，仍为 50 coins |
| 3 | 使用新令牌重新加载有效的道具和关卡表 | Retry applied，变为 90 coins |
| 4 | 从 50 coins 开始下一轮 | 再次阻止错误引用 |

每次都检查两张表的实例，任意一张被部分替换就显示异常。再点左上角 Table 查看游戏正在使用的三行奖励，依次为 50 coins、80 coins、5 gems。试验没有发放金币，也不会修改正式表或远程参数。

[ReferenceTrial](Assets/Game/Bootstrap/ReferenceTrial.cs) 通过 IConfigReferenceValidator 调用生成表的 ValidateReferences，解析器只读取本轮暂存数据。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 将操作委托注入 [ConfigPanel](Assets/Game/Features/OrbitMerge/ConfigPanel.cs)。接入游戏时使用组合根注册的 JsonConfigTableLoader 和校验委托，避免把试验中的故障注入接到游戏服务。

### Config Lab 本机 Go 配置分发

在上文启动本机 BFF 的命令中增加 `HCGF_DEV_METEOR_INTERVAL=6`（可取 2 到 6，默认 4）。Editor 启动前设置 `HCGF_TEST_BFF_PORT=18766`，开发包导出设置 `ORBIT_BFF_PORT=18766`，端口应与服务一致。仅供回环联调，不要在公网启用开发鉴权。未指定端口时 Fetch 显示 BFF off，棋盘内的本地演示仍然可用。

1. 从 Live Ops → Config Lab 进入，若已参加实验先 Thaw、Exit AB、Allow。按 V1，确认 Drop 3。按顶部 BFF 503，预期 HTTP 503，仍是 Drop 3、v1。
2. Freeze 后按顶部 Fetch。服务器返回 6 时版本转为 go-6，但 Drop 仍为 3。按 Thaw 后变为 6。
3. 保持服务端配置不变，再按 Fetch 并等到 BFF applied。按 BFF 503，随后 Undo 应回到 v1、Drop 3。再按 Undo 应提示 No previous version。再次 Fetch 成功后点 Play，Meteor 显示 Drop in 6。点击底行发射一次，剩余次数变为 5。
4. 无后端时可点 V1 → V2 → V2 → Undo，检查 Drop 3、v1。再按 Undo 应提示 No previous version。重复应用同一份配置不能占用唯一的回滚位置。
5. 在请求未完成时退出面板或点击本地载荷，迟到结果不应覆盖新状态。隔离测试脚本固定下发 4，运行同一路径并检查 4 → 3。
6. Fetch 成功后停止本机服务，再按 Fetch。预期 BFF unavailable. Kept previous values.，版本与 Drop 不变。同库重启并更换间隔，重试后应显示新版本。小游戏桥接层可能在断连时合成 500，[MeteorSource](Assets/Game/Bootstrap/MeteorPolicy.cs) 仅显示[接口约定](../../Server/hcgf-bff/api/openapi.yaml)的 401、404、503。其余错误不能仅凭界面区分网络故障与服务端异常，排查时对照开发工具网络记录和服务日志。

[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 只在开发环境装配 [MeteorSource](Assets/Game/Bootstrap/MeteorPolicy.cs)。它用 IBffHttpClient 访问[开发接口](../../Server/hcgf-bff/api/openapi.yaml)，检查返回账号、请求发起时的会话以及发射间隔范围。版本名 go-N 根据下发的间隔生成。正式 BFF 不注册此测试路由。完整的线上版本发布、灰度和平台登录仍需项目接入。

### Config Lab 五层配置与陨石防线

点 Live Ops → Config Lab。面板使用真实配置服务，V1 和 V2 模拟下发完整载荷，仅供独立工程测试。Drop 显示本局开始时将采用的每轮发射次数，版本号显示当前载荷。实验和冻结可能使两者不同。

| 操作 | 观察内容 |
| --- | --- |
| Table 连点三次 | 从生成的关卡表查询目标分，再通过道具表解析奖励。依次是 100 分与 50 coins、250 分与 80 coins、500 分与 5 gems。只读表，不发奖励 |
| V1 → 99 → NaN → Empty | V1 设为 3，越界和非数保留 3。Empty 移除该键，退回静态值 2 |
| V1 → Freeze → V2 → Kill → Play | 载荷版本变成 v2，Drop 仍为 3。紧急开关优先，Play 和顶栏 Meteor 均被拒绝 |
| Allow → Thaw → Undo | 恢复准入，解冻后采用 v2 的 4。Undo 回退到 v1 的 3 |
| A/B → First → Play | 对当前本地样本账号分组。A 每 5 发下落，B 每 6 发下落。首次进入玩法才记录曝光。开一炮，核对 Drop in 减一 |
| Live Ops → Config Lab → First → Exit AB | 查看首次曝光的组别、关卡与 UTC 毫秒时间。退出实验后恢复远程值。重启再点 A/B 和 Play，首次记录应保持不变 |

[组合根](Assets/Game/Bootstrap/MeteorPolicy.cs) 注册参数范围、实验和本地测试载荷。[面板](Assets/Game/Features/OrbitMerge/ConfigPanel.cs) 使用契约读有效值。[用例](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 在开局检查准入并传入 [MeteorDefense](Assets/Game/Core/PuzzleRounds.cs)。载荷、开关、当前参与状态和快照仅在本次运行有效，分组及首次曝光随 HotProgress 保存。样本各端使用相同的本地玩家标识，不代表跨端同步或真实平台登录。

### Meteor 陨石防线

点击顶部 Meteor，再点击最下一行的四个炮台。每发命中同列最近的陨石，数字代表剩余耐久。默认每两发陨石下落一格，可在 Config Lab 调整，撞到炮台即失败。每关四波，共八颗陨石。Continue 在失败后重试本关，清场后切换下一关。

从左到右把炮台记作 A、B、C、D。默认间隔下，第一关依次点 AAB、BBC、CCD、DDA 即可通关。下一关将每个炮台向右移一列，最右列绕回最左列。点顶部 Merge 回到合成盘。四关均为确定性回合制，不依赖帧率。见 [MeteorDefense](Assets/Game/Core/PuzzleRounds.cs) 和 [OrbitMergeUseCase.PlayCell](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs)。

### Cargo 推箱子与命令历史

点击 Cargo，点玩家 P 的相邻格移动，把箱子 B 推到码头 D。# 表示墙。行优先从 0 开始编号，第一关点 5、6，第二关点 9、13、14、10、6。点 Restart 重试，通关后点 Next Level，第二关结束后循环。点 Merge 回到原合成盘。

在第一关点 5、Undo、Redo 可以还原推箱动作。再点 Undo、0，旧路线失效。`Core/PuzzleRounds.cs` 负责验证移动和生成正反操作，组合根的 `MoveHistory` 用框架 `CommandHistory` 保存最近 64 步。换关或离开即清空记录，命令不会操作合成盘和钱包。

### 设备偏好、红点与隐私

- 点击 Buzz 切换振动，点强度按钮依次切换 Normal、Strong、Weak。开启时点击强度会请求一次 Medium 触感。开发者工具只能检验调用和回调，触感需真机确认。
- Inbox 和 News 表示两个本地演示计数，初值为 2 和 1。每次点击阅读一条，归零后再点新增一条。标题 Home 显示红点树汇总，重新进入场景后重新初始化。
- EN / 中文 将选择写入设备 Prefs 桶，演示 `OrbitPreferences` 与隐私、触觉偏好共存。只在提交成功后切换语言。
- 若撤回时出现 `Off now. Save failed: retry Decline`，本次运行已停用广告和分析。等存档空闲或释放空间后，重新打开 Privacy，点 Decline 确认保存。若未保存就退出，下次启动可能读到原授权。见[状态处理](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs#L1005)和[存档占用测试](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L3515)。
- 点 Privacy 打开[隐私选择页](Assets/Game/Features/OrbitMerge/PrivacyChoice.cs)。仅打开、按返回或点 Decline 都不会启用广告或分析。点 Allow 后授予非个性化授权，主页按钮变为 Withdraw Consent。撤回只需一次点击，再点激励广告应被拒且没有发奖。测试包默认使用模拟服务。上线前需按实际提供者、用途及平台要求设计告知和授权流程，不能直接复用示例文案。

### 本地化字体

OrbitSubset.ttf 为 [Google Fonts 的 Noto Sans SC](https://github.com/google/fonts/tree/main/ofl/notosanssc) 字形子集，许可见 Assets/Game/OrbitSubset-OFL.txt。用 HarfBuzz 提取 ASCII 与示例中文，场景构建器生成静态 TMP 图集。新增翻译时要同步扩充字形并重新烘焙，保留现有资产 GUID。

```bash
hb-subset 'NotoSansSC[wght].ttf' --instance=wght=500 --unicodes=20-7E --text+=中文金币钻石体力开始游戏 --output-file=Assets/Game/OrbitSubset.ttf
```

## 在本地检查埋点脱敏

1. 确认 HUD 显示 Consent=False，点 Queue，应看到 Event rejected。点 Flush，批次为 0。
2. 点 Privacy → Allow 后连点两次 Queue。每次应提示 Queued offline。点 Flush，预期 Local batch 为 2，Redacted 为 2。再点一次，两项都应归零。
3. 保持授权，连续点 16 次 Queue，达到落盘阈值。重启游戏后点 Flush，批次与脱敏计数都应为 16。
4. 完成后可撤销授权。该操作也影响模拟广告。

[用例](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs)通过 IAnalyticsService 提交合成测试数据。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)切换管线的在线状态，用 LocalEventMonitor 统计收到的已脱敏 email 字段。此操作只模拟管线离线，不切断设备网络，不向第三方发送数据，也不测试 Go BFF。

### 存档写入待确认与重复操作

Merge 和 Expedition 遇到 `Indeterminate` 时通过 `ISaveService.RetryPendingRecovery()` 核实并补写原帧。若仍显示 Save pending，恢复存储后再点击操作。该次点击只处理原帧，看到 Save recovered 后再继续游戏。不要手动重发奖励。棋盘恢复以确认后的模型为准，余额读取同桶钱包。Merge 的补子不增加合成数，云检查点允许确定性重放后的一次合法补子，撤销重玩按深度防重。

Trail 加载和卸载期间暂停 Restart。场景消失后，资源清理仍可能跨帧，须等待卸载完成。可在 [PlayMode 用例](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs) 运行 `MergeAndExpedition_RecoverOriginalFrameBeforeAnotherAction`、`EditorDefaults_DeviceFallbacks_AndSimulatedCloudCas` 和 `Trail_RestartCannotRaceDelayedTrim`。后者用可控的本地异步清理替身验证时序。

## 启动与 HUD 分配

普通启动保留存档恢复、商业恢复和隐私检查。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 把八个实验对象的解析延后到首次使用，Save Lab 继续用工厂。新业务优先参考 Expedition 和 Duel。实验室仅用于示范，避免直接复制 QA 沙箱服务。

- **生命周期**　[ExitCurrentMode](Assets/Game/Features/OrbitMerge/OrbitMergeUseCase.cs) 集中处理模式切换与销毁，按当前模式结束运行、释放订阅或发起卸载。容器保留可复用的面板实例。Vault 与 Save Lab 保留跨访问的实验状态。Sound Lab 离开即释放手动 Hold，重新进入点 Status 应显示 No manual lease。全局音乐和音效缓存仍由音频服务管理。
- **表现层**　红点订阅负责更新三个计数，随 UseCase 释放。构造 HUD 状态仍逐格比较小棋盘，有变化才发布新的只读快照。模式、结束状态或暂停状态变化时即使格子内容相同也刷新。Duel 和关卡继续由独立 Presenter 绘制。Merge 统计文本只缓存最近值。
- **存档检查点**　面板切换、消息计数和可重建的临时回合不写 HotProgress。Merge 成功操作把棋盘、领奖标识和本地奖励放入同一批次，撤销只恢复棋盘，远端棋盘应用也须确认写入。结果不确定时先恢复再接受下一次操作。语言设置走 Prefs 单独提交。订单、授权和发奖保持原持久化时机。不要用固定间隔延迟关键写入。
- **复测**　仓库根目录运行 `./Tools/Scripts/run_unity_tests.sh perf`。加 `ORBIT_SOAK=1` 将本地 Trail 场景往返扩展为五组各 20 次。详见[性能记录](Performance.md)。
