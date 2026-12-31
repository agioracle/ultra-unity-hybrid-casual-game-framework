# 独立样本首轮验证记录

本文保留首轮两至五种玩法版本的工程配置、实测结果与排障过程。当前接入步骤见[样本说明](../../Samples/Verification/OrbitMergeFlagship/README.md)，最新验证范围和限制见[开发集成验收报告](../../Samples/Verification/OrbitMergeFlagship/Acceptance.md)与[能力清单](../../Samples/Verification/OrbitMergeFlagship/DevelopmentCoverage.md)。

2026-12-26，从 c922b59 开始。独立工程位于 `Samples/Verification/OrbitMergeFlagship`。以下路径相对该工程。

## 工程与入口

- `ProjectSettings/ProjectVersion.txt` 指定 Unity 2022.3.62f3。GraphicsSettings 和 ProjectSettings 使用 URP 和旧输入系统。场景有 EventSystem 与 StandaloneInputModule。
- `Packages/manifest.json` 通过 file 路径引用八个本地 HCGF 包。Unity Test Framework 1.1.33、VContainer 1.17 和 UniTask 2.5.10 来自包管理器。首轮实测使用 Editor 批处理。
- `ProjectSettings/EditorBuildSettings.asset` 在首轮仅启用 OrbitMergeFlagship。Game.Bootstrap 负责生成模块安装、配置和启动阶段。Game.Core 实现纯逻辑棋盘，Game.Features 通过契约调用存档和商业服务，R3 将结果绑定到 uGUI 和 TMP。
- 配置由 Game.Editor 的 OrbitMergeSceneBuilder 绑定到场景。修改已有 JSON 内容不必重建场景。增加语言或表时要同步更新绑定方法和加载器。

## 验证范围

首轮在仓库根目录运行 `./Tools/Scripts/run_unity_tests.sh all`。用 `sample` 参数可只跑独立工程。测试在临时目录使用独立的 FileBucketStore，重复进场景读取同一份存档。脚本编译当前 Go 后端，只在回环地址的系统分配端口开放开发鉴权，使用临时 SQLite，退出时清理。不要将该鉴权配置用于线上。

逐个入口、接入文件、验证步骤、实测结果和缺口记录在 [Validation.md](../../Samples/Verification/OrbitMergeFlagship/Validation.md)。此处仅保留构建与排查线索。

### Unity

首轮两玩法版本在 2022.3.62f3 隔离工程通过 11 项 EditMode、2 项宿主 PlayMode、3 项样本 PlayMode，含本地 Go 服务。一次重新导入时 Editor 在加载工程的 GarbageCollectSharedAssets 阶段卡住，未进入样本测试。限制批处理工作线程为两个后重跑通过。五玩法版本再次通过上述 16 项，含 Cargo 的命令分支与两关交付。独立样本和宿主各有配置来源，宿主 config check 报告 0 个文件时不能据此判定独立工程导表成功。

### 微信开发者工具

使用 WX-WASM-SDK-V2，WebGL 2 和 Unity 内置 Brotli。构建命令、环境变量见[样本说明](../../Samples/Verification/OrbitMergeFlagship/README.md)。工具会解压 Wasm 分包、比对 Unity 编译结果并检查主目录文件大小。初次游客/内置测试账号无法加载 UnityPlugin。换授权 AppID 后需要重新导入，已有项目可能沿用旧账号。只用本地项目，无需开云服务或服务端口。

Stable 2.01.2510280 已显示游戏和 WeChatMiniGame 初始化日志。替换导出目录时遇到 mismatch data size，清理编译缓存后恢复首屏。在隔离场景绑定 SDK 的 WXTouchInputOverride。四玩法版本切到 iPhone 12/13 mini 75% 后可操作，切回 12/13 Pro 75% 后存档恢复，但再次遇到点击无响应。五玩法构建在两机型均复现首次点击在 Loaded 后无响应。点编译，在「初始化中」阶段先点一次画布，Loaded 后再点 Cargo，mini 和 Pro 都能操作。此操作只证明存在可重复的启动时序差异，尚不能确定根因。在仅用于定位问题的副本中打开 Application.runInBackground，首次在 Loaded 后点击 Cargo 无响应，150、500 帧均为 focus=True，WX.OnTouchStart 和 Unity Input 均没有触摸日志。重新编译同一副本，初始化时先触摸画布，随后点击 Cargo 收到 SDK 坐标 (985.97,1880.02)、native=1、hit=Label。后台运行开关未解决问题，未纳入常规包。开发者工具有 worker 和图形警告，需与游戏端异常分开判断。

### 抖音开发者工具

TTSDK 6.9.4 导出时指定 WebGL 2、Wasm 和新版分包格式。检查 BuildStatus.Success，Unity 进程退出码为零也可能存在脚本编译错误。逐字节比对 webgl/Build 和分包。

4.5.6 的首轮启动先遇到 IL2CPP 泛型接口缺失，再遇到 RuntimeSystemClock 构造函数被裁剪。保留泛型签名和反射构造函数后进入游戏。切到对应测试 AppID 后，合成、语言切换、模拟激励和三连棋均可操作。文件存储版本刷新后丢档。选择正式平台 KV 后，重新加载仍显示 30 分和 30 金币。该轮还出现了未配置 baseOrigin 时自动发起后台鉴权请求。改用显式离线开发目录设置后，四玩法构建启动无该异常，刷新保留 60 分、260 金币、模拟购买权益及隐私授权。五玩法版本仅刷新仍显示旧界面，点 Compile 后出现 Cargo，两关均通关。控制台仍有 9 条警告，包含 WebGL 图形相关提示。

### 验收边界

未上传、未发布，不收集登录凭据。开发模拟未覆盖真实广告、支付、归因或服务端身份校验。真机触觉、渠道回调、设备内存、实际首包和存储配额，以及 Prefab 手工绑定仍待人工验收。
