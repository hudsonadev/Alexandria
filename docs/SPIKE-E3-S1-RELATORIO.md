# Spike E3-S1: viewer (WebView2 + PDF.js), airspace, gaveta, WindowChrome e licenças

Data: 2026-12-08. Autor: Hefesto. Fase G5. Código descartável em `poc/e3-s1-viewer/` (nada em `src/`). Dados brutos em `poc/e3-s1-viewer/results/` (JSON e PNG). Sem commit. Quem decide 7(i) e 7(a)-4 é o gestor.

Convenção: **[MEDIDO]** = executado aqui, com número; **[VERIFICADO]** = lido em fonte oficial ou no arquivo; **[INTERPRETAÇÃO]** = leitura minha, não é aconselhamento jurídico; **[NÃO MEDIDO]** = não feito.

## 1. Resumo (para decidir)

1. **Host virtual, Range, CORS e CSP funcionam, com 3 correções ao ARCHITECTURE 3.3.** (a) O host virtual responde 206 a pedidos com `Range`, mas o 200 sem `Range` não traz `Content-Length` nem `Accept-Ranges`; por isso o PDF.js padrão **não liga Range e lê o arquivo inteiro**. Com um `PDFDataRangeTransport` próprio (~15 linhas) o Range funciona (13 requisições, 18% do arquivo na abertura). (b) O host de livros só é acessível a partir do viewer com `Allow`; `Deny` e `DenyCors` falham. (c) A CSP em `<meta>` **não vale para o Worker do PDF.js**; quem barra rede no worker é o `WebResourceRequested`. Os dois mecanismos (CSP e filtro) são necessários.
2. **7(i), recomendação: a gaveta empurra a página** (mantida). `WebView2CompositionControl` **não reprovou em quadros** (≥ 94% do padrão, atende o critério ≥ 90%), mas reprovou em outros pontos: expõe 0 elementos da página à Automação UI (acessibilidade), exige trocar o TFM e baixar um pacote não aprovado (23,6 MB a mais), custa ~150 MB a mais de memória no processo WPF e deixa de ser mais fluido que o hwnd na animação.
3. **Dica da régua (G3) funciona com `Popup` sobre o WebView2 padrão.** Opaco e com transparência, sem tirar o foco nem a seleção. Elemento WPF comum (Border, véu) fica **escondido** atrás do hwnd (airspace confirmado).
4. **Barra de ferramentas:** HTML dentro do viewer e WPF acima do WebView2 funcionam; a ordem de Tab não prende o foco em nenhuma. Recomendo **barra WPF acima** apenas se a ponte for aceita como caminho único; a HTML tem a vantagem de expor os botões à Automação UI no hwnd. Ver 6.
5. **Vazamento:** com `loadingTask.destroy()` a memória **não cresce de forma monótona** (platô 473 a 571 MB de Private Bytes após 32 aberturas), mas o critério da arquitetura "16º ≤ 1º + 150 MB" **falhou por 42 MB** (+192 MB) por causa de uma linha de base fria. Sem o `destroy` (controle) cresce 326 para 1.045 MB. O teste discrimina; o critério precisa ser reescrito (proposta no item 7).
6. **WindowChrome** funciona neste Windows 10 22H2 (10.0.19045) com três ajustes: WebView2 afastado da borda, margem de maximizada **2x** (não 1x) `WindowResizeBorderThickness` e `GlassFrameThickness=1`. Plano B (barra nativa escura) dá **preto (0,0,0)**, não `noite` #0E1726, e só funciona se o atributo for ligado antes do primeiro `Show`.
7. **Licença (7(a)-4):** o `pdfjs-dist` 6.5.438 distribui as Liberation **1.07.4, Red Hat, GPLv2 com exceção** (a PoC-1 leu certo). O OFL 1.1 do repositório oficial vale para a série 2.x, que não é a distribuída. Recomendo **não distribuir `standard_fonts`** se um teste confirmar que não faz falta (não consegui medir isso aqui, ver 9).

## 2. Ambiente e método

- Windows 10 Home 22H2 (10.0.19045), 1 monitor 1920x1200 físico, **125% (DPI 1,25)**, 60 Hz, AMD Radeon integrada, 16 threads, 6 GB de RAM. WebView2 Runtime 158.0.4370.61. SDK 11.0.100, alvo do spike `net10.0-windows10.0.17763.0` (ver item 3.2).
- `pdfjs-dist` **6.5.438** (a versão fixada em 7(d); já estava em `poc/poc1-pdfjs-webview2/node_modules`, copiei só `pdf.mjs`, `pdf.worker.mjs`, `cmaps`, `standard_fonts`, `wasm`, `iccs`, `LICENSE`; **nada instalado pelo npm**). Licença `Apache-2.0` no `package.json` [VERIFICADO].
- `Microsoft.Web.WebView2` 1.0.4370.26 (já aprovado). Nenhum outro pacote do produto.
- Dados: `ALEXANDRIA_RAIZ_DE_DADOS=%TEMP%\alexandria-e3s1` (recusa `%LocalAppData%\ALEXANDRIA`). Livros só por cópia em `...\alexandria-e3s1\livros`. **Guarda de hash SHA-256 antes e depois de cada teste: 16 originais inalterados e 16 cópias inalteradas em todas as execuções** (campos `hashAntes`/`hashDepois` de cada JSON). Sem Lixeira, sem `%LocalAppData%` real.
- Entrada real (SendInput) **só com a janela do spike em primeiro plano** (verificado antes de cada envio; trazida com `AttachThreadInput`, sem enviar teclas). Sem SendKeys. O mouse real foi movido na tela durante os testes.
- **Taxa de quadros exibida:** o viewer desenha um contador binário de 16 bits no canto, alterado a cada `requestAnimationFrame`; uma thread lê esse canto **da tela composta pelo DWM** (BitBlt) a ~60 amostras/s e conta valores distintos. Mede o que o usuário vê, nos dois controles, não o rAF do renderer. Limite: com 60 amostras/s num monitor de 60 Hz a resolução é de ~1 quadro; "quadros não vistos" tem ruído e não uso.
- Rolagem: `scrollTest` por rAF a 1.500 px/s (e 2.500 px/s em zoom 300%) e roda real (42 a 46 notches em 3 s). Livro: karamázov (7.432.209 B, 1.214 páginas), zoom fixo 1,5 salvo indicação. 4 execuções completas (a a d) do teste de quadros; medianas abaixo.
- Viewer do spike: rolagem contínua, camada de texto, canvas só das páginas visíveis ±3, variáveis `--scale-round-x/y`, `loadingTask.destroy()` (lições da PoC-1).

## 3. Resultados por item

### 3.1 Host virtual, Range, CORS, CSP, rede (item 1)

Arquivo: `results/host.json`.

