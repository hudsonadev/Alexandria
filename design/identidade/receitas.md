# Receitas do projeto — ALEXANDRIA

> Arquivo do projeto, copiado do modelo da skill deslop em 2026-12-07. Transcreve a **Rota A · Alexandria à noite**, escolhida pelo gestor. Toda tela nova sai daqui.
> Protótipo de referência: `design/alexandria/prototipo.html`. CSS: `design/alexandria/alexandria.css`.

## Ideia
A sala de leitura de Alexandria à noite: céu azul-noite, pedra e **uma luz só**, a da lâmpada (ouro). O ouro aparece só em ação principal, progresso e no que a pessoa marcou (marcador, destaque, nota). O resto fica na penumbra.

## Paleta

| Token | Hex | Papel | Contraste |
|---|---|---|---|
| `noite` | #0E1726 | canvas | — |
| `pedra` | #16213A | superfície (faixa Continuar, menus, diálogos, avisos) | — |
| `poco` | #0A111D | rebaixo: entorno da página, campos | — |
| `linha` | #26324D | divisórias, prateleira, bordas | — |
| `marmore` | #EDE6D6 | texto 1 | 14,5:1 noite · 12,9:1 pedra |
| `tinta2` | #B7AE9C | texto 2 | 8,2:1 noite · 7,3:1 pedra |
| `tinta3` | #9A9484 | texto 3, meta, desabilitado | 5,9:1 noite · 5,3:1 pedra · 6,3:1 poço |
| `ouro` | #D9A441 | ação principal, progresso, foco, marcas do usuário | 8,0:1 noite · texto `ouro-tinta` #1A1406 sobre ouro 8,1:1 |
| `terracota` | #D9785B | erro, apagar, Fechar da barra de título com o mouse em cima | 5,2:1 pedra · #1A1406 sobre terracota 5,9:1 |
| destaque no PDF | rgba(217,164,65,.40) | trecho destacado | texto preto sobre o véu > 12:1 |
| busca no PDF | contorno #0E1726 1,5 px · atual com véu rgba(14,23,38,.16) | ocorrências | ouro nunca é usado na busca |
| seleção no PDF | rgba(59,111,216,.28) | seleção do sistema | — |

## Fontes (todas vêm no Windows 10; nada para instalar ou embarcar)

- **Display:** Bahnschrift SemiCondensed. Título 32/400 · título do leitor 17/400 · título de diálogo 20/400 · rótulo 12/500 em CAIXA-ALTA com +14–16% de espaçamento.
- **Texto:** Segoe UI. Texto 14/400 · item 13/600 · meta 12/400 com algarismos tabulares.
- No máximo dois pesos por tela. Sem serifa na interface: a serifa da página é do próprio PDF.
- **Plano B (risco 2, obrigatório testar no G4):** Bahnschrift é **fonte variável**. O WPF não lê eixos variáveis; ele só enxerga as instâncias nomeadas que o Windows registra como famílias ("Bahnschrift SemiCondensed", "Bahnschrift SemiBold SemiCondensed" etc.).
  1. **Teste (5 min, no app da PoC-1):** `FontFamily="Bahnschrift SemiCondensed"` num TextBlock. Compare a largura com `FontFamily="Bahnschrift"` (o condensado é cerca de 10% mais estreito).
  2. **Se falhar → B1:** `Bahnschrift` na largura normal, com tamanhos −2 px (título 30) e o mesmo espaçamento. Prévia em `design/alexandria/doses.html` (seção Plano B). É a mesma família, então muda pouco.
  3. **Se Bahnschrift não carregar de jeito nenhum → B2:** Segoe UI Semibold em caixa-alta para rótulos e Segoe UI Light para títulos. Perde-se o eco das inscrições.
  - Embarcar fonte externa só com aprovação do gestor (nova dependência).

## Superfícies

- Um raio só na UI: **2 px** (pedra cortada). Exceções: capa 0, losango da régua.
- Sombra só no que flutua (capa em destaque, menu, diálogo, barra de seleção, gaveta), tingida de noite e nunca glow:
  - `--sombra-1: 0 8px 20px -6px rgba(3,6,12,.85)` (menu, barra de seleção, capa em destaque)
  - `--sombra-2: 0 16px 40px -12px rgba(0,0,0,.9)` (diálogo, gaveta)
- Profundidade: poço < noite < pedra. No máximo 3 níveis.
- **Prateleira: estante de madeira** (aprovada em 2026-12-09, DEC-025; antes era a linha de 2 px `linha`). Cada fileira é um andar: tábua de madeira sob as capas, uma lira de cada lado, poste entre os andares, cornija no topo, base no fim, hera no alto à esquerda e na base à direita. Rótulos abaixo da tábua, sobre a noite. Abaixo de 1200 px: só tábuas e base. Medidas, peças e ordem de desenho: `design/alexandria/estante-madeira/ESTANTE-MADEIRA.md` seção 3; recortes em `design/alexandria/estante-madeira/assets/` (imagem de autoria do gestor, `design/alexandria/estante-com-lira.jpeg`).
- Diálogo: pedra, borda `linha`, sombra-2, véu da janela rgba(5,9,15,.6) (sem blur).

