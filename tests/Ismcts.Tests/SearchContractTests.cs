// FINDINGS: implementation behaviour, recorded here, library left untouched.
// 1. The twelve entry points disagree on a terminal root. ClosedLoop, SingleObserver, MultiObserver and both
//    Upstream families return SearchResults with a default (null) BestAction and NumNodes == 1, while both
//    OpenLoop entries throw ArgumentException("rootState"). The asymmetry is inside the library, not the tests.
// 2. Only SingleObserver and MultiObserver populate ActionVisits / ActionValues. The four Upstream entries and the
//    ClosedLoop / OpenLoop entries return null for both, even though the README recommends inspecting the action
//    distribution; callers must restrict themselves to the information-set-keyed entry points to get it.
// 3. InfoSetProcedures.Summarize sums NumNodes from the owner's root only. MultiObserver.Search therefore omits the
//    opponent trees it actually built and visited, so NumNodes under-reports the real tree size.
// 4. ItersPerThread is the total iteration count divided by the thread count. Root parallel performs MaxIters per
//    thread (MaxIters * N total) and tree parallel performs MaxIters total, so both report roughly MaxIters once
//    normalised; the field alone cannot tell the two parallelisation modes apart, only the raw total can.

using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Xunit;
using ClosedRootParallel = Ismcts.ClosedLoop.RootParallel;
using ClosedTreeParallel = Ismcts.ClosedLoop.TreeParallel;
using OpenRootParallel = Ismcts.OpenLoop.RootParallel;
using OpenTreeParallel = Ismcts.OpenLoop.TreeParallel;
using SoRootParallel = Ismcts.SingleObserver.RootParallel;
using SoTreeParallel = Ismcts.SingleObserver.TreeParallel;
using MoRootParallel = Ismcts.MultiObserver.RootParallel;
using MoTreeParallel = Ismcts.MultiObserver.TreeParallel;
using UpSoRootParallel = Ismcts.Upstream.SingleObserver.RootParallel;
using UpSoTreeParallel = Ismcts.Upstream.SingleObserver.TreeParallel;
using UpMoRootParallel = Ismcts.Upstream.MultiObserver.RootParallel;
using UpMoTreeParallel = Ismcts.Upstream.MultiObserver.TreeParallel;

namespace Ismcts.Tests
{
    /// <summary>Contract tests for the twelve public search entry points.</summary>
    public class SearchContractTests
    {
        private static SearchParameters Small() => new SearchParameters(0, 60000, 200, new Uct(), 1);

        private static void AssertCommonShape(double itersPerThread, long duration, int numNodes, int maxIters)
        {
            Assert.True(itersPerThread > 0, "iters/thread was " + itersPerThread);
            Assert.True(itersPerThread <= maxIters, "iters/thread " + itersPerThread + " exceeded " + maxIters);
            Assert.True(duration >= 0);
            Assert.True(numNodes >= 1, "node count was " + numNodes);
        }

        private static void AssertKuhnShape(SearchResults<KuhnAction> results, int maxIters)
        {
            Assert.NotNull(results);
            Assert.NotNull(results.BestAction);
            Assert.True(results.BestAction.Kind == KuhnKind.Check || results.BestAction.Kind == KuhnKind.Bet,
                "unexpected best action " + results.BestAction);
            AssertCommonShape(results.ItersPerThread, results.Duration, results.NumNodes, maxIters);
        }

        private static void AssertHasNoDistribution<T>(SearchResults<T> results)
        {
            Assert.Null(results.ActionVisits);
            Assert.Null(results.ActionValues);
        }

        private static MancalaState TerminalMancala()
        {
            var state = new MancalaState();
            for (int i = 0; i < 14; i++) state.Holes[i] = 0;
            state.Holes[6] = 24; // Player 0 has already swept every piece into the store.
            state.ActivePlayer = 0;
            return state;
        }

