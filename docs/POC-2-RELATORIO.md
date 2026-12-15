# Relatório da PoC-2: extração de texto por página e busca com SQLite FTS5

**Data:** 2026-12-07. **Autor:** Hefesto. **Autorização:** DEC-008 (PoCs em paralelo ao G3). **Status:** relatório para o gestor; não altera arquitetura nem escopo.
Convenção: **[Executado]** foi rodado e o resultado está em `poc/poc2-extracao-fts5/resultados.txt`; **[Recomendação]** é julgamento que não foi medido.

## 1. Resposta curta

- **FTS5:** o SQLite do `Microsoft.Data.Sqlite` 11.0.0 (SQLite 3.53.4) **tem FTS5 habilitado** e o tokenizador `unicode61 remove_diacritics 2` ignora acentos e caixa nos dois sentidos. [Executado]
- **Extração por página com busca devolvendo a página:** funciona. PDFium (via Docnet.Core) e PdfPig em modo "layout" acertaram **34 de 34** consultas; PdfPig em modo bruto (`page.Text`) acertou 31 de 34 e **não serve** para indexar. [Executado, com PDFs sintéticos]
- **Escaneado, protegido, danificado:** detectados e tratados sem derrubar o processo nas 3 configurações. [Executado]
- **Recomendação para o G4:** PDFium como extrator principal (qualidade, velocidade e tolerância melhores), com PdfPig atrás da mesma interface como alternativa. Há uma ressalva de manutenção do pacote Docnet.Core (seção 8).
- **Limite honesto:** todos os PDFs são sintéticos (2 geradores). A qualidade em PDFs reais (D-05) **não foi validada**.

## 2. O que foi construído

Protótipo descartável em `poc/poc2-extracao-fts5/` (nada fora de `poc/` foi tocado, exceto este relatório).

| Item | Arquivo | Função |
|---|---|---|
| Extratores | `src/Extracao.cs` | Interface `IExtratorTexto` com 3 configurações: `pdfpig` (`page.Text`), `pdfpig-layout` (palavras, Docstrum, detector de ordem de leitura), `docnet-pdfium`. Nunca lança exceção: todo erro vira uma `Situacao` (Ok, SemCamadaDeTexto, CamadaDeTextoParcial, ProtegidoPorSenha, Danificado, NaoEPdf, Vazio, ErroInesperado), que mapeia para as mensagens do RF-027. |
| Normalização | `src/Normalizacao.cs` | NFC, remoção de U+FFFE/U+00AD, ligaduras (ﬁ, ﬂ), desfazer hifenização de fim de linha, colapsar espaços. |
| Índice | `src/IndiceFts.cs` | Tabela `fts5(texto, livro_id UNINDEXED, pagina UNINDEXED, tokenize='unicode61 remove_diacritics 2')`, uma linha por página; busca com `snippet()`; `MontarConsulta` que protege contra a sintaxe do FTS5. |
| Verificações | `src/Verificacoes.cs`, `src/Program.cs` | Comandos `fts5`, `qualidade`, `busca`, `robustez`, `desempenho`, `tudo`. Robustez e desempenho rodam cada medição em **processo-filho**, para pegar travamento ou queda nativa e medir pico de memória limpo. |
| Gerador de PDFs | `gerador/gerar_pdfs.py` (+ `gerador/html/chromium.html`) | Gera os PDFs de teste e `pdfs/manifesto.json` com a verdade esperada (termo -> páginas). |

**TargetFramework usado: `net11.0`** (único SDK instalado: 11.0.100; runtime 11.0.0). Nenhum SDK ou runtime foi instalado. O plano cita .NET 10 LTS; **compilar para `net10.0` não foi testado** (as duas bibliotecas de PDF têm alvos net8/net9/netstandard2.0, então é provável que funcione; é inferência).

### PDFs de teste (todos gerados localmente, nenhum PDF público)

| Arquivo | Produtor | Conteúdo / finalidade |
|---|---|---|
| `textual_pt.pdf` | ReportLab | 6 páginas, português com acentos, hifenização real de fim de linha, termo único por página, maiúsculas acentuadas, "lingüiça" |
| `duas_colunas.pdf` | ReportLab | 3 páginas em 2 colunas (fluxo coluna por coluna) |
| `colunas_intercaladas.pdf` | ReportLab (canvas) | 3 páginas; o fluxo de conteúdo alterna linha esquerda/direita (pior caso para quem segue a ordem do fluxo) |
| `chromium_2col.pdf` | Brave headless (Skia) | 6 páginas, segundo produtor: fontes CID, ligaduras ﬁ/ﬂ; gabarito de páginas obtido com `pdftotext` (poppler) |
| `escaneado.pdf` | ReportLab | 3 páginas só com imagem (sem texto) |
| `misto.pdf` | ReportLab | 4 páginas: texto, imagem, texto, imagem |
| `grande.pdf` | ReportLab | **600 páginas**, ~1,4 milhão de caracteres, termos raros plantados em páginas conhecidas, 1 MB |
| `grande_pesado.pdf` | ReportLab | 150 páginas com imagem de ruído por página, **125 MB** (apagado ao final; o gerador recria) |
| `protegido_senha_abrir.pdf` | ReportLab | senha para abrir (senha de teste de arquivo sintético) |
| `protegido_so_dono.pdf` | ReportLab | só senha de dono (copiar/imprimir proibidos), abre sem senha |
| `truncado.pdf`, `truncado_fim.pdf` | derivados de `grande.pdf` | cortado pela metade; sem os últimos 300 bytes (perde trailer) |
| `bytes_corrompidos.pdf` | derivado | 400 bytes aleatórios alterados no corpo |
| `nao_e_pdf.pdf`, `vazio.pdf` | — | texto puro com extensão .pdf; 0 bytes |

## 3. Como rodar

Requisitos: SDK .NET 11.0.100; Python 3 (apenas para gerar PDFs); Brave e `pdftotext` são opcionais (só para `chromium_2col.pdf`).

```
cd poc\poc2-extracao-fts5
python -m venv .venv
.venv\Scripts\python -m pip install reportlab pyphen pillow
.venv\Scripts\python gerador\gerar_pdfs.py
cd src
dotnet build -c Release
dotnet bin\Release\net11.0\Poc2.dll tudo          # ou: fts5 | qualidade | busca | robustez | desempenho
dotnet bin\Release\net11.0\Poc2.dll buscar docnet-pdfium ..\pdfs\textual_pt.pdf coracao
```
A pasta `bin/obj` foi apagada ao final (reconstruível); `resultados.txt` guarda a saída da última execução completa.

