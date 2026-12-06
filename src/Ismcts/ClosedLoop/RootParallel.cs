using System;
using System.Collections.Generic;

namespace Ismcts.ClosedLoop
{
    /// <summary>Closed-loop MCTS with root parallelization: one search tree per thread, majority vote at the end.</summary>
    public sealed class RootParallel : IMcts
    {
        public SearchResults<TAction> Search<TSelf, TAction>(int numPlayers, TSelf rootState,
            SearchParameters parameters, Random rand, bool useTable)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IDeterministicAction<TSelf>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));
            if (rootState.ValidActions().Count == 0)
                return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            int threadCount = parameters.ThreadCount;
            var rootNodes = new List<StateNode<TSelf, TAction>>(threadCount);
            for (int i = 0; i < threadCount; i++)
                rootNodes.Add(new StateNode<TSelf, TAction>(numPlayers, rootState));

            // One transposition table per thread, created on first use.
            var tables = new ITranspositionTable<TSelf, TAction>[threadCount];

            SearchStats stats = SearchLoop.Run(parameters, rand, false, (worker, r) =>
            {
                if (tables[worker] == null)
                    tables[worker] = useTable
                        ? (ITranspositionTable<TSelf, TAction>)new RealTable<TSelf, TAction>()
                        : new DummyTable<TSelf, TAction>();

                Procedures.IterMcts(rootNodes[worker], parameters.Uct, r, tables[worker]);
            });

            var votes = new Dictionary<TAction, int>();
            int numNodes = 0, numStates = 0;
            foreach (StateNode<TSelf, TAction> root in rootNodes)
            {
                Vote.Add(votes, Procedures.MostVisited<TAction>(root, root.ValidActions(), rand));
                numNodes += root.NumNodes();
            }
            foreach (ITranspositionTable<TSelf, TAction> table in tables)
                if (table != null) numStates += table.Count;

            return new SearchResults<TAction>(Vote.Pick(votes), (double)stats.Iterations / threadCount,
                stats.DurationMs, numNodes, numStates);
        }

        public override string ToString() => "MCTS-RP";
    }
}
