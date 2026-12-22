using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text;
using System.Windows.Forms;

namespace PacManMazeSolver
{
    /// <summary>
    /// Measures sequential BFS, Version A and Version B on the same batches of mazes.
    /// Writes results\raw_runs.csv, results\summary.csv, results\frontier.csv, results\environment.txt.
    /// </summary>
    public static class Benchmark
    {
        private const int Seed = 2026;
        private const int Runs = 10;                      // measured runs; one extra warm-up run is discarded
        private static readonly int[] Sizes = { 1000, 10000, 100000, 500000 };
        private const int LargestSizeForA = 10000;        // version A is too slow for larger batches

        private sealed class Config
        {
            public string Version;
            public int Workers;
            public double[] Ms = new double[Runs];
        }

        public static void RunAll(string folder)
        {
            File.WriteAllText(Path.Combine(folder, "environment.txt"), EnvironmentReport());
            Console.WriteLine(EnvironmentReport());

            List<int> workerCounts = new List<int>();
            for (int w = 1; w < Environment.ProcessorCount; w *= 2) workerCounts.Add(w);
            workerCounts.Add(Environment.ProcessorCount);

            StringBuilder raw = new StringBuilder("Batch,Version,Workers,Run,Milliseconds\r\n");
            StringBuilder sum = new StringBuilder(
                "Batch,Version,Workers,MeanMs,StdDevMs,MinMs,MaxMs,Speedup,Efficiency\r\n");

            FrontierStatistics(folder);

            foreach (int size in Sizes)
            {
                Maze[] mazes = MazeLibrary.RandomBatch(size, Seed, true);
                int[] expected = new int[size], lengths = new int[size];
                BatchSolver.Sequential(mazes, expected);

                List<Config> configs = new List<Config>();
                configs.Add(new Config { Version = "Sequential", Workers = 1 });
                foreach (int w in workerCounts)
                    if (size <= LargestSizeForA) configs.Add(new Config { Version = "A", Workers = w });
                foreach (int w in workerCounts) configs.Add(new Config { Version = "B", Workers = w });

                // Configurations take turns inside every run, so slow changes of the CPU clock
                // (heat, power management) affect all of them alike.
                for (int run = -1; run < Runs; run++)
                    foreach (Config c in configs)
                    {
                        Array.Clear(lengths, 0, size);
                        double ms = Time(c, mazes, lengths);
                        for (int i = 0; i < size; i++)
                            if (lengths[i] != expected[i]) throw new Exception("Wrong result in version " + c.Version);
                        if (run >= 0) c.Ms[run] = ms;
                    }

                double sequentialMean = Mean(configs[0].Ms);
                Console.WriteLine("\r\nBatch of {0:N0} mazes", size);
                Console.WriteLine("  Version     Workers   Mean ms    StdDev   Speedup  Efficiency");
                foreach (Config c in configs)
                {
                    for (int r = 0; r < Runs; r++)
                        raw.AppendLine(Csv(size, c.Version, c.Workers, r + 1, c.Ms[r]));
                    double mean = Mean(c.Ms), sd = StdDev(c.Ms), speedup = sequentialMean / mean;
                    double min = double.MaxValue, max = 0;
                    foreach (double v in c.Ms) { min = Math.Min(min, v); max = Math.Max(max, v); }
                    sum.AppendLine(Csv(size, c.Version, c.Workers, mean, sd, min, max, speedup, speedup / c.Workers));
                    Console.WriteLine("  {0,-10} {1,8} {2,9:F3} {3,9:F3} {4,9:F3} {5,10:P1}",
                        c.Version, c.Workers, mean, sd, speedup, speedup / c.Workers);
                }
            }
            File.WriteAllText(Path.Combine(folder, "raw_runs.csv"), raw.ToString());
            File.WriteAllText(Path.Combine(folder, "summary.csv"), sum.ToString());
            Console.WriteLine("\r\nBenchmark finished. Files saved in " + folder);
        }

