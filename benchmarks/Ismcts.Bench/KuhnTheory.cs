using System;
using System.Collections.Generic;
using Ismcts.Samples;

namespace Ismcts.Bench
{
    /// <summary>
    /// A behavioural strategy for Kuhn poker, keyed by (player, own card, public history, action).
    /// Probabilities at every information set of a player must sum to one for the strategy to be well formed.
    /// </summary>
    internal sealed class KuhnStrategy
    {
        private static readonly KuhnKind[] CheckBet = { KuhnKind.Check, KuhnKind.Bet };
        private static readonly KuhnKind[] FoldCall = { KuhnKind.Fold, KuhnKind.Call };

        private readonly Dictionary<string, double> _probs = new Dictionary<string, double>();

        /// <summary>The two actions available at a decision point, aggressive action last.</summary>
        public static KuhnKind[] ActionsFor(string history)
        {
            if (history == "" || history == "k") return CheckBet;
            return FoldCall;
        }

        /// <summary>All non-terminal histories in the game tree.</summary>
        public static readonly string[] DecisionHistories = { "", "k", "b", "kb" };

        public void Set(int player, int card, string history, KuhnKind action, double prob) =>
            _probs[Key(player, card, history, action)] = prob;

        public double Get(int player, int card, string history, KuhnKind action) =>
            _probs.TryGetValue(Key(player, card, history, action), out double prob) ? prob : 0.0;

