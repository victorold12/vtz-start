@echo off
REM VTZ Start - compila e gera o instalador OFFLINE dist\VTZStart-Setup.exe (nao precisa de internet).
setlocal
chcp 65001 >nul
cd /d "%~dp0"
call build.bat nopause
if errorlevel 1 ( pause & exit /b 1 )
echo.
echo  Gerando o instalador .exe...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\build-setup.ps1" -Version 1.0.3
if errorlevel 1 ( echo. & echo  [ERRO] Falha ao gerar o instalador. Copie a mensagem acima e envie. & pause & exit /b 1 )
echo.
echo  Pronto: dist\VTZStart-Setup.exe  (copie para qualquer PC e de dois cliques)
echo.
pause
