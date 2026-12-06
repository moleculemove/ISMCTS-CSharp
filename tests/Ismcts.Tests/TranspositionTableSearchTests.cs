using System;
using Ismcts;
using Ismcts.Samples;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>The <c>useTable</c> flag on closed-loop MCTS must actually switch the transposition table on and off.</summary>
    public class TranspositionTableSearchTests
    {
        [Theory]
        [InlineData("RootParallel", true)]
        [InlineData("TreeParallel", true)]
        [InlineData("RootParallel", false)]
        [InlineData("TreeParallel", false)]
        public void ClosedLoop_NumStatesReflectsWhetherTheTableWasUsed(string algorithm, bool useTable)
        {
            var parameters = new SearchParameters(0, 60000, 300, new Uct(), 1);

            SearchResults<ChooseHole> results = algorithm == "RootParallel"
                ? new Ismcts.ClosedLoop.RootParallel()
                    .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, new Random(4), useTable)
                : new Ismcts.ClosedLoop.TreeParallel()
                    .Search<MancalaState, ChooseHole>(2, new MancalaState(), parameters, new Random(4), useTable);

            if (useTable) Assert.True(results.NumStates > 0, "a real table should have recorded states");
            else Assert.Equal(0, results.NumStates);
        }
    }
}
