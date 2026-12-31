@echo off
rem Startet Host und Mitspieler auf diesem Rechner, zusammen gegen den Computer.
cd /d "%~dp0"
start "" "Bounding.exe" --host --together
timeout /t 3 /nobreak >nul
start "" "Bounding.exe" --join=127.0.0.1 --name=Anna
