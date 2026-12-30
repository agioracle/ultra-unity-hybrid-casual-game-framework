# 验证体系、CI 门禁与 AI Agent 基准验收（Runbook）

> 唯一原则：**未通过机器自检闭环的改动禁止宣称“已完成”**；纯 `.NET` 测试不可冒充 Unity 真实场景闭环。

## 1. 全量离线验证入口（`./Tools/Scripts/verify_all.sh`）

从仓库根目录执行。准备 Unity 2022.3.62f3、.NET 9 SDK、Go 工具链及模块缓存。Unity 安装目录不同可设置 `UNITY_CONTENTS`。首次还原、Go 模块或工具链下载可能需要联网。Go 版本以 [go.mod](../../Server/hcgf-bff/go.mod) 为准。核对[脚本](../../Tools/Scripts/verify_all.sh)五阶段的实际输出，跳过的检查不算通过。

| 阶段 | 执行内容 | 拦截目标 |
| :---: | :--- | :--- |
| **[1/5]** | 使用 Unity 2022.3 内置 Roslyn 4.3.1 `csc.dll` 重建 `HCGF.Codegen.dll`（`-warnaserror`） | 防止源码与分析器二进制漂移 |
| **[2/5]** | 挂载 `HCGF.Codegen.dll` 逐个编译 `Kernel` / `Contracts` / `Runtime` / `ToolingCore` / 8 模块 / 5 商业化程序集 / `Online` / `Algorithms` / `Templates` / 4 适配器 + `Tools/DotNet/HCGF.BridgeCompileStubs/BridgeCompileStubs.cs` 桥接（`-warnaserror`） | 验证 `netstandard2.1` 兼容、触发 `HCGF001–HCGF014`、防 `#if HCGF_HAS_*` 桥接腐烂 |
| **[3/5]** | 运行 `Tools/DotNet/Tests/*` 全部纯 `.NET` 套件及 [Pulse 独立消费工程](../../Samples/Verification/OrbitMergeFlagship/Verification/Pulse/README.md) | L1–L4 业务逻辑、事务存档、商业状态机、工具链与适配度函数。与 CI 同步验证 Pulse 脱离 Unity 后的编译、重试、胜负和触感请求 |
| **[4/5]** | 运行 `HCGF.BaselineGate`（含 `--api-dir`）+ `HCGF.Cli`（`ownership` / `lock --verify` / `doctor` / `platform validate`） | 8 包拓扑、`.asmdef` 边界、反 Stub、GUID 冻结、公开 API 兼容、RTM 完整性、10 维体检 |
| **[5/5]** | `cd Server/hcgf-bff && go test -race -v ./...` | Go + Gin + SQLite BFF 鉴权、CAS、游客迁移、双协议 IAP 与并发竞态检测 |

**复核分析器一致性**。在干净检出中先用 Unity 2022.3.62f3 的编译器执行 `HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh`。阶段 1 会在临时目录编译，包中缺少 DLL、源码缺失或产物不一致时失败，保留原 DLL。直接运行默认命令会重建并更新有差异的文件，无法证明检出时的版本正确。确认没有待保留的本地修改后，用默认命令重建。生成器变动时将包内已跟踪的分析器与源码一起交付，保留原有 .meta。重新执行严格门禁和 Samples PlayMode，检查 Debug Lab → Boot 能列出选择的提供者。缺失 GetSelectedProviders 会阻止 Samples 编译，过时的发布检查还可能漏报 HCGF003。

阶段 1 按 C 区域设置排序源码并启用 Roslyn 确定性编译。在两个独立工作目录使用相同源码、Unity、编译器和引用运行全量验证，再用以下命令核对。若不同，先比较工具版本、源文件字节、引用及编译选项。不要跳过 DLL 指纹或手改验收清单。

```bash
dll=Packages/com.hcgf.framework/Tools/Analyzers/HCGF.Codegen.dll
cmp "$FIRST/$dll" "$SECOND/$dll"
```

### 宿主和独立样本的检查范围

[CI 两个作业](../../.github/workflows/hcgf-ci.yml)都从 go.mod 选择工具链，[后端模块](../../Server/hcgf-bff/go.mod)声明 Go 1.26.0 和 toolchain go1.26.12。允许自动切换工具链的环境可能发生下载。离线执行前在 `Server/hcgf-bff` 目录核实 `go version` 和依赖缓存。远端 CI 结果与本地测试分别记录。

Ubuntu 作业安装 .NET 8 和 9，并从 NuGet 下载 Microsoft.Net.Compilers.Toolset 4.3.1。工作流先校验固定的 SHA-256，再提取两个 Roslyn 程序集，通过 `UnityRoslynDir` 传给 MSBuild。下载失败或摘要不符时停止。此步骤只为 CI 准备编译引用，Unity 隔离测试和包内分析器重建仍由本机脚本执行。

Ubuntu 的 .NET 作业先在 `Server/hcgf-bff` 编译 `./cmd/hcgf-bff`，预热当前作业的 Go 构建缓存。回环测试仍通过 `go run` 启动真实服务，健康检查保留 25 秒时限。独立 Go 作业的 `-race` 构建不能替代此步骤。Linux 区分大小写，导表测试使用模板中的 `JSON/Localization/zh-CN.json`。

