using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace PacManMazeSolver
{
    /// <summary>Correctness tests. Results are printed and saved to results\tests.csv.</summary>
    public static class Tests
    {
        private static StringBuilder csv;
        private static int failed;

        public static int RunAll(string folder)
        {
            csv = new StringBuilder("Id,Test,Checks,Result\r\n");
            failed = 0;
            Run("T1", "Known shortest lengths of the 5 built-in layouts", KnownLengths);
            Run("T2", "Target next to start gives length 1", AdjacentTarget);
            Run("T3", "Invalid mazes are rejected", InvalidInput);
            Run("T4", "Lengths equal an independent distance-relaxation oracle", Oracle);
            Run("T5", "Sequential = Version A = Version B on random mazes", AllVersionsEqual);
            Run("T6", "Every returned route is a legal path", LegalPaths);
            Run("T7", "Version A claims every cell at most once", NoDuplicateClaims);
            Run("T8", "Race stress: open grid solved repeatedly by 8 workers", RaceStress);
            Run("T9", "Version B really runs on more than one thread", UsesThreads);
            Run("T10", "Version A really runs blocks on more than one thread", delegate { return FrontierThreads(folder); });
            Console.WriteLine(failed == 0 ? "ALL TESTS PASSED" : failed + " TEST(S) FAILED");
            File.WriteAllText(Path.Combine(folder, "tests.csv"), csv.ToString());
            return failed;
        }

        private static void Run(string id, string name, Func<int> test)
        {
            string result; int checks = 0;
            try { checks = test(); result = "PASS"; }
            catch (Exception ex) { failed++; result = "FAIL: " + ex.Message.Replace(',', ';'); }
            Console.WriteLine("{0,-3}  {1,-60} {2,9:N0} checks  {3}", id, name, checks, result);
            csv.Append(id + "," + name + "," + checks + "," + result + "\r\n");
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        private static int KnownLengths()
        {
            Maze[] mazes = MazeLibrary.BuiltIn();
            int checks = 0;
            SequentialBfs seq = new SequentialBfs();
            for (int i = 0; i < mazes.Length; i++)
            {
                Check(seq.Solve(mazes[i]) == MazeLibrary.KnownLengths[i], "sequential, " + mazes[i].Name);
                checks++;
                for (int w = 1; w <= 8; w *= 2)
                {
                    Check(new ParallelBfs(w).Solve(mazes[i]) == MazeLibrary.KnownLengths[i],
                          "parallel, " + mazes[i].Name);
                    checks++;
                }
            }
            return checks;
        }

        private static int AdjacentTarget()
        {
            Maze m = Maze.Parse("Adjacent", "ST.........", "...........", "...........", "...........", "...........");
            Check(new SequentialBfs().Solve(m) == 1, "sequential");
            Check(new ParallelBfs(4).Solve(m) == 1, "parallel");
            return 2;
        }

        private static int InvalidInput()
        {
            string row = "...........";
            string[][] bad =
            {
                new string[] { "S..........", row, row, "..........T" },             // 4 rows
                new string[] { "S.........", row, row, row, "..........T" },         // 10 columns
                new string[] { row, row, row, row, "..........T" },                  // no start
                new string[] { "S..........", row, row, row, row },                  // no target
                new string[] { "S.........S", row, row, row, "..........T" },        // two starts
                new string[] { "S....?.....", row, row, row, "..........T" }         // bad character
            };
            foreach (string[] rows in bad)
            {
                bool rejected = false;
                try { Maze.Parse("Bad", rows); } catch (ArgumentException) { rejected = true; }
                Check(rejected, "an invalid maze was accepted");
            }
            return bad.Length;
        }

        /// <summary>Shortest distance without BFS: relax all cells until nothing changes.</summary>
        private static int OracleLength(Maze m)
        {
            int[] d = new int[Maze.CellCount];
            for (int i = 0; i < d.Length; i++) d[i] = int.MaxValue;
            d[m.Start] = 0;
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < d.Length; i++)
                {
                    if (m.Cells[i] == Maze.Wall || d[i] == int.MaxValue) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int n = Maze.Neighbours[i * 4 + k];
                        if (n >= 0 && m.Cells[n] != Maze.Wall && d[i] + 1 < d[n]) { d[n] = d[i] + 1; changed = true; }
                    }
                }
            }
            return d[m.Target] == int.MaxValue ? Maze.NoPath : d[m.Target];
        }

        private static int Oracle()
        {
            Maze[] mazes = MazeLibrary.RandomBatch(10000, 11, false);
            SequentialBfs seq = new SequentialBfs();
            int unsolvable = 0;
            foreach (Maze m in mazes)
            {
                int expected = OracleLength(m);
                if (expected == Maze.NoPath) unsolvable++;
                Check(seq.Solve(m) == expected, "sequential length differs from oracle");
            }
            Check(unsolvable > 0 && unsolvable < mazes.Length, "test set must mix solvable and unsolvable mazes");
            Console.WriteLine("    T4 test set: {0:N0} solvable, {1:N0} without a path", mazes.Length - unsolvable, unsolvable);
            return mazes.Length;
        }

        private static int AllVersionsEqual()
        {
            Maze[] mazes = MazeLibrary.RandomBatch(10000, 22, false);
            int[] seq = new int[mazes.Length], par = new int[mazes.Length];
            BatchSolver.Sequential(mazes, seq);
            int checks = 0;
            for (int w = 1; w <= 8; w *= 2)
            {
                Array.Clear(par, 0, par.Length);
                BatchSolver.FrontierParallel(mazes, par, w);
                for (int i = 0; i < seq.Length; i++) { Check(seq[i] == par[i], "version A, workers=" + w); checks++; }
                Array.Clear(par, 0, par.Length);
                BatchSolver.BatchParallel(mazes, par, w, null);
                for (int i = 0; i < seq.Length; i++) { Check(seq[i] == par[i], "version B, workers=" + w); checks++; }
            }
            return checks;
        }

        private static void CheckPath(Maze m, int[] parent, int length)
        {
            int[] path = PathTools.Build(parent, m);
            Check(path != null && path.Length == length + 1, "route length");
            Check(path[0] == m.Start && path[path.Length - 1] == m.Target, "route ends");
            bool[] seen = new bool[Maze.CellCount];
            for (int i = 0; i < path.Length; i++)
            {
                Check(m.Cells[path[i]] != Maze.Wall, "route enters a wall");
                Check(!seen[path[i]], "route repeats a cell");
                seen[path[i]] = true;
                if (i == 0) continue;
                int dr = Math.Abs(path[i] / Maze.Cols - path[i - 1] / Maze.Cols);
                int dc = Math.Abs(path[i] % Maze.Cols - path[i - 1] % Maze.Cols);
                Check(dr + dc == 1, "route jumps");
            }
        }

        private static int LegalPaths()
        {
            Maze[] mazes = MazeLibrary.RandomBatch(5000, 33, true);
            SequentialBfs seq = new SequentialBfs();
            ParallelBfs par = new ParallelBfs(4);
            foreach (Maze m in mazes)
            {
                CheckPath(m, seq.Parent, seq.Solve(m));
                CheckPath(m, par.Parent, par.Solve(m));
            }
            return mazes.Length * 2;
        }

        private static int NoDuplicateClaims()
        {
            Maze[] mazes = MazeLibrary.RandomBatch(5000, 44, false);
            ParallelBfs par = new ParallelBfs(8);
            par.Trace = true;
            foreach (Maze m in mazes)
            {
                par.Solve(m);
                int visited = 0;
                for (int i = 0; i < Maze.CellCount; i++) if (par.Parent[i] != -1) visited++;
                Check(visited == par.CellsClaimed, "a cell was queued twice or lost");
            }
            return mazes.Length;
        }

        private static int RaceStress()
        {
            Maze open = MazeLibrary.BuiltIn()[1];
            ParallelBfs par = new ParallelBfs(8);
            for (int i = 0; i < 20000; i++) Check(par.Solve(open) == 14, "wrong length in repetition " + i);
            return 20000;
        }

        /// <summary>
        /// Solves the 10,000 benchmark mazes with tracing on and counts the solves in which two or
        /// more threads expanded cells. Also saves the shares to results\threads.csv.
        /// </summary>
        private static int FrontierThreads(string folder)
        {
            if (Environment.ProcessorCount < 2) return 0;
            Maze[] mazes = MazeLibrary.RandomBatch(10000, 2026, true);
            StringBuilder table = new StringBuilder("Workers,Solves,SolvesWithTwoOrMoreThreads\r\n");
            int best = 0;
            for (int w = 2; w <= 8; w *= 2)
            {
                ParallelBfs par = new ParallelBfs(w);
                par.Trace = true;
                int multi = 0;
                foreach (Maze m in mazes) { par.Solve(m); if (par.ThreadIds.Count > 1) multi++; }
                table.Append(w + "," + mazes.Length + "," + multi + "\r\n");
                Console.WriteLine("    T10 workers={0}: {1:N0} of {2:N0} solves used 2 or more threads", w, multi, mazes.Length);
                best = Math.Max(best, multi);
            }
            File.WriteAllText(Path.Combine(folder, "threads.csv"), table.ToString());
            Check(best > 0, "only one thread was ever used");
            return 3 * mazes.Length;
        }

        private static int UsesThreads()
        {
            if (Environment.ProcessorCount < 2) return 0;
            Maze[] mazes = MazeLibrary.RandomBatch(100000, 55, true);
            ConcurrentDictionary<int, byte> ids = new ConcurrentDictionary<int, byte>();
            BatchSolver.BatchParallel(mazes, new int[mazes.Length], Environment.ProcessorCount, ids);
            Console.WriteLine("    T9 distinct managed threads used: {0}", ids.Count);
            Check(ids.Count > 1, "only one thread was used");
            return 1;
        }
    }
}
