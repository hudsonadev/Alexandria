# ALEXANDRIA: partida, falhas e barra de título

**Autora:** Orochi · **Data:** 2026-12-08 · **Status: APROVADO pelo gestor em 2026-12-08** ("Aprovar como está" + "Aplicar os quatro" ajustes de texto do Olhar de fora). Estende o G3 (Rota A, dose Média, DEC-010/012). O registro formal em `memory/` é da coordenação. Nada aplicado em `src/` por mim; a implementação segue a seção 10.

**Ver:** `index.html` (índice navegável; `?s=<estado>`) · `wireframe.html` (duas organizações em cinza) · `prints/` (18 PNGs; `partida-copia-falhou.png` acrescentado em 2026-12-14).

**Respostas do gestor incorporadas:** barra em faixa própria de 32 px; erro de partida em janela própria; terracota no Fechar; textos da seção 3; falha fatal só em log; motivos próprios para banco danificado e em uso; "Restaurar backup" na partida fica pós-MVP; WebView2 só copia o endereço; segunda instância só com Fechar; achados 1 a 3 mantidos; spike do WindowChrome antes de implementar. **Spike E3-S1 feito (DEC-026, `docs/SPIKE-E3-S1-RELATORIO.md` 3.7):** WindowChrome aprovado com três ajustes (margem de maximizada 2x, `GlassFrameThickness=1`, WebView2 a 6 px da borda) e glifos horizontais como retângulo de 1 DIP; o plano B DWM foi descartado (barra preta, não `noite`).

## 1. Papel (frase proposta, a confirmar)

> As janelas de partida existem para dizer, em uma leitura, por que o ALEXANDRIA não abriu, que nada se perdeu e qual é o próximo passo. Elas não são telas de diagnóstico técnico.

> A barra de título existe para mover, redimensionar e fechar a janela sem quebrar a noite da Rota A. Ela não é lugar de marca nem de informação.

## 2. Estrutura proposta (wireframe: `prints/wireframe.png`)

| Pergunta | A (recomendada) | B |
|---|---|---|
| Barra de título (**escolhida: A**) | Faixa própria de 32 px acima das barras do G3. **Não muda o G3.** | Botões dentro da barra da Estante (56) e do Leitor (52). Ganha 32 px de página, **muda a barra aprovada no G3** e no Leitor quase não sobra área para arrastar. |
| Erro de partida (**escolhida: A**) | Janela própria de 480 px (substitui o MessageBox). A janela principal não abre. | Janela principal vazia + diálogo com véu. Parece que o app abriu e quebrou. |

Falha geral durante o uso: diálogo do app dentro da janela principal (componente Diálogo da régua).

## 3. Estados e textos

Regras comuns: título em Bahnschrift SemiCondensed 20; texto em Segoe UI 13 tinta2; a frase que tranquiliza ("Nada foi alterado.") em mármore, em linha própria (mesma regra do "a perda vem antes" da régua); caminho do log em tinta3, com `%LOCALAPPDATA%` no lugar do nome do usuário. Enter = botão com foco; Esc = Fechar.