第 4 阶段对宿主和独立样本运行普通 Doctor、归属和平台检查，检查宿主已有锁、样本锁及样本导表。Release Doctor 单独执行。[CI 工作流](../../.github/workflows/hcgf-ci.yml)要求根工程 Release Doctor 成功，并对独立样本依次执行 `ownership`、`lock --verify`、`config check`、`doctor`、`platform validate`。随后样本 `doctor --release` 必须返回 1，且仅报告广告和支付两个模拟提供者的 CommercialReadiness 错误。意外放行、漏报或多出错误都导致作业失败。预期的拒绝项见[排错说明](troubleshooting.md#独立样本与本机服务)。

本地全量脚本和 Ubuntu CI 都通过 [check_v2_regressions.sh](../../Tools/Scripts/check_v2_regressions.sh) 核对必跑用例的通过记录。即使套件退出码为 0，缺少注册也会失败。`Starters_CompileUnityFeatures` 用 Roslyn 及桥接替身定义 `UNITY_5_3_OR_NEWER`，分别编译三份教学样板的 Core 和 Features。Unity 容器装配、屏幕点击和真实退场等待由下面的独立 PlayMode 工程验证。

## 2. 隔离 Unity EditMode / PlayMode 测试（`./Tools/Scripts/run_unity_tests.sh`）

- **严禁直接对正在被 Unity Editor 打开（存在 `Temp/UnityLockfile`）的主目录启动 Unity Batchmode**。
- macOS 同一 APFS 卷磁盘空间紧张时，可选 `HCGF_CLONE_PACKAGE_CACHE=1 ./Tools/Scripts/run_unity_tests.sh sample`。仅用写时复制预填充隔离工程的 UPM PackageCache，仍由 Unity 解析依赖。默认从空缓存验证。可按 sample、edit、play 分次执行以释放临时空间。
- `run_unity_tests.sh` 用 rsync 复制工作树并排除 Library、Temp 等本地目录。未提交的源码也会进入副本。要验证指定提交，请先核实检出版本与工作区。脚本默认使用 macOS Unity Hub 安装路径，其他路径设置 `UNITY_BIN`。副本位于 `/tmp/hcgf-ultra-unity-test.XXXXXXXX`，正常退出时清理，需留证时先保存命令输出。

```bash
./Tools/Scripts/run_unity_tests.sh edit    # Host EditMode
./Tools/Scripts/run_unity_tests.sh play    # Host PlayMode (Boot.unity)
./Tools/Scripts/run_unity_tests.sh starter # Prototype 首屏、按钮交互及退场期间重开
./Tools/Scripts/run_unity_tests.sh sample  # 独立旗舰工程 Samples/Verification/OrbitMergeFlagship PlayMode
./Tools/Scripts/run_unity_tests.sh all     # 全部执行（单阶段默认超时 300s，可设 UNITY_TEST_TIMEOUT_SEC）
```

`all` 包含 `starter`。脚本为 Prototype 建立独立工程，避免与宿主的同名程序集冲突。测试要求 `GameScopeOpensPlayableTapForge`、`ReopenWaitsForHideCompletion` 和 `FactoryViewSkipsPrefabLoad` 均通过。可设置 `HCGF_TEST_RESULTS_DIR` 指向工程外目录，在清理前保存每阶段的 NUnit XML。

标准 `sample` 和 `all` 在运行 SampleFlagship 时启动回环 Go 服务，使用独立的临时 SQLite 文件。准备好 go、curl、sqlite3 和 rsync。按[脚本断言](../../Tools/Scripts/run_unity_tests.sh)核对七项 `LocalGoBff_*` 用例，覆盖迁移订单冲突、旧游客交易、会话存储中断、校时与账号隔离、验单确认丢失、配置重试和档案冲突。另有玩法、棋盘恢复及数据库检查。

随后用三个 Unity 进程验证发奖恢复。按“奖励操作数、宝石余额、会话数”依次检查 `GrantStart` 为 `1/7/1`、`GrantResume` 和 `GrantDone` 均为 `1/7/2`。XML 通过还需进程正常退出。可选的 [YooAsset 远程模式](../../Samples/Verification/OrbitMergeFlagship/README.md#trail-切换到-yooasset)追加 `TrailWarm` 和 `TrailRepair`。检查末行 `ALL ISOLATED UNITY TESTS PASSED` 和脚本退出码。双端开发者工具需[另外导出与联调](../../Samples/Verification/OrbitMergeFlagship/README.md#连接本机-go-bff)。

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

## 4. 文档与开发接入复核

修改示例后，从开发指南定位组合根和调用点，核对当前分支中的类型、参数、资源来源、编译条件和失败处理。命令要注明执行目录和目标工程。检查链接时同时核对定位行的声明与示例含义。更新验证结论时记录提交、环境和可复查的输出，保留旧版失败及复验范围。纯文档校对不增加运行验证次数。

### 冷启动 AI Agent 文档验收基准

每次框架升级或文档变更后，用**零历史上下文的新 Agent**跑通以下 3 项基准任务，出现任何找错文件、编造 API 或违反红线即回补 `AGENTS.md` / 配方 / Roslyn 规则：
1. **UI + 存档切片**：仅凭 `AGENTS.md` 与 `Docs/recipes/add-ui-feature.md`，新增一个带每日次数存档（`HotProgress`）、R3 Passive MVP 与单测的功能切片，要求 `verify_all.sh` 一次通过。
2. **激励广告接入**：仅凭 `Docs/recipes/add-ad-placement.md`，接入一个带隐私门控检查、冻结报价与幂等防重单测的激励视频点位，要求 0 引用第三方 SDK / 商业实现具体类。
3. **存档升级迁移**：仅凭 `Docs/recipes/migrate-save-schema.md`，给现有 `ISaveableModel` 加字段升版本并写 `ISaveMigrator` 与锁清单更新，要求 `lock --verify` 与迁移测试一次通过。

### 调试命令的作用域与发布检查

同组同名命令后注册者生效。面板退出时释放自己的 Register 返回值，旧句柄不能注销替代它的新命令。不同组可以重名，按组调用 `TryInvoke(group, label)`。无组的旧入口按列表顺序匹配首项。独立的 RuntimeSimulationFaultSource 不要连接全局诊断桥，销毁时只能解绑自己安装的回调。

PlatformStudio.Tests 使用非开发上下文执行 DebugModuleInstaller.Install，要求只装配 NullDebugCommandRegistry 和 NullSimulationFaultSource。另见 [Debug Lab](../../Samples/Verification/OrbitMergeFlagship/README.md) 的开关和时钟操作。发布验收仍需检查实际目标包无法执行命令或注入故障。

### 三端副本的 Unity 元数据

`ORBIT_EVIDENCE_DIR` 模式下，[基线工具](../../Tools/Verification/orbit-baseline.cjs) 在 finish 和 compare 两处拒绝已存在的样本与框架 `.meta` 文件被修改或删除，包括仅导入设置变化。新 SDK 文件产生的新元数据允许出现，仍需人工核对 changedFiles。若失败，请在源工程确认导入设置及 GUID 后重新制作副本，不要直接改证据。运行 `node --test Tools/Verification/orbit-baseline.test.cjs` 检查两类路径。

## 性能复测

在仓库根目录串行运行，避免同时导入 Unity 工程或执行 IL2CPP 构建。日志保存在独立临时目录。请使用本机已安装 SDK 的绝对路径替换两个环境变量。

```bash
set -eo pipefail
out=$(mktemp -d)
echo "$out"
HCGF_CHECK_PACKAGED_ANALYZER=1 ./Tools/Scripts/verify_all.sh 2>&1 | tee "$out/verify.log"
./Tools/Scripts/run_unity_tests.sh all 2>&1 | tee "$out/unity.log"
node Tools/Verification/orbit-perf.cjs "$out/verify.log" "$out/unity.log"
# 可选，导出两个带探针的开发包
ORBIT_PERF=1 ./Tools/Scripts/export_sample_wechat.sh "$WX_UNITYPACKAGE" 2>&1 | tee "$out/wx.log"
ORBIT_PERF=1 ./Tools/Scripts/export_sample_douyin.sh "$TT_SDK_DIR" 2>&1 | tee "$out/tt.log"
node Tools/Verification/orbit-perf.cjs "$out/verify.log" "$out/unity.log" "$out/wx.log" "$out/tt.log"
```

- 日常定位可单跑 `./Tools/Scripts/run_unity_tests.sh perf`。检查校准、空闲 Tick、收件箱、注册和 20 轮 Trail。该命令只运行三个测试。
- 专用磁盘环境使用 `HCGF_STRICT_PERF=1 ./Tools/Scripts/verify_all.sh`，HotProgress P95 必须小于 5 ms。共享执行机低于 25 ms 才通过，达到 5 ms 时仍输出超标提示。对比同盘 4 KiB 强制落盘写入，不能从两个分位数相减推导业务耗时。
- 微信复验时先核对导入目录、项目名和构建哈希。工具可能自动恢复上次打开的工程。已有游戏画面不能证明本轮探针执行。可直接导入带探针的独立副本，无需打开 CLI 服务端口。记录项目名、采集方式和完整浮层读数。若显示 `Probe failed`，保留具体错误。
- 汇总器校验测试完成标志、指标存在性、主目录大小和两份分包匹配记录。还须在两个开发者工具中分别导入导出工程，确认平台、HUD、`Inbox 100/100`、`Host 105/105` 和 `Labs 1/0/0`，保存 P95/P99 与异常日志。Labs 依次显示组合根成功创建的实验对象数、宿主用例访问过的入口数、订单实验会话是否活动（1 表示活动）。启动补单需要 Order Lab 对象。探针先调用 100 次消息命令并检查提示变化、棋盘复用、实验对象和 HotProgress 序号。运行期间不要操作界面。宿主存档探针写独立随机账号并在结束时请求删除，普通导出不注入。正式平台包体、真机峰值内存和冷启动另验。
