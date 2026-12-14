@echo off
cd /d "%~dp0Build\Client"
mode con: cols=110 lines=34
dotnet MazeClient.dll %1
pause
