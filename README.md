[English](https://github.com/moleculemove/ISMCTS-CSharp/blob/main/README.en.md) | 中文

# ISMCTS-CSharp

对 [Wallace-Watler/java-mcts](https://github.com/Wallace-Watler/java-mcts) 的 .NET 移植，旨在将 ISMCTS 用于游戏开发。也移植了上游其余的 MCTS 实现。

功能覆盖面与上游相同，包括：

- Closed Loop MCTS
- Open Loop MCTS
- Information Set MCTS
- Multiple-observer Information Set MCTS

并额外提供一套**按信息集建键**的实现。这是因为上游的节点只按"观察到的动作序列"建键，当玩家的私有牌会改变他的可选动作时，这把"持不同牌的对手"合并成了同一个节点。

两套实现都在仓库里，可以直接对照跑：

- `src/Ismcts/Upstream/` —— 与 Java 原版**逐位一致**，可用于回归对照；
- `src/Ismcts/SingleObserver/`、`src/Ismcts/MultiObserver/` —— 推荐入口。

## 实现说明

### 收益选枝

上游"每个节点用**当值玩家**自己的收益选枝"（Java 版 `ActionSeqNode` 存 `double[] totalScores`，`uctSelection(..., activePlayer)` 读当值玩家的分数；移植后对应 `_totalScores` 与 `UctSelection`）。Cowling 等人的论文写法是整棵树都用**观察者**的收益。

实测上游的写法更好：在 Kuhn 上 10,000 次预算时，当值玩家语义的可利用度是 **159**，观察者语义是**369** mchips/手。因此**保留未动**。

### 对手树节点

上游为每个玩家各建一棵树，根节点不含信息（`MOISMCTSRP.java:38` 的 `rootNodes.add(new MoveSeqNode())`），节点键又只有观察到的 move，于是每棵树的节点完全相同 → MO与普通ISMCTS输出逐位相同。

此外，在 Kuhn 上实测，上游把"对手持 J"和"对手持 K"合并成一个节点，这意味着节点不含当值玩家的私有信息。

信息集建键版中提供了与上游不同的实现：在`src/Ismcts/SingleObserver/`、`src/Ismcts/MultiObserver/`中，按 `(玩家, 信息集)` 建键，这一点与 OpenSpiel 的 `ISMCTSBot`（`{CurrentPlayer, InformationStateString}`）一致。

### 实现调整
1. 每线程独立 `Random`（上游共享 `java.util.Random`，它是 CAS 线程安全的；`System.Random` 不是线程安全的，共享会竞争内部状态、可能反复返回 0）。

2. `SearchResults.ActionVisits` / `ActionValues`：根节点的动作分布与估值。

### 验证工具

在`benchmarks/` 中提供了所用验证工具：精确求解器、可利用度、CFR 对照。

### 已知局限

- 每次 `Search` 都新建表、不重用。对 ISMCTS 的语义是正确的，但实时游戏每步从零开始，性能上限低于持久树。
- 没有显式机会节点（上游 README 将机会节点列为 planned）。
- UCT + 均匀随机 rollout，没有先验启发式。
- 树并行在分支因子小的游戏上会被根节点锁卡住，优先用 `RootParallel`。
- 只在 .NET 9 / Windows 10 上验证过。WebGL / IL2CPP 单线程目标**目前跑不了**：`SearchLoop` 即使`ThreadCount = 1`也是 `new Thread(...)` 而不是内联执行，无真线程的运行时会直接抛异常（不是性能问题）。要支持这类平台需要加一条内联分支，改动很小但没做。
- 单元测试在 `tests/Ismcts.Tests`（xunit）：`dotnet test Ismcts.slnx -c Release` 跑完 199 个用例，库本体行覆盖率 99.8%、分支覆盖率 99.3%（`--collect:"XPlat Code Coverage"`）。

## 实测

同机 8 核，Kuhn poker（最小隐藏信息博弈），可利用度单位 mchips/手，0 = 纳什均衡，均匀随机 ≈ 458：

| 策略 | 500 | 2,000 | 10,000 |
|---|---|---|---|
| ISMCTS（上游，SO） | 134 | 147 | 161 |
| MO-ISMCTS（上游） | 134 | 147 | 161（与上一行逐位相同） |
| **ISMCTS-IS（信息集建键版）** | **134** | **143** | **159** |
| ISMCTS-IS，观察者价值语义（实验） | 349 | 361 | 369 |
| **CFR**（100 / 1k / 10k 次迭代） | **23** | **7** | **1** |

上游与信息集建键版在 Kuhn 上差别很小（161 对 159），因为 Kuhn 里持任何牌的可选动作都相同（过牌/跟注）。真正有大区别的是**私有信息改变合法动作集**的情况（手牌决定能不能出、牌型决定能不能跟等）。

一致性与性能（`dotnet run -c Release --project benchmarks/Ismcts.Bench` 不带参数时输出）：

| 场景 | Java 21 原版 | C# 移植 |
|---|---|---|
| mancala MCTS-TP 1 线程 | 53,393 iters/s | 59,319 |
| mancala MCTS-TP 8 线程 | 83,856 | 104,788 |
| Kuhn ISMCTS-TP 4 线程 | 324,969 | 733,218 |

（绝对数值随机器负载与 JIT 状态浮动，看量级即可；Java 侧数据来自同一台机器的对照运行。）

MCTS-TP 4 线程 20 ms/步对随机玩家 40 战 40 胜（完全信息棋力自检）。Kuhn 上的策略分布与 Java 原版逐信息集一致（12 个信息集，差异在 0.1% 量级）。

## 用法

### 接入游戏
接入自己的游戏只需要三个接口：`IState<TAction>`（状态与动作）、`IInfoSet<TState,TAction>`（观察者的知识）、`IStochasticAction<TState>`（动作）。如果要做隐藏信息搜索，状态还要实现`IInformationState<TAction>`：

```csharp
public sealed class MyGameState : IInformationState<MyAction>
{
    // 必须满足：两名玩家看不出区别的两个状态返回同一个字符串，能看出区别的必须返回不同字符串。
    // 通常包含公开历史 + 该玩家自己的手牌。
    public string InfoSetKey(int player) => player + "|" + MyHand(player) + "|" + PublicHistory;

    public int ActivePlayer => ...;
    public List<MyAction> ValidActions() => ...;
    public double[] Scores() => ...;   // 终局返回各玩家得分，否则 null
}

var results = new Ismcts.SingleObserver.RootParallel()
    .Search<MyGameState, MyAction>(numPlayers, infoSet, parameters, rand);

MyAction best = results.BestAction;                         // 访问次数最多的动作
Dictionary<MyAction, int> visits = results.ActionVisits;     // 更该看的东西：搜索的平均策略
Dictionary<MyAction, double> values = results.ActionValues;  // 各动作的估值
```

`ActionVisits` 的份额就是**平均策略**（average strategy），比 `BestAction` 稳健得多，后者是含噪估计的 arg-max，在访问份额接近 50/50 时会随机抖动。只报"打了什么"而不看份额，很容易把抖动当成策略。

`Ismcts.Upstream.*` 的调用方式相同，只是要求 `IState` 而不是 `IInformationState`，并且不提供`ActionVisits`。

### 并行方式
**单线程与多线程没有分为两个类**，只用参数 `SearchParameters.ThreadCount = N` 来控制：N即是线程数，设为1时为单线程。

支持根并行与树并行。根并行是给每个线程一棵独立的树、结束时按访问最多的动作投票合并；树并行是 1 棵树、N 个线程加锁改同一份统计。多线程下，每个线程从调用方传入的生成器派生自己的种子（避免跨线程污染，代价是无法复现）。时间预算是全局的，迭代预算不是。根并行下 MaxIters = 1000, ThreadCount = 8 实际会跑约 8000 次迭代。


| | 根并行 | 树并行 |
|---|---|---|
| 树 | N 棵，每线程一棵 | 1 棵，共享 |
| 结果合并 | 结束时按「访问最多的动作」投票 | 不需要，统计本来就是一份 |
| 迭代预算 | **每线程各一份**，总量 ≈ N × `MaxIters` | 全线程**共享一份** |
| 开销 | 无锁，随核数近线性扩展 | 节点锁 + 根节点竞争，线程多时收益封顶 |
| 探索质量 | 各树独立探索，用多数票当答案 | 所有访问累积到同一份统计上 |


### 构建与运行

```bash
dotnet build Ismcts.slnx -c Release
dotnet test Ismcts.slnx -c Release                                 # 199 个单元测试，库本体行覆盖率 99.8%
dotnet run -c Release --project samples/Ismcts.Sample.Mancala      # 一局棋：MCTS 对随机走子
dotnet run -c Release --project samples/Ismcts.Sample.KuhnPoker    # 三个信息集的动作分布 + 一手牌
dotnet run -c Release --project benchmarks/Ismcts.Bench -- solver   # 精确求解器自检（不跑搜索）
dotnet run -c Release --project benchmarks/Ismcts.Bench -- compare  # 五条路线可利用度对照
dotnet run -c Release --project benchmarks/Ismcts.Bench -- kuhn     # 按信息集统计 + 均衡对拍（约 1 分钟）
dotnet run -c Release --project benchmarks/Ismcts.Bench             # 吞吐基准 + 棋力自检
```

### 目录结构

| 目录 | 内容 |
|---|---|
| `src/Ismcts/` | 库本体 |
| `samples/` | 两个可运行示例：`Ismcts.Sample.Mancala`（完全信息）、`Ismcts.Sample.KuhnPoker`（隐藏信息） |
| `benchmarks/` | 基准与验证工具：`-- solver` / `-- compare` / `-- kuhn` / 不带参数跑吞吐 |
| `tests/` | xunit 单元测试：内核与节点、12 个搜索入口、两个示例游戏、Kuhn 精确解 |

### 入口类

| 游戏类型 | 根并行 | 树并行 |
|---|---|---|
| 完全信息 | `Ismcts.ClosedLoop.RootParallel` | `Ismcts.ClosedLoop.TreeParallel` |
| 完全信息，动作带随机结果 | `Ismcts.OpenLoop.RootParallel` | `Ismcts.OpenLoop.TreeParallel` |
| 隐藏信息（本移植的按信息集建键，推荐） | `Ismcts.SingleObserver.RootParallel` | `Ismcts.SingleObserver.TreeParallel` |
| 隐藏信息，多观察者 | `Ismcts.MultiObserver.RootParallel` | `Ismcts.MultiObserver.TreeParallel` |
| 与上游逐位对照 | `Ismcts.Upstream.SingleObserver.RootParallel` | `Ismcts.Upstream.SingleObserver.TreeParallel` |

`Upstream.*` 与对应的信息集建键版调用方式相同，只是要求 `IState` 而不是 `IInformationState`。`ActionVisits` / `ActionValues` 只有 `SingleObserver.*` 和 `MultiObserver.*` 填报，`ClosedLoop.*`、`OpenLoop.*`、`Upstream.*` 返回 `null`。

<details>
<summary>库内文件分工</summary>

| 文件 | 作用 |
|---|---|
| `Core.cs` | 游戏侧接口：`IState` / `IInformationState` / 各类动作 / `IInfoSet`，以及 `Uct`、`SearchParameters`、`SearchResults` |
| `Contracts.cs` | 搜索接口：`IMcts`、`IOlMcts`、`IIsmcts`、`IMoIsmcts`、`ISingleObserverSearch`、`IMultiObserverSearch` |
| `Nodes.cs` | 节点：`ActionSeqNode`（按动作序列建键）、`MoveSeqNode`（按 move 建键）、`StateNode`（置换表） |
| `Procedures.cs` | 上游迭代核：按动作序列建键 |
| `InfoSetProcedures.cs` | 按信息集建键的迭代核：键是 `(玩家, 信息集)` |
| `SearchLoop.cs` | 线程调度、时间/迭代预算、每线程独立 `Random` |
| `ClosedLoop/` `OpenLoop/` | 上游 MCTS / OL-MCTS 的移植，因此不另设 `Upstream/` 副本 |
| `SingleObserver/` `MultiObserver/` | 按信息集建键的搜索实现 |
| `Upstream/` | 与 java-mcts 逐位一致的保真实现，仅用于对照 |

benchmarks 内五个 `Kuhn*.cs` 分别是：精确求解器（`KuhnTheory`）、CFR 基线（`KuhnCfr`）、按信息集统计（`KuhnAnalysis`）、多条路线对照（`KuhnCompare`）、信息集建键搜索的根统计（`KuhnInfoSetSearch`）。

</details>


## 声明

本项目基于 MIT 许可的 [Wallace-Watler/java-mcts](https://github.com/Wallace-Watler/java-mcts)，Copyright © 2024 Wallace Watler；本项目自身版权为 Copyright © 2026 moleculemove。

不能保证移植后的代码与原始代码在**所有**行为上完全一致。`Upstream/` 下的四个类是逐位对照过的，其余为新增实现。

本项目使用 AI 辅助开发，请自行评估。