# Arquitetura

**Escolha:** C# 5 + WPF sobre o .NET Framework 4.8. O motivo é que o compilador (`csc.exe`) e o runtime já vêm no Windows 10 22H2: o usuário compila com um clique, sem baixar nada, e o executável não depende de runtime extra. A interface é construída em código (sem XAML compilado), então o `csc.exe` sozinho basta. Os poucos templates de lista usam `XamlReader` em tempo de execução.

**Base reutilizada:** o Nexo (MIT) foi a única base de código aproveitada. Dele vem a leitura das sessões de mídia do Windows via WinRT por reflexão, e ele confirmou a técnica da tecla Windows (tecla fictícia 0xE8, também usada pelo AutoHotkey). ValliStart (Rainmeter, MPL-2.0), Open-Shell (C++ com injeção no Explorer, contrário às regras do projeto), StartDX e ReStart (.NET 10, que exigiriam SDK e runtime extras) serviram só de referência de design. Nenhum código deles foi copiado.

| Arquivo | Responsabilidade |
|---|---|
| `Taskbar.cs` | opção "Ocultar a barra de tarefas": auto-ocultar + janelas da barra escondidas, sempre restauradas ao sair |
| `App.cs` | entrada, instância única, sinais entre processos, bandeja, modo seguro, inicialização automática (HKCU), controlador |
| `Input.cs` | hooks de teclado/mouse numa thread própria, reinstalados a cada 20 s; Win sozinha (menu nativo bloqueado em todos os estados; Ctrl+Esc continua nativo, opcionalmente redirecionável), botão Iniciar, Ctrl+Alt+Espaço, emergência; detecção de tela cheia; abertura intencional do menu nativo |
| `Elevation.cs` | modo administrador (tarefa agendada de logon com privilégios elevados, apps abertos como usuário via Explorer) e o guardião que reinicia o app após travamentos |
| `MenuWindow.cs` | janela sem borda: posição (monitor do cursor, lado da barra), Acrylic/Blur, animações, métrica de abertura |
| `MenuView.cs` | o menu inteiro (usado também como pré-visualização do Studio) |
| `Studio.cs` | VTZ Studio: 19 categorias, pesquisa de configurações, desfazer/refazer, temas, backup, diagnóstico |
| `Apps.cs` | apps via `shell:AppsFolder` (Win32 + Store), cache de ícones (memória → PNG em disco → shell numa thread STA), launcher, energia, pesquisa |
| `Media.cs` | validação de imagens (assinatura real do arquivo), limites de memória, GIF com composição de quadros, ajustes de cor, fontes locais |
| `Themes.cs` | 9 temas, biblioteca de temas com versões, `.vtztheme` seguro, backups completos |
| `Core.cs` | caminhos, log com rotação, JSON, modelo de configuração, sanitização, gravação atômica |
| `Widgets.cs` | CPU (GetSystemTimes), RAM, disco, volume (Core Audio), mídia (sessões do Windows) |
| `Ui.cs` | slider, menu de contexto escuro, texto como geometria (contorno real, gradiente contínuo, espaçamento entre letras) |
| `SelfTest.cs` | autoteste `--selftest` |

**Economia de recursos:** a janela é criada uma vez e só escondida e mostrada (abertura "aquecida"). GIFs, animações em loop e widgets param quando o menu está fechado. Widgets desligados não fazem nenhuma consulta. As listas são virtualizadas, e não há polling com o menu fechado nem serviços ou processos auxiliares.

**Instalador:** `scripts/build-msi.ps1` monta o `.msi` direto pela API do Windows Installer (COM `WindowsInstaller.Installer`): tabelas, cabinet do `makecab.exe` embutido, componentes x64, atalhos, inicialização (HKCU\Run), upgrade maior (UpgradeCode fixo) e ações para encerrar o app e remover a tarefa do modo administrador na desinstalação.
