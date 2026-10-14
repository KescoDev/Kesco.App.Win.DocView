@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Capture-LegacyHost.ps1" -PackageDirectory "%~dp0." -FirstChanceAccessViolation
pause
