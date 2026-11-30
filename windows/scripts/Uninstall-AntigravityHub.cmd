@echo off
chcp 65001 >nul 2>&1
if exist "%LOCALAPPDATA%\AntigravityHub\AntigravityHub.exe" (
    "%LOCALAPPDATA%\AntigravityHub\AntigravityHub.exe" --uninstall
) else if exist "%~dp0AntigravityHub.exe" (
    "%~dp0AntigravityHub.exe" --uninstall
) else (
    echo AntigravityHub.exe not found.
    pause
)