        private static double Time(Config c, Maze[] mazes, int[] lengths)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Stopwatch watch = Stopwatch.StartNew();
            if (c.Version == "Sequential") BatchSolver.Sequential(mazes, lengths);
            else if (c.Version == "A") BatchSolver.FrontierParallel(mazes, lengths, c.Workers);
            else BatchSolver.BatchParallel(mazes, lengths, c.Workers, null);
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>
        /// Counts how many cells each BFS level holds in the 10,000-maze batch. This gives the upper
        /// limit of version A: with p workers a level of f cells needs at least ceil(f / p) steps.
        /// </summary>
        private static void FrontierStatistics(string folder)
        {
            Maze[] mazes = MazeLibrary.RandomBatch(10000, Seed, true);
            long levels = 0, cells = 0, oneCell = 0;
            int widest = 0;
            int[] p = { 2, 4, 8 };
            long[] steps = new long[p.Length];
            int[] depth = new int[Maze.CellCount];
            foreach (Maze m in mazes)
            {
                for (int i = 0; i < depth.Length; i++) depth[i] = -1;
                List<int> frontier = new List<int>();
                frontier.Add(m.Start);
                depth[m.Start] = 0;
                while (frontier.Count > 0 && depth[m.Target] == -1)
                {
                    levels++;
                    cells += frontier.Count;
                    if (frontier.Count == 1) oneCell++;
                    widest = Math.Max(widest, frontier.Count);
                    for (int j = 0; j < p.Length; j++) steps[j] += (frontier.Count + p[j] - 1) / p[j];
                    List<int> next = new List<int>();
                    foreach (int cell in frontier)
                        for (int k = 0; k < 4; k++)
                        {
                            int n = Maze.Neighbours[cell * 4 + k];
                            if (n < 0 || m.Cells[n] == Maze.Wall || depth[n] != -1) continue;
                            depth[n] = depth[cell] + 1;
                            next.Add(n);
                        }
                    frontier = next;
                }
            }
            StringBuilder s = new StringBuilder("Quantity,Value\r\n");
            s.AppendLine(Csv("Mean levels per maze", (double)levels / mazes.Length));
            s.AppendLine(Csv("Mean cells expanded per maze", (double)cells / mazes.Length));
            s.AppendLine(Csv("Mean frontier width", (double)cells / levels));
            s.AppendLine(Csv("Widest frontier", widest));
            s.AppendLine(Csv("Share of levels with one cell", (double)oneCell / levels));
            for (int j = 0; j < p.Length; j++)
                s.AppendLine(Csv("Upper limit of speedup with " + p[j] + " workers", (double)cells / steps[j]));
            File.WriteAllText(Path.Combine(folder, "frontier.csv"), s.ToString());
            Console.WriteLine(s.ToString());
        }

        private static string EnvironmentReport()
        {
            StringBuilder s = new StringBuilder();
            s.AppendLine("CPU: " + Wmi("Win32_Processor", "Name").Trim());
            s.AppendLine("Physical cores: " + Wmi("Win32_Processor", "NumberOfCores"));
            s.AppendLine("Logical processors: " + Environment.ProcessorCount);
            s.AppendLine("Max clock (MHz): " + Wmi("Win32_Processor", "MaxClockSpeed"));
            double bytes;
            double.TryParse(Wmi("Win32_ComputerSystem", "TotalPhysicalMemory"), out bytes);
            s.AppendLine("RAM (GB): " + (bytes / (1024.0 * 1024 * 1024)).ToString("F1", CultureInfo.InvariantCulture));
            s.AppendLine("Computer model: " + Wmi("Win32_ComputerSystem", "Model"));
            s.AppendLine("Operating system: " + Wmi("Win32_OperatingSystem", "Caption") + " build "
                         + Wmi("Win32_OperatingSystem", "BuildNumber"));
            s.AppendLine("64-bit process: " + Environment.Is64BitProcess);
            s.AppendLine("CLR version: " + Environment.Version);
            object release = Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Version", "unknown");
            s.AppendLine(".NET Framework: " + release);
            s.AppendLine("Mains power: " + SystemInformation.PowerStatus.PowerLineStatus);
            s.AppendLine("Timer: Stopwatch, high resolution = " + Stopwatch.IsHighResolution
                         + ", frequency = " + Stopwatch.Frequency + " Hz");
            s.AppendLine("Date: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            return s.ToString();
        }

        private static string Wmi(string table, string property)
        {
            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher("SELECT " + property + " FROM " + table))
                    foreach (ManagementObject row in q.Get()) return Convert.ToString(row[property]);
            }
            catch (Exception) { }
            return "unknown";
        }

        private static string Csv(params object[] values)
        {
            string[] text = new string[values.Length];
            for (int i = 0; i < values.Length; i++)
                text[i] = values[i] is double
                    ? ((double)values[i]).ToString("F5", CultureInfo.InvariantCulture)
                    : Convert.ToString(values[i], CultureInfo.InvariantCulture);
            return string.Join(",", text);
        }

        private static double Mean(double[] v)
        {
            double s = 0;
            foreach (double x in v) s += x;
            return s / v.Length;
        }

        private static double StdDev(double[] v)
        {
            double m = Mean(v), s = 0;
            foreach (double x in v) s += (x - m) * (x - m);
            return Math.Sqrt(s / (v.Length - 1));
        }
    }
}
