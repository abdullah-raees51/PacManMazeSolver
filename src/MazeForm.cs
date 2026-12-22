using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PacManMazeSolver
{
    /// <summary>Window with the 5 x 11 grid, both solvers and a live batch comparison.</summary>
    public sealed class MazeForm : Form
    {
        private const int CellSize = 72;
        private static readonly Color WallColor = Color.FromArgb(22, 42, 78);
        private static readonly Color[] WorkerColors =
        {
            Color.FromArgb(190, 222, 246), Color.FromArgb(255, 214, 165), Color.FromArgb(200, 234, 200),
            Color.FromArgb(228, 206, 242), Color.FromArgb(250, 200, 205), Color.FromArgb(225, 225, 170),
            Color.FromArgb(185, 230, 226), Color.FromArgb(215, 215, 215)
        };

        private readonly ComboBox layoutBox = new ComboBox();
        private readonly NumericUpDown workerBox = new NumericUpDown();
        private readonly Button sequentialButton = new Button();
        private readonly Button parallelButton = new Button();
        private readonly Button batchButton = new Button();
        private readonly GridPanel grid = new GridPanel();
        private readonly TextBox output = new TextBox();
        private readonly Maze[] mazes = MazeLibrary.BuiltIn();
        private readonly Random rng = new Random();

        private Maze maze;
        private int[] path;          // null = nothing solved yet or no path
        private int[] parent;        // null = nothing solved yet
        private int[] claimedBy;     // null for the sequential solver

        private sealed class GridPanel : Panel
        {
            public GridPanel() { DoubleBuffered = true; }
        }

        public MazeForm()
        {
            Text = "Parallel PAC-Man Maze Solver  |  5 x 11 grid  |  C# and .NET TPL";
            Font = new Font("Segoe UI", 10f);
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.None;
            int width = Maze.Cols * CellSize;
            ClientSize = new Size(width + 32, 620);

            AddLabel("Layout", 16, 18, 52);
            layoutBox.SetBounds(70, 14, 130, 28);
            layoutBox.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (Maze m in mazes) layoutBox.Items.Add(m.Name);
            layoutBox.Items.Add("New random");
            layoutBox.SelectedIndexChanged += delegate { ChooseLayout(layoutBox.SelectedIndex); };
            Controls.Add(layoutBox);

            AddLabel("Workers", 212, 18, 60);
            workerBox.SetBounds(274, 14, 50, 28);
            workerBox.Minimum = 1;
            workerBox.Maximum = 8;
            workerBox.Value = Math.Min(8, Environment.ProcessorCount);
            Controls.Add(workerBox);

            AddButton(sequentialButton, "Solve sequential", 338, 140);
            AddButton(parallelButton, "Solve parallel (A)", 486, 146);
            AddButton(batchButton, "Compare batch (B)", 640, 168);
            sequentialButton.Click += delegate { SolveSequential(); };
            parallelButton.Click += delegate { SolveParallel((int)workerBox.Value); };
            batchButton.Click += CompareBatchClick;

            grid.SetBounds(16, 58, width + 1, Maze.Rows * CellSize + 1);
            grid.Paint += PaintGrid;
            Controls.Add(grid);

            output.SetBounds(16, 432, width, 172);
            output.Multiline = true;
            output.ReadOnly = true;
            output.BackColor = Color.FromArgb(245, 247, 250);
            output.Font = new Font("Consolas", 10f);
            Controls.Add(output);

            layoutBox.SelectedIndex = 0;
        }

        private void AddLabel(string text, int x, int y, int width)
        {
            Label label = new Label();
            label.Text = text;
            label.SetBounds(x, y, width, 22);
            Controls.Add(label);
        }

        private void AddButton(Button b, string text, int x, int width)
        {
            b.Text = text;
            b.SetBounds(x, 12, width, 32);
            Controls.Add(b);
        }

        private void ChooseLayout(int index)
        {
            if (index < mazes.Length) maze = mazes[index];
            else
            {
                SequentialBfs check = new SequentialBfs();
                do { maze = MazeLibrary.Random(rng, "Random"); } while (check.Solve(maze) == Maze.NoPath);
            }
            path = null; parent = null; claimedBy = null;
            output.Text = "Layout: " + maze.Name + "\r\n"
                + "S = start, T = target, dark = wall, small yellow dot = collectible (display only).\r\n"
                + "Choose a solver. Numbers in solved cells are BFS levels (moves from S).";
            grid.Invalidate();
        }

        public void SolveSequential()
        {
            SequentialBfs solver = new SequentialBfs();
            double us = MeanMicroseconds(delegate { solver.Solve(maze); });
            int length = solver.Solve(maze);
            parent = solver.Parent;
            path = PathTools.Build(parent, maze);
            claimedBy = null;
            output.Text = "SEQUENTIAL BFS  (1 thread, FIFO queue)\r\n" + Describe(length, us);
            grid.Invalidate();
        }

        public void SolveParallel(int workers)
        {
            ParallelBfs timed = new ParallelBfs(workers);
            double us = MeanMicroseconds(delegate { timed.Solve(maze); });
            ParallelBfs solver = new ParallelBfs(workers);
            solver.Trace = true;
            int length = 0, multi = 0;
            HashSet<int> threads = new HashSet<int>();
            for (int i = 0; i < 2000; i++)                         // traced solves, not timed
            {
                length = solver.Solve(maze);
                if (solver.ThreadIds.Count > 1) multi++;
                threads.UnionWith(solver.ThreadIds.Keys);
            }
            parent = solver.Parent;
            path = PathTools.Build(parent, maze);
            claimedBy = solver.ClaimedBy;
            int reference = new SequentialBfs().Solve(maze);
            output.Text = "PARALLEL BFS, VERSION A  (frontier divided among " + workers + " workers)\r\n"
                + Describe(length, us)
                + "\r\nThreads used over 2,000 traced solves: " + threads.Count
                + "; solves that used 2 or more threads: " + (multi / 2000.0).ToString("P1")
                + "\r\nSame length as sequential BFS: " + (length == reference ? "YES" : "NO")
                + "\r\nCell colour and W-number show which frontier block (worker share) claimed the cell.";
            grid.Invalidate();
        }

        private static double MeanMicroseconds(Action solve)
        {
            for (int i = 0; i < 200; i++) solve();                 // warm-up
            Stopwatch watch = Stopwatch.StartNew();
            for (int i = 0; i < 2000; i++) solve();
            watch.Stop();
            return watch.Elapsed.TotalMilliseconds * 1000.0 / 2000;
        }

        private string Describe(int length, double us)
        {
            int visited = 0;
            foreach (int p in parent) if (p != -1) visited++;
            return (length == Maze.NoPath ? "Result: NO PATH from S to T" : "Result: shortest path = " + length + " moves")
                + "\r\nCells visited: " + visited
                + "\r\nMean time of 2,000 solves: " + us.ToString("F2") + " microseconds";
        }

        private async void CompareBatchClick(object sender, EventArgs e)
        {
            int workers = (int)workerBox.Value;
            SetButtons(false);
            output.Text = "Solving 100,000 different mazes, 5 runs each ...";
            string text = await Task.Run(() => CompareBatch(workers));
            output.Text = text;
            SetButtons(true);
        }

        private void SetButtons(bool on)
        {
            sequentialButton.Enabled = parallelButton.Enabled = batchButton.Enabled = on;
        }

        private static string CompareBatch(int workers)
        {
            Maze[] batch = MazeLibrary.RandomBatch(100000, 2026, true);
            int[] a = new int[batch.Length], b = new int[batch.Length];
            BatchSolver.Sequential(batch, a);                      // warm-up
            BatchSolver.BatchParallel(batch, b, workers, null);
            double seq = 0, par = 0;
            for (int run = 0; run < 5; run++)
            {
                Stopwatch w = Stopwatch.StartNew();
                BatchSolver.Sequential(batch, a);
                seq += w.Elapsed.TotalMilliseconds / 5;
                w.Restart();
                BatchSolver.BatchParallel(batch, b, workers, null);
                par += w.Elapsed.TotalMilliseconds / 5;
            }
            bool same = true;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) same = false;
            return "BATCH COMPARISON, VERSION B  (100,000 different solvable mazes, mean of 5 runs)\r\n"
                + "Sequential BFS, 1 thread : " + seq.ToString("F1") + " ms\r\n"
                + "Batch-parallel, " + workers + " workers: " + par.ToString("F1") + " ms\r\n"
                + "Speedup    = " + (seq / par).ToString("F2") + "\r\n"
                + "Efficiency = " + (seq / par / workers).ToString("P1") + "\r\n"
                + "All 100,000 path lengths equal: " + (same ? "YES" : "NO");
        }

        private void PaintGrid(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen line = new Pen(Color.FromArgb(205, 212, 222)))
            using (Font small = new Font("Segoe UI", 8.5f))
            using (Font big = new Font("Segoe UI", 18f, FontStyle.Bold))
            using (StringFormat centre = new StringFormat())
            {
                centre.Alignment = StringAlignment.Center;
                centre.LineAlignment = StringAlignment.Center;
                for (int i = 0; i < Maze.CellCount; i++)
                {
                    Rectangle box = Box(i);
                    bool visited = parent != null && parent[i] != -1;
                    Color back = Color.White;
                    if (maze.Cells[i] == Maze.Wall) back = WallColor;
                    else if (visited)
                        back = claimedBy == null ? WorkerColors[0] : WorkerColors[claimedBy[i] % WorkerColors.Length];
                    using (SolidBrush fill = new SolidBrush(back)) g.FillRectangle(fill, box);
                    g.DrawRectangle(line, box);
                    if (maze.Cells[i] == Maze.Collectible)
                    {
                        g.FillEllipse(Brushes.Gold, box.X + 30, box.Y + 30, 12, 12);
                        g.DrawEllipse(Pens.DarkGoldenrod, box.X + 30, box.Y + 30, 12, 12);
                    }
                }
                if (path != null)
                {
                    Point[] points = new Point[path.Length];
                    for (int i = 0; i < path.Length; i++)
                    {
                        Rectangle box = Box(path[i]);
                        points[i] = new Point(box.X + CellSize / 2, box.Y + CellSize / 2);
                    }
                    using (Pen route = new Pen(Color.FromArgb(200, 210, 30, 40), 7f))
                    {
                        route.LineJoin = LineJoin.Round;
                        g.DrawLines(route, points);
                    }
                }
                Marker(g, maze.Start, "S", Color.FromArgb(24, 128, 72), big, centre);
                Marker(g, maze.Target, "T", Color.FromArgb(178, 34, 52), big, centre);
                if (parent == null) return;
                for (int i = 0; i < Maze.CellCount; i++)
                {
                    if (parent[i] == -1) continue;
                    Rectangle box = Box(i);
                    g.DrawString(PathTools.LengthTo(parent, maze.Start, i).ToString(), small, Brushes.Black, box.X + 3, box.Y + 2);
                    if (claimedBy != null)
                        g.DrawString("W" + (claimedBy[i] + 1), small, Brushes.Black, box.Right - 26, box.Bottom - 18);
                }
            }
        }

        private static Rectangle Box(int cell)
        {
            return new Rectangle((cell % Maze.Cols) * CellSize, (cell / Maze.Cols) * CellSize, CellSize, CellSize);
        }

        private static void Marker(Graphics g, int cell, string text, Color color, Font font, StringFormat centre)
        {
            Rectangle box = Box(cell);
            box.Inflate(-17, -17);
            using (SolidBrush fill = new SolidBrush(color)) g.FillEllipse(fill, box);
            RectangleF area = new RectangleF(box.X, box.Y, box.Width, box.Height);
            g.DrawString(text, font, Brushes.White, area, centre);
        }

        /// <summary>Runs the real solvers in the real window and saves pictures of it for the report.</summary>
        public void SaveScreenshots(string folder)
        {
            Show();
            int workers = Math.Min(4, Environment.ProcessorCount);
            workerBox.Value = workers;
            layoutBox.SelectedIndex = 0;
            Shot(folder, "screen_1_input.png");
            SolveSequential();
            Shot(folder, "screen_2_sequential.png");
            SolveParallel(workers);
            Shot(folder, "screen_3_parallel_classic.png");
            layoutBox.SelectedIndex = 1;
            SolveParallel(workers);
            Shot(folder, "screen_4_parallel_open.png");
            layoutBox.SelectedIndex = 4;
            SolveParallel(workers);
            Shot(folder, "screen_5_no_path.png");
            layoutBox.SelectedIndex = 0;
            workerBox.Value = Math.Min(8, Environment.ProcessorCount);
            output.Text = CompareBatch((int)workerBox.Value);
            Shot(folder, "screen_6_batch.png");
            Close();
        }

        private void Shot(string folder, string file)
        {
            Refresh();
            Application.DoEvents();
            using (Bitmap image = new Bitmap(Width, Height))
            {
                DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
                image.Save(Path.Combine(folder, file), ImageFormat.Png);
            }
        }
    }
}
