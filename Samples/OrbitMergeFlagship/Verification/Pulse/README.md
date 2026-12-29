# 单独使用 Pulse

在仓库根使用 .NET 9 SDK 运行下面的命令。无需启动 Unity、旗舰场景或服务器。

```sh
dotnet run --project Samples/OrbitMergeFlagship/Verification/Pulse/Pulse.csproj -c Release
```

[消费工程](Pulse.csproj)关闭默认源码收集，以相对路径编译三份真实源码。修改玩法后重跑即可，不需要同步副本。[本地全量验证](../../../../Tools/Scripts/verify_all.sh)第 3 阶段和 [GitHub CI](../../../../.github/workflows/hcgf-ci.yml) 的 `dotnet-cli-gate` 都执行上述命令。编译或行为断言失败会中止验证。

| 需要的部分 | 文件与依赖 |
| --- | --- |
| 只用连锁规则 | [PulseRound](../../Assets/Game/Core/PulseRound.cs) 使用 HCGF.Kernel 的 BoundedRingBuffer 记录最近触发位置。调用构造函数选择 1 至 3 关 |
| 复用开局、重试、状态和触感 | 加入 [IStageGame](../../Assets/Game/Features/Stages/Contracts/IStageGame.cs) 与 [PulseUseCase](../../Assets/Game/Features/Stages/PulseUseCase.cs)，从 HCGF.Contracts 注入 IHapticsService |
| 实际游戏中接入 | 在自己的组合根创建用例，第一次读棋盘前调用 StartRound。用 Tap 的返回值判断是否刷新，胜负从 Won 和 Finished 读取。胜利后 StartRound 进入下一关，失败后重开本关。退出时丢弃该实例，触感服务仍由提供方持有 |

[Program.cs](Program.cs) 是最小调用方。格号从 0 开始。先验证开局前点击不触发反馈，开局后越界输入不消耗操作，再点 0、1 失败，重试后点 2、2、7。第二次点 2 已失效，最后点 7 获胜。胜负后再次点击均无效。四次有效操作各产生一次反馈。

## 隔离复验

2026-12-29 在临时空目录保留以下相对路径，重新执行上方命令。工程输出只有 Pulse、HCGF.Kernel、HCGF.Contracts 三个 DLL。

- 当前目录的 Pulse.csproj 和 Program.cs，以及表中三份玩法文件。
- 仓库的 [Kernel 工程](../../../../Tools/DotNet/HCGF.Kernel/HCGF.Kernel.csproj)、[Contracts 编译工程](../../../../Tools/DotNet/HCGF.Contracts.CompileVerify/HCGF.Contracts.CompileVerify.csproj)和同目录的 [UniTask 编译替身](../../../../Tools/DotNet/HCGF.Contracts.CompileVerify/UniTaskCompileStub.cs)。
- 框架包的 [Kernel](../../../../Packages/com.hcgf.framework/Kernel) 和 [Contracts](../../../../Packages/com.hcgf.framework/Contracts) 源码目录。

```text
Pulse PASS: loss -> retry -> win -> stage 2, feedback calls = 4
```

这里的调用是同步的。编译替身仅供契约程序集中的异步声明使用。反馈记录器验证请求次数及强度，真机振动未测。实际 Unity 项目使用正常的框架程序集与平台服务。共享 [StagePresenter](../../Assets/Game/Features/Stages/StagePresenter.cs) 还依赖 Unity、BoardMode 和其他玩法，独立消费示例不引入该显示层。场景行为另见 [PlayMode 索引](../PlayMode.md)。
