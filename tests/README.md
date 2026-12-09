# Testes

1. **Automático (no seu PC):** `scripts\autoteste.bat` executa `VTZStart.exe --selftest` (30 verificações: configuração, recuperação, mídia, GIF, fontes, segurança de pacotes `.vtztheme`, backup, pesquisa, renderização de todos os temas). O código está em `src/SelfTest.cs`.
2. **Estresse e métricas:** VTZ Studio → Diagnóstico → "Teste de estresse (100 aberturas)".
3. **Integração manual:** `CHECKLIST-MANUAL.md`.

Resultados do desenvolvimento: `../docs/RELATORIO-DE-TESTES.md`.