        [Theory]
        [InlineData("ClosedLoop.RootParallel", false)]
        [InlineData("ClosedLoop.RootParallel", true)]
        [InlineData("ClosedLoop.TreeParallel", false)]
        [InlineData("ClosedLoop.TreeParallel", true)]
        [InlineData("OpenLoop.RootParallel", false)]
        [InlineData("OpenLoop.TreeParallel", false)]
        [InlineData("SingleObserver.RootParallel", false)]
        [InlineData("SingleObserver.TreeParallel", false)]
        [InlineData("MultiObserver.RootParallel", false)]
        [InlineData("MultiObserver.TreeParallel", false)]
        [InlineData("Upstream.SingleObserver.RootParallel", false)]
        [InlineData("Upstream.SingleObserver.TreeParallel", false)]
        [InlineData("Upstream.MultiObserver.RootParallel", false)]
        [InlineData("Upstream.MultiObserver.TreeParallel", false)]
        public void EveryEntry_ReturnsConsistentResult(string entry, bool useTable)
        {
            SearchParameters parameters = Small();
            var rand = new Random(12345);

            switch (entry)
            {
                case "ClosedLoop.RootParallel":
                {
                    var results = new ClosedRootParallel()
                        .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, rand, useTable);
                    Assert.NotNull(results);
                    Assert.NotNull(results.BestAction);
                    Assert.InRange(results.BestAction.Hole, 0, 5);
                    AssertCommonShape(results.ItersPerThread, results.Duration, results.NumNodes, parameters.MaxIters);
                    Assert.True(results.NumStates >= 0);
                    break;
                }
                case "ClosedLoop.TreeParallel":
                {
                    var results = new ClosedTreeParallel()
                        .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, rand, useTable);
                    Assert.NotNull(results);
                    Assert.NotNull(results.BestAction);
                    Assert.InRange(results.BestAction.Hole, 0, 5);
                    AssertCommonShape(results.ItersPerThread, results.Duration, results.NumNodes, parameters.MaxIters);
                    Assert.True(results.NumStates >= 0);
                    break;
                }
                case "OpenLoop.RootParallel":
                {
                    var results = new OpenRootParallel()
                        .Search<WalkerState, WalkerAction>(2, new WalkerState(), parameters, rand);
                    Assert.NotNull(results);
                    Assert.NotNull(results.BestAction);
                    Assert.Equal(1, results.BestAction.Amount);
                    AssertCommonShape(results.ItersPerThread, results.Duration, results.NumNodes, parameters.MaxIters);
                    Assert.Equal(0, results.NumStates);
                    break;
                }
                case "OpenLoop.TreeParallel":
                {
                    var results = new OpenTreeParallel()
                        .Search<WalkerState, WalkerAction>(2, new WalkerState(), parameters, rand);
                    Assert.NotNull(results);
                    Assert.NotNull(results.BestAction);
                    Assert.Equal(1, results.BestAction.Amount);
                    AssertCommonShape(results.ItersPerThread, results.Duration, results.NumNodes, parameters.MaxIters);
                    Assert.Equal(0, results.NumStates);
                    break;
                }
                case "SingleObserver.RootParallel":
                    AssertKuhnShape(new SoRootParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                case "SingleObserver.TreeParallel":
                    AssertKuhnShape(new SoTreeParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                case "MultiObserver.RootParallel":
                    AssertKuhnShape(new MoRootParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                case "MultiObserver.TreeParallel":
                    AssertKuhnShape(new MoTreeParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                case "Upstream.SingleObserver.RootParallel":
                    AssertKuhnShape(new UpSoRootParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                case "Upstream.SingleObserver.TreeParallel":
                    AssertKuhnShape(new UpSoTreeParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                case "Upstream.MultiObserver.RootParallel":
                    AssertKuhnShape(new UpMoRootParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                case "Upstream.MultiObserver.TreeParallel":
                    AssertKuhnShape(new UpMoTreeParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand), parameters.MaxIters);
                    break;
                default:
                    Assert.Fail("unknown entry " + entry);
                    break;
            }
        }

        [Theory]
        [InlineData("RootParallel", false)]
        [InlineData("RootParallel", true)]
        [InlineData("TreeParallel", false)]
        [InlineData("TreeParallel", true)]
        public void ClosedLoopTerminalRoot_ReturnsNoAction(string algorithm, bool useTable)
        {
            MancalaState state = TerminalMancala();
            SearchParameters parameters = Small();
            var rand = new Random(5);

            SearchResults<ChooseHole> results = algorithm == "RootParallel"
                ? new ClosedRootParallel().Search<MancalaState, ChooseHole>(2, state, parameters, rand, useTable)
                : new ClosedTreeParallel().Search<MancalaState, ChooseHole>(2, state, parameters, rand, useTable);

            Assert.Null(results.BestAction);
            Assert.Equal(1, results.NumNodes);
            Assert.Equal(0.0, results.ItersPerThread);
        }

        [Theory]
        [InlineData("RootParallel")]
        [InlineData("TreeParallel")]
        public void OpenLoopTerminalRoot_Throws(string algorithm)
        {
            var state = new WalkerState { Step = 2 };
            SearchParameters parameters = Small();

            ArgumentException exception = algorithm == "RootParallel"
                ? Assert.Throws<ArgumentException>(() =>
                    new OpenRootParallel().Search<WalkerState, WalkerAction>(2, state, parameters, new Random(1)))
                : Assert.Throws<ArgumentException>(() =>
                    new OpenTreeParallel().Search<WalkerState, WalkerAction>(2, state, parameters, new Random(1)));

            Assert.Equal("rootState", exception.ParamName);
        }

        [Theory]
        [InlineData("SingleObserver.RootParallel")]
        [InlineData("SingleObserver.TreeParallel")]
        [InlineData("MultiObserver.RootParallel")]
        [InlineData("MultiObserver.TreeParallel")]
        [InlineData("Upstream.SingleObserver.RootParallel")]
        [InlineData("Upstream.SingleObserver.TreeParallel")]
        [InlineData("Upstream.MultiObserver.RootParallel")]
        [InlineData("Upstream.MultiObserver.TreeParallel")]
        public void KuhnTerminalInfoSet_ReturnsNoAction(string entry)
        {
            SearchParameters parameters = Small();
            var rand = new Random(9);
            var infoSet = new KuhnInfoSet(0, 0, "kk");

            SearchResults<KuhnAction> results = entry switch
            {
                "SingleObserver.RootParallel" =>
                    new SoRootParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "SingleObserver.TreeParallel" =>
                    new SoTreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "MultiObserver.RootParallel" =>
                    new MoRootParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "MultiObserver.TreeParallel" =>
                    new MoTreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "Upstream.SingleObserver.RootParallel" =>
                    new UpSoRootParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "Upstream.SingleObserver.TreeParallel" =>
                    new UpSoTreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "Upstream.MultiObserver.RootParallel" =>
                    new UpMoRootParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "Upstream.MultiObserver.TreeParallel" =>
                    new UpMoTreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                _ => throw new ArgumentOutOfRangeException(nameof(entry), entry, "unknown entry"),
            };

            Assert.Null(results.BestAction);
            Assert.Equal(1, results.NumNodes);
            Assert.Equal(0.0, results.ItersPerThread);
        }

        [Theory]
        [InlineData("ClosedLoop.RootParallel")]
        [InlineData("ClosedLoop.TreeParallel")]
        [InlineData("OpenLoop.RootParallel")]
        [InlineData("OpenLoop.TreeParallel")]
        [InlineData("SingleObserver.RootParallel")]
        [InlineData("SingleObserver.TreeParallel")]
        [InlineData("MultiObserver.RootParallel")]
        [InlineData("MultiObserver.TreeParallel")]
        [InlineData("Upstream.SingleObserver.RootParallel")]
        [InlineData("Upstream.SingleObserver.TreeParallel")]
        [InlineData("Upstream.MultiObserver.RootParallel")]
        [InlineData("Upstream.MultiObserver.TreeParallel")]
        public void ZeroPlayers_ThrowsWithNumPlayersParameter(string entry)
        {
            SearchParameters parameters = Small();
            var rand = new Random(3);

            ArgumentException exception = entry switch
            {
                "ClosedLoop.RootParallel" => Assert.Throws<ArgumentException>(() =>
                    new ClosedRootParallel().Search<MancalaState, ChooseHole>(0, new MancalaState(), parameters, rand, false)),
                "ClosedLoop.TreeParallel" => Assert.Throws<ArgumentException>(() =>
                    new ClosedTreeParallel().Search<MancalaState, ChooseHole>(0, new MancalaState(), parameters, rand, false)),
                "OpenLoop.RootParallel" => Assert.Throws<ArgumentException>(() =>
                    new OpenRootParallel().Search<WalkerState, WalkerAction>(0, new WalkerState(), parameters, rand)),
                "OpenLoop.TreeParallel" => Assert.Throws<ArgumentException>(() =>
                    new OpenTreeParallel().Search<WalkerState, WalkerAction>(0, new WalkerState(), parameters, rand)),
                "SingleObserver.RootParallel" => Assert.Throws<ArgumentException>(() =>
                    new SoRootParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                "SingleObserver.TreeParallel" => Assert.Throws<ArgumentException>(() =>
                    new SoTreeParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                "MultiObserver.RootParallel" => Assert.Throws<ArgumentException>(() =>
                    new MoRootParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                "MultiObserver.TreeParallel" => Assert.Throws<ArgumentException>(() =>
                    new MoTreeParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                "Upstream.SingleObserver.RootParallel" => Assert.Throws<ArgumentException>(() =>
                    new UpSoRootParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                "Upstream.SingleObserver.TreeParallel" => Assert.Throws<ArgumentException>(() =>
                    new UpSoTreeParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                "Upstream.MultiObserver.RootParallel" => Assert.Throws<ArgumentException>(() =>
                    new UpMoRootParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                "Upstream.MultiObserver.TreeParallel" => Assert.Throws<ArgumentException>(() =>
                    new UpMoTreeParallel().Search<KuhnState, KuhnAction>(0, new KuhnInfoSet(0, 0, ""), parameters, rand)),
                _ => throw new ArgumentOutOfRangeException(nameof(entry), entry, "unknown entry"),
            };

            Assert.Equal("numPlayers", exception.ParamName);
        }

        [Theory]
        [InlineData("SingleObserver.RootParallel")]
        [InlineData("SingleObserver.TreeParallel")]
        [InlineData("MultiObserver.RootParallel")]
        [InlineData("MultiObserver.TreeParallel")]
        public void InfoSetEntries_ReportActionDistribution(string entry)
        {
            SearchParameters parameters = Small();
            var rand = new Random(777);
            var infoSet = new KuhnInfoSet(0, 0, "");

            SearchResults<KuhnAction> results = entry switch
            {
                "SingleObserver.RootParallel" =>
                    new SoRootParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "SingleObserver.TreeParallel" =>
                    new SoTreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                "MultiObserver.RootParallel" =>
                    new MoRootParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
                _ => new MoTreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, parameters, rand),
            };

            Assert.NotNull(results.ActionVisits);
            Assert.NotNull(results.ActionValues);

            var expectedKeys = new HashSet<KuhnAction>(infoSet.ValidActions());
            Assert.True(expectedKeys.SetEquals(results.ActionVisits.Keys), "visit keys should match the legal actions");

            int totalVisits = 0;
            foreach (int visits in results.ActionVisits.Values) totalVisits += visits;
            Assert.True(totalVisits > 0, "the root should have been visited");
        }

        [Theory]
        [InlineData("ClosedLoop.RootParallel")]
        [InlineData("ClosedLoop.TreeParallel")]
        [InlineData("OpenLoop.RootParallel")]
        [InlineData("OpenLoop.TreeParallel")]
        [InlineData("Upstream.SingleObserver.RootParallel")]
        [InlineData("Upstream.SingleObserver.TreeParallel")]
        [InlineData("Upstream.MultiObserver.RootParallel")]
        [InlineData("Upstream.MultiObserver.TreeParallel")]
        public void OtherEntries_DoNotReportActionDistribution(string entry)
        {
            SearchParameters parameters = Small();
            var rand = new Random(31);

            switch (entry)
            {
                case "ClosedLoop.RootParallel":
                    AssertHasNoDistribution(new ClosedRootParallel()
                        .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, rand, false));
                    break;
                case "ClosedLoop.TreeParallel":
                    AssertHasNoDistribution(new ClosedTreeParallel()
                        .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, rand, false));
                    break;
                case "OpenLoop.RootParallel":
                    AssertHasNoDistribution(new OpenRootParallel()
                        .Search<WalkerState, WalkerAction>(2, new WalkerState(), parameters, rand));
                    break;
                case "OpenLoop.TreeParallel":
                    AssertHasNoDistribution(new OpenTreeParallel()
                        .Search<WalkerState, WalkerAction>(2, new WalkerState(), parameters, rand));
                    break;
                case "Upstream.SingleObserver.RootParallel":
                    AssertHasNoDistribution(new UpSoRootParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand));
                    break;
                case "Upstream.SingleObserver.TreeParallel":
                    AssertHasNoDistribution(new UpSoTreeParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand));
                    break;
                case "Upstream.MultiObserver.RootParallel":
                    AssertHasNoDistribution(new UpMoRootParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand));
                    break;
                case "Upstream.MultiObserver.TreeParallel":
                    AssertHasNoDistribution(new UpMoTreeParallel()
                        .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, rand));
                    break;
                default:
                    Assert.Fail("unknown entry " + entry);
                    break;
            }
        }

        [Fact]
        public void RootParallel_GivesEveryThreadTheFullBudget()
        {
            var parameters = new SearchParameters(0, 60000, 100, new Uct(), 4);
            var results = new SoRootParallel()
                .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, new Random(11));

            Assert.InRange(results.ItersPerThread, 80.0, 120.0);
        }

        [Fact]
        public void TreeParallel_SplitsTheBudgetAcrossThreads()
        {
            var parameters = new SearchParameters(0, 60000, 400, new Uct(), 4);
            var results = new SoTreeParallel()
                .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, new Random(12));

            Assert.InRange(results.ItersPerThread, 80.0, 120.0);
        }

        [Fact]
        public void SingleObserverRootParallel_IsReproducibleWithOneThread()
        {
            var parameters = new SearchParameters(0, 60000, 300, new Uct(), 1);

            var first = new SoRootParallel()
                .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, new Random(2024));
            var second = new SoRootParallel()
                .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, new Random(2024));

            Assert.Equal(first.BestAction, second.BestAction);
            Assert.Equal(first.ActionVisits.Count, second.ActionVisits.Count);
            foreach (KeyValuePair<KuhnAction, int> pair in first.ActionVisits)
                Assert.Equal(pair.Value, second.ActionVisits[pair.Key]);
        }

