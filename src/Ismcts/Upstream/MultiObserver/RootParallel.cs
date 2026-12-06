using System;
using System.Collections.Generic;

namespace Ismcts.Upstream.MultiObserver
{
    /// <summary>MO-ISMCTS with root parallelization.</summary>
    public sealed class RootParallel : IMoIsmcts
    {
        public SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IState<TAction>
            where TAction : IObservableAction<TState>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            List<TAction> validActions = infoSet.ValidActions();
            if (validActions.Count == 0) return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            int threadCount = parameters.ThreadCount;

            // The root node for each player's tree, for each thread.
            var trees = new List<List<MoveSeqNode<TAction>>>(threadCount);
            for (int thread = 0; thread < threadCount; thread++)
            {
                var roots = new List<MoveSeqNode<TAction>>(numPlayers);
                for (int player = 0; player < numPlayers; player++)
                    roots.Add(new MoveSeqNode<TAction>());
                trees.Add(roots);
            }

            SearchStats stats = SearchLoop.Run(parameters, rand, false, (worker, r) =>
                Procedures.IterMoismcts(infoSet, trees[worker], parameters.Uct, r));

            var votes = new Dictionary<TAction, int>();
            int numNodes = 0;
            foreach (List<MoveSeqNode<TAction>> roots in trees)
            {
                MoveSeqNode<TAction> root = roots[infoSet.Owner];
                Vote.Add(votes, Procedures.MostVisited<TAction>(root, validActions, rand));
                numNodes += root.NumNodes();
            }

            return new SearchResults<TAction>(Vote.Pick(votes), (double)stats.Iterations / threadCount,
                stats.DurationMs, numNodes, 0);
        }

        public override string ToString() => "MO-ISMCTS-RP";
    }
}
