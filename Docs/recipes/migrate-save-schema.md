# 配方：存档 Model 加字段与 Schema 版本迁移（`migrate-save-schema`）

先在 [Save Lab](../../Samples/Verification/OrbitMergeFlagship/README.md#save-lab-存档恢复)观察旧档升级和失败恢复。对照 [Record 和 AddStars](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/SaveLab.cs#L226)核对二进制字段顺序。实验使用隔离存储。发布前另用脱敏旧档验证实际账号和桶，保留回滚副本。

- **前置必读**：[Docs/modules/save-and-data.md](../modules/save-and-data.md) · [ADR-001](../architecture/adr/ADR-001-contracts-save-codec.md)
- **核心契约**：`Packages/com.hcgf.framework/Contracts/SaveContracts.cs`（`ISaveableModel`、`ISaveMigrator`、`SaveBinaryIO`、`SaveByteBufferWriter`）

## 生成式存档的兼容范围

对 `[HcgfSave]` 模型，同版本内只能在末尾追加更大序号的字段。已有字段的顺序和类型须保持不变。每个数组、列表、集合和字典最多 65,536 项。超限写入抛出 `ArgumentOutOfRangeException`。使用 `using` 管理批次，确保失败时释放并回滚。

**已发布无边界嵌套存档的项目需要迁移**。现在每个非空 `[HcgfSaveStruct]` 值都有独立标记和字节长度，包括集合元素。新格式可独立追加嵌套字段。旧格式无法辨认嵌套值的结尾，直接用新格式读会失败。升级生成器时，先备份旧档，递增所有受影响模型的 `Version`，按原字段布局解码。没有嵌套值的模型无须为此升级。

若该键没有注册任何 `ISaveMigrator`，可在模型内实现 `OnMigrate`。下例将 v1 的内联整数 `Stats.Level` 和紧随其后的 `Coins` 迁入 v2，新增的 `Stats.Extra` 保留默认值。

```csharp
partial void OnMigrate(int fromVersion, ref SaveReader reader, ref bool handled)
{
    if (fromVersion != 1 || !reader.TryReadInt32(out var level) ||
        !reader.TryReadInt32(out var coins) || !reader.IsEnd)
        return;

    Stats = new PlayerStats { Level = level };
    Coins = coins;
    handled = true;
}
```

只在读完并校验旧布局后设置 `handled = true`。成功时生成器调用 `OnAfterDeserialize(fromVersion)`，下一次提交写入当前版本。未处理、加载异常和降级均会中止加载。通过 `LoadForCurrentSession()` 加载真实旧帧，核对旧字段和外层余额，提交后再加载，确认迁移只执行一次。参见[生成器回归测试](../../Tools/DotNet/Tests/HCGF.Codegen.Tests/SaveCodecTests.cs)。

只要为该键注册过外部迁移器，就必须补全整条链，钩子不会补缺。手写模型和采用外部迁移链的项目按以下步骤操作。

## 外部迁移链涉及文件清单

- 修改：目标 `ISaveableModel` 所在 `.cs`（递增 `SchemaVersion`，更新 `Serialize`/`Deserialize`）
- 新增：对应版本的 `ISaveMigrator` 实现类（`FromVersion -> ToVersion`）
- 修改：`Assets/Game/Bootstrap/GameLifetimeScope.cs`（注册新 `ISaveMigrator`）
- 更新：`ProjectSettings/HCGF/hcgf-lock.json`（通过 `hcgf lock --generate` 自动刷新 `saveSchemas`）
- 新增：兼容性迁移单测（使用真实旧版本 V_old 字节流反序列化验证）

## 确定性步骤

1. **递增 `SchemaVersion`（严禁原地破坏旧二进制布局）**：
   - 在目标 `ISaveableModel` 中将 `SchemaVersion` 从 `N` 递增为 `N + 1`。
   - 更新 `Serialize(IBufferWriter<byte>)` 与 `Deserialize(ReadOnlySpan<byte>, int)`，仅使用 `SaveBinaryIO`（或零反射二进制编解码），**绝不修改 `SaveKey` 或更改所属 `SaveBucket`**。
2. **编写链式 `ISaveMigrator`**：
   - 实现 `ISaveMigrator`：
     - `SaveKey` 与 Model 完全一致；
     - `FromVersion => N`，`ToVersion => N + 1`（`ToVersion` 必须严格大于 `FromVersion`）；
     - `Migrate(ReadOnlySpan<byte> oldPayload)`：按 V_N 格式读取旧字段，为新字段填充确定性默认值，用 `SaveByteBufferWriter` + `SaveBinaryIO` 写出 V_(N+1) 字节数组返回。
   - **保留历史 Migrator**：已有 `v1 -> v2` 绝不删除，新增 `v2 -> v3`，由 `ShardedSaveService.MigratePayloadIfNeeded` 自动链式升级。
3. **在组合根注册 `ISaveMigrator`**：
   - 在 `GameLifetimeScope.Configure` 通过 `registrar.RegisterSingleton<MyModelV1ToV2Migrator, ISaveMigrator>()` 注册（注意 `IServiceRegistrar` 泛型顺序为 `<TImpl, TContract>`，确保 `ShardedSaveService` 构造函数可注入）。
4. **刷新受管锁清单（`hcgf-lock.json`）**：
   ```bash
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- lock --generate --project .
   dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- lock --verify --project .
   ```
5. **编写必过的反例与迁移兼容单测**：
   - 构造 V_N 旧版真实二进制帧写入 `ISaveBucketStore`，调用 `LoadForCurrentSession()`，断言：
     1. 旧字段无损保留、新字段为预期默认值；
     2. 缺少对应 `ISaveMigrator` 或试图降级（持久化版本 > 运行时版本）时按契约抛出明确异常；
     3. `ResetProgress(preserveCommercialLedger: true)` 行为未被破坏。

## 机器自检闭环（必须全绿）

```bash
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- lock --verify --project .
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release -- doctor --project .
./Tools/Scripts/verify_all.sh
```

## 人类验收交接（Human-in-the-Loop）

- 在上线前使用上一线上版本的真实本地 `.hcgf` 存档覆盖覆盖安装新包，验证冷启动无崩溃、玩家资产/权益零丢失。
