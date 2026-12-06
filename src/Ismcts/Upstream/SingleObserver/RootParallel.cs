using System;
using System.Collections.Generic;

namespace Ismcts.Upstream.SingleObserver
{
    /// <summary>ISMCTS with root parallelization: one search tree per thread, majority vote at the end.</summary>
    public sealed class RootParallel : IIsmcts
    {
        public SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IState<TAction>
            where TAction : IStochasticAction<TState>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            List<TAction> validActions = infoSet.ValidActions();
            if (validActions.Count == 0) return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            int threadCount = parameters.ThreadCount;
            var rootNodes = new List<ActionSeqNode<TAction>>(threadCount);
            for (int i = 0; i < threadCount; i++)
                rootNodes.Add(new ActionSeqNode<TAction>(numPlayers));

            SearchStats stats = SearchLoop.Run(parameters, rand, false, (worker, r) =>
                Procedures.IterIsmcts(infoSet, rootNodes[worker], parameters.Uct, r));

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

        public override string ToString() => "ISMCTS-RP";
    }
}