        [Fact]
        public void TreeParallel_IsThreadSafeAcrossRuns()
        {
            for (int run = 0; run < 2; run++)
            {
                var parameters = new SearchParameters(0, 60000, 2000, new Uct(), 4);
                var results = new SoTreeParallel()
                    .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, new Random(13 + run));

                Assert.NotNull(results.ActionVisits);
                int totalVisits = 0;
                foreach (int visits in results.ActionVisits.Values) totalVisits += visits;
                Assert.True(totalVisits > 0, "the root should have been visited in run " + run);
            }
        }

        // A minimal fully visible, stochastic game for the open-loop entry points: a single step counter that
        // terminates after two steps. Games built for OpenLoop must be IVisibleState + IStochasticAction.
        private sealed class WalkerState : IVisibleState<WalkerState, WalkerAction>
        {
            public int Step { get; set; }

            public int ActivePlayer => 0;

            public List<WalkerAction> ValidActions() =>
                Step >= 2 ? new List<WalkerAction>() : new List<WalkerAction> { WalkerAction.Only };

            public double[] Scores() => Step >= 2 ? new[] { 1.0, 0.0 } : null;

            public WalkerState Copy() => new WalkerState { Step = Step };
        }

        private sealed class WalkerAction : IStochasticAction<WalkerState>, IEquatable<WalkerAction>
        {
            public static readonly WalkerAction Only = new WalkerAction();

            public int Amount => 1;

            public WalkerState ApplyToState(WalkerState state, Random rand)
            {
                // Draw from rand so the action is genuinely stochastic, but never let the value change the outcome.
                rand.Next(2);
                state.Step++;
                return state;
            }

            public bool Equals(WalkerAction other) => other != null;
            public override bool Equals(object obj) => obj is WalkerAction;
            public override int GetHashCode() => 0;
            public override string ToString() => "step";
        }
    }
}
