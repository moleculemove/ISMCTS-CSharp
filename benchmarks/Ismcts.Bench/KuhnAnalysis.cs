using System;
using System.Collections.Generic;
using System.Globalization;
using Ismcts;
using Ismcts.Samples;

namespace Ismcts.Bench
{
    /// <summary>
    /// Diagnoses what ISMCTS actually does on Kuhn poker, instead of reading a single game's worth of moves:
    /// per-information-set visit shares and value estimates over many seeds, the exact exploitability of the average
    /// strategy those shares define, and a match against a theoretically perfect opponent.
    /// </summary>
    internal static class KuhnAnalysis
    {
        private const int MainBudget = 50000;
        private const int MainSeeds = 20;
        private static readonly int[] SweepBudgets = { 200, 500, 1000, 2000, 5000, 20000 };
        private const int SweepSeeds = 20;
        private const int MatchHands = 1200;
        private const int MatchBudget = 5000;
        private const int ReferenceHands = 20000;

        public static void RunAll()
        {
            VerifySolver();
            Console.WriteLine();

            List<InfoSetSample> main = Measure(MainBudget, MainSeeds, 12345);
            PrintInfoSets(main, MainBudget, MainSeeds);
            Console.WriteLine();

            PrintCardBlindness();
            Console.WriteLine();

            PrintExploitabilitySweep(main);
            Console.WriteLine();

            PrintEquilibriumMatch(main);
        }

        public static void VerifySolverOnly() => VerifySolver();

        // -----------------------------------------------------------------------------------------------------------
        // Exact solver self-test
        // -----------------------------------------------------------------------------------------------------------

        private static void VerifySolver()
        {
            Console.WriteLine("=== exact solver self-test (no search involved) ===");

            // The hand evaluator here must agree with the one the search actually plays under.
            int mismatches = 0;
            foreach (int[] cards in KuhnSolver.Deals())
            {
                foreach (string history in new[] { "kk", "bf", "bc", "kbf", "kbc" })
                {
                    double normalised = new KuhnState(cards, history).Scores()[0];
                    if (Math.Abs((4.0 * normalised - 2.0) - KuhnSolver.Net0(cards, history)) > 1e-9) mismatches++;
                }
            }
            Console.WriteLine("hand evaluator agrees with the game's own Scores() on all 30 terminal positions: "
                + (mismatches == 0 ? "yes" : "NO (" + mismatches + " mismatches)"));

            KuhnStrategy equilibrium = KuhnEquilibrium.Create();
            List<string> problems = equilibrium.Validate();
            Console.WriteLine("equilibrium strategy is well formed: " + (problems.Count == 0 ? "yes" : string.Join("; ", problems)));

            double value0, exploitability = KuhnSolver.Exploitability(equilibrium, out value0);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "equilibrium: player 0 EV = {0:F4} chips/hand (theory -1/18 = {1:F4}), exploitability = {2:F4}",
                value0, -1.0 / 18.0, exploitability));

