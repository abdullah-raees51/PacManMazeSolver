@echo off
rem Compiles src\*.cs with the C# compiler that is part of Windows (.NET Framework 4.x).
cd /d "%~dp0"
if not exist results mkdir results
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" echo C# compiler not found: %CSC% & exit /b 1
"%CSC%" /nologo /optimize+ /debug- /platform:x64 /target:exe /out:PacManMazeSolver.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll src\*.cs > results\build.txt 2>&1
if errorlevel 1 type results\build.txt & exit /b 1
echo Build succeeded: PacManMazeSolver.exe
