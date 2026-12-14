@echo off
cd /d "%~dp0Build\Server"
dotnet BattleArenaServer.dll
pause