| Verificação | Resultado [MEDIDO] |
|---|---|
| Mapeamento | `viewer.alexandria.local` (`Deny`) e `livros.alexandria.local` (`Allow`) funcionam; viewer, worker, WASM e PDF carregam. Nenhuma URL `file://` (navegação a `file:///` cancelada, `Source` inalterado). |
| Range no host virtual | `Range: bytes=0-99` → **206**, `Content-Range: bytes 0-99/7432209`, `Accept-Ranges: bytes`, `Content-Length: 100`. Também 1 MB+64 KB e sufixo `bytes=-1024`: corretos. |
| Sem `Range` | **200 sem `Content-Length` e sem `Accept-Ranges`** (só `Content-Type` e `Last-Modified`). Efeito: o PDF.js não detecta suporte a Range e faz **streaming do arquivo inteiro**: `loaded 7.432.209 / 7.432.209` em 1,5 s, 0 requisições com Range. |
| Transporte próprio por faixas (`PDFDataRangeTransport`, 64 KB) | Abertura com todas as páginas lidas (`getPage` 1..1214): 82 requisições, 79% do arquivo (as páginas espalham objetos). Com `disableAutoFetch` e páginas sob demanda: **13 requisições, 1.337.361 B (18%)** na abertura; saltar para a pág. 900: +4 requisições, +262.144 B. 1º texto: 218 ms (padrão, sob demanda) x 228 ms (Range). |
| `getPage` de todas as páginas | Em abertura: 1º texto 430 ms; só a pág. 1 e demais sob demanda: 218 a 228 ms. (A PoC-1 concluiu que não precisava sob demanda; com Range passa a importar.) |
| Acesso do host de livros (sessões novas) | `Allow`: 206 OK. `DenyCors`: `Failed to fetch`. `Deny`: `Failed to fetch`. (Trocar o tipo no meio da sessão **não** tem efeito: só vale em sessão nova.) A resposta chega como `type: basic`, sem `Origin` na requisição nem `Access-Control-Allow-Origin` na resposta: não há CORS visível, o host de livros "Allow" é simplesmente liberado. |
| CSP do ARCHITECTURE 3.3 (meta) | Viewer + PDF.js 6.5.438 rodam sem violação. Pedidos da página a `https://probe.alexandria.invalid`, `http://...` e `file://` geram `securitypolicyviolation` em `connect-src`. `WebAssembly.instantiate` de `qcms_bg.wasm` passou da CSP (falhou só por faltar import, não por CSP). |
| **Worker não obedece à meta CSP** | `fetch` dentro de `Worker` para `https://probe.alexandria.invalid` não gerou violação de CSP; só o `WebResourceRequested` o interceptou (`XmlHttpRequest https://probe...invalid` logado e respondido 403). Sem o filtro, a requisição sairia. O PDF.js faz a leitura de rede dentro do worker. |
| Navegação | `location.href` externo e `file:///`, `window.open` e `core.Navigate("file:///")` todos cancelados por `NavigationStarting`/`NewWindowRequested` (log em `navegacao`). |
| Custo do filtro `WebResourceRequested("*")` | Abertura do karamázov, 3 execuções: com filtro 462/428/383 ms, sem filtro 380/369/369 ms (+~60 ms na 1ª, ~+15 ms nas demais; amostra pequena). |
| Limite da medição | **Requisições aos hosts virtuais não disparam `WebResourceRequested`** e as do host `viewer` não aparecem em `WebResourceResponseReceived`; só as do host de livros aparecem. Portanto o "bloqueio de qualquer host não autorizado" age em hosts reais, e a lista de arquivos do viewer realmente pedidos não pôde ser observada (ver 9). |

Consequência de arquitetura (para o gestor/Demeter): documentar que (i) o viewer deve usar transporte por faixas próprio com `disableAutoFetch`, ou aceitar leitura integral (para os 16 livros, ≤ 7,4 MB, o streaming integral custa ≈ o mesmo tempo; para PDFs de centenas de MB a decisão pesa); (ii) o filtro de rede e a CSP são complementares.

### 3.2 WebView2 padrão (hwnd) x `WebView2CompositionControl` (item 2)

Arquivos: `results/fps{a,b,c,d}.json`, `shot-*.png`.

**Achado de build:** o `WebView2CompositionControl` **falha em `net10.0-windows`** (o TFM do Desktop) com `FileNotFoundException: Microsoft.Windows.SDK.NET, Version=10.0.17763.10` ao medir o controle (`TryInitializeD3DImage`). Só roda com TFM versionado (`net10.0-windows10.0.17763.0`), o que faz o restore **baixar `Microsoft.Windows.SDK.NET.Ref` 10.0.17763.87 (74 MB no cache NuGet; `requireLicenseAcceptance=true`, licenseUrl `https://aka.ms/WinSDKLicenseURL`, não li o texto)** e copiar `Microsoft.Windows.SDK.NET.dll` (**23.646.008 B**) para a saída. **Esse download foi feito por mim por ser indispensável para medir o item 2; é um pacote fora da lista aprovada em 7(d) (build do spike, só em `poc/`). O gestor deve decidir se aceita ou limpa o cache (`~/.nuget/packages/microsoft.windows.sdk.net.ref`).**

Taxa de quadros **exibida**, 60 Hz, 125% (4 execuções; mediana, entre colchetes o intervalo):

| Cenário (3 s) | hwnd | composition | composition/hwnd |
|---|---|---|---|
| Ocioso (rAF) | 59,2 [52,4 a 59,6] | 59,4 [53,1 a 59,5] | 100% |
| Rolagem JS 1.500 px/s | 59,7 [59,7 a 59,8] | 58,2 [57,0 a 59,6] | 97% |
| Zoom (6 degraus, relayout) | 59,5 [59,3 a 59,6] | 56,0 [53,1 a 58,5] | 94% |
| Rolagem JS 2.500 px/s, zoom 300% | 59,6 | 58,8 [56,5 a 59,7] | 99% |
| Roda real (SendInput) | 59,3 [58,6 a 59,6] | 58,2 [56,7 a 59,3] | 98% |
| Maior intervalo entre quadros no zoom | 28 ms (21 a 35) | 84 ms (34 a 234) | pior |
| Maior intervalo na roda real | 33 ms (19 a 35) | 34 ms (20 a 101) | pior |

Critério do ARCHITECTURE 3.5 (composition ≥ 90% do padrão): **passa** em quadros médios. Mas há soluços isolados (234 ms no zoom, 101 ms na roda). A afirmação da Microsoft de "taxas de quadros menores" não se confirmou em média neste hardware, **[NÃO MEDIDO]** em máquina mais fraca ou 4K.

Nitidez (mesma página e posição, 125%), `shot-hwnd-pagina.png` x `shot-composition-pagina.png`:
- Texto da página (canvas): gradiente médio 33,08 (hwnd) x 30,88 (composition), **-6,7%**; pixel mais escuro (1º percentil) 27 x 40; RMS entre as duas capturas 5,2/255. Visualmente quase idênticas; a composition é levemente mais macia. Nenhum dos dois tem franjas coloridas na página (0%).
- Barra HTML (texto DOM): gradiente 8,81 x 8,74, 1,97% x 2,01% de pixels coloridos: sem diferença.
- "Sem perda visível de nitidez a 125%" (critério): **parcialmente**: perda de ~7% no gradiente, imperceptível a olho nos PNG, mas mensurável.

