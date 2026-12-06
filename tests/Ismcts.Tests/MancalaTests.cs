// FINDINGS:
// 1. The brief expected the board after a single sow from hole 0 to be
//    {0,5,5,5,5,5,0,...}, but the implementation deposits the four picked-up stones into
//    holes 1..4, so hole 5 keeps its initial 4. The test asserts the actual board.
// 2. The "sweep" scenario from the brief (player 0 only has one stone in hole 0) clears
//    player 0's side through a capture: the stone lands in hole 1, which makes it a single
//    stone on an empty own hole, so it is captured together with hole 11. With hole 11 empty
//    this adds exactly one stone to store 6 and leaves all of player 1's stones to be swept
//    into store 13. The test asserts the full resulting board.

using System;
using System.Collections.Generic;
using System.Linq;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    public class MancalaTests
    {
        private static readonly int[] InitialHoles = { 4, 4, 4, 4, 4, 4, 0, 4, 4, 4, 4, 4, 4, 0 };

        private static MancalaState MakeState(int activePlayer, int[] holes)
        {
            var state = new MancalaState();
            Array.Copy(holes, state.Holes, 14);
            state.ActivePlayer = activePlayer;
            return state;
        }

        private static int[] Holes(MancalaState state) => state.Holes.ToArray();

        private static void AssertScores(double[] expected, double[] actual)
        {
            Assert.NotNull(actual);
            Assert.Equal(expected.Length, actual.Length);
            for (int i = 0; i < expected.Length; i++)
                Assert.Equal(expected[i], actual[i], 12);
        }

        [Fact]
        public void InitialBoard_HasStandardLayout_AndReturnsSixActionsForPlayerZero()
        {
            var state = new MancalaState();

            Assert.Equal(InitialHoles, Holes(state));
            Assert.Equal(0, state.ActivePlayer);

            List<ChooseHole> actions = state.ValidActions();
            Assert.Equal(6, actions.Count);
            Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, actions.Select(a => a.Hole).ToArray());

            Assert.Null(state.Scores());
        }

        [Fact]
        public void Copy_IsDeep_AndModifyingCloneLeavesOriginalUnchanged()
        {
            var original = new MancalaState();
            MancalaState copy = original.Copy();

            Assert.NotSame(original, copy);
            Assert.NotSame(original.Holes, copy.Holes);

            copy.Holes[0] = 9;
            copy.ActivePlayer = 1;

            Assert.Equal(4, original.Holes[0]);
            Assert.Equal(0, original.ActivePlayer);
            Assert.Equal(InitialHoles, Holes(original));
        }

        [Fact]
        public void SowHoleZero_DistributesStonesAndPassesTurnToPlayerOne()
        {
            var state = new MancalaState();

            new ChooseHole(0).ApplyToState(state);

            // The four stones land in holes 1..4, so hole 5 keeps its initial 4 (see FINDINGS 1).
            Assert.Equal(new[] { 0, 5, 5, 5, 5, 4, 0, 4, 4, 4, 4, 4, 4, 0 }, Holes(state));
            Assert.Equal(1, state.ActivePlayer);
        }

        [Fact]
        public void SowHoleTwo_EndsInOwnStore_AndKeepsPlayerZeroActive()
        {
            var state = new MancalaState();

            new ChooseHole(2).ApplyToState(state);

            Assert.Equal(0, state.Holes[2]);
            Assert.Equal(1, state.Holes[6]);
            Assert.Equal(0, state.ActivePlayer);
        }

        [Fact]
        public void SowLandingInEmptyOwnHole_CapturesTheOppositeHole()
        {
            // Hole 0 holds 4 stones, so the last stone lands in hole 4 (currently empty).
            // Hole 8 holds 3 stones and is opposite hole 4; hole 7 keeps player 1's side alive
            // so the end-of-move sweep does not trigger.
            var state = MakeState(0, new[] { 4, 0, 0, 0, 0, 0, 0, 1, 3, 0, 0, 0, 0, 0 });

            new ChooseHole(0).ApplyToState(state);

            Assert.Equal(new[] { 0, 1, 1, 1, 0, 0, 4, 1, 0, 0, 0, 0, 0, 0 }, Holes(state));
            Assert.Equal(4, state.Holes[6]);   // 1 captured stone + 3 from the opposite hole
            Assert.Equal(0, state.Holes[4]);
            Assert.Equal(0, state.Holes[8]);
            Assert.Equal(1, state.ActivePlayer);
        }

        [Fact]
        public void ClearingOneSide_SweepsRemainingStonesIntoOpponentsStore()
        {
            // Player 0 has a single stone in hole 0. It lands in hole 1, which makes it a lone
            // stone on an empty own hole, so hole 1 and the empty opposite hole 11 are captured.
            // Player 0's side is then empty and player 1's remaining five stones are swept into
            // store 13.
            var state = MakeState(0, new[] { 1, 0, 0, 0, 0, 0, 0, 2, 1, 2, 0, 0, 0, 0 });

            new ChooseHole(0).ApplyToState(state);

            Assert.Equal(new[] { 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 5 }, Holes(state));
            Assert.Equal(1, state.Holes[6]);    // the captured lone stone
            Assert.Equal(5, state.Holes[13]);   // player 1's swept stones (2 + 1 + 2)
            Assert.Equal(1, state.ActivePlayer);
        }

        [Fact]
        public void Scores_WhenPlayerZeroAhead_ReportsWin()
        {
            var state = MakeState(0, new[] { 0, 0, 0, 0, 0, 0, 25, 0, 0, 0, 0, 0, 0, 23 });

            AssertScores(new[] { 1.0, 0.0 }, state.Scores());
        }

        [Fact]
        public void Scores_WhenPlayerOneAhead_ReportsLoss()
        {
            var state = MakeState(0, new[] { 0, 0, 0, 0, 0, 0, 23, 0, 0, 0, 0, 0, 0, 25 });

            AssertScores(new[] { 0.0, 1.0 }, state.Scores());
        }

        [Fact]
        public void Scores_WhenStoresAreEqualAndBoardEmpty_ReportsDraw()
        {
            var state = MakeState(0, new[] { 0, 0, 0, 0, 0, 0, 24, 0, 0, 0, 0, 0, 0, 24 });

            AssertScores(new[] { 0.5, 0.5 }, state.Scores());
        }

        [Fact]
        public void Scores_WithStonesStillOnBoard_IsNull()
        {
            var state = new MancalaState();

            Assert.Null(state.Scores());
        }

        [Fact]
        public void ValidActions_WhenOwnSideIsEmpty_IsEmpty()
        {
            var state = MakeState(0, new[] { 0, 0, 0, 0, 0, 0, 10, 1, 1, 0, 0, 0, 0, 10 });

            Assert.Empty(state.ValidActions());
        }

        [Fact]
        public void ValidActions_ForPlayerOne_ReturnsOnlyNonEmptyHolesOnTheRightSide()
        {
            var state = MakeState(1, new[] { 0, 0, 0, 0, 0, 0, 10, 1, 0, 2, 0, 3, 0, 10 });

            int[] holes = state.ValidActions().Select(a => a.Hole).ToArray();

            Assert.Equal(new[] { 7, 9, 11 }, holes);
        }

        [Fact]
        public void Equals_WithSameBoardAndPlayer_IsTrueAndHashMatches()
        {
            var first = new MancalaState();
            var second = new MancalaState();

            Assert.True(first.Equals(second));
            Assert.Equal(first.GetHashCode(), second.GetHashCode());

            second.Holes[3] = 7;
            Assert.False(first.Equals(second));
        }

        [Fact]
        public void Equals_WithDifferentActivePlayer_IsFalse()
        {
            var first = new MancalaState();
            var second = new MancalaState { ActivePlayer = 1 };

            Assert.False(first.Equals(second));
        }

        [Fact]
        public void SowingFromTheLastHole_WrapsPastTheOwnStore_AndSkipsTheOpponentsStore()
        {
            // Player 1 sows eight stones from hole 12. One lands in their own store (13), six in holes 0-5, and the
            // last must skip player 0's store (6) and land in hole 7, capturing the stone opposite (hole 5). Without
            // the skip the last stone would fall into player 0's store and the sweep below would differ.
            var holes = new int[14];
            holes[12] = 8;
            MancalaState state = MakeState(1, holes);

            MancalaState after = new ChooseHole(12).ApplyToState(state);

            Assert.Equal(new[] { 0, 0, 0, 0, 0, 0, 5, 0, 0, 0, 0, 0, 0, 3 }, Holes(after));
        }

        [Fact]
        public void ToString_JoinsFourteenHolesWithCommas()
        {
            var state = new MancalaState();

            Assert.Equal("4,4,4,4,4,4,0,4,4,4,4,4,4,0", state.ToString());
        }

        [Fact]
        public void ChooseHole_EqualityAndHash_AreKeyedByHole()
        {
            Assert.True(new ChooseHole(3).Equals(new ChooseHole(3)));
            Assert.False(new ChooseHole(3).Equals(new ChooseHole(4)));
            Assert.False(new ChooseHole(3).Equals((object)null));
            Assert.False(new ChooseHole(3).Equals((object)"hole 3"));
            Assert.Equal(new ChooseHole(3).GetHashCode(), new ChooseHole(3).GetHashCode());
        }

        [Fact]
        public void ChooseHole_ToString_UsesExampleFormat()
        {
            Assert.Equal("hole 3", new ChooseHole(3).ToString());
        }
    }
}
