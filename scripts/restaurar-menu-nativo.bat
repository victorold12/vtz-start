@echo off
REM VTZ Start - RECUPERACAO. Funciona mesmo se o VTZ Start estiver travado ou corrompido.
REM O VTZ Start nao modifica nenhum arquivo do Windows: basta encerra-lo para o menu nativo voltar.
chcp 65001 >nul
taskkill /im VTZStart.exe /f >nul 2>&1
REM Devolve a barra de tarefas, caso a opcao "Ocultar a barra de tarefas" estivesse ligada
if exist "%~dp0VTZStart.exe" "%~dp0VTZStart.exe" --restore-taskbar
if exist "%~dp0..\VTZStart.exe" "%~dp0..\VTZStart.exe" --restore-taskbar
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v VTZStart /f >nul 2>&1
REM Modo administrador: a tarefa de logon so pode ser removida com permissao de administrador
schtasks /Query /TN "VTZ Start" >nul 2>&1 && (
  echo  Removendo a tarefa "VTZ Start" do modo administrador ^(confirme o UAC^)...
  powershell -NoProfile -Command "Start-Process schtasks.exe -ArgumentList '/Delete /TN \"VTZ Start\" /F' -Verb RunAs -WindowStyle Hidden -Wait" >nul 2>&1
)
echo.
echo  VTZ Start encerrado e removido da inicializacao.
echo  O menu Iniciar nativo do Windows ja esta funcionando.
echo  (Para voltar a usar: abra o VTZ Start pelo atalho ou pela pasta.)
echo.
pause
