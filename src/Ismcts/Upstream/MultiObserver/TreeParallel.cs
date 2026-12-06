using System;
using System.Collections.Generic;

namespace Ismcts.Upstream.MultiObserver
{
    /// <summary>MO-ISMCTS with tree parallelization.</summary>
    public sealed class TreeParallel : IMoIsmcts
    {
        public SearchResults<TAction> Search<TState, TAction>(int numPlayers, IInfoSet<TState, TAction> infoSet,
            SearchParameters parameters, Random rand)
            where TState : IState<TAction>
            where TAction : IObservableAction<TState>
        {
            if (numPlayers < 1) throw new ArgumentException("numPlayers must be at least 1", nameof(numPlayers));

            List<TAction> validActions = infoSet.ValidActions();
            if (validActions.Count == 0) return new SearchResults<TAction>(default(TAction), 0, 0, 1, 0);

            // The root node for each player's tree, shared by all threads.
            var rootNodes = new List<MoveSeqNode<TAction>>(numPlayers);
            for (int player = 0; player < numPlayers; player++)
                rootNodes.Add(new MoveSeqNode<TAction>());

            SearchStats stats = SearchLoop.Run(parameters, rand, true,
                (worker, r) => Procedures.IterMoismcts(infoSet, rootNodes, parameters.Uct, r));

            MoveSeqNode<TAction> rootNode = rootNodes[infoSet.Owner];
            TAction bestAction = Procedures.MostVisited<TAction>(rootNode, validActions, rand);
            return new SearchResults<TAction>(bestAction, (double)stats.Iterations / parameters.ThreadCount,
                stats.DurationMs, rootNode.NumNodes(), 0);
        }

        public override string ToString() => "MO-ISMCTS-TP";
    }
}
