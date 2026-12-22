using System;
using System.IO;
using System.Windows.Forms;

namespace PacManMazeSolver
{
    /// <summary>
    /// Usage: PacManMazeSolver.exe            opens the window
    ///        PacManMazeSolver.exe test       runs the correctness tests
    ///        PacManMazeSolver.exe benchmark  runs the performance measurements
    ///        PacManMazeSolver.exe shots      saves pictures of the window
    /// </summary>
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "results");
            Directory.CreateDirectory(folder);
            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            try
            {
                if (mode == "test") return Tests.RunAll(folder);
                if (mode == "benchmark") { Benchmark.RunAll(folder); return 0; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (mode == "shots") new MazeForm().SaveScreenshots(folder);
                else Application.Run(new MazeForm());
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("ERROR: " + ex);
                File.WriteAllText(Path.Combine(folder, "error.txt"), ex.ToString());
                return 1;
            }
        }
    }
}
