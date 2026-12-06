using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Ismcts.SingleObserver
{
    /// <summary>
    /// Information set MCTS with tree parallelization: one table shared by every thread.
    /// </summary>
    /// <remarks>
    /// On games with a small branching factor the threads contend on the root node, so this is usually slower than
    /// <see cref="RootParallel"/>; it wins when the tree is large and the root is visited rarely relative to the leaves.
    /// </remarks>
    public sealed class TreeParallel : ISingleObserverSearch
    {
        public SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IInformationState<TAction>
            where TAction : IStochasticAction<TState>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            List<TAction> validActions = infoSet.ValidActions();
            if (validActions.Count == 0) return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            int owner = infoSet.Owner;
            string rootKey = infoSet.Determinize(rand).InfoSetKey(owner);

            var table = new ConcurrentDictionary<(int Player, string Key), ActionSeqNode<TAction>>();

            SearchStats stats = SearchLoop.Run(parameters, rand, true, (worker, r) =>
                InfoSetProcedures.IterSingleObserver(infoSet, numPlayers, table, parameters.Uct, r));

            var roots = new List<ActionSeqNode<TAction>>(1)
            {
                table.TryGetValue((owner, rootKey), out ActionSeqNode<TAction> root) ? root : null
            };

            return InfoSetProcedures.Summarize(roots, owner, validActions, stats, parameters.ThreadCount, rand);
        }

        public override string ToString() => "ISMCTS-IS-TP";
    }
}
