using System;
using System.Collections.Generic;
using Ismcts;

namespace Ismcts.Samples
{
    /// <summary>
    /// A tiny imperfect-information game used to exercise ISMCTS: Kuhn poker.
    /// Three cards (J, Q, K) are shuffled; each player antes 1 and receives one card; the remaining card is unseen.
    /// Player 0 may check or bet 1. Facing a bet, a player may fold or call. Showdown goes to the higher card.
    /// Only the cards are hidden, every action is public, so this is a plain ISMCTS game rather than MO-ISMCTS.
    /// </summary>
    public enum KuhnKind { Check, Bet, Fold, Call }

    public sealed class KuhnAction : IStochasticAction<KuhnState>, IObservableAction<KuhnState>, IEquatable<KuhnAction>
    {
        public KuhnAction(KuhnKind kind) => Kind = kind;

        public KuhnKind Kind { get; }

        public KuhnState ApplyToState(KuhnState state, Random rand) => state.With(Kind);

        /// <summary>Every action in Kuhn poker is public, so every observer sees it as itself.</summary>
        public object Observe(KuhnState context, int observer) => this;

        public bool Equals(KuhnAction other) => other != null && Kind == other.Kind;
        public override bool Equals(object obj) => Equals(obj as KuhnAction);
        public override int GetHashCode() => (int)Kind;
        public override string ToString() => Kind.ToString().ToLowerInvariant();
    }

    /// <summary>A logically immutable Kuhn state: the two hole cards plus the public history of actions.</summary>
    public sealed class KuhnState : IInformationState<KuhnAction>
    {
        public const string Alphabet = "JQK";

        public KuhnState(int[] cards, string history)
        {
            Cards = cards;
            History = history;
        }

        /// <summary>Hole cards by player index.</summary>
        public int[] Cards { get; }

        /// <summary>Public actions so far: k = check, b = bet, f = fold, c = call.</summary>
        public string History { get; }

        private readonly string[] _infoSetKeys = new string[2];

        public int ActivePlayer => History.Length % 2;

        /// <summary>
        /// A player's information set in Kuhn poker is their own card plus the public history. Both elements are fixed
        /// for the lifetime of the state, so the key is built once per state and player.
        /// </summary>
        public string InfoSetKey(int player)
        {
            string key = _infoSetKeys[player];
            if (key == null)
            {
                key = player + "|" + Alphabet[Cards[player]] + "|" + History;
                _infoSetKeys[player] = key;
            }
            return key;
        }

        public KuhnState With(KuhnKind kind)
        {
            char c = kind == KuhnKind.Check ? 'k' : kind == KuhnKind.Bet ? 'b' : kind == KuhnKind.Fold ? 'f' : 'c';
            return new KuhnState(Cards, History + c);
        }

        private static bool IsTerminal(string history) =>
            history == "kk" || history == "bf" || history == "bc" || history == "kbf" || history == "kbc";

        public List<KuhnAction> ValidActions()
        {
            if (IsTerminal(History)) return new List<KuhnAction>();

            var actions = new List<KuhnAction>(2);
            switch (History)
            {
                case "":
                case "k":
                    actions.Add(new KuhnAction(KuhnKind.Check));
                    actions.Add(new KuhnAction(KuhnKind.Bet));
                    break;
                default: // "b" or "kb": facing a bet
                    actions.Add(new KuhnAction(KuhnKind.Fold));
                    actions.Add(new KuhnAction(KuhnKind.Call));
                    break;
            }
            return actions;
        }

        public double[] Scores()
        {
            if (!IsTerminal(History)) return null;

            int c0 = Contribution(0), c1 = Contribution(1);

            // "bf" and "kbf" end with a fold; the showdowns end with the higher card winning (there are no ties).
            bool p0Wins = History == "bf" || (History != "kbf" && Cards[0] > Cards[1]);

            // Net chips for each player, shifted and scaled into [0, 1] for UCT.
            double net0 = p0Wins ? c1 : -c0;
            double net1 = p0Wins ? -c1 : c0;
            return new[] { (net0 + 2.0) / 4.0, (net1 + 2.0) / 4.0 };
        }

        /// <summary>Chips this player has put in: the ante plus every bet or call they made.</summary>
        private int Contribution(int player)
        {
            int chips = 1;
            int actor = 0;
            foreach (char action in History)
            {
                if ((action == 'b' || action == 'c') && actor == player) chips++;
                actor = 1 - actor;
            }
            return chips;
        }

        public override string ToString() =>
            $"P0={Alphabet[Cards[0]]} P1={Alphabet[Cards[1]]} history='{History}'";
    }

    /// <summary>
    /// What one player knows: their own card and the public history. Determinization samples the opponent's card
    /// uniformly from the two cards the player has not seen.
    /// </summary>
    public sealed class KuhnInfoSet : IInfoSet<KuhnState, KuhnAction>
    {
        public KuhnInfoSet(int owner, int ownCard, string history)
        {
            Owner = owner;
            OwnCard = ownCard;
            History = history;
        }

        public int Owner { get; }
        public int OwnCard { get; }
        public string History { get; }

        public KuhnState Determinize(Random rand)
        {
            // The owner cannot see the other two cards, so either could be in the opponent's hand.
            int first = (OwnCard + 1) % 3;
            int second = (OwnCard + 2) % 3;
            int opponentCard = rand.Next(2) == 0 ? first : second;

            var cards = new int[2];
            cards[Owner] = OwnCard;
            cards[1 - Owner] = opponentCard;
            return new KuhnState(cards, History);
        }

        public List<KuhnAction> ValidActions() =>
            new KuhnState(new[] { 0, 1 }, History).ValidActions();
    }
}