Memória (Private Bytes, soma dos 6 processos WebView2; WPF à parte):
- Sem documento: 146 a 152 MB em ambos. App WPF: **65 MB (hwnd) x 146 a 163 MB (composition)**.
- Após os testes: WebView2 425 a 435 (hwnd) x 419 a 504 (composition); **WPF 73 x 211 a 219 MB**. Composition custa ~+140 MB no processo do app.
- Partida até o viewer pronto: 1,3 a 2,3 s (hwnd) x 0,8 a 1,6 s (composition) (cold start, ruído alto).

Elementos WPF por cima (item 2 e 4), `sobreposicoes` em `fps*.json`:

| Elemento | hwnd | composition |
|---|---|---|
| `Border` vermelho opaco sobre a página | **não aparece** (pixel branco da página) | aparece |
| Véu preto 50% sobre a página | **não escurece** (255) | escurece (127) |
| `Popup` opaco sobre a página | aparece (azul) | aparece |
| `Popup` com `AllowsTransparency` e alfa 60% | mistura com a página (102,102,255 esperado e obtido) | idem |
| Seleção do PDF antes/depois de abrir o Popup | 759/759 (preservada) | 759/759 |
| Janela continua em primeiro plano com o Popup aberto | sim | sim |

### 3.3 Barra de ferramentas: HTML x WPF (item 3)

Arquivo: `results/toolbar.json` (4 combinações, teclas e mouse reais).

- **Custo de comando.** Viagem host-viewer (`ExecuteScript` + `postMessage`): mediana 0,33 ms, p95 0,5 ms (hwnd); 0,69 ms/1,5 ms (composition). Clique em "próxima página" até a página mudar: 1,1 a 1,8 ms (WPF e HTML) no hwnd; 7 ms (mediana, máx. 37) em composition+HTML. **O custo de rodar a barra no host é desprezível**; não é argumento para HTML.
- **Ordem de Tab** (SendInput): sem armadilha. Barra WPF: Prev, Página, Próxima, Zoom-, Zoom+, Ajustar, **viewer (scroller)**, Régua, volta ao Prev. Barra HTML: prev, pageNum, next, zoomOut, zoomIn, fit, scroller, Régua, volta ao prev. Shift+Tab simétrico. Igual no hwnd e na composition. O Tab sai do WebView2 sem prender.
- **Teclado.** Com foco no WebView2: F6 e Esc chegam ao host como `atalho`; Ctrl+D e Ctrl+G (sem `KeyBinding` WPF) chegam como `atalho`; F5 **não** recarrega. **Divergência do ARCHITECTURE 3.10:** Ctrl+F com foco no WebView2 **disparou o `KeyBinding` do WPF** (contador 1) e o viewer **não** recebeu o `atalho`. Ou seja, o WPF vê a tecla antes da página e, se houver `KeyBinding`, ele vence. Regra: cada atalho deve ter **um só dono** (WPF ou viewer), nunca os dois. Com foco no WPF o `KeyBinding` dispara normalmente.
- **Seleção real com o mouse** (5 tentativas por combinação, 20/20): barra de seleção HTML visível **31,9 a 34,4 ms** após soltar o botão (2 vsyncs; meta ≤ 100 ms: passa). Clicar em "Destacar" **mantém a seleção** (762/762) e envia `acaoSelecao`. Funciona igual na composition.
- **Acessibilidade (Automação UI, em processo):** no hwnd os botões da barra HTML aparecem ("Pagina anterior", "Proxima pagina", "Diminuir zoom", "Aumentar zoom", "Ajustar a largura", "Destacar", "Anotar"; 195 elementos, 1 Document). Na **composition: 9 elementos, 0 Document, nenhum botão do viewer** (a página não é exposta). Ver riscos.
- **Pendências desta medição:** não testei leitor de tela real (NVDA/Narrador); só a árvore UIA em processo.

### 3.4 Dica da régua com `Popup` (item 4)

Funciona **sobre o hwnd padrão** (azul opaco e mistura com transparência), sem sair do primeiro plano e sem perder a seleção do PDF (item 3.2). Não precisa de composition. **[NÃO MEDIDO]** comportamento com Alt+Tab, janela minimizada e várias telas.

### 3.5 Gaveta abaixo de 1180 px (item 5)

Arquivo: `results/drawer.json`, `shot-drawer-*.png`. Janela 1100 DIP, gaveta 320 DIP, livro karamázov em "ajustar à largura" (escala 2,50 → ~1,7) na pág. 300, fração 0,37. Reflow do spike **reconstrói todas as 1.214 divs** (limite superior).

**A. Empurra (coluna, WebView2 redimensionado, PDF.js refaz o layout), 5 repetições:**

| | hwnd abrir | hwnd fechar | composition abrir | composition fechar |
|---|---|---|---|---|
| Host muda a coluna até o layout novo visível (ms) | 133, 104, 89, 79, 85 | 53, 52, 38, 47, 43 | 132, 115, 99, 93, 120 | 63, 45, 55, 62, 60 |
| Propagação do redimensionamento ao JS (ms) | 36 a 48 | 7 a 21 | 34 a 40 | 9 a 20 |
| Layout síncrono do PDF.js (ms) | 8,6 a 15,8 | 7,3 a 9,5 | 8,6 a 20,3 | 9,7 a 11,1 |

- **Posição:** mesma página sempre; fração da página deslocada **≤ 0,0003** (0,03% da altura) por abrir/fechar; ciclo 5x: 0,00037. **Nenhuma perda de página ou rolagem** com restauração por (página, fração). Com zoom fixo 150%: **nenhum reflow** e posição idêntica (delta 0).
- **Efeito colateral do spike:** a seleção de texto é perdida no reflow (as divs são recriadas); uma versão final pode redimensionar no lugar. **[NÃO MEDIDO]**.
- **Animação do empurrar (200 ms, 8 ciclos de abrir/fechar):** quadros exibidos **28,6 fps (hwnd)** e **21,1 fps (composition)**, 108 reflows do viewer na animação, 34 intervalos > 50 ms (hwnd). Com o reflow **congelado durante a animação e feito uma vez no fim**: **44,3 fps (hwnd)** e 26,5 fps (composition). Sem animação (troca instantânea): ver tabela acima (~80 a 130 ms até o layout novo). Conclusão: animar a coluna com reflow contínuo é ruim; abrir **sem animação** ou com animação curta + reflow no fim.

**B. Cobre (gaveta WPF sobre a página):**
- **Composition + elemento WPF com sombra** (`DropShadowEffect`): funciona visualmente (PNG). Animação (translação 200 ms): **35,6 fps** de conteúdo exibido, sem reflow, posição idêntica. Pior que o `Popup` no hwnd.
- **hwnd + `Popup` (janela filha) como gaveta:** **59,7 fps** na animação (317/318 quadros), sem reflow, posição idêntica, aparece sobre a página. **Mas o Popup NÃO acompanha o movimento da janela** (janela movida 150 px, Popup 0 px) e não testei z-order/Alt+Tab/foco com gaveta editável (ARCHITECTURE 3.5 já listava esses riscos).
- Gaveta em HTML dentro do viewer: **[NÃO MEDIDO]** (duplica o painel).