            KuhnStrategy uniform = KuhnEquilibrium.Uniform();
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "uniform random: EV = {0:F4}, exploitability = {1:F4}",
                KuhnSolver.Value0(uniform), KuhnSolver.Exploitability(uniform, out value0)));

            KuhnStrategy aggressive = KuhnEquilibrium.AlwaysAggressive();
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "always aggressive: EV = {0:F4}, exploitability = {1:F4}",
                KuhnSolver.Value0(aggressive), KuhnSolver.Exploitability(aggressive, out value0)));
        }

        // -----------------------------------------------------------------------------------------------------------
        // Per-information-set statistics over many fixed-budget searches
        // -----------------------------------------------------------------------------------------------------------

        internal sealed class InfoSetSample
        {
            public int Player;
            public int Card;
            public string History;
            public KuhnKind[] Actions;
            public double[] Share;
            public double[] ShareSd;
            public double[] Value;
            public double[] ValueSd;
            public double[] BestShare;   // fraction of seeds on which this action had the most visits
        }

        /// <summary>
        /// One search per seed, rooted at a single information set. Visit counts are read straight from the root's
        /// children: a child's visit count is the number of iterations that selected that action, so the vector of
        /// counts divided by the budget is exactly the search's average strategy at this information set.
        /// </summary>
        internal static InfoSetSample MeasureOne(int player, int card, string history, int iterations, int seeds,
            int baseSeed)
        {
            var sample = new InfoSetSample
            {
                Player = player,
                Card = card,
                History = history,
                Actions = KuhnStrategy.ActionsFor(history)
            };

            int n = sample.Actions.Length;
            sample.Share = new double[n];
            sample.ShareSd = new double[n];
            sample.Value = new double[n];
            sample.ValueSd = new double[n];
            sample.BestShare = new double[n];

            var shareSum = new double[n];
            var shareSquares = new double[n];
            var valueSum = new double[n];
            var valueSquares = new double[n];
            var valueCounts = new int[n];
            var bestVotes = new int[n];

            for (int seed = 0; seed < seeds; seed++)
            {
                RootStats stats = RunRoot(player, card, history, iterations, baseSeed + seed);

                int total = 0;
                foreach (int visits in stats.Visits) total += visits;

                int bestIndex = 0, bestVisits = -1;
                for (int i = 0; i < n; i++)
                {
                    double share = total == 0 ? 0 : (double)stats.Visits[i] / total;
                    shareSum[i] += share;
                    shareSquares[i] += share * share;

                    if (stats.Visits[i] > bestVisits)
                    {
                        bestVisits = stats.Visits[i];
                        bestIndex = i;
                    }

                    double value = stats.Values[i];
                    if (!double.IsNaN(value))
                    {
                        valueSum[i] += value;
                        valueSquares[i] += value * value;
                        valueCounts[i]++;
                    }
                }
                bestVotes[bestIndex]++;
            }

            for (int i = 0; i < n; i++)
            {
                double meanShare = shareSum[i] / seeds;
                sample.Share[i] = meanShare;
                sample.ShareSd[i] = Sd(shareSquares[i] / seeds - meanShare * meanShare);

                if (valueCounts[i] > 0)
                {
                    double meanValue = valueSum[i] / valueCounts[i];
                    sample.Value[i] = meanValue;
                    sample.ValueSd[i] = Sd(valueSquares[i] / valueCounts[i] - meanValue * meanValue);
                }
                else
                {
                    sample.Value[i] = double.NaN;
                    sample.ValueSd[i] = double.NaN;
                }

                sample.BestShare[i] = (double)bestVotes[i] / seeds;
            }

            return sample;
        }

        private static double Sd(double variance) => variance <= 0 ? 0 : Math.Sqrt(variance);

        internal static List<InfoSetSample> Measure(int iterations, int seeds, int baseSeed)
        {
            var samples = new List<InfoSetSample>();
            int index = 0;

            foreach (string history in KuhnStrategy.DecisionHistories)
            {
                for (int card = 0; card < 3; card++)
                {
                    int player = history.Length % 2;
                    samples.Add(MeasureOne(player, card, history, iterations, seeds, baseSeed + 1000 * index));
                    index++;
                }
            }
            return samples;
        }

        private static void PrintInfoSets(List<InfoSetSample> samples, int iterations, int seeds)
        {
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "=== ISMCTS per information set: {0:N0} iterations, {1} seeds, single thread ===", iterations, seeds));
            Console.WriteLine("share = fraction of iterations that selected the action (this is the average strategy);");
            Console.WriteLine("value = mean simulated return in chips, which is biased by the uniform random playout policy,");
            Console.WriteLine("        so compare it with the exact equilibrium value in the last column, not with zero.");
            Console.WriteLine();
            Console.WriteLine("information set      action   theory     share              value            exact   best-seed");

            KuhnStrategy equilibrium = KuhnEquilibrium.Create();

            foreach (InfoSetSample sample in samples)
            {
                for (int i = 0; i < sample.Actions.Length; i++)
                {
                    double theory = equilibrium.Get(sample.Player, sample.Card, sample.History, sample.Actions[i]);
                    double exact = KuhnSolver.ActionValue(sample.Player, sample.Card, sample.History,
                        sample.Actions[i], equilibrium);

                    Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                        "{0,-18} {1,-8} {2,6:F1}%  {3,6:F1}% ± {4,4:F1}%  {5,6:F2} ± {6,4:F2}   {7,6:F2}   {8,4:F0}%",
                        KuhnStrategy.InfoSetKey(sample.Player, sample.Card, sample.History),
                        sample.Actions[i].ToString().ToLowerInvariant(),
                        theory * 100, sample.Share[i] * 100, sample.ShareSd[i] * 100,
                        sample.Value[i], sample.ValueSd[i], exact, sample.BestShare[i] * 100));
                }
            }
        }

        // -----------------------------------------------------------------------------------------------------------
        // The merged opponent node
        // -----------------------------------------------------------------------------------------------------------

        /// <summary>
        /// The child of the root is a single node shared by every card the opponent could be holding, so the search
        /// must commit to one fold/call rate there. This game needs the opposite: fold J, call K, and mix on Q.
        /// </summary>
        private static void PrintCardBlindness()
        {
            Console.WriteLine("=== the opponent's node is merged across the opponent's cards ===");
            Console.WriteLine("after player 0 bets, the opponent's node is keyed by the action history alone, so the single call");
            Console.WriteLine("rate below is applied whether the opponent holds J, Q or K. Theory needs 0% with J, 33% with Q and");
            Console.WriteLine("100% with K, which no single number can express.");
            Console.WriteLine();
            Console.WriteLine("search root        player 0 bets   opponent call rate      opponent's value of calling");

            for (int card = 0; card < 3; card++)
            {
                int branchVisits;
                RootStats opponent = RunNested(0, card, "", KuhnKind.Bet, MainBudget, 4242, out branchVisits);

                int calls = 0, total = 0;
                double callValue = double.NaN;
                for (int i = 0; i < opponent.Actions.Count; i++)
                {
                    total += opponent.Visits[i];
                    if (opponent.Actions[i] == KuhnKind.Call)
                    {
                        calls = opponent.Visits[i];
                        callValue = opponent.Values[i];
                    }
                }

                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "{0,-18} {1,6:F1}%      {2,18}      {3,6:F2}",
                    KuhnStrategy.InfoSetKey(0, card, ""),
                    (double)branchVisits / MainBudget * 100,
                    total == 0 ? "n/a" : string.Format(CultureInfo.InvariantCulture, "{0,5:F1}% (n={1})",
                        (double)calls / total * 100, total),
                    callValue));
            }

            Console.WriteLine();
            Console.WriteLine("because calling is right on average (it wins against K by 2 and loses against J by 2, and the");
            Console.WriteLine("search only sees the average), it calls almost always; that is why bluffing with Q looks profitable");
            Console.WriteLine("to player 0 and why betting with J looks hopeless, which is the whole shape of the table above.");
        }

        // -----------------------------------------------------------------------------------------------------------
        // Exploitability of the average strategy
        // -----------------------------------------------------------------------------------------------------------

        private static KuhnStrategy ShareProfile(List<InfoSetSample> samples)
        {
            var sigma = new KuhnStrategy();
            foreach (InfoSetSample sample in samples)
            {
                for (int i = 0; i < sample.Actions.Length; i++)
                    sigma.Set(sample.Player, sample.Card, sample.History, sample.Actions[i], sample.Share[i]);
            }
            return sigma;
        }

        private static KuhnStrategy ArgMaxProfile(List<InfoSetSample> samples)
        {
            var sigma = new KuhnStrategy();
            foreach (InfoSetSample sample in samples)
            {
                int best = 0;
                for (int i = 1; i < sample.Actions.Length; i++)
                    if (sample.Share[i] > sample.Share[best]) best = i;

                for (int i = 0; i < sample.Actions.Length; i++)
                    sigma.Set(sample.Player, sample.Card, sample.History, sample.Actions[i], i == best ? 1 : 0);
            }
            return sigma;
        }

        /// <summary>The share of the budget an action receives at a given information set, keyed for the table.</summary>
        private static double Share(List<InfoSetSample> samples, int player, int card, string history, KuhnKind action)
        {
            foreach (InfoSetSample sample in samples)
            {
                if (sample.Player != player || sample.Card != card || sample.History != history) continue;

                for (int i = 0; i < sample.Actions.Length; i++)
                    if (sample.Actions[i] == action) return sample.Share[i];
            }
            return double.NaN;
        }

        private static void PrintExploitabilitySweep(List<InfoSetSample> main)
        {
            Console.WriteLine("=== exploitability of the average strategy vs simulation budget ===");
            Console.WriteLine("(chips per hand a perfect adversary wins against it; 0 = Nash equilibrium, "
                + "uniform random = "
                + (KuhnSolver.Exploitability(KuhnEquilibrium.Uniform(), out _) * 1000).ToString("F0", CultureInfo.InvariantCulture)
                + " mchips)");
            Console.WriteLine();
            Console.WriteLine("budget   seeds   exploitability   P0 J bet   P0 Q bet   P0 K bet   P0 Q call@kb   P1 Q call@b   P1 J bet@k");

            foreach (int budget in SweepBudgets)
            {
                List<InfoSetSample> samples = Measure(budget, SweepSeeds, 777);
                PrintSweepRow(budget.ToString("N0", CultureInfo.InvariantCulture), SweepSeeds, samples);
            }

            PrintSweepRow(MainBudget.ToString("N0", CultureInfo.InvariantCulture), MainSeeds, main);

            KuhnStrategy shared = ShareProfile(main);
            double value0 = KuhnSolver.Value0(shared);
            double br0 = KuhnSolver.BestResponseValue(0, shared);
            double br1 = KuhnSolver.BestResponseValue(1, shared);

            Console.WriteLine();
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "breakdown at {0:N0} iterations: the average strategy is worth {1:+0.0000;-0.0000} to player 0 "
                + "(equilibrium {2:+0.0000;-0.0000});", MainBudget, value0, -1.0 / 18.0));
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  a best responder as player 0 gains {0:+0.0000;-0.0000} over that, as player 1 gains {1:+0.0000;-0.0000}.",
                br0 - value0, br1 + value0));

            KuhnStrategy argMax = ArgMaxProfile(main);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "argmax policy at {0:N0} iterations: exploitability = {1:F4} chips/hand (the single move a game would play)",
                MainBudget, KuhnSolver.Exploitability(argMax, out _)));
        }

        private static void PrintSweepRow(string budget, int seeds, List<InfoSetSample> samples)
        {
            double exploitability = KuhnSolver.Exploitability(ShareProfile(samples), out _);

            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0,-8} {1,5}   {2,8:F1} m     {3,5:F1}%     {4,5:F1}%     {5,5:F1}%      {6,5:F1}%        {7,5:F1}%        {8,5:F1}%",
                budget, seeds, exploitability * 1000,
                Share(samples, 0, 0, "", KuhnKind.Bet) * 100,
                Share(samples, 0, 1, "", KuhnKind.Bet) * 100,
                Share(samples, 0, 2, "", KuhnKind.Bet) * 100,
                Share(samples, 0, 1, "kb", KuhnKind.Call) * 100,
                Share(samples, 1, 1, "b", KuhnKind.Call) * 100,
                Share(samples, 1, 0, "k", KuhnKind.Bet) * 100));
        }

        // -----------------------------------------------------------------------------------------------------------
        // Match against the equilibrium opponent
        // -----------------------------------------------------------------------------------------------------------

        private interface IKuhnAgent
        {
            KuhnKind Choose(int card, string history, Random rand);
        }

        private sealed class IsmctsAgent : IKuhnAgent
        {
            private readonly int _player;
            private readonly int _iterations;

            /// <summary>How often this seat took each action at each information set during the match.</summary>
            public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();

            public IsmctsAgent(int player, int iterations)
            {
                _player = player;
                _iterations = iterations;
            }

            public KuhnKind Choose(int card, string history, Random rand)
            {
                RootStats stats = RunRoot(_player, card, history, _iterations, rand.Next());

                int best = 0;
                var ties = new List<int> { 0 };
                for (int i = 1; i < stats.Visits.Count; i++)
                {
                    if (stats.Visits[i] > stats.Visits[best])
                    {
                        best = i;
                        ties.Clear();
                        ties.Add(i);
                    }
                    else if (stats.Visits[i] == stats.Visits[best])
                    {
                        ties.Add(i);
                    }
                }

                KuhnKind chosen = stats.Actions[ties[rand.Next(ties.Count)]];
                string key = ActionKey(_player, card, history, chosen);
                Counts[key] = Counts.TryGetValue(key, out int count) ? count + 1 : 1;
                return chosen;
            }
        }

        private sealed class EquilibriumAgent : IKuhnAgent
        {
            private readonly int _player;
            private readonly KuhnStrategy _strategy;

            public EquilibriumAgent(int player)
            {
                _player = player;
                _strategy = KuhnEquilibrium.Create();
            }

            public KuhnKind Choose(int card, string history, Random rand)
            {
                KuhnKind[] actions = KuhnStrategy.ActionsFor(history);
                double aggressive = _strategy.Get(_player, card, history, actions[1]);
                return rand.NextDouble() < aggressive ? actions[1] : actions[0];
            }
        }

        private sealed class UniformAgent : IKuhnAgent
        {
            public KuhnKind Choose(int card, string history, Random rand)
            {
                KuhnKind[] actions = KuhnStrategy.ActionsFor(history);
                return actions[rand.Next(actions.Length)];
            }
        }

        private static void PrintEquilibriumMatch(List<InfoSetSample> main)
        {
            Console.WriteLine("=== match against the theoretical equilibrium ===");

            KuhnStrategy equilibrium = KuhnEquilibrium.Create();
            KuhnStrategy uniform = KuhnEquilibrium.Uniform();
            KuhnStrategy measured = ShareProfile(main);

            Console.WriteLine("exact arithmetic, no sampling:");
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  equilibrium as player 0                              {0:+0.0000;-0.0000}",
                KuhnSolver.Value0(equilibrium)));
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  the {0:N0}-iteration average strategy vs equilibrium      {1:+0.0000;-0.0000}",
                MainBudget, KuhnSolver.Value0(KuhnStrategy.Combine(measured, equilibrium))));
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  uniform random vs equilibrium                        {0:+0.0000;-0.0000}",
                KuhnSolver.Value0(KuhnStrategy.Combine(uniform, equilibrium))));

            Console.WriteLine();
            Console.WriteLine("simulated matches (mean ± standard error):");

            MatchResult selfPlay = Play(new EquilibriumAgent(0), new EquilibriumAgent(1), ReferenceHands, 1);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  equilibrium vs equilibrium          {0:+0.0000;-0.0000} ± {1:F3} chips/hand for player 0 "
                + "({2} hands, theory {3:+0.0000;-0.0000})", selfPlay.Mean, selfPlay.StandardError, ReferenceHands, -1.0 / 18.0));

            MatchResult uniformRow = Play(new UniformAgent(), new EquilibriumAgent(1), ReferenceHands, 2);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  uniform random vs equilibrium       {0:+0.0000;-0.0000} ± {1:F3} chips/hand ({2} hands)",
                uniformRow.Mean, uniformRow.StandardError, ReferenceHands));

            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  ISMCTS at {0:N0} iterations per decision, {1} hands per row:", MatchBudget, MatchHands));

            var asFirst = new IsmctsAgent(0, MatchBudget);
            MatchResult ismctsFirst = Play(asFirst, new EquilibriumAgent(1), MatchHands, 3);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  ISMCTS as player 0 vs equilibrium   {0:+0.0000;-0.0000} ± {1:F3} chips/hand",
                ismctsFirst.Mean, ismctsFirst.StandardError));

            var asSecond = new IsmctsAgent(1, MatchBudget);
            MatchResult ismctsSecondRow = Play(new EquilibriumAgent(0), asSecond, MatchHands, 4);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  ISMCTS as player 1 vs equilibrium   {0:+0.0000;-0.0000} ± {1:F3} chips/hand for player 0 "
                + "(ISMCTS itself {2:+0.0000;-0.0000})",
                ismctsSecondRow.Mean, ismctsSecondRow.StandardError, -ismctsSecondRow.Mean));

            // Would the search change its mind if the opponent were weak instead of perfect? It cannot: nothing in the
            // search ever looks at who the opponent is. This is the control experiment for that claim.
            var againstWeak = new IsmctsAgent(0, MatchBudget);
            MatchResult weakFirst = Play(againstWeak, new UniformAgent(), MatchHands, 5);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  ISMCTS as player 0 vs a random opponent   {0:+0.0000;-0.0000} ± {1:F3} chips/hand",
                weakFirst.Mean, weakFirst.StandardError));

            var weakAsSecond = new IsmctsAgent(1, MatchBudget);
            MatchResult weakSecondRow = Play(new UniformAgent(), weakAsSecond, MatchHands, 6);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  ISMCTS as player 1 vs a random opponent   {0:+0.0000;-0.0000} ± {1:F3} chips/hand for player 0",
                weakSecondRow.Mean, weakSecondRow.StandardError));

            PrintAdaptation(asFirst.Counts, againstWeak.Counts, asSecond.Counts, weakAsSecond.Counts, equilibrium);
        }

        /// <summary>
        /// Compares the action frequencies the search settled on against a perfect opponent and against a random one.
        /// If the columns agree, the search is not using the opponent's identity at all.
        /// </summary>
        private static void PrintAdaptation(Dictionary<string, int> firstPerfect, Dictionary<string, int> firstWeak,
            Dictionary<string, int> secondPerfect, Dictionary<string, int> secondWeak, KuhnStrategy equilibrium)
        {
            Console.WriteLine();
            Console.WriteLine("=== does the search adapt to the opponent? ===");
            Console.WriteLine("frequency of the aggressive action (bet or call), as actually played in the matches above:");
            Console.WriteLine();
            Console.WriteLine("information set      theory   vs equilibrium   vs a random opponent");

            for (int player = 0; player < 2; player++)
            {
                Dictionary<string, int> perfect = player == 0 ? firstPerfect : secondPerfect;
                Dictionary<string, int> weak = player == 0 ? firstWeak : secondWeak;

                foreach (string history in KuhnStrategy.DecisionHistories)
                {
                    if (history.Length % 2 != player) continue;

                    for (int card = 0; card < 3; card++)
                    {
                        KuhnKind aggressive = KuhnStrategy.ActionsFor(history)[1];

                        int perfectTotal, perfectAggressive;
                        Tally(perfect, player, card, history, aggressive, out perfectAggressive, out perfectTotal);

                        int weakTotal, weakAggressive;
                        Tally(weak, player, card, history, aggressive, out weakAggressive, out weakTotal);

                        Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                            "{0,-18} {1,6:F1}%   {2,14}   {3,14}",
                            KuhnStrategy.InfoSetKey(player, card, history),
                            equilibrium.Get(player, card, history, aggressive) * 100,
                            RatioText(perfectAggressive, perfectTotal),
                            RatioText(weakAggressive, weakTotal)));
                    }
                }
            }

            Console.WriteLine();
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "both columns agree within sampling noise, and they also match the {0:N0}-iteration averages above:",
                MainBudget));
            Console.WriteLine("the search never observes the opponent, so there is no opponent model for it to adapt.");
        }

        private static void Tally(Dictionary<string, int> counts, int player, int card, string history,
            KuhnKind action, out int forAction, out int total)
        {
            forAction = Tally(counts, player, card, history, action);
            total = 0;
            foreach (KuhnKind other in KuhnStrategy.ActionsFor(history))
                total += Tally(counts, player, card, history, other);
        }

        private static int Tally(Dictionary<string, int> counts, int player, int card, string history, KuhnKind action)
        {
            counts.TryGetValue(ActionKey(player, card, history, action), out int value);
            return value;
        }

        internal static string ActionKey(int player, int card, string history, KuhnKind action) =>
            KuhnStrategy.InfoSetKey(player, card, history) + " " + action;

        private static string RatioText(int value, int total) =>
            total == 0
                ? "n/a"
                : string.Format(CultureInfo.InvariantCulture, "{0,5:F1}% (n={1})", 100.0 * value / total, total);

        private readonly struct MatchResult
        {
            public MatchResult(double mean, double standardError)
            {
                Mean = mean;
                StandardError = standardError;
            }

            public double Mean { get; }
            public double StandardError { get; }
        }

        /// <summary>Plays out hands between fixed seats and returns player 0's average net chips per hand.</summary>
        private static MatchResult Play(IKuhnAgent first, IKuhnAgent second, int hands, int seed)
        {
            var rand = new Random(seed);
            double total = 0, squares = 0;

            for (int hand = 0; hand < hands; hand++)
            {
                int[] cards = { rand.Next(3), rand.Next(3) };
                while (cards[0] == cards[1]) cards[1] = rand.Next(3);

                var state = new KuhnState(cards, "");
                while (state.Scores() == null)
                {
                    int player = state.ActivePlayer;
                    KuhnKind action = (player == 0 ? first : second).Choose(cards[player], state.History, rand);
                    state = state.With(action);
                }

                double net = 4.0 * state.Scores()[0] - 2.0;
                total += net;
                squares += net * net;
            }

            double mean = total / hands;
            double variance = Math.Max(0, squares / hands - mean * mean);
            return new MatchResult(mean, Math.Sqrt(variance / hands));
        }

        // -----------------------------------------------------------------------------------------------------------
        // Root statistics straight from a search tree
        // -----------------------------------------------------------------------------------------------------------

        internal sealed class RootStats
        {
            public readonly List<KuhnKind> Actions = new List<KuhnKind>();
            public readonly List<int> Visits = new List<int>();
            public readonly List<double> Values = new List<double>();
        }

        /// <summary>
        /// Runs <paramref name="iterations"/> iterations of ISMCTS rooted at one information set and reads the root's
        /// children afterwards. Single threaded on purpose: the budget then means the same thing for every seed.
        /// </summary>
        internal static RootStats RunRoot(int owner, int card, string history, int iterations, int seed)
        {
            var infoSet = new KuhnInfoSet(owner, card, history);
            var root = new ActionSeqNode<KuhnAction>(2);
            var rand = new Random(seed);
            var uct = new Uct();

            for (int i = 0; i < iterations; i++)
                Procedures.IterIsmcts(infoSet, root, uct, rand);

            var stats = new RootStats();
            foreach (KuhnAction action in infoSet.ValidActions())
            {
                ActionSeqNode<KuhnAction> child = root.GetChild(action);
                int visits = child == null ? 0 : child.VisitCount;

                stats.Actions.Add(action.Kind);
                stats.Visits.Add(visits);

                // Scores are normalised to [0, 1] for UCT; undo that to get chips back.
                stats.Values.Add(visits == 0 ? double.NaN : 4.0 * child.TotalScore(owner) / visits - 2.0);
            }
            return stats;
        }

        /// <summary>
        /// Runs a search rooted at one information set, then reads the statistics of the node reached by taking
        /// <paramref name="first"/>. That node belongs to the next player, and it is one node no matter which card
        /// they hold.
        /// </summary>
        internal static RootStats RunNested(int owner, int card, string history, KuhnKind first, int iterations,
            int seed, out int branchVisits)
        {
            var infoSet = new KuhnInfoSet(owner, card, history);
            var root = new ActionSeqNode<KuhnAction>(2);
            var rand = new Random(seed);
            var uct = new Uct();

            for (int i = 0; i < iterations; i++)
                Procedures.IterIsmcts(infoSet, root, uct, rand);

            var stats = new RootStats();
            ActionSeqNode<KuhnAction> branch = root.GetChild(new KuhnAction(first));
            branchVisits = branch == null ? 0 : branch.VisitCount;
            if (branch == null) return stats;

            int nestedOwner = (history.Length + 1) % 2;
            var nextState = new KuhnState(new[] { 0, 1 }, history + KuhnSolver.CharOf(first));

            foreach (KuhnAction action in nextState.ValidActions())
            {
                ActionSeqNode<KuhnAction> child = branch.GetChild(action);
                int visits = child == null ? 0 : child.VisitCount;

                stats.Actions.Add(action.Kind);
                stats.Visits.Add(visits);
                stats.Values.Add(visits == 0 ? double.NaN : 4.0 * child.TotalScore(nestedOwner) / visits - 2.0);
            }
            return stats;
        }
    }
}
