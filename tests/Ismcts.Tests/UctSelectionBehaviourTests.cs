using System;
using System.Collections.Generic;
using Ismcts;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>
    /// Focused checks on the shape of the UCT formula, as opposed to the arg-max the other suites exercise: with a
    /// non-zero exploration constant a rarely visited branch has to be able to overtake a better-exploited one.
    /// </summary>
    public class UctSelectionBehaviourTests
    {
        // Parent visited 10 times. Branch 0 is well exploited (9 visits out of 10, mean 0.5); branch 1 appeared later,
        // so it has been available 3 times but visited once with a mean of 0. With sqrt(2) the exploration term is
        // large enough for branch 1 to win; with 0 it cannot.
        private static ActionSeqNode<int> BuildParent(out List<int> branches)
        {
            var parent = new ActionSeqNode<int>(1);
            for (int i = 0; i < 10; i++) parent.UpdateScores(new[] { 0.0 });

            parent.CreateChildIfNotPresent(0);
            parent.CreateChildIfNotPresent(1);

            ActionSeqNode<int> wellExploited = parent.GetChild(0);
            for (int i = 0; i < 9; i++) wellExploited.UpdateScores(new[] { 0.5 });
            for (int i = 0; i < 10; i++) wellExploited.IncAvailableCount();

            ActionSeqNode<int> rarelyVisited = parent.GetChild(1);
            rarelyVisited.UpdateScores(new[] { 0.0 });
            for (int i = 0; i < 3; i++) rarelyVisited.IncAvailableCount();

            branches = new List<int> { 0, 1 };
            return parent;
        }

        [Fact]
        public void UctSelection_DefaultExploration_PrefersTheUnderVisitedBranch()
        {
            ActionSeqNode<int> parent = BuildParent(out List<int> branches);

            int chosen = Procedures.UctSelection(parent, branches, 0, new Uct(), new Random(1));

            Assert.Equal(1, chosen);
        }

        [Fact]
        public void UctSelection_ZeroExploration_PrefersTheHigherMean()
        {
            ActionSeqNode<int> parent = BuildParent(out List<int> branches);

            int chosen = Procedures.UctSelection(parent, branches, 0, new Uct(0.0, false), new Random(1));

            Assert.Equal(0, chosen);
        }

        [Fact]
        public void UctSelection_UsesTheActingPlayersScore()
        {
            // A root where player 0's only visited branch is bad and player 1's is good: each player must pick its own.
            var parent = new ActionSeqNode<int>(2);
            for (int i = 0; i < 5; i++) parent.UpdateScores(new[] { 0.5, 0.5 });

            parent.CreateChildIfNotPresent(0);
            parent.CreateChildIfNotPresent(1);
            parent.GetChild(0).UpdateScores(new[] { 0.0, 1.0 });
            parent.GetChild(0).IncAvailableCount();
            parent.GetChild(1).UpdateScores(new[] { 1.0, 0.0 });
            parent.GetChild(1).IncAvailableCount();

            var branches = new List<int> { 0, 1 };
            var noExploration = new Uct(0.0, false);

            Assert.Equal(1, Procedures.UctSelection(parent, branches, 0, noExploration, new Random(1)));
            Assert.Equal(0, Procedures.UctSelection(parent, branches, 1, noExploration, new Random(1)));
        }
    }
}