## 4. Dependências e licenças (verificadas nos .nuspec e arquivos de licença dos pacotes baixados)

| Dependência | Versão | Licença | Uso | Observação |
|---|---|---|---|---|
| **PdfPig** (id NuGet `PdfPig`) | 0.1.16 (publicada 2026-08) | Apache-2.0 | extração | 100% gerenciada, sem binário nativo. Ainda 0.x. **Cuidado:** o id `UglyToad.PdfPig` no NuGet é outro pacote (`1.7.0-custom-5`, sem versão estável); não usar. |
| **Docnet.Core** | 2.6.0 (publicada 2023-09) | MIT | extração via PDFium | Embute `pdfium.dll` (win-x64 e win-x86; **sem win-arm64**) |
| PDFium (binário dentro do Docnet) | build de 2023 | BSD-3-Clause (Google) | — | O arquivo LICENSE do pacote agrega licenças de libpng, LibTIFF, FreeType (FTL), zlib, libjpeg-turbo, IJG, lcms, openjpeg, AGG e ICU. O texto da **GPL aparece só em arquivos de build do ICU (`aclocal.m4`) com exceção Autoconf**, não em código ligado. Sem AGPL/GPL efetiva, mas recomendo conferência jurídica no G4 |
| Microsoft.Data.Sqlite / .Core | 11.0.0 | MIT | banco/FTS5 | — |
| SQLitePCLRaw.bundle_e_sqlite3, .core, .provider, .config | 3.0.5 | Apache-2.0 | ligação nativa | transitivas |
| SQLite (pacote nativo, Eric Sink) | 3.53.4 | domínio público (LICENSE.txt do pacote) | motor | transitivo; é este que traz o FTS5 |
| *Somente no gerador, não vão ao produto:* reportlab 5.1.3 (BSD), Pillow 13.0.0 (MIT-CMU), pyphen 0.19.0 (GPL-2.0+ ou LGPL-2.1+ ou MPL-1.1; só ferramenta de teste), Brave (ferramenta local), poppler `pdftotext` (ferramenta local usada como gabarito, não distribuída) | | | | |

Nenhuma dependência de produção candidata é AGPL/GPL. MuPDF (AGPL/comercial) **não foi usado**.

## 5. Comparação das bibliotecas

Medidas em Release, `net11.0`, máquina de desenvolvimento do gestor (Windows 10 Home 19045; CPU não registrada, então use os números só como comparação relativa). Tempo é a mediana de 3 execuções, cada uma em processo novo. Pico = `PeakWorkingSet64`.

| Critério | `pdfpig` (`page.Text`) | `pdfpig-layout` | `docnet-pdfium` |
|---|---|---|---|
| Recuperação de palavras em `textual_pt` (texto bruto -> normalizado) | 91,8% -> 91,8% | 96,5% -> **99,9%** | **100%** -> 100% |
| Acentos (NFC; U+FFFD) | corretos; 0 U+FFFD | corretos; 0 U+FFFD | corretos; 0 U+FFFD |
| Espaços/quebras de linha | **perde espaço no fim da linha** ("sobrea", "aconservação") e não emite `\n` | `\n` correto | `\n` correto |
| Hifenização de fim de linha | "mamí-fero" sem como detectar (sem quebra) | "mamí-\nfero", desfeita pela normalização | marcador U+FFFE no lugar do hífen, desfeito pela normalização |
| Ligaduras ﬁ/ﬂ (`chromium_2col`) | mantém ﬁ (normalização resolve) | idem | já converte para "fi" |
| Colunas, fluxo coluna por coluna | 3/3 | 3/3 | 3/3 |
| Colunas, fluxo intercalado (pior caso) | 0/3 | **3/3** | 0/3 |
| Consultas de busca corretas (34 consultas) | 31/34 | **34/34** | **34/34** |
| 600 páginas (`grande.pdf`): tempo / págs por s | 1,64 s / 366 | 5,50 s / 109 | **1,28 s / 470** |
| 600 páginas: pico de RAM / alocado | 69 MB / 508 MB | 76 MB / 2.382 MB | **48 MB / 16 MB** |
| 125 MB, 150 págs (`grande_pesado.pdf`): tempo / pico RAM | 0,64 s / 300 MB | 1,48 s / 307 MB | **0,32 s / 150 MB** |
| PDF com bytes corrompidos | falha o documento todo (`NotSupportedException`) | idem | **abre as 6 páginas** (classifica "parcial") |
| Senha: certa/errada | abre / "protegido" | idem | idem |
| Nativo / ARM64 | só .NET | só .NET | `pdfium.dll` x64/x86; sem arm64 |
| Licença | Apache-2.0 | Apache-2.0 | MIT (+ BSD-3 do PDFium) |
| Versão | 0.1.16 | 0.1.16 | 2.6.0 (binário de 2023) |

Indexação FTS5 de 600 páginas (1,4 M caracteres): ~0,1 s; banco de ~2,8 MB (em memória); consulta de um termo: ~0,4 ms. [Executado]

## 6. Resultados por critério

| Critério | Resultado | Evidência |
|---|---|---|
| Busca de uma palavra devolve as páginas certas em PDFs textuais | **Passou** com `docnet-pdfium` e `pdfpig-layout` (34/34). **Falhou** com `pdfpig` bruto (31/34: palavras coladas; "quimera" na página 1 de `grande.pdf` não foi achada). Ressalva: PDFs sintéticos de 2 geradores. | [Executado] comando `busca` |
| Busca sem acento acha com acento e vice-versa, maiúsculas | **Passou** (`coracao`/`CORAÇÃO`, `angulo`/`ÂNGULO`, `pessego`, `acai`, `linguica`). Texto em NFD também casa. | [Executado] comando `fts5` |
| PDF escaneado detectado como "sem camada de texto" | **Passou** (`escaneado.pdf`: SemCamadaDeTexto nas 3 bibliotecas; `misto.pdf`: CamadaDeTextoParcial, páginas sem texto ficam fora do índice). | [Executado] `robustez` |
| PDF protegido gera erro tratado | **Passou**: senha para abrir -> `ProtegidoPorSenha` nas 3; com a senha certa abre, com a errada recusa. | [Executado] |
| PDF danificado gera erro tratado, sem derrubar o processo | **Passou**: truncado, truncado sem trailer, não-PDF e vazio -> mensagem classificada; 0 quedas/travamentos em 30 execuções (10 arquivos x 3 configurações, cada uma em processo-filho). Ver limitações. | [Executado] |
| FTS5 realmente habilitado | **Passou**: `ENABLE_FTS5`, `CREATE VIRTUAL TABLE ... USING fts5` e `MATCH` executados; SQLite 3.53.4. | [Executado] |
| Qualidade em PDFs reais, ordem de leitura em livros reais | **Não avaliado** (depende de D-05) | — |
| Desempenho em PDFs "maiores" | **Parcial**: 600 páginas / 125 MB medidos. Livros de milhares de páginas e metas quantitativas ficam para depois de D-03/D-05. Extrapolar linearmente é [Recomendação], não medição. | [Executado] `desempenho` |