## Cenário da Estante (não é efeito)
- **Madeira da estante** com tratamento "noite" gravado nos PNG: saturação ×0,8, ganho ×0,9 (lira ×0,79), realces comprimidos (luminância máx. ~0,56), 8% de `noite` misturada; hera saturação ×0,5, ganho ×0,7, 16% de noite. Madeira média #573B29 (4,5:1 do ouro), realce #897964, hera #374330.
- **Regra:** a madeira não brilha, não anima e nunca usa ouro; texto nunca sobre ela. Por isso ela não conta como segundo efeito temático (exceção registrada em `gosto.md`).

## Efeito temático (um só)
- **Feixe de luz:** `linear-gradient(112deg, rgba(217,164,65,.11) 0%, rgba(217,164,65,0) 42%)` sobre a pedra, só na faixa "Continuar". É a exceção registrada em `gosto.md`.
- **Marca (2026-12-14, substitui a esfera armilar):** o farol, uma luz só. Regras na seção *Marca* abaixo.
- **Dose de acabamento: Média** (escolhida em 2026-12-07; classe `d2`, padrão do protótipo):
  - Feixe a 14% (`rgba(217,164,65,.14)` até 46%) na faixa Continuar.
  - **Grão de papiro:** ruído fractal (baseFrequency .85, 2 oitavas, ladrilho 180 px), cor mármore, **alfa 0,05**, só no fundo da faixa Continuar e do painel "Nesta leitura". Nunca em diálogo, menu, aviso, página do PDF nem atrás de texto corrido. Com 0,07 o pior pixel derrubava tinta3 e terracota abaixo de 4,5:1.
  - **Sombra das capas na prateleira:** `0 6px 10px -6px rgba(0,0,0,.75)` + borda de luz `inset 1px 0 0 rgba(255,255,255,.08)`. Prateleira com filete `0 1px 0 rgba(237,230,214,.05)`.
  - **Página do Leitor:** sombra deslocada `10px 14px 36px -14px rgba(0,0,0,.95)`.
  - Contraste no pior pixel (cálculo sobre a cor misturada):
    - Painel (noite + 5% mármore): mármore 12,65 · tinta2 7,15 · tinta3 5,20 · terracota 5,08 · ouro 6,99.
    - Pedra + 5% mármore: mármore 11,34 · tinta2 6,41 · tinta3 4,66 · terracota 4,56 · ouro 6,27.
    - Faixa Continuar no ponto mais forte do feixe sob o texto (≈10% ouro + 5% mármore): tinta2 5,38 · ouro 5,26 · **tinta3 3,91 (reprova)**. Por isso, na faixa Continuar, o rótulo CONTINUAR e "Lido ontem…" usam tinta2, nunca tinta3.
- **No WPF (nota de viabilidade):**
  - Grão: PNG de ruído 180×180 pré-gerado como `ImageBrush` com `TileMode=Tile` e `Opacity=.05` atrás do conteúdo; não gerar ruído em tempo real.
  - Sombras: `DropShadowEffect` desliga o ClearType do texto dentro do elemento. Aplicar a sombra só num `Border` irmão, atrás da capa ou do diálogo, nunca no contêiner do texto. Na grade com muitas capas, preferir um PNG de sombra (9-slice) a um efeito por capa.
  - A sombra da página fica no WPF, num `Border` atrás do WebView2; o PDF.js desenha a página sem sombra.

## Marca (aprovada em 2026-12-14; "B e trocar a esfera")

O Farol de Alexandria em três andares de pedra com **uma luz só** no alto. Especificação completa: `design/alexandria/icone/MARCA.md`. Fonte: SVG em `design/alexandria/icone/final/svg/` (PNG em `final/png/` são derivados).

- **Duas formas:** *ícone do sistema* (placa azul-noite `#0E1726` com cantos cortados e filete interno `#33405F`, torre por cima) para .exe, .ico, barra de tarefas, Explorer, menu Iniciar e instalador; *marca do app* (só a torre, sem placa) dentro das telas.
- **Cores da marca do app:** base e andares tinta2, cornijas/lanterna/telhado mármore, **janela da lanterna ouro**. Só cores da paleta. O ícone do sistema usa ainda `#D3CBB9` no andar do meio de 32 para cima (volume na direção da luz).
- **Onde o ouro pode aparecer:** só na janela da lanterna. Nada de contorno, brilho, halo ou feixe saindo do farol. A marca não brilha nem anima.
- **Tamanhos:** dentro do app, só **24** (barra da Estante) e **16** (faixa das janelas pequenas), cada um com desenho próprio na grade de pixels; nunca esticar um no outro; **mínimo 16 px**. Ícone do sistema: 16, 20, 24, 32, 40, 48, 64, 256, cada um com desenho próprio.
- **Fundo:** a marca do app vai só sobre `noite` ou `pedra`. Sobre fundo claro (Explorer, barra clara, cabeçalho do Inno), só o ícone com placa, nunca a torre solta. A torre solta grande (`alexandria-simbolo.svg`) só sobre azul-noite.
- **Janela pequena inativa:** torre tinta3 e a luz apagada (janela da lanterna na cor `pedra`). Barra da Estante não muda com a janela inativa.
- **Acessibilidade:** decorativa (o nome está escrito ao lado). Fora da árvore de automação, não focável, sem `AutomationProperties.Name` próprio.
- **Onde a marca fica:** barra da Estante (24 + "ALEXANDRIA" display 15 mármore, vão 12) e faixa de 32 das janelas pequenas (16 + "ALEXANDRIA" rótulo 12 tinta3, vão 8). Não fica na barra de título da janela principal, no Leitor, na estante vazia, em diálogos, menus nem avisos.

