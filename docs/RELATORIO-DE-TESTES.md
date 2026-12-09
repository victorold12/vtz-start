# Relatório de testes — VTZ Start 1.0

## Resumo honesto

| Item | Status |
|---|---|
| Código escrito (14 arquivos C#, ~7.000 linhas) | ✅ |
| Compilação | ❌ **Não executada.** O ambiente de desenvolvimento era um Linux na nuvem: o NuGet estava bloqueado e a execução do compilador .NET baixado foi negada pela política do ambiente. |
| Execução no Windows | ❌ **Não executada** (não havia Windows disponível). |
| Métricas de desempenho (RAM, CPU, tempo de abertura) | ❌ **Não medidas.** O app mede no seu PC: VTZ Studio → Diagnóstico. |
| Integração com MyDockFinder | ❌ Não testada (indisponível). |
| Instalador .msi | ❌ **Não gerado nem testado aqui.** O script (`scripts/build-msi.ps1`) roda no Windows; o PowerShell não pôde ser executado neste ambiente. |
| Bloqueio do menu nativo / guardião / modo administrador | ❌ Não executados (precisam de Windows). |

Nenhum resultado abaixo foi inventado. Só está marcado como verificado o que de fato foi verificado.

## O que foi verificado no ambiente de desenvolvimento

1. **Sintaxe C#**: os 14 arquivos foram analisados com o parser tree-sitter-c-sharp, com **0 erros de sintaxe**.
2. **Compatibilidade com C# 5** (o compilador do .NET Framework 4.8 só aceita C# 5): uma varredura automática procurou interpolação `$""`, `?.`, `nameof`, membros com `=>`, inicializadores de auto-propriedade, `out var`, filtros `when`, `using static` e pattern matching, com **0 ocorrências** (4 falsos positivos conferidos à mão: eram declarações de método com `out`).
3. **Referências cruzadas**: todas as chamadas `Classe.Membro` às classes do projeto foram conferidas automaticamente, com 0 referências quebradas (os avisos restantes eram métodos genéricos e campos chamados `App`).
4. **Revisão semântica manual**, que encontrou e corrigiu 3 erros que impediriam a compilação:
   - `Path` ambíguo (System.IO × System.Windows.Shapes) no MenuView, resolvido com um alias;
   - `TextElement` sem namespace (System.Windows.Documents), resolvido com o nome completo;
   - `MediaCtl` (internal) exposto num campo público de `MenuContext` (CS0052), resolvido tornando a classe pública.
5. **Revisão de lógica**, que corrigiu 2 bugs de comportamento: texto digitado era duplicado na pesquisa quando a lista tinha foco, e o Esc fechava o menu em vez de limpar a pesquisa.

Mesmo assim, a primeira compilação real pode apontar erros que só o compilador encontra (overloads, tipos). Se isso acontecer, o `build.bat` mostra as linhas exatas.

## Autoteste embutido (rodar no seu PC)

`scripts\autoteste.bat` executa `VTZStart.exe --selftest` numa pasta temporária isolada e abre um relatório. Ele roda com o .NET/WPF reais do seu Windows:

**Configuração e recuperação**
- ida e volta em JSON sem perdas; campos ausentes mantêm o padrão
- sanitização de valores absurdos e cores inválidas, e trava estrutural (menu nunca inutilizável)
- gravação atômica com `.bak`; recuperação de configuração corrompida; configuração vazia não derruba o app

**Mídia**
- PNG válido aceito; arquivo falso `.png` recusado; arquivo inexistente sem exceção
- imagem grande (3000×2000) reduzida ao limite; brilho/contraste/saturação; GIF de 3 quadros decodificado

**Fontes**
- fonte falsa recusada; fonte inexistente cai para Segoe UI

**Temas e segurança de pacotes**
- 9 temas padrão válidos; exportar/importar `.vtztheme` com imagem
- **zip-slip (`../`) bloqueado**, **executável no pacote bloqueado**, pacote sem `theme.json` recusado, arquivo que não é zip recusado
- salvar, renomear e excluir temas; backup completo e restauração

**Pesquisa e cores**
- normalização de acentos, ranking (prefixo, início de palavra, iniciais), contraste WCAG

**Renderização**
- o menu é construído com cada um dos 9 temas e com configurações extremas, sem exceções

## Testes de estresse e métricas (rodar no seu PC)

Em VTZ Studio → **Diagnóstico**:
- **Teste de estresse**: abre e fecha o menu 100 vezes e informa o tempo médio e máximo até o primeiro quadro e a memória privada antes e depois (para detectar vazamento).
- Memória atual, heap gerenciado, apps indexados, ícones em cache e se os hooks estão ativos.

Metas do projeto (desejáveis, **não confirmadas**): RAM em repouso < 60 MB, CPU em repouso < 0,5 %, abertura aquecida < 150 ms.
Observação: o processo .NET Framework + WPF costuma ficar entre 40 e 90 MB de working set. Feche o Studio antes de medir o repouso.

## Testes manuais de integração

Use `tests/CHECKLIST-MANUAL.md`, que cobre tecla Windows, atalhos nativos, botão Iniciar, MyDockFinder, tela cheia/jogos, suspensão, reinício do Explorer, múltiplos monitores e DPI.
