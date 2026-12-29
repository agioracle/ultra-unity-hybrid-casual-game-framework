# 配方：模块启停、提供者切换、四端同步与框架升级（`manage-modules-and-platforms`）

- **前置必读**：[Docs/architecture/boundaries-and-asmdef.md](../architecture/boundaries-and-asmdef.md) · [Docs/modules/platform-matrix.md](../modules/platform-matrix.md)
- **核心工具**：单一源码纯 C# CLI `Tools/DotNet/HCGF.Cli`（与 Unity `HCGF Studio -> Manage Modules / Platform Manager / Upgrade` 100% 同源）

## 常用 CLI 缩写

下文命令中 `<HCGF_CLI>` 代表：
```bash
dotnet run --project Tools/DotNet/HCGF.Cli/HCGF.Cli.csproj -c Release --
```

## 1. 模块安装 / 切换提供者 / 安全停用 / 卸载（带预览令牌事务保护）

所有模块变更均遵循 **先 Plan 拿 `PreviewToken` → 再带 `--apply-token` 事务落地**，失败自动回滚或通过 `recover` 恢复：

```bash
# 查看已发现模块、当前状态与全部 Provider（含第三方外部包可用 --extra-root）
<HCGF_CLI> modules list --project .

# 1) 预览安装模块（打印依赖链、变更文件与 [PREVIEW TOKEN]）
<HCGF_CLI> modules install hcgf.monetization.ads --project .
# 确认无 [BLOCK] 后带令牌提交
<HCGF_CLI> modules install hcgf.monetization.ads --apply-token <TOKEN> --project .

# 2) 解决 HCGF004 多提供者歧义或切换至生产提供者
<HCGF_CLI> modules switch-provider IAssets hcgf.assets.yooasset --project .
<HCGF_CLI> modules switch-provider IAssets hcgf.assets.yooasset --apply-token <TOKEN> --project .

# 3) 安全停用模块（保留存档 UnknownRecords，不破坏老玩家数据）
<HCGF_CLI> modules deactivate hcgf.monetization.ads --apply-token <TOKEN> --project .

# 4) 彻底卸载带存档数据的模块（必须显式确认数据影响）
<HCGF_CLI> modules remove <moduleId> --confirm-data-impact --apply-token <TOKEN> --project .

# 5) 事务中断恢复
<HCGF_CLI> modules recover --project .
```

### 区分资源提供者和场景提供者

