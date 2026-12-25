# ADR-002：8 包黄金拓扑、纯 C# Roslyn 编译期装配与单一源码工具内核

- **状态**：Accepted（已生效，按当前实际代码基线校准）
- **关联源码**：`Tools/DotNet/HCGF.Codegen/`、`Packages/com.hcgf.framework/Tools/ToolingCore/`、`Tools/DotNet/HCGF.BaselineGate/`

## 决策

1. **8 包黄金拓扑**（平衡编译速度与多项目升级复杂度）：
   - 1 核心包：`Packages/com.hcgf.framework`（`Kernel` / `Contracts` / `Runtime` + 8 个按需 `Modules/*` + `Tools/`，零重外部依赖）。
   - 3 可选纯 C# 领域包：`com.hcgf.monetization`、`com.hcgf.online`、`com.hcgf.algorithms`（玩法通用算法库，如 `UtilityAI`；`RewindBuffer` 归 `HCGF.Kernel`）。
   - 4 独立适配器包：`com.hcgf.adapter.{native,wechat,douyin,yooasset}`（纯 C# 核心 + `#if HCGF_HAS_*` 条件编译 `Bridge/`，零 `.jslib`）。
   - 常规 LiveOps 玩法功能（`CheckIn`/`Quest`/`Offer`/`BattlePass`/`LimitedEvent`）以可拷贝垂直切片模板形式收纳于 `Tools/Templates/Features/`，避免过度抽象成紧耦合通用 Kit。
2. **纯 C# Attribute + Roslyn 4.3.1 两段式装配**：
   - 废除 `hcgf.module.json` 双轨描述；Stage A 生成模块安装清单，Stage B 求解依赖/拓扑排序并执行 `HCGF001–HCGF014` 编译期守卫。
3. **单一源码纯 C# 工具核 + 离线零 NuGet 构建**：
   - `Packages/com.hcgf.framework/Tools/ToolingCore/` 为唯一物理源码，`HCGF.Studio.Editor` 与 `Tools/DotNet/HCGF.Cli` 共享编译，零 Python 依赖。
   - `Tools/DotNet/` 全部工程严禁外部 NuGet `<PackageReference>`，保证 100% 离线可复现构建。
4. **单一配置源（JSON / Luban 二选一）**：
   - 建项模板与内置 `Luban.dll` 归 `Tools/Templates/ConfigSource/{JSON,Luban}/`；宿主 `Sources/ConfigSource/` 严禁混放两种源；生成配置类落 `Assets/Game/Core/Configs/Generated/` 且为纯 POCO。

## 禁止回退事项（防 AI 误重构）

- ❌ 严禁重新引入 Python 脚本、JSON 模块清单或运行时反射扫描。
- ❌ 严禁在 `com.hcgf.framework/package.json` 添加 YooAsset / R3 / PrimeTween / Newtonsoft 强依赖。
- ❌ 严禁在 `Tools/DotNet/*.csproj` 添加外部 NuGet 包依赖破坏离线构建。
