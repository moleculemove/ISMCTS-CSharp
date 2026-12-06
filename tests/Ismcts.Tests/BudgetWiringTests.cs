using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>
    /// Pins the iteration budget split through the public search classes. <see cref="SearchResults{TAction}.ItersPerThread"/>
    /// is the total divided by the thread count, so a root-parallel search reports MaxIters while a tree-parallel search
    /// reports MaxIters / threads; these values separate the two wirings.
    /// </summary>
    public class BudgetWiringTests
    {
        [Fact]
        public void RootParallel_GivesEachThreadMaxIters()
        {
            var parameters = new SearchParameters(0, 60000, 8, new Uct(), 4);

            SearchResults<ChooseHole> results = new Ismcts.ClosedLoop.RootParallel()
                .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, new Random(1), false);

            Assert.Equal(8.0, results.ItersPerThread);
        }

        [Fact]
        public void TreeParallel_SpendsOneSharedBudget()
        {
            var parameters = new SearchParameters(0, 60000, 8, new Uct(), 4);

            SearchResults<ChooseHole> results = new Ismcts.ClosedLoop.TreeParallel()
                .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, new Random(1), false);

            // Eight iterations across four threads (not eight per thread, which would report 8.0).
            Assert.Equal(2.0, results.ItersPerThread);
        }

        [Fact]
        public void InfoSetTreeParallel_SpendsOneSharedBudget()
        {
            var parameters = new SearchParameters(0, 60000, 8, new Uct(), 4);

            SearchResults<KuhnAction> results = new Ismcts.SingleObserver.TreeParallel()
                .Search<KuhnState, KuhnAction>(2, new KuhnInfoSet(0, 0, ""), parameters, new Random(1));

            Assert.Equal(2.0, results.ItersPerThread);
        }

        [Fact]
        public void OpenLoopSearch_ExpandsPastTheRoot()
        {
            var parameters = new SearchParameters(0, 60000, 200, new Uct(), 1);

            SearchResults<ChainAction> results = new Ismcts.OpenLoop.RootParallel()
                .Search<ChainState, ChainAction>(1, new ChainState(), parameters, new Random(1));

            Assert.Equal(ChainAction.Only, results.BestAction);
            Assert.True(results.NumNodes > 1, "the open-loop tree should have expanded past the root");
        }

        private sealed class ChainState : IVisibleState<ChainState, ChainAction>
        {
            public int Step { get; set; }

            public int ActivePlayer => 0;

            public List<ChainAction> ValidActions() =>
                Step >= 2 ? new List<ChainAction>() : new List<ChainAction> { ChainAction.Only };

            public double[] Scores() => Step >= 2 ? new[] { 1.0 } : null;

            public ChainState Copy() => new ChainState { Step = Step };
        }

        private sealed class ChainAction : IStochasticAction<ChainState>, IEquatable<ChainAction>
        {
            public static readonly ChainAction Only = new ChainAction();

            public ChainState ApplyToState(ChainState state, Random rand)
            {
                state.Step++;
                return state;
            }

            public bool Equals(ChainAction other) => other != null;
            public override bool Equals(object obj) => obj is ChainAction;
            public override int GetHashCode() => 0;
            public override string ToString() => "step";
        }
    }
}
