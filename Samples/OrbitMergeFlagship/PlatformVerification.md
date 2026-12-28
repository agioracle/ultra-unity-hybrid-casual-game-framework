# 小游戏构建与开发者工具复验

[返回玩法指南](README.md#samples-示例大厅) · [本机 Go BFF](README.md#连接本机-go-bff) · [历史验收记录](Validation.md) · [生产与真机条件](ReleaseGates.md)

以下命令从仓库根目录执行。只体验游戏可直接在 Editor 中打开[主场景](Assets/Game/Scenes/OrbitMergeFlagship.unity)。需要复验某个导出版本时，先核对输入基线，再核对工具实际打开的副本。诊断实验只在独立副本中进行。

- [小游戏非开发脚本预检](#小游戏非开发脚本预检)
- [非开发 IL2CPP 本地验收](#非开发-il2cpp-本地验收)
- [同一输入基线验收](#同一输入基线验收)
- [核对开发者工具运行副本](#核对开发者工具运行副本)
- [导出开发包](#导出开发包)
- [平台广告开发包](#平台广告开发包)
- [短屏与宿主菜单](#短屏与宿主菜单)
- [微信首触与弹窗诊断](#微信首触与弹窗诊断)
- [微信原生触点校准](#微信原生触点校准)
- [微信与抖音开发者工具同时打开时的触摸排查](#微信与抖音开发者工具同时打开时的触摸排查)
- [微信 worker 异常对照](#微信-worker-异常对照)

## 小游戏非开发脚本预检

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

## 非开发 IL2CPP 本地验收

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

## 同一输入基线验收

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

## 核对开发者工具运行副本

保留原始导出目录，把小游戏目录完整复制到独立测试目录，再用开发者工具打开副本。先执行上面的 compare。将预期的测试 AppID 放在当前进程的 `WECHAT_APP_ID` 和 `DOUYIN_APP_ID` 环境变量中。下面四个路径变量分别指向原始导出和开发者工具实际打开的目录，根目录都应直接包含 `game.js`。在重载前和实测后各运行一次。

```bash
node Tools/Verification/orbit-runtime.cjs "$ORBIT_EVIDENCE_DIR" WeChat "$WX_EXPORT" "$WX_IDE"
node Tools/Verification/orbit-runtime.cjs "$ORBIT_EVIDENCE_DIR" Douyin "$TT_EXPORT" "$TT_IDE"
```

[只读检查](../../Tools/Verification/orbit-runtime.cjs) 会先对照导出清单，再比对副本。缺文件、额外脚本、分包被替换、AppID 错误或私有配置覆盖成其他 AppID 都会中止。忽略 .DS_Store 和微信新增的 .plugincache/codesplit/log/latest.log。开发者工具会改写项目配置，因此单列变化字段、私有设置键和 urlCheck。null 表示未显式设置。需人工复核打包规则、基础库和网络校验状态。检查通过只能确认磁盘副本，仍应在工具内重新编译并检查运行日志，避免命中旧缓存。报告不写入 AppID 值。

## 导出开发包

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

## 平台广告开发包

在上面的导出命令前设置 `ORBIT_AD_MODE`。仅对隔离的小游戏开发包生效，支付渠道和收据验证仍为模拟。通过 [Editor 配置](Assets/Game/Editor/OrbitMergeSceneBuilder.cs) 创建本平台设置，由 [组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 在安装模块前注册。不要提交临时工程和测试广告位。

| 模式 | 配置与验收 |
| --- | --- |
| `sim` 或未指定 | 主界面和 Ad Lab 使用开发模拟。适合练习故障注入和发奖幂等 |
| `probe` | 选择平台广告提供者，忽略广告位环境变量。检查 Boot 的 IAdMediationProvider 显示 Prod hcgf.ads.wechat 或 hcgf.ads.douyin。主界面同意后点 Watch Rewarded Ad 应返回不可用，金币不变，禁止自动回退到模拟。Ad Lab 应提示需要模拟提供者 |
| `platform` | 微信需同时设置 `ORBIT_WECHAT_REWARDED_UNIT` 和 `ORBIT_WECHAT_INTERSTITIAL_UNIT`，抖音使用 `ORBIT_DOUYIN_REWARDED_UNIT` 和 `ORBIT_DOUYIN_INTERSTITIAL_UNIT`。只使用当前测试 AppID 的测试广告位，缺值时停止导出。测试授权、中断、完整播放和重复回调，见[渠道复验](Validation.md#渠道与真机复验) |

例如 `ORBIT_AD_MODE=probe ./Tools/Scripts/export_sample_douyin.sh /path/to/com.bytedance.starksdk`。两种平台模式均应走主界面广告按钮。Boot 中的 Prod 只说明选择了平台实现。测试前记录已有金币、隐私授权及免广告权益，避免把权益拦截或频控误判成广告位异常。

## 短屏与宿主菜单

打开微信模拟器 Nexus 5（360 × 640），等待 Loaded。检查右上角菜单及「更多游戏」展开时，Flush 和 Live Ops 均完整可见。点 Live Ops → Merge，检查页面能往返。再切回 iPhone 12/13 (Pro)，检查底栏 Buzz、Inbox、News 和顶部按钮。首触失败时先记录当时的机型和入口，再做下方诊断。

[HUD 的 FitControls](Assets/Game/Features/OrbitMerge/OrbitMergeHudViewBehaviour.cs) 使用 SafeAreaFitter 子节点的当前尺寸。按 1080 参考宽度计算，最外排中心距中线 862，按钮半高 44。[组合根](Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs) 初始化平台后调用 SafeAreaFitter.Bind，使用平台返回的安全区。顶部再为宿主菜单留出可用高度的八分之一，底边留出随 HUD 缩放的 48 个设计单位。可用高度充足时保持居中，空间不足时下移或等比缩小。更改行距或按钮高度时同步复核 [Hud_ReservesMenuClearance_WhenSafeAreaChanges](Assets/Game/Tests/PlayMode/OrbitMerge/OrbitMergePlayModeTests.Navigation.cs)。这些数值属于样本排版，其他项目应按自身布局和目标设备实测。

## 微信首触与弹窗诊断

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

### 微信原生触点校准

若计数增加却点错按钮，单独执行下列命令。在微信开发者工具导入输出的 OrbitCalibration 目录，只做本地测试。不要上传或复制到游戏包中。

```sh
node Tools/Verification/WeChat/input-copy.cjs /绝对路径/BuildWX --calibrate
```

[校准页](../../Tools/Verification/WeChat/calibration.js)显示窗口与画布尺寸、按下 D、抬起 U、取消 C、隐藏 H、显示 S。仅在本页内存中保留最近触点，隐藏或取消时清除。先点右上青色方块，再点左下。橙色加号应始终落在方块内。以 390×844 窗口为例，两点逻辑中心分别为 (312,169)、(78,675)，与工具显示缩放无关。

- 初始 H0 S1，首点应为 D1 U1 C0。若一直 D0 U0，先检查宿主是否投递事件。分别记录鼠标、自动化和真机结果。
- 若加号偏离，在两种缩放下分别记录可见位置与 client 值，再单独验证切后台恢复。不要根据单个窗口硬编码输入补偿。未确认命中前避免操作同意、支付和领取按钮。参见[原生对照数据](Validation.md#微信原生坐标对照)。

### 微信与抖音开发者工具同时打开时的触摸排查

在本机自动化测试中，抖音工具执行 Compile 后，已经打开的微信窗口可能不再投递触摸。只切换窗口未稳定复现。建议先完成抖音编译，再在微信选择 Project → Reload This Project，等 Loaded 后首点可逆入口。两端之间切换时先保持两份构建不变。普通编译与完整重载的结果需分别记录。

1. 用上面的原生画布，首点确认 1/1。仅切到抖音窗口再返回，点同一位置，应为 2/2。
2. 在抖音点 Compile，无需触摸抖音画布。回微信点同一位置并记录计数。计数不增时，先按原状态记失败，再分别试普通编译、完整重载、Actions → Home → 1001。后两种操作会改变游戏状态，不能算首触通过。
3. 换带计数的 Unity 副本，保留相同机型、缩放和基础库。确认 tick 正常，再比对 start/end、hide/show 与实际按钮结果。最后切回干净导出包重新验证。详见[同版对照记录](Validation.md#微信切窗与原生触摸对照)。

这项对照只能定位本机丢事件的环节，人工鼠标与真机需单独采证。不要在业务层自动重放触摸，避免重复购买和重复领奖。

## 微信 worker 异常对照

在仓库根目录用相同的 BuildWX 生成独立对照。导入输出目录，选择无云服务，保持测试 AppID、基础库和模拟器版本一致，仅供本地排查。

```sh
node Tools/Verification/WeChat/input-copy.cjs /绝对路径/BuildWX --native-worker
```

1. 确认 [原生画布](../../Tools/Verification/WeChat/native-worker.js) 显示 Tap to start worker，控制台出现 `[OrbitWorker] ready`。此时尚未调用 createWorker，记下错误数量。
2. 点一次画布。应依次出现 start、pong，背景变绿。没有 start 先查触摸投递，有 start 没有 pong 则消息链路未通过。不要只看错误数量。
3. 若有未处理的 Promise 异常，点堆栈首个链接，在 Sources 中记录 sourceURL、行列、基础库版本，和同机 Unity 包比对。不要屏蔽错误。复现记录见 [Worker-1](Validation.md#worker-1-微信开发者工具对照)。真机仍须单独验证资源读写、冷启动和错误回调。