| Estado (`?s=`) | Título | Corpo | Ações (foco em negrito) |
|---|---|---|---|
| `webview2` | Falta o WebView2 Runtime | O ALEXANDRIA usa o Microsoft Edge WebView2 Runtime para mostrar as páginas dos livros. Ele não está instalado neste computador. / **Nada foi baixado nem alterado.** / Instale pelo site da Microsoft (gratuito) e abra o ALEXANDRIA de novo: [campo com `https://developer.microsoft.com/microsoft-edge/webview2/`, texto selecionável] / Na página, escolha "Evergreen Bootstrapper". | Fechar (secundário) · **Copiar endereço** (principal) |
| `webview2-copiado` | igual | igual | o botão vira "✓ Copiado" por 2 s (`aria-live`) e volta |
| `banco-alheio` | A biblioteca não foi reconhecida | O arquivo alexandria.db, na pasta de dados, foi criado por outro programa ou está danificado. / **Nada foi alterado.** / Para começar uma biblioteca vazia, tire esse arquivo da pasta e abra o ALEXANDRIA de novo. Se tiver um backup, restaure depois pelo menu de três pontos, no alto da biblioteca. / Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs | Abrir pasta de logs (fantasma, à esquerda) · **Fechar** (secundário) |
| `banco-novo` | A biblioteca é de uma versão mais nova | Ela foi aberta por um ALEXANDRIA mais recente e mudou de formato. Esta versão (1.0.0) não consegue lê-la. / **Nada foi alterado.** / Instale a versão mais recente do ALEXANDRIA e abra de novo. / log | idem |
| `banco-danificado` (texto revisto na rodada 2) | A biblioteca está danificada | O banco de dados, onde ficam marcadores, destaques e notas, está danificado e não pode ser lido. Seus PDFs ficam em outra pasta e não são afetados. / **Nada foi alterado.** / Para voltar a usar, tire o arquivo alexandria.db da pasta de dados e abra o ALEXANDRIA de novo. A biblioteca recomeça vazia; um backup (.alexandria-backup) traz tudo de volta pelo menu de três pontos, no alto da biblioteca. / log | idem |
| `banco-em-uso` (novo) | A biblioteca está em uso por outro programa | Outro programa está com o arquivo alexandria.db aberto. Em geral é um antivírus ou uma ferramenta de backup, e ele solta o arquivo sozinho. / **Nada foi alterado.** / Espere um minuto e abra o ALEXANDRIA de novo. Se continuar, reinicie o computador. / log | idem |
| `banco-atualizacao` | Não deu para atualizar a biblioteca | Esta versão do ALEXANDRIA precisava ajustar o banco de dados, e o ajuste não terminou. A biblioteca voltou a ser como era antes. / **Nada foi alterado.** / Abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log. / log | idem |
| `partida-copia-falhou` (**aprovado em 2026-12-14**, E7-5, DEC-049: texto da Newt) | Não deu para proteger a biblioteca antes de atualizar | Antes de ajustar o banco de dados, o ALEXANDRIA guarda uma cópia de segurança dele, e essa cópia não pôde ser feita. Em geral falta espaço livre no disco, ou a pasta de dados não aceita gravação. / **Nada foi alterado.** / Libere espaço no disco e abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log. / log | Abrir pasta de logs (fantasma, à esquerda) · **Fechar** (secundário). Print: `prints/partida-copia-falhou.png` |
| `segunda` (400 px) | O ALEXANDRIA já está aberto | A janela aberta não respondeu. Espere alguns segundos e abra de novo. Se não adiantar, feche o ALEXANDRIA pelo Gerenciador de Tarefas. Uma nota que estava sendo digitada pode se perder. | **Fechar** |
| `geral-continua` (diálogo na janela) | O ALEXANDRIA encontrou um erro | O que você estava fazendo pode não ter terminado. / **O que já estava salvo continua salvo.** / Se acontecer de novo, os detalhes estão no log. | Abrir pasta de logs · **Continuar** |
| `geral-fecha` (diálogo na janela) | O ALEXANDRIA precisa fechar | Um erro inesperado impediu o app de continuar. / **O que já estava salvo continua salvo: livros, marcadores, destaques e notas.** / Uma nota que estava sendo digitada pode não ter sido salva. / Abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log. | Abrir pasta de logs · **Fechar** |

"1.0.0" é dado de exemplo: vem da versão do assembly. "Evergreen Bootstrapper" é o rótulo atual da página da Microsoft **[a verificar no E7, a página pode mudar]**.

### Mapeamento com o código atual (para Hefesto/Newt; nada alterado por mim)

