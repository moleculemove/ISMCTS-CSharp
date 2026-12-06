using System;
using System.Diagnostics;
using System.Threading;

namespace Ismcts
{
    /// <summary>Aggregate counters produced by a parallel search.</summary>
    internal readonly struct SearchStats
    {
        public SearchStats(long iterations, long durationMs)
        {
            Iterations = iterations;
            DurationMs = durationMs;
        }

        public long Iterations { get; }
        public long DurationMs { get; }
    }

    /// <summary>
    /// Runs a search on <see cref="SearchParameters.ThreadCount"/> dedicated threads and applies the shared time and
    /// iteration limits.
    /// </summary>
    internal static class SearchLoop
    {
        /// <summary>
        /// Runs <paramref name="iteration"/> on every worker until the limits are reached.
        /// </summary>
        /// <param name="p">The search parameters.</param>
        /// <param name="rand">The caller's source of randomness; each worker derives its own generator from it.</param>
        /// <param name="shareIterationBudget">
        /// True to split <see cref="SearchParameters.MaxIters"/> between the workers (tree parallelization); false to
        /// give every worker the full budget (root parallelization).
        /// </param>
        /// <param name="iteration">The work to perform on each iteration, given the worker index and its generator.</param>
        public static SearchStats Run(SearchParameters p, Random rand, bool shareIterationBudget,
            Action<int, Random> iteration)
        {
            var stopwatch = Stopwatch.StartNew();
            int threadCount = p.ThreadCount;

            // System.Random is not thread-safe, so every worker gets its own generator. Seeds are derived from the
            // caller's generator on this thread, which keeps a seeded run reproducible.
            var rands = new Random[threadCount];
            if (threadCount == 1)
            {
                rands[0] = rand;
            }
            else
            {
                for (int i = 0; i < threadCount; i++)
                    rands[i] = new Random(rand.Next());
            }

            using (SemaphoreSlim allowance = shareIterationBudget ? new SemaphoreSlim(p.MaxIters, int.MaxValue) : null)
            {
                var itersPerWorker = new int[threadCount];
                var workers = new Thread[threadCount];

                for (int w = 0; w < threadCount; w++)
                {
                    int worker = w;
                    workers[w] = new Thread(() =>
                        itersPerWorker[worker] = RunWorker(p, stopwatch, allowance,
                            () => iteration(worker, rands[worker])))
                    {
                        IsBackground = true,
                        Name = "mcts-worker-" + w
                    };
                    workers[w].Start();
                }

                for (int w = 0; w < threadCount; w++)
                    workers[w].Join();

                long total = 0;
                for (int w = 0; w < threadCount; w++)
                    total += itersPerWorker[w];

                return new SearchStats(total, stopwatch.ElapsedMilliseconds);
            }
        }

        private static int RunWorker(SearchParameters p, Stopwatch stopwatch, SemaphoreSlim allowance,
            Action iteration)
        {
            // The clock is read per worker from the shared stopwatch, so the limits apply to the search as a whole.
            long startTicks = stopwatch.ElapsedTicks;
            int iters = 0;

            while (true)
            {
                double elapsedMs = (stopwatch.ElapsedTicks - startTicks) * 1000.0 / Stopwatch.Frequency;
                if (elapsedMs > p.MaxTime) break;

                if (elapsedMs >= p.MinTime)
                {
                    if (allowance != null)
                    {
                        if (!allowance.Wait(0)) break;
                    }
                    else if (iters >= p.MaxIters) break;
                }

                iteration();
                iters++;
            }

            return iters;
        }
    }
}
