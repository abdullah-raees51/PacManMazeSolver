using System;
using System.Collections.Generic;

namespace PacManMazeSolver
{
    /// <summary>
    /// A fixed 5 x 11 maze. Cells are stored in one byte array in row-major order,
    /// so cell index = row * 11 + column (0..54).
    /// </summary>
    public sealed class Maze
    {
        public const int Rows = 5;
        public const int Cols = 11;
        public const int CellCount = Rows * Cols;   // 55
        public const int NoPath = -1;

        public const byte Open = 0;
        public const byte Wall = 1;
        public const byte Collectible = 2;          // walkable; display only

        /// <summary>
        /// Neighbours[cell * 4 + k] is the k-th neighbour (up, down, left, right) of a cell,
        /// or -1 when that move would leave the grid. Built once and only read afterwards,
        /// so every thread can use it without a lock.
        /// </summary>
        public static readonly int[] Neighbours = BuildNeighbours();

        public readonly string Name;
        public readonly byte[] Cells;
        public readonly int Start;
        public readonly int Target;

        public Maze(string name, byte[] cells, int start, int target)
        {
            if (cells == null || cells.Length != CellCount)
                throw new ArgumentException("A maze must have exactly 55 cells (5 x 11).");
            if (start < 0 || start >= CellCount || target < 0 || target >= CellCount || start == target)
                throw new ArgumentException("Start and target must be two different cells inside the grid.");
            if (cells[start] == Wall || cells[target] == Wall)
                throw new ArgumentException("Start and target cannot be walls.");
            Name = name;
            Cells = cells;
            Start = start;
            Target = target;
        }

        /// <summary>
        /// Reads a maze from 5 strings of 11 characters:
        /// '#' wall, '.' open cell, '*' collectible, 'S' start, 'T' target.
        /// </summary>
        public static Maze Parse(string name, params string[] rows)
        {
            if (rows == null || rows.Length != Rows)
                throw new ArgumentException("A maze must have exactly 5 rows.");
            byte[] cells = new byte[CellCount];
            int start = -1, target = -1;
            for (int r = 0; r < Rows; r++)
            {
                if (rows[r].Length != Cols)
                    throw new ArgumentException("Row " + (r + 1) + " must have exactly 11 characters.");
                for (int c = 0; c < Cols; c++)
                {
                    int i = r * Cols + c;
                    switch (rows[r][c])
                    {
                        case '#': cells[i] = Wall; break;
                        case '.': cells[i] = Open; break;
                        case '*': cells[i] = Collectible; break;
                        case 'S':
                            if (start >= 0) throw new ArgumentException("A maze must have exactly one start cell.");
                            start = i; break;
                        case 'T':
                            if (target >= 0) throw new ArgumentException("A maze must have exactly one target cell.");
                            target = i; break;
                        default:
                            throw new ArgumentException("Unknown maze character: " + rows[r][c]);
                    }
                }
            }
            if (start < 0 || target < 0)
                throw new ArgumentException("A maze must have one start cell and one target cell.");
            return new Maze(name, cells, start, target);
        }

        private static int[] BuildNeighbours()
        {
            int[] table = new int[CellCount * 4];
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    int i = r * Cols + c;
                    table[i * 4 + 0] = r > 0 ? i - Cols : -1;          // up
                    table[i * 4 + 1] = r < Rows - 1 ? i + Cols : -1;   // down
                    table[i * 4 + 2] = c > 0 ? i - 1 : -1;             // left
                    table[i * 4 + 3] = c < Cols - 1 ? i + 1 : -1;      // right
                }
            return table;
        }
    }

    /// <summary>The five fixed layouts and the seeded random maze generator.</summary>
    public static class MazeLibrary
    {
        /// <summary>Shortest-path lengths of BuiltIn(), worked out separately from the C# code.</summary>
        public static readonly int[] KnownLengths = { 22, 14, 34, 14, Maze.NoPath };

        public static Maze[] BuiltIn()
        {
            return new Maze[]
            {
                Maze.Parse("Classic",
                    "S.*#..*..#.",
                    ".#.#.###.#*",
                    "*#...#.*.#.",
                    ".###*#.###.",
                    "..*..#..*.T"),
                Maze.Parse("Open grid",
                    "S....*.....",
                    "..*.....*..",
                    ".....*.....",
                    "..*.....*..",
                    ".....*....T"),
                Maze.Parse("Serpentine",
                    "S...*...*..",
                    "##########.",
                    "..*...*...*",
                    ".##########",
                    "...*...*..T"),
                Maze.Parse("Two routes",
                    "S...*...*..",
                    ".#########.",
                    "*#########*",
                    ".#########.",
                    "...*...*..T"),
                Maze.Parse("No path",
                    "S.*..#..*..",
                    ".....#.....",
                    "..*..#..*..",
                    ".....#.....",
                    "..*..#....T")
            };
        }

        /// <summary>
        /// Random maze: start is the top-left cell and target the bottom-right cell; every other
        /// cell is a wall with probability 0.30, otherwise a collectible with probability 0.20.
        /// </summary>
        public static Maze Random(Random rng, string name)
        {
            byte[] cells = new byte[Maze.CellCount];
            for (int i = 1; i < Maze.CellCount - 1; i++)
            {
                if (rng.NextDouble() < 0.30) cells[i] = Maze.Wall;
                else if (rng.NextDouble() < 0.20) cells[i] = Maze.Collectible;
            }
            return new Maze(name, cells, 0, Maze.CellCount - 1);
        }

        /// <summary>Generates mazes; with solvableOnly, layouts that have no path are thrown away.</summary>
        public static Maze[] RandomBatch(int count, int seed, bool solvableOnly)
        {
            Random rng = new Random(seed);
            SequentialBfs check = new SequentialBfs();
            Maze[] mazes = new Maze[count];
            int filled = 0;
            while (filled < count)
            {
                Maze m = Random(rng, "Random");
                if (solvableOnly && check.Solve(m) == Maze.NoPath) continue;
                mazes[filled++] = m;
            }
            return mazes;
        }
    }
}
