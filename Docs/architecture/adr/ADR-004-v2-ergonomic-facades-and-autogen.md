# ADR-004：HCGF v2 极简领域门面（L0 Facades）、`[HcgfSave]` 源码生成与零手改自动装配

- **状态**：Accepted（已生效，由 `Docs/baselines/api-surface-v2.json` 与 `HCGF.BaselineGate` 守护）
- **关联源码**：`Packages/com.hcgf.framework/Contracts/GameSaveContracts.cs`、`Tools/DotNet/HCGF.Codegen/HcgfSaveModelGenerator.cs`、`HcgfAssemblyManifestGenerator.cs`、`HcgfBootstrapGenerator.cs`、`Packages/com.hcgf.framework/Runtime/Bootstrap/HcgfGameScope.cs`、`Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/StageUpgradeEngine.cs`

## 决策

1. **全领域语义纯净的 v2 短名契约体系与命名铁律**：
   - **业务层契约（无 `Service` 后缀的完整领域名词，0 空壳继承、0 双轨并存）**：
     - 聚合降维门面：`IGameSave`、`IWallet`、`IAds`、`IStore`、`IUI`、`IConfig`（静态表 + 远程配置 + AB 实验）、`ICloud`（云存档 + 游客迁移）；
     - 语义独立单接口：`ILocalization`（不与 `IConfig` 混杂）、`IAudio`、`IHaptics`（不与 `IPlatform` 混杂）、`IAssets`、`IScenes`（不与 `IAssets` 混杂）、`IPlatform`（仅含四端通用能力）、`IPrivacy`、`IAnalytics`、`IClock`、`ITimer`；
   - **底层扩展点（带明确职责后缀，仅框架内部与适配器包实现）**：`*Provider`、`*Channel`、`*Gateway`、`*Store`、`*Transport`、`*Sink`、`*Driver`；
   - 20% 专家能力保留并通过 `.Advanced` 或独立契约接口按需暴露，零能力降级。
2. **Roslyn 编译期零 GC 存档编解码（`[HcgfSave]` / `[HcgfSaveStruct]` / `[SaveField]`）与分级刷盘**：
   - `HcgfSaveModelGenerator` 遵循 ADR-001，生成 `ISelfMigratingSaveModel`（继承 `ISaveableModel`）和 `[Preserve]`，配合 `HCGF015–HCGF017` 诊断。基础类型、枚举、数组、`List<T>`、`HashSet<T>`、`Dictionary<K,V>` 与嵌套 `[HcgfSaveStruct]` 均可作为追加字段。每个集合读写上限均为 65,536 项。
   - 每个非空嵌套值写入 8 字节标记 `HCGFNST1` 和 4 字节小端正文长度。读取只访问本段。框架的 `SaveByteBufferWriter` 原位回填长度，其他 `IBufferWriter<byte>` 写含嵌套值的模型时使用临时缓冲。旧无边界格式需要显式升级。没有为该键注册外部迁移器时，加载器才允许模型通过 `OnMigrate` 完成升级。详见[迁移步骤](../../recipes/migrate-save-schema.md)。
   - `IGameSave` / `ShardedSaveService` 支持 `SaveFlushMode.Immediate` 与 `SaveFlushMode.Coalesced` 分级刷盘（高频玩法合并写盘，`AppPause`/`AppQuit`/`Shutdown` 与定时窗口自动落盘，`CommercialLedger` 强制立即落盘）；`IAds` 与 `IStore` 绑定 `LifecycleScopeRegistry.TransactionScope`，关窗绝不中断商业履约。
3. **约定驱动 0 手改自动装配 + `HcgfGameScope`**：
   - 扩展 Stage A/B Roslyn 生成器自动发现 `[HcgfSave]`、`[HcgfFeature]` 与 `[HcgfWindow]`（默认约定地址 `"ui/<presenter>"`），编译期直接生成零反射构造工厂与 `WindowFactoryRegistration`，业务新增 Feature 无需手改 `GameScope`；
   - 通用 3 阶段启动编排下沉至 `HcgfBootCoordinator` + `HcgfGameScope`（自动应用 `AppRuntimeSettings`、绑定 `ApplicationLifecycleBridge` 与 `IMemoryPressureService`，并接入 `INetworkStatus` 真实联网状态）。
4. **UI 2 文件极简默认与 Studio 全闭环自动化**：
   - 合并 `WindowPresenterBase` 与 `ReactivePresenterBase` 为统一 `WindowPresenter<TView, TArgs>` / `WindowPresenter<TView>`（内置按按钮粒度防重入的 `BindClick` / `BindClickAsync` / `BindCommercialClickAsync` 与 R3 自动释放，自动继承 `[HcgfWindow]` 描述符），`IUI` 补充 `CloseAsync<TPresenter>` 接通 `IViewTransition.HideAsync`；
   - `Prototype` 预设默认包含 `hcgf.economy`（`IWallet`），确保 `Prototype → IAA → Hybrid` 阶段升级零业务重写；通过 `StageUpgradeEngine`、`StudioPostCompileHook` 与 `SaveBucketInspector`（Studio `Save Inspector` 页签 + `hcgf save inspect` CLI）打通开发调试全闭环。
5. **教学样板与框架 QA 回归测试彻底拆分**：
   - `Samples/Starters/{01_Prototype, 02_IAA, 03_Hybrid}` 作为人类与 AI Agent 的极简权威教科书；
   - `Samples/Verification/OrbitMergeFlagship` 专责框架内部极限故障注入、并发竞态与全量回归测试。

## 禁止回退事项

- ❌ 严禁在业务示例中手写 `SaveBinaryIO` 或手改 `GameScope` 注册常规 Feature/Window。
- ❌ 严禁向 `Samples/Starters/` 混入故障注入 `*Lab` 代码。
- ❌ 严禁为追求表面简洁而引入运行期反射或全局静态服务定位器。
