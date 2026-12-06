using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Ismcts.MultiObserver
{
    /// <summary>
    /// Multiple-observer information set MCTS with root parallelization: one tree per player per thread, each keyed on
    /// its owner's information sets, majority vote at the end.
    /// </summary>
    /// <remarks>
    /// This is the structure the upstream algorithm describes but does not build: its roots are empty and its nodes are
    /// keyed on the observed move, so every player's tree holds the same information and the result is identical to
    /// plain ISMCTS. Here each tree is keyed on the information sets of the player that owns it.
    /// </remarks>
    public sealed class RootParallel : IMultiObserverSearch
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

            // Only the owner's root matters here; the other players' roots are internal to the search.
            TState sample = infoSet.Determinize(rand);
            string rootKey = sample.InfoSetKey(owner);

            var trees = new List<List<ConcurrentDictionary<string, ActionSeqNode<TAction>>>>(threadCount);
            for (int thread = 0; thread < threadCount; thread++)
            {
                var playerTrees = new List<ConcurrentDictionary<string, ActionSeqNode<TAction>>>(numPlayers);
                for (int player = 0; player < numPlayers; player++)
                    playerTrees.Add(new ConcurrentDictionary<string, ActionSeqNode<TAction>>());
                trees.Add(playerTrees);
            }

            SearchStats stats = SearchLoop.Run(parameters, rand, false, (worker, r) =>
                InfoSetProcedures.IterMultiObserver(infoSet, numPlayers, trees[worker], parameters.Uct, r));

            var roots = new List<ActionSeqNode<TAction>>(threadCount);
            foreach (List<ConcurrentDictionary<string, ActionSeqNode<TAction>>> playerTrees in trees)
            {
                ConcurrentDictionary<string, ActionSeqNode<TAction>> tree = playerTrees[owner];
                roots.Add(tree.TryGetValue(rootKey, out ActionSeqNode<TAction> root) ? root : null);
            }

            return InfoSetProcedures.Summarize(roots, owner, validActions, stats, threadCount, rand);
        }

        public override string ToString() => "MO-ISMCTS-IS-RP";
    }
}
