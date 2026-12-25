# 四端平台差异矩阵与隔离同步契约（`Modules/Platform` + `com.hcgf.adapter.*`）

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：统一抽象 Android、iOS、微信小游戏（WeChatMiniGame）、抖音小游戏（DouyinMiniGame）的平台能力差异、硬件/包体硬上限校验、原生 SDK 条件编译桥接，以及 `TargetPlatforms/` 隔离目录同步。
- **不管什么**：**严禁在 `Assets/Game/Core/` 或 `Assets/Game/Features/` 中写任何 `#if UNITY_ANDROID` / `#if UNITY_IOS` / `#if WECHAT_MINIGAME` / `#if DOUYIN_MINIGAME` 宏**（Roslyn `HCGF008` 告警 + Code Review 拦截）。所有平台分支必须收口在 `Packages/com.hcgf.adapter.*`。

## 2. 一页纸四端差异矩阵（唯一真相源：`Assets/Settings/Platforms/*.profile.json`）

| 能力 / 约束维度 | Android | iOS | 微信小游戏 (`WeChatMiniGame`) | 抖音小游戏 (`DouyinMiniGame`) | 业务层统一契约 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **线程模型** | `MultiThreaded` | `MultiThreaded` | `SingleThreadedWebGL` | `SingleThreadedWebGL` | 禁 `Task.Run`，异步统一 `UniTask` |
| **Jobs / Burst** | ✅ `true` | ✅ `true` | ❌ `false`（禁启用） | ❌ `false`（禁启用） | 纯 C# 回退算法 |
| **存储后端** | `hcgf.save.file` | `hcgf.save.file` | `hcgf.save.wechat` | `hcgf.save.douyin` | 统一 `ISaveService` |
| **本地存储上限** | 512 MB | 512 MB | **≤ 10 MB**（硬校验） | **≤ 10 MB**（硬校验） | 严控存档与缓存体积 |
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

## 4. 网络与桥接编译防腐契约

- **网络层禁令**：统一使用 `HCGF.Network`（`UnityHttpService` 基于 `UnityWebRequest`），**严禁使用 `System.Net.Http.HttpClient`**（WebGL / 小游戏环境不可用）。Go BFF 的 `/v1/save` 同时提供 `POST` 别名兼容小游戏 HTTP 限制。
- **条件编译桥接防腐**：`verify_all.sh` 使用 `Tools/DotNet/HCGF.BridgeCompileStubs/BridgeCompileStubs.cs` 对微信、抖音、YooAsset 三个 `#if HCGF_HAS_*` Bridge 程序集做离线 `-warnaserror` 编译检查，防止无真 SDK 环境下桥接代码腐烂。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在小游戏 Profile 中将 `storageLimitMb > 10`、`maxMainPackageMb > 4` 或 `supportsJobsBurst: true` → ✅ `hcgf platform validate` 直接失败。
- ❌ 在主工程直接覆盖安装互斥的微信/抖音原生 SDK → ✅ 保持主工程干净，原生 SDK 仅安装在对应 `TargetPlatforms/<slug>_<Platform>/` 隔离工程内。
- ❌ 在 `Assets/Game/` 直接调用 `File.*` 同步 IO 或 `System.Threading.Thread` → ✅ 小游戏单线程 WebGL 直接异常，必须通过 `ISaveService` / `IPlatformService`。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| `hcgf platform validate` 报错 | 四端 Profile 缺失或超限（小游戏 >4MB 首包 / >10MB 存储 / 开启 JobsBurst） | 修正 `Assets/Settings/Platforms/*.profile.json` 后重跑校验 |
| `hcgf platform sync` 覆盖了渠道配置 | 渠道文件未登记在对应 Profile 的 `protectedPlatformFiles` 中 | 将渠道专属文件/目录加入 Profile 的 `protectedPlatformFiles` 列表 |
| 小游戏端 `PUT /v1/save` 失败 | 小游戏容器对 `PUT` 支持受限 | 使用 `HttpCloudSaveTransport` 默认兼容路径或 BFF 的 `POST /v1/save` 别名 |
| 业务编译出 `HCGF008` 警告 | 业务层写了 `#if UNITY_ANDROID` / `#if UNITY_IOS` / `#if WECHAT_MINIGAME` / `#if DOUYIN_MINIGAME` | 抽出能力接口进 `HCGF.Contracts`，实现移入对应 `com.hcgf.adapter.*` |