## Componentes

- **Barra da Estante (56):** marca (farol 24) · busca (360, Ctrl+F) · ordenação (fantasma) · Importar PDF (secundário; vira principal só na estante vazia) · menu … (backup, restaurar, pasta, data do último backup; ver *Menu … (backup)*).
- **Faixa Continuar (184):** capa 100×144 com sombra-1 · rótulo CONTINUAR · título 32 · autor · trilho 320×2 (parte lida em ouro, 4 px) · "p. X de Y" · "Lido ontem, 22:40". O item inteiro abre o livro; não há botão "continuar" separado.
- **Capa na grade (1.0.0; na 1.1.0 vale a seção *Capa do livro*):** 120×168, dado do PDF, em pé sobre a tábua (invade 4 px da face de cima), com sombra de contato em bitmap (sem `DropShadowEffect`). Cor da capa pelo Id do livro (estável ao editar o título). O progresso é um filete ouro de 3 px na base. **Hover:** contorno 1 px `tinta3` com 2 px de afastamento. **Pressionado:** capa a 92%. **Foco:** contorno ouro 2 px + filete `poço` de 1 px por fora (para ler sobre a tábua). **Capa pendente** (importando/na fila): fundo `pedra`, filete interno tracejado, sem texto na capa; legenda = nome do arquivo com extensão, Segoe 13/400 tinta2, e "Importando · 62%" ou "Na fila"; ao entrar, troca para a cor do livro com fade de 200 ms. Rótulo: título 13/600 (2 linhas) e autor 12 tinta3. Estados no lugar do autor: "Importando · 62%" e "Na fila" (capa a 45%), "Digitalizado · sem busca" com ícone de lupa cortada (tinta2). Capa recém-importada citada num aviso recebe o foco (contorno ouro) e a estante rola até ela.
- **Realce de hover/pressionado:** mármore #EDE6D6 por cima (botões 8%/14%; faixa Continuar 4%). Nunca branco puro.
- **Arrastar PDFs sobre a estante cheia:** véu rgba(5,9,15,.72) na área da estante, contorno tracejado ouro a 16 px e "Solte para importar" (pedra, sombra-1, ícone ouro). Na estante vazia, o alvo tracejado fica ouro.
- **Botões (32 de altura):** principal = fundo ouro, texto ouro-tinta, 600. Secundário = contorno ouro. Fantasma = texto tinta2. Perigo = fundo terracota, texto ouro-tinta (ação que apaga arquivo). Perigo-contorno = borda e texto terracota (ação que apaga dados do app: remover, restaurar). Ícone = 32×32, tinta2, ativo em ouro. Um botão principal por estado.
- **Campo:** poço + linha, raio 2. Foco = borda ouro. Rótulo sempre visível em diálogos. Desabilitado = tinta3, com o motivo escrito no lugar do placeholder.
- **Foco de teclado:** contorno 2 px ouro com 2 px de afastamento, em tudo que é focável (capa, botões, itens do painel).
- **Menu:** pedra, linha, sombra-1, largura 220, atalhos em tinta3, ação destrutiva em terracota e por último. **Item desabilitado:** texto e atalho na **cor tinta3** (inclusive o destrutivo, que perde a terracota), **nunca opacidade**; o motivo vai numa linha 12 tinta3 no fim do menu (uma só para os itens que ele explica). Motivo (gestor, 2026-12-12): tinta3 sobre pedra = 5,29:1; a opacidade .45 levaria o texto a 3,70:1 (mármore), 2,56:1 (tinta2) e 2,05:1 (terracota).
- **Diálogo:** 420–480 de largura, título display 20, consequência escrita, botão padrão (Enter) = o menos destrutivo.
  - **Que apaga:** a perda vem antes das opções, em mármore ("Nas duas opções, os 3 destaques e 1 nota… são apagados de vez"). Opções em rádio (16 px, marcado = anel ouro de 5 px), a segura vem marcada. O botão final nomeia a ação ("Remover", "Remover e apagar o PDF") e muda de perigo-contorno para perigo quando o arquivo também sai.
  - **Restaurar:** caminho do arquivo, contagens atual × backup, "Isso não pode ser desfeito." em linha própria, botões Fazer backup antes (secundário, à esquerda) · Cancelar (secundário, com foco) · Restaurar (perigo-contorno). *Revisto em 2026-12-12: ver "Restaurar (revisto)".*
  - **Erro de importação:** título "Não deu para importar “arquivo”", motivo, "Ele não entrou na biblioteca.", o que fazer; Mostrar na pasta (fantasma) · OK.
  - **Duplicata:** "“Título” já está na biblioteca", "Os outros arquivos esperam sua resposta." (só se falta 1 ou mais arquivo), caixa "Fazer o mesmo com os próximos repetidos desta importação" (só se faltam 2 ou mais; sem contagem nem nomes, DEC-023), Importar outra cópia (secundário) · Pular (principal). "Faltam" = arquivos desta importação ainda não copiados depois do atual.