| Situação | Hoje (`SequenciaDePartida`) | Estado proposto |
|---|---|---|
| `VersaoInstalada() == null` | `Mensagens.WebView2Ausente` | `webview2` |
| `MotivoFalhaMigracao.BancoAlheio` (inclui `SQLITE_NOTADB`) | texto "não pertence ao ALEXANDRIA" | `banco-alheio` (o texto cobre "outro programa **ou** danificado", porque NOTADB não distingue os dois) |
| `BancoMaisNovo` | texto atual | `banco-novo` |
| `SQLITE_CORRUPT` / falha de `quick_check` | **não existe motivo próprio**: cai em `BancoNaoAbriu` ("outro programa usando o arquivo") | `banco-danificado`. Motivo novo no código (decidido pelo gestor), por exemplo `MotivoFalhaMigracao.BancoDanificado` (Hefesto/Newt dão o nome) |
| `EstadoInconsistente`, `ScriptAdulterado`, `ScriptFalhou` | texto genérico de migração | `banco-atualizacao` |
| Banco travado por outro processo (`SQLITE_BUSY`) | `BancoNaoAbriu` | `banco-em-uso`. Motivo novo no código, por exemplo `BancoEmUso` (`SQLITE_BUSY`/`SQLITE_LOCKED`, ou arquivo bloqueado ao abrir) |
| `MotivoFalhaMigracao.CopiaPreMigracaoFalhou` (cópia pré-migração, DATA-MODEL 5.3) | `MotivoDaFalhaDePartida.CopiaDeSegurancaFalhou` | `partida-copia-falhou` (aprovado 2026-12-14) |
| `AtivarPrimeira` falhou em 5 s | `PrimeiraNaoResponde` | `segunda` |
| `DispatcherUnhandledException` | (E1-5: ainda não ligado à UI) | `geral-continua` ou `geral-fecha` (Hefesto decide quando continuar) |
| `AppDomain.UnhandledException` | idem | Só log (decidido pelo gestor) |
| Pastas e Log | textos atuais | Fora do pedido. Proposta: mesma janela pequena com "Verifique o espaço em disco e as permissões" e só Fechar (não há log para abrir) |

## 4. Barra de título (WindowChrome) · `prints/botoes.png`

| Medida | Valor |
|---|---|
| Altura (`CaptionHeight`) | 32 (igual à barra nativa do Windows 10 a 100%) |
| Botões | 46 × 32: Minimizar, Maximizar/Restaurar, Fechar. Glifos próprios 10 × 10, traço 1, pontas retas (linhas retas como retângulos de 1 DIP; X do Fechar em Path; ver 10.1) |
| Fundo | `noite` na janela principal (contínuo com a barra do app, sem divisória); `pedra` nas janelas pequenas |
| Conteúdo | Janela principal: nada à esquerda (a marca já está na barra da Estante; no Leitor o título do livro já está na barra). Janelas pequenas: marca 16 (farol desde 2026-12-14, ver `icone/MARCA.md`; antes a esfera) + "ALEXANDRIA" (rótulo 12, tinta3), porque não há outra janela que diga de quem é o aviso; só Fechar |
| Arrastar | Toda a faixa menos os 138 px dos botões. Duplo clique maximiza/restaura; clique direito e Alt+Espaço abrem o menu do sistema; arrastar ao topo encaixa (Aero Snap) |
| Redimensionar | `ResizeBorderThickness` 6, invisível |
| Borda | 1 px `linha` em volta da janela; a sombra é a do Windows (DWM), não desenhada |
| Repouso | glifo tinta2 |
| Janela inativa | glifo tinta3; fundo igual |
| Mouse em Minimizar/Maximizar | fundo `linha`, glifo mármore |
| Pressionado | fundo `pedra`, glifo mármore |
| Mouse em Fechar | fundo **terracota**, glifo ouro-tinta (escolhida pelo gestor) |
| Fechar pressionado | fundo #BF6A50 (terracota 12% mais escura), glifo ouro-tinta |
| Teclado | Os botões **não** entram no Tab (como no Windows). Acesso por Alt+Espaço e Alt+F4. Nome para leitor de tela: "Minimizar", "Maximizar"/"Restaurar", "Fechar" |

## 5. Contraste medido (fórmula WCAG 2.x, cores da régua)

