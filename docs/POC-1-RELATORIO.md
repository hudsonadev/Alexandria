# PoC-1 — PDF.js em WebView2 (WPF): relatório

**Autoria:** Demeter (frontend). **Data:** 2026-12-07. **Status:** protótipo descartável, executado; sem commit, sem git.
**Autorização:** DEC-008 (PoCs em paralelo ao G3). **Amostra D-05:** ainda não enviada; todos os PDFs abaixo foram gerados por script.

## 1. Veredito (resumo)

**PDF.js + WebView2 serve para o MVP, nos critérios testados. O plano B (PDFium) não é necessário por causa desta PoC.**
Os quatro critérios (a) a (d) passaram em execução automatizada, com mouse real injetado no navegador, em PDFs gerados com páginas de tamanhos diferentes, duas rotacionadas, CropBox/origem de MediaBox atípicos e um PDF sem texto. A prova é **forte para a mecânica** (página, coordenadas, persistência, zoom, rotação) e **fraca para PDFs reais** (não havia amostra). Recomendo repetir a verificação com a amostra D-05 antes do G4 (seção 8).

## 2. O que foi construído

Pasta: `C:\Users\H\Documents\Dev\Projetos\bibliotecaDigital\poc\poc1-pdfjs-webview2\`

| Item | Caminho | Função |
|---|---|---|
| App WPF | `PocApp\` (`MainWindow.xaml(.cs)`) | Hospeda um `WebView2`, mapeia `https://poc.local/` para a pasta da PoC (virtual host), troca mensagens com a página e grava `data\store.json`. Também contém o orquestrador de auto-teste (`--selftest`). |
| Leitor | `web\viewer.html`, `web\viewer.js` | Leitor mínimo em PDF.js: todas as páginas em rolagem, renderização preguiçosa, camada de texto, camada de destaques, zoom, giro, ir à página, restaurar posição. |
| PDFs de teste | `pdfs\*.pdf`, gerados por `tools\gen_pdfs.py` | Ver seção 5. |
| Resumo de resultados | `tools\summarize.py` | Lê `data\results-*.json`. |
| Evidências | `data\results-create.json`, `data\results-verify.json`, `data\store.json`, `data\shots\*.png` | Saída bruta da última execução. `data\webview2-profile` é cache descartável do WebView2. |

Modelo do destaque (o que foi salvo em `store.json`):
`{ id, page (número 1-based do PDF), rects: [[nx0,ny0,nx1,ny1], ...], quote, pageViewBox, pageRotate, createdWith:{scale,userRotation} }`.
Os retângulos são **normalizados em [0,1] pela caixa visível da página sem rotação (CropBox ∩ MediaBox), origem no canto superior esquerdo**. Por isso valem em qualquer zoom e em qualquer rotação (do PDF ou do usuário). A conversão usa `viewport.convertToPdfPoint` / `convertToViewportPoint` do próprio PDF.js. A posição de leitura salva é `{page, frac (fração da altura da página no topo da janela), scale, rotation}` por documento, mais `lastDoc`.

## 3. Como rodar

Pré-requisitos já presentes na máquina: SDK .NET 11.0.100 e WebView2 Runtime 158.0.4370.61. Nada foi instalado.

```
cd C:\Users\H\Documents\Dev\Projetos\bibliotecaDigital\poc\poc1-pdfjs-webview2
python -I tools\gen_pdfs.py pdfs          # (re)gera os PDFs de teste
npm install                               # só se node_modules\ não existir (pdfjs-dist 6.5.438)
cd PocApp ; dotnet build -c Release       # saída: PocApp\bin\Release\net11.0-windows\PocApp.exe
```

