@echo off
REM ============================================================================
REM  VTZ Start - compilacao
REM  Usa o compilador C# do .NET Framework 4.8 que JA VEM no Windows 10 22H2.
REM  Nao precisa instalar Visual Studio, SDK, NuGet nem nada da internet.
REM ============================================================================
setlocal
chcp 65001 >nul
cd /d "%~dp0"

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" (
  echo [ERRO] csc.exe do .NET Framework 4.x nao encontrado em %WINDIR%\Microsoft.NET.
  echo        O Windows 10 22H2 traz o .NET Framework 4.8; verifique em "Recursos do Windows".
  pause & exit /b 1
)
set "WPF=%FW%\WPF"

echo.
echo  VTZ Start - compilando com %FW%\csc.exe
echo.

REM Fecha uma copia em execucao a partir de dist (o exe fica bloqueado enquanto roda)
if exist "dist\VTZStart.exe" "dist\VTZStart.exe" --exit >nul 2>&1
timeout /t 1 /nobreak >nul

if not exist dist mkdir dist

"%FW%\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /warn:3 ^
  /out:dist\VTZStart.exe ^
  /win32icon:assets\vtz.ico /win32manifest:src\app.manifest ^
  /r:System.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Xml.dll /r:System.Xaml.dll ^
  /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll ^
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  /r:"%FW%\System.Runtime.WindowsRuntime.dll" ^
  /r:"%WPF%\UIAutomationTypes.dll" /r:"%WPF%\WindowsBase.dll" /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\PresentationFramework.dll" ^
  src\*.cs

if errorlevel 1 (
  echo.
  echo  [ERRO] A compilacao falhou. Copie as linhas de erro acima e envie para correcao.
  echo.
  if /i not "%~1"=="nopause" pause
  exit /b 1
)

xcopy /e /i /y /q assets dist\assets >nul
xcopy /e /i /y /q LICENSES dist\LICENSES >nul
copy /y README.md dist\LEIA-ME.md >nul
copy /y scripts\restaurar-menu-nativo.bat dist\ >nul

echo.
echo  [OK] dist\VTZStart.exe gerado.
echo.
echo  Proximos passos:
echo    1. dist\VTZStart.exe --selftest   (autoteste; abre um relatorio)
echo    2. scripts\install.bat             (instala para o seu usuario)  ou
echo       dist\VTZStart.exe               (roda direto da pasta dist)
echo.
if /i not "%~1"=="nopause" pause
exit /b 0