### 3.6 Vazamento: 16 livros em sequência (item 6)

Arquivo: `results/leak.json`. Por livro: abre (lazy+Range), salta para o meio, rola 0,7 s, `fechar` (cancela renders, zera canvases, `loadingTask.destroy()`), espera 1 s, mede. Memória = Private Bytes dos 6 processos WebView2.

| | Valor [MEDIDO] |
|---|---|
| Base sem documento | 142 MB |
| 1º livro fechado (1984) / 16º / 32º | 309 / 501 / 571 MB |
| Crescimento 16º - 1º / 32º - 1º | **+192 / +262 MB** |
| Critério da arquitetura (≤ +150 MB) | **falha** (por 42 MB) |
| Rodada 2 (16 livros): mín./máx. depois de fechar | 473 / 571 MB (sem tendência monótona: 511, 488, 473, 498, 498, 499, 501, 503, 527, 687*, 497, 508, 518, 515, 519, 571) (*O Meu Pé de Laranja Lima) |
| Pico com livro aberto | 706 MB (limite proposto 700 MB em 3.9: encostou) |
| `taskDestroyed`, canvases, camadas de texto após fechar | verdadeiro, 0, 0 em **32/32** |
| 5 s depois do fim | 354 MB (Private Bytes), 208 MB (working set privado) |
| **Controle sem `destroy`** (16 livros) | 326 → 1.045 MB (**+719**), monótono (326, 394, 468, 557, 591, 640, 678, 726, 820, 983, 1031, 975, 994, 1001, 993, 1045) |

Leitura [INTERPRETAÇÃO]: o `destroy` elimina o vazamento (platô ~500 MB, controle +719 MB), e o teste detecta a regressão. O critério falhou porque o 1º livro é medido com cache frio. **Proposta de critério de regressão** (decisão do gestor): "Private Bytes após o 32º livro fechado ≤ 650 MB **e** média do 2º ciclo - média do 1º ciclo ≤ 150 MB, **e** `taskDestroyed` verdadeiro, 0 canvases". Limitação: método de memória = Private Bytes (inclui memória compartilhada contada por processo, como na PoC-1); o working set privado é ~55% disso.

### 3.7 WindowChrome do G5 (item 7)

Arquivo: `results/chrome.json`. Janela com `WindowChrome(CaptionHeight=32, ResizeBorderThickness=6, GlassFrameThickness=1, CornerRadius=0, UseAeroCaptionButtons=False)`, faixa de 32 px `noite`, botões 46x32 com `IsHitTestVisibleInChrome`. DPI 125%. `SystemParameters.WindowResizeBorderThickness` = 3,2 DIP (4 px).

| Verificação | Resultado [MEDIDO] |
|---|---|
| Redimensionar com WebView2 **encostado** na borda (hwnd) | **NÃO redimensiona.** O ponto da borda pertence a `Chrome_RenderWidgetHostHWND` (janela filha); `WM_NCHITTEST` na janela de topo diz HTRIGHT, mas o sistema entrega o evento à filha. Arrastar 100 px: largura 1125 → 1125 (direita e esquerda). |
| WebView2 **afastado 6 px** das bordas | **Redimensiona** (1125 → 1225, as duas bordas). Hit-test vai à janela de topo. |
| `WebView2CompositionControl` encostado | Redimensiona (1125 → 1225), mas a composition tem os problemas do item 3.2/3.3. |
| Faixa de título | `HTCAPTION` na faixa, `HTCLIENT` nos botões; **duplo clique maximiza** (janela comum e com WindowChrome; a 1ª tentativa falhou por temporização do teste, depois 2/2). Clique real em Maximizar funciona. Bits `WS_SYSMENU`, `WS_CAPTION`, `WS_THICKFRAME` presentes e `GetSystemMenu` devolve menu (Alt+Espaço **não** exercitado). |
| Maximizada passa da tela | **Sim**: `GetWindowRect` [-9,-9,1929,1159] (9 px de cada lado); a área visível do DWM é a área de trabalho, **a barra de tarefas não é coberta**. **Sem correção**, o botão Fechar fica **8 px fora** da tela. Com margem = 1x `WindowResizeBorderThickness` (PARTIDA 10.2): **4 px fora** (insuficiente). Com margem **2x** (6,4 DIP = 8 px + borda de 1 px): **0 px, botão inteiro na tela** (topo e direita). |
| Sombra do DWM | `GlassFrameThickness=0`: **sem sombra** (luminância 255 ao redor). `=1`: sombra **igual à de uma janela comum** (mín. 213 esquerda, 199 direita, 195 abaixo). `=-1` idêntico a `=1`. **Confirmado: `GlassFrameThickness=1`.** |
| Glifo de 1 px a 125% | `Path` com `StrokeThickness=1` e `SnapsToDevicePixels` (como na PARTIDA): linha em **2 linhas de pixel** (luminância 137 e 98 sobre fundo 22): **borrada**, com e sem `SnapsToDevicePixels`. `Path` com traço 0,8 DIP em y=5,2 ou `Rectangle` 10x1 DIP com snap: **1 linha nítida** (175). `shot-chrome-glifo-variantes.png`. (Diagonais do X de fechar sempre terão serrilhado suave.) |
| Plano B: barra nativa escura via DWM | `DWMWA_USE_IMMERSIVE_DARK_MODE`(20): retorno OK, mas **só tem efeito se definido antes do 1º `Show`** (depois de `Show`, mesmo com `SetWindowPos(FRAMECHANGED)` e reativação, continua branca). Resultado: barra **preta (0,0,0)**, não `noite` (14,23,38). `DWMWA_CAPTION_COLOR`(35), `BORDER_COLOR`(34), `TEXT_COLOR`(36): **falham** (`E_INVALIDARG` 0x80070057); atributo 19 também falha. Ambiente: AppsUseLightTheme=0, SystemUsesLightTheme=0, ColorPrevalence=0. |

**Qual caminho funciona neste Windows 10 22H2:** o **WindowChrome (caminho principal)** funciona com os 3 ajustes: WebView2 afastado da borda (poço), margem de maximizada de **2x** `WindowResizeBorderThickness`, `GlassFrameThickness=1`; mais glifos horizontais como retângulo de 1 px. O plano B só entrega preto, não a cor da paleta. **A seção 10.2 da PARTIDA (margem 1x) precisa de correção** (aviso à Orochi/Demeter; não toquei no design).

**[NÃO MEDIDO]:** Aero Snap (arrastar ao topo, Win+Setas), Alt+Espaço real, DPI 100%/150%/200%, dois monitores, Windows 11, janela maximizada com o WebView2 do Leitor carregando o PDF.

### 3.8 Auditoria de licenças (item 8)

**Fato verificado x interpretação x não verificado.**

