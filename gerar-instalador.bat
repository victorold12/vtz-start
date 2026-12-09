@echo off
REM VTZ Start - compila e gera o instalador .msi (dist\VTZStart-1.0.0-x64.msi). Tudo com ferramentas do proprio Windows.
setlocal
chcp 65001 >nul
cd /d "%~dp0"
call build.bat nopause
if errorlevel 1 ( pause & exit /b 1 )
echo.
echo  Gerando o instalador .msi...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\build-msi.ps1" -Version 1.0.0
if errorlevel 1 (
  echo.
  echo  [ERRO] Falha ao gerar o .msi. Copie a mensagem acima e envie para correcao.
  pause & exit /b 1
)
echo.
echo  Pronto: de dois cliques em dist\VTZStart-1.0.0-x64.msi para instalar.
echo  (O Windows pede confirmacao de administrador uma vez, pois instala em Arquivos de Programas.)
echo.
pause
