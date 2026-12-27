# 验证体系、CI 门禁与 AI Agent 基准验收（Runbook）

> 唯一原则：**未通过机器自检闭环的改动禁止宣称“已完成”**；纯 `.NET` 测试不可冒充 Unity 真实场景闭环。

## 1. 全量离线验证入口（`./Tools/Scripts/verify_all.sh`）

`verify_all.sh` 按顺序执行 5 个零豁免阶段（100% 离线，零外部 NuGet 依赖）：

| 阶段 | 执行内容 | 拦截目标 |
| :---: | :--- | :--- |
| **[1/5]** | 使用 Unity 2022.3 内置 Roslyn 4.3.1 `csc.dll` 重建 `HCGF.Codegen.dll`（`-warnaserror`） | 防止源码与分析器二进制漂移 |
| **[2/5]** | 挂载 `HCGF.Codegen.dll` 逐个编译 `Kernel` / `Contracts` / `Runtime` / `ToolingCore` / 8 模块 / 5 商业化程序集 / `Online` / `Algorithms` / `Templates` / 4 适配器 + `Tools/DotNet/HCGF.BridgeCompileStubs/BridgeCompileStubs.cs` 桥接（`-warnaserror`） | 验证 `netstandard2.1` 兼容、触发 `HCGF001–HCGF014`、防 `#if HCGF_HAS_*` 桥接腐烂 |
| **[3/5]** | 运行 `Tools/DotNet/Tests/*` 全部纯 `.NET` 套件（`Kernel` / `Codegen` / `Runtime` / `Engine` / `Monetization` / `PlatformStudio` / `FitnessAndConsumers`） | L1–L4 业务逻辑、事务存档、商业状态机、工具链与适配度函数 |
| **[4/5]** | 运行 `HCGF.BaselineGate`（含 `--api-dir`）+ `HCGF.Cli`（`ownership` / `lock --verify` / `doctor` / `platform validate`） | 8 包拓扑、`.asmdef` 边界、反 Stub、GUID 冻结、公开 API 兼容、RTM 完整性、10 维体检 |
| **[5/5]** | `cd Server/hcgf-bff && go test -race -v ./...` | Go + Gin + SQLite BFF 鉴权、CAS、游客迁移、双协议 IAP 与并发竞态检测 |

**复核分析器一致性**。在干净检出中先用 Unity 2022.3.62f3 的编译器执行 `HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh`。阶段 1 会在临时目录编译，包中缺少 DLL、源码缺失或产物不一致时失败，保留原 DLL。直接运行默认命令会重建并更新有差异的文件，无法证明检出时的版本正确。确认没有待保留的本地修改后，用默认命令重建。生成器变动时将包内已跟踪的分析器与源码一起交付，保留原有 .meta。重新执行严格门禁和 Samples PlayMode，检查 Debug Lab → Boot 能列出选择的提供者。缺失 GetSelectedProviders 会阻止 Samples 编译，过时的发布检查还可能漏报 HCGF003。

阶段 1 按 C 区域设置排序源码并启用 Roslyn 确定性编译。在两个独立工作目录使用相同源码、Unity、编译器和引用运行全量验证，再用以下命令核对。若不同，先比较工具版本、源文件字节、引用及编译选项。不要跳过 DLL 指纹或手改验收清单。

```bash
dll=Packages/com.hcgf.framework/Tools/Analyzers/HCGF.Codegen.dll
cmp "$FIRST/$dll" "$SECOND/$dll"
```

## 2. 隔离 Unity EditMode / PlayMode 测试（`./Tools/Scripts/run_unity_tests.sh`）

- **严禁直接对正在被 Unity Editor 打开（存在 `Temp/UnityLockfile`）的主目录启动 Unity Batchmode**。
- macOS 同一 APFS 卷磁盘空间紧张时，可选 `HCGF_CLONE_PACKAGE_CACHE=1 ./Tools/Scripts/run_unity_tests.sh sample`。仅用写时复制预填充隔离工程的 UPM PackageCache，仍由 Unity 解析依赖。默认从空缓存验证。可按 sample、edit、play 分次执行以释放临时空间。
- `run_unity_tests.sh` 会通过 `rsync` 拷贝干净隔离副本到 `/tmp/hcgf-ultra-unity-test.XXXXXXXX` 后执行 Batchmode 测试并在退出时自动清理：