| Par | Frente | Fundo | Razão | Mínimo |
|---|---|---|---|---|
| Glifo em repouso | tinta2 #B7AE9C | noite #0E1726 | 8,17:1 | 3:1 (1.4.11) |
| Glifo inativo | tinta3 #9A9484 | noite | 5,94:1 | 3:1 |
| Glifo com mouse | mármore #EDE6D6 | linha #26324D | 10,26:1 | 3:1 |
| Glifo pressionado | mármore | pedra #16213A | 12,87:1 | 3:1 |
| Fechar com mouse | ouro-tinta #1A1406 | terracota #D9785B | 5,92:1 | 3:1 |
| Fechar pressionado | ouro-tinta | #BF6A50 | 4,70:1 | 3:1 |
| Glifo nas janelas pequenas | tinta2 | pedra | 7,27:1 | 3:1 |
| Glifo inativo nas janelas pequenas | tinta3 | pedra | 5,29:1 | 3:1 |
| "ALEXANDRIA" na faixa | tinta3 | pedra | 5,29:1 | 4,5:1 |
| Título | mármore | pedra | 12,87:1 | 4,5:1 |
| Texto | tinta2 | pedra | 7,27:1 | 4,5:1 |
| Caminho do log | tinta3 | pedra | 5,29:1 | 4,5:1 |
| URL no campo | mármore | poço #0A111D | 15,21:1 | 4,5:1 |
| Botão principal | ouro-tinta | ouro #D9A441 | 8,14:1 | 4,5:1 |
| Botão secundário / foco | ouro | pedra | 7,11:1 | 4,5:1 / 3:1 |
| Botão fantasma | tinta2 | pedra | 7,27:1 | 4,5:1 |

O fundo `linha` do hover sobre `noite` tem 1,41:1: o estado não depende dele, porque o glifo também clareia (tinta2 → mármore). Sem grão nas janelas pequenas e nos diálogos (regra da dose Média).

## 6. Critérios de aceite (para quando for implementado)

1. Nenhum `MessageBox` do sistema na partida nem na falha geral; todas as mensagens usam as janelas/diálogo desta proposta.
2. Os textos aparecem exatamente como na seção 3 (exceto versão e caminho, que vêm do app).
3. Nenhuma janela mostra caminho com o nome do usuário: a pasta aparece como `%LOCALAPPDATA%\ALEXANDRIA\logs` (com `ALEXANDRIA_RAIZ_DE_DADOS` definida, vale a raiz da variável, só em dev).
4. Na janela do WebView2 o app não abre navegador, não baixa e não acessa a rede. "Copiar endereço" coloca a URL exata na área de transferência e mostra "Copiado" por 2 s. A URL também pode ser selecionada com o mouse.
5. "Abrir pasta de logs" abre o Explorer na pasta de logs (criada se faltar); se falhar, o botão some e o caminho continua escrito.
6. Enter aciona o botão com foco; Esc fecha. Foco inicial: Copiar endereço (WebView2), Fechar (banco, segunda instância, geral-fecha), Continuar (geral-continua). Contorno de foco ouro 2 px.
7. Leitor de tela lê título e corpo ao abrir (janela com papel de alerta; `AutomationProperties.Name` = título).
8. Janelas pequenas: 480 px (400 na segunda instância), altura pelo conteúdo, centradas na tela principal, aparecem na barra de tarefas com o ícone do app, sem redimensionar.
9. Barra de título: 32 px; botões 46 × 32; estados da seção 4; contraste da seção 5 conferido no app (print a 100% e 125%).
10. Arrastar pela faixa, duplo clique, Aero Snap, menu do sistema (Alt+Espaço), Alt+F4 e redimensionar pelas quatro bordas e quatro cantos funcionam com o Leitor aberto (WebView2 encostado nas bordas incluído).
11. Maximizada: nada é cortado fora da tela (botões inteiros visíveis) e a barra de tarefas do Windows não é coberta.
12. Diálogo de falha geral no Leitor: o véu cobre também a página (ver 7.2).

## 7. Risco e custo de implementação (para Hefesto e Demeter)

