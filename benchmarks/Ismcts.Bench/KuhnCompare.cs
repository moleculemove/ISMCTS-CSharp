using System;
using System.Collections.Generic;
using System.Globalization;
using Ismcts;
using Ismcts.Samples;

namespace Ismcts.Bench
{
    /// <summary>
    /// Answers one question with numbers: does the Kuhn gap go away by changing the tree, or does it need a different
    /// algorithm? Four policies are compared on the same exact-exploitability scale:
    ///   1. the library's single-observer ISMCTS,
    ///   2. the library's multiple-observer ISMCTS,
    ///   3. the information-set-keyed search (the acting player's private card is part of the node key),
    ///   4. vanilla CFR, as a reference for what "solved" looks like.
    /// </summary>
    internal static class KuhnCompare
    {
        private static readonly int[] Budgets = { 500, 2000, 10000 };
        private const int Seeds = 10;
        private static readonly int[] CfrIterations = { 100, 1000, 10000, 100000 };

        public static void RunAll()
        {
            Console.WriteLine("=== exploitability of the average strategy, by policy and budget ===");
            Console.WriteLine("(mchips per hand a perfect adversary wins; 0 = Nash, uniform random = 458)");
            Console.WriteLine("equilibrium reference: P0 bets J 1/3, never Q, bets K 1; P1 calls a bet with Q 1/3 and bluffs J 1/3");
            Console.WriteLine();
            Console.WriteLine("policy        budget  exploitability   P0 J bet   P0 Q bet   P0 K bet   P1 Q call@b   P1 J bluff@k");

            foreach (int budget in Budgets)
            {
                Row("ISMCTS (SO)", budget, Measure(Mode.SingleObserver, budget, Seeds, 4242));
                Row("ISMCTS (MO)", budget, Measure(Mode.MultiObserver, budget, Seeds, 4242));
                Row("ISMCTS-IS", budget, Measure(Mode.InfoSetNodes, budget, Seeds, 4242));

                InfoSetSearch.ObserverValue = true;
                Row("ISMCTS-IS obs", budget, Measure(Mode.InfoSetNodes, budget, Seeds, 4242));
                InfoSetSearch.ObserverValue = false;
                Console.WriteLine();
            }

            foreach (int iterations in CfrIterations)
            {
                KuhnStrategy average = KuhnCfr.Run(iterations);
                Console.Write(string.Format(CultureInfo.InvariantCulture, "{0,-13} {1,7:N0}", "CFR", iterations));
                PrintStrategyNumbers(average);
            }

            Console.WriteLine();
            PrintMoTreesShareOpponentCards();
            Console.WriteLine();
            PrintWhyItMatters();
        }

        private static void Row(string name, int budget, List<KuhnAnalysis.InfoSetSample> samples)
        {
            KuhnStrategy average = Average(samples);
            Console.Write(string.Format(CultureInfo.InvariantCulture, "{0,-13} {1,7:N0}", name, budget));
            PrintStrategyNumbers(average);
        }

