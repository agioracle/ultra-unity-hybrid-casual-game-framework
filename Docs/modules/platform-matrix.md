# 四端平台差异矩阵与隔离同步契约（`Modules/Platform` + `com.hcgf.adapter.*`）

## 内存告警与主动回收

收到内存告警先释放不再需要的租约、池和缓存。只在诊断或测量过的安全时点调用 `IPlatform.TriggerGC()`，不要放入帧循环。[微信桥](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs#L109)调用 `WX.TriggerGC()`，[抖音桥](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs#L148)执行 `GC.Collect()`。两个适配器未注入委托时和默认实现都回退到托管回收。[D069、D070](../../Samples/Verification/OrbitMergeFlagship/DevelopmentCoverage.md#五项接入补充)验证委托路由和托管回收，不证明 SDK 或 GPU 内存已释放。参考 [Low Mem](../../Samples/Verification/OrbitMergeFlagship/README.md#low-mem-跨模块内存回收)核对实际引用数。

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：统一抽象 Android、iOS、微信小游戏（WeChatMiniGame）、抖音小游戏（DouyinMiniGame）的平台能力差异、硬件/包体硬上限校验、原生 SDK 条件编译桥接，以及 `TargetPlatforms/` 隔离目录同步。
- **不管什么**：**严禁在 `Assets/Game/Core/` 或 `Assets/Game/Features/` 中写任何 `#if UNITY_ANDROID` / `#if UNITY_IOS` / `#if WECHAT_MINIGAME` / `#if DOUYIN_MINIGAME` 宏**（Roslyn `HCGF008` 告警 + Code Review 拦截）。所有平台分支必须收口在 `Packages/com.hcgf.adapter.*`。

### WebGL 构建前资源预算

[Unity 预检](../../Packages/com.hcgf.framework/Tools/Editor/HcgfBuildPreprocessor.cs)从 Assets 开始逐层查找所有名为 Resources 的运行时目录。例如独立样本的 Game/Resources 和 TextMesh Pro/Resources 共享 4 MiB 源文件预算。嵌套目录内每个文件只计一次，跳过 Editor 目录、点开头的条目、以 ~ 结尾的条目和 .meta 文件。单个 TTF 或 OTF 超过 2 MiB 时单独警告。

合计超过 4,194,304 字节时，开发构建记录警告，Release 构建阻断。将大文件迁到远端资源包后重新预检。此项不包含其余依赖或平台打包变化，仍须在微信和抖音工具核对最终首包。

非开发构建还需检查转换后的平台目录。两个 SDK 可能把外置符号表复制进主包。保留原始导出和对应的离线符号表，核实运行时代码不依赖这些文件后，在独立导入副本中移出并复测。不要在统计时直接忽略仍留在目录内的文件。纹理适配器同时识别 Unity 的格式化与单行紧凑输出，遇到未知调用仍应停止。

## 2. 一页纸四端差异矩阵（唯一真相源：`Assets/Settings/Platforms/*.profile.json`）

| 能力 / 约束维度 | Android | iOS | 微信小游戏 (`WeChatMiniGame`) | 抖音小游戏 (`DouyinMiniGame`) | 业务层统一契约 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **线程模型** | `MultiThreaded` | `MultiThreaded` | `SingleThreadedWebGL` | `SingleThreadedWebGL` | 禁 `Task.Run`，异步统一 `UniTask` |
| **Jobs / Burst** | ✅ `true` | ✅ `true` | ❌ `false`（禁启用） | ❌ `false`（禁启用） | 纯 C# 回退算法 |
| **存储后端** | `hcgf.save.file` | `hcgf.save.file` | `hcgf.save.wechat` | `hcgf.save.douyin` | 统一 `ISaveService` |
| **本地存储上限** | 512 MB | 512 MB | **≤ 10 MB**（硬校验） | **≤ 10 MB**（硬校验） | Profile 上限及[双槽预算](save-and-data.md)，宿主缓存另测 |
| **首包体积上限** | 150 MB (AAB) | 200 MB | **≤ 4 MB**（硬校验） | **≤ 4 MB**（硬校验） | 共享首包精简，重资源走分包/CDN |
| **运行时内存预算** | 512 MB | 512 MB | **256 MB** (WASM) | **256 MB** (WASM) | 响应 `MemoryPressureService` 及时卸载 |
| **IAP 协议族** | Family A (`ReceiptPull`) | Family A (`ReceiptPull`) | Family B (`OrderPrecreatePushPoll`) | Family B (`OrderPrecreatePushPoll`) | 统一 `IPurchaseService` |
| **特殊合规/能力** | GooglePlayBilling / UMP | StoreKit2 / ATT / `SKAdNetwork` / `PrivacyInfo.xcprivacy` | 安卓米大师直付 + iOS 客服跳转合规检查 | TTSDK ≥ 6.0 / 录屏(`IGameRecorderService`) / 侧边栏(`ISidebarService`) | 按能力接口可选注入 |
| **适配器包与宏** | `com.hcgf.adapter.native` | `com.hcgf.adapter.native` | `com.hcgf.adapter.wechat` (`HCGF_HAS_WECHAT_SDK`) | `com.hcgf.adapter.douyin` (`HCGF_HAS_DOUYIN_SDK`) | 0 `.jslib`，直连官方 C# SDK |

## 3. 隔离同步流与受保护文件（Mermaid）

```mermaid
flowchart LR
    Host["主开发工程<br/>Assets/Game + Assets/Settings +<br/>Assets/Art + Packages + ProjectSettings/HCGF"] --> Sync["hcgf platform sync &lt;slug&gt; &lt;Platform&gt;"]
    Sync --> Out["TargetPlatforms/&lt;slug&gt;_&lt;Platform&gt;/"]
    Protect["protectedPlatformFiles<br/>(manifest.json / 签名 / game.json /<br/>PrivacyInfo.xcprivacy / SDK目录)"] -. "严格保留不覆盖" .-> Out
```

各端 `protectedPlatformFiles`（由 `TargetPlatformSyncEngine` 同步时自动保护、绝不覆盖或误删）：
- **Android**：`Packages/manifest.json`、`Assets/Plugins/Android/AndroidManifest.xml`、`Assets/Plugins/Android/mainTemplate.gradle`、`keystore.properties`
- **iOS**：`Packages/manifest.json`、`Assets/Plugins/iOS/PrivacyInfo.xcprivacy`、`ExportOptions.plist`
- **WeChatMiniGame**：`Packages/manifest.json`、`minigame.json`、`game.json`、`project.config.json`、`Assets/WX-WASM-SDK-V2`
- **DouyinMiniGame**：`Packages/manifest.json`、`game.json`、`project.config.json`、`Assets/ByteGame`

### 独立工程的 UPM 引用

`file:` 相对路径以所属工程的 `Packages` 目录为起点。首次同步时，工具将指向源工程外的相对路径换算到目标位置，保持工程内相对路径和绝对路径不变。若源工程有 `Packages/packages-lock.json`，首次同步同样处理。保护 manifest 的配置也保护对应的锁文件。已有平台 manifest 时，缺失的锁由平台工程的 Unity 生成，不能用主工程的锁补齐。

同步前会检查目标 manifest 中指向工程外的本地 `com.hcgf.*` 包目录及其 package.json 名称。若出现 `Unresolved local package`，检查源工程依赖是否完整，再用新 slug 生成目标，按平台接入流程迁移 SDK。保留原目标供核对。该检查不覆盖第三方包和未同步的工程内资源。见[独立样本步骤](../../Samples/Verification/OrbitMergeFlagship/README.md#核对四端同步)。

## 4. 网络与桥接编译防腐契约

- **请求时限**。内置 UnityWebRequest 传输按单次尝试设置 timeout，并在 PlayerLoop 中按真实时间复核。部分小游戏桥会忽略原生超时。即使 timeScale 为 0，也会在到期后的首个运行帧拒绝迟到结果。客户端兜底返回状态 0、错误 transport_timeout，原生先失败时保留其错误。调用方取消仍抛 OperationCanceledException。挂起或同步阻塞期间无法执行检查。重试、退避、鉴权和业务请求分别计时。超时不能证明服务端未执行，非幂等操作应先按原订单或操作 ID 查证。隔离 PlayMode 的 Network_StalledLoopback 用无响应的回环服务检查超时和取消。
- **网络层禁令**：统一使用 `HCGF.Network`（`UnityHttpService` 基于 `UnityWebRequest`），**严禁使用 `System.Net.Http.HttpClient`**（WebGL / 小游戏环境不可用）。Go BFF 的 `/v1/save` 同时提供 `POST` 别名兼容小游戏 HTTP 限制。
- **条件编译桥接防腐**：`verify_all.sh` 使用 `Tools/DotNet/HCGF.BridgeCompileStubs/BridgeCompileStubs.cs` 对微信、抖音、YooAsset 三个 `#if HCGF_HAS_*` Bridge 程序集做离线 `-warnaserror` 编译检查，防止无真 SDK 环境下桥接代码腐烂。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在小游戏 Profile 中将 `storageLimitMb > 10`、`maxMainPackageMb > 4` 或 `supportsJobsBurst: true` → ✅ `hcgf platform validate` 直接失败。
- ❌ 在主工程直接覆盖安装互斥的微信/抖音原生 SDK → ✅ 保持主工程干净，原生 SDK 仅安装在对应 `TargetPlatforms/<slug>_<Platform>/` 隔离工程内。
- ❌ 在 `Assets/Game/` 直接调用 `File.*` 同步 IO 或 `System.Threading.Thread` → ✅ 小游戏单线程 WebGL 直接异常，必须通过 `ISaveService` / `IPlatform`。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| `hcgf platform validate` 报错 | 四端 Profile 缺失或超限（小游戏 >4MB 首包 / >10MB 存储 / 开启 JobsBurst） | 修正 `Assets/Settings/Platforms/*.profile.json` 后重跑校验 |
| `hcgf platform sync` 覆盖了渠道配置 | 渠道文件未登记在对应 Profile 的 `protectedPlatformFiles` 中 | 将渠道专属文件/目录加入 Profile 的 `protectedPlatformFiles` 列表 |
| 小游戏端 `PUT /v1/save` 失败 | 小游戏容器对 `PUT` 支持受限 | 使用 `HttpCloudSaveTransport` 默认兼容路径或 BFF 的 `POST /v1/save` 别名 |
| 业务编译出 `HCGF008` 警告 | 业务层写了 `#if UNITY_ANDROID` / `#if UNITY_IOS` / `#if WECHAT_MINIGAME` / `#if DOUYIN_MINIGAME` | 抽出能力接口进 `HCGF.Contracts`，实现移入对应 `com.hcgf.adapter.*` |

### OrbitMergeFlagship 隔离构建注意事项

本机验证的微信包为 `minigame.202603160259.unitypackage`。其 `Runtime/WxWasmSDKRuntime.asmdef` 声明程序集名为 `Wx`。以 unitypackage 方式安装时应在隔离工程 WebGL 目标显式设置 `HCGF_HAS_WECHAT_SDK`，并检查 `HCGF.Adapter.WeChat.Bridge.dll` 是否实际编译。样本使用 Linear 色彩空间，微信导出设置需要启用 WebGL 2。只有通过 SDK 编译无法证明运行时已选中渠道提供者。

### 抖音开发包

隔离验证用 TTSDK 6.9.4。目录名是 com.bytedance.starksdk，脚本程序集是 com.bytedance.ttsdk.ref 和 TTLitJson，主 API 由 ttsdk.dll 提供。在 WebGL 目标设置 HCGF_HAS_DOUYIN_SDK。导出使用新版包体、WebGL 2 和开发构建。旧包体标记会使此版本的 DouyinBuilder.BuildWebGL 断言失败。

[微信](../../Tools/Scripts/export_sample_wechat.sh)和[抖音样本导出脚本](../../Tools/Scripts/export_sample_douyin.sh) 在校验包体前运行 [3D 纹理适配](../../Tools/Verification/WebGL/texture-depth.cjs)。Unity 2022.3.62f3 原始 WebGL 2 通过堆和偏移传递数据。本轮微信插件和 TTSDK 6.9.4 转换后的 texImage3D 和 texSubImage3D 只构造一层像素视图。对已识别的紧密分层布局，按 height × depth 行计算视图，沿用原格式和行对齐。保留原生重载、缓冲区偏移、空纹理和二维调用。未覆盖非默认 UNPACK_IMAGE_HEIGHT 或跳过层的布局。仅修改开发导出副本，不改 SDK。升级后如调用形态不匹配，导出中止，需比对 webgl/Build/webgl.framework.js 与 minigame/webgl.wasm.framework.unityweb.js 或 tt-minigame/webgl.framework.js 再复验。用 node --test Tools/Verification/WebGL/texture-depth.test.cjs 检查重复执行和未知版本保护。

TTSDK 的 SafeArea 是值类型，缺失或尺寸无效时回退到 Screen.safeArea。广告回调要用 SDK 自定义委托，保证取消订阅时仍是同一个实例。检查侧边栏场景用 TTSideBar.SceneEnum.SideBar，跳转参数用 JsonData。离线编译桩和 BaselineGate 同步检查了这些接口与程序集约束。真实广告、支付、侧边栏事件和安全区尺寸仍需渠道验证。

### 开发包的装配与裁剪检查

微信导出须保留适配包内 HcgfWeChatStorage.jspre 的 WebGL 导入设置。该文件随 Unity WebGL 构建进入框架脚本，只有存在微信宿主对象时才注册。通过 WX.CallJSFunctionWithReturn 调用，避免读回异步写队列的缓存。缺失时应阻断导出，参考 [check-export.cjs](../../Tools/Verification/WeChat/check-export.cjs) 和[同步存储约定](save-and-data.md#小游戏同步存储)。不修改 SDK 和平台签名配置。

独立样本导出脚本在隔离工程中运行 `OrbitMergeSceneBuilder.ConfigureDevelopmentPlayer`，由 ToolingCore 写入条件选择并引用对应 Bridge。SDK 存在标志只控制桥接程序集能否编译，平台标志 WECHAT_MINIGAME 或 DOUYIN_MINIGAME 才决定 Roslyn 的目标平台。开发包同时匹配 DevelopmentBuild，必须显式选择平台存储，避免与文件存储冲突。开发包默认模拟广告与购买，按[平台广告开发包](../../Samples/Verification/OrbitMergeFlagship/README.md#平台广告开发包)可单独切换广告。不要把开发选择文件复制到正式工程。

VContainer 的接口泛型调用和反射构造都要验证。没有直接调用的默认构造函数，在类上加 `[HCGF.Contracts.Modules.Preserve]`。带参数的构造函数在构造函数本身加该标记，或改用显式工厂。新增 IServiceRegistrar 泛型重载时，在 VContainerRegistrar 的 PreserveRegistrarMethods 中补齐对应的引用类型实例。BaselineGate 覆盖仓库现用的注册写法，仍需实际启动 IL2CPP 包并检查首个交互。

导出后核对 project.config.json 和开发者工具实际运行的 AppID。已导入的同名目录可能沿用上次的测试账号。切换账号时用新的独立目录导入，避免带入 .plugincache、.dy-game-cache 和 project.private.config.json。

## 独立工程的本机云档测试

参见 [OrbitMergeFlagship 开发包说明](../../Samples/Verification/OrbitMergeFlagship/README.md)。导出脚本在临时副本调用 ConfigureMiniGameDevelopmentPlayer。选择平台桥、KV 与触觉驱动，购买保持开发模拟。仅 ORBIT_AD_MODE=probe 或 platform 时选择平台广告。提供 ORBIT_BFF_PORT 后只把云存档切到 HTTP，服务地址固定为本机回环，临时工程允许开发构建使用 HTTP。未设置时云档也走模拟。不得向正式包提供开发鉴权。

独立工程通过 Packages/manifest.json 的 file: 路径引用八包。ToolingCore 仅将显式声明、包名匹配的本地 com.hcgf.* 目录加入源码扫描，基于程序集引用计算激活状态。Doctor 能发现适配器程序集文件不代表已装对应 SDK 或运行过资源加载。对样本执行 scan、lock --verify、config check 和 doctor 时均指定 --project Samples/Verification/OrbitMergeFlagship。

### 抖音录屏与片段生命周期

在组合根解析一次 `IGameRecorderService` 并持有到本次操作结束。先检查 IsSupported，再由玩家主动发起。TTSDK 6.9.4 桥仅检查初始化和录屏对象。抖音开发者工具 4.5.6 缺少 getGameRecorderEnabled，因此不调用 GetEnabled。录屏是否成功须等回调确认。普通 StartRecording 使用 SDK 默认的声音与 600 秒上限。需要无声短片时，在同一实例上查询可选契约 `IRecordingControl`，调用 StartSilentRecording(30)。旧式同步委托构造器只支持普通录制。

- Starting 等待平台确认。Recording 期间重复开始无效。Starting 期间请求停止会等开始回调后再停。
- Stopping 等待完成回调。只有 Ready 允许分享。新一轮开始清除旧路径，过期回调无效。Failed 保留平台错误码，内部 -1 为未受理，-2 为桥异常，-3 为空路径。-4 表示超时。开始和停止各等 10 秒，自动完成允许录制上限外再等 10 秒。读取 State 或处理完成回调时检查单调时钟，超时使本轮路径失效。超时只说明客户端没有收到确认，不能据此判断平台已停止采集或删除了文件。
- DiscardRecording 会请求停止并放弃路径。临时文件由平台管理。退出页面时只丢弃该页面发起的片段。
- 抖音首页侧边栏冷启动读初始化环境的 GetLaunchFrom() 和 GetLocation()，热启动只读最新 OnShow 的 launchFrom 和 location。普通回前台、字段缺失或不匹配应清除旧判定。仅接受 homepage 配合 sidebar_card，或高价值区的 homepage_expand。共享场景号 021036、业务 Query、CheckScene 可用或导航成功均不能单独证明来源。参见[抖音 C# 侧边栏](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/api/c-api/open-ability/sidebar)、[启动位置表](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/api/system/lifecycle/tt-on-show)和[场景值](https://developer.open-douyin.com/docs/resource/zh-CN/mini-game/develop/framework/scene-value/)。入口信息仅供界面展示，不能单独作为奖励凭证。
- [Device 示例](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/DevicePanel.cs)只在点 Record 后请求静音录制，无自动分享。侧边栏查询返回 false 仅代表未确认来源，不应据此发奖。

### 小游戏广告回调

两个平台均按广告类型检查是否已配置，空配置不进入展示。若有按点位覆盖的 ID，仍需在展示时按实际点位解析，未命中且无默认 ID 时返回 NotReady。微信激励和插屏首次 Show 失败时，每次请求最多补一次 Load 和一次 Show。抖音插屏每次请求只响应第一次 OnLoad。重复回调可能发生在广告关闭之前，因此发奖去重之外还要保护展示调用。[桥接回归](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/AdBridgeTests.cs) 使用脚本模拟 SDK，覆盖展示次数、取消、错误、关闭和事件解绑。真实 SDK 的时序及广告填充仍需分端验证。

微信和抖音的激励视频与插屏桥接都为每次展示创建独立的 [AdCallback](../../Packages/com.hcgf.framework/Modules/Platform/AdCallback.cs)。关闭、报错、取消及超时只接受首个结果，离开时解订阅。默认等待 180 秒，使用忽略 timeScale 的 UniTask.Delay，需要 Unity 继续驱动 PlayerLoop。超时后禁止迟到的加载回调重新拉起展示。激励广告超时进入 PendingRecovery，报价记录为 Unconfirmed，不发奖励。插屏超时返回 Unavailable。超时时间为开发默认值，需依据真实广告时长和后台恢复行为校准。

[Ad Lab](../../Samples/Verification/OrbitMergeFlagship/README.md#ad-lab-广告与奖励) 以 350 毫秒等待模拟无回调场景，随后注入迟到的成功信号。此用例只覆盖共享回调处理、模拟播放与实际本地履约逻辑。

## 小游戏低内存通知

[微信桥](../../Packages/com.hcgf.adapter.wechat/Runtime/Bridge/WeChatSdkBridge.cs) 与[抖音桥](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) 在官方 SDK 初始化后绑定 OnMemoryWarning。与 Unity Application.lowMemory 一样，统一派发一级回收。微信在组合根释放时调用 OffMemoryWarning。当前 TTSDK 6.9.4 的 TT 仅公开 OnMemoryWarning，使用进程级静态回调转发到当前组合根。释放后清除目标。此方案预期一个活跃的游戏组合根。

在[独立样本](../../Samples/Verification/OrbitMergeFlagship/README.md#low-mem-跨模块内存回收)中可运行模拟告警。平台验收仍需采集真机告警、执行前后内存和帧时间，核实场景及音频正常。开发者工具启动成功仅证明 SDK 绑定路径可执行。

## 计时玩法切后台

[抖音适配器](../../Packages/com.hcgf.adapter.douyin/Runtime/Bridge/DouyinSdkBridge.cs) 初始化后通过 TT.GetAppLifeCycle 订阅 OnHide、OnShow。回前台同时更新侧边栏入口判定，即使没有 query 也通知可见性变化。容器释放时注销两项订阅。微信沿用 Unity 暂停和焦点回调。两端均由[生命周期桥](../architecture/lifecycle.md)汇总，再由业务决定是否需要玩家手动继续。

[Beacon](../../Samples/Verification/OrbitMergeFlagship/README.md#beacon-限时追踪与暂停) 可在开发者工具里复查暂停、恢复和重新计时。真机还需交叉检查锁屏、广告中断、从侧边栏回流和系统杀进程重启。

### 触感节流与样本观察

[HapticsService](../../Packages/com.hcgf.framework/Modules/Platform/DefaultPlatformServices.cs) 在注入 IClock 时按单调时钟节流。距上次接受不足 50 ms 的调用被丢弃，刚好 50 ms 可再次接受。关闭反馈或请求 None 不计数。业务可将 IHaptics 以 `as IHapticsDiagnostics` 读取可选的 PlayedCount，比较一组同步调用前后的差值。此值在调用驱动前递增，不代表平台 SDK 回调成功或真机马达响应。不要按该计数发奖或改变游戏判定。参见 [Prism 镜面光路](../../Samples/Verification/OrbitMergeFlagship/README.md#prism-镜面光路)。

### 初始化、登录与分享的取消边界

在组合根解析 `IPlatform`，将当前作用域的令牌传入初始化、登录和分享。令牌在进入微信或抖音桥之前已经取消时，初始化抛出 `OperationCanceledException`，登录和分享返回 `Cancelled`，均不调用宿主。抖音的录屏分享遵循同一规则。已经提交给 SDK 的请求无法靠取消令牌撤回宿主操作，业务应停止等待，避免用旧结果更新新界面。

微信的 `wx_share_dispatched` 仅说明请求已经交给宿主。抖音分别处理成功、失败与取消。分享结果不能作为发奖依据。离线复验可运行 `dotnet run --project Tools/DotNet/Tests/HCGF.PlatformStudio.Tests -c Release`，查看 [PlatformRequests_PreCancelled 和 PlatformRequests_Recovery](../../Tools/DotNet/Tests/HCGF.PlatformStudio.Tests/PlatformRequestTests.cs)。测试调用实际桥接代码，宿主 API 用替身记录请求与回调。
