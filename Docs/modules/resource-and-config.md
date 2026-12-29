# 资源、热更适配与配置管线契约（`Runtime/Assets` + `adapter.yooasset` + `Modules/Config`）

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：
  - 资源与场景加载抽象：`IAssets`（返回 `AssetLease<T>` 租约）、`IScenes`、`IPreloadService`、`AssetReleaseOnDestroy`、`LocalAssetService`（默认内置提供者 `hcgf.assets.local` / `hcgf.scenes.local`）。
  - YooAsset 独立适配器：`Packages/com.hcgf.adapter.yooasset`（仅在安装 YooAsset 并定义 `HCGF_HAS_YOOASSET` 时编译 `Bridge/YooAssetBridge.cs`，提供 `hcgf.assets.yooasset` / `hcgf.scenes.yooasset`）。
  - 静态配置与本地化：`HCGF.Config`（模块 `hcgf.config`）含 `ConfigService`、`LocalizationService`、`FiveLayerRemoteConfigService`（5 层远程配置 + A/B 实验持久化），以及纯 C# 导表引擎 `ToolingCore/ConfigPipeline/ConfigPipelineEngine.cs`（支持 `None / JSON / Luban` 单源）。
- **不管什么**：`com.hcgf.framework` 核心包绝不强绑定 `YooAsset` 或 `Newtonsoft.Json`；生成配置表类严禁依赖 `UnityEngine.TextAsset`。

## 2. 资源租约与 5 层远程配置优先级（Mermaid）

```mermaid
flowchart LR
    L1["Layer 1 (最低)<br/>Static Defaults"] --> L2["Layer 2<br/>Remote Config<br/>(范围校验+版本回滚)"]
    L2 --> L3["Layer 3<br/>Experiment Variant<br/>(FNV-1a确定性分桶)"]
    L3 --> L4["Layer 4<br/>Session Snapshot<br/>(当前会话冻结一致)"]
    L4 --> L5["Layer 5 (最高)<br/>Emergency Kill-Switch<br/>(+ Simulation故障覆写)"]
```

- **资源所有权规则（`AssetLease<T>`）**：
  - 每次 `IAssets.LoadAsync<T>(address, ct)` 返回可 `Dispose()` 的 `AssetLease<T>`。
  - **谁申请谁释放**：窗口内资产绑定到 `WindowScope`（`BindDisposable`）；挂载在场景物体上的资产绑定到 `AssetReleaseOnDestroy`；切场景或收到低内存告警时调用 `IAssets.UnloadUnusedAsync(ct)`。

### 同步加载与释放后重试

本地加载器可能直接返回 `UniTask.FromResult`。仅未完成的任务可以进入 `LocalAssetService` 的共享加载表。已完成的对象由缓存持有，最后一个租约释放后调用 `UnloadUnusedAsync` 才触发卸载。再次请求同一地址必须重新执行加载器。失败、空对象和取消不能产生有效租约。取消某位调用方的等待不取消共享加载，其他调用方仍能取得结果。

参考 [SoundBindings](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/SoundBindings.cs) 注册本地短音频及卸载回调，参考 [SoundPanel](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/SoundPanel.cs) 用契约预热、持有、释放并重试。在独立工程点 Live Ops → Sound Lab → Warm → Hold → Trim，观察剩余缓存和引用都为 1。Free 后再 Trim 应全部归零。更大的资源应使用异步加载器，避免在主线程同步读取长音轨。

### 预制体租约与对象池

租出和归还回调必须同步完成。归还开始时句柄立即失效，清理结束后对象才可复用。回调抛出异常时池会剔除该实例并调用销毁逻辑，调用方应处理异常，下次重新租借。销毁回调本身应避免抛错。不要在归还回调里依赖同一实例可再次租出。

[TrailMarkers](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/TrailMarkers.cs) 用一个 AssetLease 持有预制体，按场景创建 PrefabPoolRegistry。预热可在帧预算耗尽时让出主线程。关闭时先取消并等待预热，归还所有已租对象，释放池，最后释放预制体租约并清理无引用缓存。资源服务清掉缓存不代表 Unity 已归还全部原生内存。预制体不能用 Resources.UnloadAsset 强制卸载。

