using System;
using System.Collections.Generic;

namespace Ismcts.OpenLoop
{
    /// <summary>Open-loop MCTS with tree parallelization.</summary>
    public sealed class TreeParallel : IOlMcts
    {
        public SearchResults<TAction> Search<TSelf, TAction>(int numPlayers, TSelf rootState,
            SearchParameters parameters, Random rand)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IStochasticAction<TSelf>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));
            if (rootState.ValidActions().Count == 0)
                throw new ArgumentException("rootState has no valid actions", nameof(rootState));

            var rootNode = new ActionSeqNode<TAction>(numPlayers);
            SearchStats stats = SearchLoop.Run(parameters, rand, true,
                (worker, r) => Procedures.IterOlmcts(rootState, rootNode, parameters.Uct, r));

            TAction bestAction = Procedures.MostVisited<TAction>(rootNode, rootState.ValidActions(), rand);
            return new SearchResults<TAction>(bestAction, (double)stats.Iterations / parameters.ThreadCount,
                stats.DurationMs, rootNode.NumNodes(), 0);
        }

        public override string ToString() => "OLMCTS-TP";
    }
}
