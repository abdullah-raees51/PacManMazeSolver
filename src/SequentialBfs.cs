using System;

namespace PacManMazeSolver
{
    /// <summary>Common result reading for both solvers: parent links lead from target back to start.</summary>
    public static class PathTools
    {
        /// <summary>Number of moves from start to a visited cell, found by following parent links.</summary>
        public static int LengthTo(int[] parent, int start, int cell)
        {
            int steps = 0;
            while (cell != start) { cell = parent[cell]; steps++; }
            return steps;
        }

        /// <summary>Returns the cells of the route in order start..target, or null if target was not reached.</summary>
        public static int[] Build(int[] parent, Maze maze)
        {
            if (parent[maze.Target] < 0) return null;
            int length = LengthTo(parent, maze.Start, maze.Target);
            int[] path = new int[length + 1];
            int cell = maze.Target;
            for (int i = length; i >= 0; i--) { path[i] = cell; cell = parent[cell]; }
            return path;
        }
    }

    /// <summary>
    /// SEQUENTIAL BASELINE: single-threaded Breadth-First Search with a FIFO queue.
    /// One object is reused for many mazes, so solving allocates no memory.
    /// </summary>
    public sealed class SequentialBfs
    {
        private readonly int[] queue = new int[Maze.CellCount];

        /// <summary>Parent[cell] = previous cell on the route; -1 = not visited; Parent[start] = start.</summary>
        public readonly int[] Parent = new int[Maze.CellCount];

        /// <summary>Returns the shortest path length in moves, or Maze.NoPath.</summary>
        public int Solve(Maze maze)
        {
            byte[] cells = maze.Cells;
            int[] near = Maze.Neighbours;
            int target = maze.Target;
            for (int i = 0; i < Parent.Length; i++) Parent[i] = -1;

            int head = 0, tail = 0;
            Parent[maze.Start] = maze.Start;
            queue[tail++] = maze.Start;

            while (head < tail)
            {
                int cell = queue[head++];
                for (int k = 0; k < 4; k++)
                {
                    int next = near[cell * 4 + k];
                    if (next < 0 || cells[next] == Maze.Wall || Parent[next] != -1) continue;
                    Parent[next] = cell;
                    if (next == target) return PathTools.LengthTo(Parent, maze.Start, target);
                    queue[tail++] = next;
                }
            }
            return Maze.NoPath;
        }
    }
}
