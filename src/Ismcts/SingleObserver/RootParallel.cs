using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Ismcts.SingleObserver
{
    /// <summary>
    /// Information set MCTS with root parallelization: one table per thread, majority vote at the end.
    /// </summary>
    /// <remarks>
    /// Each node is found by looking up the acting player's information set, so the opponent's private information is
    /// part of the node's identity. This is the same formulation as OpenSpiel's <c>ISMCTSBot</c>, and it is the
    /// recommended entry point for games where private information changes what a player may do.
    /// </remarks>
    public sealed class RootParallel : ISingleObserverSearch
    {
        public SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IInformationState<TAction>
            where TAction : IStochasticAction<TState>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            List<TAction> validActions = infoSet.ValidActions();
            if (validActions.Count == 0) return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            int threadCount = parameters.ThreadCount;
            int owner = infoSet.Owner;

            // The owner's information set is the same in every state consistent with it, so one sample is enough.
            string rootKey = infoSet.Determinize(rand).InfoSetKey(owner);

            var tables = new List<ConcurrentDictionary<(int Player, string Key), ActionSeqNode<TAction>>>(threadCount);
            for (int thread = 0; thread < threadCount; thread++)
                tables.Add(new ConcurrentDictionary<(int Player, string Key), ActionSeqNode<TAction>>());

            SearchStats stats = SearchLoop.Run(parameters, rand, false, (worker, r) =>
                InfoSetProcedures.IterSingleObserver(infoSet, numPlayers, tables[worker], parameters.Uct, r));

            var roots = new List<ActionSeqNode<TAction>>(threadCount);
            foreach (ConcurrentDictionary<(int Player, string Key), ActionSeqNode<TAction>> table in tables)
                roots.Add(table.TryGetValue((owner, rootKey), out ActionSeqNode<TAction> root) ? root : null);

            return InfoSetProcedures.Summarize(roots, owner, validActions, stats, threadCount, rand);
        }

        public override string ToString() => "ISMCTS-IS-RP";
    }
}
