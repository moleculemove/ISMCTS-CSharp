using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Ismcts;
using Ismcts.Samples;

namespace Ismcts.Bench
{
    internal static class Program
    {
        private static void Main(string[] args)
        {
            Console.WriteLine("C# port of java-mcts  |  " + Environment.Version + "  |  cores " + Environment.ProcessorCount);

            // The deep dive on Kuhn poker is opt-in because it takes a few minutes; everything else is quick.
            if (args.Length > 0 && args[0] == "kuhn")
            {
                KuhnAnalysis.RunAll();
                return;
            }
            if (args.Length > 0 && args[0] == "solver")
            {
                KuhnAnalysis.VerifySolverOnly();
                return;
            }
            if (args.Length > 0 && args[0] == "compare")
            {
                KuhnCompare.RunAll();
                return;
            }

            Sanity();

            Console.WriteLine();
            Console.WriteLine("=== closed-loop MCTS on mancala (1000 ms per search) ===");
            foreach (int threads in new[] { 1, 2, 4, 8 })
            {
                BenchMcts("MCTS-TP", new ClosedLoop.TreeParallel(), threads, 1000, 3, false);
                BenchMcts("MCTS-RP", new ClosedLoop.RootParallel(), threads, 1000, 3, false);
            }

            Console.WriteLine();
            Console.WriteLine("=== strength check: MCTS-TP (4 threads, 20 ms/move) vs random, 40 games ===");
            MctsVsRandom();

            Console.WriteLine();
            Console.WriteLine("=== transposition table on mancala (MCTS-TP, 2 threads) ===");
            BenchMcts("MCTS-TP", new ClosedLoop.TreeParallel(), 2, 1000, 3, true);

            Console.WriteLine();
            Console.WriteLine("=== ISMCTS on Kuhn poker (50 ms per decision, 4 threads, 200 decisions) ===");
            KuhnPolicy();

            Console.WriteLine();
            Console.WriteLine("=== ISMCTS throughput on Kuhn poker (500 ms per search) ===");
            foreach (int threads in new[] { 1, 2, 4, 8 })
            {
                BenchIsmcts("ISMCTS-TP", new Upstream.SingleObserver.TreeParallel(), threads, 500, 3);
                BenchIsmcts("ISMCTS-RP", new Upstream.SingleObserver.RootParallel(), threads, 500, 3);
            }
        }

        private static void Sanity()
        {
            var rand = new Random(1);

            // Random mancala playouts must always terminate with a score.
            for (int game = 0; game < 300; game++)
            {
                var state = new MancalaState();
                for (int ply = 0; ply < 400; ply++)
                {
                    if (state.Scores() != null) break;
                    List<ChooseHole> actions = state.ValidActions();
                    if (actions.Count == 0) throw new Exception("mancala deadlock");
                    state = actions[rand.Next(actions.Count)].ApplyToState(state);
                }
                if (state.Scores() == null) throw new Exception("mancala did not terminate");
            }

            // Random Kuhn playouts must always terminate with a score.
            for (int game = 0; game < 1000; game++)
            {
                int[] cards = { rand.Next(3), rand.Next(3) };
                while (cards[0] == cards[1]) cards[1] = rand.Next(3);

                var state = new KuhnState(cards, "");
                while (state.Scores() == null)
                {
                    List<KuhnAction> actions = state.ValidActions();
                    state = actions[rand.Next(actions.Count)].ApplyToState(state, rand);
                }
            }

            Console.WriteLine("sanity: 300 random mancala games and 1000 random Kuhn games terminated normally");
        }

        private static void BenchMcts(string name, IMcts mcts, int threads, int millis, int reps, bool useTable)
        {
            var parameters = new SearchParameters(0, millis, int.MaxValue, new Uct(), threads);
            var root = new MancalaState();

            // Warm up the JIT and the thread pool.
            for (int i = 0; i < 3; i++)
                mcts.Search<MancalaState, ChooseHole>(2, root, parameters, new Random(42), useTable);

            double sum = 0, best = 0;
            long nodes = 0;
            for (int i = 0; i < reps; i++)
            {
                SearchResults<ChooseHole> r = mcts.Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, new Random(i), useTable);
                double itersPerSec = 1000.0 * r.ItersPerThread * threads / r.Duration;
                sum += itersPerSec;
                best = Math.Max(best, itersPerSec);
                nodes += r.NumNodes;
            }

            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0,-8} threads={1}  iters/s: mean={2:N0} best={3:N0}  nodes={4:N0}",
                name, threads, sum / reps, best, nodes / reps));
        }

        private static void MctsVsRandom()
        {
            var search = new ClosedLoop.TreeParallel();
            var parameters = new SearchParameters(0, 20, int.MaxValue, new Uct(), 4);
            var rand = new Random(7);
            int wins = 0, losses = 0, draws = 0;

            for (int game = 0; game < 40; game++)
            {
                var state = new MancalaState();
                while (state.Scores() == null)
                {
                    List<ChooseHole> actions = state.ValidActions();
                    state = state.ActivePlayer == 0
                        ? search.Search<MancalaState, ChooseHole>(2, state, parameters, rand, false)
                            .BestAction.ApplyToState(state)
                        : actions[rand.Next(actions.Count)].ApplyToState(state);
                }

                double[] scores = state.Scores();
                if (scores[0] > 0.5) wins++;
                else if (scores[0] < 0.5) losses++;
                else draws++;
            }

            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "MCTS as player 0: {0} wins, {1} losses, {2} draws ({3:P0} win rate)", wins, losses, draws,
                (double)wins / 40));
        }

        private static void BenchIsmcts(string name, IIsmcts search, int threads, int millis, int reps)
        {
            var parameters = new SearchParameters(0, millis, int.MaxValue, new Uct(), threads);
            var infoSet = new KuhnInfoSet(0, 2, "");

            search.Search(2, infoSet, parameters, new Random(42));

            double sum = 0;
            for (int i = 0; i < reps; i++)
            {
                SearchResults<KuhnAction> r = search.Search(2, infoSet, parameters, new Random(i));
                sum += 1000.0 * r.ItersPerThread * threads / r.Duration;
            }

            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0,-10} threads={1}  iters/s: mean={2:N0}", name, threads, sum / reps));
        }

        /// <summary>Checks that ISMCTS finds the obvious correct play in Kuhn poker.</summary>
        private static void KuhnPolicy()
        {
            var search = new Upstream.SingleObserver.TreeParallel();
            var parameters = new SearchParameters(0, 50, int.MaxValue, new Uct(), 4);

            foreach (int card in new[] { 0, 1, 2 }) // J, Q, K
            {
                var counts = new Dictionary<KuhnKind, int>();
                const int decisions = 200;

                for (int i = 0; i < decisions; i++)
                {
                    var infoSet = new KuhnInfoSet(0, card, "");
                    KuhnAction best = search.Search(2, infoSet, parameters, new Random(i)).BestAction;
                    counts[best.Kind] = counts.TryGetValue(best.Kind, out int c) ? c + 1 : 1;
                }

                string breakdown = "";
                foreach (KeyValuePair<KuhnKind, int> pair in counts)
                    breakdown += string.Format(CultureInfo.InvariantCulture, "{0}={1:P0}  ", pair.Key,
                        (double)pair.Value / decisions);

                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "player 0 holding {0}: {1}", KuhnState.Alphabet[card], breakdown.TrimEnd()));
            }
        }
    }
}
