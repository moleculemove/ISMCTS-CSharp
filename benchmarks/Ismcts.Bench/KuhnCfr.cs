using System;
using System.Collections.Generic;
using Ismcts.Samples;

namespace Ismcts.Bench
{
    /// <summary>
    /// Vanilla CFR on Kuhn poker, used as the reference point for "solved". Nothing clever: full tree traversal per
    /// deal, regret matching, and the average strategy accumulated with reach weights. Kuhn is small enough that this
    /// is exact rather than sampled, so its exploitability is a floor that no amount of search budget can beat.
    /// </summary>
    internal static class KuhnCfr
    {
        private static readonly string[] DecisionHistories = KuhnStrategy.DecisionHistories;
        private static readonly int DecisionPoints = DecisionHistories.Length;
        private const int Actions = 2;

        /// <summary>Runs <paramref name="iterations"/> full-tree CFR iterations and returns the average strategy.</summary>
        public static KuhnStrategy Run(int iterations)
        {
            var regret = new double[2 * 3 * DecisionPoints * Actions];
            var strategySum = new double[2 * 3 * DecisionPoints * Actions];

            int[][] deals = KuhnSolver.Deals();
            for (int t = 0; t < iterations; t++)
            {
                foreach (int[] cards in deals)
                    Traverse(cards, "", 1.0, 1.0, regret, strategySum);
            }

            var sigma = new KuhnStrategy();
            for (int player = 0; player < 2; player++)
            {
                foreach (string history in DecisionHistories)
                {
                    if (history.Length % 2 != player) continue;

                    for (int card = 0; card < 3; card++)
                    {
                        KuhnKind[] actions = KuhnStrategy.ActionsFor(history);
                        double total = 0;
                        for (int i = 0; i < Actions; i++)
                            total += strategySum[Index(player, card, history, i)];

                        for (int i = 0; i < Actions; i++)
                        {
                            double prob = total <= 0
                                ? 1.0 / Actions
                                : strategySum[Index(player, card, history, i)] / total;
                            sigma.Set(player, card, history, actions[i], prob);
                        }
                    }
                }
            }
            return sigma;
        }

        /// <summary>Returns player 0's net chips for this subtree; updates the acting player's regrets and averages.</summary>
        private static double Traverse(int[] cards, string history, double reach0, double reach1, double[] regret,
            double[] strategySum)
        {
            if (KuhnSolver.IsTerminal(history)) return KuhnSolver.Net0(cards, history);

            int player = history.Length % 2;
            int card = cards[player];
            var strategy = new double[Actions];

            double positiveSum = 0;
            for (int i = 0; i < Actions; i++)
            {
                double r = Math.Max(0, regret[Index(player, card, history, i)]);
                strategy[i] = r;
                positiveSum += r;
            }

            for (int i = 0; i < Actions; i++)
                strategy[i] = positiveSum > 0 ? strategy[i] / positiveSum : 1.0 / Actions;

            var actionValues = new double[Actions];
            double nodeValue = 0;

            for (int i = 0; i < Actions; i++)
            {
                string next = history + KuhnSolver.CharOf(KuhnStrategy.ActionsFor(history)[i]);
                actionValues[i] = player == 0
                    ? Traverse(cards, next, reach0 * strategy[i], reach1, regret, strategySum)
                    : Traverse(cards, next, reach0, reach1 * strategy[i], regret, strategySum);
                nodeValue += strategy[i] * actionValues[i];
            }

            double ownReach = player == 0 ? reach0 : reach1;
            double opponentReach = player == 0 ? reach1 : reach0;

            for (int i = 0; i < Actions; i++)
            {
                // Regret is measured in the acting player's own utility, so its sign flips for player 1.
                double delta = player == 0 ? actionValues[i] - nodeValue : nodeValue - actionValues[i];
                regret[Index(player, card, history, i)] += opponentReach * delta;
                strategySum[Index(player, card, history, i)] += ownReach * strategy[i];
            }

            return nodeValue;
        }

        private static int Index(int player, int card, string history, int action) =>
            ((player * 3 + card) * DecisionPoints + HistoryIndex(history)) * Actions + action;

        private static int HistoryIndex(string history)
        {
            for (int i = 0; i < DecisionHistories.Length; i++)
                if (DecisionHistories[i] == history) return i;
            throw new ArgumentException("not a decision point: " + history, nameof(history));
        }
    }
}
