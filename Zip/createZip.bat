@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0createZip.ps1"

if errorlevel 1 (
    echo.
    echo ZIP creation failed!
) else (
    echo.
    echo ZIP created successfully!
)

pause