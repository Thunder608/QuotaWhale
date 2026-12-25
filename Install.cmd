@echo off
setlocal
powershell.exe -NoProfile -File "%~dp0runtime\Manage.ps1" -Mode Install
if errorlevel 1 echo Installation failed. Verify README and retry only after correcting the error.
pause