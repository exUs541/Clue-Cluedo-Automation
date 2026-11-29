@echo off
rem Installs Cluedo Tempo Mod. Close the game first.
if not exist "%~dp0files\install.ps1" goto missing
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\install.ps1" %*
set result=%errorlevel%
echo.
pause
exit /b %result%
:missing
echo Please extract the whole zip first, then run this file from the extracted folder.
pause
exit /b 1
