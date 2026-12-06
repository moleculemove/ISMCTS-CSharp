using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;

namespace Ismcts.Bench
{
    /// <summary>
    /// Root statistics for the information-set-keyed search.
    /// </summary>
    /// <remarks>
    /// The recommended path runs the library's <see cref="SingleObserver.RootParallel"/> and reads its
    /// <c>SearchResults.ActionVisits</c> and <c>SearchResults.ActionValues</c>, so every
    /// number this harness reports comes from the shipped code rather than from a copy of it.
    /// <para>
    /// The one exception is <see cref="ObserverValue"/>, which selects an experiment: let every node maximise the
    /// <i>observer's</i> return, as Cowling et al. specify, instead of the acting player's. That variant is
    /// deliberately not in the library — it measures about 2.3x worse — but it is kept here so the comparison can be
    /// reproduced.
    /// </para>
    /// </remarks>
    internal static class InfoSetSearch
    {
        /// <summary>False: the library's formulation (every node maximises the acting player's return).</summary>
        internal static bool ObserverValue;

        private const long Hour = 3600 * 1000;

        internal static KuhnAnalysis.RootStats RunRoot(int owner, int card, string history, int iterations, int seed) =>
            ObserverValue
                ? RunObserverValueRoot(owner, card, history, iterations, seed)
                : RunLibraryRoot(owner, card, history, iterations, seed);

        private static KuhnAnalysis.RootStats RunLibraryRoot(int owner, int card, string history, int iterations,
            int seed)
        {
            var infoSet = new KuhnInfoSet(owner, card, history);
            var parameters = new SearchParameters(0, Hour, iterations, new Uct(), 1);

            SearchResults<KuhnAction> results = new SingleObserver.RootParallel()
                .Search<KuhnState, KuhnAction>(2, infoSet, parameters, new Random(seed));

            var stats = new KuhnAnalysis.RootStats();
            foreach (KuhnKind kind in KuhnStrategy.ActionsFor(history))
            {
                var action = new KuhnAction(kind);
                int visits = 0;
                double score = double.NaN;

                if (results.ActionVisits != null) results.ActionVisits.TryGetValue(action, out visits);
                if (results.ActionValues != null) results.ActionValues.TryGetValue(action, out score);

                stats.Actions.Add(kind);
                stats.Visits.Add(visits);

                // Scores are normalised to [0, 1] for UCT; undo that to get chips back.
                stats.Values.Add(visits == 0 || double.IsNaN(score) ? double.NaN : 4.0 * score - 2.0);
            }
            return stats;
        }

        // -----------------------------------------------------------------------------------------------------------
        // Experiment: observer-value formulation (not part of the library)
        // -----------------------------------------------------------------------------------------------------------

        private sealed class Node
        {
            public int Visits;
            public double TotalScore;
            public readonly Dictionary<KuhnKind, Node> Actions = new Dictionary<KuhnKind, Node>();
        }

        private static string Key(int player, int card, string history) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}|{1}|{2}", player, card, history);

        private static KuhnAnalysis.RootStats RunObserverValueRoot(int owner, int card, string history, int iterations,
            int seed)
        {
            var infoSet = new KuhnInfoSet(owner, card, history);
            var nodes = new Dictionary<string, Node>();
            var rand = new Random(seed);
            var uct = new Uct();

            for (int i = 0; i < iterations; i++)
                Iterate(infoSet, nodes, uct, rand);

            nodes.TryGetValue(Key(owner, card, history), out Node rootNode);

            var stats = new KuhnAnalysis.RootStats();
            foreach (KuhnKind kind in KuhnStrategy.ActionsFor(history))
            {
                stats.Actions.Add(kind);

                if (rootNode != null && rootNode.Actions.TryGetValue(kind, out Node stat) && stat.Visits > 0)
                {
                    stats.Visits.Add(stat.Visits);
                    stats.Values.Add(4.0 * stat.TotalScore / stat.Visits - 2.0);
                }
                else
                {
                    stats.Visits.Add(0);
                    stats.Values.Add(double.NaN);
                }
            }
            return stats;
        }

        private static void Iterate(IInfoSet<KuhnState, KuhnAction> infoSet, Dictionary<string, Node> nodes, Uct uct,
            Random rand)
        {
            KuhnState state = infoSet.Determinize(rand);

            var pathNodes = new List<Node>();
            var pathActions = new List<KuhnKind>();

            while (state.Scores() == null)
            {
                List<KuhnAction> validActions = state.ValidActions();
                string key = Key(state.ActivePlayer, state.Cards[state.ActivePlayer], state.History);

                if (!nodes.TryGetValue(key, out Node node))
                {
                    node = new Node();
                    nodes[key] = node;
                }

                KuhnKind action = node.Visits == 0
                    ? validActions[rand.Next(validActions.Count)].Kind
                    : Select(node, validActions, uct, rand);

                bool firstVisit = !node.Actions.TryGetValue(action, out Node child) || child.Visits == 0;

                pathNodes.Add(node);
                pathActions.Add(action);

                state = state.With(action);

                if (firstVisit) break;
            }

            while (state.Scores() == null)
            {
                List<KuhnAction> validActions = state.ValidActions();
                state = state.With(validActions[rand.Next(validActions.Count)].Kind);
            }

            double score = state.Scores()[infoSet.Owner];
            for (int i = pathNodes.Count - 1; i >= 0; i--)
            {
                Node node = pathNodes[i];
                node.Visits++;
                node.TotalScore += score;

                if (!node.Actions.TryGetValue(pathActions[i], out Node child))
                {
                    child = new Node();
                    node.Actions[pathActions[i]] = child;
                }
                child.Visits++;
                child.TotalScore += score;
            }
        }

        private static KuhnKind Select(Node node, List<KuhnAction> validActions, Uct uct, Random rand)
        {
            var best = new List<KuhnKind>();
            double bestValue = double.NegativeInfinity;

            foreach (KuhnAction action in validActions)
            {
                double value;
                if (!node.Actions.TryGetValue(action.Kind, out Node stat) || stat.Visits == 0)
                {
                    value = uct.FavorUnexplored
                        ? double.PositiveInfinity
                        : node.TotalScore / node.Visits;
                }
                else
                {
                    value = stat.TotalScore / stat.Visits
                        + uct.ExplorationParam * Math.Sqrt(Math.Log(node.Visits) / stat.Visits);
                }

                if (value > bestValue)
                {
                    bestValue = value;
                    best.Clear();
                    best.Add(action.Kind);
                }
                else if (value == bestValue)
                {
                    best.Add(action.Kind);
                }
            }

            return best[rand.Next(best.Count)];
        }
    }
}
