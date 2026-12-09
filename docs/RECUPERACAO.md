# Procedimento de recuperação

O VTZ Start não modifica arquivos do Windows, não substitui o explorer.exe, não instala drivers, não injeta DLLs e não precisa de administrador. Ele usa dois hooks de baixo nível (teclado e mouse) que **o próprio Windows remove quando o processo termina**. Por isso, a restauração do menu nativo nunca depende de o VTZ Start estar funcionando.

## Voltar ao menu nativo agora
1. **Ctrl+Alt+Shift+F12**: encerra o VTZ Start na hora (sempre ativo, mesmo pausado).
2. Bandeja → **Pausar (usar menu nativo)**: o app continua aberto, mas a tecla Windows volta ao normal.
3. Bandeja → **Sair**.
4. `restaurar-menu-nativo.bat` (dentro da pasta do programa ou pelo atalho "VTZ Start - Restaurar menu nativo"): mata o processo e remove a inicialização automática.
5. Ctrl+Shift+Esc → Gerenciador de Tarefas → `VTZStart.exe` → Finalizar tarefa.

## Se o VTZ Start não abre ou fecha sozinho
- Depois de **2 encerramentos inesperados seguidos**, ele inicia sozinho em **modo seguro**: sem hooks (menu nativo ativo), tema simples e sem mídia do usuário. Pela bandeja, abra o VTZ Studio para corrigir.
- Para forçar: `VTZStart.exe --safe`.
- Se um tema quebrar a renderização, o menu volta automaticamente ao tema padrão.

## Configurações corrompidas
- O `config.json` é gravado de forma atômica (arquivo temporário + troca), com `config.json.bak` e um backup diário em `backups\` (últimos 10 dias).
- Se o arquivo estiver inválido, o app tenta, em ordem: `.bak` → backups diários → padrão. O arquivo danificado é preservado como `config.json.corrupt-<data>`.
- Backups completos (configuração + temas + mídia + fontes): VTZ Studio → Backup e restauração.

## Remover completamente
`scripts\uninstall.bat` remove o programa, os atalhos e a entrada de inicialização (HKCU\...\Run\VTZStart) e pergunta se deve apagar as configurações em `%APPDATA%\VTZStart`.
