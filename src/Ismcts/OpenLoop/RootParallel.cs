using System;
using System.Collections.Generic;

namespace Ismcts.OpenLoop
{
    /// <summary>Open-loop MCTS with root parallelization.</summary>
    public sealed class RootParallel : IOlMcts
    {
        public SearchResults<TAction> Search<TSelf, TAction>(int numPlayers, TSelf rootState,
            SearchParameters parameters, Random rand)
            where TSelf : IVisibleState<TSelf, TAction>
            where TAction : IStochasticAction<TSelf>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            List<TAction> validActions = rootState.ValidActions();
            if (validActions.Count == 0) throw new ArgumentException("rootState has no valid actions", nameof(rootState));

            int threadCount = parameters.ThreadCount;
            var rootNodes = new List<ActionSeqNode<TAction>>(threadCount);
            for (int i = 0; i < threadCount; i++)
                rootNodes.Add(new ActionSeqNode<TAction>(numPlayers));

            SearchStats stats = SearchLoop.Run(parameters, rand, false, (worker, r) =>
                Procedures.IterOlmcts(rootState, rootNodes[worker], parameters.Uct, r));

            var votes = new Dictionary<TAction, int>();
            int numNodes = 0;
            foreach (ActionSeqNode<TAction> root in rootNodes)
            {
                Vote.Add(votes, Procedures.MostVisited<TAction>(root, validActions, rand));
                numNodes += root.NumNodes();
            }

            return new SearchResults<TAction>(Vote.Pick(votes), (double)stats.Iterations / threadCount,
                stats.DurationMs, numNodes, 0);
        }

        public override string ToString() => "OLMCTS-RP";
    }
}