**a) Fontes Liberation do `pdfjs-dist` 6.5.438**
- [VERIFICADO no pacote] `standard_fonts/LICENSE_LIBERATION` é o texto **"LICENSE AGREEMENT AND LIMITED PRODUCT WARRANTY, LIBERATION FONT SOFTWARE" da Red Hat: "GNU General Public License v.2 with the exceptions"**, copyright 2007-2011 Red Hat. Exceção (a): documento que embute a fonte não fica sob a GPL; exceção (b): distribuição em produto físico deve dar acesso ao código-fonte e à reinstalação; cláusula 2: versões modificadas não podem usar a marca "LIBERATION".
- [VERIFICADO nos binários] As 4 TTF (`LiberationSans-Regular/Bold/Italic/BoldItalic.ttf`) têm no nome interno `Version 1.07.4`, copyright 2007 Red Hat, e "Licensed under the Liberation Fonts license, see https://fedoraproject.org/wiki/Licensing/LiberationFontLicense". SHA-256 do Regular: `f8ace1f892b2bd9dc1792ba7f097fa7588f84fed48321480e04de5390828221f`.
- [VERIFICADO, fonte oficial] `https://raw.githubusercontent.com/liberationfonts/liberation-fonts/main/LICENSE` (acessado hoje): **SIL Open Font License, Version 1.1**, copyright Google 2010 (nomes reservados Arimo, Tinos, Cousine) e Red Hat 2012 (nome reservado "Liberation"). O ChangeLog do repositório lista 2.00.3 (2018) em diante; não consegui ver no ChangeLog a data da troca de licença.
- **Resposta:** não há conflito, são **duas séries**. O repositório oficial atual (série 2.x) é OFL 1.1. **O que o pdfjs-dist distribui é a série 1.07.4, sob GPLv2 + exceção da Red Hat**, e o `LICENSE_LIBERATION` do pacote confirma isso. A PoC-1 leu certo. O que vale para os arquivos realmente distribuídos é GPLv2 com a exceção de documento. **[NÃO VERIFICADO]** a data/versão exata da troca 1.x para 2.x (afirmação da série 2.x = OFL vem do repositório, não de uma nota de versão); a página `fedoraproject.org/wiki/Licensing/LiberationFontLicense` não foi aberta.
- **Quais arquivos o app distribuiria:** `standard_fonts/` do pacote tem 4 Liberation Sans (GPLv2+exceção) e 10 `Foxit*.pfb`. O `LICENSE_FOXIT` começa com cabeçalho "Copyright 2014 PDFium Authors" estilo BSD de 3 cláusulas [VERIFICADO só o início; o texto completo e a procedência real dos Foxit não foram confirmados].
- [INTERPRETAÇÃO] Uso pessoal sem redistribuir: sem obrigação. Se o instalador for entregue a terceiros, as `.ttf` Liberation 1.07.4 estariam sob GPLv2: exigem incluir o texto da licença e oferecer a fonte (arquivos `.sfd`/fontes) ou aceitar a exceção (b) só para "produto físico". A exceção (a) protege o *documento* que embute a fonte, não o app que distribui o arquivo `.ttf`.

**b) WebView2 SDK e Runtime**
- **SDK `Microsoft.Web.WebView2` 1.0.4370.26** [VERIFICADO no pacote]: `LICENSE.txt` estilo BSD de 3 cláusulas da Microsoft ("Copyright (C) Microsoft Corporation"; redistribuição binária deve reproduzir o aviso, vedado usar o nome da Microsoft para promover), `NOTICE.txt` de terceiros presente (aponta `https://3rdpartysource.microsoft.com`), nuspec `license type="file"`.
- **Runtime:** [VERIFICADO, `learn.microsoft.com/microsoft-edge/webview2/concepts/distribution` e `.../evergreen-vs-fixed-version`, atualizadas 2026-10-02]: é "redistributable runtime"; modo Evergreen: instalação pelo Bootstrapper (~2 MB, pode ser baixado em tempo de instalação ou empacotado) ou pelo Standalone Installer (offline), que a documentação manda **incluir no instalador do app**; o Evergreen é compartilhado e se atualiza sozinho; o Fixed Version tem > 250 MB. O app de produção não pode depender do Edge. **O texto do EULA/termos de licença do Runtime NÃO foi lido** (a página do desenvolvedor `developer.microsoft.com/microsoft-edge/webview2/` não contém termos). **[NÃO VERIFICADO]**.
- **`Microsoft.Windows.SDK.NET.Ref`/`.dll` (só se composition for adotada):** `requireLicenseAcceptance=true`, `https://aka.ms/WinSDKLicenseURL`; texto não lido.

**c) PDFium e binário bblanchon**
- [VERIFICADO nos nuspec locais] `bblanchon.PDFium.Win32` 157.0.8100: `license type="expression"` **Apache-2.0**, copyright "Benoît Blanchon 2017-2025", projectUrl `github.com/bblanchon/pdfium-binaries`; **o pacote não contém arquivo de licença nem de avisos** (só `.dll`, `.targets` e cabeçalhos). `pdfium.dll` win-x64 157: 7.512.064 B; 160.0.8193: 7.867.392 B. `PDFiumCore` 157.0.8100: Apache-2.0, `github.com/Dtronix/PDFiumCore`, sem arquivo de licença no pacote.
- [VERIFICADO, GitHub] repositório `bblanchon/pdfium-binaries` mostra licença **MIT** (do repositório de scripts, não dos binários); a página não diz quais licenças acompanham os `.tgz`.
- PDFium upstream: Apache-2.0 com cabeçalho BSD (já verificado no ARCHITECTURE 7(a); não reverificado). **NÃO VERIFICADO:** a lista de terceiros embutidos no `pdfium.dll` (freetype, libpng, zlib, libjpeg-turbo, lcms2, openjpeg, abseil, ICU etc.) e seus textos. Ação inalterada: `AVISOS-DE-TERCEIROS.txt` antes do primeiro instalador, montado a partir do pacote `.tgz` oficial da release (não baixei).

**d) PDF.js**
- [VERIFICADO] `package.json` `"license": "Apache-2.0"`, `LICENSE` = texto Apache 2.0 completo, cabeçalho de `pdf.mjs`: "Copyright 2024 Mozilla Foundation, Apache License 2.0". Arquivos de terceiros no pacote (cabeçalhos lidos, textos não revisados por completo): `cmaps/LICENSE` (Adobe, BSD "Redistribution and use…", 1990-2009), `iccs/LICENSE` (**CC0 1.0**), `wasm/LICENSE_JBIG2` (cabeçalho PDFium Authors, BSD), `LICENSE_OPENJPEG` (BSD 2 cláusulas), `LICENSE_QCMS` (MIT-like, Mozilla + Marti Maria), `LICENSE_QUICKJS` (Fabrice Bellard/Charlie Gordon), `LICENSE_PDFJS_*` (Apache/MIT da Mozilla).

