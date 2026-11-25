@echo off
setlocal
REM =====================================================================
REM ENF OcsFFT - sync-workspace.bat
REM Forces the working copy to exactly match the GitHub branch, then
REM clears Visual Studio caches. Run this whenever the build complains
REM about missing projects (NU1105: 'not part of the current solution')
REM after pulling, or when the Solution Explorer shows 5 projects instead of 6.
REM
REM Safe: uncommitted local changes are stashed first (recoverable with
REM 'git stash list' / 'git stash pop').
REM =====================================================================

cd /d "%~dp0"

where git >nul 2>nul
if errorlevel 1 (
    echo [ERROR] git was not found in PATH.
    echo If you use GitHub Desktop, open Repository - Open in Command Prompt
    echo and run the three commands from docs\BUILD.md Troubleshooting instead.
    pause
    exit /b 1
)

echo === Current state (last 3 commits) ===
git log --oneline -3
echo.

echo === Aborting any broken merge (if present) ===
git merge --abort >nul 2>nul
echo (done)
echo.

echo === Stashing local changes (if any) ===
git stash push --include-untracked -m "auto-stash before sync-workspace"
if errorlevel 1 echo (nothing to stash - ok)
echo.

echo === Fetching from GitHub ===
git fetch origin
if errorlevel 1 (
    echo [ERROR] git fetch failed - check the internet connection.
    pause
    exit /b 1
)

echo === Syncing branch to origin/arena/01a0aa09-projech-ocsfft ===
git checkout arena/01a0aa09-projech-ocsfft
git reset --hard origin/arena/01a0aa09-projech-ocsfft
if errorlevel 1 (
    echo [ERROR] reset failed - read the git message above.
    pause
    exit /b 1
)

echo === Clearing build caches (bin/obj inside the solution) ===
git clean -fdx OcsFFT_Solution

echo === Clearing Visual Studio cache (.vs) ===
if exist ".vs" rmdir /s /q ".vs"

echo.
echo === Final state ===
git log --oneline -3
git status --short
echo.
echo Done. Now:
echo   1. Open OcsFFT_Solution\OcsFFT.sln in Visual Studio
echo   2. Wait for the restore to fully finish (bottom-right progress)
echo   3. Build - Rebuild Solution
echo The Solution Explorer must show 6 projects incl. OcsFFT.Charting.
echo.
pause
