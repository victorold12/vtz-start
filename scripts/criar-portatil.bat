@echo off
REM VTZ Start - gera uma versao portatil (configuracoes ficam dentro da propria pasta).
setlocal
chcp 65001 >nul
cd /d "%~dp0.."
if not exist "dist\VTZStart.exe" ( echo [ERRO] Rode build.bat primeiro. & pause & exit /b 1 )
set "OUT=VTZ-Start-Portatil"
if exist "%OUT%" rmdir /s /q "%OUT%"
xcopy /e /i /y /q dist "%OUT%" >nul
echo portable> "%OUT%\portable.flag"
powershell -NoProfile -Command "Compress-Archive -Path '%OUT%\*' -DestinationPath 'VTZ-Start-Portatil.zip' -Force"
echo  [OK] Pasta %OUT% e VTZ-Start-Portatil.zip criados.
pause
