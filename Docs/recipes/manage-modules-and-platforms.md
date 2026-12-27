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
<HCGF_CLI> modules switch-provider IAssetService hcgf.assets.yooasset --project .
<HCGF_CLI> modules switch-provider IAssetService hcgf.assets.yooasset --apply-token <TOKEN> --project .

# 3) 安全停用模块（保留存档 UnknownRecords，不破坏老玩家数据）
<HCGF_CLI> modules deactivate hcgf.monetization.ads --apply-token <TOKEN> --project .

# 4) 彻底卸载带存档数据的模块（必须显式确认数据影响）
<HCGF_CLI> modules remove <moduleId> --confirm-data-impact --apply-token <TOKEN> --project .

# 5) 事务中断恢复
<HCGF_CLI> modules recover --project .
```

### 在独立小游戏工程切换平台桥

先在各自隔离副本中安装平台 SDK，启用对应 Bridge，确认 WebGL 目标和渠道宏。用上面的预览与应用流程逐项切换[样本所列契约](../../Samples/OrbitMergeFlagship/Validation.md#发布组合根复验)。例如微信使用 `modules switch-provider IPlatformService hcgf.platform.wechat`。

当提供者声明 `Platforms = HcgfPlatforms.WeChatMiniGame` 或 `HcgfPlatforms.DouyinMiniGame` 时，预览的 `WHEN` 行应包含 `!UNITY_EDITOR` 和对应小游戏宏。这个条件也参与预览令牌计算。Unity 在编译 Editor 时可能同时定义小游戏宏，无条件选择会触发 HCGF005。旧工程请用新版 CLI 对每个旧选择重新预览并应用。重复选择同一契约会替换先前的工具选择。组合掩码或其他写法不在本规则覆盖范围内。

切换后重新运行 `doctor --release` 和[非开发 Player 脚本预检](../../Samples/OrbitMergeFlagship/README.md#小游戏非开发脚本预检)。缺少选择时，即使 Doctor 通过，Player 仍可能报 HCGF004。不要手改生成文件或放宽编译诊断。

## 2. 接入外部第三方 UPM 模块（场景 D，平权协议）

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

```bash
# 脚手架初始化新游戏（Preset: Minimal / Casual / Iaa / Hybrid / Custom；Config: None / Json / Luban）
<HCGF_CLI> create-game com.studio.mygame "My Game" --preset Casual --config Json --project <targetDir>

# 跨版本升级预演（检查业务文件冲突）与执行
<HCGF_CLI> upgrade plan 1.1.0 --project .
<HCGF_CLI> upgrade apply 1.1.0 --project .
```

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
