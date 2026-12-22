using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace PacManMazeSolver
{
    /// <summary>Solves a whole batch of mazes. lengths[i] receives the answer for mazes[i].</summary>
    public static class BatchSolver
    {
        /// <summary>Baseline: one thread, one maze after another.</summary>
        public static void Sequential(Maze[] mazes, int[] lengths)
        {
            SequentialBfs solver = new SequentialBfs();
            for (int i = 0; i < mazes.Length; i++) lengths[i] = solver.Solve(mazes[i]);
        }

        /// <summary>Version A: mazes one after another, each one solved by the frontier-parallel BFS.</summary>
        public static void FrontierParallel(Maze[] mazes, int[] lengths, int workers)
        {
            ParallelBfs solver = new ParallelBfs(workers);
            for (int i = 0; i < mazes.Length; i++) lengths[i] = solver.Solve(mazes[i]);
        }

        /// <summary>
        /// Version B: the batch is the data that is divided. Index ranges of mazes are handed to
        /// the workers; each worker owns a private SequentialBfs object, so there are no locks.
        /// </summary>
        public static void BatchParallel(Maze[] mazes, int[] lengths, int workers,
                                         ConcurrentDictionary<int, byte> threadIds)
        {
            ParallelOptions options = new ParallelOptions();
            options.MaxDegreeOfParallelism = workers;
            int chunk = Math.Max(1, mazes.Length / (workers * 8));   // about 8 chunks per worker

            Parallel.ForEach(
                Partitioner.Create(0, mazes.Length, chunk),
                options,
                () => new SequentialBfs(),                           // private solver per task
                (range, state, solver) =>
                {
                    if (threadIds != null) threadIds.TryAdd(Thread.CurrentThread.ManagedThreadId, 0);
                    for (int i = range.Item1; i < range.Item2; i++) lengths[i] = solver.Solve(mazes[i]);
                    return solver;
                },
                solver => { });
        }
    }
}
