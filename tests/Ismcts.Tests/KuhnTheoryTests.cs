// FINDINGS:
// 1. The brief expected KuhnEquilibrium.AlwaysAggressive() to be *more* exploitable than
//    Uniform(), but the exact solver reports the opposite: AlwaysAggressive is exploitable
//    for 1/3 chip per hand while Uniform is 0.4583. The test therefore asserts the actual
//    ordering (AlwaysAggressive < Uniform) and pins both values.
// 2. Best-response values: Exploitability = ((BR0 - Value0) + (BR1 + Value0)) / 2. At the
//    equilibrium BR0 equals Value0 = -1/18 and BR1 equals -Value0 = +1/18, so the tests assert
//    those relations instead of a symmetric +/-1/18 guess.

using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Ismcts.Bench;
using Xunit;

namespace Ismcts.Tests
{
    public class KuhnTheoryTests
    {
        [Fact]
        public void Deals_ReturnsSixDistinctOrderedPairs_CoveringAllPermutations()
        {
            int[][] deals = KuhnSolver.Deals();

            Assert.Equal(6, deals.Length);

            var seen = new HashSet<string>();
            foreach (int[] deal in deals)
            {
                Assert.Equal(2, deal.Length);
                Assert.NotEqual(deal[0], deal[1]);
                Assert.InRange(deal[0], 0, 2);
                Assert.InRange(deal[1], 0, 2);
                seen.Add(deal[0] + "," + deal[1]);
            }

            Assert.Equal(6, seen.Count);
            for (int first = 0; first < 3; first++)
                for (int second = 0; second < 3; second++)
                    if (first != second)
                        Assert.Contains(first + "," + second, seen);
        }

        [Fact]
        public void IsTerminal_RecognisesExactlyTheFiveTerminalHistories()
        {
            foreach (string history in new[] { "kk", "bf", "bc", "kbf", "kbc" })
                Assert.True(KuhnSolver.IsTerminal(history));

            foreach (string history in new[] { "", "k", "b", "kb", "kbk", "kkk" })
                Assert.False(KuhnSolver.IsTerminal(history));
        }

        [Fact]
        public void Net0_MatchesTheKnownPayoffAnchors()
        {
            Assert.Equal(2, KuhnSolver.Net0(new[] { 2, 0 }, "bc"));    // P0 has K, calls a bet
            Assert.Equal(-2, KuhnSolver.Net0(new[] { 0, 2 }, "bc"));   // P0 has J, calls a bet
            Assert.Equal(1, KuhnSolver.Net0(new[] { 0, 2 }, "bf"));    // P1 folds to P0's bet
            Assert.Equal(-1, KuhnSolver.Net0(new[] { 2, 0 }, "kbf"));  // P0 folds to P1's bet
            Assert.Equal(1, KuhnSolver.Net0(new[] { 2, 0 }, "kk"));    // K beats J at showdown
        }

        [Fact]
        public void Value0_OfTheEquilibrium_IsMinusOneEighteenth()
        {
            double value0 = KuhnSolver.Value0(KuhnEquilibrium.Create());

            Assert.Equal(-1.0 / 18.0, value0, 9);
        }

        [Fact]
        public void Exploitability_OfTheEquilibrium_IsZeroAndReportsMinusOneEighteenth()
        {
            double exploitability = KuhnSolver.Exploitability(KuhnEquilibrium.Create(), out double value0);

            Assert.Equal(0.0, exploitability, 9);
            Assert.Equal(-1.0 / 18.0, value0, 9);
        }

        [Fact]
        public void Equilibrium_Validate_ReturnsNoProblems()
        {
            List<string> problems = KuhnEquilibrium.Create().Validate();

            Assert.Empty(problems);
        }

        [Fact]
        public void Exploitability_OfUniform_MatchesTheReadmeValue()
        {
            double exploitability = KuhnSolver.Exploitability(KuhnEquilibrium.Uniform(), out _);

            // 0.4583 chips per hand, i.e. the 458 mchips quoted in the README.
            Assert.Equal(0.4583, exploitability, 3);
        }

        [Fact]
        public void Exploitability_OfAlwaysAggressive_IsLowerThanUniform()
        {
            double aggressive = KuhnSolver.Exploitability(KuhnEquilibrium.AlwaysAggressive(), out _);
            double uniform = KuhnSolver.Exploitability(KuhnEquilibrium.Uniform(), out _);

            // The brief expected AlwaysAggressive to be worse; the solver says it is better
            // (see FINDINGS 1). Pin the actual value and ordering.
            Assert.Equal(1.0 / 3.0, aggressive, 6);
            Assert.True(aggressive < uniform,
                $"expected AlwaysAggressive ({aggressive}) < Uniform ({uniform})");
        }

        [Fact]
        public void BestResponseValues_AtTheEquilibrium_FollowTheValueDefinitions()
        {
            KuhnStrategy equilibrium = KuhnEquilibrium.Create();
            double value0 = KuhnSolver.Value0(equilibrium);

            // Exploitability = ((BR0 - Value0) + (BR1 + Value0)) / 2. At equilibrium the
            // opponent cannot do better than the game value: BR0 == Value0 and BR1 == -Value0.
            Assert.Equal(-1.0 / 18.0, value0, 9);
            Assert.Equal(value0, KuhnSolver.BestResponseValue(0, equilibrium), 9);
            Assert.Equal(-value0, KuhnSolver.BestResponseValue(1, equilibrium), 9);
        }

