@echo off
setlocal
powershell.exe -NoProfile -File "%LOCALAPPDATA%\Programs\QuotaWhale\Manage.ps1" -Mode Uninstall
if errorlevel 1 echo Uninstall did not complete. No unrelated files are removed.
pause