        /// <summary>Checks that every single information set of the game has a normalised distribution.</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            for (int player = 0; player < 2; player++)
            {
                foreach (string history in DecisionHistories)
                {
                    if (history.Length % 2 != player) continue;

                    for (int card = 0; card < 3; card++)
                    {
                        double sum = 0;
                        foreach (KuhnKind action in ActionsFor(history)) sum += Get(player, card, history, action);

                        if (Math.Abs(sum - 1.0) > 1e-9)
                        {
                            problems.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "P{0} holding {1} at '{2}' sums to {3:F3}", player, KuhnState.Alphabet[card],
                                history, sum));
                        }
                    }
                }
            }
            return problems;
        }

        private static string Key(int player, int card, string history, KuhnKind action) =>
            player.ToString() + "/" + KuhnState.Alphabet[card] + "/" + history + "/" + ((int)action).ToString();

        /// <summary>A strategy that takes player 0's behaviour from <paramref name="first"/> and player 1's from the second.</summary>
        public static KuhnStrategy Combine(KuhnStrategy first, KuhnStrategy second)
        {
            var combined = new KuhnStrategy();
            for (int player = 0; player < 2; player++)
            {
                KuhnStrategy source = player == 0 ? first : second;
                foreach (string history in DecisionHistories)
                {
                    if (history.Length % 2 != player) continue;

                    for (int card = 0; card < 3; card++)
                        foreach (KuhnKind action in ActionsFor(history))
                            combined.Set(player, card, history, action, source.Get(player, card, history, action));
                }
            }
            return combined;
        }

        public static string InfoSetKey(int player, int card, string history) =>
            "P" + player.ToString() + " " + KuhnState.Alphabet[card] + " @ '" + history + "'";
    }

    /// <summary>
    /// Exact analysis of Kuhn poker. The game is small enough (6 deals, 12 information sets) that expected values,
    /// best responses and exploitability can be computed by enumeration instead of estimated by simulation.
    /// </summary>
    internal static class KuhnSolver
    {
        public const double DealWeight = 1.0 / 6.0;

        /// <summary>The six ordered deals, each equally likely.</summary>
        public static int[][] Deals()
        {
            var deals = new int[6][];
            int n = 0;
            for (int first = 0; first < 3; first++)
            {
                for (int second = 0; second < 3; second++)
                {
                    if (first != second) deals[n++] = new[] { first, second };
                }
            }
            return deals;
        }

        public static bool IsTerminal(string history) =>
            history == "kk" || history == "bf" || history == "bc" || history == "kbf" || history == "kbc";

        /// <summary>Net chips won by player 0 in a terminal history.</summary>
        public static int Net0(int[] cards, string history)
        {
            switch (history)
            {
                case "bf": return 1;                          // player 1 folded to player 0's bet
                case "kbf": return -1;                        // player 0 folded to player 1's bet
                case "kk": return cards[0] > cards[1] ? 1 : -1;   // showdown for the antes
                default: return cards[0] > cards[1] ? 2 : -2;     // showdown after a bet and a call
            }
        }

        public static char CharOf(KuhnKind kind)
        {
            switch (kind)
            {
                case KuhnKind.Check: return 'k';
                case KuhnKind.Bet: return 'b';
                case KuhnKind.Fold: return 'f';
                default: return 'c';
            }
        }

        public static KuhnKind KindOf(char c)
        {
            switch (c)
            {
                case 'k': return KuhnKind.Check;
                case 'b': return KuhnKind.Bet;
                case 'f': return KuhnKind.Fold;
                default: return KuhnKind.Call;
            }
        }

        /// <summary>Expected chips per hand for player 0 when both players follow <paramref name="sigma"/>.</summary>
        public static double Value0(KuhnStrategy sigma)
        {
            double total = 0;
            foreach (int[] cards in Deals())
                total += DealWeight * Payoff(0, cards, "", sigma, null);
            return total;
        }

        /// <summary>
        /// The value of <paramref name="history"/> to <paramref name="player"/>. When <paramref name="br"/> is given it
        /// overrides <paramref name="sigma"/> at that player's own information sets, which is how best responses are
        /// evaluated. The opponent's actions always come from <paramref name="sigma"/>.
        /// </summary>
        private static double Payoff(int player, int[] cards, string history, KuhnStrategy sigma,
            Dictionary<string, KuhnKind> br)
        {
            if (IsTerminal(history))
                return player == 0 ? Net0(cards, history) : -Net0(cards, history);

            int actor = history.Length % 2;

            if (br != null && actor == player)
            {
                KuhnKind forced = br[KuhnStrategy.InfoSetKey(player, cards[player], history)];
                return Payoff(player, cards, history + CharOf(forced), sigma, br);
            }

            double sum = 0;
            foreach (KuhnKind action in KuhnStrategy.ActionsFor(history))
            {
                double prob = sigma.Get(actor, cards[actor], history, action);
                if (prob > 0) sum += prob * Payoff(player, cards, history + CharOf(action), sigma, br);
            }
            return sum;
        }

        /// <summary>
        /// The probability, under <paramref name="sigma"/>, that the opponent plays the actions in
        /// <paramref name="history"/> up to that point while holding <paramref name="cards"/>[opponent].
        /// </summary>
        public static double OpponentReach(int player, int[] cards, string history, KuhnStrategy sigma)
        {
            double reach = 1;
            for (int i = 0; i < history.Length && reach > 0; i++)
            {
                int actor = i % 2;
                if (actor == player) continue;
                reach *= sigma.Get(actor, cards[actor], history.Substring(0, i), KindOf(history[i]));
            }
            return reach;
        }

        /// <summary>
        /// The value of taking <paramref name="action"/> at an information set, given that the opponent has played to
        /// this information set with <paramref name="sigma"/>'s probabilities. Chips per hand, conditioned on being at
        /// the information set.
        /// </summary>
        public static double ActionValue(int player, int card, string history, KuhnKind action, KuhnStrategy sigma)
        {
            double weighted = 0, mass = 0;
            foreach (int[] cards in Deals())
            {
                if (cards[player] != card) continue;

                double weight = DealWeight * OpponentReach(player, cards, history, sigma);
                if (weight <= 0) continue;

                weighted += weight * Payoff(player, cards, history + CharOf(action), sigma, null);
                mass += weight;
            }
            return mass <= 0 ? double.NaN : weighted / mass;
        }

        /// <summary>
        /// The most chips <paramref name="player"/> can guarantee against <paramref name="sigma"/> by choosing the best
        /// action at each of their information sets. Exact, by backward induction over the information tree.
        /// </summary>
        public static double BestResponseValue(int player, KuhnStrategy sigma)
        {
            var br = new Dictionary<string, KuhnKind>();

            var histories = new List<string>();
            foreach (string history in KuhnStrategy.DecisionHistories)
                if (history.Length % 2 == player) histories.Add(history);

            // Deepest information sets first, so shallower ones can use the choices already fixed below them.
            histories.Sort((left, right) => right.Length.CompareTo(left.Length));

            foreach (string history in histories)
            {
                for (int card = 0; card < 3; card++)
                {
                    KuhnKind best = default(KuhnKind);
                    double bestValue = double.NegativeInfinity;

                    foreach (KuhnKind action in KuhnStrategy.ActionsFor(history))
                    {
                        double value = 0;
                        foreach (int[] cards in Deals())
                        {
                            if (cards[player] != card) continue;

                            double weight = DealWeight * OpponentReach(player, cards, history, sigma);
                            if (weight <= 0) continue;

                            value += weight * Payoff(player, cards, history + CharOf(action), sigma, br);
                        }

                        if (value > bestValue)
                        {
                            bestValue = value;
                            best = action;
                        }
                    }

                    br[KuhnStrategy.InfoSetKey(player, card, history)] = best;
                }
            }

            double total = 0;
            foreach (int[] cards in Deals())
                total += DealWeight * Payoff(player, cards, "", sigma, br);
            return total;
        }

        /// <summary>
        /// How many chips per hand <paramref name="sigma"/> loses to a perfect adversary: zero exactly when the
        /// strategy pair is a Nash equilibrium. Reported as the average of both players' gains over the game value.
        /// </summary>
        public static double Exploitability(KuhnStrategy sigma, out double value0)
        {
            value0 = Value0(sigma);
            double br0 = BestResponseValue(0, sigma);
            double br1 = BestResponseValue(1, sigma);
            return ((br0 - value0) + (br1 + value0)) / 2.0;
        }
    }

    /// <summary>
    /// The known Nash equilibrium family of Kuhn poker. Player 0 bets J with alpha, K with 3*alpha and never with Q
    /// for any alpha in [0, 1/3]; player 1 calls a bet with Q one third of the time and bluffs a checked Q one third
    /// of the time. The classic choice alpha = 1/3 is used here, which makes player 0 always bet K.
    /// </summary>
    internal static class KuhnEquilibrium
    {
        public const double Alpha = 1.0 / 3.0;

        public static KuhnStrategy Create()
        {
            var sigma = new KuhnStrategy();

            // Player 0 opens: bluff J with alpha, bet K with 3*alpha (always, for alpha = 1/3), never bet Q.
            sigma.Set(0, 0, "", KuhnKind.Bet, Alpha);
            sigma.Set(0, 0, "", KuhnKind.Check, 1 - Alpha);
            sigma.Set(0, 1, "", KuhnKind.Bet, 0);
            sigma.Set(0, 1, "", KuhnKind.Check, 1);
            sigma.Set(0, 2, "", KuhnKind.Bet, 3 * Alpha);
            sigma.Set(0, 2, "", KuhnKind.Check, 1 - 3 * Alpha);

            // Player 0 facing a bet after checking: fold J, call Q with alpha + 1/3, call K.
            sigma.Set(0, 0, "kb", KuhnKind.Fold, 1);
            sigma.Set(0, 0, "kb", KuhnKind.Call, 0);
            sigma.Set(0, 1, "kb", KuhnKind.Fold, 1 - (Alpha + 1.0 / 3.0));
            sigma.Set(0, 1, "kb", KuhnKind.Call, Alpha + 1.0 / 3.0);
            sigma.Set(0, 2, "kb", KuhnKind.Fold, 0);
            sigma.Set(0, 2, "kb", KuhnKind.Call, 1);

            // Player 1 facing a bet: fold J, call Q one third, call K.
            sigma.Set(1, 0, "b", KuhnKind.Fold, 1);
            sigma.Set(1, 0, "b", KuhnKind.Call, 0);
            sigma.Set(1, 1, "b", KuhnKind.Fold, 2.0 / 3.0);
            sigma.Set(1, 1, "b", KuhnKind.Call, 1.0 / 3.0);
            sigma.Set(1, 2, "b", KuhnKind.Fold, 0);
            sigma.Set(1, 2, "b", KuhnKind.Call, 1);

            // Player 1 facing a check: bluff J one third (a J cannot win a showdown), check Q, bet K.
            sigma.Set(1, 0, "k", KuhnKind.Bet, 1.0 / 3.0);
            sigma.Set(1, 0, "k", KuhnKind.Check, 2.0 / 3.0);
            sigma.Set(1, 1, "k", KuhnKind.Bet, 0);
            sigma.Set(1, 1, "k", KuhnKind.Check, 1);
            sigma.Set(1, 2, "k", KuhnKind.Bet, 1);
            sigma.Set(1, 2, "k", KuhnKind.Check, 0);

            return sigma;
        }

        /// <summary>A strategy that picks uniformly at random at every information set.</summary>
        public static KuhnStrategy Uniform()
        {
            var sigma = new KuhnStrategy();
            for (int player = 0; player < 2; player++)
            {
                foreach (string history in KuhnStrategy.DecisionHistories)
                {
                    if (history.Length % 2 != player) continue;

                    for (int card = 0; card < 3; card++)
                    {
                        foreach (KuhnKind action in KuhnStrategy.ActionsFor(history))
                            sigma.Set(player, card, history, action, 0.5);
                    }
                }
            }
            return sigma;
        }

        /// <summary>A pure strategy that always takes the aggressive action.</summary>
        public static KuhnStrategy AlwaysAggressive()
        {
            var sigma = new KuhnStrategy();
            for (int player = 0; player < 2; player++)
            {
                foreach (string history in KuhnStrategy.DecisionHistories)
                {
                    if (history.Length % 2 != player) continue;

                    for (int card = 0; card < 3; card++)
                    {
                        KuhnKind[] actions = KuhnStrategy.ActionsFor(history);
                        sigma.Set(player, card, history, actions[0], 0);
                        sigma.Set(player, card, history, actions[1], 1);
                    }
                }
            }
            return sigma;
        }
    }
}