        private static void PrintStrategyNumbers(KuhnStrategy sigma)
        {
            double value0, exploitability = KuhnSolver.Exploitability(sigma, out value0);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "   {0,10:F0}        {1,6:F1}%    {2,6:F1}%    {3,6:F1}%      {4,8:F1}%      {5,8:F1}%",
                exploitability * 1000,
                sigma.Get(0, 0, "", KuhnKind.Bet) * 100,
                sigma.Get(0, 1, "", KuhnKind.Bet) * 100,
                sigma.Get(0, 2, "", KuhnKind.Bet) * 100,
                sigma.Get(1, 1, "b", KuhnKind.Call) * 100,
                sigma.Get(1, 0, "k", KuhnKind.Bet) * 100));
        }

        // -----------------------------------------------------------------------------------------------------------
        // Measuring each policy
        // -----------------------------------------------------------------------------------------------------------

        private enum Mode { SingleObserver, MultiObserver, InfoSetNodes }

        private static List<KuhnAnalysis.InfoSetSample> Measure(Mode mode, int iterations, int seeds, int baseSeed)
        {
            var samples = new List<KuhnAnalysis.InfoSetSample>();
            int index = 0;

            foreach (string history in KuhnStrategy.DecisionHistories)
            {
                for (int card = 0; card < 3; card++)
                {
                    int player = history.Length % 2;
                    samples.Add(MeasureOne(mode, player, card, history, iterations, seeds, baseSeed + 1000 * index));
                    index++;
                }
            }
            return samples;
        }

        private static KuhnAnalysis.InfoSetSample MeasureOne(Mode mode, int player, int card, string history,
            int iterations, int seeds, int baseSeed)
        {
            var sample = new KuhnAnalysis.InfoSetSample
            {
                Player = player,
                Card = card,
                History = history,
                Actions = KuhnStrategy.ActionsFor(history)
            };

            int n = sample.Actions.Length;
            sample.Share = new double[n];
            sample.Value = new double[n];

            var shareSum = new double[n];
            var valueSum = new double[n];
            var valueCounts = new int[n];

            for (int seed = 0; seed < seeds; seed++)
            {
                KuhnAnalysis.RootStats stats = mode == Mode.SingleObserver
                    ? KuhnAnalysis.RunRoot(player, card, history, iterations, baseSeed + seed)
                    : mode == Mode.MultiObserver
                        ? RunMoRoot(player, card, history, iterations, baseSeed + seed)
                        : InfoSetSearch.RunRoot(player, card, history, iterations, baseSeed + seed);

                int total = 0;
                foreach (int visits in stats.Visits) total += visits;

                for (int i = 0; i < n; i++)
                {
                    shareSum[i] += total == 0 ? 0 : (double)stats.Visits[i] / total;
                    if (!double.IsNaN(stats.Values[i]))
                    {
                        valueSum[i] += stats.Values[i];
                        valueCounts[i]++;
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                sample.Share[i] = shareSum[i] / seeds;
                sample.Value[i] = valueCounts[i] == 0 ? double.NaN : valueSum[i] / valueCounts[i];
            }
            return sample;
        }

        private static KuhnStrategy Average(List<KuhnAnalysis.InfoSetSample> samples)
        {
            var sigma = new KuhnStrategy();
            foreach (KuhnAnalysis.InfoSetSample sample in samples)
            {
                double total = 0;
                foreach (double share in sample.Share) total += share;

                for (int i = 0; i < sample.Actions.Length; i++)
                {
                    double prob = total <= 0 ? 0.5 : sample.Share[i] / total;
                    sigma.Set(sample.Player, sample.Card, sample.History, sample.Actions[i], prob);
                }
            }
            return sigma;
        }

        // -----------------------------------------------------------------------------------------------------------
        // The library's MO-ISMCTS, read straight from its per-player trees
        // -----------------------------------------------------------------------------------------------------------

        /// <summary>Runs MO-ISMCTS through the library and reads the searcher's root children.</summary>
        internal static KuhnAnalysis.RootStats RunMoRoot(int owner, int card, string history, int iterations, int seed)
        {
            List<MoveSeqNode<KuhnAction>> roots = SearchMo(owner, card, history, iterations, seed);
            MoveSeqNode<KuhnAction> root = roots[owner];

            var stats = new KuhnAnalysis.RootStats();
            foreach (KuhnAction action in new KuhnInfoSet(owner, card, history).ValidActions())
            {
                MoveSeqNode<KuhnAction> child = root.GetChild(action);
                int visits = child == null ? 0 : child.VisitCount;

                stats.Actions.Add(action.Kind);
                stats.Visits.Add(visits);
                stats.Values.Add(visits == 0 ? double.NaN : 4.0 * child.TotalScore(owner) / visits - 2.0);
            }
            return stats;
        }

        private static List<MoveSeqNode<KuhnAction>> SearchMo(int owner, int card, string history, int iterations,
            int seed)
        {
            var infoSet = new KuhnInfoSet(owner, card, history);
            var roots = new List<MoveSeqNode<KuhnAction>>();
            for (int player = 0; player < 2; player++) roots.Add(new MoveSeqNode<KuhnAction>());

            var rand = new Random(seed);
            var uct = new Uct();
            for (int i = 0; i < iterations; i++)
                Procedures.IterMoismcts(infoSet, roots, uct, rand);

            return roots;
        }

        /// <summary>
        /// The opponent's decision node, read out of the opponent's own tree, for each card the searcher might hold.
        /// If the three rows are identical then MO-ISMCTS still merges opponents who hold different cards.
        /// </summary>
        private static void PrintMoTreesShareOpponentCards()
        {
            const int budget = 20000;
            Console.WriteLine("=== MO-ISMCTS: the opponent's node after player 0 bets (budget {0:N0}) ===", budget);
            Console.WriteLine();
            Console.WriteLine("cards held by player 0   opponent node visits   opponent call rate   opponent's value of calling");

            foreach (int card in new[] { 0, 1, 2 })
            {
                List<MoveSeqNode<KuhnAction>> roots = SearchMo(0, card, "", budget, 900 + card);
                MoveSeqNode<KuhnAction> opponentNode = roots[1].GetChild(new KuhnAction(KuhnKind.Bet));

                int total = 0;
                MoveSeqNode<KuhnAction> call = opponentNode?.GetChild(new KuhnAction(KuhnKind.Call));
                if (opponentNode != null) total = opponentNode.VisitCount;

                int callVisits = call?.VisitCount ?? 0;
                double callValue = callVisits == 0 ? double.NaN : 4.0 * call.TotalScore(1) / callVisits - 2.0;

                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "P0 holds {0}             {1,10:N0}            {2,6:F1}%              {3,6:F2}",
                    KuhnState.Alphabet[card], total, total == 0 ? 0 : 100.0 * callVisits / total, callValue));
            }
        }

        private static void PrintWhyItMatters()
        {
            Console.WriteLine("=== what the budget buys, in one number ===");
            Console.WriteLine("The three MCTS rows are the same algorithm family and share the tree-building budget. If the");
            Console.WriteLine("information-set-keyed row does not move toward the CFR row, the gap comes from the algorithm");
            Console.WriteLine("rather than from a coding detail in the library.");
        }
    }
}
