@echo off
cd /d "%~dp0"
if not exist PacManMazeSolver.exe call BUILD.bat
if errorlevel 1 pause & exit /b 1
PacManMazeSolver.exe test
pause
