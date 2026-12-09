# Procedimento de recuperação

O VTZ Start não modifica arquivos do Windows, não substitui o explorer.exe, não instala drivers e não injeta DLLs. Ele usa dois hooks de baixo nível (teclado e mouse), que **o próprio Windows remove quando o processo termina**. O menu nativo nunca é apagado: enquanto o VTZ Start roda, ele só deixa de abrir pela tecla Windows. Ctrl+Esc continua abrindo o menu nativo.

## Abrir o menu nativo sem desligar o VTZ Start
- **Ctrl+Esc**.
- Bandeja → **Abrir menu nativo do Windows**.
- VTZ Studio → Geral → "Abrir menu nativo agora".

## Voltar a tecla Windows para o menu nativo
1. **Ctrl+Alt+Shift+F12**: encerra o VTZ Start na hora (funciona sempre, mesmo pausado).
2. Bandeja → **Sair do VTZ Start**.
3. Atalho **"VTZ Start - Restaurar menu nativo"** ou `restaurar-menu-nativo.bat`: mata o processo e o guardião, tira o app da inicialização e, se o modo administrador estiver ativo, remove a tarefa de logon (pede UAC).
4. Ctrl+Shift+Esc → Gerenciador de Tarefas → `VTZStart.exe` → Finalizar tarefa.
5. Para desligar só o bloqueio, mantendo o VTZ Start aberto: VTZ Studio → Geral → desligue "Nunca abrir o menu nativo com a tecla Windows".

O guardião respeita os itens 1 a 4. Ele só reabre o VTZ Start quando o encerramento é um erro (travamento), não quando você fecha de propósito.

## Se o VTZ Start trava ou fecha sozinho
- O guardião reabre o app em cerca de 1 s. Depois de 3 falhas em 5 minutos, ele reabre em **modo seguro** (GIFs e efeitos pausados, suas configurações continuam intactas e salvas, tecla Windows ainda bloqueada). Depois de 8 falhas, ele desiste e a tecla Windows volta ao menu nativo.
- Para forçar o modo seguro: `VTZStart.exe --safe`.
- Se um tema quebrar a renderização, o menu volta automaticamente ao tema padrão.

## Configurações corrompidas
- O `config.json` é gravado de forma atômica, com `config.json.bak` e um backup diário em `backups\` (últimos 10 dias).
- Se o arquivo estiver inválido, o app tenta, em ordem: `.bak` → backups diários → padrão. O arquivo danificado é preservado como `config.json.corrupt-<data>`.
- Backups completos (configuração, temas, mídia e fontes): VTZ Studio → Backup e restauração.

## Remover completamente
- **Instalado pelo .msi:** Configurações → Aplicativos → VTZ Start → Desinstalar. Isso encerra o app e remove arquivos, atalhos, inicialização e a tarefa do modo administrador. As configurações em `%APPDATA%\VTZStart` são mantidas; apague a pasta se quiser.
- **Instalado pelo install.bat:** `scripts\uninstall.bat`.
