# OrbitMergeFlagship 开发集成验收报告

2026-12-27 · [能力与操作矩阵](Validation.md) · [源码索引](SourceIndex.md) · [生产发布待办](ReleaseGates.md)

**开发集成有条件通过。** 可按下列实测范围开展游戏开发和本地联调。微信同版交互未闭环，三端没有取得完全相同的运行结果。**生产发布未通过。** 10 组外部条件未关闭，不给出全框架通过率。

## 可复现版本

分支 `codex/samples-runtime-validation`。订单终态修复 `68f8ffa`，冻结提交 `214fd34`，证据提交 `14a553b`。使用冻结提交的隔离副本复验。[947 项输入与提交一致](ValidationEvidence/031adcb4/Freeze.txt)。工作区另有分析器、URP 元数据和工程设置差异，不能将当前未提交目录视为冻结包。保留原有改动。

[三端输入与解析依赖一致](ValidationEvidence/031adcb4/Compare.txt)，摘要为 `031adcb4fefce1005a84bfba621848369a974c839290087052aeb82f07b9a21d`。按平台分别核对 [Editor](ValidationEvidence/031adcb4/Editor.json)、[微信](ValidationEvidence/031adcb4/WeChat-summary.txt) 和[抖音](ValidationEvidence/031adcb4/Douyin-summary.txt)。两端代码、数据分包均匹配各自 Player。排除分包的主目录分别为 1,247,790 和 854,532 字节，正式首包仍需平台测量。

[冻结版发布检查](ValidationEvidence/031adcb4/ReleaseCheck.txt)中，根工程 Release Doctor 退出 0，独立 Samples 退出 1，明确拦截模拟广告和模拟购买。两工程的配置、锁、归属与四端配置均通过。微信 WASM 可按 Brotli 解压，抖音开发包为未压缩 WASM，不能直接用于发布。

## 冻结版回归

| 环境 | 实测结果 | 边界 |
| --- | --- | --- |
| [离线门禁与 Unity](ValidationEvidence/031adcb4/Terminal.txt) | .NET 225、Go -race 39、主工程 EditMode 13、PlayMode 2、独立 Samples PlayMode 54 通过。另三次启动的发放次数、钻石、会话依次为 1/7/1、1/7/2、1/7/2 | 隔离 Editor 无图形运行，覆盖行为断言 |
| [Editor 与本地 Go](Validation.md#终态写入失败-031adcb4) | 确认后写满，重载保留 Fulfilled，恢复后 Completed，数据库与钱包一致。未付款取消及退款后复购回放通过 | 商店和故障模拟，回环 HTTP 和 SQLite 实际运行 |
| [抖音与本地 Go](ValidationEvidence/031adcb4/Runtime.txt) | 开启校验时网络不可用。测试工程忽略域名后首次会话 20.41 秒迟到，未带出存档。重试同步 v2。订单写满后恢复两次，仅一次验单和发货，服务器与本地均为 500 钻石 | 开发身份、开发收据。空库与 Editor 复购账号余额不同。首连延迟未定位 |
| [微信开发者工具](ValidationEvidence/031adcb4/Runtime.txt) | 显示 Home 3、棋盘和既有余额。一次同步操作后仍为 Loaded，数据库无新增会话 | 本版未证实同步、场景往返或补单。worker 不支持提示与启动上报提示保留。P1 首触与位置偏移待人工、真机确认，不阻塞开发集成 |

## 图形告警的影响

抖音 [Trail 与 Slide 实测](ValidationEvidence/031adcb4/Runtime.txt)中，加载后能看到标记，低内存操作后继续至 14/14。卸载后标记消失，场景、池和引用计数归零。Slide 解完能返回棋盘。操作前后均有 6 次 getInternalformatParameter 的 INVALID_ENUM，未观察到新增 INVALID_OPERATION、缺块或切换失败。Editor 另有[卸载重进](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L1682)、[往返](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L1838)和[取消重试](Assets/Game/Tests/PlayMode/OrbitMergePlayModeTests.cs#L1908)断言。告警仍在，计数归零不能证明 GPU 内存释放，微信本版及真机格式支持未确认。

## 退出与交接

- [五组本地检查](Validation.md#本地退出检查)中，输入和本机存档通过，三端共同交互、图形与设备部分通过，微信输入 P1 待确认。以人工和真机对照结果决定是否需修复，未加入输入补偿。
- [13 个模块和 30 个提供者](Validation.md#模块与提供者源码索引)按各行证据计实测 29、模拟 8、失败 1、受阻 5。包含历版专项，未在冻结版逐项重跑全部玩法、账号迁移、冲突、权限、停服、配置同步及可选实现。更换 SDK 或服务后须按对应行复验。
- [发布前置条件](ReleaseGates.md)包括正式网络、身份与验签、统计、CDN、原生桥、广告、支付、账号恢复、性能和设备。按目标渠道逐项关闭，真实支付和广告不得沿用模拟结论。
- 抖音域名校验已恢复，微信公共和私有配置原为 urlCheck=false，保持原值。两端配置与备份一致。专用 Go 已停止。[清理记录](ValidationEvidence/031adcb4/Cleanup.txt)保留逐批范围和容量。早期空间告警后已分三轮清理，末次可用约 29.35 GiB。两端原始导出与开发者工具副本在清理后再次核对一致。
- 2026-12-28 只读复核[五份本地订单快照](ValidationEvidence/031adcb4/LedgerSnapshots.md)，支付、取消和退款账实匹配。其中一份对应冻结版，其余四份沿用各自专项记录。
