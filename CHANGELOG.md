# Changelog

## 1.0.0 (2026-12-15)
Versão de entrega, validada no G6 com ressalvas (veja `docs/G6-RELATORIO.md`).

**O que o app faz**
- Biblioteca de PDFs: importação com cópia para pasta gerenciada, detecção de duplicatas por hash e cancelamento.
- Estante: capas, busca por título e autor, ordenação, edição de título e autor, remoção (só da biblioteca, ou com o PDF).
- Leitor (PDF.js em WebView2): posição de leitura, marcadores, destaques, notas, seleção de até 2 páginas e busca no texto do livro.
- Backup e restauração pelo menu "…"; a restauração reinicia o app.
- Instalador por usuário (Inno Setup), sem administrador.

**Correções durante o G6**
- G6-A1 (média): `temp\import-*.part` sobrava após matar o app no meio de uma importação. Limpeza feita na partida. Provado no M-08 repetido.
- G6-A2 (alta): girar a roda do mouse sobre texto do painel do Leitor fechava o app. Corrigido em `LeitorView.Anotacoes.cs`. Provado no app real (B-08 repetido).
- Ícone B, "o farol", e troca da marca dentro do app (DEC-054).

**Testes automatizados** (fim do G6): 4.514 passando, 0 falhas; Domain 106, Application 1.037, Infrastructure 1.894, Desktop 1.477; build sem avisos (`docs/G6-RELATORIO.md`, seção 1).

**Limitações conhecidas** (detalhe em `docs/G6-RELATORIO.md`, seção 4, e `docs/OPERACAO.md`)
- Não testado: acessibilidade (R8: leitor de tela, DPI 100/125/150, 1024×700, alto contraste); atalhos físicos (R9); biblioteca real (R10).
- Só por relato, sem evidência de log ou banco: L-01, L-03 a L-08. Só relato: L-12 a L-14, L-19, L-20. L-22 não executado.
- Restauração: reinício real observado (K-11, K-15). Não testado: kill logo após "Reiniciando…" (K-14), pacote adulterado e truncado (K-13), pen drive, rede, OneDrive e FAT32 (K-06, K-07, K-09).
- PDF escaneado real e técnico de várias colunas não testados (B-10). Caso p. 89 "mosqueteiros" não investigado (DEC-043).
- `bytes_corrompidos.pdf` abre com páginas brancas e sem aviso (M-05).
- Teste automático `Regressao_de_vazamento` intermitente (DEC-028).
- Instalador não assinado: o SmartScreen pode avisar (na R1 o aviso não apareceu).
- Distribuição só para uso pessoal (DEC-057; DEC-026).
