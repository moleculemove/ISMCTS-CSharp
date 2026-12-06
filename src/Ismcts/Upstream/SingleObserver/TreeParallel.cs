using System;
using System.Collections.Generic;

namespace Ismcts.Upstream.SingleObserver
{
    /// <summary>ISMCTS with tree parallelization: one shared tree, one shared iteration budget.</summary>
    public sealed class TreeParallel : IIsmcts
    {
        public SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IState<TAction>
            where TAction : IStochasticAction<TState>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            List<TAction> validActions = infoSet.ValidActions();
            if (validActions.Count == 0) return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            var rootNode = new ActionSeqNode<TAction>(numPlayers);
            SearchStats stats = SearchLoop.Run(parameters, rand, true,
                (worker, r) => Procedures.IterIsmcts(infoSet, rootNode, parameters.Uct, r));

            TAction bestAction = Procedures.MostVisited<TAction>(rootNode, validActions, rand);
            return new SearchResults<TAction>(bestAction, (double)stats.Iterations / parameters.ThreadCount,
                stats.DurationMs, rootNode.NumNodes(), 0);
        }

        public override string ToString() => "ISMCTS-TP";
    }
}
