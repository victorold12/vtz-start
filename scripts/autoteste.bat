@echo off
REM Executa o autoteste embutido (configuracao, recuperacao, temas, seguranca de pacotes, imagens, GIF, fontes, pesquisa, renderizacao).
cd /d "%~dp0.."
if not exist "dist\VTZStart.exe" ( echo [ERRO] Rode build.bat primeiro. & pause & exit /b 1 )
"dist\VTZStart.exe" --selftest
echo Codigo de saida: %errorlevel%  (0 = tudo aprovado). O relatorio foi aberto e salvo em %%APPDATA%%\VTZStart\logs
pause
