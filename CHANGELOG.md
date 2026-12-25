# Changelog

All notable changes to `ultra-unity-hybrid-casual-game-framework` are documented in this file.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and [Semantic Versioning](https://semver.org/).

> **Breaking Change 铁律**：凡涉及 `BREAKING CHANGE`，必须在本文件附带 `Old -> New` 对照迁移代码或 CLI 迁移命令；公开 API 变更须同步评估 `Docs/baselines/api-surface-v1.json`。

## [Unreleased]

### Changed
- **文档体系 Agent-First 重构**：
  - 将原有 `v1` 过程文档、旧 RFC 与旧版说明完整归档至 `Docs/_archive/2026-12-26-v1/`（`Docs/baselines/` 与 CI 受管 `Docs/RTM_IDEAL_FRAMEWORK.md` 保持原位）。
  - 重写根目录精简入口 `AGENTS.md`（<150 行硬红线 + 权限边界 + 验证闭环 + 按需路由）与 `README.md`。
  - 新增并校准 `Docs/architecture/`（边界/DAG/Roslyn 守卫、生命周期契约、ADR-001~003）、`Docs/modules/`（6 篇原子契约）、`Docs/recipes/`（6 篇确定性任务配方）与 `Docs/runbooks/`（验证/CI/发版/排错）。
  - 修正 `Samples/OrbitMergeFlagship/README.md` 中的历史路径与命令漂移，明确其作为仓库权威黄金样板（Canonical Reference Implementation）的定位。

## [1.0.0] - 2026-12-25

### Added
- **8 包黄金拓扑**：`com.hcgf.framework`（核心底座 + 8 按需模块）、`com.hcgf.monetization`（5 程序集隔离）、`com.hcgf.online`、`com.hcgf.algorithms` 与 4 个平台/SDK 适配器包（`native` / `wechat` / `douyin` / `yooasset`）。
- **Roslyn 4.3.1 两段式编译期装配与守卫**：`HCGF.Codegen` 支持零反射静态装配与 `HCGF001–HCGF014` 诊断。
- **单一源码纯 C# 工具核与无头 CLI**：`ToolingCore` + `HCGF.Studio.Editor` + `HCGF.Cli`（建项、模块事务管理、JSON/Luban 单源导表、10 维 Project Doctor、四端隔离同步、框架升级）。
- **商业级可靠性与标准后端**：四桶 A/B CRC32 事务存档、Fail-Closed 隐私门控、12 规则可解释广告决策 + 冻结报价、双协议族 IAP、两阶段跨桶幂等履约、Go + Gin + SQLite 参考 BFF（`Server/hcgf-bff`）。
- **独立旗舰参考工程**：`Samples/OrbitMergeFlagship/`（完整接入 `HcgfGeneratedBootstrap.InstallAll` + Passive MVP + R3 + `TMP_Text` + 真实配置导出与 PlayMode 测试）。
- **零豁免自动化基线门禁**：`HCGF.BaselineGate`、`verify_all.sh`、`run_unity_tests.sh`、`.github/workflows/hcgf-ci.yml`，并冻结 `api-surface-v1.json` 与 `meta-guids-v1.json`。
