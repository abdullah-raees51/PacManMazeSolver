@echo off
rem Builds the program, runs the tests, saves the window pictures and runs the benchmark.
cd /d "%~dp0"
if exist results\finished.txt del results\finished.txt
call BUILD.bat
if errorlevel 1 echo BUILD FAILED> results\finished.txt & pause & exit /b 1
echo.
echo === 1 of 3: correctness tests ===
PacManMazeSolver.exe test
echo.
echo === 2 of 3: window pictures ===
PacManMazeSolver.exe shots
echo.
echo === 3 of 3: benchmark (please do not use the computer until it finishes) ===
PacManMazeSolver.exe benchmark
echo DONE> results\finished.txt
pause
