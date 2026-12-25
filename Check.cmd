@echo off
setlocal
powershell.exe -NoProfile -File "%~dp0runtime\Manage.ps1" -Mode Check
if errorlevel 1 echo Check failed. Verify README and retry only after correcting the error.
pause