- **Progresso de importação:** ocupa o lugar do botão Importar PDF na barra: "Importando 2 de 5", trilho 96×2 ouro, "Parar importação" (fantasma; dica: os que já entraram ficam). O % fica só na capa que está entrando.
- **Aviso (toast):** pedra com filete ouro à esquerda (ou terracota para erro), **canto inferior direito** (32/24 px). Some em 6 s; com ação, fica até ser fechado. Textos: o que aconteceu na 1ª linha, consequência na 2ª ("O PDF foi para a Lixeira do Windows."; "Dá para ler, marcar e anotar a página; só não dá para buscar nem destacar trechos."). Backup salvo mostra o caminho completo e "Mostrar na pasta". Resumo de importação só quando houve pulados ou falhas: "Importação concluída: N entraram, M pulados" e os nomes na 2ª linha; fica até ser fechado. Remoção usa ícone de lixeira.
- **Barra do Leitor (52):** Biblioteca (voltar) · título · página X de Y (campo) · zoom · busca ("Buscar neste livro"; ativa: termo, "3 de 7 neste livro", ↑ ↓; em PDF digitalizado, desabilitada com "Sem busca: PDF digitalizado") · marcador (ouro quando a página está marcada) · painel. **Busca (E5-4, aprovado em 2026-12-12):** campo 280 (240 abaixo de 1200); contagem dentro do campo, 12 tinta2 com algarismos tabulares: "23 neste livro" antes do Enter, "3 de 7 neste livro" ("neste livro" só ≥ 1200 e N < 1.000), "Nenhuma ocorrência" (tinta3), "Buscando…" só depois de 300 ms (tinta3, sem girar), "Falhou" (terracota) no banco indisponível; setas ↑ ↓ só quando há ocorrência; borda ouro = foco do campo. Desabilitado com o motivo: "Sem busca: PDF digitalizado", "Busca ainda não preparada", "Sem busca: não deu para preparar"; Ctrl+F leva o foco a ele e abre a dica (Popup WPF, pedra, sombra-1, 320, 12 px). Textos: `design/alexandria/busca-no-leitor/BUSCA-NO-LEITOR.md` seção 5.
- **Página:** PDF ajustado à altura, sobre o poço, com sombra-1.
- **Barra de seleção:** pedra, sombra-1, "Destacar | Anotar".
- **Pino de nota:** quadrado ouro de 22 px na margem esquerda da página, na altura do trecho.
- **Painel "Nesta leitura" (340):** filtros (Tudo · Marcadores · Destaques · Notas, com contagem). Com busca ativa vira duas abas: "Resultados N" (página + trecho com o termo em negrito; atual com filete mármore à esquerda) e "Marcas e notas". Nota em edição: campo poço, rodapé Excluir nota (terracota; confirma na própria linha: "Excluir esta nota?" Excluir em perigo-contorno · Manter secundário com foco) · ✓ Salvo (tinta3, não é botão) · Pronto (secundário). Itens agrupados por página (rótulo caixa-alta, "esta página" em ouro), citação com filete ouro, nota em mármore, "+ Nota nesta página". Abaixo de 1180 px de janela vira gaveta que **empurra** a página (DEC-026): o WebView2 encolhe, a página refaz o layout uma vez na mesma posição, sem animação contínua. **Aba Resultados (E5-4, aprovado em 2026-12-12):** uma linha por ocorrência (o N conta ocorrências, DEC-042); trecho Segoe 13 tinta2 até 2 linhas, "…" quando o trecho começa ou termina no meio; marca principal 600 mármore, outras marcas 600 tinta2; atual com filete mármore. Linhas 12 tinta3 para: lista cortada ("Mostrando as primeiras 200 de N ocorrências (em P páginas)."; no fim, o alcance das setas e o que fazer), consulta longa, páginas sem texto, ocorrência não mostrada na página. Sem resultado: frase 13 mármore + uma dica 12 tinta3. A lista mostra no máximo 200 (DEC-042). A gaveta **nunca abre sozinha** com a busca; o botão do painel/F9 abre direto em Resultados.
- **Régua do livro (28):** trilho 2 px. Lido = tinta3. Marcador = traço ouro vertical. Destaque/nota = losango ouro. Busca = tique tinta2 (um por página com ocorrência no livro inteiro, mesmo com a lista cortada em 200; aprovado em 2026-12-12). Posição = quadrado mármore. Clicar vai à página. **Dica ao passar o mouse** (pedra, 12 px): "p. 103 · Destaque · clique para ir". Cada marca é focável por Tab/setas e lê o mesmo texto da dica.
- **Resultado de busca na página:** contorno 1 px azul-noite; o atual com fundo azul-acinzentado. Nunca ouro (ouro = marca do usuário). *(E5-4, 2026-12-12)* Com mais de uma palavra na busca, palavras de 1–2 letras não são contornadas. Alto contraste: `forced-colors` com contorno `Highlight` 2 px e a atual com fundo `Highlight`.
- **Ícones:** SVG próprios, traço 1,5, pontas retas, grade 18 (conjunto no protótipo). Exceção: glifos de janela (abaixo).
- **Erro de tela cheia do Leitor (aprovado em 2026-12-10, DEC-029):** substitui a área da página (WebView2 fora da janela, nunca escondido). Bloco de 440 centrado, 56 acima do centro, filete terracota 2 px à esquerda com 24 de respiro. Título display 26 pela causa; parágrafos Segoe 14 tinta2, 12 entre eles; linha firme em mármore ("Nada foi alterado." ou "Os marcadores, destaques e notas deste livro continuam salvos."); botões 24 abaixo, à esquerda, um principal no máximo; perigo-contorno e Detalhes à direita. Barra só com Biblioteca e título. Sem grão nem ícone. Textos: `design/alexandria/leitor-erros/LEITOR-ERROS.md`.
- **Detalhes (recolhível):** fantasma com chevron; aberto: linha `linha` no topo, "Código: x" e "Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs" em 12 tinta3, Copiar ("✓ Copiado" por 2 s) e Abrir pasta de logs. Nunca mostra a mensagem técnica.
- **Avisos dentro do Leitor:** faixa de 32 acima da régua (pedra, filete terracota 2×14, texto 12 mármore + consequência tinta2, X). *(E5-4, 2026-12-12)* Filete **tinta3** quando o aviso não é erro (ex.: ocorrência que o viewer não conseguiu mostrar na página). Campo com erro: borda terracota e mensagem 12 terracota ao lado ("Digite uma página de 1 a 340").
- **Desfazer na linha:** o item excluído vira "Marcador excluído" (13 tinta3) + Desfazer (fantasma 28) por 5 s, com pausa sob o mouse ou o foco.
- **Painel · fora do livro:** seção no fim, rótulo FORA DO LIVRO, uma explicação em 12 tinta3, itens em tinta3 sem ação de ir.
- **Régua · posição marcada:** quadrado de posição cheio de ouro quando a página atual tem marca.
- **Zoom da barra:** − 32 · 4 · texto 48×28 · 4 · + 32.
- **Perda no diálogo de remover:** conta marcadores, destaques e notas.
- **Barra de título (WindowChrome, aprovada em 2026-12-08):** faixa de 32 px acima das barras do G3. Janela principal: fundo `noite`, vazia à esquerda, botões Minimizar · Maximizar/Restaurar · Fechar de 46 × 32. Glifos de janela próprios 10 × 10, traço 1, pontas retas (convenção do Windows; a grade 18 com traço 1,5 fica grossa nesse tamanho). Repouso: tinta2 · janela inativa: tinta3 · mouse em cima: fundo `linha`, glifo mármore · pressionado: fundo `pedra` · **Fechar com o mouse em cima: fundo terracota, glifo ouro-tinta (5,92:1)** · Fechar pressionado: #BF6A50 (4,70:1). Os botões não entram no Tab (Alt+Espaço, Alt+F4). Borda da janela 1 px `linha`; sombra do Windows. Arrastar pela faixa inteira menos os botões. Detalhes e riscos: `design/alexandria/partida/PARTIDA.md`.
- **Janela de partida (substitui o MessageBox):** janela própria de 480 (400 na segunda instância), fundo `pedra`, faixa de 32 com a marca 16 (farol; desde 2026-12-14, antes a esfera) + "ALEXANDRIA" (rótulo 12 tinta3) e só Fechar. Título display 20; causa em tinta2; "Nada foi alterado." em mármore numa linha própria; próximo passo; caminho do log em tinta3 como `%LOCALAPPDATA%\ALEXANDRIA\logs` (sem o nome do usuário). Ações: Abrir pasta de logs (fantasma, à esquerda) · Fechar (secundário, foco). WebView2 ausente: URL num campo selecionável e Copiar endereço (principal; vira "✓ Copiado" por 2 s). Sem grão, sem ícone de estado.
- **Backup e restauração (E6-5, aprovado em 2026-12-12; textos e estados em `design/alexandria/backup-restauracao/BACKUP-RESTAURACAO.md`):**
  - **Progresso de backup:** como o de importação, no lugar de Importar PDF: rótulo BACKUP (display 12 tinta3), etapa (Preparando a cópia · Copiando N de M arquivos · Conferindo N de M arquivos · Concluindo; abaixo de 1200 px sem a palavra "arquivos"), trilho 96×2 ouro com pesos 5/70/23/2, sem estimativa de tempo, Cancelar (fantasma; some em Concluindo; dica "Para o backup e apaga o arquivo incompleto"). Durante o backup (e enquanto a restauração é preparada ou espera o reinício), importar, remover, **editar informações** (revisão 2026-12-12: a lógica bloqueia), fazer backup e restaurar ficam indisponíveis, com o motivo "Indisponível até o backup terminar" (ou o do estado, BACKUP-RESTAURACAO.md 17.2); marcar, destacar, anotar e abrir continuam; arrastar mostra "Espere o backup terminar para importar" com contorno tinta3.
  - **Menu … (backup):** largura 300. "Fazer backup" com o destino lembrado embaixo (12 tinta3), "Fazer backup em outra pasta…", "Restaurar backup…", "Abrir pasta da biblioteca"; meta "Último backup: …" ou "Nenhum backup ainda". Sem pasta lembrada, "Fazer backup" abre o seletor de pasta do Windows.
  - **Backup salvo:** aviso com filete ouro e ícone de backup, título · caminho (nome real `ALEXANDRIA-AAAA-MM-DD-HHMM.alexandria-backup`) · resumo; Mostrar na pasta · X. Com PDFs ausentes ou que mudaram: "Ver quais" abre a lista.
  - **Aviso de erro de backup:** filete terracota, sem ícone, "O backup não foi feito: <causa>" + ação; Tentar de novo e/ou Escolher outra pasta… (só Escolher outra pasta quando tentar de novo não resolve, ex.: FAT32); fica até ser fechado.
  - **Restaurar (revisto):** tabela Agora × No backup (Livros, Marcadores, Destaques, Notas), "A biblioteca atual é substituída pela do backup. O que não estiver nele é apagado." (mármore), avisos de versão anterior e de PDFs ausentes (só a contagem: "2 livros do backup estão sem o PDF. Eles voltam com as anotações, mas sem as páginas."), "Isso não pode ser desfeito."; o "Fazer backup antes" e o preparo acontecem dentro do mesmo diálogo, sem mudar o corpo ("A pergunta de restaurar continua aqui depois." + Cancelar o backup). "Conferindo o backup…" só depois de 300 ms. Recusas no padrão de "Erro de importação" com "Nada foi alterado." em mármore.
  - **Reinício:** "Reiniciando para concluir a restauração" (sem botão, ≥ 1,5 s); se falhar, diálogo com Fechar o ALEXANDRIA (secundário, foco) · Cancelar a restauração. "Restaurado: N livros do backup de …" só na volta.
  - **Avisos da volta:** ficam até a pessoa dispensar (guardados até a Estante mostrá-los). Ouro no sucesso, terracota na falha. "Seus livros foram mantidos" só quando o código garante. Caminho para tentar de novo: "pelo menu de três pontos, no alto da biblioteca". `dados.anterior`: mandar **mover** a pasta para fora, nunca apagar.
  - **Livro sem o PDF na Estante:** legenda com ícone `sempdf` (página cortada) + "Sem o PDF" (12 tinta2), como "Digitalizado · sem busca". Abrir leva ao erro A-01.
  - **Falha de partida da restauração:** janela de partida com título "A restauração não terminou", "Nada foi apagado e nenhuma biblioteca vazia foi criada." em mármore, a pasta onde estão os dados e o passo para voltar a usar (variante pela pasta que existe); Abrir a pasta do ALEXANDRIA (fantasma) · Fechar (foco).
  - **Ícones novos:** `restaurar` (seta circular) e `sempdf` (página cortada), grade 18, traço 1,5.
