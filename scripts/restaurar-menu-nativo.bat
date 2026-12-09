@echo off
REM VTZ Start - RECUPERACAO. Funciona mesmo se o VTZ Start estiver travado ou corrompido.
REM O VTZ Start nao modifica nenhum arquivo do Windows: basta encerra-lo para o menu nativo voltar.
chcp 65001 >nul
taskkill /im VTZStart.exe /f >nul 2>&1
reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v VTZStart /f >nul 2>&1
echo.
echo  VTZ Start encerrado e removido da inicializacao.
echo  O menu Iniciar nativo do Windows ja esta funcionando.
echo  (Para voltar a usar: abra o VTZ Start pelo atalho ou pela pasta.)
echo.
pause