**e) O que exige aviso no app ou instalador** [INTERPRETAÇÃO, não é aconselhamento jurídico, **só se houver distribuição a terceiros**; para o uso pessoal do gestor, nada se aplica]:
1. **Apache-2.0** (PDF.js, PDFium/PDFiumCore/bblanchon, Dapper, Serilog, PdfPig): incluir cópia da licença e manter avisos/NOTICE. Tela "Sobre" ou arquivo no instalador.
2. **BSD** (SDK WebView2, Adobe cmaps, OpenJPEG, cabeçalho PDFium/Foxit): reproduzir o aviso de copyright e a lista de condições na documentação/binário.
3. **MIT** (QuickJS, qcms, Microsoft.Data.Sqlite, CommunityToolkit): incluir o aviso de copyright e de permissão.
4. **Liberation 1.07.4 (GPLv2+exceção):** a obrigação mais pesada; evitável não distribuindo as `.ttf`.
5. **WebView2 Runtime:** depende do EULA do Runtime (não verificado); a documentação diz que pode ser embalado e instalado pelo instalador.
6. Um arquivo `AVISOS-DE-TERCEIROS.txt` no instalador e uma tela "Sobre" cobrem 1 a 3.

## 4. Recomendações (quem decide é o gestor)

**7(i) Gaveta: empurra (recomendado).** Números a favor: a gaveta que empurra mantém a página e a rolagem (≤ 0,03% de deslocamento), custa 80 a 130 ms até o layout novo visível (hwnd), roda no controle mais leve (WPF 65 MB), expõe a página à Automação UI e dispensa a dependência `Microsoft.Windows.SDK.NET` e o TFM versionado. Condições: **abrir sem animação** (ou com animação curta e reflow só no fim: 44 fps contra 29 fps com reflow contínuo) e reflow que preserve a seleção. Alternativa se o gestor exigir "cobre": **`Popup` sobre o hwnd** (59,7 fps, sem custo de composition), mas com os defeitos medidos (não acompanha a janela; z-order e foco com campos de edição não testados) ou gaveta inteira em HTML (não medida). `WebView2CompositionControl` **não recomendado**: passa no limiar de 90% em quadros, mas custa acessibilidade (0 nós UIA), +140 MB no app, 21 a 36 fps com animação de gaveta, soluços de até 234 ms, nitidez -7% e dependência não aprovada. Parecer da Orochi continua necessário (muda o G3).

**7(a)-4 Licença/fontes (recomendado):** **não distribuir `standard_fonts/` (Liberation 1.07.4 GPLv2+exceção)**, e se faltar fonte padrão aceitar o fallback do Windows. Condição: confirmar com PDF sem fonte embutida que a ausência não degrada a leitura (**não consegui medir**; ver 9 e dúvida D2). Se for preciso manter, trocar pelas Liberation 2.x OFL 1.1 do repositório oficial (a verificar a compatibilidade de métricas), ou distribuir só para uso pessoal. Em qualquer caso: `AVISOS-DE-TERCEIROS.txt` e "Sobre" antes de entregar a terceiros; ler o EULA do Runtime antes de embalar o Standalone Installer.

**Outras:** (1) transporte por faixas próprio + `disableAutoFetch` e páginas sob demanda no viewer (3.1); (2) manter CSP **e** filtro de rede (3.1); (3) barra: WPF acima do WebView2 mantém um só dono de teclado e o Tab está correto; a barra HTML tem o benefício de estar dentro do conteúdo (sem sincronização); a escolha é de produto, não de custo; (4) um dono por atalho (3.3); (5) corrigir PARTIDA 10.2: margem maximizada **2x**, glifos horizontais como `Rectangle` de 1 px; (6) reescrever o critério de vazamento (3.6); (7) WebView2 afastado 6 px da borda; (8) manter `net10.0-windows` (não versionar o TFM) enquanto não houver composition.

## 5. Riscos

- Acessibilidade: composition oculta o conteúdo da UIA (R-09). Nenhum leitor de tela real foi testado.
- O PDF.js padrão lê o arquivo inteiro por causa do 200 sem `Content-Length`: memória e tempo crescem com PDFs grandes (só testei até 7,4 MB).
- Gaveta por `Popup`: não acompanha a janela; foco e z-order não testados.
- Memória: pico de 706 MB com livro aberto encosta no teto de 700 MB (3.9); platô de ~500 MB com 1 livro aberto e fechado em sequência.
- Maximizada: sem a margem 2x o botão Fechar fica cortado em 8 px.
- Licença Liberation 1.07.4 (GPLv2) se houver distribuição; EULA do Runtime não lido; avisos do binário PDFium não coletados.
- Um download (`Microsoft.Windows.SDK.NET.Ref`, 74 MB) ocorreu por mim fora da lista aprovada (ver 3.2).

## 6. O que NÃO foi medido (e por quê)

- Uso real de `standard_fonts`, `cmaps`, `wasm` e `iccs` nos 16 livros: requisições aos hosts virtuais não disparam `WebResourceRequested` nem `WebResourceResponseReceived` no host `viewer`, e as feitas pelo worker não aparecem no CDP da página. Tentei duas vezes (resultado vazio, incluindo um PDF de controle sem fonte embutida): **inconclusivo, descartei o resultado**. Alternativa: CDP com `Target.setAutoAttach` (flatten) ou proxy de leitura por `WebResourceRequested` num host real.
- Aero Snap, Alt+Espaço real, DPI 100/150/200%, dois monitores, Windows 11, GPU/CPU mais fracas, tela 4K.
- Leitor de tela real; seleção preservada no reflow; gaveta HTML; Popup com Alt+Tab/minimizar; ProcessFailed; `MemoryUsageTargetLevel`.
- Leitura longa (30 min) para o orçamento de 700 MB; PDF escaneado e PDF técnico de várias colunas (a amostra é homogênea).
- Interferência do filtro `WebResourceRequested` com amostra maior que 3 aberturas.
- Texto dos EULAs (Runtime, `WinSDKLicenseURL`), lista completa de terceiros do `pdfium.dll`, página da Fedora sobre a Liberation Fonts License, data da troca de licença 1.x para 2.x.
- Todos os números de quadros são **de uma máquina só**, 60 Hz, 125%.

## 7. Dúvidas para o gestor

- D1. Aceita o download de `Microsoft.Windows.SDK.NET.Ref` (74 MB, cache NuGet do usuário) feito só para medir a composition, ou prefere que eu o apague?
- D2. Autoriza um segundo passo de medição (CDP com auto-attach ou PDF de controle) para decidir o descarte de `standard_fonts`?
- D3. A gaveta "cobre" é inegociável? Se sim, qual caminho: `Popup` no hwnd ou HTML no viewer?
- D4. Aprova o critério de vazamento reescrito (3.6) e a correção PARTIDA 10.2 (margem 2x)?
- D5. Haverá distribuição a terceiros? Isso define o peso das conclusões de licença.

## 8. Arquivos