### 7.1 WindowChrome
| Risco | Efeito | Mitigação proposta |
|---|---|---|
| **Redimensionar sobre o WebView2.** O WebView2 é uma janela filha (HWND). Onde ele encosta na borda da janela, o teste de borda (`WM_NCHITTEST`) vai para ele e não para a janela WPF | No Leitor com painel fechado, a borda direita e a de baixo (acima da régua) podem não redimensionar | **Afastar o WebView2 6 px das bordas da janela**; a sobra fica em `poço`, a mesma cor do entorno da página, então não se vê. **Confirmado no spike:** redimensiona pelas duas bordas |
| **Maximizada transborda** | Medido no spike (125%): a janela maximizada passa 9 px de cada lado; sem correção o Fechar fica 8 px fora da tela; com margem 1x ainda 4 px fora | **Margem = 2 × `SystemParameters.WindowResizeBorderThickness`** quando `WindowState=Maximized` (6,4 DIP a 125%): 0 px fora, botões inteiros. **Confirmado no spike** |
| **Sombra e bordas do DWM** | Com `GlassFrameThickness=0` some a sombra do Windows 10 | **`GlassFrameThickness=1`**: sombra igual à de uma janela comum. **Confirmado no spike** |
| **Botões clicáveis** | Dentro da faixa, cliques vão para "arrastar" | `WindowChrome.IsHitTestVisibleInChrome=True` nos três botões |
| **Snap Layouts do Windows 11** | Passar o mouse em Maximizar não mostra os layouts com botões próprios | Só com `WM_NCHITTEST` → `HTMAXBUTTON`. Alvo do MVP é Windows 10 22H2: aceitar a perda |
| **DPI 125%** | Medido no spike: `Path` com traço 1 borra em 2 linhas de pixel, com ou sem `SnapsToDevicePixels` | **Linhas retas como `Rectangle` de 1 DIP** com `SnapsToDevicePixels` e `UseLayoutRounding` (1 linha nítida no spike). O X do Fechar fica em `Path` (diagonal sempre tem serrilhado suave) |
| **Airspace** | A faixa não fica por cima do WebView2 (fica acima, em linhas separadas), então **não há conflito de airspace na barra**. O conflito aparece só no véu do diálogo (7.2) | — |

**Custo estimado:** baixo a médio (um estilo de janela reutilizado pelas três janelas; ~1 dia de Demeter com testes manuais de Snap, DPI e maximizar). **Sem plano B:** a barra nativa escura via DWM foi testada no spike e **não serve** (só funciona se ligada antes do 1º `Show` e dá preto 0,0,0, não `noite`; os atributos de cor 34 a 36 falham no Windows 10). O caminho é o WindowChrome com os ajustes acima (DEC-026).

### 7.2 Diálogo sobre o Leitor (airspace)
O véu WPF não pinta por cima do WebView2. Proposta: abrir o diálogo como **janela modal filha** (não como camada do WPF), com véu WPF nas áreas WPF e véu em HTML dentro do viewer (mensagem `veu: true|false` pela ponte, mesma linha da opção 1 de ARCHITECTURE 3). Se a falha for na própria ponte, o diálogo aparece sem véu sobre a página; aceitável. Custo: uma mensagem nova no protocolo do viewer.

## 8. O que isto muda no G3 (aprovado em 2026-12-08)

- **Nada estrutural na opção A.** A faixa de 32 px é a mesma altura da barra nativa que já existia.
- **Terracota ganha um papel novo** ("fechar janela", além de erro e apagar). Escolhida pelo gestor; registrada em `receitas.md`.
- **A marca (farol + ALEXANDRIA; era a esfera até 2026-12-14) aparece num segundo lugar:** a faixa das janelas pequenas.
- **Glifos de janela 10 px, traço 1** fogem da grade 18 / traço 1,5 da régua (inventados, seguindo o tamanho dos botões do Windows).
- **Véu em HTML no viewer** acrescenta uma mensagem à ponte (arquitetura, não design).

## 9. Segunda checagem e Olhar de fora (rodada 2)

**Segunda checagem (minha):** os achados 1 a 5 da rodada 1 continuam; 1 a 3 foram mantidos pelo gestor. Sem fuga da régua nos dois estados novos (mesmas cores, fontes, espaçamentos e botões). Contraste igual ao da seção 5.

**Olhar de fora:** um agente novo, de outro modelo, viu só os prints (11 telas, primeiro pequenas e depois nítidas), sem código nem intenção. Ele entendeu em todas as telas para que serve, que o app não abriu (ou continua aberto, na falha geral), que os dados estão salvos e qual botão usar. O que ele apontou:

| Gravidade | Achado | O que fiz |
|---|---|---|
| Alta | Danificado: "Ele começa vazio" assusta, e "menu … da Estante" não bate com a tela (não há a palavra Estante e o … é só um ícone) | **Corrigido** no texto do danificado (estava liberado para revisão): diz o que o banco guarda, que o backup traz tudo de volta e "menu de três pontos, no alto da biblioteca" |
| Média | Em uso: "Feche esse programa" sem dizer qual | **Corrigido:** o texto diz que em geral o programa solta o arquivo sozinho, pede para esperar um minuto e, se não adiantar, reiniciar |
| Baixa | O rótulo "área de trabalho do Windows (simulada)" confunde | **Corrigido:** tirado dos prints |
| Alta | Não reconhecido: a mesma expressão "menu … da Estante" | **Aplicado** após "Aplicar os quatro" do gestor (texto na seção 3) |
| Alta | Atualização falhou: "falhou no meio" ao lado de "Nada foi alterado" soa contraditório | **Aplicado** após "Aplicar os quatro" do gestor (texto na seção 3) |
| Alta | Segunda instância: o Gerenciador de Tarefas não avisa que algo pode se perder | **Aplicado** após "Aplicar os quatro" do gestor (texto na seção 3) |
| Alta | Precisa fechar: não diz o que acontece com a nota em edição | **Aplicado** após "Aplicar os quatro" do gestor (texto na seção 3) |
| Média | Termos técnicos (WebView2 Runtime, Evergreen Bootstrapper, alexandria.db, %LOCALAPPDATA%) | Mantidos: são os nomes exatos que a pessoa vai procurar na página da Microsoft e no Explorer. Já estavam na decisão "textos como estão" |
| Média | Versão mais nova: não diz onde baixar | Mantido: o app não tem página própria nem rede (ARCHITECTURE 6.x). Não há endereço para dar |
| Média | Janelas de banco são parecidas na miniatura | Mantido: consistência intencional; o título diferencia |
| Baixa | Faixa do topo vazia; "Abrir pasta de logs" parece link | Mantidos (achado 2 e receita do botão fantasma, decisões do gestor) |
| Fora do escopo | Textos cortados na Estante e ícones sem rótulo no Leitor | São do protótipo do G3 visto em 1280 × 768; não mexi |

**Rodadas:** uma, como a skill pede por padrão. As correções mexeram só em textos de dois estados, sem mudar a estrutura; não rodei uma segunda.

## 10. Especificação para implementação (Demeter e Hefesto)

Ordem: estilo de janela (o spike E3-S1 já validou o WindowChrome, DEC-026) → janelas de partida → diálogo de falha geral → véu no viewer. Não há plano B: se algo do WindowChrome regredir, avisar a Orochi antes de mudar a seção 4.

### 10.1 Recursos (XAML)
- Cores: as da régua (`noite`, `pedra`, `poco`, `linha`, `marmore`, `tinta2`, `tinta3`, `ouro`, `ouro-tinta`, `terracota`). Única cor nova: `terracota-press` #BF6A50, só no Fechar pressionado.
- Fontes: título `Bahnschrift SemiCondensed` 20; nome na faixa `Bahnschrift SemiCondensed` 12, caixa-alta, espaçamento +16%; texto `Segoe UI` 13 (log 12). Plano B de fonte da régua vale aqui também.
- Glifos de janela, numa caixa de 10 × 10 DIP, com `SnapsToDevicePixels=True` e `UseLayoutRounding=True` (spike E3-S1 3.7: `Path` de traço 1 borra a 125%; `Rectangle` de 1 DIP fica nítido):
  - Minimizar: `Rectangle` 10 × 1 em y = 5, preenchido com a cor do glifo (medido no spike).
  - Maximizar: quatro `Rectangle` de 1 DIP (topo, base, esquerda, direita) formando o quadrado 10 × 10, ou um `Border` 10 × 10 com `BorderThickness=1`. **[conferir nitidez a 125%; o spike mediu só a linha horizontal]**
  - Restaurar: quadrado de 8 × 8 em (0,2) + os dois lados visíveis do quadrado de trás (topo de (2,0) a (10,0) e direita de (9,0) a (9,8)), tudo em `Rectangle` de 1 DIP. **[conferir a 125%]**
  - Fechar: `Path` `M0.5,0.5 L9.5,9.5 M9.5,0.5 L0.5,9.5`, `StrokeThickness=1` (diagonais: serrilhado suave aceito).