## 7. Achados que mudam o desenho (importantes para E5)

1. **`page.Text` do PdfPig não é indexável**: cola palavras no fim da linha. Se for PdfPig, usar o modo layout (palavras + blocos), ~4 vezes mais lento e com ~150 vezes mais alocação que o PDFium.
2. **PDFium emite U+FFFE** (não-caractere Unicode) onde havia hífen de quebra. `string.Normalize` **lança `ArgumentException`** se esse caractere permanecer. A normalização precisa remover U+FFFE/U+FFFF *antes* de normalizar (o PoC quebrou aqui na primeira execução e foi corrigido).
3. **Consulta do usuário precisa ser sanitizada** antes do `MATCH`: `C++`, `"aspas`, `a-b`, `AND`, `(`, `-pagina`, `coluna:texto`, `*` e `OR` dão erro de sintaxe no FTS5 cru. `MontarConsulta` (cada termo entre aspas, aspas internas dobradas) resolveu todos os casos testados.
4. **Sem stemming em português**: "informações" não acha "informação". Busca por prefixo (`informac*`) acha; decidir no G3/G4 se a UI usa prefixo por padrão.
5. **Hifenização**: desfazer "letra + hífen + quebra + minúscula" também junta compostos legítimos quebrados na linha ("guarda-\nchuva" -> "guardachuva"). Aceitável para busca, mas decisão de produto. O texto original continua no PDF no PDF, só o índice é afetado.
6. **Página = índice físico** (1 a N), o mesmo número do PDF.js; rótulos de página impressos (romanos, "p. 12") não são cobertos e precisam de tratamento à parte.
7. **PDF "protegido só pelo dono"** (copiar proibido) abre e extrai texto nas 3 configurações. Em biblioteca pessoal talvez seja desejável; é decisão de produto/ética, não técnica.
8. **Um livro por vez no PDFium via Docnet**: `DocLib.Instance` é singleton; usei `lock`. Indexação em paralelo de vários livros exigiria processos separados.

## 8. Limitações da PoC

- **Só PDFs sintéticos** (ReportLab e Chromium). Não cobre LaTeX, Word, InDesign, PDFs escaneados com OCR embutido (têm "texto" e seriam classificados como Ok), fontes sem mapa Unicode (texto ilegível, não detectado por contagem de letras), PDFs com PDF 2.0/criptografia AES-256 de fornecedores variados, ou livros reais com notas, tabelas e cabeçalhos repetidos.
- A detecção de "sem texto" usa limiar de 5 letras/dígitos por página. Páginas em branco legítimas contam como "sem texto" (um livro com páginas em branco apareceria como "parcial"); o produto deve mostrar isso como informação, não como erro.
- Corrupção testada: truncamento (2 variantes), 400 bytes aleatórios (1 arquivo), não-PDF, vazio. **Nenhuma biblioteca recuperou `truncado_fim.pdf`** (só o trailer perdido); PDFium recuperou parcialmente o de bytes aleatórios, PdfPig não. Não houve fuzzing; uma queda nativa do PDFium em arquivo hostil continua possível. O processo-filho do PoC mostra como isolar isso.
- Ordem de leitura: só colunas simples sintéticas. Notas de rodapé, barras laterais, tabelas e texto vertical não foram avaliados.
- Docnet.Core 2.6.0 foi publicado em 2023-09 e embute um PDFium da época; **PDFium recebe correções de segurança com frequência**. Existe uma `2.7.0-alpha.1` (não testada).
- Não testado: `net10.0`, Windows ARM64, cancelamento (RNF-006; o laço por página aceita `CancellationToken` facilmente, mas não foi implementado), PDFs de GB, memória em PDFs com milhares de páginas.
- O programa de PoC é um conjunto de verificações imprimindo PASSOU/FALHOU, não uma suíte xUnit; para o G4 elas devem virar testes automatizados com a amostra real.

## 9. Recomendação para o G4

1. **Extrator principal: PDFium** (melhor recuperação de palavras, ~4 vezes mais rápido que o PdfPig em modo layout, 1/150 da alocação, tolerante a arquivo parcialmente corrompido, e é a mesma tecnologia que seria o plano B de leitor se a PoC-1 falhar). Escolher o **wrapper** no G4: Docnet.Core 2.6.0 funcionou, mas o binário é de 2023; avaliar alternativa com binário atualizado antes de aprovar a dependência (não testada aqui).
2. **PdfPig atrás da mesma interface `IExtratorTexto`** como alternativa pura-.NET (sem binário nativo, Apache-2.0, mantida ativamente) e para o caso de colunas com fluxo intercalado. Nunca usar `page.Text`.
3. **FTS5** com `unicode61 remove_diacritics 2`, uma linha por página, `livro_id` e `pagina` como colunas não indexadas, consulta sempre montada por função de sanitização. Reindexação por livro deve ser prevista (alterar tokenizador ou extrator exige reindexar).
4. Rodar a extração fora da UI (RNF-005/006), página a página, com progresso e cancelamento, e **considerar processo separado** para isolar queda nativa.
5. Normalização obrigatória antes de indexar (seção 7, item 2).
6. Repetir `qualidade` e `busca` com a amostra real (D-05) **antes de aprovar a dependência**.

Decisões de dependência (Docnet.Core ou outro wrapper, PdfPig) dependem de aprovação do gestor.