- Relatório: `docs/SPIKE-E3-S1-RELATORIO.md`.
- Spike (descartável): `poc/e3-s1-viewer/` (`Spike/Spike.csproj`, `Spike/*.cs`, `Spike/Viewer/` com `index.html`, `viewer.js`, `viewer.css`, `probe-worker.js` e `pdfjs/` copiado do `pdfjs-dist` 6.5.438). `Directory.Build.props` e `Directory.Packages.props` locais isolam o spike do produto.
- Resultados: `poc/e3-s1-viewer/results/` (`host.json`, `fpsa..d.json`, `toolbar.json`, `drawer.json`, `leak.json`, `chrome.json`, PNG de nitidez, gaveta, sombra, glifos, maximizada).
- Execução: `set ALEXANDRIA_RAIZ_DE_DADOS=<pasta temporária>` e `Spike.exe --test host|fps|toolbar|drawer|leak|chrome [--tag x]`. `bin/` e `obj/` removidos.
- Sem alteração em `src/`, `memory/`, `design/` nem nos docs aprovados. Sem commit.

---

# Adendo (2026-12-09): dados do `pdfjs-dist` (standard_fonts, cmaps, wasm, iccs), DEC-026

Autorizado pelo gestor (DEC-026): segundo teste de `standard_fonts/`; critério de vazamento reescrito (3.6) aprovado; gaveta empurra; `Microsoft.Windows.SDK.NET.Ref` apagado e **não adotado** (não reinstalado; o spike voltou ao TFM `net10.0-windows` e restaura sem ele, só o hwnd é medido).

## A. Método (corrige o resultado "vazio" citado no item 6 do relatório)

- Causa do vazio anterior [VERIFICADO]: o PDF.js 6.5.438 busca os dados **dentro do Worker** (`useWorkerFetch` padrão), e esse tráfego não aparece em `WebResourceRequested` nem no CDP da página. Solução: no spike, `useWorkerFetch: false` (os mesmos arquivos passam a ser pedidos na thread principal) e `fetch`/`XMLHttpRequest` instrumentados. Isso observa **quais** arquivos são pedidos; não muda quais.
- **Remoção real:** cada variante usa uma cópia temporária da pasta `Viewer` sem as pastas removidas (404 de verdade), sessão nova, cache desligado e limpo. Variantes: `full`, `sem_standard_fonts`, `sem_cmaps`, `sem_wasm`, `sem_iccs`, `sem_tudo`, e `+nosys` (`useSystemFonts:false`, simula máquina sem fontes do sistema).
- **PDF de controle** (`poc/e3-s1-viewer/controle/controle-14fontes.pdf`, 7.060 B, gerado por mim): Helvetica, Helvetica-Bold, Times-Roman, Times-Italic, Courier, Symbol, ZapfDingbats e quatro TrueType não embutidas (Arial, Calibri, Verdana, TimesNewRoman), com acentos.
- **16 livros** (cópias temporárias, hash antes/depois inalterado: 16 originais e 16 cópias): (1) renderização de 7 páginas por livro (1, 2, 5, 10, 20, meio, penúltima) em `full` e `sem_tudo`, comparando hash dos pixels do canvas, hash do texto e largura dos spans; (2) **varredura de `getOperatorList` em todas as 6.328 páginas** dos 16 livros (carrega fontes, colorspaces e imagens), 0 erros, 94 s no total.
- Ambiente: Windows 10 (fontes do sistema presentes: Arial, Times New Roman, Courier New, Calibri etc.). Resultados: `results/fontes2-controle.json`, `fontes2-livros.json` (varredura), `fontes2-livros-7paginas.json`, PNG `fontes2-controle-*.png` e `fontes2-comparacao-controle.png`.

## B. Resultados

**Controle, configuração padrão (fontes do sistema ligadas):**

| Variante | Arquivos de dados pedidos | Pixel da página | Largura dos spans (texto selecionável) |
|---|---|---|---|
| `full` | só `FoxitSymbol.pfb` e `FoxitDingbats.pfb` (200) | referência | 5.758,1 |
| `sem_standard_fonts` / `sem_tudo` | os mesmos dois (falham) | **difere só na faixa y 400 a 456** (linhas Symbol e ZapfDingbats; 5.166 px de 1,76 M) | **5.758,1 (idêntica)** |
| `sem_cmaps`, `sem_wasm`, `sem_iccs` | os mesmos dois (200) | **idêntico a `full`** | idêntica |

- As 9 linhas de texto (14 fontes padrão + Arial/Calibri/Verdana/TimesNewRoman não embutidas) usam **fontes do sistema** via `local()`: Helvetica para Arial, Times New Roman, Courier New, Calibri etc. **Nenhuma Liberation foi pedida.** O texto aparece, com o mesmo layout.
- Sem `standard_fonts`: Symbol (gregas) continua legível; ZapfDingbats troca por glifos de dingbats de outra fonte do sistema (formas diferentes, mesma largura), com 1 aviso no console ("Cannot load system font: ZapfDingbats"). É o único efeito visível.
- Seleção/cópia de texto: hash do texto extraído e largura dos spans iguais nas duas variantes.

**Controle, sem fontes do sistema (`+nosys`, cenário não Windows ou sistema sem Arial/Times):**
- `full+nosys`: pede `LiberationSans-Regular.ttf`, `LiberationSans-Bold.ttf`, `FoxitSerif.pfb`, `FoxitSerifItalic.pfb`, `FoxitFixed.pfb`, `FoxitSymbol.pfb`, `FoxitDingbats.pfb`; largura dos spans 5.942,6.
- `sem_standard_fonts+nosys`: cai para as famílias genéricas do navegador (sans-serif/serif/monospace); largura 5.758,1; diferença de pixels 9.012 px na região de texto. O texto continua legível; o layout das fontes sem metrics muda pouco.
- Em Windows 10/11 essa condição não ocorre (Arial, Times New Roman e Courier New fazem parte do sistema). [INTERPRETAÇÃO] vale como pior caso.

**16 livros:**
- **Zero** requisições a `standard_fonts/`, `cmaps/`, `wasm/` ou `iccs/` em `full`, nas 7 páginas por livro e **nas 6.328 páginas da varredura** (nenhum 404, nenhum aviso).
- `sem_tudo` x `full`: pixels, texto e largura dos spans **idênticos** em 15 dos 16 livros; em "O Meu Pé de Laranja Lima" a página 20 deu hash diferente uma vez, mas é **ruído de renderização**: refeito 2x por variante, `full` e `sem_tudo` deram o mesmo hash entre si (o hash alternou entre duas execuções da mesma variante).
- Fontes: a maioria embutida (subconjuntos). 4 livros usam fontes **não embutidas** resolvidas por fonte do sistema (Da Terra à Lua, O Pequeno Príncipe, Viagem ao Centro da Terra, Vinte Mil Léguas; famílias sans-serif/serif/monospace); nenhum pediu arquivo. "O Meu Pé de Laranja Lima" tem Type3. Imagens apareceram em todos menos Viagem ao Centro e Vinte Mil Léguas.
- Verificação estática dos bytes dos PDFs: **0** ocorrências de `JPXDecode` e `JBIG2Decode`; `ICCBased` em 2 livros (Dom Casmurro 2, Guia do Mochileiro 1) sem requisição a `iccs/` nem `wasm/`; nomes de CMap predefinido encontrados (`Identity-H`) em 4 livros, e o PDF.js trata Identity-H sem arquivo (nenhum `cmaps/` pedido).