- **Uso manual:** executar `PocApp.exe`. Escolher o PDF na lista, selecionar texto com o mouse, clicar **Destacar** (ou tecla H com o foco no corpo da página), fechar, reabrir: destaque e posição voltam. `--data <pasta>` troca a pasta de dados.
- **Auto-teste (o que eu executei):** `PocApp.exe --selftest create` (cria destaques com mouse real injetado via DevTools Protocol, muda zoom/rotação, grava posição, sai) e depois, **em um processo novo**, `PocApp.exe --selftest verify` (lê só o `store.json`, reabre, confere). Resultados em `data\results-*.json` e capturas em `data\shots\`.

## 4. Ambiente e build (bloqueio previsto: não houve)

- `dotnet --list-sdks`: só `11.0.100`. Runtimes: NETCore.App e WindowsDesktop.App 10.0.15 e 11.0.0.
- `dotnet new wpf` + `TargetFramework net11.0-windows` **compila e roda** com 0 avisos e 0 erros. Não precisei de outro SDK. (O gestor/Hefesto devem decidir no G4 entre net10 e net11; esta PoC só prova que net11.0-windows funciona aqui. Não testei net10.0-windows.)
- WebView2 Runtime instalado: **158.0.4370.61** (chave `EdgeUpdate\Clients\{F3017226-...}` e pasta `Program Files (x86)\Microsoft\EdgeWebView`).

## 5. PDFs de teste (gerados localmente, origem: `tools\gen_pdfs.py`, sem download)

| Arquivo | Conteúdo |
|---|---|
| `texto-variado.pdf` | 6 páginas: A4, Letter, A5, A4 paisagem, A4 com `/Rotate 90`, Letter com `/Rotate 270`. Texto Helvetica com acentos (ação, coração, informação). Rótulos de página `i, ii, 1, 2, 3, 4` (para provar que usamos o número do PDF e não o rótulo). |
| `borda-cropbox.pdf` | p1: MediaBox com origem (50,50) + CropBox menor. p2: MediaBox com origem negativa (-100,-100) + `/Rotate 180`. |
| `sem-texto.pdf` | 2 páginas só com imagem (simula escaneado). |
| `quarenta-paginas.pdf` | 40 páginas A4, para navegação e última posição. |
| `corrompido.pdf`, `nao-e-pdf.pdf` | arquivo truncado e arquivo que não é PDF (tratamento de erro). |

Limitação: são PDFs "limpos" (uma fonte, uma coluna, sem fontes embutidas, sem anotações). Não representam livros reais.

## 6. Resultados por critério

Legenda de evidência: **[EXEC]** executei e há registro em `data\`; **[VISUAL]** conferi em captura de tela; **[NÃO TESTADO]**.

### (a) Selecionar texto — PASSOU

- [EXEC] 11 seleções por **arrastar do mouse real** (eventos confiáveis `Input.dispatchMouseEvent` via DevTools do WebView2, não `Range` programático) em: A4, Letter, A5, paisagem, `/Rotate 90`, `/Rotate 270`, zoom 2.0, rotação do usuário 90 com zoom 0.8, página com CropBox, página com origem negativa e `/Rotate 180`, página 27 de 40. **Em todas o texto selecionado foi idêntico ao esperado** (inclusive "informação" com acentos). Em páginas rotacionadas arrastei na direção de leitura do texto.
- [EXEC] Um destaque foi criado pelo **botão Destacar** (clique real injetado, a seleção sobrevive ao clique).
- [EXEC] `sem-texto.pdf`: contagem de texto = 0 caracteres nas 2 páginas, portanto "sem camada de texto" é detectável (base para RF-027); a tentativa de selecionar não acha nada e o app não quebra.
- Seleção atravessando 2 páginas (DOM, em zoom normal): gerou um destaque por página (3 retângulos na p1, 2 na p2). [EXEC] O trecho da p2 inclui só o que foi selecionado. [NÃO TESTADO] com páginas intermediárias ainda não renderizadas (ver limitações).

### (b) Devolver número da página do PDF e posição — PASSOU

- [EXEC] Cada destaque guarda `page` = índice 1-based do PDF. Na `texto-variado.pdf` o destaque da 5ª página foi salvo como 5, embora o rótulo dela seja "3": o número do PDF é o que é gravado, como exige o critério de aceite 4.
- [EXEC] **Verificação independente da posição.** Para cada destaque criado com mouse, calculei onde o trecho deveria estar usando **o conteúdo do PDF** (`getTextContent`: matriz do item + largura dos caracteres medida com Arial, que é métrica-compatível com Helvetica) e comparei com (1) os retângulos salvos e (2) os elementos realmente desenhados na tela, reconvertidos para o espaço do PDF. Resultado: **todas as conferências aprovaram: 11 destaques feitos com mouse, 21 conferências no total** (10 na sessão de criação, 11 após reabrir em processo novo). Erro horizontal: IoU do intervalo em x entre 0,986 e 0,999. Erro vertical: centro a 0,3 a 1,4 pt do esperado (altura do retângulo 16 pt para fonte de 14 pt, ou seja, é a caixa da linha, não o contorno do glifo).
- [EXEC] **Zoom e rotação:** com os destaques já criados, varri rotação do usuário {0,90,180,270} x zoom {0,6; 1,0; 1,7}: **8/8 corretos em todas as 12 combinações**. Isso inclui páginas com `/Rotate` próprio somado à rotação do usuário.
- Observação honesta: o item (2) e o item (1) usam a mesma conversão do PDF.js na volta, mas o valor esperado vem de outra fonte (conteúdo do PDF), e as capturas confirmam visualmente.

### (c) Salvar o destaque e redesenhá-lo após fechar e reabrir — PASSOU

- [EXEC] Fluxo: processo 1 (`--selftest create`) cria destaques e **encerra o app**; processo 2 (`--selftest verify`), novo, sem memória do anterior, lê apenas `data\store.json`. 11/11 destaques conferidos de novo (item b), nos 3 PDFs com texto, incluindo `/Rotate 90`, `/Rotate 270`, `/Rotate 180` com origem negativa e CropBox.
- [VISUAL] Capturas `data\shots\verify-texto-variado-hl4.png` (p5, `/Rotate 90`: "cachorro preguicoso" coberto pelo marcador), `verify-texto-variado-hl5.png` (p6, `/Rotate 270`: "alvo6"), `verify-borda-hl1.png` (p2 de ponta-cabeça: "ZEBRA2"). O marcador cobre as palavras certas. As demais estão em `data\shots\`.
- [EXEC] O destaque é recriado a partir do dado salvo, não de captura de tela; se o PDF mudar de tamanho de janela ou zoom, continua válido (normalizado).

### (d) Navegar até uma página e restaurar a última posição de leitura — PASSOU

- [EXEC] Ir à página N (campo numérico, setas e API) funcionou em PDF de 40 páginas e de 6.
- [EXEC] Posição salva e restaurada em novo processo: quarenta-paginas p27 a 29,99% da altura, salva `{page:27, frac:0.29990...}`, restaurada **idêntica** (`{page:27, frac:0.29990..., scale:1.25}`); o app reabriu sozinho no último documento. `texto-variado`: salvo p4 a 50,04% com zoom 1,5, restaurado igual.
- [VISUAL] `data\shots\verify-quarenta-restaurado.png`.

### Tratamento de erro (RF-027, extra) — PASSOU parcialmente

- [EXEC] `corrompido.pdf` e `nao-e-pdf.pdf`: `getDocument` rejeita com `InvalidPDFException`; o app não cai e abre o PDF bom em seguida.
- [NÃO TESTADO] PDF protegido por senha (não consegui gerar um sem dependência nova; PDF.js tem `PasswordException` e callback `onPassword`, não exercitei).

## 7. Limitações e armadilhas encontradas

1. **Variáveis CSS obrigatórias para páginas rotacionadas (bug real que encontrei).** Sem `--scale-round-x/-y` (definidas por `.pdfViewer .page` no viewer oficial), a camada de texto de páginas com rotação 90/270 sai **deslocada** (a 1ª rodada mostrou destaque fora do texto, e só aí as 3 verificações falharam). Corrigido no protótipo ao definir `--total-scale-factor`, `--scale-factor`, `--scale-round-x`, `--scale-round-y` em cada página. Moral: se não usarmos o `pdf_viewer` oficial inteiro, quem monta a camada de texto precisa replicar esse CSS. É o tipo de erro silencioso; precisa de teste automatizado de regressão com página rotacionada.
2. **Texto fora da página/CropBox não existe na camada de texto.** O PDF.js descarta o que fica fora da área visível (apareceu quando meu PDF de teste tinha linhas além da borda do A5). Para PDFs reais com texto cortado, o conteúdo "invisível" não é selecionável nem extraído por este caminho. Coerente com o que o leitor mostra, mas diverge de extratores que leem tudo (relevante para a PoC-2).
3. **A "citação" (`quote`) vem da camada de texto, não é fiel ao fluxo do PDF.** Junto os trechos de spans com um espaço; ligaturas, hifenização de fim de linha e colunas múltiplas não foram testadas. Se a citação for usada em RAG/exportação, o texto autoritativo deve vir da extração por página (PoC-2), com o destaque guardando só página + retângulos + um recorte para reconciliação.
4. **Retângulos são caixas de linha por span,** não contornos de glifo: ~16 pt de altura para fonte de 14 pt e viés vertical de ~1,2 pt. Visualmente aceitável. Para um acabamento melhor seria preciso mesclar retângulos da mesma linha (não fiz).
5. **Seleção entre páginas depende de a camada de texto da página existir.** Renderizo preguiçosamente (IntersectionObserver com margem 300 px). Páginas intermediárias fora da área já renderizada não têm texto no DOM, então uma seleção longa (por exemplo, arrastar da p1 até a p30) **perderia as páginas do meio**. Não testei esse caso; precisaria de decisão de produto (limitar a seleção a poucas páginas, ou renderizar camadas de texto sem canvas sob demanda).
6. **Rotação/zoom do usuário reconstroem todas as páginas** e reposicionam pelo par `(page, frac)`. Funcionou, mas o cálculo "página atual" usa a primeira página com algum pixel visível, então o indicador mostrou 4 enquanto a vista estava quase toda na 5 em uma captura. Regra de página atual (a de maior área visível) precisa ser definida na implementação real.
7. **Escala:** carrego `getPage` de todas as páginas na abertura para saber os tamanhos. Para 40 páginas é instantâneo; para livros de centenas ou milhares de páginas pode ser lento e usar muita memória. Não medi (sem amostra real, D-03 pendente).
8. **Pixel/DPI:** testei em uma só tela (Windows 10 19045, fator de escala do sistema ~1,23 pelas capturas). O código normaliza pela razão entre o tamanho do viewport e o do elemento, mas não validei em 100%/150%/200% nem em dois monitores.
9. **Destaques sobre texto em PDFs com anotações próprias** (links, destaques existentes no arquivo, formulários): não tratados (a PoC renderiza com `AnnotationMode.ENABLE` padrão, sem camada de anotações própria).

## 8. O que NÃO foi testado (honestidade)

- **Nenhuma interação humana manual** na janela WPF. Os cliques e arrastos foram injetados via DevTools Protocol no WebView2 (eventos confiáveis do navegador, o que exercita o mecanismo real de seleção), mas não houve alguém usando mouse, teclado e janela de verdade. Recomendo uns 10 minutos de teste manual do gestor com `PocApp.exe`.
- PDFs reais (sem amostra D-05): sem livros escaneados com OCR, fontes embutidas e CID/CJK, PDFs de dezenas de MB, múltiplas colunas, texto vertical, PDF com `UserUnit`, PDF criptografado.
- Seleção por teclado, toque, tecla H real (injetada só o clique no botão), leitores de tela/acessibilidade.
- Desempenho e memória (nenhuma meta quantitativa foi medida).
- Cenário "PDF editado depois que o destaque foi salvo" (o destaque guarda `page` e retângulos; se o arquivo mudar, não há verificação de hash nesta PoC. No app real o PDF é copiado e identificado por hash, D-01/D-02).
- net10.0-windows, Windows 11, outras versões do WebView2.

## 9. Dependências, versões e licenças (verificadas nos arquivos instalados)

| Componente | Versão | Licença (onde confirmei) | Uso |
|---|---|---|---|
| **pdfjs-dist** (npm) | 6.5.438 | **Apache-2.0** (`package.json` e arquivo `LICENSE` com texto Apache 2.0) | Leitor PDF. Requer Node >=22.13 só para instalar/ferramentas; no app é só JS estático. |
| **Microsoft.Web.WebView2** (NuGet) | 1.0.4370.26 | Arquivo `LICENSE.txt` do pacote (`license type="file"`): texto estilo **BSD de 3 cláusulas da Microsoft** (redistribuição permitida mantendo o aviso). Há também `NOTICE.txt`. | SDK/controle WPF do WebView2. |
| **WebView2 Runtime** (Evergreen) | 158.0.4370.61 (instalado na máquina) | Redistribuível da Microsoft, sob termos de licença do runtime Edge WebView2 (não é código-fonte aberto). **Não li o EULA do runtime**; confirmar no G4 se o instalador do app vai embarcar ou exigir o runtime. | Motor de renderização. |
| **.NET SDK / Desktop Runtime** | 11.0.100 / 11.0.0 (instalados) | MIT (padrão do .NET; não abri o arquivo de licença do SDK). | Build e execução. |
| Dados dentro do `pdfjs-dist` que seriam distribuídos | | Verificados pelos arquivos `LICENSE*` do pacote: fontes padrão Foxit (BSD, PDFium), **Liberation (acordo Red Hat, licença GPL com exceção de incorporação em documentos; revisar o texto no G4, é a de maior atenção)**; CMaps (BSD, Adobe); perfis ICC (CC0); WASM: OpenJPEG (BSD 2), JBIG2 (BSD, PDFium), QCMS (MIT, Mozilla), QuickJS (MIT). | Renderização de fontes e imagens. |
| `@napi-rs/canvas` 1.2.1 | | MIT (`package.json`) | **Dependência opcional do pdfjs-dist instalada automaticamente pelo npm; só serve ao Node. Não é usada nem deve ser distribuída com o app.** |

Python 3.15.2 foi usado só como script local de geração de PDFs (sem pacotes). Nenhuma dependência além das listadas foi adicionada. **Nada foi enviado para fora da máquina**, apenas downloads de pacotes (npm: pdfjs-dist; NuGet: Microsoft.Web.WebView2).

## 10. Riscos e recomendações

| # | Risco | Impacto | Recomendação |
|---|---|---|---|
| R1 | Resultado baseado em PDFs sintéticos | Pode haver surpresas em livros reais (colunas, ligaturas, fontes sem mapeamento Unicode) | Repetir `--selftest` com a amostra D-05 e, para cada PDF real, selecionar pelo menos 3 trechos; manter o verificador independente de posição |
| R2 | CSS/estrutura da camada de texto de páginas rotacionadas (limitação 1) | Destaques deslocados em PDFs rotacionados, silenciosamente | Teste automatizado de regressão com página rotacionada (já existe aqui, reaproveitar); considerar usar `PDFViewer`/`PDFPageView` oficiais do `pdf_viewer.mjs` em vez de montar camadas à mão |
| R3 | Escala (milhares de páginas) | Abertura lenta, memória | Não chamar `getPage` em todas; usar tamanho da 1ª página + atualização preguiçosa, ou `PDFViewer` oficial |
| R4 | Seleção longa entre páginas (limitação 5) | Destaque incompleto | Decisão de produto: 1 destaque por página, limite de páginas por seleção |
| R5 | Extração (PoC-2) e destaque (PoC-1) usam textos diferentes | Citação do destaque diferente do texto indexado | Guardar página+retângulos; tratar `quote` como informativo; reconciliar na busca |
| R6 | Runtime WebView2 (instalação, atualização Evergreen) e licença do runtime | Instalação do app em outras máquinas; D-04 | Documentar o pré-requisito e a decisão de bootstrapper no G4 |
| R7 | `net11.0-windows` roda aqui, mas o G4 deve fixar o TFM suportado | Compatibilidade de build | Hefesto/Shaka decidem; esta PoC não testou net10 |
| R8 | Camada de comunicação C#/JS sem contrato definido | Retrabalho em E3/E4 | Contrato de mensagens (ex.: `persist`, `init`) em PoC é só rascunho; Hefesto e Newt definem a API real; Demeter não altera contratos unilateralmente |

## 11. Impacto no planejamento

- **E3/E4 podem seguir com PDF.js + WebView2.** Sem necessidade de replanejar para PDFium, **desde que** R1 (amostra real) e R2 (teste de regressão em rotação) sejam cumpridos. Recomendo que o G4 inclua o modelo de destaque normalizado da seção 2 (página 1-based do PDF, retângulos normalizados na caixa visível sem rotação, `quote` informativo).
- PoC-1 não fecha: D-03/D-05, desempenho com PDFs grandes e teste manual humano.

---

## Adendo: amostra real D-05, 2026-12-07

**Autoria:** Demeter. **Autorização:** DEC-008. **Escopo:** repetir a PoC-1 nos 16 PDFs de `livros\` (somente leitura: hash SHA-256 dos 16 arquivos conferido antes e depois, idêntico; nada copiado nem enviado para fora). Tudo abaixo foi **executado** em máquina local, salvo onde marcado "só recomenda".

### A. O que foi executado vs. só recomendado

| Item | Situação |
|---|---|
| Abrir os 16 PDFs, medir tempos por fase (getDocument, getPage 1, getPage 2..N, layout, até o 1º texto renderizado) | EXECUTADO (16/16). Duas coletas: sequencial (1 processo, 16 livros) e **isolada (1 processo novo por livro, cold start)**; a tabela usa a isolada. |
| Contagem de caracteres da camada de texto por livro, páginas sem texto, caracteres inválidos (U+FFFD, área privada, controle), razão de letras | EXECUTADO (16/16) |
| Seleção por arrastar do **mouse real** (CDP) + destaque em 3 páginas por livro (início, meio, fim) | EXECUTADO: 48 seleções |
| Verificação **independente** da posição: esperado vem do item do PDF (`getTextContent`: matriz + largura), comparado aos retângulos salvos e aos elementos desenhados | EXECUTADO: nesta rodada a largura vem do próprio PDF.js (não mais Arial como na PoC original, que só valia para Helvetica) |
| Rotação do usuário (90) e zoom 1,7 com relayout de todas as páginas, reconferindo os 3 destaques | EXECUTADO (16/16) |
| Salvar, **fechar o app**, processo novo, reabrir, reconferir destaques e restaurar posição | EXECUTADO (16/16) |
| Tamanhos de página, `/Rotate`, `UserUnit`, origem da caixa visível | EXECUTADO (16/16) |
| Seleção cruzando páginas (adjacente e a 8 páginas) | EXECUTADO (16/16 cada), sem persistir destaque |
| Memória do WebView2 (soma de Private Bytes dos 5 processos do WebView2, mais o do app) | EXECUTADO, ver B e C |
| Impacto de carregar todas as páginas na abertura vs. só a 1ª | EXECUTADO (medição); renderização sob demanda **de páginas** é só recomendação, ver C |
| Fonte Bahnschrift SemiCondensed no WPF | EXECUTADO, ver E |
| Teste manual por pessoa, PDF com senha, texto vertical/rotacionado, escaneado, várias colunas | NÃO EXECUTADO (ver F) |

Arquivos novos (só dentro da PoC): `PocApp\MainWindow.xaml.cs` (modos `real-create`, `real-verify`, `real-probe`, `real-debug`, `font`; parâmetros `--books <pasta>` e `--only <trecho do nome>`), `web\viewer.js` (instrumentação de tempos, `verifyReal`, `crossCapture` etc.), `tools\summarize_real.py`, `tools\summarize_iso.py`. Resultados: `data-real\results-real-*.json` e `results-font.json` (execução completa), `data-real\shots\real-verify-*.png` (uma captura por livro) e `font-bahnschrift.png`, `data-iso\<n>\` (uma execução por livro), `archive-first-run\` (1ª rodada, ver D3). Uso: `PocApp.exe --selftest real-create --books <livros> --data <pasta>`, depois `--selftest real-verify` (processo novo) e `--selftest real-probe`.

### B. Tabela por livro

Tempos em ms, execução isolada (cold start, janela 1100x900, escala ajustada à largura). "1º texto" = da chamada de abertura até a primeira camada de texto pronta. Memória em MB (soma de Private Bytes dos processos do WebView2, medida após abrir / ao fim do livro); "Rend." = maior processo renderer ao fim. Linha de base do viewer sem documento: **~170 MB** (5 processos) + ~57 MB do app WPF.

| Livro | Pág. | Tamanho (pt) | Caracteres | Pág. sem texto (<30 car.) | getPage 2..N | Layout | 1º texto | Mem. abrir / fim | Rend. |
|---|---|---|---|---|---|---|---|---|---|
| 1984 | 346 | 420x595 | 591.844 | 2 (5) | 38 | 4 | 350 | 374 / 584 | 156 |
| a-republica | 525 | 420x595 | 670.274 | 2 (3) | 67 | 6 | 341 | 326 / 505 | 150 |
| alice-pais-das-maravilhas | 322 | 420x595 | 160.993 | 2 (3) | 45 | 8 | 351 | 327 / 441 | 136 |
| Da-Terra-a-Lua | 241 | 411x564 | 418.044 | 0 (3) | 39 | 8 | 272 | 309 / 566 | 113 |
| DomCasmurro | 301 | 612x792 | 369.322 | 1 (2) | 33 | 3 | 193 | 297 / 522 | 162 |
| frankenstein | 264 | 420x595 | 446.016 | 3 (3) | 39 | 5 | 430 | 320 / 456 | 127 |
| ilha-misteriosa | 132 | 420x595 | 59.894 | 2 (5) | 13 | 2 | 249 | 318 / 448 | 107 |
| memorias-do-subsolo | 152 | 420x595 | 249.951 | 4 (5) | 25 | 6 | 413 | 318 / 404 | 116 |
| O-Guia-Do-mochileiro | 943 | 595x842 | 1.540.345 | 6 (9) | 127 | 13 | 548 | 340 / 539 | 197 |
| O-Meu-Pe-De-Laranja-Lima | 213 | 612x792 | 251.782 | 2 (29) | 21 | 3 | 161 | 280 / 629 | 146 |
| O-Pequeno-Principe | 231 | 419x595 | 100.167 | 2 (4) | 33 | 9 | 475 | 328 / 535 | 128 |
| odisseia | 969 | 420x595 | 597.378 | 2 (2) | 104 | 9 | 369 | 325 / 508 | 169 |
| os-irmaos-karamazov | 1214 | 420x595 | 2.146.229 | 9 (9) | 172 | 12 | 494 | 354 / 592 | 233 |
| os-tres-mosqueteiros | 90 | 420x595 | 45.472 | 2 (2) | 7 | 2 | 237 | 310 / 458 | 109 |
| viagem_ao_centro_da_terra | 169 | 612x792 | 369.830 | 0 (0) | 18 | 2 | 163 | 268 / 405 | 104 |
| Vinte-Mil-Leguas-Submarinas | 216 | 411x564 | 393.892 | 0 (0) | 22 | 3 | 174 | 316 / 512 | 101 |

Resultados funcionais (iguais nas duas coletas completas; 16 livros, 3 páginas cada; páginas usadas: 1ª página com 200+ caracteres a partir do início, a mais próxima do meio, a última com texto):

| Critério | Resultado |
|---|---|
| (a) Seleção por mouse real | **48/48** com texto selecionado idêntico ao do item do PDF (acentos, "ÇÃO", etc.) na rodada final |
| (b) Página do PDF + posição | **48/48** corretos na sessão de criação; xIoU 0,982 a 1,000; erro vertical do centro 0,8 a 1,9 pt (mesma ordem de grandeza da PoC original: o retângulo é a caixa da linha, não o glifo). `page` é o índice 1-based do PDF; a captura de `O-Pequeno-Principe` mostra a página 116 do PDF impressa como "113" (confirma que o rótulo impresso diverge do índice) |
| Rotação do usuário 90 e zoom 1,7 (relayout completo) | **48/48** e **48/48** |
| (c) Salvar, fechar, reabrir (processo novo) e redesenhar | **48/48** reconferidos; 3 elementos `.hl` desenhados por livro; conferido visualmente em 16 capturas |
| (d) Restaurar posição | **16/16** idêntica (página, fração da altura e zoom) |
| Livro sem texto | **Nenhum dos 16**: todos têm camada de texto (45 mil a 2,1 milhão de caracteres), 0 caracteres inválidos, razão de letras 0,77 a 0,81. Detecção de "sem texto" continua funcionando (PoC original, `sem-texto.pdf`), mas **não foi exercitada em livro real**. Há páginas isoladas sem texto (capas, ilustrações, 0 a 9 por livro; `O-Meu-Pe-De-Laranja-Lima` tem 29 páginas com menos de 30 caracteres) |
| Tamanhos e rotação | 5 tamanhos, **um por livro**: 420x595 (A5 aprox., 9 livros), 411x564 (2), 612x792 Letter (3), 595x842 A4 (1), 419x595 (1). **Nenhuma página com `/Rotate`, `UserUnit` diferente de 1 ou origem de caixa diferente de zero.** A cobertura de rotação/CropBox da PoC original (sintética) segue sendo a única para esses casos |
| Seleção cruzando páginas | Adjacente (meio e meio+1): **16/16** gerou retângulos nas 2 páginas. A 8 páginas de distância: **16/16 só gerou retângulos na 1ª e na última; as 7 páginas do meio saíram sem camada de texto**, ou seja, o destaque perderia o miolo (limitação 5 e R4 confirmadas em livro real) |
| Verificação após reabrir | 16/16 abriram sem erro, 0 exceções |

### C. Carga na abertura e memória (resposta à pergunta de escala)

**Carga de todas as páginas na abertura.** O viewer chama `getPage` de todas as páginas. Medido: `getPage(2..N)` custa **7 ms (90 pág.) a 172 ms (1214 pág.)**, cerca de 0,14 ms por página; o layout das N divisões custa 2 a 13 ms; o heap JS da lista de páginas cresce ~1 MB para 1214 páginas. O tempo até o primeiro texto visível foi **160 a 550 ms** (cold start), dominado por `getDocument` (60 a 300 ms, com oscilação de 60 a 100 ms entre coletas para o mesmo livro) e pela renderização da primeira página. A abertura "preguiçosa" (só getDocument + página 1) levou 55 a 121 ms; ou seja, a carga completa custa até ~0,2 s a mais em 1200 páginas. **Conclusão medida: nesta amostra (até 1214 páginas, até 7,5 MB) não precisa de carga sob demanda de páginas.** Extrapolação (não medida): ~1,5 s para 10 mil páginas; se o produto tiver de aceitar PDFs desse porte, passar a usar o tamanho da 1ª página e atualizar de forma preguiçosa (R3), mas isso é só recomendação. A **renderização** (canvas + camada de texto) já é sob demanda (IntersectionObserver) e assim continua; ela é que sustenta a memória.

**Memória do WebView2** (Private Bytes somados; os valores incluem memória compartilhada contada por processo, então são indicativos): viewer sem documento ~170 MB; ao abrir o livro 270 a 375 MB; ao fim do roteiro (3 seleções com páginas renderizadas, rotação e zoom com relayout) **400 a 630 MB**; maior processo renderer 100 a 233 MB (233 MB no livro de 1214 páginas; 101 a 160 MB nos de até 350 páginas). A memória cresce pouco com o número de páginas e mais com o que foi renderizado. Alerta: com muitas páginas renderizadas após rolar muito, não há descarte de canvas das páginas já vistas (decisão do produto: descartar canvases fora da janela). Não medi leitura contínua longa.

### D. Achados novos

1. **Bug meu na PoC original, corrigido:** no PDF.js 6.x `PDFDocumentProxy` não tem `destroy()` (fica no `LoadingTask`); minha chamada `pdf.destroy()` estava dentro de `try/catch` e **falhava em silêncio, então o documento anterior nunca era liberado**. Na 1ª rodada desta amostra a memória subiu de 377 para 1391 MB ao abrir 16 livros em sequência (guardada em `archive-first-run\`). Corrigido guardando o `loadTask` e chamando `loadTask.destroy()`. Depois da correção a memória não cresce de forma monótona (a recuperação do WebView2 não é imediata: 190 a 350 MB logo após destruir). **Lição para E3/E4:** liberar documento via `loadingTask.destroy()` e testar vazamento abrindo muitos PDFs em sequência.
2. **Uma seleção parcial não reproduzida:** na 1ª rodada (com o vazamento ativo), em `O-Pequeno-Principe` p.3 o mouse selecionou só "SOBR" de "SOBRE ESTA EDIÇÃO" e o destaque saiu pela metade (xIoU 0,27; o verificador pegou). **Não reproduzi:** 3 repetições manuais isoladas, a 2ª execução completa, a execução isolada e a verificação após reabrir deram 3/3. Hipótese não confirmada: corrida de layout com a janela sob pressão de memória. Mantenho como risco baixo e o verificador independente como teste de regressão.
3. **Texto não horizontal existe em livros reais:** itens com matriz rotacionada/inclinada: `os-irmaos-karamazov` 1940, `frankenstein` 127, `1984` 75, `memorias-do-subsolo` 60, `a-republica` 2. **Meu teste só selecionou linhas horizontais** (descarta esses itens); portanto selecionar/destacar texto inclinado ou vertical **não foi coberto** em PDF real.
4. **Fonte da camada de texto:** o PDF.js usou `sans-serif` como fonte da camada (o texto é invisível sobre o canvas); mesmo assim a posição passou nos 48 casos graças ao `scale-x` por item. Não é problema para o destaque.
5. **Artefato de medição:** um valor de duração de `frankenstein` (campo `ms`) saiu incoerente (4,3 milhões de ms) numa das coletas isoladas, embora a abertura tenha sido normal (867 ms); tratei como artefato de medição e não usei esse campo.
6. A extração de texto de todas as páginas (`textStats`) levou de 0,1 s (90 pág.) a 2,8 s (943 a 1214 pág.; até 2,1 milhões de caracteres) na execução isolada; relevante para a PoC-2 (a indexação será mais rápida em worker/Python, mas a ordem de grandeza é pequena).

### E. Fonte Bahnschrift SemiCondensed no WPF (item pendente) — **PASSOU**

Teste no próprio PocApp (modo `--selftest font`, Windows 10 19045, `C:\Windows\Fonts\bahnschrift.ttf` presente), texto "Biblioteca ALEXANDRIA 0123456789 mmmWWW" a 28 px, largura medida com `FormattedText` e captura em `data-real\shots\font-bahnschrift.png`:

| FontFamily | Largura (DIP) | Resolvida |
|---|---|---|
| Segoe UI (referência) | 608,1 | Segoe UI |
| `Bahnschrift` | 601,2 | Bahnschrift, Regular |
| **`Bahnschrift SemiCondensed`** | **515,5** (85,7% da normal) | Bahnschrift, face SemiCondensed |
| `Bahnschrift` + `FontStretch="SemiCondensed"` | 515,5 | idem |
| `Bahnschrift Condensed` | 429,8 | Bahnschrift, Condensed |
| família inexistente | 608,1 | cai em Segoe UI |

`FontFamily="Bahnschrift SemiCondensed"` **renderiza a largura semi-condensada** (também via `XamlReader`, mesma largura 515,5), e a captura confirma visualmente. Equivalente funcional: `FontFamily="Bahnschrift" FontStretch="SemiCondensed"`. Ressalvas: testei só em Windows 10 com a fonte do sistema; se a família não existir (outra máquina/Windows N sem a fonte), o WPF cai em silêncio para Segoe UI, então o design deve prever esse fallback. A licença da fonte não foi avaliada (é componente do Windows, não será embarcada).

### F. O que continua NÃO testado

Teste manual por pessoa na janela WPF; PDF protegido por senha; livro escaneado/sem texto real; páginas com `/Rotate`, `UserUnit`, CropBox em PDF real (não apareceram na amostra); texto vertical/inclinado selecionado; várias colunas, ligaturas e hifenização na `quote`; leitura contínua longa e descarte de canvas; PDFs maiores que 7,5 MB / 1214 páginas; 100/150/200% de escala e dois monitores (a máquina tem ~125%); net10.0-windows. Os livros são prosa em coluna única, A5/Letter/A4, de qualidade parecida (pipeline de e-book), ou seja, **a amostra é homogênea**: representa bem "romance em PDF", mal "livro técnico/escaneado".

### G. Veredito atualizado

**PDF.js + WebView2 continua aprovado para o MVP, agora com evidência em PDFs reais.** Seleção, página do PDF, retângulos, rotação/zoom, salvar e redesenhar após reabrir e restaurar posição passaram em **16/16 livros** (48/48 em cada critério por destaque; uma seleção parcial isolada na rodada que tinha o vazamento, não reproduzida). Plano B (PDFium) segue desnecessário. A carga de todas as páginas na abertura **não é problema** até 1214 páginas (custo de até ~0,2 s), então **renderização/carga sob demanda de páginas não é exigência do MVP**; a renderização já é sob demanda. Bahnschrift SemiCondensed funciona no WPF.

Condições para o G4: (1) `loadingTask.destroy()` e teste de vazamento em sequência; (2) decisão de produto para seleção longa entre páginas (as páginas do meio ficam sem camada de texto; limitar a poucas páginas ou gerar camada de texto sem canvas); (3) definir o orçamento de memória: ~170 MB de base mais 100 a 250 MB do renderer por livro, e descartar canvases de páginas distantes; (4) manter o verificador independente como regressão, incluindo página com `/Rotate` (cobertura só sintética) e texto inclinado; (5) uns 10 minutos de teste manual pelo gestor e, se possível, um PDF escaneado e um técnico de várias colunas na amostra.
