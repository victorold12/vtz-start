# Checklist manual — Windows 10 22H2

Marque ✅/❌ e anote o que falhar. Itens com ⚠ são os de maior risco (não puderam ser testados no desenvolvimento).

## Compilação e autoteste
- [ ] `build.bat` termina com `[OK]` ⚠
- [ ] `scripts\autoteste.bat`: 0 falhas ⚠

## Instalador .msi
- [ ] `gerar-instalador.bat` termina com `[OK] ...msi` ⚠
- [ ] Instalar: UAC uma vez, atalhos no menu, VTZ Start abre no fim ⚠
- [ ] Primeira execução: aparece a pergunta do modo administrador → Sim → UAC → o VTZ Start reabre elevado (Studio → Diagnóstico: "Executando como administrador: sim") ⚠
- [ ] Com o Gerenciador de Tarefas em foco, a tecla Win abre o VTZ Start (não o nativo) ⚠
- [ ] Reiniciar o PC: VTZ Start inicia sozinho
- [ ] Desinstalar (Configurações → Aplicativos): processo encerrado, arquivos e atalhos removidos ⚠

## Bloqueio do menu nativo
- [ ] Win com o VTZ Start pausado (bandeja): nada abre ⚠
- [ ] Win em jogo/tela cheia: abre o VTZ Start (com "Modo jogo" ligado: nada abre) ⚠
- [ ] Ctrl+Esc abre o menu NATIVO ⚠
- [ ] Clique esquerdo no ícone da bandeja abre/fecha o VTZ Start ⚠
- [ ] Fechar o VTZ Start (bandeja → Sair): a tecla Windows volta a abrir o nativo
- [ ] Bandeja → "Abrir menu nativo do Windows" abre o nativo ⚠
- [ ] Gerenciador de Tarefas em foco + Win: sem modo administrador abre o nativo (esperado); com modo administrador não abre ⚠
- [ ] Modo administrador: apps abertos pelo menu NÃO ficam elevados (Gerenciador → Detalhes → coluna "Elevado") ⚠
- [ ] Guardião: VTZ Studio → Diagnóstico → "Simular travamento" → o VTZ Start reabre em ~1 s e a tecla Windows continua sem abrir o nativo ⚠
- [ ] Finalizar `VTZStart.exe` no Gerenciador → NÃO reabre (encerramento intencional é respeitado)

## Abertura e fechamento
- [ ] Tecla Windows abre o VTZ Start e o menu nativo **não** aparece junto ⚠
- [ ] Tecla Windows de novo fecha
- [ ] Clique no botão Iniciar abre o VTZ Start ⚠
- [ ] Clique fora fecha; Esc fecha; com texto na pesquisa, Esc limpa primeiro
- [ ] Ao abrir, dá para digitar direto (o foco vai para a pesquisa) ⚠
- [ ] Ctrl+Alt+Espaço abre

## Atalhos nativos preservados
- [ ] Win+E · Win+D · Win+R · Win+L · Win+Tab · Win+I · Win+V · Win+Shift+S ⚠
- [ ] Ctrl+Alt+Shift+F12 encerra e o menu nativo volta

## Apps
- [ ] Lista "Meus Apps" mostra Win32 e Store, com ícones
- [ ] Pesquisa encontra apps, configurações ("wifi"), pastas e arquivos recentes
- [ ] Abrir app; executar como administrador (UAC aparece); abrir local do arquivo
- [ ] Fixar, desafixar, arrastar para reordenar, ocultar, trocar ícone
- [ ] Recentes aparece depois de abrir um app

## Personalização (VTZ Studio)
- [ ] Nome, fonte (incluindo TTF importada), cor, efeitos (gradiente, RGB, glow, contorno, digitação)
- [ ] Foto PNG/JPG/GIF animado, formatos, borda RGB
- [ ] Banner imagem/GIF/gradiente
- [ ] Fundo cor/gradiente/imagem/GIF, Acrylic e Blur no menu real ⚠
- [ ] Bordas, cantos, dimensões, formatos prontos
- [ ] Elementos livres: adicionar, arrastar, duplicar, camadas
- [ ] Desfazer/refazer (Ctrl+Z / Ctrl+Y), Salvar (Ctrl+S), reiniciar o app → mantém tudo
- [ ] Temas: aplicar os 9, salvar, duplicar, renomear, excluir, exportar/importar `.vtztheme`

## Estabilidade
- [ ] Diagnóstico → Teste de estresse (100 aberturas): anotar média/máx (ms) e memória antes/depois
- [ ] Importar imagem enorme, GIF grande, arquivo falso renomeado para .png (deve recusar)
- [ ] Apagar a imagem do fundo no Explorer → o menu continua abrindo
- [ ] Encerrar `VTZStart.exe` pelo Gerenciador → menu nativo volta
- [ ] Abrir o exe 2 vezes → só uma instância (a segunda abre o menu)

## Integração
- [ ] MyDockFinder: o dock continua funcionando; o botão Iniciar do dock (se houver) ⚠
- [ ] Jogo em tela cheia com "Modo jogo": a tecla Windows não abre nada ⚠
- [ ] Suspender e voltar: a tecla Windows continua abrindo ⚠
- [ ] Reiniciar o Explorer (Gerenciador → Windows Explorer → Reiniciar): menu e ícone da bandeja voltam ⚠
- [ ] Dois monitores: abre no monitor do cursor; DPI 100 %/125 %/150 %
- [ ] Barra de tarefas no topo/lateral: o menu se posiciona corretamente

## Métricas (anotar)
- RAM em repouso (Studio fechado, Gerenciador → Detalhes → Memória): ______ MB
- CPU em repouso: ______ %
- Abertura média / p95 (Diagnóstico): ______ / ______ ms
