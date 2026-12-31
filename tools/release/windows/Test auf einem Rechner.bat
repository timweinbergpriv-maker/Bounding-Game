@echo off
rem Startet Host und Mitspieler auf diesem Rechner.
cd /d "%~dp0"
start "" "Bounding.exe" --host
timeout /t 3 /nobreak >nul
start "" "Bounding.exe" --join=127.0.0.1 --name=Anna