- **Falha geral:** Diálogo da régua dentro da janela principal ("O ALEXANDRIA encontrou um erro" · Continuar, ou "O ALEXANDRIA precisa fechar" · Fechar). No Leitor, o véu sobre a página é pintado em HTML pelo viewer.
- **Lacunas do E7-5 (aprovado em 2026-12-14, DEC-049; textos e estados em `design/alexandria/e7-5-lacunas/E7-5-LACUNAS.md`):**
  - **Faixa de aviso com ações (2 linhas):** variante da faixa de 32 do Leitor, acima da régua: pedra, borda de cima `linha`, filete terracota 2×34, linha 1 em mármore e linha 2 em tinta2 (12), ações fantasma 28 à direita e X (ícone 28, tinta3). Altura 58; com coluna < 760 px as ações descem para uma 2ª linha (96). Empurra a página como a faixa de 32. Não rouba o foco (anúncio Polite); entra no F6 entre página e régua. Uso: arquivo alterado.
  - **Arquivo alterado:** o livro abre na hora; conferência em segundo plano sem nada na tela; se mudou, a faixa acima volta em toda abertura até o X, que vale para aquela versão do arquivo. Selo na legenda da Estante no lugar do autor, como "Sem o PDF": ícone `alterado` + "PDF alterado" (12 tinta2), enquanto o arquivo for diferente do importado.
  - **Ícone novo `alterado`:** a página do `sempdf` sem o corte, com uma linha ondulada dentro (grade 18, traço 1,5): `M4.5 2.5h6l3 3v10h-9zM10.5 2.5v3h3M6.5 11.5l1.5-1.5 1.5 1.5 1.5-1.5`.
  - **Desfazer na linha vale também para destaque sem nota:** "Destaque excluído" + Desfazer, 5 s com pausa; o trecho sai da página na hora e volta ao desfazer. Destaque com nota mantém a confirmação na linha (sem desfazer).
  - **Nota não salva:** rodapé "Descartar…" (terracota fantasma) · "Não salvo" (terracota), sem Pronto; bloco abaixo com linha 12 tinta2 e Tentar de novo · Copiar o texto (fantasma 28; "✓ Copiado" 2 s). Descartar confirma na linha (padrão de "Excluir esta nota?": pergunta 12 mármore, consequência 12 tinta2, Descartar perigo-contorno · Manter secundário com foco). Uma ação terracota por estado.
  - **Janela de fechar com nota não salva:** variante pequena da janela de partida (480, pedra, faixa de 32 com a marca 16 e Fechar), título display 20, causa tinta2, perda em mármore; Fechar sem a nota (perigo-contorno, esquerda) · Copiar e fechar (secundário) · Voltar à nota (principal, foco; Esc e X = Voltar à nota).

