@echo off
REM VTZ Start - remove a instalacao feita pelo install.bat (se instalou pelo .msi, use Configuracoes > Aplicativos).
REM Nada do Windows foi alterado, entao nao ha o que restaurar.
setlocal
chcp 65001 >nul
set "DEST=%LOCALAPPDATA%\Programs\VTZStart"
if exist "%DEST%\VTZStart.exe" "%DEST%\VTZStart.exe" --exit >nul 2>&1
timeout /t 1 /nobreak >nul
taskkill /im VTZStart.exe /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v VTZStart /f >nul 2>&1
schtasks /Query /TN "VTZ Start" >nul 2>&1 && powershell -NoProfile -Command "Start-Process schtasks.exe -ArgumentList '/Delete /TN \"VTZ Start\" /F' -Verb RunAs -WindowStyle Hidden -Wait" >nul 2>&1
del /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\VTZ Start.lnk" >nul 2>&1
del /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\VTZ Studio.lnk" >nul 2>&1
del /q "%APPDATA%\Microsoft\Windows\Start Menu\Programs\VTZ Start - Restaurar menu nativo.lnk" >nul 2>&1
if exist "%DEST%" rmdir /s /q "%DEST%"
echo  Programa removido. O menu Iniciar nativo do Windows esta ativo.
echo.
choice /c SN /n /m "Apagar tambem suas configuracoes, temas e backups (%APPDATA%\VTZStart)? [S/N] "
if errorlevel 2 ( echo  Configuracoes mantidas. ) else ( rmdir /s /q "%APPDATA%\VTZStart" & echo  Configuracoes apagadas. )
pause
