# Código reutilizado e referências

## Código incorporado
| Projeto | Licença | O que foi usado | Onde |
|---|---|---|---|
| Nexo — github.com/VuloB1/nexo | MIT (Nexo-MIT.txt) | Leitura das sessões de mídia do Windows via WinRT por reflexão (`MediaCtl`), adaptada | `src/Widgets.cs` |

## Consultados apenas como referência (nenhum código copiado)
| Projeto | Licença | Observação |
|---|---|---|
| ValliStart (Jax-Core) | MPL-2.0 (verificada) | Skin de Rainmeter; ideias de layout e personalização |
| ReStart (LastResolution) | MIT (verificada) | WPF/.NET 10; menu em tela cheia |
| StartDX (vampyer) | sem arquivo LICENSE no repositório (verificado) | WPF/.NET 10; substitui também a barra de tarefas |
| Open-Shell | não verificada | C++ com injeção no Explorer, fora das regras do projeto |
| Fluent-Metro, Windhawk, Seelen UI, Lightbar, wpfui, XamlAnimatedGif, AnimatedImage | não verificadas | não acessados nesta entrega; não incorporados |

A técnica de suprimir o menu nativo ao soltar a tecla Windows reenviando-a junto com a tecla fictícia 0xE8 é de domínio público e documentada pelo AutoHotkey ("MenuMaskKey").
