# ADR-001：契约层 `ISaveableModel` 采用标准字节缓冲抽象（解耦外部序列化库）

- **状态**：Accepted（已生效，由 `HCGF.BaselineGate` 冻结 API 基线守护）
- **关联源码**：`Packages/com.hcgf.framework/Contracts/SaveContracts.cs`

## 决策

1. `HCGF.Contracts` 强制 `noEngineReferences: true`，仅依赖 `HCGF.Kernel` 与 `UniTask`，**零 `UnityEngine`、零 `VContainer`、零 `MemoryPack`/`Newtonsoft.Json` 依赖**。
2. `ISaveableModel` 使用 `.NET Standard 2.1` 标准 `System.Buffers.IBufferWriter<byte>` 与 `ReadOnlySpan<byte>`：
   - `SaveKey`、`SchemaVersion`、`Bucket`、`ResetToDefault()`、`Serialize(IBufferWriter<byte>)`、`Deserialize(ReadOnlySpan<byte>, int)`。
3. 契约层配套提供零反射、IL2CPP 安全的 `SaveBinaryIO` 与 `SaveByteBufferWriter`，任何模块和外部 UPM 包无需引入额外序列化库即可实现零 GC 二进制存档，也可在各自实现层按需接入外部编解码器。

## 禁止回退事项（防 AI 误重构）

- ❌ 严禁在 `HCGF.Contracts` 引入 `Newtonsoft.Json`、`MemoryPack` 或 `UnityEngine.JsonUtility`。
- ❌ 严禁破坏 `Docs/baselines/api-surface-v1.json` 中已冻结的 `ISaveableModel` / `ISaveMigrator` / `SaveBinaryIO` 签名。