[GameObjectPool](../../Packages/com.hcgf.framework/Runtime/Pooling/GameObjectPool.cs) 在非激活节点下实例化活动模板，避免在定位前触发 OnEnable。Rent 的 parent 为空会移到场景根节点，有指定父节点时先设置父节点和位置，再激活并调用 IPoolable.OnRent。Return 调用 OnReturn 后停用实例并移回存放节点。保留完整 PoolHandle，旧代次的归还请求会被拒绝。TrimInactive 只裁剪空闲对象。Dispose 不替调用方回收尚在使用的实例，跨帧预热在释放后不会再填充池。

### 配置覆盖与实验退出

在 [Config Lab](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Features/OrbitMerge/ConfigPanel.cs) 中，组合根通过 [MeteorPolicy](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/MeteorPolicy.cs) 操作已有的 FiveLayerRemoteConfigService。棋盘里的 V1、V2、99、NaN 和 Empty 应用本地载荷。顶部 Fetch 和 BFF 503 走 [MeteorSource](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/MeteorPolicy.cs) 的回环 HTTP 请求。ApplyRemotePayload 会替换远程值集合，缺失的键退回低层。设有数值范围的键若收到空值、非数、无穷大、解析失败或越界值，则保留上一有效远程值。回滚只保留上一份不同的远程配置。

成功拉取同一份配置时，FetchAsync 仍返回 true。服务先对键名、版本和数值做上述处理，再比较版本、完整远程键值与紧急开关。三者都相同时保留回滚点，不受字典迭代顺序影响。任一项发生变化都建立新的回滚点，包括同版本改值、仅更新开关和仅更换版本号。比如 v1 → v2 → v2 后调用 RollbackToPreviousVersion，第一次恢复 v1，第二次返回 false。冻结期间读取仍使用会话快照，解冻后再检查恢复值。

接入外部数据时，在组合根为 `IRemoteConfigSource` 注册一个游戏侧实现。由配置模块解析数据源并传入 `FiveLayerRemoteConfigService`。业务通过 `IRemoteConfigService.FetchAsync(ct)` 拉取，数据源负责鉴权、账号校验、解析和校验业务字段。返回非空版本和完整参数字典。空字典主动清空远程层，null 字典或空版本视为失败。开关集合传 null 保留原值。

拉取失败或未注册数据源时返回 false，未配置数据源不会把 IsFetched 设为真。请求返回时检查取消令牌和修订号，后发请求、本地应用、成功回滚和切号均使旧响应失效。在主线程上调用。切号需主动调用 ResetForPlayerSwitch，清空远程值、版本、回滚历史和实验覆盖，保留全局紧急开关与静态默认值。业务若需按用户隔离开关，应在新会话加载后明确下发该用户的完整开关集合。

重复注册实验时，每个实验键只有一份生效参数。多个实验覆盖同一参数时最近注册的合资格实验优先。退出实验或删除参数后，下层值重新生效，已冻结的快照保持不变。切换玩家时调用 ResetForPlayerSwitch 清理内存覆盖，加载新账户存档后再注册实验。实验分组与首次曝光保存在 HotProgress，退出实验不会清除历史。紧急开关应通过 IsEmergencyStopped 单独读取，不能从冻结参数推断。

## 3. 黄金样板指针与单一配置源规则