## Capa do livro (1.1.0, aprovada em 2026-12-17)

Fonte: `design/alexandria/capa-do-livro/CAPA-DO-LIVRO.md` (Orochi, aprovada pelo gestor). Esta receita substitui a capa desenhada de 120 × 168 como capa principal da Estante. A capa desenhada continua como reserva.

- **Altura e largura:** altura fixa 168 na grade. Largura = arredondar(168 × razão da página), presa entre 100 e 132. Razão = largura ÷ altura da página escolhida, em pontos, com a rotação aplicada. Dentro da faixa, a imagem preenche a caixa (sem distorção e sem recorte). Fora da faixa (página mais larga que 132/168 ou mais estreita que 100/168), a largura fica no limite e a página aparece inteira (`Stretch="Uniform"`), apoiada embaixo e centrada, sobre `poço`.
- **Medidas por lugar:** grade 168 (100 a 132; desenhada 120). Faixa Continuar 144 (86 a 113; desenhada 100). Miniatura em Editar informações 101 (60 a 79; desenhada 72).
- **Fileira:** coluna de 132 + vão mínimo de 40 = passo de 172. Colunas = ⌊(útil + 40) ÷ 172⌋. Capa alinhada à esquerda da coluna, com a legenda (área de 120) no mesmo x. Fim da fileira e lira direita: x0 + n × 172 − 40. Sombra de contato: largura da capa + 32, deslocada 16 à esquerda.
- **Continuar:** vaga fixa de 113 × 144, alinhada à esquerda e embaixo. O texto começa sempre em x = 177 (32 + 113 + 32).
- **Camadas, de baixo para cima:**
  1. `poço` (aparece só fora da faixa).
  2. Imagem da página.
  3. Véu de noite: `Rectangle Fill="#140E1726"` (noite a 8%), só sobre a imagem.
  4. Lombada: faixa de 6 px à esquerda, `#4D000000` até transparente.
  5. Luz: 1 px `#14FFFFFF` em cima e à esquerda.
  6. Progresso (só se maior que zero), acima do véu: trilho `poço` de 4 px na base, na largura toda; filete `ouro` de 3 px apoiado embaixo, com a largura da porcentagem lida. Concluído: filete na largura toda.
