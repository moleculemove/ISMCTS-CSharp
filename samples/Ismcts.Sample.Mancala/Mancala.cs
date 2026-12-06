using System;
using System.Collections.Generic;
using Ismcts;

namespace Ismcts.Samples
{
    /// <summary>An action in mancala: pick up the pieces in one hole.</summary>
    public sealed class ChooseHole : IDeterministicAction<MancalaState>, IEquatable<ChooseHole>
    {
        public ChooseHole(int hole) => Hole = hole;

        public int Hole { get; }

        public MancalaState ApplyToState(MancalaState state)
        {
            // Pick up the pieces in the chosen hole.
            int remainingPieces = state.Holes[Hole];
            state.Holes[Hole] = 0;
            int currentHole = Hole;

            // Deposit them one by one counter-clockwise, skipping the opponent's store.
            while (remainingPieces > 0)
            {
                currentHole++;
                if (currentHole == 6)
                {
                    if (Hole > 6) currentHole = 7;
                }
                else if (currentHole == 13)
                {
                    if (Hole < 6) currentHole = 0;
                }
                else if (currentHole == 14)
                {
                    currentHole = 0;
                }

                state.Holes[currentHole]++;
                remainingPieces--;
            }

            // Pass the turn (overridden below if a store was landed on).
            state.ActivePlayer = state.ActivePlayer == 0 ? 1 : 0;

            // Capture, or take another turn.
            if (currentHole <= 5)
            {
                if (Hole < 6 && state.Holes[currentHole] == 1)
                {
                    state.Holes[6] += 1 + state.Holes[12 - currentHole];
                    state.Holes[currentHole] = 0;
                    state.Holes[12 - currentHole] = 0;
                }
            }
            else if (currentHole == 6)
            {
                state.ActivePlayer = 0;
            }
            else if (currentHole <= 12)
            {
                if (Hole > 6 && state.Holes[currentHole] == 1)
                {
                    state.Holes[13] += 1 + state.Holes[12 - currentHole];
                    state.Holes[currentHole] = 0;
                    state.Holes[12 - currentHole] = 0;
                }
            }
            else
            {
                state.ActivePlayer = 1;
            }

            // If one side has been cleared, sweep the remaining pieces into the appropriate store.
            int count0 = 0, count1 = 0;
            for (int i = 0; i < 6; i++) count0 += state.Holes[i];
            for (int i = 7; i < 13; i++) count1 += state.Holes[i];

            if (count0 == 0 && count1 != 0)
            {
                state.Holes[13] += count1;
                for (int i = 7; i < 13; i++) state.Holes[i] = 0;
            }
            else if (count1 == 0 && count0 != 0)
            {
                state.Holes[6] += count0;
                for (int i = 0; i < 6; i++) state.Holes[i] = 0;
            }

            return state;
        }

        public bool Equals(ChooseHole other) => other != null && Hole == other.Hole;
        public override bool Equals(object obj) => Equals(obj as ChooseHole);
        public override int GetHashCode() => Hole;
        public override string ToString() => "hole " + Hole;
    }

    /// <summary>A mancala board: 14 holes, 6 per player plus a store each.</summary>
    public sealed class MancalaState : IVisibleState<MancalaState, ChooseHole>
    {
        public MancalaState()
        {
            ActivePlayer = 0;
            Holes = new[] { 4, 4, 4, 4, 4, 4, 0, 4, 4, 4, 4, 4, 4, 0 };
        }

        public MancalaState(MancalaState state)
        {
            ActivePlayer = state.ActivePlayer;
            Holes = (int[])state.Holes.Clone();
        }

        public int ActivePlayer { get; set; }

        /// <summary>The 14 holes, numbered counter-clockwise from player 0's first hole. Hole 6 and 13 are the stores.</summary>
        public int[] Holes { get; }

        public List<ChooseHole> ValidActions()
        {
            var actions = new List<ChooseHole>(6);
            int from = ActivePlayer == 0 ? 0 : 7;
            for (int i = from; i < from + 6; i++)
                if (Holes[i] > 0) actions.Add(new ChooseHole(i));
            return actions;
        }

        public double[] Scores()
        {
            int onBoard = 0;
            for (int i = 0; i < 6; i++) onBoard += Holes[i];
            for (int i = 7; i < 13; i++) onBoard += Holes[i];

            if (Holes[6] > Holes[13] + onBoard) return new[] { 1.0, 0.0 };
            if (Holes[13] > Holes[6] + onBoard) return new[] { 0.0, 1.0 };
            if (Holes[6] == Holes[13] && onBoard == 0) return new[] { 0.5, 0.5 };
            return null;
        }

        public MancalaState Copy() => new MancalaState(this);

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (!(obj is MancalaState other)) return false;
            if (ActivePlayer != other.ActivePlayer) return false;
            for (int i = 0; i < 14; i++)
                if (Holes[i] != other.Holes[i]) return false;
            return true;
        }

        public override int GetHashCode()
        {
            int hash = ActivePlayer;
            for (int i = 0; i < 14; i++) hash = hash * 31 + Holes[i];
            return hash;
        }

        public override string ToString() => string.Join(",", Holes);
    }
}