### 10.2 Estilo de janela (um só, reutilizado)
- `WindowChrome`: `CaptionHeight=32`, `ResizeBorderThickness=6`, **`GlassFrameThickness=1`** (confirmado no spike: sombra do Windows igual à de janela comum), `CornerRadius=0`, `UseAeroCaptionButtons=False`. `WindowStyle` normal (mantém Alt+Espaço e Snap).
- Borda 1 px `linha`. Quando maximizada, **margem = 2 × `SystemParameters.WindowResizeBorderThickness`** em todos os lados (a 125%: 3,2 DIP × 2 = 6,4 DIP); a borda de 1 px some na maximizada. Medido no spike: com 1x o Fechar ficava 4 px fora da tela; com 2x, 0 px.
- Botões 46 × 32 com `WindowChrome.IsHitTestVisibleInChrome=True`, `Focusable=False`, `AutomationProperties.Name` (Minimizar, Maximizar/Restaurar, Fechar). Estados e cores na seção 4; `Window.IsActive=False` → glifos `tinta3`.
- Variante **principal**: fundo `noite`, nada à esquerda, três botões. O conteúdo atual (barra da Estante/Leitor do G3) fica abaixo, sem mudança.
- Variante **pequena**: fundo `pedra`, à esquerda a marca 16 (desde 2026-12-14 o farol: torre tinta2/mármore com a janela ouro; inativa = torre tinta3 e a luz apagada; ver `icone/MARCA.md` 4.3) + "ALEXANDRIA", só Fechar. `ResizeMode=NoResize`, `SizeToContent=Height`, largura 480 (400 na segunda instância), `WindowStartupLocation=CenterScreen`, `ShowInTaskbar=True`, ícone do app.
- WebView2: **afastado 6 px** das bordas da janela (sobra em `poco`); confirmado no spike, a janela redimensiona pelas bordas com o Leitor aberto.
- **Sem plano B DWM** (descartado no spike, DEC-026: barra preta e só antes do 1º `Show`).

### 10.3 Janela de partida (substitui `AvisoDeInicializacaoWpf`/`MessageBox`)
- Recebe um modelo: título, parágrafos (cada um com papel `texto` tinta2 ou `firme` mármore), `url` opcional, `mostrarLog` e as ações. Conteúdo com margem 8/24/24/24; parágrafos com espaço 12; ações no rodapé com 24 de espaço acima e 8 entre botões; fantasma à esquerda.
- Textos e ações: tabela da seção 3, palavra por palavra. A versão (`1.0.0`) vem do assembly.
- Caminho do log: `%LOCALAPPDATA%\ALEXANDRIA\logs` escrito assim, sem expandir. Com `ALEXANDRIA_RAIZ_DE_DADOS`, mostra a raiz da variável (só em dev).
- "Copiar endereço": `Clipboard.SetText(url)`; o rótulo vira "✓ Copiado" por 2 s (`LiveSetting=Polite`). Não abrir navegador.
- "Abrir pasta de logs": `explorer.exe` na pasta resolvida (cria se faltar); se falhar, esconde o botão e o caminho fica escrito.
- Teclado: Enter = botão com foco (`IsDefault`), Esc = Fechar (`IsCancel`). Foco inicial conforme critério 6.
- Mapeamento de causas: tabela "Mapeamento com o código atual" (seção 3), incluindo os motivos novos `BancoDanificado` e `BancoEmUso`. Pastas e Log usam a mesma janela, com o texto atual e só Fechar.

### 10.4 Falha geral
- `DispatcherUnhandledException`: registrar e mostrar `geral-continua` (Continuar) ou `geral-fecha` (Fechar encerra o app). Hefesto decide o critério. `AppDomain.UnhandledException`: só log.
- O diálogo é uma janela modal filha (variante pequena sem faixa de nome; corpo do Diálogo da régua, 440, `sombra-2`). Véu WPF rgba(5,9,15,.6) sobre as áreas WPF da janela principal (abaixo da faixa de título).
- No Leitor, mensagem nova na ponte `{"tipo":"veu","ativo":true|false}`: o viewer pinta o mesmo véu em HTML sobre a página. Se a ponte falhar, segue sem véu.

### 10.5 Aceite
Critérios 1 a 12 da seção 6, com prints a 100% e a 125%, comparados com `prints/`.
