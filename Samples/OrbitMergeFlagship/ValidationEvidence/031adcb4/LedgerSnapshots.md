# 本地 Go 订单快照复核

2026-12-28。复核对象为五次 Order Lab 本机回环联调后保留的独立 SQLite 数据库。每次用同目录的 Editor.json 与仓库归档逐字节比对，再核对运行日志中的 Editor 输入摘要。前两列分别记录专项基线与当时的抖音包，点击基线查看原操作。本次没有重放客户端、渠道扣款或回调。

| 专项 | 抖音包 | 单笔订单 | 清单项数 | 撤销行 | 钱包实测 | 权益行 |
| --- | --- | --- | ---: | ---: | --- | ---: |
| [终态写满](../../Validation.md#终态写入失败-031adcb4) | 031adcb4 | gems_500 PAID | 1 | 0 | gems 500 | 0 |
| [未付款取消](../../Validation.md#未付款取消-a572c4d9) | a572c4d9 | gems_500 CANCELLED | 1 | 1 | 无记录 | 0 |
| [轮询重试](../../Validation.md#轮询错误恢复-f2a5e42b) | f2a5e42b | gems_500 PAID | 1 | 0 | gems 500 | 0 |
| [迟到推送](../../Validation.md#取消订单与迟到推送-a46e4962) | de2f2c3e | gems_500 CANCELLED | 1 | 1 | 无记录 | 0 |
| [恢复原单](../../Validation.md#撤销与原单失联-f52aaf45) | de2f2c3e | starter_pack REFUNDED | 2 | 1 | coins 0、gems 0 | 0 |

## 复验步骤和判据

1. 停止专用服务，保留原库与同目录的 WAL。用 SQLite 只读打开原库，通过 `.backup` 写入独立新文件，关闭连接。确认快照无待合并 WAL 后再以只读 immutable 模式检查。不可直接把含未合并事务的主文件当作完整快照。
2. 五库的 `PRAGMA integrity_check` 均返回 ok，`PRAGMA foreign_key_check` 均无输出。按[订单与撤销编号兼容性](../../../../Docs/modules/monetization-sdk.md#订单与撤销编号兼容性)执行[编号检查](../../../../Tools/Verification/orbit-refund-keys.sql)、[冲突检查](../../../../Tools/Verification/orbit-order-collisions.sql)和[撤销状态检查](../../../../Tools/Verification/orbit-refund-state.sql)。共 15 次，均退出 0 且无异常行。
3. 各库逐项核对订单数、状态、撤销数、钱包行数、钻石与金币余额、权益数。清单长度与 grant_count 一致，首项 itemId、amount 与原单字段一致。所有断言符合上表。grant_count 表示冻结的清单项数，取消单也保留该值。是否真正入账须核对钱包和运行时流水。
4. 已移除本次临时快照。仅留脱敏汇总，原库未写入业务数据。以上结果仅覆盖五组开发样本，不能证明线上历史数据兼容、渠道验签或微信同版交互。