## 10. Riscos

| Risco | Impacto | Mitigação |
|---|---|---|
| Qualidade em PDFs reais pior que nos sintéticos | Busca falha silenciosamente | Receber D-05; repetir as verificações; manter interface de extrator trocável |
| Binário PDFium desatualizado/pacote com pouca manutenção | Vulnerabilidade em arquivo hostil; dependência abandonada | Escolher wrapper com binário atual no G4; processo isolado; plano B PdfPig |
| Queda nativa do PDFium em arquivo malformado | App fecha | Extração em processo separado; testes com PDFs malformados |
| Hifenização/ordem de leitura erradas em livros reais | Termos não encontrados | Medir com amostra; guardar texto bruto e reindexar quando o extrator melhorar |
| PDF escaneado com OCR de baixa qualidade tratado como "Ok" | Busca ruim sem aviso | Futuro: heurística de qualidade (RF-013 e OCR são pós-MVP) |
| id NuGet parecido (`UglyToad.PdfPig`) | Instalar pacote errado | Fixar o id `PdfPig`; revisar no G4 |
| .NET 11 não ser a versão-alvo do produto (plano diz 10 LTS) | Retrabalho de alvo | Testar `net10.0` no G4 |
| Sem Windows ARM64 no pacote Docnet | App não roda em ARM | Confirmar se é requisito (D-04 só cita Windows 10 22H2+) |

---

# Adendo: amostra real D-05, 2026-12-07

**Autor:** Hefesto. **Autorização:** DEC-008 (PoCs), reexecução pedida pelo gestor sobre a amostra real. Nada fora de `poc/poc2-extracao-fts5/` foi alterado, exceto este adendo; `livros/` foi só lido (nenhum arquivo copiado ou modificado). Não houve instalação de SDK/runtime, git nem dependência nova no produto.
Convenção: **[Executado]** foi rodado nesta sessão (saídas em `poc/poc2-extracao-fts5/real-d05/`); **[Recomendação]** é julgamento não medido.

## A1. Resumo

- **Amostra:** 16 PDFs, 6.328 páginas, 52 MB. Todos são **PDFs nativos digitais** (produtores UPDF, calibre, Acrobat Distiller; versões PDF 1.1 a 1.7). **Nenhum é escaneado e nenhum tem camada de OCR**; portanto não há "OCR ruim" nesta amostra. [Executado]
- **Todos os 16 abriram e extraíram nas 4 configurações.** Páginas sem texto: 0 a 9 por livro (capas, folhas de parte, imagens inteiras). [Executado]
- **FTS5 com os 16 livros num só índice:** 6.285 páginas indexadas, banco de **14,9 MB** (texto 8,2 MB + índice invertido 4,0 MB), indexação em ~0,9 s. Busca de uma palavra: **mediana 0,29 ms** (384 consultas); palavra comuníssima ("que", 5.963 páginas) com ordenação e limite 200: ~16 ms. [Executado]
- **Qualidade medida:** PDFium acerta 99,4% a 100% do vocabulário e 98,7% a 100% das ocorrências de palavras em relação a um terceiro motor independente (xpdf 4.06, `pdftotext`). **PdfPig em modo bruto continua inviável** (recupera só **10%** das palavras hifenizadas e cola palavras). PdfPig layout é aceitável, mas 2,5 a 5 vezes mais lento e com o dobro de RAM.
- **Recomendação atualizada:** manter **PDFium como extrator principal**, com o wrapper e o binário a decidir no G4 (seção A6); PdfPig em modo layout como alternativa atrás da mesma interface. Nunca usar `page.Text`.
- **Achado novo importante:** `Docnet.Core 2.6.0` embute **PDFium 110.0.5445 (fev/2023)**; `PDFiumCore 157.0.8100` + `bblanchon.PDFium.Win32` traz **PDFium 157 (out/2026)** e há **160.0.8193 (30/11/2026)**. Na amostra o texto é praticamente idêntico, então a escolha é por **segurança e manutenção**, não por qualidade. [Executado]

## A2. Metodologia

- Extração: cada livro x extrator em **processo-filho novo**, 3 rodadas (mediana do tempo; pico = maior `PeakWorkingSet64` das 3). Comando `medir-livro`, script `real-d05/medir.sh`. Máquina do gestor, Windows 10 Home 19045, CPU não registrada: use os números **só como comparação relativa**.
- Quatro configurações: `pdfpig` (`page.Text`), `pdfpig-layout` (palavras + Docstrum + ordem de leitura), `docnet-pdfium` (PDFium 110 via Docnet.Core 2.6.0), `pdfiumcore` (PDFium 157 via PDFiumCore 157.0.8100). Referência independente: **xpdf `pdftotext` 4.06** (ferramenta local usada só como gabarito, sem distribuir), que também dá a leitura de ordem e junta hifenização.
- **Pico de RAM inclui o runtime .NET**: um PDF de 6 páginas já dá 25,5 MB (PDFium) e 47,9 MB (PdfPig). Subtraia isso para o custo do livro.
- Normalização do PoC (`Normalizacao.Completa`) aplicada antes de indexar e antes de comparar: remove U+FFFE e U+00AD, converte ligaduras, desfaz hifenização de fim de linha, colapsa espaços.
- **Armadilha encontrada e contornada:** `Docnet.Core` e `bblanchon.PDFium.Win32` entregam ambos `runtimes/win-x64/native/pdfium.dll`; no mesmo projeto um **sobrescreve o outro em silêncio** (a primeira build misturou os dois e só a conferência de tamanho de arquivo revelou). Por isso as variantes são projetos separados: `src/Poc2.csproj` (Docnet), `src/core/Poc2Core.csproj` (PDFiumCore 157) e `src/core160/Poc2Core160.csproj` (PDFiumCore + binário 160).

## A3. Tabela por livro (extração, 3 rodadas, medianas)

Tempo em segundos / pico de RAM em MB do processo. "Págs sem texto" = menos de 5 letras/dígitos (igual nas 4 configurações e no xpdf).

