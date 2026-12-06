// FINDINGS: implementation behaviour, recorded here, library left untouched.
// 1. On Kuhn poker the information-set search converges to an almost pure strategy at the root (one action absorbs
//    nearly all visits), so the visit ratio is not a stable estimate of the equilibrium mixing frequency. These
//    tests only assert that the statistics are well formed (non-negative visits, values in [0, 1] or NaN for
//    unvisited actions); asserting a specific bet frequency would be flaky.
// 2. KuhnState.Scores maps net chips into [0, 1] before UCT sees them, which is why ActionValues are unit-free and
//    can be read straight against [0, 1] here (see the SearchResults.ActionValues remarks).

using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>Search-quality checks: does UCT actually steer the search toward the winning action?</summary>
    public class SearchQualityTests
    {
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void WinLoseSearch_AlwaysTakesTheWinningAction(bool treeParallel)
        {
            for (int seed = 0; seed < 10; seed++)
            {
                var parameters = new SearchParameters(0, 60000, 500, new Uct(), 1);
                var rand = new Random(seed);

                SearchResults<WinLoseAction> results = treeParallel
                    ? new Ismcts.ClosedLoop.TreeParallel()
                        .Search<WinLoseState, WinLoseAction>(2, new WinLoseState(), parameters, rand, false)
                    : new Ismcts.ClosedLoop.RootParallel()
                        .Search<WinLoseState, WinLoseAction>(2, new WinLoseState(), parameters, rand, false);

                Assert.Equal(WinLoseAction.TakeWin, results.BestAction);
            }
        }

        [Fact]
        public void SingleActionGame_ReturnsThatAction()
        {
            var parameters = new SearchParameters(0, 60000, 100, new Uct(), 1);

            var root = new Ismcts.ClosedLoop.RootParallel()
                .Search<SingleActionState, SingleAction>(1, new SingleActionState(), parameters, new Random(1), false);
            Assert.Equal(SingleAction.Only, root.BestAction);

            var tree = new Ismcts.ClosedLoop.TreeParallel()
                .Search<SingleActionState, SingleAction>(1, new SingleActionState(), parameters, new Random(2), false);
            Assert.Equal(SingleAction.Only, tree.BestAction);
        }

        [Fact]
        public void MancalaSearch_ReturnsALegalOpeningMove()
        {
            for (int seed = 0; seed < 5; seed++)
            {
                var parameters = new SearchParameters(0, 60000, 2000, new Uct(), 2);
                var results = new Ismcts.ClosedLoop.TreeParallel()
                    .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, new Random(seed), false);

                Assert.NotNull(results.BestAction);
                Assert.InRange(results.BestAction.Hole, 0, 5);

                // Every shared opening hole starts with four stones, so the chosen hole must be one of them.
                Assert.Equal(4, new MancalaState().Holes[results.BestAction.Hole]);
                Assert.True(results.NumNodes > 1, "the tree should have expanded past the root");
            }
        }

        [Fact]
        public void KuhnKingSearch_ReportsConsistentActionStatistics()
        {
            var parameters = new SearchParameters(0, 60000, 2000, new Uct(), 1);
            var results = new Ismcts.SingleObserver.RootParallel()
                .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 2, ""), parameters, new Random(42));

            Assert.NotNull(results.ActionVisits);
            Assert.NotNull(results.ActionValues);

            int totalVisits = 0;
            foreach (int visits in results.ActionVisits.Values) totalVisits += visits;
            Assert.True(totalVisits > 0, "the root should have been visited");

            foreach (KeyValuePair<KuhnAction, double> pair in results.ActionValues)
            {
                // An unvisited action reports NaN; a visited one reports the mean [0, 1] score UCT used.
                if (double.IsNaN(pair.Value)) continue;
                Assert.InRange(pair.Value, 0.0, 1.0);
            }
        }

        // Player 0 chooses between an immediate win and an immediate loss. UCT plus backpropagation should send the
        // overwhelming majority of root visits to the winning branch, so the most visited action is the winning one.
        private sealed class WinLoseState : IVisibleState<WinLoseState, WinLoseAction>
        {
            public double[] Result { get; set; }

            public int ActivePlayer => 0;

            public List<WinLoseAction> ValidActions() =>
                Result == null
                    ? new List<WinLoseAction> { WinLoseAction.TakeWin, WinLoseAction.TakeLoss }
                    : new List<WinLoseAction>();

            public double[] Scores() => Result;

            public WinLoseState Copy() => new WinLoseState { Result = Result };
        }

        private sealed class WinLoseAction : IDeterministicAction<WinLoseState>, IEquatable<WinLoseAction>
        {
            public static readonly WinLoseAction TakeWin = new WinLoseAction("win", new[] { 1.0, 0.0 });
            public static readonly WinLoseAction TakeLoss = new WinLoseAction("loss", new[] { 0.0, 1.0 });

            private readonly double[] _scores;

            private WinLoseAction(string name, double[] scores)
            {
                Name = name;
                _scores = scores;
            }

            public string Name { get; }

            public WinLoseState ApplyToState(WinLoseState state)
            {
                state.Result = _scores;
                return state;
            }

            public bool Equals(WinLoseAction other) => other != null && Name == other.Name;
            public override bool Equals(object obj) => Equals(obj as WinLoseAction);
            public override int GetHashCode() => Name.GetHashCode();
            public override string ToString() => Name;
        }

        // A game with exactly one legal move that ends the game, used to check the arg-max fallback on a single child.
        private sealed class SingleActionState : IVisibleState<SingleActionState, SingleAction>
        {
            public bool Done { get; set; }

            public int ActivePlayer => 0;

            public List<SingleAction> ValidActions() =>
                Done ? new List<SingleAction>() : new List<SingleAction> { SingleAction.Only };

            public double[] Scores() => Done ? new[] { 1.0 } : null;

            public SingleActionState Copy() => new SingleActionState { Done = Done };
        }

        private sealed class SingleAction : IDeterministicAction<SingleActionState>, IEquatable<SingleAction>
        {
            public static readonly SingleAction Only = new SingleAction();

            public SingleActionState ApplyToState(SingleActionState state)
            {
                state.Done = true;
                return state;
            }

            public bool Equals(SingleAction other) => other != null;
            public override bool Equals(object obj) => obj is SingleAction;
            public override int GetHashCode() => 0;
            public override string ToString() => "only";
        }
    }
}