- **Capa desenhada (reserva):** como hoje, largura fixa, sem véu, com o mesmo trilho de progresso.
- **Contraste:** o trilho é obrigatório. O filete ouro sobre imagem clara dá 1,91:1 (branco com véu) e 1,14:1 (amarelo com véu). Por isso há sempre 1 px de `poço` entre o filete e a imagem. Números: ouro sobre poço 8,41:1; poço sobre branco com véu 16,02:1; ouro sobre noite (anel de foco) 7,99:1.
- **Estados:**
  - Carregando: capa desenhada no lugar. Do cache, a troca é sem animação. Gerada agora, fade de opacidade de 200 ms; sem fade se o movimento reduzido estiver ligado (`SystemParameters.ClientAreaAnimation` falso). Sem spinner, shimmer ou skeleton.
  - Página 1 só com texto, folha de rosto branca ou em branco: aparece como é, com véu (branco vira `#ECECEE`). Sem aviso e sem regra automática.
  - Falha ao gerar ou tempo esgotado: capa desenhada, sem aviso.
  - PDF alterado: a miniatura fica; o selo "PDF alterado" na legenda é o sinal.
  - Sem o PDF, com cache: imagem fica, "Sem o PDF" na legenda. Sem o PDF e sem cache: capa desenhada (120) e "Sem o PDF".
  - Importando ou na fila: capa pendente (120, sem mudança). Ao entrar, recebe a miniatura com fade de 200 ms.
