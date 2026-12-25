# 资源、热更适配与配置管线契约（`Runtime/Assets` + `adapter.yooasset` + `Modules/Config`）

## 1. 职责与边界（Scope & Non-Goals）

- **管什么**：
  - 资源与场景加载抽象：`IAssetService`（返回 `AssetLease<T>` 租约）、`ISceneService`、`IPreloadService`、`AssetReleaseOnDestroy`、`LocalAssetService`（默认内置提供者 `hcgf.assets.local` / `hcgf.scenes.local`）。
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
  - 每次 `IAssetService.LoadAsync<T>(address, ct)` 返回可 `Dispose()` 的 `AssetLease<T>`。
  - **谁申请谁释放**：窗口内资产绑定到 `WindowScope`（`BindDisposable`）；挂载在场景物体上的资产绑定到 `AssetReleaseOnDestroy`；切场景或收到低内存告警时调用 `IAssetService.UnloadUnusedAsync(ct)`。

## 3. 黄金样板指针与单一配置源规则

- **活代码样板**：
  - 配置源：`Samples/OrbitMergeFlagship/Sources/ConfigSource/JSON/{schema.json,tables/*.json,Localization/*.json}`
  - 导出的纯 POCO 代码：`Samples/OrbitMergeFlagship/Assets/Game/Core/Configs/Generated/*.g.cs`
  - 运行时装载与引用校验：`Samples/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs`（`JsonConfigTableLoader<T>.FromFile(..., ValidateReferences)`）与 `OrbitMergeBootEntry`（`LocalizationJsonLoader.LoadDirectoryInto`）。
- **单一配置源铁律（`HCGF.BaselineGate` + `ConfigPipelineEngine` 双重拦截）**：
  - 宿主工程 `Sources/ConfigSource/` 下只允许存在以下三态之一：空（`None`）、仅 `JSON/schema.json`、或仅 `Luban/luban.conf`；混放 `.json` 与 `.xlsx` 直接失败。
  - 两套建项模板与内置 `.NET 8.0` `Luban.dll` 收纳于 `Tools/Templates/ConfigSource/{JSON,Luban}/`。
- **导表校验能力（零 Python，纯 C#）**：
  - 强类型列检查（`int | long | float | bool | string`）、主键唯一性、跨表外键引用校验（`RefTable.RefField`）、多语言 Key 大小写不敏感全语言对齐、客户端/服务端字段投影（`c | s | c,s`）、以及 `--check` 零漂移校验。

## 4. 生命周期与热更/性能契约

- **配置加载时机**：必须在 `Stage0_Blocking` 完成 `IConfigService.LoadAllAsync(ct)`，再开放首屏交互。
- **A/B 实验一致性**：`ExperimentSaveModel`（Key `hcgf.config.experiments`，存于 `SaveBucket.HotProgress`）跨重启持久化分组与首次曝光记录；`FiveLayerRemoteConfigService` 拒绝 `NaN`/`Infinity` 浮点与空白 Key，数值超界安全回退到低层级默认值。
- **IL2CPP / 热更安全**：所有生成配置类均为纯 C# POCO + 零反射静态解析器（`ConfigJsonReader.g.cs`），对 IL2CPP High Stripping 与 HybridCLR 零反射安全；新增热更泛型或值类型须在 AOT 侧维持引用并检查裁剪清单。

## 5. 严禁事项（Anti-Patterns）

- ❌ 在业务代码里调用 `Resources.Load` 或裸写 `Addressables`/`YooAsset` API → ✅ 一律注入 `IAssetService` 并管理 `AssetLease<T>` 释放。
- ❌ 手动修改 `Assets/Game/Core/Configs/Generated/*.g.cs` → ✅ 修改 `Sources/ConfigSource/` 后运行 `hcgf config export`。
- ❌ 在 `Sources/ConfigSource/` 同时保留 JSON 与 Luban 配置源 → ✅ 单项目严格单源。
- ❌ 业务层硬编码本地化文案字符串 → ✅ 统一使用生成的 `LocalizationKeys.*` 常量 + `ILocalizationService.Get(...)`。

## 6. 排错速查

| 现象 / 报错 | 根因 | 确定性修复 |
| :--- | :--- | :--- |
| `Single-ConfigSource violation` | `Sources/ConfigSource/` 同时存在 JSON 与 Luban 源 | 删除未使用的配置源目录，仅保留当前生效的单一配置源 |
| `hcgf config check` 失败 | 修改了配置表源数据但未重新导出，或手改了 `.g.cs` | 执行 `hcgf config export --project .` 重新生成并提交 |
| `Doctor [AssetAddress]` 报错 | `[HcgfWindow(Address = ...)]` 指向了不存在的资产地址 | 核对资产路径并在 `IAssetService` 对应目录/分组中补齐资源 |
| `YooAssetBridge` 未参与编译 | 项目未安装 YooAsset 或未定义 `HCGF_HAS_YOOASSET` | 通过 `Manage Modules` 启用 YooAsset 适配器并确认 Scripting Define |