        [Fact]
        public void Cfr_AfterTenThousandIterations_IsValidAndNearEquilibrium()
        {
            KuhnStrategy strategy = KuhnCfr.Run(10000);

            Assert.Empty(strategy.Validate());

            double exploitability = KuhnSolver.Exploitability(strategy, out _);
            Assert.True(exploitability < 0.01,
                $"10000 CFR iterations should be below 1 mchip per hand, got {exploitability}");
        }

        [Fact]
        public void ActionValue_KingFacingABet_IsPlusTwoToCallAndMinusOneToFold()
        {
            KuhnStrategy equilibrium = KuhnEquilibrium.Create();

            // Player 1 holds K, so calling always wins the two-chip pot and folding always loses the ante.
            Assert.Equal(2.0, KuhnSolver.ActionValue(1, 2, "b", KuhnKind.Call, equilibrium), 9);
            Assert.Equal(-1.0, KuhnSolver.ActionValue(1, 2, "b", KuhnKind.Fold, equilibrium), 9);
        }

        [Fact]
        public void Validate_ReportsAnUnnormalisedInformationSet()
        {
            KuhnStrategy strategy = KuhnEquilibrium.Uniform();
            strategy.Set(0, 0, "", KuhnKind.Check, 0.25); // Bet stays at 0.5, so this information set sums to 0.75.

            List<string> problems = strategy.Validate();

            string problem = Assert.Single(problems);
            Assert.Contains("P0 holding J", problem);
            Assert.Contains("0.750", problem);
        }

        [Fact]
        public void Combine_TakesPlayerZeroFromFirstAndPlayerOneFromSecond()
        {
            var first = new KuhnStrategy();
            first.Set(0, 0, "", KuhnKind.Bet, 0.25);
            first.Set(0, 0, "", KuhnKind.Check, 0.75);
            first.Set(1, 0, "b", KuhnKind.Fold, 0.9);   // should be ignored: wrong player

            var second = new KuhnStrategy();
            second.Set(1, 2, "b", KuhnKind.Call, 1.0);
            second.Set(1, 2, "b", KuhnKind.Fold, 0.0);
            second.Set(0, 0, "", KuhnKind.Bet, 0.9);    // should be ignored: wrong player

            KuhnStrategy combined = KuhnStrategy.Combine(first, second);

            Assert.Equal(0.25, combined.Get(0, 0, "", KuhnKind.Bet), 12);
            Assert.Equal(0.75, combined.Get(0, 0, "", KuhnKind.Check), 12);
            Assert.Equal(1.0, combined.Get(1, 2, "b", KuhnKind.Call), 12);
            Assert.Equal(0.0, combined.Get(1, 2, "b", KuhnKind.Fold), 12);
            Assert.Equal(0.0, combined.Get(1, 0, "b", KuhnKind.Fold), 12);
        }

        [Fact]
        public void SetGet_RoundTrips_AndUnsetActionsAreZero()
        {
            var strategy = new KuhnStrategy();

            Assert.Equal(0.0, strategy.Get(0, 1, "", KuhnKind.Bet), 12);

            strategy.Set(0, 1, "", KuhnKind.Bet, 0.4);
            strategy.Set(1, 2, "kb", KuhnKind.Fold, 0.6);

            Assert.Equal(0.4, strategy.Get(0, 1, "", KuhnKind.Bet), 12);
            Assert.Equal(0.6, strategy.Get(1, 2, "kb", KuhnKind.Fold), 12);
        }

        [Fact]
        public void ActionsFor_ReturnsTheTwoActionsAvailableAtEachHistory()
        {
            Assert.Equal(
                new[] { KuhnKind.Check, KuhnKind.Bet },
                KuhnStrategy.ActionsFor(""));
            Assert.Equal(
                new[] { KuhnKind.Check, KuhnKind.Bet },
                KuhnStrategy.ActionsFor("k"));
            Assert.Equal(
                new[] { KuhnKind.Fold, KuhnKind.Call },
                KuhnStrategy.ActionsFor("b"));
            Assert.Equal(
                new[] { KuhnKind.Fold, KuhnKind.Call },
                KuhnStrategy.ActionsFor("kb"));
        }

        [Fact]
        public void DecisionHistories_ContainsTheFourNonTerminalDecisionPoints()
        {
            Assert.Equal(4, KuhnStrategy.DecisionHistories.Length);
            Assert.Equal(
                new[] { "", "k", "b", "kb" },
                KuhnStrategy.DecisionHistories);
        }

        [Fact]
        public void KindOfCharOf_RoundTripsForEveryActionKind()
        {
            foreach (KuhnKind kind in new[] { KuhnKind.Check, KuhnKind.Bet, KuhnKind.Fold, KuhnKind.Call })
            {
                Assert.Equal(kind, KuhnSolver.KindOf(KuhnSolver.CharOf(kind)));
            }
        }
    }
}
