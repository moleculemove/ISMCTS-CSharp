using System;
using System.Collections.Generic;

namespace Ismcts.ClosedLoop
{
    /// <summary>Closed-loop MCTS with tree parallelization: one shared tree, one shared iteration budget.</summary>
    public sealed class TreeParallel : IMcts
    {
        public SearchResults<TAction> Search<TSelf, TAction>(int numPlayers, TSelf rootState,
            SearchParameters parameters, Random rand, bool useTable)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IDeterministicAction<TSelf>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            var rootNode = new StateNode<TSelf, TAction>(numPlayers, rootState);
            ITranspositionTable<TSelf, TAction> table = useTable
                ? (ITranspositionTable<TSelf, TAction>)new RealTable<TSelf, TAction>()
                : new DummyTable<TSelf, TAction>();

            if (rootNode.ValidActions().Count == 0)
                return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            SearchStats stats = SearchLoop.Run(parameters, rand, true,
                (worker, r) => Procedures.IterMcts(rootNode, parameters.Uct, r, table));

            TAction bestAction = Procedures.MostVisited<TAction>(rootNode, rootNode.ValidActions(), rand);
            return new SearchResults<TAction>(bestAction, (double)stats.Iterations / parameters.ThreadCount,
                stats.DurationMs, rootNode.NumNodes(), table.Count);
        }

        public override string ToString() => "MCTS-TP";
    }
}