```bash
./Tools/Scripts/run_unity_tests.sh edit    # Host EditMode
./Tools/Scripts/run_unity_tests.sh play    # Host PlayMode (Boot.unity)
./Tools/Scripts/run_unity_tests.sh sample  # 独立旗舰工程 Samples/OrbitMergeFlagship PlayMode
./Tools/Scripts/run_unity_tests.sh all     # 全部执行（单阶段默认超时 300s，可设 UNITY_TEST_TIMEOUT_SEC）
```

标准 `sample` 和 `all` 会启动仅绑定回环地址的临时 Go BFF，核对两项独立的 PlayMode 结果。日志须包含 `Confirmed LocalGoBff_Session_Time_Save_Conflict_And_AccountIsolation` 和 `Confirmed LocalGoBff_OrderLab_ReceiptBinding_AndLostAck`。任一用例缺失、跳过或失败都会使脚本退出非零。手动复现见 [Order Lab](../../Samples/OrbitMergeFlagship/README.md#order-lab-验单与补单)。

## 3. 10 维 Project Doctor（`HCGF.Cli doctor`）

源码：`Packages/com.hcgf.framework/Tools/ToolingCore/Doctor/ProjectDoctorEngine.cs`

| # | 维度 | 检查重点 |
| :-: | :--- | :--- |
| 1 | `Architecture` | 程序集边界、非法引用、`OnGUI`/旁路、单配置源 |
| 2 | `ModuleDeps` | 模块依赖完整性与冲突检查 |
| 3 | `DI` | 组合根与生成装配一致性 |
| 4 | `SaveSchema` | 存档模型 Key/SchemaVersion 与 `hcgf-lock.json` 一致性 |
| 5 | `ConfigRef` | 配置导出漂移与跨表外键校验 |
| 6 | `AssetAddress` | `[HcgfWindow(Address = ...)]` 资产地址可达性 |
| 7 | `Platform` | 四端 Profile 完整性与小游戏 4MB/10MB/单线程约束 |
| 8 | `CommercialReadiness` | `--release` 模式下拦截 `DevelopmentSimulation` 提供者与未闭合商业配置 |
| 9 | `UIRegistration` | `[HcgfWindow]` 元数据与 UI 注册完整性 |
| 10 | `MemoryBudget` | 各端内存预算与资源包合规性 |

> 支持 `doctor --fix` 执行安全自动修复；发版及 CI（`.github/workflows/hcgf-ci.yml`）强制运行 `doctor --release`。

## 4. 冷启动 AI Agent 文档验收基准（替代传统新人测试）

每次框架升级或文档变更后，用**零历史上下文的新 Agent**跑通以下 3 项基准任务，出现任何找错文件、编造 API 或违反红线即回补 `AGENTS.md` / 配方 / Roslyn 规则：
1. **UI + 存档切片**：仅凭 `AGENTS.md` 与 `Docs/recipes/add-ui-feature.md`，新增一个带每日次数存档（`HotProgress`）、R3 Passive MVP 与单测的功能切片，要求 `verify_all.sh` 一次通过。
2. **激励广告接入**：仅凭 `Docs/recipes/add-ad-placement.md`，接入一个带隐私门控检查、冻结报价与幂等防重单测的激励视频点位，要求 0 引用第三方 SDK / 商业实现具体类。
3. **存档升级迁移**：仅凭 `Docs/recipes/migrate-save-schema.md`，给现有 `ISaveableModel` 加字段升版本并写 `ISaveMigrator` 与锁清单更新，要求 `lock --verify` 与迁移测试一次通过。

### 调试命令的作用域与发布检查

同组同名命令后注册者生效。面板退出时释放自己的 Register 返回值，旧句柄不能注销替代它的新命令。不同组可以重名，按组调用 `TryInvoke(group, label)`。无组的旧入口按列表顺序匹配首项。独立的 RuntimeSimulationFaultSource 不要连接全局诊断桥，销毁时只能解绑自己安装的回调。

PlatformStudio.Tests 使用非开发上下文执行 DebugModuleInstaller.Install，要求只装配 NullDebugCommandRegistry 和 NullSimulationFaultSource。另见 [Debug Lab](../../Samples/OrbitMergeFlagship/README.md) 的开关和时钟操作。发布验收仍需检查实际目标包无法执行命令或注入故障。
