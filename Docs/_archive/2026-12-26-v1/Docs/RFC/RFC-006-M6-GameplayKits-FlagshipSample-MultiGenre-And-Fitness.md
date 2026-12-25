# RFC-006: M6 零 GC 纯 C# 玩法库、5 品类消费者复证、旗舰商业 Sample 与全维度性能/验收闭环

- **状态**: Active (M6 Final Milestone)
- **前置**: M5 (`44b5437`, 81/81 Pure .NET + 3/3 Go Gin BFF + 10-Dim Doctor 0 errors + Unity 6+2, RTM 53/62 Verified)
- **对应 RTM**: `REQ-01.3`, `REQ-06.1`, `REQ-06.3`, `REQ-14.6`, `REQ-20.1`, `REQ-22.1`, `REQ-22.2`, `REQ-22.3`, `REQ-26.1`

## 1. 核心交付范围

1. **零 GC 纯 C# 玩法算法库 (`Packages/com.hcgf.kits.gameplay`, `noEngineReferences: true`, `autoReferenced: false`)**：
   - `HCGF.Kit.UtilityAI`：零 GC 效用决策引擎，支持 `0 / NaN / 1` 短路求值、补偿几何均值、迟滞防抖、`Enter` 异常安全重试/降级，1,000 次连续决策分配 = **0 字节**。
   - `HCGF.Kit.Rewind`：零 GC `unmanaged` 环形快照缓冲，支持 `Record / BeginPreview / CommitPreview / CancelPreview / Branch` 分支时间线，1,000 次录制与回溯分配 = **0 字节**。
2. **场景 C · 五品类轻量消费者常驻验证 (`Tools/Verification/Consumers/`)**：
   - 覆盖 `Merge / Idle / Runner / Puzzle / Action` 五种品类（配合 M2 `ExternalFixtures/com.acme.hcgf.battlepass` 即六类消费者），证明不同品类零修改复用同一套存档、经济、签到、任务、广告与内购能力。
3. **13 项产品能力完整旗舰商业 Sample (`Samples/OrbitMergeFlagship/`)**：
   - 端到端贯穿：主界面导航/红点/弹窗队列、核心合成玩法、进度成长、双账本经济与离线体力恢复、每日签到、任务、冻结报价激励视频、频控插屏与决策栈、双协议 IAP、免广告永久权益、CAS 云同步与游客迁移、配置表与多语言、商业恢复与 GM 调试命令。
4. **量化模块成本报告与验收报告 (`Docs/REPORTS/MODULE_COST_AND_ACCEPTANCE_REPORT.md`)**：
   - 实测汇总热路径 0 GC 分配、四桶存档 P95/P99 耗时、1,001 文件 Roslyn 增量编译耗时、Minimal/Casual/IAA/Hybrid 装配对比、L1–L6 自动化测试金字塔结果与 7 项新手任务验收记录（L7 真机导出清单与自动化预检明确标注环境依赖）。
