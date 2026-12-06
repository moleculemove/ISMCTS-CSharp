using System;
using System.Collections.Generic;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>Vote aggregation, unvisited-action reporting and the favour-unexplored fallback.</summary>
    public class VotingAndFallbackTests
    {
        private static readonly KuhnAction Check = new KuhnAction(KuhnKind.Check);
        private static readonly KuhnAction Bet = new KuhnAction(KuhnKind.Bet);

        private static List<KuhnAction> Actions() => new List<KuhnAction> { Check, Bet };

        private static ActionSeqNode<KuhnAction> RootWithVisits(int checkVisits, int betVisits)
        {
            var root = new ActionSeqNode<KuhnAction>(2);
            root.CreateChildIfNotPresent(Check);
            root.CreateChildIfNotPresent(Bet);

            for (int i = 0; i < checkVisits; i++) root.GetChild(Check).UpdateScores(new[] { 1.0, 0.0 });
            for (int i = 0; i < betVisits; i++) root.GetChild(Bet).UpdateScores(new[] { 1.0, 0.0 });
            return root;
        }

        [Fact]
        public void Summarize_AggregatesVisitsAcrossRoots()
        {
            var first = RootWithVisits(1, 2);
            var second = RootWithVisits(3, 4);

            SearchResults<KuhnAction> results = InfoSetProcedures.Summarize(
                new List<ActionSeqNode<KuhnAction>> { first, second }, 0, Actions(),
                new SearchStats(10, 1), 2, new Random(1));

            Assert.Equal(4, results.ActionVisits[Check]);
            Assert.Equal(6, results.ActionVisits[Bet]);
            Assert.Equal(5.0, results.ItersPerThread);
        }

        [Fact]
        public void Summarize_MajorityVoteBeatsTheSingleTreeWithMoreVisits()
        {
            // Two trees prefer check (one strongly), one prefers bet: the vote is 2 to 1 for check.
            var roots = new List<ActionSeqNode<KuhnAction>>
            {
                RootWithVisits(5, 0),
                RootWithVisits(5, 0),
                RootWithVisits(1, 9),
            };

            SearchResults<KuhnAction> results = InfoSetProcedures.Summarize(
                roots, 0, Actions(), new SearchStats(20, 1), 3, new Random(1));

            Assert.Equal(KuhnKind.Check, results.BestAction.Kind);
            Assert.Equal(11, results.ActionVisits[Check]);
            Assert.Equal(9, results.ActionVisits[Bet]);
        }

        [Fact]
        public void Summarize_UnvisitedActionReportsNaNWhileTheVisitedOneReportsItsMean()
        {
            var root = new ActionSeqNode<KuhnAction>(2);
            root.CreateChildIfNotPresent(Check);
            root.GetChild(Check).UpdateScores(new[] { 0.25, 0.75 });

            SearchResults<KuhnAction> results = InfoSetProcedures.Summarize(
                new List<ActionSeqNode<KuhnAction>> { root }, 0, Actions(),
                new SearchStats(1, 1), 1, new Random(1));

            Assert.Equal(1, results.ActionVisits[Check]);
            Assert.Equal(0, results.ActionVisits[Bet]);
            Assert.Equal(0.25, results.ActionValues[Check], 12);
            Assert.True(double.IsNaN(results.ActionValues[Bet]));
        }

        [Fact]
        public void UctSelection_WithoutFavourUnexplored_AnUnvisitedBranchScoredAtTheParentMean()
        {
            // Parent mean 0.9; the only visited branch has mean 0.1. With exploration disabled the unvisited branch
            // inherits the parent's mean and therefore wins.
            var highParent = BuildParent(0.9, out List<int> branches);
            Assert.Equal(1, Procedures.UctSelection(highParent, branches, 0, new Uct(0.0, false), new Random(1)));

            // Parent mean 0.1; the visited branch (mean 0.9) wins instead.
            var lowParent = BuildParent(0.1, out List<int> lowBranches);
            Assert.Equal(0, Procedures.UctSelection(lowParent, lowBranches, 0, new Uct(0.0, false), new Random(1)));
        }

        private static ActionSeqNode<int> BuildParent(double mean, out List<int> branches)
        {
            var parent = new ActionSeqNode<int>(1);
            for (int i = 0; i < 10; i++) parent.UpdateScores(new[] { mean });

            parent.CreateChildIfNotPresent(0);
            parent.CreateChildIfNotPresent(1);
            parent.GetChild(0).UpdateScores(new[] { 0.1 });
            parent.GetChild(0).IncAvailableCount();
            parent.GetChild(1).IncAvailableCount();

            branches = new List<int> { 0, 1 };
            return parent;
        }
    }
}
