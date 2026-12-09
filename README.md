# VTZ Start

Substituto do menu Iniciar do Windows 10 com o **VTZ Studio**, um editor visual em que você personaliza tudo sem tocar em código. É gratuito, roda local, não tem telemetria e não usa serviços online.

> **Status desta entrega:** o código-fonte está completo, mas **ainda não foi compilado nem executado**. Ele foi escrito num ambiente Linux na nuvem, onde o compilador .NET não pôde ser executado. A primeira compilação acontece no seu PC com Windows 10, via `build.bat`, em cerca de 10 segundos. Veja `docs/RELATORIO-DE-TESTES.md`.

## 1. Requisitos

- Windows 10 22H2 (build 19045), 64 bits. No Windows 11 funciona com limitações.
- .NET Framework 4.8, **que já vem no Windows 10 22H2**. Não precisa instalar SDK, Visual Studio nem NuGet.

## 2. Compilar (1 clique)

```
build.bat
```

Gera `dist\VTZStart.exe` usando o `csc.exe` do próprio Windows (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319`).
Se aparecer algum erro de compilação, copie as linhas de erro e envie para correção.

## 3. Testar e instalar

| Ação | Comando |
|---|---|
| Autoteste (30 verificações automáticas) | `scripts\autoteste.bat` |
| Rodar sem instalar | `dist\VTZStart.exe` |
| Instalar para o seu usuário (sem admin) | `scripts\install.bat` |
| Versão portátil (configurações na própria pasta) | `scripts\criar-portatil.bat` |
| Desinstalar | `scripts\uninstall.bat` |

## 4. Uso

- **Tecla Windows** (sozinha) abre e fecha o menu. Win+E, Win+D, Win+R, Win+L, Win+Tab e as demais combinações continuam nativas.
- **Botão Iniciar** da barra de tarefas também abre o menu (Windows 10). Pode ser desligado no Studio.
- **Ctrl+Alt+Espaço**: atalho alternativo.
- **Comece a digitar** para pesquisar apps, configurações, pastas e arquivos recentes. Enter abre o resultado, Esc limpa ou fecha.
- **Botão direito em um app**: abrir, executar como administrador, abrir local do arquivo, fixar/desafixar, trocar ícone, ocultar.
- **Arraste os ícones fixados** para reordenar.
- **VTZ Studio**: ícone ✎ no menu, duplo clique na bandeja ou atalho "VTZ Studio".

## 5. Recuperação (o menu nativo sempre volta)

O VTZ Start **não altera nenhum arquivo do Windows** e não substitui o explorer.exe. Se ele fechar, travar ou for desativado, o menu nativo volta na hora. Há várias formas de voltar a ele:

1. **Ctrl+Alt+Shift+F12**: atalho de emergência, sempre ativo.
2. Bandeja → "Pausar (usar menu nativo)" ou "Sair".
3. `restaurar-menu-nativo.bat` (funciona mesmo com o VTZ Start travado).
4. Gerenciador de Tarefas → finalizar `VTZStart.exe`.
5. Duas falhas seguidas → o app inicia sozinho em **modo seguro** (sem hooks, com o menu nativo ativo).

Detalhes em `docs/RECUPERACAO.md`.

## 6. Estrutura

```
VTZ-Start/
  src/        código C# (WPF, sem XAML compilado) + app.manifest
  assets/     ícone e banner padrão (arte original)
  scripts/    install, uninstall, restaurar-menu-nativo, criar-portatil, autoteste
  tests/      como testar + checklist manual de integração
  docs/       relatório de testes, limitações, recuperação, arquitetura
  LICENSES/   licença do VTZ Start + licenças de código reutilizado
  dist/       gerado pelo build.bat (VTZStart.exe + assets)
  build.bat
```

Configurações ficam em `%APPDATA%\VTZStart` (ou em `data\` na versão portátil): config.json com backup automático, temas, mídias, fontes, logs.
