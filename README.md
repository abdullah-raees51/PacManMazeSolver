# Parallel PAC-Man Maze Solver

PDC semester project: Abdullah (233693), Awais Khan (233701), Meesam Raza (233703).

C# program that finds a shortest path in a fixed 5 x 11 maze with Breadth-First Search (BFS) and
compares three solvers:

| Solver | File | What is parallel |
|---|---|---|
| Sequential BFS (baseline) | `src/SequentialBfs.cs` | nothing, one thread |
| Version A, frontier-parallel BFS | `src/ParallelBfs.cs` | the cells of one BFS level (`Parallel.For`) |
| Version B, batch-parallel BFS | `src/BatchSolver.cs` | the mazes of a batch (`Parallel.ForEach`) |

## Requirements
64-bit Windows 10 or 11. Nothing to install: `BUILD.bat` uses the C# compiler that is part of
Windows (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`).

## How to run (double-click)
| File | Action |
|---|---|
| `RUN_DEMO.bat` | builds if needed and opens the window |
| `RUN_TESTS.bat` | runs the 10 correctness tests |
| `RUN_ALL.bat` | rebuilds, then runs tests, window pictures and the benchmark (about 1 minute) |
| `BUILD.bat` | only compiles |

After changing a source file run `BUILD.bat` before `RUN_DEMO.bat` or `RUN_TESTS.bat`.

## Result files (`results`)
`tests.csv` test results; `threads.csv` thread use of Version A; `raw_runs.csv` every timed run;
`summary.csv` mean, standard deviation, speedup, efficiency; `frontier.csv` BFS level widths;
`environment.txt` hardware and software; `screen_*.png` window pictures.
