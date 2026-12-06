English | [中文](https://github.com/moleculemove/ISMCTS-CSharp/blob/main/README.md)

# ISMCTS-CSharp

A .NET port of [Wallace-Watler/java-mcts](https://github.com/Wallace-Watler/java-mcts), aimed at using ISMCTS in game development. The other MCTS implementations from upstream are ported as well.

Functionality coverage matches upstream, including:

- Closed Loop MCTS
- Open Loop MCTS
- Information Set MCTS
- Multiple-observer Information Set MCTS

It additionally provides an implementation that **keys nodes by information set**. This is because upstream keys nodes only by "the observed action sequence", so when a player's private cards change their legal actions, it merges "opponents holding different cards" into a single node.

Both implementations are in the repository and can be compared directly:

- `src/Ismcts/Upstream/` — **bit-for-bit identical** to the Java original; use it as a regression reference;
- `src/Ismcts/SingleObserver/`, `src/Ismcts/MultiObserver/` — the recommended entry points.

## Implementation notes

### The value used for selection

Upstream "selects at every node using the **acting player's own** payoff" (in the Java original, `ActionSeqNode` stores `double[] totalScores` and `uctSelection(..., activePlayer)` reads the acting player's score; in this port those are `_totalScores` and `UctSelection`). The formulation in Cowling et al. uses the **observer's** payoff throughout the tree.

Measured, upstream's choice is better: on Kuhn at a 10,000-iteration budget, the acting-player semantics has exploitability **159**, the observer semantics **369** mchips/hand. It is therefore **left unchanged**.

### Opponent-tree nodes

Upstream builds one tree per player, with a root node that carries no information (`rootNodes.add(new MoveSeqNode())` at `MOISMCTSRP.java:38`), and nodes are keyed only by the observed move, so every tree ends up with identical nodes → MO and plain ISMCTS produce bit-for-bit identical output.

Also, measured on Kuhn, upstream merges "opponent holds J" and "opponent holds K" into one node, which means nodes do not contain the acting player's private information.

The information-set-keyed version takes a different approach from upstream: in `src/Ismcts/SingleObserver/` and `src/Ismcts/MultiObserver/`, nodes are keyed by `(player, information set)`, which matches OpenSpiel's `ISMCTSBot` (`{CurrentPlayer, InformationStateString}`).

### Implementation changes

1. One `Random` per thread (upstream shares a single `java.util.Random`, which is thread-safe via CAS; `System.Random` is not thread-safe, and sharing it races on its internal state and can return 0 repeatedly).

2. `SearchResults.ActionVisits` / `ActionValues`: the action distribution and value estimates at the root.

### Verification tools

`benchmarks/` contains the verification tools used here: an exact solver, exploitability, and a CFR baseline.

### Known limitations

- Every `Search` builds a new table and does not reuse it. That is semantically correct for ISMCTS, but a real-time game restarts from scratch on every move, so the ceiling is lower than with a persistent tree.
- No explicit chance nodes (upstream's README lists chance nodes as planned).
- UCT + uniform random rollouts, no prior heuristics.
- Tree parallelization stalls on the root-node lock in games with a small branching factor; prefer `RootParallel`.
- Only verified on .NET 9 / Windows 10. WebGL / IL2CPP single-threaded targets **do not run today**: even with `ThreadCount = 1`, `SearchLoop` uses `new Thread(...)` rather than running inline, and a runtime without real threads throws (this is not a performance issue). Supporting such platforms needs an inline branch — a small change, not done.
- Unit tests live in `tests/Ismcts.Tests` (xunit): `dotnet test Ismcts.slnx -c Release` runs 199 cases, with 99.8% line coverage and 99.3% branch coverage of the library itself (`--collect:"XPlat Code Coverage"`).

## Measurements

Same machine, 8 cores, Kuhn poker (the smallest imperfect-information game). Exploitability in mchips/hand, 0 = Nash equilibrium, uniform random ≈ 458:

| strategy | 500 | 2,000 | 10,000 |
|---|---|---|---|
| ISMCTS (upstream, SO) | 134 | 147 | 161 |
| MO-ISMCTS (upstream) | 134 | 147 | 161 (bit-for-bit identical to the row above) |
| **ISMCTS-IS (information-set-keyed)** | **134** | **143** | **159** |
| ISMCTS-IS, observer-value semantics (experiment) | 349 | 361 | 369 |
| **CFR** (100 / 1k / 10k iterations) | **23** | **7** | **1** |

Upstream and the information-set-keyed version differ very little on Kuhn (161 vs 159), because in Kuhn every card has the same legal actions (check/call). The real difference shows up when **private information changes the legal action set** (the hand decides whether a card can be played, the card type decides whether it can follow, and so on).

Consistency and throughput (what `dotnet run -c Release --project benchmarks/Ismcts.Bench` prints with no arguments):

| scenario | Java 21 original | C# port |
|---|---|---|
| mancala MCTS-TP 1 thread | 53,393 iters/s | 59,319 |
| mancala MCTS-TP 8 threads | 83,856 | 104,788 |
| Kuhn ISMCTS-TP 4 threads | 324,969 | 733,218 |

(Absolute numbers drift with machine load and JIT state — compare magnitudes only. The Java figures come from a comparison run on the same machine.)

MCTS-TP with 4 threads at 20 ms/move wins 40 of 40 games against a random player (perfect-information strength self-check). On Kuhn the per-information-set strategy distribution matches the Java original (12 information sets, differences on the order of 0.1%).

## Usage

### Integrating a game

Only three interfaces are needed: `IState<TAction>` (state and actions), `IInfoSet<TState,TAction>` (what the observer knows), `IStochasticAction<TState>` (actions). For imperfect-information search the state must also implement `IInformationState<TAction>`:

```csharp
public sealed class MyGameState : IInformationState<MyAction>
{
    // Requirement: two states the players cannot tell apart must return the same string, and states they can tell
    // apart must return different strings. Typically the public history plus that player's own hand.
    public string InfoSetKey(int player) => player + "|" + MyHand(player) + "|" + PublicHistory;

    public int ActivePlayer => ...;
    public List<MyAction> ValidActions() => ...;
    public double[] Scores() => ...;   // per-player scores at a terminal state, otherwise null
}

var results = new Ismcts.SingleObserver.RootParallel()
    .Search<MyGameState, MyAction>(numPlayers, infoSet, parameters, rand);

MyAction best = results.BestAction;                         // the most-visited action
Dictionary<MyAction, int> visits = results.ActionVisits;     // what you should look at: the search's average strategy
Dictionary<MyAction, double> values = results.ActionValues;  // value estimate per action
```

The shares in `ActionVisits` are the **average strategy**, which is far more robust than `BestAction`; the latter is the arg-max of a noisy estimate and jitters randomly when visit shares are close to 50/50. Reporting only "what it played" without looking at the shares makes it easy to mistake jitter for strategy.

`Ismcts.Upstream.*` is called the same way, except that it requires `IState` instead of `IInformationState` and does not expose `ActionVisits`.

### Parallelization

**Single-threaded and multi-threaded are not separate classes.** They are controlled by a single parameter, `SearchParameters.ThreadCount = N`, where N is the number of threads; set it to 1 for single-threaded.

Both root parallelization and tree parallelization are supported. Root parallelization gives each thread its own tree and merges them at the end by voting on the most-visited action; tree parallelization uses one shared tree that N threads modify under locks. With more than one thread, each thread derives its own seed from the caller's generator (this avoids cross-thread contamination, at the cost of reproducibility). The time budget is global; the iteration budget is not. With root parallelization, `MaxIters = 1000, ThreadCount = 8` actually runs about 8000 iterations.

| | root parallel | tree parallel |
|---|---|---|
| trees | N, one per thread | 1, shared |
| result merging | vote on the most-visited action at the end | not needed; the statistics are already one set |
| iteration budget | **one per thread**, total ≈ N × `MaxIters` | **one shared**, across all threads |
| cost | lock-free, scales close to linearly with cores | node locks + root contention; gains flatten with more threads |
| exploration | each tree explores independently; the majority vote is the answer | all visits accumulate into a single set of statistics |

### Build and run

```bash
dotnet build Ismcts.slnx -c Release
dotnet test Ismcts.slnx -c Release                                 # 199 unit tests, 99.8% line coverage of the library
dotnet run -c Release --project samples/Ismcts.Sample.Mancala      # one game: MCTS against random moves
dotnet run -c Release --project samples/Ismcts.Sample.KuhnPoker    # action distribution at three information sets + one hand
dotnet run -c Release --project benchmarks/Ismcts.Bench -- solver   # exact-solver self-check (no search)
dotnet run -c Release --project benchmarks/Ismcts.Bench -- compare  # exploitability comparison across five policies
dotnet run -c Release --project benchmarks/Ismcts.Bench -- kuhn     # per-information-set statistics + equilibrium match (~1 min)
dotnet run -c Release --project benchmarks/Ismcts.Bench             # throughput benchmark + strength self-check
```

### Directory layout

| directory | contents |
|---|---|
| `src/Ismcts/` | the library itself |
| `samples/` | two runnable samples: `Ismcts.Sample.Mancala` (perfect information), `Ismcts.Sample.KuhnPoker` (imperfect information) |
| `benchmarks/` | benchmarks and verification tools: `-- solver` / `-- compare` / `-- kuhn` / throughput with no arguments |
| `tests/` | xunit unit tests: core and nodes, all 12 search entries, both sample games, the exact Kuhn solver |

### Entry classes

| game type | root parallel | tree parallel |
|---|---|---|
| perfect information | `Ismcts.ClosedLoop.RootParallel` | `Ismcts.ClosedLoop.TreeParallel` |
| perfect information, actions with stochastic outcomes | `Ismcts.OpenLoop.RootParallel` | `Ismcts.OpenLoop.TreeParallel` |
| imperfect information (keyed by information set in this port, recommended) | `Ismcts.SingleObserver.RootParallel` | `Ismcts.SingleObserver.TreeParallel` |
| imperfect information, multiple observers | `Ismcts.MultiObserver.RootParallel` | `Ismcts.MultiObserver.TreeParallel` |
| bit-for-bit comparison with upstream | `Ismcts.Upstream.SingleObserver.RootParallel` | `Ismcts.Upstream.SingleObserver.TreeParallel` |

`Upstream.*` is called the same way as the corresponding information-set-keyed version, except that it requires `IState` instead of `IInformationState`. `ActionVisits` / `ActionValues` are filled in only by `SingleObserver.*` and `MultiObserver.*`; they are `null` for `ClosedLoop.*`, `OpenLoop.*` and `Upstream.*`.

<details>
<summary>Files inside the library</summary>

| file | purpose |
|---|---|
| `Core.cs` | game-facing interfaces: `IState` / `IInformationState` / the action interfaces / `IInfoSet`, plus `Uct`, `SearchParameters`, `SearchResults` |
| `Contracts.cs` | search interfaces: `IMcts`, `IOlMcts`, `IIsmcts`, `IMoIsmcts`, `ISingleObserverSearch`, `IMultiObserverSearch` |
| `Nodes.cs` | nodes: `ActionSeqNode` (keyed by action sequence), `MoveSeqNode` (keyed by move), `StateNode` (transposition table) |
| `Procedures.cs` | upstream iteration core: keyed by action sequence |
| `InfoSetProcedures.cs` | information-set-keyed iteration core: the key is `(player, information set)` |
| `SearchLoop.cs` | thread scheduling, time/iteration budgets, one `Random` per thread |
| `ClosedLoop/` `OpenLoop/` | ports of upstream MCTS / OL-MCTS, hence no separate `Upstream/` copy |
| `SingleObserver/` `MultiObserver/` | information-set-keyed searches |
| `Upstream/` | fidelity implementations, bit-for-bit identical to java-mcts; for comparison only |

The five `Kuhn*.cs` files in benchmarks are, respectively: the exact solver (`KuhnTheory`), the CFR baseline (`KuhnCfr`), per-information-set statistics (`KuhnAnalysis`), the multi-policy comparison (`KuhnCompare`), and root statistics for the information-set-keyed search (`KuhnInfoSetSearch`).

</details>

## Statement

This project is based on the MIT-licensed [Wallace-Watler/java-mcts](https://github.com/Wallace-Watler/java-mcts), Copyright © 2024 Wallace Watler; this port itself is Copyright © 2026 moleculemove.

No guarantee is made that the ported code is **fully** identical in behaviour to the original. The four classes under `Upstream/` were compared bit-for-bit; the rest are new implementations.

This project was developed with AI assistance; evaluate it accordingly.