| Livro | Págs | Produtor (PDF) | MB | PDFium 157 s / pico MB | PDFium 110 (Docnet) s / pico MB | PdfPig layout s / pico MB | PdfPig bruto s / pico MB | Caracteres (PDFium) | Págs sem texto | Observação |
|---|---|---|---|---|---|---|---|---|---|---|
| 1984 | 346 | UPDF | 2.4 | 0.77 / 40 | 2.65 / 36 | 5.56 / 81 | 2.47 / 78 | 619092 | 2 | rodapé "B A I X E L I V R O S" em cada página |
| a-republica | 525 | UPDF | 3.1 | 2.89 / 39 | 4.70 / 37 | 5.72 / 86 | 2.16 / 76 | 700590 | 2 | cabeçalho "A REPÚBLICA" espaçado em 253 págs |
| alice-pais-das-maravilhas | 322 | UPDF | 7.2 | 0.18 / 37 | 0.52 / 35 | 3.39 / 82 | 1.22 / 73 | 174425 | 3 | 44 págs com imagem; texto OK |
| Da-Terra-a-Lua | 241 | Acrobat Distiller 3.0 for Wi | 0.9 | 0.32 / 35 | 1.06 / 32 | 4.88 / 75 | 2.19 / 71 | 430798 | 1 | aspas como C1 (U+0091-0094); ~8 hifens de quebra/página |
| DomCasmurro | 301 | calibre 9.16.0 | 1.8 | 0.98 / 54 | 1.17 / 33 | 5.29 / 116 | 3.23 / 105 | 382165 | 1 | ligaduras fi/fl (PdfPig mantém U+FB0x) |
| frankenstein | 264 | UPDF | 2.9 | 0.36 / 39 | 1.52 / 34 | 4.25 / 79 | 1.68 / 74 | 466764 | 3 | cabeçalho repetido em ~148 págs |
| ilha-misteriosa | 132 | UPDF | 4.1 | 0.09 / 31 | 0.19 / 30 | 2.04 / 72 | 0.71 / 63 | 64739 | 2 | edição adaptada (~61 mil letras) |
| memorias-do-subsolo | 152 | UPDF | 2.9 | 0.29 / 37 | 0.84 / 32 | 3.73 / 75 | 1.46 / 69 | 261523 | 4 | cabeçalhos espaçados em 112 págs |
| O-Guia-Do-mochileiro-das-galaxias | 943 | calibre 1.10.0 | 5.1 | 4.40 / 51 | 5.62 / 47 | 10.27 / 83 | 3.77 / 82 | 1.596.082 | 6 | 943 págs; PdfPig bruto: 72 palavras coladas |
| O-Meu-Pe-De-Laranja-Lima | 213 | calibre 6.23.0 | 1.9 | 0.72 / 43 | 0.88 / 32 | 4.26 / 81 | 2.35 / 81 | 261791 | 2 | ligaduras; notas numeradas |
| O-Pequeno-Principe | 231 | UPDF | 5.8 | 0.18 / 36 | 0.29 / 33 | 2.57 / 76 | 1.46 / 69 | 108702 | 4 | 51 págs com imagem; texto OK |
| odisseia | 969 | UPDF | 3.3 | 0.65 / 40 | 1.17 / 37 | 5.27 / 86 | 2.08 / 76 | 646763 | 2 |  |
| os-irmaos-karamazov | 1214 | UPDF | 7.1 | 2.57 / 59 | 7.73 / 56 | 10.01 / 111 | 3.41 / 105 | 2.244.925 | 9 | 1.214 págs; cabeçalho espaçado em 590 págs |
| os-tres-mosqueteiros | 90 | UPDF | 1.4 | 0.06 / 28 | 0.14 / 27 | 1.02 / 67 | 0.52 / 58 | 48130 | 2 | edição curta; capitulares perdidas (ex.: "’Artagnan") |
| viagem_ao_centro_da_terra | 169 | Acrobat Distiller 8.1.0 (Win | 0.4 | 0.20 / 33 | 0.48 / 31 | 3.82 / 80 | 1.08 / 69 | 387331 | 0 | melhor caso: PDFium = xpdf 100% |
| Vinte-Mil-Leguas-Submarinas | 216 | Acrobat Distiller 3.0 for Wi | 0.6 | 0.23 / 35 | 0.45 / 32 | 3.79 / 70 | 1.44 / 66 | 405894 | 0 | melhor caso: PDFium = xpdf 100% |

**Totais da biblioteca (16 livros, 6.328 páginas), soma das medianas** [Executado]:

| Configuração | Tempo total | Páginas/s | Caracteres extraídos | Pico máx. (livro maior) | Alocado no maior (Karamázov) |
|---|---|---|---|---|---|
| `pdfium` 157 (PDFiumCore) | **14,9 s** | **426** | 8.799.714 | **59 MB** | 34 MB |
| `pdfium` 110 (Docnet.Core) | 29,4 s | 215 | 8.799.941 | 56 MB | 29 MB |
| `pdfpig-layout` | 75,9 s | 83 | 8.580.070 | 116 MB | 4.914 MB |
| `pdfpig` bruto | 31,2 s | 203 | 8.476.782 | 105 MB | 1.526 MB |

Observações: o tempo do PDFium varia muito por livro (`os-irmaos-karamazov` 2,6 s para 1.214 págs; `a-republica` 2,9 s para 525 págs), dependendo das fontes embutidas; o PDFium 157 foi mais rápido que o 110 em quase todos os livros, mas **a diferença de tempo entre as duas builds pode incluir ruído de disco/CPU** (faixa min-max das 3 rodadas está em `real-d05/tempos.txt`). Linear, 1.214 páginas em 2,6 s a 7,7 s no PDFium; **não há problema de desempenho nesta amostra**.

## A4. Qualidade da extração (lado a lado)

Medida contra o xpdf (por livro, em `real-d05/analise.txt`). Faixas sobre os 16 livros:

| Critério | PDFium 157 | PDFium 110 | PdfPig layout | PdfPig bruto |
|---|---|---|---|---|
| Vocabulário do xpdf recuperado | 99,7% a 100% | 99,4% a 100% | 98,9% a 100% | **84,2% a 99,7%** |
| Vocabulário próprio que existe no xpdf (precisão) | 99,2% a 100% | 99,2% a 100% | 99,3% a 100% | **55,5% a 99,9%** (palavras coladas) |
| Ocorrências de palavras cobertas | 98,7% a 100% | 98,7% a 100% | 98,7% a 100% | **83,6% a 100%** |
| Bigramas de palavras na mesma ordem (ordem de leitura) | 97,8% a 100% | 97,9% a 100% | 92,6% a 100% | 75,4% a 99,9% |
| Palavras hifenizadas no fim da linha, achadas na página de origem (3.529 casos) | **100%** (3.528/3.529) | ~100% | 98,7% (3.484) | **10,0%** (354) |
| Acentos | corretos; 0 U+FFFD; acentuadas 2,2% a 3,7% das letras, em todos os livros detectados como português | idem | idem | idem |
| Caractere estranho U+FFFE | 6 a 1.964 por livro (marca de hífen de quebra; some na normalização) | idem | 0 | 0 |
| Ligaduras (U+FB00-FB06) | convertidas pelo PDFium (0 sobram) | idem | mantidas (782 em Dom Casmurro, 2.048 no Guia, 497 em Laranja Lima); normalização resolve | idem |
| Palavras coladas (token com 25+ letras) | 0 a 3 por livro | idem | 0 a 3 | até **72** (Guia), 5 a 6 em outros |
| Ruído tipo OCR (tokens de 4+ letras sem vogal, por mil) | 0 a 0,24 | idem | 0 a 0,24 | 0 a 0,11 |

**Achados de qualidade** [Executado]:

1. **Nenhum PDF tem camada de OCR de baixa qualidade.** Não há U+FFFD, a taxa de tokens sem vogal é desprezível, o idioma detectado é português nos 16 e os 4 motores concordam. As páginas de imagem (capas, ilustrações) não têm "texto" escondido.
2. **Hifenização é o ponto decisivo.** PDFium coloca U+FFFE no lugar do hífen de quebra e, **nesta amostra, sem `\n` depois** (a quebra de linha não vem junto); remover U+FFFE junta a palavra certa. `page.Text` do PdfPig deixa o resto da palavra em outro trecho: 90% das palavras hifenizadas **não são achadas**. O livro Da Terra à Lua tem ~1.960 hifens de quebra (8 por página).
3. **Texto com espaçamento de letras (tracking)** sai do PDFium (e do PdfPig layout) como "G E N E B R A", enquanto o xpdf cola "GENEBRA". Ocorre em **cabeçalhos correntes e títulos de capítulo** (Karamázov em 590 págs, A República em 253, Memórias do Subsolo em 112, Frankenstein em cabeçalho e datas de cartas). Efeito: buscar "subsolo" em Memórias do Subsolo acha **21 páginas no PDFium contra 101 no xpdf** (as 80 a mais são só o cabeçalho corrente); "Aliócha" acha 462 páginas contra 469; "Genebra" 30 contra 32. É ruído no sentido de cabeçalho e **pode até ser desejável**, mas quem procura um título de capítulo em maiúsculas espaçadas não acha.
4. **Capitulares (letra grande inicial)** podem se perder ou mudar de lugar: em `os-tres-mosqueteiros` p. 45 o PDFium e o PdfPig bruto leem "’Artagnan" sem o "D"; o PdfPig layout põe o "D" na linha seguinte; o xpdf lê "D ’Artagnan". Busca por "D’Artagnan" achou 54 páginas contra 55 do xpdf.
5. **Cabeçalhos/rodapés repetidos** em 5 livros (1984 rodapé da origem, A República, Frankenstein, Memórias do Subsolo, Karamázov). Sem filtro, a busca por uma frase de cabeçalho devolve centenas de páginas: a consulta "Ã O P R" (fragmento de cabeçalho espaçado) devolveu 49 páginas do Karamázov. A primeira linha da página costuma ser o **número impresso** ("62" na página física 67), que o índice guarda como token.
6. **Aspas "inteligentes" como caracteres de controle C1** (U+0091 a U+0094) em Da Terra à Lua: 185 no PdfPig e no xpdf, 60 no PDFium (o resto o PDFium já converte). Para o FTS5 viram separador e não atrapalham; para exibição de trechos (`snippet`) convém mapear para aspas.
7. **Compostos quebrados na linha** ("mantinha-\nse" -> "mantinhase") aparecem, mas raros: foi o único caso notável do top de divergências em Da Terra à Lua. Palavras coladas pelo PDFium (ex.: "apoesia", "acabine" no Guia, 1 ocorrência cada) também são raras.
8. **Ordem de leitura e colunas:** os 16 livros são de **coluna única**; as 4 configurações concordam com o xpdf em 97,8% a 100% dos bigramas (diferenças vêm de cabeçalho, número de página e capitular). **Colunas e notas de rodapé reais continuam sem avaliação** (a amostra não tem). O PdfPig layout só "perde" no pior caso sintético de colunas intercaladas, que não ocorreu aqui.
9. **PDFium 110 (Docnet) x 157 (PDFiumCore):** texto **idêntico em 13 dos 16 livros**; nos outros 3 (`1984`, `frankenstein`, `os-irmaos-karamazov`; 96, 45 e 43 páginas) a diferença é só de espaçamento de letras em títulos (o 157 junta melhor: "CAP. II" em vez de "CA P. I I"). Não houve nenhum ganho ou perda de palavra do corpo do texto.
10. O PDFium 157 com o **binário 160** (`bblanchon.PDFium.Win32 160.0.8193` sobrepondo o 157) rodou sem erro e gerou texto **byte a byte igual** ao 157 em 3 livros (`1984`, `a-republica`, `os-tres-mosqueteiros`). Foi só um teste de compatibilidade da ligação 157 com o nativo 160; os 13 livros restantes não foram refeitos.

## A5. Busca FTS5 (biblioteca inteira, um só índice) [Executado]

Índice único `pagina_fts` com os 16 livros (`livro_id`, `pagina` não indexados; `unicode61 remove_diacritics 2`), arquivo em disco, uma linha por página com texto (6.285 de 6.328).

| Item | Resultado |
|---|---|
| Tamanho do banco | **15,7 MB** logo após indexar; **14,9 MB** após `optimize` + `VACUUM` (o `optimize` sozinho deixa páginas livres e o arquivo chega a 19,2 MB). Texto armazenado 8,2 MB + índice invertido 4,0 MB. 1,8 byte de banco por caractere indexado (8,56 milhões). PDFs de origem: 52 MB. |
| Indexação dos 16 livros | ~0,75 a 0,9 s (já com texto extraído) |
| Consultas automáticas | 384 consultas (16 livros x 8 consultas x 3 variantes): 2 palavras raras com acento, 2 raras sem acento, 2 "nomes" próprios, 2 frases de 4 palavras; cada uma como no texto, **sem acento** e em **MAIÚSCULAS** |
| Resultado (PDFium 157) | **384/384** consistentes com o texto extraído (conjunto de páginas igual, e toda página devolvida, inclusive de outros livros, contém o termo). **378/384** com conjunto idêntico ao do xpdf; as 6 diferenças são os dois casos de cabeçalho espaçado ("Odisseia" no título e o fragmento "Ã O P R") |
| Consultas manuais | 45 consultas x 3 variantes (nomes e frases: Capitu, Bentinho, Zaphod, Ford Prefect, Nautilus, Capitão Nemo, Glauco, Telêmaco, Aliócha, Athos, Lidenbrock, "Grande Irmão", "Rainha de Copas", "Gato de Cheshire", "ilha Lincoln" etc.): 135/135 consistentes; **118/135 idênticas ao xpdf** (PDFium 157 e 110), 112 (PdfPig layout), **91 (PdfPig bruto)**. 14 consultas deram 0 página em PDFium **e** xpdf (ex.: "Columbíada", "cordeiro", "invisível aos olhos" no Pequeno Príncipe, "Zvierkov", "Snaefells": ausentes nestas edições/traduções, não é falha de extração) |
| Acento e caixa | "Aliócha"/"aliocha"/"ALIÓCHA", "Telêmaco"/"telemaco" etc. devolveram exatamente as mesmas páginas em todas as variantes |
| Hifenizadas | 125/125 palavras juntadas e achadas na página de origem (PDFium); 123/123 (PdfPig layout) |
| Tempo de busca (arquivo em disco, aquecido) | mediana **0,29 ms** nas 384 consultas (máx. 4,0 ms); "nautilus" 2,8 ms (157 págs), "mar" 3,8 ms, "coracao" 5,7 ms, "mundo" 6,1 ms, **"que" 15,9 ms** (5.963 págs; o custo é o `ORDER BY livro_id, pagina` dos 200 primeiros); contagem total de páginas de qualquer um deles: 0,1 a 0,5 ms |
| Limite do PoC | a busca devolve páginas e `snippet`, **sem ranking por relevância** (ordem livro/página); sem stemming ("informações" 37 págs, "informação" 23, prefixo `informac*` 72) |

Resultado da mesma bateria com cada extrator (identidade com o xpdf, automáticas 384 / manuais 135): PDFium 157: 378 / 118; PDFium 110: 378 / 118; PdfPig layout: 369 / 112; PdfPig bruto: **327 / 91**.

**Validação do novo wrapper nas verificações sintéticas antigas** [Executado]: com PDFiumCore 157, `fts5`, `busca` (34/34), `qualidade` (100% de recuperação, 2 colunas 3/3, intercalado 0/3 como antes) e `robustez` deram o mesmo resultado do Docnet: escaneado -> SemCamadaDeTexto, misto -> parcial, senha certa/errada correta, truncados -> Danificado, `bytes_corrompidos` -> abre 6 páginas, não-PDF e vazio tratados. Isso exigiu uma correção de caminho no PoC (`RaizPdfs` agora procura a pasta `pdfs` subindo as pastas), pois os binários ficam em pasta mais funda.

## A6. Wrappers PDFium e licenças (consulta ao NuGet em 2026-12-07)

Dados da API `api.nuget.org` e dos `.nuspec` baixados no cache da PoC. Nada instalado no produto.

| Pacote | Última versão (data) | Licença (nuspec) | Binário PDFium embutido | Observações |
|---|---|---|---|---|
| **Docnet.Core** | 2.6.0 (04/09/2023); 2.7.0-alpha.1 (27/09/2023) | MIT | **110.0.5445 (cópia 2022/2023)**, win-x64/x86, linux, osx | **Sem versão nova há 3 anos.** API de alto nível (`GetText`). Sem win-arm64. O `LICENSE` embutido traz o texto BSD-3 do PDFium e o Apache-2.0. |
| **PDFiumCore** (Dtronix) | **157.0.8100 (15/10/2026)** | Apache-2.0 | traz `bblanchon.PDFium.Win32/Linux/macOS` **157.0.8100** como dependência exata (`pdfium.dll` 157.0.8100, copyright 2026) | Ligação P/Invoke de baixo nível (.NET Standard 2.1; alvos net5, 6, 8). Número da versão = versão do PDFium. Última publicação há ~7 semanas e **já está atrás** do binário (160). README: Linux/OSX/Win x64 e x86; **ARM "a investigar"**. É preciso escrever o código de uso (o PoC levou ~60 linhas). |
| **bblanchon.PDFium.Win32** | **160.0.8193 (30/11/2026)** (builds semanais) | Apache-2.0 (nuspec) | PDFium **160**; inclui **win-x64, win-x86 e win-arm64** | Só o binário e os cabeçalhos. **O pacote não contém arquivo de licença**; as licenças de terceiros do PDFium não vêm junto: para distribuir, é preciso reunir os avisos (conferência jurídica no G4). |
| PDFtoImage | 5.4.0 (16/08/2026); 6.0.0-preview.2 (26/10/2026) | MIT | via PDFiumCore/bblanchon (dependências não conferidas por mim) | **Só renderiza PDF para imagem**, não extrai texto. Pode interessar ao plano B de leitor (PoC-1), não à extração. |
| Pdfium.Net.SDK | 5.1.6 (01/12/2026) | **Comercial** (nuspec sem expressão SPDX; aponta para página de licença que **não consultei**) | PDFium | Pago; fora de cogitação sem decisão do gestor. |
| PDFiumViewer | 2.13.0 (nov/2017) | Apache-2.0 | antigo | Abandonado. |
| PdfPig | 0.1.16 estável (22/08/2026); builds alfa 0.1.17 desde 29/11/2026 | Apache-2.0 | nenhum (100% .NET) | Segue 0.x. |

**Correção ao relatório original:** a tabela da seção 4 chamou o PDFium de "BSD-3-Clause". O `LICENSE` do Docnet embute o texto BSD do PDFium **e** o Apache-2.0, e os pacotes bblanchon e PDFiumCore declaram **Apache-2.0**. A licença do PDFium upstream no código atual **não foi verificada** (a página do repositório da bblanchon não a cita). Em qualquer caso é permissiva; confirmar o texto e os avisos de terceiros no G4.

## A7. O que foi executado e o que apenas se recomenda

| Executado | Apenas recomendação / não feito |
|---|---|
| Extração dos 16 PDFs nas 4 configurações, 3 rodadas cada, em processo-filho | Escolha final do wrapper (decisão do gestor no G4) |
| Comparação com xpdf (terceiro motor), vocabulário, bigramas, hifenização | Desempenho de busca com ranking (bm25) e destaque na tela |
| Índice FTS5 único (16 livros), tamanho, tempo, 384 + 135 consultas, verificação página a página | Filtro de cabeçalhos/rodapés e normalização de espaçamento de letras (descritos, **não implementados**) |
| Validação do PDFiumCore 157 nas verificações sintéticas antigas; teste com binário 160 em 3 livros | Windows ARM64 (há binário no pacote bblanchon, **não testado**; PDFiumCore não declara suporte) |
| Consulta ao NuGet (versões, datas, licenças, binário embutido) | `net10.0`, cancelamento (RNF-006), isolamento em processo separado, PDFs de GB |
| Perfil de memória por pico do processo (3 rodadas) | Auditoria de segurança/CVE do PDFium 110 (afirmo só que é de 2023 e que o PDFium recebe correções frequentes; **não verifiquei CVEs específicas**) |

## A8. Recomendação atualizada (biblioteca de extração)

1. **Extrator principal: PDFium.** Na amostra real ele continuou melhor em tudo que importa para a busca (recuperação, hifenização, velocidade ~2,5 a 5 vezes a do PdfPig layout, menos de metade da RAM), confirmado contra um motor independente. **Não use `page.Text` do PdfPig.**
2. **Wrapper: não recomendo manter `Docnet.Core 2.6.0` como dependência de produto** (binário PDFium 110 de 2023, pacote parado, sem arm64). **Recomendo avaliar `PDFiumCore` + `bblanchon.PDFium.Win32` (versão atual, fixada por nós)**: Apache-2.0, binário de 2026, política de atualizar o binário a cada ciclo, com a camada fina de extração escrita por nós. Custo: ~60 linhas de código próprio e responsabilidade de acompanhar as versões do binário e reunir os avisos de licença. Alternativa de menor esforço (e menor segurança) é manter o Docnet. A escolha é **decisão do gestor no G4**; esta recomendação não aprova nenhuma dependência.
3. **Não misturar Docnet.Core e bblanchon no mesmo executável** (colisão de `pdfium.dll`).
4. **PdfPig em modo layout atrás de `IExtratorTexto`** como alternativa 100% .NET e plano B se o nativo falhar (sem ARM64 ou queda nativa). Custa 2,5x o tempo e o dobro de RAM, mas deu resultados de busca próximos (369 x 378 de 384).
5. **Normalização de indexação (obrigatória):** remover U+FFFE/U+00AD *antes* de `Normalize`, converter ligaduras, juntar hifenização, mapear U+0091-0094 para aspas, colapsar espaços (já feito no PoC, exceto o mapeamento C1). **Recomendado para o G4:** (a) colar letras espaçadas de títulos em caixa alta (sequências de letras isoladas separadas por espaço); (b) detectar e excluir do índice linhas de cabeçalho/rodapé que se repetem em mais de ~25% das páginas e o número impresso da página; (c) guardar o texto bruto para reindexar.
6. **Guardar o texto extraído**, pois mudar de extrator ou normalização exige reindexar; com 8,2 MB para 16 livros, o custo de guardar é baixo.

## A9. Riscos (acrescentados / atualizados)

| Risco | Impacto | Mitigação |
|---|---|---|
| Amostra homogênea: 16 livros de coluna única, nativos digitais, de 3 geradores (UPDF, calibre, Distiller) | Conclusão de qualidade não vale para escaneados, OCR, duas colunas reais, notas de rodapé, tabelas, LaTeX, InDesign | Ampliar a amostra D-05 antes do G4; manter o OCR como pós-MVP, com aviso de "sem camada de texto" |
| Letras espaçadas e capitulares viram buscas que falham (títulos, "D’Artagnan") | Termo de título não achado | Normalização do item A8.5; busca por prefixo; aceitar o ruído de cabeçalho como filtro |
| Cabeçalhos/rodapés repetidos poluem a busca por frase e o contador de resultados | UI mostra centenas de páginas "iguais" | Filtro A8.5(b); ranking bm25 |
| Binário PDFium 110 (Docnet) desatualizado | Vulnerabilidade em arquivo hostil | Trocar de wrapper/binário; processo separado |
| PDFiumCore atrasado em relação ao binário (157 x 160) e mantido por uma pessoa | Dependência parada | Fixar o binário bblanchon direto (testado compatível em 3 livros); manter PdfPig como plano B |
| `pdfium.dll` duplicado (Docnet x bblanchon) | Binário errado carregado sem erro | Um único wrapper por executável; checar tamanho/versão do DLL no teste de build |
| Falta de arquivo de licença no pacote bblanchon | Avisos de terceiros não distribuídos | Reunir `LICENSE` do PDFium e terceiros no instalador; revisão jurídica no G4 |
| Número impresso da página diferente do índice físico (ex.: "62" na página 67) | Usuário vê numeração diferente da do livro | Documentar; mapear rótulos de página no G4 |
| Medições de tempo em máquina sem CPU registrada, 3 rodadas | Números absolutos pouco confiáveis | Usar só relativos; repetir no G4 com a máquina-alvo (D-04) |

**Arquivos gerados na PoC:** `real-d05/medir.sh`, `medir-r1..3.jsonl`, `tempos.txt`, `info.jsonl`, `analise.txt`, `busca-<extrator>.txt`, `tabela.md`; código novo `src/AmostraReal.cs`, `src/core/Poc2Core.csproj`, `src/core160/Poc2Core160.csproj`, alterações em `Extracao.cs`, `IndiceFts.cs`, `Program.cs`, `Verificacoes.cs`, `Poc2.csproj`. Reprodução: `bash real-d05/medir.sh 1` e depois `Poc2.dll analise real-d05/dump pdfpig,pdfpig-layout,docnet-pdfium,pdfiumcore,xpdf xpdf` e `Poc2.dll real-busca real-d05/dump pdfiumcore xpdf real-d05/db/x.db` (o xpdf se gera com `pdftotext -enc UTF-8 -eol unix`).
