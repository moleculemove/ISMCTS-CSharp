using System;
using System.Collections.Generic;
using System.Globalization;
using Ismcts;

namespace Ismcts.Samples
{
    /// <summary>
    /// Kuhn poker with information set MCTS: first the action distribution at player 0's three opening information
    /// sets, then one hand against a uniform random opponent.
    /// Run with: dotnet run -c Release --project samples/Ismcts.Sample.KuhnPoker
    /// </summary>
    internal static class Program
    {
        private const int Iterations = 30000;

        private static void Main()
        {
            var parameters = new SearchParameters(0, 2000, Iterations, new Uct(), 1);
            var searcher = new Ismcts.SingleObserver.RootParallel();

            Console.WriteLine("=== player 0's opening information sets, " + Iterations + " iterations each ===");
            Console.WriteLine("share = fraction of iterations that chose the action (the search's average strategy)");
            Console.WriteLine("value = mean simulated return in chips; it is biased by the uniform random playout, so read it");
            Console.WriteLine("        as a ranking between actions, not as chips won");
            Console.WriteLine();

            for (int card = 0; card < 3; card++)
            {
                var infoSet = new KuhnInfoSet(0, card, "");
                SearchResults<KuhnAction> results = searcher
                    .Search<KuhnState, KuhnAction>(2, infoSet, parameters, new Random(1000 + card));

                Console.Write("P0 holding " + KuhnState.Alphabet[card] + ":");
                foreach (KuhnAction action in infoSet.ValidActions())
                {
                    int visits = 0, total = 0;
                    double value = double.NaN;

                    if (results.ActionVisits != null)
                    {
                        foreach (int count in results.ActionVisits.Values) total += count;
                        results.ActionVisits.TryGetValue(action, out visits);
                    }
                    if (results.ActionValues != null) results.ActionValues.TryGetValue(action, out value);

                    double share = total == 0 ? 0 : 100.0 * visits / total;

                    // ActionValues is reported in the [0, 1] scale the search uses internally; Kuhn's own scores are
                    // chips in [-2, 2], so undo the shift and the scale.
                    double chips = 4.0 * value - 2.0;

                    Console.Write(string.Format(CultureInfo.InvariantCulture,
                        "   {0} {1,5:F1}%  {2,6:F2} chips", Name(action.Kind), share, chips));
                }
                Console.WriteLine();
            }

            Console.WriteLine();
            Console.WriteLine("UCT settles on nearly one action per information set, so this is not Kuhn's mixed equilibrium");
            Console.WriteLine("(which bets K 100% and never bluffs with Q). See the measurements section of the README.");
            Console.WriteLine();
            Console.WriteLine("=== one hand: player 0 = ISMCTS, player 1 = uniform random ===");

            int[] deck = Shuffle(new Random(4242));
            var state = new KuhnState(deck, "");
            Console.WriteLine("P0 holds " + KuhnState.Alphabet[deck[0]] + ", P1 holds " + KuhnState.Alphabet[deck[1]]);

            while (state.Scores() == null)
            {
                List<KuhnAction> actions = state.ValidActions();
                KuhnAction chosen;

                if (state.ActivePlayer == 0)
                {
                    var infoSet = new KuhnInfoSet(0, deck[0], state.History);
                    SearchResults<KuhnAction> results = searcher
                        .Search<KuhnState, KuhnAction>(2, infoSet, parameters, new Random(state.History.Length + 11));
                    chosen = results.BestAction;
                }
                else
                {
                    chosen = actions[new Random(state.History.Length + 99).Next(actions.Count)];
                }

                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "  history '{0}': P{1} {2}", state.History, state.ActivePlayer, Name(chosen.Kind)));
                state = state.With(chosen.Kind);
            }

            double[] scores = state.Scores();
            double net0 = 4.0 * scores[0] - 2.0;
            Console.WriteLine("final history '" + state.History + "': player 0 " +
                (net0 >= 0 ? "+" : "") + net0.ToString("F0", CultureInfo.InvariantCulture) + " chips");
        }

        private static int[] Shuffle(Random rand)
        {
            var cards = new[] { 0, 1, 2 };
            for (int i = cards.Length - 1; i > 0; i--)
            {
                int j = rand.Next(i + 1);
                int swap = cards[i];
                cards[i] = cards[j];
                cards[j] = swap;
            }
            return cards;
        }

        private static string Name(KuhnKind kind)
        {
            switch (kind)
            {
                case KuhnKind.Check: return "check";
                case KuhnKind.Bet: return "bet";
                case KuhnKind.Fold: return "fold";
                default: return "call";
            }
        }
    }
}
