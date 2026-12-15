# G6 — Relatório de qualidade (Validação real)

Data: 2026-12-15. Autora: Shaka. Para aprovação do gestor. Fonte do roteiro: `docs/G6-ROTEIRO.md`. Aprovações literais: `memory/APPROVALS.md`.

Legenda de evidência:
- **EVIDÊNCIA**: conferido por Shaka em banco, log, disco ou teste executado.
- **RELATO**: só a palavra do gestor; o banco ou o log não mostram (aceito por decisão do gestor).
- **NÃO TESTADO**: não executado.

## 1. Resumo
- Rodadas executadas: R1 a R7. Puladas por decisão do gestor: R8, R9, R10.
- Dois achados de defeito (G6-A1, G6-A2), os dois corrigidos, com teste novo e prova no app real.
- Testes automatizados no fim do G6: **4.514 passando, 0 falhas** (Domain 106, Application 1.037, Infrastructure 1.894, Desktop 1.477). Build `--no-incremental` sem avisos.
- Setup atual: `artefatos\instalador\Alexandria-0.1.0-Setup.exe`, 75,1 MB, não assinado, SHA-256 `ce2344d848e2dcb082905a56935558c6f45b95d02a699d7f34855459d5e4b2eb` (publicação `Alexandria-0.1.0-20261214-224231`).
- `livros/` (16 PDFs de origem) sem alteração: 0/16 divergentes na última conferência. A biblioteca real e a cópia de segurança não foram tocadas.

## 2. Resultado por rodada
| Rodada | Situação | Detalhe |
|---|---|---|
| R1 Instalador | Fechada | I-01 a I-06 e I-08 passaram. I-07 fora por decisão. I-09 não testável. I-10 observado (SmartScreen não apareceu). |
| R2 Primeira partida | Fechada | P-02 a P-05 passaram. P-01 com observação (2,06 s, meta menor que 2 s). P-06 não testado. |
| R3 Importação | Fechada | M-01, M-03, M-07 passaram. M-05 com observação. M-02 relato (~23 s). M-04 duplicata detectada. M-06 não testado. **M-08 repetido após G6-A1: EVIDÊNCIA** (log "Staging orfao removido na partida", `temp\` sem `.part`, sem órfãos). |
| R4 Estante | Fechada | E-01 a E-10 passaram. E-07: PDF vai para a Lixeira. E-08: "Mostrar na pasta" testado. E-09: faixa "PDF alterado" e destaques mantidos. |
| R5 Leitor | Fechada com ressalvas | EVIDÊNCIA: L-02, L-09, L-10, L-11, L-15, L-16, L-17, L-18, L-21 (no essencial). RELATO sem evidência: L-01, L-03 a L-08. RELATO (banco confirma que nada foi gravado): L-12, L-13, L-14, L-19, L-20. L-22 não executado. |
| R6 Busca no leitor | Fechada | B-01 a B-09, B-11, B-12 passaram (B-01 a B-07 e B-12 por relato). B-08 repetido após G6-A2. B-10 não testado (sem PDFs reais). |
| R7 Backup e restauração | Fechada | EVIDÊNCIA: K-01 a K-04, K-10 (ZIP64 de 4,39 GiB, CRC ok, 5 PDFs idênticos), K-11, K-12 (idêntico ao pacote), K-15 (reinício real em cerca de 1 s). Parciais: K-05 (relato), K-13 (4 das 6 recusas), K-14 (kill durante a preparação). Não testados: K-06, K-07, K-08 (destino só leitura), K-09, K-13 adulterado e truncado, K-14 após "Reiniciando…", K-16 (exceto "sem o PDF"). |
| R8 Acessibilidade e escala | Pulada | NÃO TESTADO (A-01 a A-10). DEC-040. |
| R9 Atalhos e foco | Pulada | NÃO TESTADO (T-01 a T-08). |
| R10 Biblioteca real | Pulada | NÃO TESTADO (O-01 a O-03). |

## 3. Achados e correções
- **G6-A1 (Média, corrigido):** `temp\import-<guid>.part` sobrava depois de matar o app no meio de uma importação. Correção: `LimparStagingOrfaoAsync` na partida. Provado no M-08 repetido.
- **G6-A2 (Alta, corrigido):** girar a roda do mouse sobre texto do painel do leitor lançava `InvalidOperationException` ('Run' não é Visual) e fechava o app (21 exceções). Dados íntegros. Correção: auxiliar `PaiNaArvore` em `LeitorView.Anotacoes.cs`; 2 testes novos; teste de mutação derrubou o teste. Provado no app real (0 erros no log). Os testes automáticos antigos não pegavam isso.
- Observações sem decisão:
  - Cursor da nota de página (P. 10) abaixo do texto-guia (baixa, visual).
  - Linha de 90° no L-15 gravada sem o "T" inicial e o ponto final (pode ser a seleção).
  - `bytes_corrompidos.pdf` abre com páginas brancas e sem aviso (M-05).
  - Sobra de `temp\restauracao-*` (302 MB) depois de matar o app na preparação; removida só no próximo preparo.
  - Na recuperação de restauração acima de 2 GiB, os PDFs não são conferidos por hash (DEC-039).
  - Janela de nota não salva só aparece se a gravação final falhar; o roteiro (L-21) diverge do projeto.
  - Teto de 125% do zoom (L-04) e tempo do L-01 sem resposta registrada.
- Falhas de processo registradas: Shaka usou "estado de partida" pós-restauração no K-12 e apagou por engano o PDF restaurado (reposto do pacote, hash conferido). Em vários itens o relato chegou antes da evidência; por isso a separação EVIDÊNCIA/RELATO acima.

## 4. Riscos residuais declarados para o G7
1. Acessibilidade real, DPI, Narrador, alto contraste e 1024×700 não testados (R8, DEC-040).
2. Atalhos e foco (Ctrl+J, Ctrl+O, F6 e outros) sem verificação física (R9); seletor de arquivo real do Windows só exercitado pela importação.
3. Biblioteca real não validada nesta rodada (R10).
4. Itens de leitor e busca aceitos só por relato (seção 2).
5. Restauração e backup: destino só leitura (K-08), kill logo após "Reiniciando…", pacote adulterado e truncado, telas de erro, pen drive, rede, OneDrive e FAT32 não testados.
6. PDF escaneado real e PDF técnico de várias colunas não testados (B-10; ARCHITECTURE 9.7).
7. Instalador não assinado (SmartScreen); ícone, `AppPublisher` e versão provisórios.
8. Antivírus, indexador e OneDrive não testados com backup (ARCHITECTURE 9.6).

## 5. Pendências de decisão do gestor (para o G7)
Versão de entrega e `AppPublisher`; padrão da caixa "Abrir o ALEXANDRIA agora"; assinatura; licenças (PDFium, WebView2, fontes); DEC-030 (itens 3 a 6), DEC-031, DEC-032, DEC-038, DEC-039, DEC-046 (itens 2 a 4); D-03 (volume de livros); pré-aquecimento do WebView2; propostas pós-G6 DEC-055 (capas) e DEC-056 (título do PDF do livro errado).

## 6. Recomendação
Shaka recomenda **aprovar o G6 com ressalvas** (seção 4), e **não** considerar a validação completa: ela cobre importação, estante, leitor, busca, backup e restauração com evidência sobre os fluxos centrais, e deixa acessibilidade, atalhos e biblioteca real como risco declarado. Aprovar não equivale a declarar esses itens testados.
