@echo off
REM VTZ Start - instala para o usuario atual (sem administrador).
setlocal
chcp 65001 >nul
cd /d "%~dp0.."
if not exist "dist\VTZStart.exe" (
  echo [ERRO] dist\VTZStart.exe nao existe. Rode build.bat primeiro.
  pause & exit /b 1
)
set "DEST=%LOCALAPPDATA%\Programs\VTZStart"
if exist "%DEST%\VTZStart.exe" "%DEST%\VTZStart.exe" --exit >nul 2>&1
timeout /t 1 /nobreak >nul
if not exist "%DEST%" mkdir "%DEST%"
xcopy /e /i /y /q dist "%DEST%" >nul
if errorlevel 1 ( echo [ERRO] Falha ao copiar arquivos. & pause & exit /b 1 )

REM Atalhos no menu Iniciar (do usuario): VTZ Start, VTZ Studio e Restaurar menu nativo
powershell -NoProfile -ExecutionPolicy Bypass -Command "$s=New-Object -ComObject WScript.Shell; $p=[Environment]::GetFolderPath('Programs'); $a=$s.CreateShortcut($p+'\VTZ Start.lnk'); $a.TargetPath='%DEST%\VTZStart.exe'; $a.WorkingDirectory='%DEST%'; $a.Save(); $b=$s.CreateShortcut($p+'\VTZ Studio.lnk'); $b.TargetPath='%DEST%\VTZStart.exe'; $b.Arguments='--studio'; $b.WorkingDirectory='%DEST%'; $b.Save(); $c=$s.CreateShortcut($p+'\VTZ Start - Restaurar menu nativo.lnk'); $c.TargetPath='%DEST%\restaurar-menu-nativo.bat'; $c.WorkingDirectory='%DEST%'; $c.Save()"

choice /c SN /n /m "Iniciar o VTZ Start junto com o Windows? [S/N] "
if errorlevel 2 (
  reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v VTZStart /f >nul 2>&1
) else (
  reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v VTZStart /t REG_SZ /d "\"%DEST%\VTZStart.exe\"" /f >nul
)

start "" "%DEST%\VTZStart.exe"
echo.
echo  [OK] Instalado em %DEST%
echo  Tecla Windows abre o VTZ Start. Emergencia: Ctrl+Alt+Shift+F12.
echo  Para personalizar: icone da bandeja ^> VTZ Studio (ou atalho "VTZ Studio").
echo.
pause
