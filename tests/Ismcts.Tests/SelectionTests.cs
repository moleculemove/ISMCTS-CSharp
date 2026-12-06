using System;
using System.Collections.Generic;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    public class SelectionTests
    {
        [Fact]
        public void UctSelection_UnvisitedParent_ReturnsBranchFromList()
        {
            var parent = new ActionSeqNode<string>(2);
            var branches = new List<string> { "a", "b", "c" };

            for (int seed = 0; seed < 50; seed++)
            {
                string selected = Procedures.UctSelection<string>(parent, branches, 0, new Uct(), new Random(seed));
                Assert.Contains(selected, branches);
            }
        }

        [Fact]
        public void UctSelection_FavorUnexplored_SelectsUnvisitedBranch()
        {
            var parent = new ActionSeqNode<string>(2);
            parent.UpdateScores(new[] { 0.5, 0.5 });

            parent.CreateChildIfNotPresent("a");
            parent.GetChild("a").UpdateScores(new[] { 1.0, 0.0 });
            parent.GetChild("a").IncAvailableCount();

            parent.CreateChildIfNotPresent("b");

            var branches = new List<string> { "a", "b" };
            var uct = new Uct(1.0, true);

            for (int seed = 0; seed < 20; seed++)
            {
                string selected = Procedures.UctSelection<string>(parent, branches, 0, uct, new Random(seed));
                Assert.Equal("b", selected);
            }
        }

        [Fact]
        public void UctSelection_HigherMeanScore_SelectsBetterBranch()
        {
            var parent = new ActionSeqNode<string>(2);
            parent.UpdateScores(new[] { 0.5, 0.5 });

            parent.CreateChildIfNotPresent("a");
            parent.CreateChildIfNotPresent("b");
            for (int i = 0; i < 3; i++)
            {
                parent.GetChild("a").UpdateScores(new[] { 1.0, 0.0 });
                parent.GetChild("a").IncAvailableCount();
                parent.GetChild("b").UpdateScores(new[] { 0.0, 1.0 });
                parent.GetChild("b").IncAvailableCount();
            }

            var branches = new List<string> { "a", "b" };
            var uct = new Uct(1.0, false);

            for (int seed = 0; seed < 20; seed++)
            {
                string selected = Procedures.UctSelection<string>(parent, branches, 0, uct, new Random(seed));
                Assert.Equal("a", selected);
            }
        }

        [Fact]
        public void UctSelection_UnvisitedChildWithoutFavor_FallsBackToParentMean()
        {
            var parent = new ActionSeqNode<string>(2);
            parent.UpdateScores(new[] { 0.5, 0.5 });
            parent.CreateChildIfNotPresent("a");
            parent.CreateChildIfNotPresent("b");

            var branches = new List<string> { "a", "b" };
            var uct = new Uct(1.0, false);

            for (int seed = 0; seed < 20; seed++)
            {
                string selected = Procedures.UctSelection<string>(parent, branches, 0, uct, new Random(seed));
                Assert.Contains(selected, branches);
            }
        }

        [Fact]
        public void MostVisited_PicksMostVisitedBranch()
        {
            var node = new ActionSeqNode<string>(2);
            node.CreateChildIfNotPresent("a");
            node.CreateChildIfNotPresent("b");
            for (int i = 0; i < 3; i++)
                node.GetChild("a").UpdateScores(new[] { 1.0, 0.0 });
            node.GetChild("b").UpdateScores(new[] { 0.0, 1.0 });

            var branches = new List<string> { "a", "b" };

            for (int seed = 0; seed < 20; seed++)
                Assert.Equal("a", Procedures.MostVisited<string>(node, branches, new Random(seed)));
        }

        [Fact]
        public void MostVisited_AllZero_ReturnsBranchWithoutThrowing()
        {
            var node = new ActionSeqNode<string>(2);
            node.CreateChildIfNotPresent("a");
            node.CreateChildIfNotPresent("b");

            var branches = new List<string> { "a", "b" };

            for (int seed = 0; seed < 20; seed++)
            {
                string selected = Procedures.MostVisited<string>(node, branches, new Random(seed));
                Assert.Contains(selected, branches);
            }
        }

        [Fact]
        public void MostVisited_TiedBranches_ReturnsOneOfTied()
        {
            var node = new ActionSeqNode<string>(2);
            node.CreateChildIfNotPresent("a");
            node.CreateChildIfNotPresent("b");
            node.GetChild("a").UpdateScores(new[] { 1.0, 0.0 });
            node.GetChild("a").UpdateScores(new[] { 1.0, 0.0 });
            node.GetChild("b").UpdateScores(new[] { 0.0, 1.0 });
            node.GetChild("b").UpdateScores(new[] { 0.0, 1.0 });

            var branches = new List<string> { "a", "b" };

            for (int seed = 0; seed < 20; seed++)
            {
                string selected = Procedures.MostVisited<string>(node, branches, new Random(seed));
                Assert.Contains(selected, new[] { "a", "b" });
            }
        }

        [Fact]
        public void Summarize_NullRoots_ProducesEmptyDistributionAndFirstAction()
        {
            var actions = new List<KuhnAction>
            {
                new KuhnAction(KuhnKind.Check),
                new KuhnAction(KuhnKind.Bet),
            };
            var roots = new List<ActionSeqNode<KuhnAction>> { null, null };

            var results = InfoSetProcedures.Summarize<KuhnAction>(roots, 0, actions, new SearchStats(10, 5), 2, new Random(1));

            Assert.Equal(actions[0], results.BestAction);
            Assert.Equal(0, results.NumNodes);
            Assert.Equal(0, results.NumStates);
            Assert.Equal(5L, results.Duration);
            Assert.Equal(5.0, results.ItersPerThread, 12);

            // No non-null root ever contributed, so the visits dictionary stays empty and every action reads as zero.
            Assert.Empty(results.ActionVisits);
            foreach (KuhnAction action in actions)
                Assert.Equal(0, results.ActionVisits.TryGetValue(action, out int visited) ? visited : 0);
            Assert.Equal(actions.Count, results.ActionValues.Count);
            foreach (KuhnAction action in actions)
                Assert.True(double.IsNaN(results.ActionValues[action]));
        }

        [Fact]
        public void Summarize_TwoRoots_SumsVisitsAndValues()
        {
            var check = new KuhnAction(KuhnKind.Check);
            var bet = new KuhnAction(KuhnKind.Bet);
            var actions = new List<KuhnAction> { check, bet };

            var root1 = new ActionSeqNode<KuhnAction>(2);
            root1.CreateChildIfNotPresent(check);
            root1.CreateChildIfNotPresent(bet);
            for (int i = 0; i < 5; i++) root1.GetChild(check).UpdateScores(new[] { 1.0, 0.0 });
            root1.GetChild(bet).UpdateScores(new[] { 0.0, 1.0 });

            var root2 = new ActionSeqNode<KuhnAction>(2);
            root2.CreateChildIfNotPresent(check);
            root2.CreateChildIfNotPresent(bet);
            for (int i = 0; i < 4; i++) root2.GetChild(check).UpdateScores(new[] { 0.5, 0.5 });
            for (int i = 0; i < 2; i++) root2.GetChild(bet).UpdateScores(new[] { 0.0, 1.0 });

            var roots = new List<ActionSeqNode<KuhnAction>> { root1, root2 };
            var results = InfoSetProcedures.Summarize<KuhnAction>(roots, 0, actions, new SearchStats(20, 8), 1, new Random(2));

            Assert.Equal(check, results.BestAction);
            Assert.Equal(9, results.ActionVisits[check]);
            Assert.Equal(3, results.ActionVisits[bet]);
            Assert.Equal(7.0 / 9.0, results.ActionValues[check], 12);
            Assert.Equal(0.0, results.ActionValues[bet], 12);
            Assert.Equal(6, results.NumNodes);
            Assert.Equal(20.0, results.ItersPerThread, 12);
            Assert.Equal(8L, results.Duration);
        }

        [Fact]
        public void Summarize_NullRootSkipped_DoesNotAffectStats()
        {
            var check = new KuhnAction(KuhnKind.Check);
            var bet = new KuhnAction(KuhnKind.Bet);
            var actions = new List<KuhnAction> { check, bet };

            var root = new ActionSeqNode<KuhnAction>(2);
            root.CreateChildIfNotPresent(check);
            root.CreateChildIfNotPresent(bet);
            for (int i = 0; i < 3; i++) root.GetChild(check).UpdateScores(new[] { 1.0, 0.0 });
            root.GetChild(bet).UpdateScores(new[] { 0.0, 1.0 });

            var withNull = InfoSetProcedures.Summarize<KuhnAction>(
                new List<ActionSeqNode<KuhnAction>> { root, null }, 0, actions, new SearchStats(4, 2), 1, new Random(3));
            var without = InfoSetProcedures.Summarize<KuhnAction>(
                new List<ActionSeqNode<KuhnAction>> { root }, 0, actions, new SearchStats(4, 2), 1, new Random(3));

            Assert.Equal(check, withNull.BestAction);
            Assert.Equal(without.ActionVisits[check], withNull.ActionVisits[check]);
            Assert.Equal(without.ActionVisits[bet], withNull.ActionVisits[bet]);
            Assert.Equal(3, withNull.ActionVisits[check]);
            Assert.Equal(1, withNull.ActionVisits[bet]);
            Assert.Equal(without.NumNodes, withNull.NumNodes);
            Assert.Equal(3, withNull.NumNodes);
        }
    }
}
