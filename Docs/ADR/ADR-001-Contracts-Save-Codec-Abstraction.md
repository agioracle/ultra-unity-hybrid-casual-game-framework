# ADR-001：契约层 `ISaveableModel` 采用标准字节缓冲抽象（解耦 `MemoryPack`）

- **状态**：已采纳（Accepted）
- **日期**：2026-12-24
- **关联文档**：[DIRECTORY_STRUCTURE.md](../DIRECTORY_STRUCTURE.md)、[RTM_IDEAL_FRAMEWORK.md](../RTM_IDEAL_FRAMEWORK.md)

## 背景

`HCGF.Contracts` 是整个生态被引用最广的极薄契约程序集。若在契约层直接强依赖 `MemoryPack` 或 `Newtonsoft.Json`，会导致所有纯 C# 套件与第三方模块被迫绑定特定序列化库及其源生成器，增加编译与包体负担。

## 决策

1. `HCGF.Contracts` 强制 `noEngineReferences: true`，仅依赖 `HCGF.Kernel` 与 `UniTask`，**零 `UnityEngine`、零 `VContainer`、零具体序列化库依赖**。
2. `ISaveableModel` 使用 `.NET Standard 2.1` 标准 `System.Buffers.IBufferWriter<byte>` 与 `ReadOnlySpan<byte>` 表达零分配二进制编解码：
   ```csharp
   public interface ISaveableModel
   {
       string SaveKey { get; }
       int SchemaVersion { get; }
       SaveBucket Bucket { get; }
       void Serialize(IBufferWriter<byte> writer);
       void Deserialize(ReadOnlySpan<byte> data, int schemaVersion);
   }
   ```
3. 各模块既可使用轻量无分配 `BinaryPrimitives` 编解码，也可在运行时按需选用 `MemoryPack` 等外部序列化基类，互不锁死。

## 后果与权衡

- **收益**：`HCGF.Contracts` 依赖面极小、长期稳定、纯 `.NET` 秒级编译，天然兼容外部第三方 UPM 模块（场景 D）。
- **代价**：不引入外部序列化库的小型 Model 需使用简洁的 `SaveBinaryIO` 读写辅助（零反射、IL2CPP 友好、零 GC）。
