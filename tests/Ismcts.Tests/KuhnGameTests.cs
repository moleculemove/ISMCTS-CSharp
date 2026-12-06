using System;
using System.Collections.Generic;
using System.Linq;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    public class KuhnGameTests
    {
        private static readonly int[][] Deals =
        {
            new[] { 0, 1 }, new[] { 0, 2 }, new[] { 1, 0 },
            new[] { 1, 2 }, new[] { 2, 0 }, new[] { 2, 1 },
        };

        private static readonly string[] TerminalHistories = { "kk", "bf", "bc", "kbf", "kbc" };

        private static void AssertScores(double[] expected, double[] actual)
        {
            Assert.NotNull(actual);
            Assert.Equal(expected.Length, actual.Length);
            for (int i = 0; i < expected.Length; i++)
                Assert.Equal(expected[i], actual[i], 12);
        }

        [Fact]
        public void ValidActions_OnCheckHistories_OffersCheckAndBet()
        {
            foreach (string history in new[] { "", "k" })
            {
                var state = new KuhnState(new[] { 1, 0 }, history);

                Assert.Equal(
                    new[] { KuhnKind.Check, KuhnKind.Bet },
                    state.ValidActions().Select(a => a.Kind).ToArray());
            }
        }

        [Fact]
        public void ValidActions_FacingABet_OffersFoldAndCall()
        {
            foreach (string history in new[] { "b", "kb" })
            {
                var state = new KuhnState(new[] { 1, 0 }, history);

                Assert.Equal(
                    new[] { KuhnKind.Fold, KuhnKind.Call },
                    state.ValidActions().Select(a => a.Kind).ToArray());
            }
        }

        [Fact]
        public void ValidActions_OnTerminalHistories_IsEmpty()
        {
            foreach (string history in TerminalHistories)
            {
                var state = new KuhnState(new[] { 1, 0 }, history);

                Assert.Empty(state.ValidActions());
            }
        }

        [Fact]
        public void ActivePlayer_IsHistoryLengthModuloTwo()
        {
            Assert.Equal(0, new KuhnState(new[] { 0, 1 }, "").ActivePlayer);
            Assert.Equal(1, new KuhnState(new[] { 0, 1 }, "k").ActivePlayer);
            Assert.Equal(0, new KuhnState(new[] { 0, 1 }, "kb").ActivePlayer);
            Assert.Equal(1, new KuhnState(new[] { 0, 1 }, "kbc").ActivePlayer);
        }

        [Fact]
        public void Scores_CheckCheck_HigherCardWins()
        {
            AssertScores(new[] { 0.75, 0.25 }, new KuhnState(new[] { 2, 0 }, "kk").Scores());
            AssertScores(new[] { 0.25, 0.75 }, new KuhnState(new[] { 0, 2 }, "kk").Scores());
        }

        [Fact]
        public void Scores_BetFold_PaysPlayerZeroOneChip()
        {
            AssertScores(new[] { 0.75, 0.25 }, new KuhnState(new[] { 0, 2 }, "bf").Scores());
        }

        [Fact]
        public void Scores_BetCall_ShowdownWinsTwoChips()
        {
            AssertScores(new[] { 1.0, 0.0 }, new KuhnState(new[] { 2, 0 }, "bc").Scores());
            AssertScores(new[] { 0.0, 1.0 }, new KuhnState(new[] { 0, 2 }, "bc").Scores());
        }

        [Fact]
        public void Scores_CheckBetFold_CostsPlayerZeroOneChip()
        {
            AssertScores(new[] { 0.25, 0.75 }, new KuhnState(new[] { 2, 0 }, "kbf").Scores());
        }

        [Fact]
        public void Scores_OnNonTerminalHistories_IsNull()
        {
            foreach (string history in new[] { "", "k", "b", "kb" })
            {
                var state = new KuhnState(new[] { 1, 0 }, history);

                Assert.Null(state.Scores());
            }
        }

        [Fact]
        public void Scores_OnEveryTerminalDeal_StayWithinUnitInterval()
        {
            foreach (int[] cards in Deals)
            {
                foreach (string history in TerminalHistories)
                {
                    double[] scores = new KuhnState(cards, history).Scores();

                    Assert.NotNull(scores);
                    Assert.InRange(scores[0], 0.0, 1.0);
                    Assert.InRange(scores[1], 0.0, 1.0);
                }
            }
        }

        [Fact]
        public void With_AppendsTheActionLetter_AndLeavesOriginalStateUnchanged()
        {
            var original = new KuhnState(new[] { 0, 1 }, "");

            var afterCheck = original.With(KuhnKind.Check);
            var afterBet = original.With(KuhnKind.Bet);
            var afterFold = original.With(KuhnKind.Fold);
            var afterCall = original.With(KuhnKind.Call);

            Assert.Equal("", original.History);
            Assert.Equal("k", afterCheck.History);
            Assert.Equal("b", afterBet.History);
            Assert.Equal("f", afterFold.History);
            Assert.Equal("c", afterCall.History);
            Assert.Same(original.Cards, afterCheck.Cards);
        }

        [Fact]
        public void InfoSetKey_IncludesOwnerOwnCardAndPublicHistory()
        {
            var state = new KuhnState(new[] { 1, 0 }, "k");

            Assert.Equal("0|Q|k", state.InfoSetKey(0));
            Assert.Equal("1|J|k", state.InfoSetKey(1));
        }

        [Fact]
        public void InfoSetKey_IsCached_PerStateAndPlayer()
        {
            var state = new KuhnState(new[] { 1, 0 }, "kb");

            string first = state.InfoSetKey(0);
            string second = state.InfoSetKey(0);

            Assert.Equal(first, second);
            Assert.Same(first, second);
        }

        [Fact]
        public void InfoSetKey_IgnoresTheOpponentsCard()
        {
            var first = new KuhnState(new[] { 1, 0 }, "k");
            var second = new KuhnState(new[] { 1, 2 }, "k");

            Assert.Equal(first.InfoSetKey(0), second.InfoSetKey(0));
            Assert.NotEqual(first.InfoSetKey(1), second.InfoSetKey(1));
        }

        [Fact]
        public void InfoSetKey_ChangesWithOwnCard()
        {
            var first = new KuhnState(new[] { 0, 2 }, "k");
            var second = new KuhnState(new[] { 1, 2 }, "k");

            Assert.NotEqual(first.InfoSetKey(0), second.InfoSetKey(0));
        }

        [Fact]
        public void InfoSetKey_ChangesWithHistory()
        {
            var first = new KuhnState(new[] { 1, 0 }, "k");
            var second = new KuhnState(new[] { 1, 0 }, "");

            Assert.NotEqual(first.InfoSetKey(0), second.InfoSetKey(0));
        }

        [Fact]
        public void InfoSet_OwnerAndValidActions_MatchTheCorrespondingState()
        {
            const int owner = 1;

            foreach (string history in new[] { "", "k", "b", "kb", "kk" })
            {
                var infoSet = new KuhnInfoSet(owner, 2, history);
                var state = new KuhnState(new[] { 0, 2 }, history);

                Assert.Equal(owner, infoSet.Owner);
                Assert.Equal(
                    state.ValidActions().Select(a => a.Kind).ToArray(),
                    infoSet.ValidActions().Select(a => a.Kind).ToArray());
            }
        }

        [Fact]
        public void InfoSet_Determinize_KeepsOwnCardAndSamplesADistinctOpponentCard()
        {
            var infoSet = new KuhnInfoSet(0, 1, "b");
            var rand = new Random(12345);

            for (int i = 0; i < 200; i++)
            {
                KuhnState state = infoSet.Determinize(rand);

                Assert.Equal(1, state.Cards[0]);
                Assert.NotEqual(state.Cards[0], state.Cards[1]);
                Assert.InRange(state.Cards[1], 0, 2);
                Assert.Equal(2, new HashSet<int>(state.Cards).Count);
                Assert.Equal("b", state.History);
            }
        }

        [Fact]
        public void InfoSet_Determinize_CanProduceEitherPossibleOpponentCard()
        {
            var infoSet = new KuhnInfoSet(0, 1, "");
            var rand = new Random(12345);
            var counts = new Dictionary<int, int>();

            for (int i = 0; i < 200; i++)
            {
                int opponent = infoSet.Determinize(rand).Cards[1];
                counts[opponent] = counts.TryGetValue(opponent, out int count) ? count + 1 : 1;
            }

            Assert.True(counts.TryGetValue(0, out int zero) && zero > 0);
            Assert.True(counts.TryGetValue(2, out int two) && two > 0);
        }

        [Fact]
        public void InfoSet_Determinize_DoesNotMutateItself()
        {
            var infoSet = new KuhnInfoSet(1, 2, "kb");
            var rand = new Random(7);

            KuhnState first = infoSet.Determinize(rand);
            KuhnState second = infoSet.Determinize(rand);

            Assert.Equal(1, infoSet.Owner);
            Assert.Equal(2, infoSet.OwnCard);
            Assert.Equal("kb", infoSet.History);
            Assert.Equal(2, first.Cards[1]);
            Assert.Equal(2, second.Cards[1]);
            Assert.Equal("kb", first.History);
            Assert.Equal("kb", second.History);
        }

        [Fact]
        public void KuhnAction_EqualityAndHash_AreKeyedByKind()
        {
            Assert.True(new KuhnAction(KuhnKind.Bet).Equals(new KuhnAction(KuhnKind.Bet)));
            Assert.False(new KuhnAction(KuhnKind.Bet).Equals(new KuhnAction(KuhnKind.Fold)));
            Assert.Equal(
                new KuhnAction(KuhnKind.Call).GetHashCode(),
                new KuhnAction(KuhnKind.Call).GetHashCode());
        }

        [Fact]
        public void KuhnAction_Observe_ReturnsTheActionItself()
        {
            var action = new KuhnAction(KuhnKind.Call);
            var state = new KuhnState(new[] { 0, 1 }, "");

            object observed = action.Observe(state, 0);

            Assert.Same(action, observed);
        }

        [Fact]
        public void KuhnState_ToString_ShowsBothCardsAndTheHistory()
        {
            var state = new KuhnState(new[] { 0, 1 }, "kb");

            Assert.Equal("P0=J P1=Q history='kb'", state.ToString());
        }

        [Fact]
        public void KuhnAction_ToString_UsesLowercaseNames()
        {
            Assert.Equal("check", new KuhnAction(KuhnKind.Check).ToString());
            Assert.Equal("bet", new KuhnAction(KuhnKind.Bet).ToString());
            Assert.Equal("fold", new KuhnAction(KuhnKind.Fold).ToString());
            Assert.Equal("call", new KuhnAction(KuhnKind.Call).ToString());
        }
    }
}
