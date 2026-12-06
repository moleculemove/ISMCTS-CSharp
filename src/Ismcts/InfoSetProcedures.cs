using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Ismcts
{
    /// <summary>
    /// The iteration procedures for the information-set-keyed algorithms.
    /// </summary>
    /// <remarks>
    /// The upstream procedures build a tree by descending through child nodes keyed on the observed move. These build
    /// a table instead: every node is found by looking up the acting player's information set, so a state reached by
    /// two different move sequences lands in the same node if and only if the acting player cannot tell them apart.
    /// The node type is the same as upstream's (<see cref="ActionSeqNode{TAction}"/>); only the way nodes are found
    /// differs. A node's children are the per-action statistics, exactly as before.
    /// </remarks>
    internal static class InfoSetProcedures
    {
        /// <summary>
        /// One iteration of single-observer ISMCTS: one table shared by all players, keyed on
        /// (acting player, that player's information set).
        /// </summary>
        internal static void IterSingleObserver<TState, TAction>(
            IInfoSet<TState, TAction> infoSet,
            int numPlayers,
            ConcurrentDictionary<(int Player, string Key), ActionSeqNode<TAction>> nodes,
            Uct uct,
            Random rand)
            where TState : IInformationState<TAction>
            where TAction : IStochasticAction<TState>
        {
            TState state = infoSet.Determinize(rand);

            var pathNodes = new List<ActionSeqNode<TAction>>();
            var pathActions = new List<TAction>();

            while (state.Scores() == null)
            {
                int player = state.ActivePlayer;
                ActionSeqNode<TAction> node = GetNode(nodes, player, state.InfoSetKey(player), numPlayers);

                List<TAction> validActions = state.ValidActions();
                TAction selected = Procedures.UctSelection<TAction>(node, validActions, player, uct, rand);

                // Every branch taken from this node counts as available once, as upstream does.
                foreach (TAction action in validActions)
                {
                    node.CreateChildIfNotPresent(action);
                    node.GetChild(action).IncAvailableCount();
                }

                bool firstVisit = node.GetChild(selected).VisitCount == 0;

                pathNodes.Add(node);
                pathActions.Add(selected);

                state = selected.ApplyToState(state, rand);

                if (firstVisit) break;
            }

            Simulate<TState, TAction>(ref state, rand);

            // Backpropagation - the node and the chosen branch both learn the result. The branch is what UCT compares,
            // so it has to carry visit counts and scores of its own.
            double[] scores = state.Scores();
            for (int i = pathNodes.Count - 1; i >= 0; i--)
            {
                pathNodes[i].UpdateScores(scores);
                pathNodes[i].GetChild(pathActions[i]).UpdateScores(scores);
            }
        }

        /// <summary>
        /// One iteration of multiple-observer ISMCTS: one table per player, each keyed on that player's information set.
        /// </summary>
        internal static void IterMultiObserver<TState, TAction>(
            IInfoSet<TState, TAction> infoSet,
            int numPlayers,
            List<ConcurrentDictionary<string, ActionSeqNode<TAction>>> trees,
            Uct uct,
            Random rand)
            where TState : IInformationState<TAction>
            where TAction : IStochasticAction<TState>
        {
            TState state = infoSet.Determinize(rand);

            var pathNodes = new List<ActionSeqNode<TAction>[]>();
            var pathActions = new List<TAction>();
            var pathPlayers = new List<int>();

            while (state.Scores() == null)
            {
                // Each player's tree gets the node for its own information set at this state.
                var nodes = new ActionSeqNode<TAction>[numPlayers];
                for (int player = 0; player < numPlayers; player++)
                    nodes[player] = GetNode(trees[player], state.InfoSetKey(player), numPlayers);

                int activePlayer = state.ActivePlayer;
                ActionSeqNode<TAction> activeNode = nodes[activePlayer];

                List<TAction> validActions = state.ValidActions();
                TAction selected = Procedures.UctSelection<TAction>(activeNode, validActions, activePlayer, uct, rand);

                foreach (TAction action in validActions)
                {
                    activeNode.CreateChildIfNotPresent(action);
                    activeNode.GetChild(action).IncAvailableCount();
                }

                bool firstVisit = activeNode.GetChild(selected).VisitCount == 0;

                pathNodes.Add(nodes);
                pathActions.Add(selected);
                pathPlayers.Add(activePlayer);

                state = selected.ApplyToState(state, rand);

                if (firstVisit) break;
            }

            Simulate<TState, TAction>(ref state, rand);

            double[] scores = state.Scores();
            for (int i = pathNodes.Count - 1; i >= 0; i--)
            {
                ActionSeqNode<TAction>[] nodes = pathNodes[i];
                for (int player = 0; player < numPlayers; player++)
                    nodes[player].UpdateScores(scores);

                nodes[pathPlayers[i]].GetChild(pathActions[i]).UpdateScores(scores);
            }
        }

        private static ActionSeqNode<TAction> GetNode<TAction>(
            ConcurrentDictionary<string, ActionSeqNode<TAction>> tree,
            string key,
            int numPlayers)
        {
            if (tree.TryGetValue(key, out ActionSeqNode<TAction> node)) return node;
            return tree.GetOrAdd(key, _ => new ActionSeqNode<TAction>(numPlayers));
        }

        private static ActionSeqNode<TAction> GetNode<TAction>(
            ConcurrentDictionary<(int Player, string Key), ActionSeqNode<TAction>> nodes,
            int player,
            string key,
            int numPlayers)
        {
            var lookup = (player, key);
            if (nodes.TryGetValue(lookup, out ActionSeqNode<TAction> node)) return node;
            return nodes.GetOrAdd(lookup, _ => new ActionSeqNode<TAction>(numPlayers));
        }

        /// <summary>
        /// Turns the per-worker root nodes into a result: a vote over the most visited action, plus the root's action
        /// distribution and expected scores, which are what callers actually want to look at.
        /// </summary>
        internal static SearchResults<TAction> Summarize<TAction>(
            IList<ActionSeqNode<TAction>> roots,
            int owner,
            List<TAction> validActions,
            SearchStats stats,
            int threadCount,
            Random rand)
        {
            var votes = new Dictionary<TAction, int>();
            var visits = new Dictionary<TAction, int>();
            var totals = new Dictionary<TAction, double>();
            int numNodes = 0;

            foreach (ActionSeqNode<TAction> root in roots)
            {
                if (root == null) continue;

                Vote.Add(votes, Procedures.MostVisited<TAction>(root, validActions, rand));
                numNodes += root.NumNodes();

                foreach (TAction action in validActions)
                {
                    ActionSeqNode<TAction> child = root.GetChild(action);
                    int childVisits = child == null ? 0 : child.VisitCount;

                    visits[action] = (visits.TryGetValue(action, out int seen) ? seen : 0) + childVisits;
                    totals[action] = (totals.TryGetValue(action, out double scored) ? scored : 0)
                        + (childVisits == 0 ? 0 : child.TotalScore(owner));
                }
            }

            if (votes.Count == 0) Vote.Add(votes, validActions[0]);

            var values = new Dictionary<TAction, double>();
            foreach (TAction action in validActions)
            {
                // A zero budget leaves every root null, so the key may be missing entirely rather than merely zero.
                visits.TryGetValue(action, out int visited);
                values[action] = visited == 0 ? double.NaN : totals[action] / visited;
            }

            return new SearchResults<TAction>(Vote.Pick(votes), (double)stats.Iterations / Math.Max(1, threadCount),
                stats.DurationMs, numNodes, 0, visits, values);
        }

        private static void Simulate<TState, TAction>(ref TState state, Random rand)
            where TState : IState<TAction>
            where TAction : IStochasticAction<TState>
        {
            while (state.Scores() == null)
            {
                List<TAction> validActions = state.ValidActions();
                state = validActions[rand.Next(validActions.Count)].ApplyToState(state, rand);
            }
        }
    }
}