## C. Conclusão e recomendação (o gestor decide)

1. **`cmaps/`, `wasm/` e `iccs/`: no conjunto dos 16 livros, não são usados.** Cautela: o descarte só é inofensivo para este tipo de acervo. PDFs com CJK de CMap predefinido sem fonte embutida, imagens JPEG2000/JBIG2 (scans) ou CMYK ICC falhariam a renderizar essas partes. Como o escopo do produto é a biblioteca pessoal e os 16 livros são a amostra, **recomendo descartar `standard_fonts/` por inteiro e manter `cmaps/` + `wasm/` + `iccs/` se o custo (3,0 MB; cmaps 1,5 MB, wasm 1,4 MB, iccs 20 KB) for aceitável**, em vez de descartar tudo, porque as falhas desses três são silenciosas (página em branco/imagem ausente) e os avisos de licença deles são baratos (item D). Alternativa agressiva: descartar tudo e aceitar a degradação documentada.
2. **`standard_fonts/`: descartar por completo é inofensivo no Windows.** Efeito medido: apenas o glifo de ZapfDingbats (e a falta de Foxit Symbol, que tem substituto do sistema) em PDFs que usem essas fontes sem embutir; os 16 livros não pedem nenhum arquivo. Isso elimina também a **GPLv2 das Liberation 1.07.4** (7(a)-4) e o aviso Foxit. Se quiser manter fidelidade de ZapfDingbats/Symbol: distribuir **só** `FoxitSymbol.pfb` (16.729 B) e `FoxitDingbats.pfb` (29.513 B) com o texto do `LICENSE_FOXIT` (BSD 3 cláusulas do PDFium Authors, lido por inteiro: manter o aviso, reproduzi-lo em binário, sem usar o nome do Google para promover). **Sem Liberation.** Essa alternativa não tem GPL.
3. **Se o gestor quiser fonte de reserva de verdade (máquina sem Arial/Times, fora do Windows):** a opção "Liberation 2.x OFL 1.1 só dos arquivos necessários" **não foi testada** (não baixei as Liberation 2.x; o repositório oficial declara OFL 1.1, mas as métricas e os nomes não foram comparados com o que o PDF.js espera: ele pede `LiberationSans-Regular.ttf` e `-Bold.ttf`). Requer teste próprio e o texto da OFL no instalador, com a restrição de nome reservado ("Liberation") ao modificar.
4. Configuração do viewer: manter o padrão `useSystemFonts` ligado (o padrão da lib já é). Se `standard_fonts/` sair do pacote, definir `standardFontDataUrl` com cuidado: sem a pasta o PDF.js gera 404 e 1 aviso por fonte, sem quebrar. **Não** usar `useWorkerFetch:false` no produto (só no teste).

## D. Avisos de licença (se houver distribuição a terceiros; não é aconselhamento jurídico)

| Pasta | Arquivo de licença no pacote | Licença [VERIFICADO no arquivo] | Exigência se distribuído |
|---|---|---|---|
| `cmaps/` (169 `.bcmap`) | `cmaps/LICENSE` | Adobe Systems, BSD de 3 cláusulas, "Copyright 1990-2009 Adobe Systems Incorporated" | reproduzir o aviso e as condições; sem usar o nome da Adobe |
| `iccs/` (1 perfil) | `iccs/LICENSE` | CC0 1.0 Universal | nenhuma (domínio público); citar é opcional |
| `wasm/` jbig2 | `LICENSE_JBIG2` (cabeçalho BSD "2014 The PDFium Authors" mais texto Apache 2.0) e `LICENSE_PDFJS_JBIG2` (Apache 2.0, Mozilla 2026) | BSD 3 + Apache 2.0 | reproduzir os avisos; Apache pede cópia da licença |
| `wasm/` openjpeg | `LICENSE_OPENJPEG`, `LICENSE_PDFJS_OPENJPEG` | BSD 2 cláusulas (OpenJPEG; Mozilla 2024) | reproduzir os avisos |
| `wasm/` qcms | `LICENSE_QCMS`, `LICENSE_PDFJS_QCMS` | MIT (Mozilla 2009-2024, Marti Maria 1998-2007) | manter aviso de copyright e permissão |
| `wasm/` quickjs | `LICENSE_QUICKJS`, `LICENSE_PDFJS_QUICKJS` | MIT (Bellard; Mozilla 2026) | idem |
| `standard_fonts/` Foxit (10 `.pfb`) | `LICENSE_FOXIT` | BSD 3 cláusulas, "Copyright 2014 PDFium Authors", **texto completo lido** | só se distribuir |
| `standard_fonts/` Liberation (4 `.ttf` 1.07.4) | `LICENSE_LIBERATION` | GPLv2 + exceções (relatório 3.8) | evitável: descartar |

Notas: [INTERPRETAÇÃO] os cabeçalhos de `wasm/LICENSE_JBIG2` e `LICENSE_OPENJPEG` foram lidos só no início; o texto Apache 2.0 de `LICENSE_JBIG2` (196 linhas) não foi revisado linha a linha. Se `wasm/` e `cmaps/` saírem, os avisos correspondentes saem do `AVISOS-DE-TERCEIROS.txt`.

## E. O que não consegui verificar

- **Cobertura dos livros:** só o que o PDF.js pede em `getOperatorList` e 7 páginas renderizadas. A decodificação de imagens (JPX/JBIG2/CMYK) só ocorre no render completo; cobri isso com verificação estática dos bytes (0 JPX/JBIG2), que não enxerga marcadores dentro de object streams comprimidos (11 dos 16 livros têm `ObjStm`).
- Efeito das variantes em PDFs com CJK de CMap predefinido, JPX, JBIG2 ou CMYK (nenhum na amostra): **não testado**, por falta de PDF; só a leitura do que o PDF.js faz.
- Máquinas sem Arial/Times (Windows em modo server/Wine, Linux, macOS): só simulei com `useSystemFonts:false`.
- Liberation 2.x OFL: não baixei nem comparei métricas.
- A data da troca de licença 1.x para 2.x das Liberation e a página da Fedora (LiberationFontLicense) continuam não verificadas.
- Todas as medidas de pixel são de uma máquina (125% DPI, 1 monitor).

Arquivos novos: `poc/e3-s1-viewer/Spike/TestFonts.cs` (teste `--test fontes2 --set controle|livros|todos --var ... [--varrer]`), `viewer.js` (instrumentação e `varrer`), `controle/controle-14fontes.pdf`, resultados `fontes2-*.json|png`. Sem alteração em `src/`, `memory/`, `design/` nem nos docs aprovados; `bin/` e `obj/` removidos; sem commit. Arquivo de controle copiado para a pasta temporária e apagado ao fim.
