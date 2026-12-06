// FINDINGS: implementation behaviour, recorded here, library left untouched.
// 1. MaxTime == 0 does NOT reliably stop before the first iteration, contrary to a natural reading. RunWorker
//    captures startTicks inside the worker, so the first budget check measures only the handful of nanoseconds
//    between two QueryPerformanceCounter reads. On a coarse counter (1 tick == 100 ns, i.e. Stopwatch.Frequency ==
//    10 MHz) that difference is 0, "0 > 0" is false, and the worker completes one iteration before the next check
//    stops it. Only on a counter fine enough to advance within that window is Iterations exactly 0. The test
//    therefore asserts the real invariant -- at most one iteration per worker -- instead of a strict zero, and
//    slows the iteration down so one pass is always enough to push elapsed time past zero.
// 2. With shareIterationBudget = true the shared SemaphoreSlim is created with initialCount == MaxIters, so a
//    MaxIters of 0 makes Wait(0) fail immediately; the shared-budget path does perform exactly zero iterations.
// 3. RunWorker tests MinTime before MaxIters, so a small MaxIters does not cap a search that is still inside
//    MinTime -- this is the documented "run at least MinTime even past MaxIters" behaviour.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ismcts;
using Xunit;

namespace Ismcts.Tests
{
    /// <summary>Direct tests of the internal parallel driver and its counters.</summary>
    public class SearchLoopTests
    {
        private static SearchParameters Parameters(int minTime, int maxTime, int maxIters, int threads) =>
            new SearchParameters(minTime, maxTime, maxIters, new Uct(), threads);

        [Fact]
        public void RootParallelBudget_GivesEveryWorkerTheFullBudget()
        {
            var parameters = Parameters(0, 60000, 100, 4);
            int calls = 0;

            SearchStats stats = SearchLoop.Run(parameters, new Random(1), false,
                (worker, rand) => Interlocked.Increment(ref calls));

            Assert.Equal(400L, stats.Iterations);
            Assert.Equal(400, calls);
            Assert.True(stats.DurationMs >= 0);
        }

        [Fact]
        public void TreeParallelBudget_IsSharedAcrossWorkers()
        {
            var parameters = Parameters(0, 60000, 100, 4);
            int calls = 0;
            var workers = new ConcurrentBag<int>();

            SearchStats stats = SearchLoop.Run(parameters, new Random(2), true, (worker, rand) =>
            {
                workers.Add(worker);
                Interlocked.Increment(ref calls);
            });

            Assert.InRange(stats.Iterations, 1L, 100L);
            Assert.Equal(stats.Iterations, (long)calls);
            Assert.All(workers, worker => Assert.InRange(worker, 0, 3));
        }

        [Fact]
        public void SingleWorker_ReusesTheCallersRandom()
        {
            List<int> first = RunSequence(7);
            List<int> second = RunSequence(7);
            Assert.Equal<int>(first, second);

            var parameters = Parameters(0, 60000, 10, 1);
            var rand = new Random(99);
            Random observed = null;
            SearchLoop.Run(parameters, rand, false, (worker, workerRand) => observed = workerRand);

            Assert.Same(rand, observed);
        }

        [Fact]
        public void MultipleWorkers_GetIndependentRandomStreams()
        {
            var parameters = Parameters(0, 60000, 20, 4);
            var rands = new Random[4];
            var recorded = new bool[4];

            SearchLoop.Run(parameters, new Random(1), false, (worker, rand) =>
            {
                // Each worker index is only touched by its own thread, so no synchronisation is needed.
                if (recorded[worker]) return;
                recorded[worker] = true;
                rands[worker] = rand;
            });

            Assert.All(recorded, seen => Assert.True(seen, "every worker should have run"));
            Assert.Equal(4, rands.Distinct().Count());
        }

        [Fact]
        public void ZeroMaxTime_StopsAfterAtMostOneIterationPerWorker()
        {
            // See FINDINGS 1: the worker times itself from its own start, so a zero MaxTime usually lets exactly one
            // iteration through before the following check ends the loop. Sleeping inside the iteration guarantees
            // the second check observes a positive elapsed time, which bounds each worker at one iteration.
            var parameters = Parameters(0, 0, 1000, 2);
            int calls = 0;

            SearchStats stats = SearchLoop.Run(parameters, new Random(3), false, (worker, rand) =>
            {
                Interlocked.Increment(ref calls);
                Thread.Sleep(1);
            });

            Assert.InRange(stats.Iterations, 0L, (long)parameters.ThreadCount);
            Assert.Equal(stats.Iterations, (long)calls);
        }

        [Fact]
        public void MinTime_IsHonouredEvenPastMaxIters()
        {
            var parameters = Parameters(50, 5000, 1, 1);

            SearchStats stats = SearchLoop.Run(parameters, new Random(4), false, (worker, rand) => { });

            Assert.True(stats.DurationMs >= 45, "duration was " + stats.DurationMs);
            Assert.True(stats.Iterations > 1, "iterations were " + stats.Iterations);
        }

        [Fact]
        public void ZeroMaxIters_RunsNothing()
        {
            var parameters = Parameters(0, 60000, 0, 2);
            int calls = 0;

            SearchStats stats = SearchLoop.Run(parameters, new Random(5), false,
                (worker, rand) => Interlocked.Increment(ref calls));

            Assert.Equal(0L, stats.Iterations);
            Assert.Equal(0, calls);
        }

        private static List<int> RunSequence(int seed)
        {
            var parameters = Parameters(0, 60000, 10, 1);
            var values = new List<int>();

            SearchLoop.Run(parameters, new Random(seed), false, (worker, rand) =>
            {
                lock (values) values.Add(rand.Next());
            });

            return values;
        }
    }
}