- **Interação:** foco de teclado: ouro de 2 px a 2 px da capa, com filete `poço` de 1 px a 5 px, na largura da capa. Hover: 1 px `tinta3` a 2 px. Pressionado: opacidade 0,92. Vão mínimo de 40 com anel de foco deixa 34 px ou mais de parede.
- **Menu do Leitor** (botão direito na página, ou Shift+F10 / tecla Menu com foco na página): pedra, borda de 1 px `linha`, sombra-1, largura 260, padding vertical 4. Item de 32 de altura, padding 0 12, ícone 18 + gap 10, texto 13 `marmore`; em foco ou mouse, fundo `#14EDE6D6`. Item: "Usar esta página como capa" (ícone `capa`). Se a página já é a capa: "Esta página é a capa", desabilitado em `tinta3`. Esc fecha e o foco volta à página.
- **Aviso depois de escolher:** padrão do aviso da Estante (filete ouro de 3 px à esquerda, `pedra`, sombra-1), canto inferior direito, 24 px acima da régua, some em 6 s, sem ação, `role=status`. Texto: "A página N agora é a capa deste livro." e "Para voltar à página 1: Editar informações, na Estante." Sem "Desfazer".
- **Editar informações:** seção "Capa" no topo do diálogo (largura 480), separada por 1 px `linha`, com 16 px acima e abaixo. Miniatura em coluna de 80 (altura 101), gap 16. Rádios (rótulo "Capa" em 12 `tinta2`; marcado = anel ouro de 5 px; gap 8): "Página 1"; "Página N" com "escolhida no Leitor" (12 `tinta3`, só quando a capa é outra página); "Capa desenhada" com "título e autor". Linha de ajuda (12 `tinta3`): "Outra página: abra o livro, clique com o botão direito na página e escolha “Usar esta página como capa”." Grupo com nome "Capa" (radiogroup); setas trocam a opção; F2 abre o diálogo.
- **Ícone `capa`:** grade 18, traço 1,5, pontas retas: `M4.5 2.5h9v13h-9zM6.5 5h5v5h-5z`.
- **Textos com leitor de tela:** a imagem é decorativa e fica fora da árvore de automação. O nome acessível continua vindo dos dados: "Título, autor, N% lido" (mais "sem o PDF" ou "PDF alterado").
- **Mudanças aprovadas na Estante (8):** imagem com véu no lugar da capa desenhada; largura variável; coluna de 132 com vão de 40; vaga fixa de 113 no Continuar; trilho de progresso; menu no Leitor; seção Capa em Editar informações; ícone `capa`.

## Regras locais

- Espaçamento: 4/8/12/16/24/32. Margem da janela 32 (Estante), 16 (barra do Leitor).
- Grade da Estante (1.0.0; na 1.1.0 vale a seção *Capa do livro*: coluna de 132 com vão mínimo de 40): colunas de 120 com vão de 52. Com a estante de madeira (≥ 1200 px): ⌊(L − 200 + 52)/172⌋, 1ª capa em x 100 (6 em 1280, 7 em 1366, 10 em 1920). Abaixo de 1200: ⌊(L − 64 + 52)/172⌋, 1ª capa em x 32 (5 em 1024). Altura de fileira fixa 284 (legenda em área de 72).
- **Textos da Estante (DEC-025):** título vazio "Escreva um título." · longo "Use até N caracteres." · "Abrindo a biblioteca…" só depois de 300 ms · erro de carga: "Não deu para abrir a biblioteca" + "Nada foi alterado." (mármore) + Tentar de novo (principal) · resumo "Importação concluída: N entraram, M pulados, K falhou/falharam", 2ª linha "Pulados (já estavam na biblioteca): …", 3ª "Falharam: …"; interrompida "Importação parada: …" · sem "Sem autor" na legenda (só placeholder no campo) · ordenação: Lidos recentemente · Importados recentemente · Título (A a Z) · Autor (A a Z).
- Ouro só em ação principal, progresso, foco e marcas do usuário. Nunca em busca nem em decoração. Única exceção: a janela da lanterna na marca (2026-12-14, ver *Marca*).
- Caminhos de arquivo em Segoe UI. A Bahnschrift desenha a barra invertida normalmente; a regra existe para manter a leitura uniforme.
- Tema único (escuro). Tema alternativo futuro = rota B (`design/rotas/rota-b/`), fora do MVP.
