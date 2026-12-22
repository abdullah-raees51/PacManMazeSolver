using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace PacManMazeSolver
{
    /// <summary>
    /// PARALLEL VERSION A (the proposal's method): level-synchronous BFS with TPL.
    /// The cells of one BFS level (the frontier) are cut into at most 'workers' blocks and
    /// Parallel.For expands the blocks at the same time. Parallel.For returns only when all
    /// blocks are finished, so it is also the barrier between two levels.
    /// </summary>
    public sealed class ParallelBfs
    {
        private readonly int workers;
        private readonly ParallelOptions options;
        private readonly Action<int> expandBlock;     // cached so no delegate is created per level

        // Shared by all workers while one level is expanded
        private Maze maze;
        private int[] frontier = new int[Maze.CellCount];
        private int[] next = new int[Maze.CellCount];
        private int frontierCount, nextCount, blocks;

        /// <summary>Same meaning as SequentialBfs.Parent. Also serves as the visited set.</summary>
        public readonly int[] Parent = new int[Maze.CellCount];

        // Filled only when Trace is on (GUI and tests), never during benchmarks
        public bool Trace;
        public readonly int[] ClaimedBy = new int[Maze.CellCount];
        public readonly ConcurrentDictionary<int, byte> ThreadIds = new ConcurrentDictionary<int, byte>();
        public int CellsClaimed;

        public ParallelBfs(int workers)
        {
            if (workers < 1) throw new ArgumentOutOfRangeException("workers");
            this.workers = workers;
            options = new ParallelOptions();
            options.MaxDegreeOfParallelism = workers;
            expandBlock = ExpandBlock;
        }

        /// <summary>Returns the shortest path length in moves, or Maze.NoPath.</summary>
        public int Solve(Maze m)
        {
            maze = m;
            for (int i = 0; i < Parent.Length; i++) Parent[i] = -1;
            if (Trace)
            {
                for (int i = 0; i < ClaimedBy.Length; i++) ClaimedBy[i] = -1;
                ThreadIds.Clear();
                CellsClaimed = 1;
                ClaimedBy[m.Start] = 0;
            }
            Parent[m.Start] = m.Start;
            frontier[0] = m.Start;
            frontierCount = 1;

            // One pass of this loop = one BFS level. The target is tested only after the whole
            // level is finished, so the first level that contains it gives the shortest length.
            while (frontierCount > 0 && Parent[m.Target] == -1)
            {
                nextCount = 0;
                blocks = Math.Min(workers, frontierCount);
                if (blocks == 1) ExpandBlock(0);                 // one cell cannot be divided
                else Parallel.For(0, blocks, options, expandBlock);

                int[] swap = frontier; frontier = next; next = swap;
                frontierCount = nextCount;
                if (Trace) CellsClaimed += nextCount;
            }
            return Parent[m.Target] == -1
                ? Maze.NoPath
                : PathTools.LengthTo(Parent, m.Start, m.Target);
        }

        /// <summary>Work of one worker: expand frontier[begin..end).</summary>
        private void ExpandBlock(int block)
        {
            int begin = block * frontierCount / blocks;
            int end = (block + 1) * frontierCount / blocks;
            byte[] cells = maze.Cells;
            int[] near = Maze.Neighbours;
            if (Trace) ThreadIds.TryAdd(Thread.CurrentThread.ManagedThreadId, 0);

            for (int i = begin; i < end; i++)
            {
                int cell = frontier[i];
                for (int k = 0; k < 4; k++)
                {
                    int n = near[cell * 4 + k];
                    if (n < 0 || cells[n] == Maze.Wall || Parent[n] != -1) continue;

                    // Atomic claim: only one worker can change Parent[n] from -1 to its own cell.
                    if (Interlocked.CompareExchange(ref Parent[n], cell, -1) != -1) continue;

                    // Atomic slot reservation: every worker writes to a different place in 'next'.
                    int slot = Interlocked.Increment(ref nextCount) - 1;
                    next[slot] = n;
                    if (Trace) ClaimedBy[n] = block;
                }
            }
        }
    }
}