- **活代码样板**：
  - 配置源：`Samples/Verification/OrbitMergeFlagship/Sources/ConfigSource/JSON/{schema.json,tables/*.json,Localization/*.json}`
  - 导出的纯 POCO 代码：`Samples/Verification/OrbitMergeFlagship/Assets/Game/Core/Configs/Generated/*.g.cs`
  - [场景绑定](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Editor/OrbitMergeSceneBuilder.cs#L245)在编辑器读取导出的 JSON，给场景序列化三个表和 en、zh-CN 两个语言资源。缺文件时绑定失败。运行时不依赖编辑器目录。

### 按数据来源选择加载入口

| 来源 | 表与语言包接入方式 | 使用边界 |
|---|---|---|
| 随场景发布的内置资源 | [样本组合根](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L344)向 `JsonConfigTableLoader<T>` 传入读取 `TextAsset.text` 的委托和生成的解析器。关卡表另传 `ValidateReferences`。语言用 `LoadJsonInto(loc, language.name, language.text)` 注册 | 业务只读强类型表。改内容后重新导入资源，新增表或语言还要更新绑定和注册 |
| 需要按地址加载或换源 | [表加载示例](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L35)使用 `FromAssetService<TextAsset>`，[语言示例](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Tests/PlayMode/IntegrationCoverageTests.cs#L92)使用 `LocalizationJsonLoader.LoadFromAssetAsync` | 组合根向 `IAssets` 注册地址。两个加载入口负责释放租约。示例中的 `AssetDatabase` 只供 Editor 测试使用。Player 要提供可用的资源后端 |
| 可读的本地文件或目录 | [FromFile](../../Packages/com.hcgf.framework/Modules/Config/ConfigService.cs#L80)读取 UTF-8 文件。[LoadDirectoryInto](../../Packages/com.hcgf.framework/Modules/Config/LocalizationService.cs#L54)按文件名注册语言，目录不存在或无 JSON 时返回 0 | 适用于工具和有文件访问权限的运行环境。不要假定打包后仍能从 `Application.dataPath/Game/Configs` 读到原始工程文件 |

[复验 D044、D047](../../Samples/Verification/OrbitMergeFlagship/DevelopmentCoverage.md#五项接入补充)时，先检查必需行、范围和非空文本，再发布配置或切换语言。解析器可能接受空行集。换源前检查旧租约和缓存，取消或失败后确认原表、当前语言和显示仍然可用。

### 配置源与导出

- **单一配置源铁律（`HCGF.BaselineGate` + `ConfigPipelineEngine` 双重拦截）**：
  - 宿主工程 `Sources/ConfigSource/` 下只允许存在以下三态之一：空（`None`）、仅 `JSON/schema.json`、或仅 `Luban/luban.conf`；混放 `.json` 与 `.xlsx` 直接失败。
  - 两套建项模板与内置 `.NET 8.0` `Luban.dll` 收纳于 `Tools/Templates/ConfigSource/{JSON,Luban}/`。
- 取消加载时，ConfigService 在每个加载器返回后和发布前检查取消令牌。校验期间取消会抛出 OperationCanceledException，已发布的表仍可读取。请使用新令牌重试。校验器应只读取暂存表，服务无法回滚外部副作用。

- **导表校验能力（零 Python，纯 C#）**：
  - 强类型列检查（`int | long | float | bool | string`）、主键唯一性、跨表外键引用校验（`RefTable.RefField`）、多语言 Key 大小写不敏感全语言对齐、客户端/服务端字段投影（`c | s | c,s`）、以及 `--check` 零漂移校验。

## 4. 生命周期与热更/性能契约

- **配置加载时机**：首屏依赖的表须在交互前加载完成。Samples 在调用 `RunStage0Async` 前等待 `IConfigService.LoadAllAsync(ct)`。其他工程也可将加载安排为阻塞步骤，并显式声明依赖。
- **A/B 实验一致性**：`ExperimentSaveModel`（Key `hcgf.config.experiments`，存于 `SaveBucket.HotProgress`）跨重启持久化分组与首次曝光记录；`FiveLayerRemoteConfigService` 拒绝 `NaN`/`Infinity` 浮点与空白 Key，数值超界安全回退到低层级默认值。
- **IL2CPP / 热更安全**：所有生成配置类均为纯 C# POCO + 零反射静态解析器（`ConfigJsonReader.g.cs`），目标平台仍需验证 IL2CPP 裁剪与热更兼容性；新增热更泛型或值类型须在 AOT 侧维持引用并检查裁剪清单。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在业务代码里调用 `Resources.Load` 或裸写 `Addressables`/`YooAsset` API → ✅ 一律注入 `IAssets` 并管理 `AssetLease<T>` 释放。
- ❌ 手动修改 `Assets/Game/Core/Configs/Generated/*.g.cs` → ✅ 修改 `Sources/ConfigSource/` 后运行 `hcgf config export`。
- ❌ 在 `Sources/ConfigSource/` 同时保留 JSON 与 Luban 配置源 → ✅ 单项目严格单源。
- ❌ 业务层硬编码本地化文案字符串 → ✅ 统一使用生成的 `LocalizationKeys.*` 常量 + `ILocalization.Get(...)`。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| `Single-ConfigSource violation` | `Sources/ConfigSource/` 同时存在 JSON 与 Luban 源 | 删除未使用的配置源目录，仅保留当前生效的单一配置源 |
| `hcgf config check` 失败 | 修改了配置表源数据但未重新导出，或手改了 `.g.cs` | 执行 `hcgf config export --project .` 重新生成并提交 |
| `Doctor [AssetAddress]` 报错 | `[HcgfWindow(Address = ...)]` 指向了不存在的资产地址 | 核对资产路径并在 `IAssets` 对应目录/分组中补齐资源 |
| `YooAssetBridge` 未参与编译 | 项目未安装 YooAsset 或未定义 `HCGF_HAS_YOOASSET` | 通过 `Manage Modules` 启用 YooAsset 适配器并确认 Scripting Define |

## 可选 YooAsset 集成回归

安装 SDK 后由桥程序集的 versionDefines 启用适配器。使用 [Trail 的 Editor 接入](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Optional/YooTrail/YooTrail.cs)验证 SDK 2.3.18。未安装时该示例程序集不参与编译，默认玩法仍能用本地资源服务运行。

- [YooAssetBootStep](../../Packages/com.hcgf.adapter.yooasset/Runtime/Bridge/YooAssetBridge.cs) 在 Editor 默认使用模拟构建目录。显式设置 EditorOfflinePackageRoot 时，改用该目录中的离线清单和实体包。若要在 Editor 验证 HostRemote，请指定独立可写的 EditorRemoteCacheRoot，设置 UseRemoteCdn 和 RemoteBaseUrl，并留空 EditorOfflinePackageRoot。两种目录互斥。此时仅挂载缓存文件系统，避免内置包掩盖请求失败。原生和小游戏目标忽略这两个 Editor 目录。离线模式初始化内置文件系统，Host 使用内置与缓存文件系统，Web 使用服务器或远端文件系统。RemoteBaseUrl 与 FallbackBaseUrl 指向资源包目录，缺省备用地址复用主地址。小游戏专用文件系统、真实网络和离线部署须分别回归。
- 只有 manifest 更新成功才设置默认包。独立旁路示例指定 `SetAsDefaultPackage = false`，显式按包名取资源，不替换游戏已有默认包。
- 持有一个 `AssetLease<T>` 时可复用预制体实例。先归还实例、释放池，再释放租约。ActiveLeaseCount 统计该服务发出的有效租约数量，无法据此推断依赖包已经从物理内存移除。
- 附加场景以清单里的 AssetPath 去重。SDK 已派发的加载不能立即撤销，取消后要等待加载结束再卸载，之后才能重试。卸载前已经取消的操作应保留场景和句柄。Single 切换无法恢复旧场景。
- 在仓库根目录执行 `HCGF_YOOASSET_SOURCE=/path/to/com.tuyoogame.yooasset ./Tools/Scripts/run_unity_tests.sh sample`。脚本检查清单证据与 PlayMode 测试结果，未启用此变量时验证默认本地资源路径。另设 `HCGF_YOOASSET_OFFLINE=1` 会先在隔离副本内构建 Standalone 实体包，再验证缺包恢复、场景加载和预制体实例。也可改设 `HCGF_YOOASSET_REMOTE=1`，通过本机 Go 资源服务器验证主地址 503、备用下载、跨进程缓存和主备同时失败后的单包重试。失败时不得打开附加场景或持有标记租约，样本捕获预载异常并提示用户点 Load 重试，避免把请求 URL 直接显示在 HUD 上。详见 [Trail 实体包操作说明](../../Samples/Verification/OrbitMergeFlagship/README.md#trail-离线实体包)。

## 低内存回收顺序

[MemoryPressureService](../../Packages/com.hcgf.framework/Runtime/Lifecycle/MemoryPressureService.cs) 按 Order 从小到大派发。注册后应在组合根初始化时解析一次，保证 Unity 告警有订阅者。一个响应者或其诊断处理器失败不会跳过其余响应者。取消或释放后停止后续派发。已开始的异步工作仍需自己响应取消。

[样本 TrailStage](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/TrailStage.cs) 在 5 清理空闲标记，场景切换时跳过。AudioService 在 10 释放闲置音效租约，有播放中的一次性音效或中断时保留音效缓存。LocalAssetService 在 20 卸载零引用对象，实际移除前重新核对实例和引用数，防止前一个卸载回调重新租用后误删。注册的 YooAssetService 排在 25。可在 [Low Mem](../../Samples/Verification/OrbitMergeFlagship/README.md#low-mem-跨模块内存回收) 核对计数。

调用 SetEmergencySwitch 后，此前已发出的 FetchAsync 即使返回完整开关表也会被整体拒绝，返回 false。之后新发起的请求及直接调用 ApplyRemotePayload 仍能显式替换开关。见 [Config_EmergencyStopInvalidatesFetch](../../Tools/DotNet/Tests/HCGF.Engine.Tests/InterleavingTests.cs)。
