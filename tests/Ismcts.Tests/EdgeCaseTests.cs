using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>
    /// Boundary cases that the main suites do not reach: a zero iteration budget, missing children, and the
    /// diagnostic <c>ToString</c> of every search and node type.
    /// </summary>
    public class EdgeCaseTests
    {
        private static SearchParameters NoBudget(int threads) =>
            new SearchParameters(0, 60000, 0, new Uct(), threads);

        private static SearchResults<KuhnAction> SingleObserver(int threads, bool treeParallel)
        {
            var infoSet = new KuhnInfoSet(0, 0, "");
            return treeParallel
                ? new Ismcts.SingleObserver.TreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, NoBudget(threads), new Random(1))
                : new Ismcts.SingleObserver.RootParallel().Search<KuhnState, KuhnAction>(2, infoSet, NoBudget(threads), new Random(1));
        }

        private static SearchResults<KuhnAction> MultiObserver(int threads, bool treeParallel)
        {
            var infoSet = new KuhnInfoSet(0, 0, "");
            return treeParallel
                ? new Ismcts.MultiObserver.TreeParallel().Search<KuhnState, KuhnAction>(2, infoSet, NoBudget(threads), new Random(1))
                : new Ismcts.MultiObserver.RootParallel().Search<KuhnState, KuhnAction>(2, infoSet, NoBudget(threads), new Random(1));
        }

        private static void AssertNoBudgetResult(SearchResults<KuhnAction> results, int threads)
        {
            // With no iterations the tables stay empty, so the summary falls back to the first legal action.
            Assert.Equal(KuhnKind.Check, results.BestAction.Kind);
            Assert.Equal(0.0, results.ItersPerThread);
            Assert.Equal(0, results.NumNodes);
            Assert.NotNull(results.ActionVisits);
            Assert.Empty(results.ActionVisits);
            Assert.Equal(2, results.ActionValues.Count);
            Assert.All(results.ActionValues.Values, value => Assert.True(double.IsNaN(value)));
            Assert.True(threads >= 1);
        }

        [Theory]
        [InlineData(1, false)]
        [InlineData(4, false)]
        [InlineData(1, true)]
        [InlineData(4, true)]
        public void SingleObserver_ZeroBudget_ReturnsTheFallbackAction(int threads, bool treeParallel)
        {
            AssertNoBudgetResult(SingleObserver(threads, treeParallel), threads);
        }

        [Theory]
        [InlineData(1, false)]
        [InlineData(4, false)]
        [InlineData(1, true)]
        [InlineData(4, true)]
        public void MultiObserver_ZeroBudget_ReturnsTheFallbackAction(int threads, bool treeParallel)
        {
            AssertNoBudgetResult(MultiObserver(threads, treeParallel), threads);
        }

        [Fact]
        public void ActionSeqNode_MissingChildren_ReportZeroAndNoNode()
        {
            var node = new ActionSeqNode<KuhnAction>(2);
            var action = new KuhnAction(KuhnKind.Bet);

            Assert.Null(node.GetChild(action));
            Assert.Equal(0, node.SelectCount(action));
            Assert.Equal(0, node.AvailableCount(action));
            Assert.Null(node.GetChild(null));
        }

        [Fact]
        public void MoveSeqNode_MissingAndNullMoves_ReportZeroAndNoNode()
        {
            var node = new MoveSeqNode<KuhnAction>();
            var action = new KuhnAction(KuhnKind.Call);

            Assert.Null(node.GetChild(action));
            Assert.Equal(0, node.SelectCount(action));
            Assert.Equal(0, node.AvailableCount(action));
            Assert.Null(node.GetChild((object)null));
            Assert.Null(node.GetChild("never played"));
        }

        [Fact]
        public void StateNode_MissingAndNullActions_ReportZeroAndNoNode()
        {
            var node = new StateNode<MancalaState, ChooseHole>(2, new MancalaState());
            var action = new ChooseHole(3);

            Assert.Null(node.GetChild(action));
            Assert.Null(node.GetChild(null));
            Assert.Equal(0, node.SelectCount(action));

            // Closed loop counts every branch as available whenever the parent is visited, whether or not the
            // child exists yet.
            Assert.Equal(node.VisitCount, node.AvailableCount(action));
        }

        [Fact]
        public void MostVisited_NoExpandedChildren_FallsBackToALegalBranch()
        {
            var node = new ActionSeqNode<KuhnAction>(2);
            var branches = new List<KuhnAction> { new KuhnAction(KuhnKind.Check), new KuhnAction(KuhnKind.Bet) };

            KuhnAction chosen = Procedures.MostVisited(node, branches, new Random(7));

            Assert.Contains(chosen, branches);
        }

        [Fact]
        public void NodeToString_ReportsTheStoredStatistics()
        {
            var actions = new ActionSeqNode<KuhnAction>(2);
            actions.UpdateScores(new[] { 1.0, 0.0 });
            Assert.Equal("ActionSeqNode{visits=1, available=0}", actions.ToString());

            var moves = new MoveSeqNode<KuhnAction>();
            moves.UpdateScore(1.0);
            Assert.Equal("MoveSeqNode{visits=1, available=0, score=1}", moves.ToString());

            var states = new StateNode<MancalaState, ChooseHole>(2, new MancalaState());
            states.UpdateScores(new[] { 1.0, 0.0 });
            Assert.Equal("StateNode{visits=1}", states.ToString());

            var table = new RealTable<MancalaState, ChooseHole>();
            Assert.Equal("size = 0", table.ToString());
        }

        [Fact]
        public void SearchToString_NamesTheAlgorithmAndParallelisation()
        {
            Assert.Equal("MCTS-RP", new Ismcts.ClosedLoop.RootParallel().ToString());
            Assert.Equal("MCTS-TP", new Ismcts.ClosedLoop.TreeParallel().ToString());
            Assert.Equal("OLMCTS-RP", new Ismcts.OpenLoop.RootParallel().ToString());
            Assert.Equal("OLMCTS-TP", new Ismcts.OpenLoop.TreeParallel().ToString());
            Assert.Equal("ISMCTS-RP", new Ismcts.Upstream.SingleObserver.RootParallel().ToString());
            Assert.Equal("ISMCTS-TP", new Ismcts.Upstream.SingleObserver.TreeParallel().ToString());
            Assert.Equal("MO-ISMCTS-RP", new Ismcts.Upstream.MultiObserver.RootParallel().ToString());
            Assert.Equal("MO-ISMCTS-TP", new Ismcts.Upstream.MultiObserver.TreeParallel().ToString());
            Assert.Equal("ISMCTS-IS-RP", new Ismcts.SingleObserver.RootParallel().ToString());
            Assert.Equal("ISMCTS-IS-TP", new Ismcts.SingleObserver.TreeParallel().ToString());
            Assert.Equal("MO-ISMCTS-IS-RP", new Ismcts.MultiObserver.RootParallel().ToString());
            Assert.Equal("MO-ISMCTS-IS-TP", new Ismcts.MultiObserver.TreeParallel().ToString());
        }
    }
}
