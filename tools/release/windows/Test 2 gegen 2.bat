@echo off
rem Startet Host und zwei Mitspieler auf diesem Rechner, zwei gegen zwei mit einem freien Platz.
cd /d "%~dp0"
start "" "Bounding.exe" --host --pairs --mode=operation
timeout /t 3 /nobreak >nul
start "" "Bounding.exe" --join=127.0.0.1 --name=Anna
timeout /t 3 /nobreak >nul
start "" "Bounding.exe" --join=127.0.0.1 --name=Ben
