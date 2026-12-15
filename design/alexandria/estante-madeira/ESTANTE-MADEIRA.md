# Estante de madeira — APROVADA (DEC-025, 2026-12-09)

Autora: Orochi · 2026-12-08, revisado em 2026-12-09 · Modo da skill deslop: **Tela**.
**Aprovado pelo gestor** ("Adote tudo", DEC-025): opção A, tratamento "noite", madeira como cenário, janela < 1200 só tábuas, mísulas fora, todas as correções e textos da seção 7, Olhar de fora rodado (seção 9). Imagem de autoria do gestor; versão maior opcional. A Demeter implementa pela seção 10.

- Protótipo: `index.html` (seletor no rodapé; `?s=` vazia · uma · varias · busca · busca-vazia · importando · arrastar · foco · resumo · erro-carga; `&v=inteira` (aprovada) `|tabuas|g3` só para comparar; `&rolar=fim`; `&limpo=1`)
- Comparação lado a lado: `comparacao.html`
- Recortes: `assets/` (gerados por `fonte/gerar_assets.py`; a imagem original **não** é alterada) · medidas em `assets/assets.json`
- Prints (1x, Brave headless, `fonte/prints.sh`): `prints/`

## 1. Decisões e motivo

| # | Decisão | Por quê |
|---|---|---|
| 1 | A imagem entra **recortada em 9 peças** (tábua, ponta, base, ponta da base, lira, poste, 2 heras, sombra), nunca como imagem única | A grade tem 1 a 14 colunas e N fileiras, a janela redimensiona e rola. Uma imagem esticada deformaria a lira e não teria lugar para a 2ª fileira em diante |
| 2 | **Cada fileira é um andar da estante**: tábua de largura total, uma lira de cada lado em pé sobre ela, poste contínuo entre os andares | É o módulo do modelo, repetível. Altura de fileira fixa (284) para a lira ter uma escala só |
| 3 | **Cornija** no topo, **base** grossa no fim; **hera** no alto à esquerda (cornija + 1ª lira) e na base à direita | Mesmo lugar que no modelo: marca onde a estante começa e termina. No meio da rolagem, só madeira |
| 4 | **A estante abraça as capas**: largura = colunas usadas + liras. A sobra da janela fica como parede, à direita | Móvel tem largura; a lira fica sempre a 8 px da capa, não solta no meio da parede |
| 5 | **Mísulas ficam fora** | Sob a cornija cobririam o alto da 1ª e da última capa; sob as tábuas cairiam nas legendas. Lira e hera já carregam o modelo |
| 6 | **Lira refeita sem hera** (topo da coluna direita espelhada + base da coluna esquerda + retoque) | No modelo as duas liras têm hera por cima; repetida em cada andar, a hera viraria papel de parede |
| 7 | **Tratamento "noite" já gravado nos PNG** (sem efeito no WPF) | O realce da madeira do modelo (#F2CE9E) fica a 1,5:1 do ouro e a hera clara a 1,05:1: o ouro deixaria de ser o sinal de ação/progresso/foco |
| 8 | **Texto nunca sobre a ilustração**: legendas ficam abaixo da tábua, sobre a noite; a hera de baixo sobe no máximo 31 px e a folga até a base é 32 | Contraste do texto continua o do G3 (mármore 14,5:1, tinta3 5,9:1 sobre noite) |
| 9 | **Janela < 1200**: vira a opção B (só tábuas e base, margem 32 do G3) | Com liras, 1100 px cairia de 6 para 5 colunas; a hera do alto penduraria sobre a 1ª capa; cornija sem lira fica solta no ar |
| 10 | **Estante vazia** = o móvel inteiro com um andar vazio; a mensagem e o botão ficam dentro do vão (alvo tracejado) | A estante vazia é o desenho do estado; a esfera grande de antes vira redundante e sai |

## 2. Assets (todos PNG com alfa, sRGB, tratamento já aplicado)

| Arquivo | Nativo (px) | Exibição (DIP) | Uso | Bytes |
|---|---|---|---|---|
| `tabua-meio.png` | 480 × 32 | ladrilho 300 × 20, repete em X | tábua de cada fileira e cornija | 17 856 |
| `tabua-ponta.png` | 90 × 32 | 56 × 20 | ponta direita; espelhar (ScaleX −1) para a esquerda | 4 235 |
| `base-meio.png` | 520 × 46 | ladrilho 339 × 30, repete em X | base | 30 091 |
| `base-ponta.png` | 25 × 46 | 16 × 30 | ponta esquerda; espelhar para a direita | 2 020 |
| `lira.png` | 176 × 416 | 80 × 188 | lira da esquerda (com o poste e o pé); espelhar para a direita; um degrau mais escura que as tábuas | 107 140 |
| `poste.png` | 28 × 88 | ladrilho 13 × 41, repete em Y | poste entre um andar e o seguinte | 3 613 |
| `hera-alto.png` | 440 × 410 | 200 × 186 | canto de cima, à esquerda | 210 828 |
| `hera-baixo.png` | 370 × 270 | 168 × 123 | canto de baixo, à direita | 129 553 |
| `sombra-capa.png` | 304 × 80 | 152 × 40 | sombra de contato sob cada capa | 2 879 |

Total: **0,51 MB** no disco, **1,7 MB** decodificados (uma vez, compartilhados). Nativo = 1,6× a 2,2× a exibição: nítido até 150% de escala do Windows; em 200% a lira e a hera ficam levemente macias (a imagem do gestor tem 1344 px).
Faltava no modelo e foi contornado: **tábua repetível** (trecho da tábua de cima com as bordas em degradê e manchas largas niveladas), **lira sem hera** (decisão 6), **poste repetível** (trecho liso do poste, emenda em degradê).

## 3. Especificação para a Demeter (opção A, janela ≥ 1200)

Medidas em DIP. `L` = largura útil do painel (viewport sem a barra de rolagem).

- **Colunas:** `n = max(1, floor((L − 200 + 52) / 172))`; `u = min(n, livros)`.
- **Horizontal:** lira esq. x = 12 (80 de largura) · 1ª capa x = 100 · capas 120, vão 52 · lira dir. (espelhada) x = `xD = 100 + 172u − 52 + 8` · tábuas, cornija e base de x = 4 até `xD + 88` · cabeçalho ("24 LIVROS") em x = 100.
- **Vertical** (y = 0 no topo do painel): cabeçalho 0–32 · cornija 72–92 · fileira k: `t = 92 + 284k`; capa `t+16 … t+184`; tábua `t+180 … t+200` (a capa invade 4 px da face de cima: fica "sobre" a tábua); lira `t−4 … t+184` (o pé pisa na face de cima); legenda a partir de `t+212`, área fixa de 72 (título 13/600 em até 2 linhas de 17; meta 12 em até 2 linhas de 16) · postes: x = 80 (esq.) e `xD` (dir.), de `t+198` até `t+286` (até `yB+2` na última fileira) · base: `yB = 92 + 284·fileiras + 32`, altura 30 · altura do painel `yB + 70`.
- **Hera:** alto em (9, 40), 200 × 186 · baixo em (`xD − 80`, `yB − 99`), 168 × 123.
- **Sombras sem efeito:** sob a cornija, cada tábua e a base, faixa de 14 px (18 na base) `LinearGradientBrush` rgba(3,6,12,.55) → 0. Sob cada capa, `sombra-capa.png` em (`capaX − 16`, `capaY + 148`). Borda de luz da capa (1 px #14FFFFFF à esquerda) fica. **Sai o `DropShadowEffect` por capa** (`SombraDaCapa`); fica só na capa da faixa Continuar, nos avisos e diálogos.
- **Ordem (trás → frente):** sombras de parede · postes · tábuas e base · liras · cornija · hera · sombra de contato · capas · anel de foco/hover. Legendas não cruzam nada.
- **Como desenhar no WPF:** tudo no `OnRender` do `PainelDePrateleira` (o painel pinta antes dos filhos), com `ImageBrush` congelados (`TileMode=Tile`, `ViewportUnits=Absolute`, viewport alinhado ao x da tábua para a textura não "andar") e `DrawImage` com `PushTransform(ScaleTransform(−1,1))` no lado direito. **Nenhum UIElement extra.** `RenderOptions.BitmapScalingMode="HighQuality"` no painel (a lira é reduzida 2,2×; em Linear serrilha). `BitmapImage` com `CacheOption=OnLoad`, recursos `Resource` no assembly.
- **Janela < 1200 (ou opção B):** sem liras, postes e hera. 1ª capa x = 32, `n = floor((L − 64 + 52)/172)`, tábuas e base de 24 até o fim da última capa + 8, sem cornija; 1ª fileira em y = 40 (cabeçalho 32 + 8).
- **Estante vazia:** vão de `min(560, L − 208)` × 232 centrado; cornija, poste, lira em pé sobre a tábua, base 32 abaixo, hera nos dois cantos. Dentro: alvo tracejado (1 px `linha`, `ouro` ao arrastar) com "Nenhum livro ainda" (display 26), texto (tinta2) e "Importar PDF" (principal). Sem a esfera.
- **Busca:** a mesma estante, abraçando os resultados (prints/inteira-busca.png). Busca sem resultado: só o texto do G3, sem madeira.
- **Arrastar sobre a estante cheia (novo):** véu rgba(5,9,15,.72) sobre a área da estante, contorno tracejado ouro a 16 px, e no centro "Solte para importar" (pedra, sombra-1, ícone ouro).
- **Foco:** contorno ouro 2 px com 2 px de afastamento **mais um filete `poço` de 1 px por fora** (sobre a tábua o ouro sozinho fica a 1,9:1 do realce da madeira). Hover: contorno 1 px `tinta3` com 2 px de afastamento. Pressionado: capa a 92%.
- **Capa pendente (proposta):** fundo `pedra`, filete interno tracejado, sem texto na capa; legenda = nome do arquivo em Segoe 13/400 tinta2 + "Importando · 62%" ou "Na fila". Quando o livro entra, a capa troca para a cor dele com 200 ms de fade.

## 4. Critérios de aceite

1. Nenhum texto (cabeçalho, título, autor, estados da capa) desenhado sobre madeira ou hera, em qualquer largura de 1024 a 2560.
2. Em 1280, 1366, 1440, 1600 e 1920 sem barra de rolagem: 6, 7, 7, 8 e 10 colunas; abaixo de 1200, as colunas do G3 sem liras.
3. A base de cada capa encosta na face de cima da tábua (sobreposição de 4 px), com a sombra de contato visível.
4. A lira não deforma (proporção 80 × 188) e o lado direito é o espelho exato do esquerdo.
5. A textura da tábua não mostra emenda visível a 100% nem "anda" ao rolar.
6. Rolar 500 livros (84 fileiras) a 60 fps num PC de entrada, sem `DropShadowEffect` nas capas da grade; memória das imagens decodificadas ≤ 2 MB.
7. Foco por teclado visível também na borda que cai sobre a tábua (filete poço).
8. Com a escala do Windows em 150%, a lira e a hera nítidas (sem serrilhado).
9. Estado vazio, busca, importando, arrastar e janela estreita iguais aos prints.

## 5. Riscos

- **Retoque da lira:** visível de perto no braço externo (2–3 px a 100%). Um retoque à mão num editor resolve; ou o gestor fornece uma versão sem hera.
- **Resolução:** 1344 px de origem limita a nitidez a ~150% de escala do Windows. O gestor pode mandar uma versão maior; basta rodar `fonte/gerar_assets.py` de novo (as coordenadas de corte escalam junto).
- **Repetição:** duas liras por andar; numa biblioteca grande, a rolagem mostra o mesmo ornamento muitas vezes. Se cansar, a alternativa é lira só nos andares ímpares (não desenhada).
- **Colunas:** a opção A tira uma capa por fileira em 1280, 1440 e 1600.
- **Sem virtualização:** a grade realiza todos os itens; com o desenho no `OnRender` o custo extra da madeira é pequeno, mas o volume esperado (D-03) segue sem resposta.
- **Direitos da imagem:** resolvido; a imagem é do gestor ("é minha", DEC-025).

## 6. O que muda do G3

Linha de prateleira de 2 px vira madeira · 1ª capa de x 32 para x 100 em janelas ≥ 1200 · altura de fileira de 264 (variável) para 284 (fixa, legenda com área de 72) · cabeçalho alinhado às capas e 72 px mais acima da 1ª fileira · estado vazio sem a esfera, com o móvel · `DropShadowEffect` por capa sai · capa pendente neutra · regras novas de hover, pressionado e arrastar sobre a estante cheia · em `receitas.md`, a regra "efeito temático: um só" ganha a estante como **cenário** (sem brilho, sem movimento, sem ouro); o feixe continua o único efeito.

## 7. Revisão da Estante implementada (E2-6b) contra o G3

**Está bom:** ritmo e espaçamento batem com o G3 (respiro 8, linha 2 px, 12 px até o título, 16 entre fileiras, cabeçalho 32); barra (56), busca, ordenação, progresso de importação, faixa Continuar (184, feixe, grão, tinta2 no rótulo), grade 120/52, prateleira 2 px com filete, rótulos 13/600 + 12 tinta3, "Digitalizado · sem busca" com ícone, foco ouro, avisos no canto, diálogos de erro com "Ele não entrou na biblioteca.", estado vazio igual ao protótipo.

**Corrigir:**
1. Menu "…" (backup, restaurar, pasta) não aparece na barra, nem na estante vazia. Se for de outra etapa, ok; senão falta.
2. Hover da faixa Continuar: véu branco a 30% (lava a faixa e o contraste). Usar mármore a 4%. Botões: 8%/14% de branco está bom; trocar a cor para mármore (#EDE6D6) por consistência.
3. Capa na grade sem hover. Usar o hover da seção 3.
4. Arrastar sobre a estante com livros: não há sinal. Usar o da seção 3.
5. `DropShadowEffect` em cada capa (BlurRadius 10) com virtualização desligada: com centenas de livros, é o maior custo da tela. Trocar pela sombra em bitmap (seção 3), com ou sem a madeira.
6. **Cor da capa: manter por Id** (recomendado). Por título, corrigir o título em "Editar informações" mudaria a cor do livro. O problema real é o salto: a capa pendente usa a cor do nome do arquivo e, ao entrar, troca para a cor do Id. Com a capa pendente neutra (seção 3), o salto some.
7. Capa pendente hoje: nome do arquivo em caixa-alta na capa ("ORIGEM") e como título, sem autor. Dois "origem" iguais parecem livros. Usar a capa neutra e o nome do arquivo com extensão ("origem.pdf") na legenda.

**Textos que a Demeter inventou — finais propostos:**

| Hoje | Proposto | Motivo |
|---|---|---|
| "O título não pode ficar vazio." | **"Escreva um título."** | Verbo no começo, diz o que fazer |
| "O título é longo demais." / "O nome do autor é longo demais." | **"Use até N caracteres."** (N do código) | O dado exato no lugar do adjetivo |
| "Abrindo a biblioteca…" | manter, mas só depois de 300 ms | Evita piscar em carga rápida |
| Erro de carga: "Não deu para abrir a biblioteca" + "Não deu para ler a biblioteca. Nada foi alterado. Tente de novo." + Tentar de novo (secundário) | Título igual · **"Nada foi alterado."** (mármore, linha própria) · botão **"Tentar de novo"** como principal | A frase repetia o título e o botão; é a única ação do estado |
| Resumo: "Importação concluída: 2 entraram, 3 pulados, 1 não entrou" / "Já estavam na biblioteca: …" / "Não entraram: …" | **"Importação concluída: 2 entraram, 3 pulados, 1 falhou"** / **"Pulados (já estavam na biblioteca): a.pdf, b.pdf"** / **"Falharam: c.pdf"**. Interrompida: **"Importação parada: …"** | "1 não entrou" ao lado de "entraram" confunde; "parada" repete o verbo do botão "Parar importação" |
| "Lidos recentemente · Importados recentemente · Título (A a Z) · Autor (A a Z)" | manter | Claros; "A a Z" lê bem no leitor de tela |
| "Sem autor" na legenda | **nada** (linha vazia); "Sem autor" só como placeholder do campo em "Editar informações" | Enchimento: a ausência já se vê |
| Destaque ao arrastar (só na estante vazia) | manter + "Solte para importar" na estante cheia | Ver seção 3 |

## 8. Segunda checagem (rodada 1, antes da aprovação)

1. **Duas liras por andar** repetem a cada 284 px (3 pares na tela de 800). Aceitável; vira risco com muitos livros (seção 5).
2. **Cabeçalho em x 100**, não alinhado à marca (x 32): mantido, porque conta as capas e alinha com elas.
3. **Sobra de parede à direita** (até 171 px): coerente com móvel de largura própria.
4. **Dois "efeitos"** (feixe e madeira): a madeira não brilha, não anima e não usa ouro; trato como cenário. Precisa do aval do gestor (muda a regra do `receitas.md`).
5. **Teste dos 2 segundos:** as capas coloridas continuam sendo o que se vê primeiro; a madeira tratada fica atrás. No modelo sem tratamento, a madeira competiria.
6. **Contraste:** texto fora da madeira em todos os estados; foco com filete poço; filete de progresso está na capa, não na madeira.
7. **Ofício:** espaçamentos 4/8/12/16/32 e passo 284; as medidas 68 (poste) e 80 × 188 (lira) vêm da arte.
8. **Retoque da lira e ponta da tábua** levemente mais clara que o ladrilho: visíveis só de perto.
9. **Símbolo novo:** tracejado = "lugar a preencher" (alvo de soltar e capa pendente), mesmo sentido nos dois.
10. **Olhar de fora: não rodado** (pede um agente novo, sem contexto). Proponho rodar depois da escolha do gestor.

## 9. Olhar de fora e segunda checagem (rodada 2, 2026-12-09)

Um agente novo, de outro modelo, viu só 10 prints (pequenos e borrados, depois nítidos), sem código e sem intenção. Ele entendeu em todas as telas o que está acontecendo e qual é o próximo clique (retomar a leitura, abrir um livro, importar, soltar, fechar o aviso, tentar de novo). A capa pendente foi lida como "espaço reservado, não livro pronto", que é o que se queria.

| Gravidade | Achado | O que fiz |
|---|---|---|
| Alta | Liras e hera competem com as capas | **Corrigido sem contrariar a opção A:** lira um degrau mais escura (ganho ×0,88 sobre a madeira) e hera mais escura e menos saturada (#56802E → #374330). As capas coloridas seguem sendo o que se vê primeiro |
| Alta | Filete de progresso de 3 px difícil de ver | Mantido: receita do G3 aprovada; fora do pedido |
| Alta | Faixa Continuar fixa (184 de 800) corta a fileira que passa por baixo | Mantido: G3 aprovado (faixa fixa); a rolagem mostra a capa inteira logo depois |
| Alta | Na busca, a estante ocupa só a esquerda | Mantido: a estante tem a largura dos resultados (decisão 4); a busca é transitória |
| Alta | "Importando 3 de 4" com 2 capas pendentes | Mantido: o 1º já entrou (Ilíada), o 3º importa e o 4º espera; a conta está certa |
| Média | Véu de arrastar deixa capas claras brilhando | **Corrigido:** véu de .6 para .72 |
| Média | Carimbo do protótipo cobria um autor | **Corrigido:** o carimbo sai dos prints (`limpo=1`) |
| Média | Aviso de resumo técnico e sem ação para o que falhou | Mantido: textos aprovados (DEC-025); a causa de cada falha já vem no diálogo de erro, arquivo por arquivo |
| Média | Erro de carga sem causa nem segunda saída | Mantido: texto aprovado; a causa vai para o log |
| Média | Alvo tracejado da estante vazia fraco | Mantido: receita do G3 (`linha`); fica ouro ao arrastar |
| Média | Faixa Continuar não parece clicável | Mantido: G3 (o item inteiro abre o livro; hover em mármore 4%) |
| Média/Baixa | Janela estreita: "Ordenar" sem o critério; cabeçalho em x 100 e não em x 32 | Mantidos: regras do G3 e decisão 4 |

**Segunda checagem (rodada 2):** sem fuga da régua nas mudanças (só a luminância da lira e da hera e a opacidade do véu). Texto continua fora da madeira em todos os estados; foco com filete poço; contraste do texto igual ao do G3. Não rodei uma segunda rodada do Olhar de fora: as correções não mudam a estrutura nem o entendimento.

## 10. Especificação final para a Demeter (ordem de implementação)

1. **Barra de título própria (WindowChrome):** `design/alexandria/partida/PARTIDA.md` seção 10 (10.1 glifos e 10.2 estilo de janela, já com os números do spike E3-S1: margem de maximizada 2× `WindowResizeBorderThickness`, `GlassFrameThickness=1`, WebView2 a 6 px da borda, glifos retos em `Rectangle` de 1 DIP com snap; sem plano B DWM). Aceite: PARTIDA seção 6, critérios 9 a 11.
2. **Estante de madeira:** seção 3 deste documento (geometria, assets, ordem de desenho no `OnRender` do `PainelDePrateleira`, `BitmapScalingMode=HighQuality`, sem `DropShadowEffect` por capa). Assets prontos em `assets/` (embarcar como `Resource`; a pasta em `src/` fica a critério da Demeter). Aceite: seção 4.
3. **Correções da revisão** (seção 7, todas aprovadas): menu "…" na barra (se não for de outra etapa), realce em mármore (faixa Continuar 4%, botões 8%/14%), hover, pressionado e foco com filete poço na capa, "Solte para importar" na estante cheia, capa pendente neutra com nome do arquivo e fade de 200 ms ao entrar, cor por Id mantida, e os textos finais (tabela da seção 7; também em `receitas.md`).
4. Conferir com os prints de `prints/` a 100% e a 125%.
