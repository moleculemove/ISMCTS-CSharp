using System;
using System.Collections.Generic;
using Xunit;

namespace Ismcts.Tests
{
    public class CoreTests
    {
        [Fact]
        public void Uct_DefaultConstructor_UsesDefaultExploration()
        {
            var uct = new Uct();

            Assert.Equal(Math.Sqrt(2.0), uct.ExplorationParam, 12);
            Assert.True(uct.FavorUnexplored);
        }

        [Fact]
        public void Uct_ExplicitConstructor_StoresParameters()
        {
            var uct = new Uct(0.5, false);

            Assert.Equal(0.5, uct.ExplorationParam, 12);
            Assert.False(uct.FavorUnexplored);
        }

        [Fact]
        public void Uct_DefaultExploration_IsSqrtTwo()
        {
            Assert.Equal(Math.Sqrt(2.0), Uct.DefaultExploration, 12);
        }

        [Fact]
        public void SearchParameters_NegativeMinTime_ThrowsOutOfRange()
        {
            var ex = Assert.Throws<ArgumentOutOfRangeException>(
                () => new SearchParameters(-1, 0, 0, new Uct(), 1));
            Assert.Equal("minTime", ex.ParamName);
        }

        [Fact]
        public void SearchParameters_MinTimeGreaterThanMaxTime_Throws()
        {
            var ex = Assert.Throws<ArgumentException>(
                () => new SearchParameters(5, 4, 0, new Uct(), 1));
            Assert.Equal("minTime", ex.ParamName);
        }

        [Fact]
        public void SearchParameters_NegativeMaxIters_ThrowsOutOfRange()
        {
            var ex = Assert.Throws<ArgumentOutOfRangeException>(
                () => new SearchParameters(0, 0, -1, new Uct(), 1));
            Assert.Equal("maxIters", ex.ParamName);
        }

        [Fact]
        public void SearchParameters_ThreadCountBelowOne_ThrowsOutOfRange()
        {
            var ex = Assert.Throws<ArgumentOutOfRangeException>(
                () => new SearchParameters(0, 0, 0, new Uct(), 0));
            Assert.Equal("threadCount", ex.ParamName);
        }

        [Fact]
        public void SearchParameters_NullUct_ThrowsArgumentNull()
        {
            var ex = Assert.Throws<ArgumentNullException>(
                () => new SearchParameters(0, 0, 0, null, 1));
            Assert.Equal("uct", ex.ParamName);
        }

        [Fact]
        public void SearchParameters_ValidArguments_StoresValues()
        {
            var uct = new Uct(0.7, false);
            var p = new SearchParameters(10, 20, 30, uct, 4);

            Assert.Equal(10L, p.MinTime);
            Assert.Equal(20L, p.MaxTime);
            Assert.Equal(30, p.MaxIters);
            Assert.Same(uct, p.Uct);
            Assert.Equal(4, p.ThreadCount);
        }

        [Fact]
        public void SearchParameters_EqualTimesAndZeroItersAndOneThread_AreValid()
        {
            var uct = new Uct();
            var p = new SearchParameters(7, 7, 0, uct, 1);

            Assert.Equal(7L, p.MinTime);
            Assert.Equal(7L, p.MaxTime);
            Assert.Equal(0, p.MaxIters);
            Assert.Equal(1, p.ThreadCount);
        }

        [Fact]
        public void SearchResults_WithoutDictionaries_LeavesThemNull()
        {
            var results = new SearchResults<string>("play", 12.5, 34L, 56, 7);

            Assert.Equal("play", results.BestAction);
            Assert.Equal(12.5, results.ItersPerThread, 12);
            Assert.Equal(34L, results.Duration);
            Assert.Equal(56, results.NumNodes);
            Assert.Equal(7, results.NumStates);
            Assert.Null(results.ActionVisits);
            Assert.Null(results.ActionValues);
        }

        [Fact]
        public void SearchResults_WithDictionaries_PreservesInstances()
        {
            var visits = new Dictionary<string, int> { ["a"] = 3 };
            var values = new Dictionary<string, double> { ["a"] = 0.25 };

            var results = new SearchResults<string>("a", 1.0, 2L, 3, 0, visits, values);

            Assert.Same(visits, results.ActionVisits);
            Assert.Same(values, results.ActionValues);
            Assert.Equal(3, results.ActionVisits["a"]);
            Assert.Equal(0.25, results.ActionValues["a"], 12);
        }

        [Fact]
        public void Vote_Add_IncrementsCounts()
        {
            var votes = new Dictionary<string, int>();

            Vote.Add(votes, "a");
            Vote.Add(votes, "a");
            Vote.Add(votes, "b");

            Assert.Equal(2, votes.Count);
            Assert.Equal(2, votes["a"]);
            Assert.Equal(1, votes["b"]);
        }

        [Fact]
        public void Vote_Pick_ReturnsMostVotedAction()
        {
            var votes = new Dictionary<string, int> { ["a"] = 2, ["b"] = 1 };

            Assert.Equal("a", Vote.Pick(votes));
        }
    }
}
