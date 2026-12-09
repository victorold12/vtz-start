# Limitações reais — VTZ Start 1.0

## Desta entrega
- **Não compilado e não executado** no ambiente de desenvolvimento (ver RELATORIO-DE-TESTES.md). A primeira compilação, a geração do .msi e o primeiro uso acontecem no seu Windows 10.
- O `.msi` não é entregue pronto: ele precisa do `.exe`, que só pode ser compilado no Windows. O `gerar-instalador.bat` cria os dois em sequência.
- O `.msi` não tem telas de assistente (só a barra de progresso do próprio Windows) e não é assinado digitalmente. O SmartScreen pode mostrar "Editor desconhecido": clique em "Mais informações" → "Executar assim mesmo".

## Bloqueio do menu nativo (tecla Windows)
- Vale **enquanto o VTZ Start está em execução**. Há dois intervalos curtos em que o menu nativo ainda pode abrir: logo após o login, antes do VTZ Start iniciar (alguns segundos), e durante um reinício pelo guardião após um travamento (cerca de 1 s).
- **Janelas de administrador:** sem o "modo administrador", a tecla Windows pressionada sobre uma janela elevada (Gerenciador de Tarefas, instaladores, Prompt como admin) abre o menu nativo. É uma restrição de segurança do Windows (UIPI). O modo administrador resolve isso, mas faz o VTZ Start rodar elevado. Os apps continuam abrindo como usuário normal, repassados ao Explorer; "Executar como administrador" segue funcionando.
- O guardião é um segundo processo `VTZStart.exe`, sem interface (≈ 10–15 MB de RAM). Pode ser desligado no Studio.
- O menu nativo continua acessível pela bandeja. Win+E, Win+R e as outras combinações não são bloqueadas.

## Windows / visual
- **Mica** não existe no Windows 10 e não é simulado. Desfoque e Acrylic usam a API de composição do Windows 10 (`SetWindowCompositionAttribute`), que não é documentada, mas é estável desde a 1803.
- Com Desfoque/Acrylic, a janela é recortada no formato do menu: os cantos ficam **sem antialiasing** e a **sombra externa é desativada**. Sem material, os cantos e a sombra ficam perfeitos.
- O Acrylic aparece só no menu real (botão "Testar menu"). Na pré-visualização do Studio aparece apenas a cor de preenchimento.
- **Glow interno e sombra interna** não foram implementados (glow e sombra externos, sim).
- Monitores com escalas de DPI diferentes: o app é "system DPI aware" e pode ficar levemente desfocado no monitor secundário.
- Idioma: apenas português do Brasil.

## Mídia
- **Vídeo (MP4/WebM)** como fundo não foi implementado.
- **PNG animado (APNG)** mostra só o primeiro quadro.
- **WebP** depende do codec do Windows ("Extensões de Imagem WebP", normalmente já instalado).
- GIFs têm um teto de memória (96 MB decodificados por arquivo) e limite de resolução configurável. GIFs muito longos perdem resolução automaticamente.

## Funcionalidades
- **Botão Iniciar** só é detectado no Windows 10 (janela de classe `Start`). No Windows 11, use a tecla Windows ou Ctrl+Alt+Espaço.
- **Editor com posicionamento livre**: vale para elementos decorativos (texto, imagem/GIF, relógio, data, divisor, retângulo), com arrastar e encaixe em grade. Os blocos estruturais (cabeçalho, pesquisa, barra lateral, apps, widgets, rodapé) têm posição fixa no layout, mas podem ser ocultados, redimensionados e trocados de lado (barra lateral). Não há alças de redimensionamento nem guias de alinhamento: use os sliders e os botões Alinhar/Centralizar.
- **Pastas de apps** (agrupar fixados numa pasta) não foram implementadas. "Meus Apps" é alfabético e "Favoritos" aceita pastas, arquivos e URLs.
- **Widgets não implementados**: uso/temperatura da GPU, calendário e relógio analógico.
- **Troca automática de tema** por horário ou pelo modo claro/escuro do Windows não foi implementada. Os "perfis" são os modos de desempenho (Performance/Equilibrado/Qualidade + passthrough em jogos) mais os temas.
- **Pesquisa de arquivos**: busca nos arquivos recentes e oferece "Pesquisar nos arquivos", que abre a pesquisa do Explorer. Não há indexador próprio.
- **Mídia atual**: lê as sessões de mídia do Windows (Spotify, navegadores, players). Apps que não publicam sessão não aparecem.
- **Fontes importadas** ficam carregadas enquanto o app roda. Para remover uma fonte em uso, reinicie o app.
- **Ícones da Microsoft Store** podem vir com o fundo colorido do próprio app.

## Desempenho
- As metas (< 60 MB, < 0,5 % de CPU, < 150 ms) **não foram medidas**. O app tem medição embutida (Studio → Diagnóstico → Teste de estresse).
