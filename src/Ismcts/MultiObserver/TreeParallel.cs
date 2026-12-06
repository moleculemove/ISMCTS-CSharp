using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Ismcts.MultiObserver
{
    /// <summary>
    /// Multiple-observer information set MCTS with tree parallelization: one tree per player, shared by every thread.
    /// </summary>
    public sealed class TreeParallel : IMultiObserverSearch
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

            TState sample = infoSet.Determinize(rand);
            var rootKeys = new string[numPlayers];
            for (int player = 0; player < numPlayers; player++)
                rootKeys[player] = sample.InfoSetKey(player);

            var trees = new List<ConcurrentDictionary<string, ActionSeqNode<TAction>>>(numPlayers);
            for (int player = 0; player < numPlayers; player++)
                trees.Add(new ConcurrentDictionary<string, ActionSeqNode<TAction>>());

            SearchStats stats = SearchLoop.Run(parameters, rand, true, (worker, r) =>
                InfoSetProcedures.IterMultiObserver(infoSet, numPlayers, trees, parameters.Uct, r));

            var roots = new List<ActionSeqNode<TAction>>(1)
            {
                trees[owner].TryGetValue(rootKeys[owner], out ActionSeqNode<TAction> root) ? root : null
            };

            return InfoSetProcedures.Summarize(roots, owner, validActions, stats, parameters.ThreadCount, rand);
        }

        public override string ToString() => "MO-ISMCTS-IS-TP";
    }
}
