@echo off
REM Gera apenas o .msi a partir do dist\ ja compilado (sem recompilar).
cd /d "%~dp0.."
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-msi.ps1" -Version 1.0.2
pause