上面的 `IAssets` 命令只选择资源提供者。若场景也由 YooAsset 管理，还要安装兼容 SDK、启用桥程序集并单独选择 `IScenes` 的 `hcgf.scenes.yooasset`。每个操作使用各自最新的预览令牌。先在副本按 [Trail 示例](../../Samples/Verification/OrbitMergeFlagship/README.md#trail-切换到-yooasset)区分本地默认、Editor 开关与双提供者装配。不要将 Editor 专项补丁当成 Player 配置。

### 在独立小游戏工程切换平台桥

先在各自隔离副本中安装平台 SDK，启用对应 Bridge，确认 WebGL 目标和渠道宏。用上面的预览与应用流程逐项切换[样本所列契约](../../Samples/Verification/OrbitMergeFlagship/Validation.md#发布组合根复验)。例如微信使用 `modules switch-provider IPlatform hcgf.platform.wechat`。

当提供者声明 `Platforms = HcgfPlatforms.WeChatMiniGame` 或 `HcgfPlatforms.DouyinMiniGame` 时，预览的 `WHEN` 行应包含 `!UNITY_EDITOR` 和对应小游戏宏。这个条件也参与预览令牌计算。Unity 在编译 Editor 时可能同时定义小游戏宏，无条件选择会触发 HCGF005。旧工程请用新版 CLI 对每个旧选择重新预览并应用。重复选择同一契约会替换先前的工具选择。组合掩码或其他写法不在本规则覆盖范围内。

切换后重新运行 `doctor --release` 和[非开发 Player 脚本预检](../../Samples/Verification/OrbitMergeFlagship/README.md#小游戏非开发脚本预检)。CLI 与 Studio 的静态 Doctor 按 `game-platforms.json` 各目标分别检查商业提供者。仅切换平台服务或引用桥程序集不能证明 SDK 可编译。缺少目标上的生产实现、存在歧义、选择条件无法解析或桥有未确认的 defineConstraints 时，普通 Doctor 警告，Release Doctor 报错。当前 Unity 工程的构建预处理会针对活动目标读取 Player 中 Game.Bootstrap 的实际程序集引用。WebGL 必须能从编译符号区分微信与抖音，否则回退到静态检查。请保留静态未确认项并逐端核对 Player 编译和运行结果，不要手改生成文件或放宽编译诊断。

锁中的 `selectedProviders` 按声明顺序保存 `契约 = 提供者 @ 优先级 条件`，包含同一契约的所有分支。例如切换微信存储后，Editor、原生的文件存储与微信的条件选择同时出现。列表只记录 CompositionSelection.g.cs 中的显式声明，不推导自动装配结果。实际生效项以各目标 Roslyn 生成的 `GetSelectedProviders()` 为准。Studio 的 Manage Modules 同样列出条件和优先级。对照核实锁差异后再提交，条件和优先级变更可由 `lock --verify` 检出。

## 2. 接入外部第三方 UPM 模块（场景 D，平权协议）

- 首次安装时向预览和应用传入相同的 `--extra-root`。安装成功后，事务在 `game-profile.json` 的 `localModulePackages` 记录非官方本地包名，路径由 `Packages/manifest.json` 的 `file:` 依赖提供。普通扫描不需要继续传入临时根，也不会遍历无关的外部目录。
- 去掉 `--extra-root` 执行 `modules list`，确认模块 Registered。检查锁里的模块、依赖边和存档键版本并执行 `lock --verify`。缺少目录或包名不匹配会失败。停用仍保留本地包来源，卸载最后一个活动模块且移除依赖时同步清理来源。
- 外部 UPM 包（参考夹具 `Tools/Verification/ExternalFixtures/com.acme.hcgf.battlepass`）只需在程序集顶部声明 `[assembly: HcgfModuleAssembly]` 并在模块类上标注 `[HcgfModule]` / `[HcgfRequiresCapability]` / `[HcgfProvidesCapability]`，无需任何 JSON 清单即可被 `modules list --extra-root <dir>` 与 Roslyn 装配自动发现。

## 3. 四端 Profile 校验与 `TargetPlatforms/` 隔离同步

```bash
# 校验 Android / iOS / WeChatMiniGame / DouyinMiniGame 四端硬上限
<HCGF_CLI> platform validate --project .

# 将主工程 Assets/Game、Assets/Settings、Assets/Art、Packages、ProjectSettings/HCGF
# 隔离同步到 TargetPlatforms/<gameSlug>_<Platform>/，自动保留受保护 SDK 与签名文件
<HCGF_CLI> platform sync MyGame Android --project .
<HCGF_CLI> platform sync MyGame iOS --project .
<HCGF_CLI> platform sync MyGame WeChatMiniGame --project .
<HCGF_CLI> platform sync MyGame DouyinMiniGame --project .
```

## 4. 新建游戏工程与跨版本框架升级

CLI 建项与 Studio 向导的预览及应用都会在写入前检查 manifest 中本地框架包的目录与 package.json 包名，包括当前预设未使用的可选适配器。遇到缺包时，修复相对于 Packages 目录的 `file:` 引用后原地重试即可。现有工程仍须使用升级流程。

[建项引擎](../../Packages/com.hcgf.framework/Tools/ToolingCore/Scaffolding/GameScaffoldingEngine.cs)初始化游戏目录、程序集、模块选择、配置源和锁。它不会安装 Unity、复制八个框架包或创建可玩的场景。目标应为已准备好包引用与四份平台配置的新工程。参考 [Samples 的依赖](../../Samples/Verification/OrbitMergeFlagship/Packages/manifest.json)和[平台配置](../../Samples/Verification/OrbitMergeFlagship/Assets/Settings/Platforms)，按目标目录调整依赖相对路径。裸目录可用于查看脚手架输出，缺少平台配置时 Doctor 会报告四项错误。准备好平台配置后若仍看到 DI 警告，需在 Bootstrap 接入 VContainer LifetimeScope。参见[样本组合根](../../Samples/Verification/OrbitMergeFlagship/Assets/Game/Bootstrap/OrbitMergeLifetimeScope.cs)。

CLI 先找目标内的 `Tools/Templates/ConfigSource`，该目录不存在时使用 CLI 所属框架仓库的模板。Unity 向导使用工程内的模板。选择 JSON 需有 JSON/schema.json，Luban 需有 Luban/luban.conf。已有游戏清单、组合选择或配置数据时，建项会在写入前停止。使用现有工程时请按需求执行 create-feature、模块管理或升级。导入多个功能模板时，任一模板缺失或目标文件重名都会阻止整批复制。保留现有文件，先在独立目录比较差异。

```bash
# 脚手架初始化新游戏（Preset: Minimal / Casual / Iaa / Hybrid / Custom；Config: None / Json / Luban）
<HCGF_CLI> create-game com.studio.mygame "My Game" --preset Casual --config Json --project <targetDir>
<HCGF_CLI> config export --project <targetDir>
<HCGF_CLI> config check --project <targetDir>
<HCGF_CLI> lock --verify --project <targetDir>
<HCGF_CLI> platform validate --project <targetDir>
<HCGF_CLI> doctor --project <targetDir>

# 升级前在隔离工程中检查原锁。目标版本替换为实际要验证的版本。
<HCGF_CLI> lock --verify --project <targetDir>
<HCGF_CLI> upgrade plan <targetVersion> --project <targetDir>
<HCGF_CLI> upgrade apply <targetVersion> --project <targetDir>
<HCGF_CLI> lock --verify --project <targetDir>
<HCGF_CLI> doctor --project <targetDir>
```

### 独立工程的升级与恢复

- 先保留原项目及依赖副本，关闭目标 Unity 工程。使用 `file:` 或嵌入式核心包时，先在隔离副本准备目标框架包。检查 com.hcgf.framework 的 package.json 版本与目标一致。CLI 不会下载本地包。托管生成文件缺失或内容偏离锁时，先恢复原件并查明原因，不要用重新生成锁来消除冲突。
- [升级引擎](../../Packages/com.hcgf.framework/Tools/ToolingCore/Upgrade/FrameworkUpgradeEngine.cs)在临时目录验证依赖时会把外部本地包地址解析为绝对路径。项目的相对引用、游戏配置、平台选择和业务代码应保持原样。注册表依赖可更新版本号，仍需在 Unity 里验证实际解析结果。
- 比较前后锁中的 resolvedModules、dependencyEdges、saveSchemas 与 migrationHistory，核对生成的 ModuleChecks。Doctor 通过后再执行 Unity 测试。若需立即撤销，在确认本次升级是最新事务且备份完整后执行 `<HCGF_CLI> modules recover --project <targetDir>`，与原副本逐文件核对。该命令恢复最近一笔事务记录的文件，不负责还原外部包，也不提供多步撤销。恢复旧项目时同时恢复旧依赖，复验锁与场景。

## 机器自检闭环（变更后必跑）

```bash
<HCGF_CLI> ownership --project .
<HCGF_CLI> lock --verify --project .
<HCGF_CLI> platform validate --project .
<HCGF_CLI> doctor --release --project .
./Tools/Scripts/verify_all.sh
```

## 人类验收交接（Human-in-the-Loop）

- 在目标平台的独立 Unity 工程（`TargetPlatforms/<slug>_<Platform>/`）打开并确认渠道 SDK（WeChatWASM / TTSDK / StoreKit / GooglePlay）编译通过，且 `protectedPlatformFiles` 未受影响。
