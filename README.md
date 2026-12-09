# VTZ Start

Substituto do menu Iniciar do Windows 10 com o **VTZ Studio**, um editor visual em que você personaliza tudo sem tocar em código. É gratuito, roda local, não tem telemetria e não usa serviços online.

> **Status desta entrega:** o código-fonte está completo, mas **ainda não foi compilado nem executado**. Ele foi escrito num ambiente Linux na nuvem, onde o compilador .NET não pôde ser executado. O `.exe` e o `.msi` são gerados no seu PC com Windows 10, com um clique. Veja `docs/RELATORIO-DE-TESTES.md`.

## 1. Requisitos
- Windows 10 22H2 (build 19045), 64 bits. No Windows 11 funciona com limitações.
- .NET Framework 4.8, **que já vem no Windows 10 22H2**. Não precisa instalar SDK, Visual Studio, WiX nem NuGet.

## 2. Gerar o instalador .msi (1 clique)

```
gerar-instalador.bat
```

1. Compila `dist\VTZStart.exe` com o `csc.exe` do próprio Windows.
2. Gera `dist\VTZStart-1.0.0-x64.msi` com o Windows Installer e o `makecab` do próprio Windows.

Dê dois cliques no `.msi` para instalar. O Windows pede confirmação de administrador uma vez, porque o programa é instalado em `C:\Program Files\VTZ Start`. O instalador:
- cria os atalhos VTZ Start, VTZ Studio e "Restaurar menu nativo";
- ativa a inicialização com o Windows;
- abre o VTZ Start ao terminar.

Para atualizar, rode o `.msi` de uma versão nova. Para desinstalar, vá em Configurações → Aplicativos → VTZ Start; isso também remove a tarefa do modo administrador.

Se o `build.bat` ou o gerador do `.msi` mostrarem erro, copie as linhas exibidas e envie para correção.

| Outras opções | Comando |
|---|---|
| Só compilar | `build.bat` |
| Autoteste (32 verificações) | `scripts\autoteste.bat` |
| Rodar sem instalar | `dist\VTZStart.exe` |
| Instalar sem .msi (só para o seu usuário, sem admin) | `scripts\install.bat` |
| Versão portátil | `scripts\criar-portatil.bat` |

## 3. Tecla Windows e menu nativo

- **A tecla Windows sozinha abre o VTZ Start, sempre, e nunca abre o menu nativo.** O clique no ícone da bandeja e no botão Iniciar também abre o VTZ Start.
- O menu nativo **não é removido**. Ele só abre com **Ctrl+Esc**, pela bandeja ("Abrir menu nativo do Windows") ou quando o VTZ Start não está rodando.
- Opcional (Studio → Desempenho → "Modo jogo"): em tela cheia, a tecla Windows não faz nada.
- Win+E, Win+D, Win+R, Win+L, Win+Tab e as demais combinações continuam nativas.
- **Guardião:** se o VTZ Start travar, ele é reaberto em cerca de 1 s.
- **Re-hook a cada 20 s:** se o Windows ou outro programa derrubar o hook de teclado, ele volta sozinho.
- **Janelas de administrador** (Gerenciador de Tarefas, instaladores): o Windows não entrega as teclas digitadas nelas a programas comuns. Na **primeira execução**, o VTZ Start pergunta se deve ativar o **modo administrador**, que fecha essa brecha com uma confirmação do UAC, uma única vez. Se recusar, dá para ativar depois em VTZ Studio → Geral.

## 4. Uso
- **Comece a digitar** para pesquisar apps, configurações, pastas e arquivos recentes. Enter abre o resultado; Esc limpa ou fecha.
- **Botão direito em um app:** abrir, executar como administrador, abrir local do arquivo, fixar/desafixar, trocar ícone, ocultar.
- **Arraste os ícones fixados** para reordenar.
- **VTZ Studio:** ícone ✎ no menu, duplo clique na bandeja ou atalho "VTZ Studio".
- **Botão Iniciar** da barra de tarefas também abre o VTZ Start (Windows 10). **Ctrl+Alt+Espaço** é um atalho alternativo.

## 5. Recuperação
O VTZ Start não altera nenhum arquivo do Windows. Para voltar ao menu nativo pela tecla Windows:
1. **Ctrl+Alt+Shift+F12**: encerra o VTZ Start (o guardião respeita).
2. Bandeja → "Sair do VTZ Start".
3. Atalho "VTZ Start - Restaurar menu nativo": encerra o app e tira da inicialização.
4. Gerenciador de Tarefas → finalizar `VTZStart.exe` (o guardião respeita).

Detalhes em `docs/RECUPERACAO.md`.

## 6. Estrutura
```
VTZ-Start/
  src/                  código C# (WPF, sem XAML compilado) + app.manifest
  assets/               ícone e banner padrão (arte original)
  scripts/              build-msi.ps1, install, uninstall, restaurar-menu-nativo, criar-portatil, autoteste
  tests/  docs/  LICENSES/
  build.bat             compila dist\VTZStart.exe
  gerar-instalador.bat  compila + gera dist\VTZStart-1.0.0-x64.msi
```
As configurações ficam em `%APPDATA%\VTZStart`: config.json com backup automático, temas, mídias, fontes e logs.
