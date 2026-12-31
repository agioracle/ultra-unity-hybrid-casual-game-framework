# 配方：新增或修改配置表与本地化 Key（`add-config-table`）

- **前置必读**：[Docs/modules/resource-and-config.md](../modules/resource-and-config.md)
- **黄金样板**：`Samples/Verification/OrbitMergeFlagship/Sources/ConfigSource/JSON/` 与 `Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs`

以下命令从仓库根目录执行。`--project .` 指宿主，修改独立样本时将所有项目参数换成 `--project Samples/Verification/OrbitMergeFlagship`。先核实目标工程的配置源，宿主与样本不共用导出目录。

## 涉及文件清单

- 修改：`Sources/ConfigSource/JSON/{schema.json,tables/*.json,Localization/*.json}` **或** `Sources/ConfigSource/Luban/`（二者严格单选！）
- 自动生成（禁手改）：`Assets/Game/Core/Configs/Generated/*.g.cs`、`Assets/Game/Configs/{Tables,Localization}/`
- 修改：`Assets/Game/Bootstrap/GameLifetimeScope.cs`（注册新表的 `IConfigTableLoader`）

## 确定性步骤

开始前对同一工程执行 `dotnet run --project Tools/DotNet/HCGF.Cli -c Release -- lock --verify --project .`。若已有漂移，先定位来源，不要直接覆盖旧锁。

1. **确认当前项目的唯一配置源**：
   - 检查 `ProjectSettings/HCGF/game-profile.json` 中的 `configSource`（`none` / `json` / `luban`）与 `Sources/ConfigSource/` 目录，**严禁混放 `.json` 与 `.xlsx`**。
2. **修改配置源 Schema 与表数据**：
   - **JSON 源**：在 `Sources/ConfigSource/JSON/schema.json` 的 `tables` 数组中声明表结构：`"name"`（表名）、`"key"`（主键字段名）、`"fields"`（每项含 `"name"`、`"type"`：`int | long | float | bool | string`、`"group"`：`c | s | c,s`，以及可选跨表外键 `"ref": "<TargetTable>.<TargetField>"`）；在 `tables/<TableName>.json` 添加行数据。
   - **Luban 源**：按 `Sources/ConfigSource/Luban/luban.conf` 维护 Excel/Schema（由内置 `.NET 8.0` `Luban.dll` 导出，零 Python 依赖）。
   - **多语言本地化**：同步更新 `Localization/` 下**全部语言文件**，确保 Key 集合 100% 对齐（导表器执行大小写不敏感全语言校验）。
3. **执行纯 C# 导表与漂移校验**：
   ```bash
   # 导出客户端表 + 纯 POCO 代码
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- config export --target client --project .

   # 若有服务端投影字段（group 含 s），导出服务端数据
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- config export --target server --project .

   # 零漂移校验（CI 同款检查）
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- config check --project .
   ```
   `config check` 仅验证导出结果。新增表、修改字段或更名本地化键会新增或改动受管的 `.g.cs`。先用 `git status --short` 与 `git diff` 核对所有变更，包括未跟踪的新文件。确认只有预期的生成结果后，才对同一工程执行以下两步，再复核并提交锁的差异。仅改文案且生成代码未变时无需重新生成锁。

   ```bash
   dotnet run --project Tools/DotNet/HCGF.Cli -c Release -- lock --generate --project .
   dotnet run --project Tools/DotNet/HCGF.Cli -c Release -- lock --verify --project .
   ```

4. **在组合根注册新表加载器与外键验证**：
   - 内置资源参考 [BindConfig](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Editor/OrbitMergeSceneBuilder.cs#L245) 和 [组合根注册](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs#L344)。新增表时同时绑定导出的 `TextAsset`，传入读取委托、生成的 `ParseJson` 和所需的跨表校验。新增语言要更新绑定列表，按语言名调用 `LoadJsonInto`。
   - 首屏交互前等待 `IConfigService.LoadAllAsync(ct)`。样本在进入 Stage 0 前完成这一步。按地址或本地文件加载时，参考[加载入口与适用条件](../modules/resource-and-config.md#按数据来源选择加载入口)。
   - 重载前记录当前表。模拟缺失资源、无效数据和取消，核实旧表仍可读、语言未误切、活动租约归零。恢复有效资源，用新令牌重试。
5. **在业务代码中使用强类型表与 `LocalizationKeys`**：
   - 经 `IConfigService.Get<MyConfigTable>()` 读取；文案通过 `ILocalization.Get(LocalizationKeys.<key>)` 读取，严禁硬编码文案字符串。

## 机器自检闭环（必须全绿）

```bash
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- config check --project .
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- ownership --project .
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- lock --verify --project .
./Tools/Scripts/verify_all.sh
```

## 人类验收交接（Human-in-the-Loop）

- 新增 `.g.cs` 脚本后在 Unity Editor 触发一次 Asset Refresh，确保对应 `.g.cs.meta` 正确生成并随 PR 一起提交。
- 核对策划新增多语言文案在各语言 UI 面板下无超框/截断。
