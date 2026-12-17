# Capa do livro na Estante — ESPECIFICAÇÃO FINAL PROPOSTA (DEC-055, 1.1.0)

Autora: Orochi · 2026-12-16 · skill deslop, modo **Tela**.
**Estado: proposta final, aguarda aprovação do gestor.** Já incorpora as respostas do gestor (`memory/APPROVALS.md`, "Capa do livro: respostas visuais do gestor" e "item 5 esclarecido"). Só vira especificação para a Demeter depois do "aprovo" do gestor a este documento e à lista da seção 9. O campo novo no banco/backup é proposta da Newt e não está coberto aqui.

- Protótipo: `index.html` (`?s=estante|fileira|estados|leitor-menu|leitor-aviso|editar`, `&foco=N`, `&rolar=N`, `&cont=N`, `&ed=pn|p1|des`, `&limpo=1`)
- Prints (1x, Brave headless, `fonte/prints.sh`), fora do git: `prints/`. Os prints das opções descartadas e da versão de caixa fixa estão em `prints/descartado/`.
- Miniaturas de amostra, fora do git: `amostras/` (página 1 dos 16 PDFs de `livros/`, por `fonte/miniaturas.html`; medidas em `amostras/amostras.json`). `sintetico-paisagem-p1.jpg` e a página em branco são inventadas.

Papel da tela (confirmado, `gosto.md`): "A Estante existe para levar você de volta à leitura ou ao próximo livro em segundos. Ela não é a tela de gerenciar arquivos." A imagem real da capa serve a isso: o livro se reconhece antes de ler o título.

## 1. Decisões do gestor (e o que saiu)

| # | Escolha | Efeito no desenho |
|---|---|---|
| 1 | Largura do livro | Altura fixa 168; largura = altura × proporção da página, entre 100 e 132. Sem recorte e sem distorção |
| 2 | Legenda sob a capa | Como hoje |
| 3 | Mostrar a página assim mesmo | Sem regra automática de "página sem capa". A capa desenhada só aparece em falha ao gerar e em "sem o PDF e sem cache" |
| 4 | Véu de noite | `noite` a 8% sobre a imagem (não sobre o progresso nem sobre a capa desenhada) |
| 5 | A tela do print | Menu "Usar esta página como capa" no Leitor + seção Capa em Editar informações |
| 6 | Sem alto contraste | Fora da 1.1.0 |

**Descartado** (fora do protótipo; prints em `prints/descartado/`): caixa fixa 120 × 168 com recorte central; legenda só no foco; imagem fiel sem véu; regra de página só texto/em branco (limiares de tinta e cor); tela de alto contraste (`hc-*.png` ficam só como referência para uma versão futura).

## 2. Medidas

### 2.1 Largura da capa

`largura = arredondar(altura × razão)`, presa entre mínimo e máximo. `razão` = largura/altura da página escolhida como capa, em pontos, já com a rotação da página aplicada.

| Lugar | Altura | Mín. | Máx. | Capa desenhada / pendente |
|---|---|---|---|---|
| Grade da Estante | 168 | 100 | 132 | 120 (como hoje) |
| Faixa Continuar | 144 | 86 | 113 | 100 (como hoje) |
| Miniatura em Editar informações | 101 | 60 | 79 | 72 |

Na amostra: 0,705 → **118** · 0,707 → **119** · 0,729 → **122** · 0,773 → **130** (Continuar: 102 · 102 · 105 · 111).

- **Dentro da faixa:** a imagem preenche a caixa inteira (a caixa já tem a proporção da página). `Stretch="Fill"` é seguro aqui porque a diferença é só o arredondamento (≤ 0,5 px); se preferir, `UniformToFill`, que dá o mesmo resultado.
- **Fora da faixa** (página mais larga que 132/168 = 0,786, ex. paisagem; ou mais estreita que 100/168 = 0,595): largura presa no limite, página **inteira** (`Stretch="Uniform"`), apoiada embaixo e centrada na horizontal, sobre `poco`. Nunca recorta, nunca distorce.
- Miniatura em cache: 336 px de altura (2× de 168), largura proporcional. Decodificar com `DecodePixelHeight` = altura exibida × escala do monitor (hipótese de memória da proposta anterior; Hefesto confirma).

### 2.2 Fileira (muda o PainelDePrateleira)

- **Coluna de 132 + vão mínimo de 40 = passo de 172**, o mesmo passo de hoje (120 + 52). Colunas: `floor((útil + 40) / 172)`.
- A capa fica **alinhada à esquerda da coluna**; a legenda (120 de largura, sem mudança) também. O vão real entre capas vai de **40** (132 ao lado de 132) a 72 (100). Na amostra: **42 a 54** (`prints/fileira-2x-1280x720.png`).
- Fim da fileira e lira direita usam a coluna de 132: `fimCapas = x0 + n × 172 − 40`. A lira direita fica **12 px mais à direita** do que hoje.
- Conferido: 1280 × 720 continua com 6 colunas e 1024 × 700 com 5 (mesmo de hoje). Em larguras de janela onde `(útil + 52) mod 172 < 12`, a Estante perde uma coluna em relação a hoje (janelas de 12 px; raro).
- Sombra de contato (bitmap aprovado): largura `capa + 32`, deslocada 16 à esquerda, como hoje com 120 + 32 = 152.
- Bordas direitas desalinhadas de propósito: é a leitura de livros de tamanhos diferentes na prateleira. As bordas esquerdas, a legenda e a coluna seguem alinhadas.

### 2.3 Faixa Continuar

- A capa mora numa **vaga fixa de 113 × 144**, alinhada à esquerda e embaixo; o texto começa sempre no mesmo x (32 + 113 + 32 = 177). Assim o título não anda quando o livro do Continuar muda (`prints/estante-1280x720.png` com Karamazov, 102; `prints/estante-continuar-domcasmurro-1280x720.png` com Dom Casmurro, 111).
- Sombra-1 na capa (sem mudança). Véu e trilho como na grade.

### 2.4 Camadas da capa com imagem (de baixo para cima)

1. Fundo `poco` (aparece só fora da faixa, seção 2.1).
2. Imagem.
3. **Véu de noite:** retângulo `#0E1726` com opacidade 0,08, cobrindo só a imagem. WPF: `Rectangle Fill="#140E1726"`.
4. Lombada: faixa de 6 px à esquerda, `#4D000000` → transparente (`LinearGradientBrush` horizontal).
5. Luz: 1 px `#14FFFFFF` em cima e à esquerda.
6. Progresso (só se > 0): trilho `poco` de 4 px na base, largura total; filete `ouro` de 3 px apoiado embaixo, largura = % lido. Concluído = filete na largura toda. **Acima do véu** (não é escurecido).

A capa desenhada (reserva) é a de hoje, com largura fixa, **sem véu** (a paleta das 13 capas já foi feita para a noite), e passa a usar o mesmo trilho de progresso.

## 3. Estados (`?s=estados`, `prints/estados-1280x1200.png`)

| # | Estado | O que aparece |
|---|---|---|
| 1 | Carregando | Capa desenhada (120) no lugar. Do cache: troca **sem animação**. Gerada agora: 200 ms de fade de opacidade; sem fade com movimento reduzido (`SystemParameters.ClientAreaAnimation` falso). A largura muda na mesma troca; as vizinhas não se movem (coluna fixa). Sem spinner, shimmer ou skeleton |
| 2 | Em andamento | Trilho 4 px + filete ouro 3 px |
| 3 | Concluído | Filete ouro na largura toda |
| 4 | Página 1 só texto (Viagem ao Centro da Terra) | Aparece como é, com véu |
| 5 | Folha de rosto branca (Vinte Mil Léguas) | Aparece como é, com véu (branco vira `#ECECEE`) |
| 6 | Página 1 em branco (sintético) | Aparece em branco, com véu: um retângulo `#ECECEE` sem nada. O livro se reconhece pela legenda (sempre visível) e pelo nome acessível. Sem aviso e sem regra automática. Para trocar: Leitor ou Editar informações (seção 4). Livros com folha de rosto branca e página 1 vazia ficam iguais a este caso |
| 7 | Falha ao gerar (PDF não abre na extração, tempo esgotado) | Capa desenhada, sem aviso |
| 8 | Página fora da faixa (sintético, paisagem) | Largura 132, página inteira apoiada embaixo sobre `poco` |
| 9 | Foco de teclado | Ouro 2 px a 2 px da capa + filete `poco` 1 px a 5 px, **na largura da capa** (sem mudança de receita) |
| 10 | Mouse em cima | 1 px `tinta3` a 2 px. Com o menu de contexto do livro aberto, a capa mantém este contorno |
| 11 | Pressionado | Opacidade 0,92 |
| 12 | PDF alterado | A miniatura que já existe fica; o selo "PDF alterado" da legenda é o sinal. Nada sobre a imagem |
| 13 | Sem o PDF, com cache | A imagem fica; "Sem o PDF" na legenda |
| 14 | Sem o PDF, sem cache (ex.: restaurado em outro PC) | Capa desenhada (120) + "Sem o PDF" |
| 15 | Importando / na fila | Capa pendente (120, sem mudança). Ao entrar, recebe a miniatura com o fade de 200 ms |

Página escolhida que não existe mais (o PDF foi trocado por um mais curto): o desenho pede que a Estante mostre a **página 1**; como isso se guarda é da Newt/Hefesto.

## 4. Escolher outra página

### 4.1 Leitor (`?s=leitor-menu`, `prints/leitor-menu-1280x720.png`)

- **Abre com:** botão direito na página, ou Shift+F10 / tecla Menu com o foco na área da página. Menu novo (hoje `viewer.js` bloqueia o `contextmenu` e `PonteWebView2.cs` desliga os menus padrão); sugestão técnica: Popup WPF pedido pelo viewer, como a dica da busca.
- **Aparência:** `pedra`, borda 1 px `linha`, sombra-1, largura 260, padding vertical 4; item de 32 de altura, padding 0 12, ícone 18 + gap 10, texto 13 `marmore`; item em foco/mouse com fundo `#14EDE6D6`.
- **Item (texto exato):** ícone `capa` + **"Usar esta página como capa"**.
- **Se a página já é a capa:** o mesmo item, desabilitado, em `tinta3`: **"Esta página é a capa"**.
- Esc fecha; setas/Enter como em qualquer menu; foco volta à página.

### 4.2 Aviso depois de escolher (`prints/leitor-aviso-1280x720.png`)

Padrão do aviso da Estante (filete ouro 3 px à esquerda, `pedra`, sombra-1), no canto inferior direito, 24 px acima da régua, some em 6 s, sem ação, `role=status` (anunciado pelo leitor de tela):

> **A página 2 agora é a capa deste livro.**
> Para voltar à página 1: Editar informações, na Estante.

(com o número real da página). Sem "Desfazer" no aviso: a volta mora num lugar só.

### 4.3 Editar informações (`prints/editar-1280x720.png`, `editar-sem-escolha-1280x720.png`, `editar-desenhada-1280x720.png`)

- Seção **"Capa"** no topo do diálogo (largura do diálogo 480), separada dos campos por 1 px `linha` com 16 px acima e abaixo.
- Coluna de 80 com a miniatura (101 de altura, largura pela seção 2.1, apoiada embaixo), gap 16, e o grupo de rádios (rótulo "Capa" 12 `tinta2`; rádios do padrão, marcado = anel ouro 5 px; gap 8).
- **Opções (textos exatos):**
  - "Página 1"
  - "Página N" + "escolhida no Leitor" (12 `tinta3`) — **só aparece quando a capa salva é uma página diferente da 1**
  - "Capa desenhada" + "título e autor"
- **Linha de ajuda (12 `tinta3`):** "Outra página: abra o livro, clique com o botão direito na página e escolha “Usar esta página como capa”."
- A miniatura acompanha o rádio marcado na hora (Página 1, Página N ou a capa desenhada). Salvar aplica; Cancelar não muda nada.
- Teclado: o grupo é um `radiogroup` com nome "Capa"; setas trocam a opção; F2 continua abrindo o diálogo.

### 4.4 Menu do livro na Estante

Sem mudança (Abrir · Editar informações · Remover…).

### 4.5 Ícone novo `capa`

Grade 18, traço 1,5, pontas retas: `M4.5 2.5h9v13h-9zM6.5 5h5v5h-5z`.

## 5. Contraste (com o véu de 8%)

Véu: cada canal = 0,92 × cor + 0,08 × `noite`. A luminância da imagem cai cerca de 13% a 16% (branco: 1,00 → 0,84).

| Par | Contraste | Situação |
|---|---|---|
| ouro / poço (filete sobre o trilho) | **8,41:1** | progresso; o trilho fica acima do véu, então não muda |
| poço / branco com véu (`#ECECEE`, topo do trilho em capa clara) | **16,02:1** (era 18,9) | trilho continua separado da imagem |
| poço / amarelo com véu (O Pequeno Príncipe) | 9,62:1 | idem |
| ouro / branco com véu · ouro / amarelo com véu | 1,91 · 1,14:1 | por isso o filete ouro nunca toca a imagem: há sempre 1 px de poço entre eles. **Trilho continua obrigatório** |
| ouro / noite (anel de foco) | **7,99:1** | o anel fica no vão, a 2 px da capa, sobre a parede; não muda com o véu nem com a largura |
| poço / realce da madeira (filete do foco onde o anel cruza a tábua) | 4,49:1 | sem mudança; ouro / realce 1,87 continua sendo o motivo do filete |
| tinta3 / noite (mouse em cima) | 5,94:1 | sem mudança |
| legenda: mármore · tinta2 · tinta3 / noite | 14,45 · 8,17 · 5,94:1 | a legenda fica na parede, fora do véu: sem mudança |
| branco com véu / noite (capa clara na parede) | 15,22:1 (era 17,96) | o véu reduz o brilho das capas brancas |
| branco com véu / pedra (faixa Continuar) | 13,56:1 | idem |
| borda de capa escura com véu / noite (Odisseia, Guia) | 1,04 · 1,08:1 | não é limite obrigatório (legenda, área de clique e foco delimitam o livro); `#111111` aprovado já tinha 1,05 |

Vão mínimo de 40 com anel de foco (ouro a 2–4 px + filete a 5 px): sobram **≥ 34 px** de parede até a capa vizinha. O anel nunca encosta em outra capa.

## 6. Acessibilidade

- Nome acessível sem mudança: "Os Irmãos Karamazov, Fiódor Dostoiévski, 33% lido" (+ "sem o PDF" / "PDF alterado"). A imagem fica fora da árvore de automação (decorativa), como a capa desenhada.
- Página em branco ou só texto não prejudica quem usa leitor de tela: o nome vem dos dados, não da imagem.
- Teclado: Shift+F10 / tecla Menu no Leitor abre o menu da página (novo). Editar informações no F2 (sem mudança).
- Movimento: só o fade de 200 ms ao gerar agora; nada com movimento reduzido.
- Alto contraste: **fora da 1.1.0** (resposta 6). Em modo de alto contraste do Windows a Estante fica como hoje está no 1.0.0 (sem tratamento específico), agora com a imagem. Não conferido.

## 7. Segunda checagem (sobre esta versão)

1. **Título duas vezes** (na imagem e na legenda): mantido; é a resposta 2.
2. **Capas brancas** (Vinte Mil, Da Terra à Lua, página 1 em branco): o véu baixa o brilho (15,22:1 contra 17,96). Continuam as mais claras da parede; aparar molduras brancas não foi desenhado.
3. **Página 1 em branco** vira um retângulo claro sem nada: aceito pela resposta 3. A correção é manual (seção 4), e a linha de ajuda em Editar informações ensina o caminho.
4. **Bordas direitas desiguais** na fileira (vãos 42–54 na amostra): intencional (seção 2.2).
5. **Símbolos novos:** ícone `capa`, menu de contexto do Leitor, aviso dentro do Leitor (padrão do aviso da Estante).
6. **Ofício:** valores fora da escala de 4/8 já existentes: 6 (lombada), 101 e 113 (derivados de 168 × 0,6 e 132 × 144/168), 40 (vão mínimo, na escala). Sem cor nova; o véu usa `noite`.
7. **Olhar de fora: não rodado** (pede agente novo sem contexto). Proponho depois da aprovação, sobre o app real.
8. **Wireframe cinza: não feito.** A organização da Estante é a aprovada (DEC-025).

## 8. O que não foi conferido

- O app real: tudo aqui é HTML. Decodificação, memória (R-07), tempo de geração e a troca do cache para a imagem não foram medidos.
- Monitores com escala 125%/150% (só 1x nos prints).
- Rotação de página (/Rotate) e PDFs com página 1 de proporção fora da faixa: só o caso sintético.
- O alto contraste do Windows com a imagem nova.
- Larguras de janela além de 1280 e 1024.

## 9. O que muda no design aprovado da Estante (para o gestor aprovar)

1. **Capa:** imagem da página (com véu de 8%, lombada e luz) no lugar da capa desenhada; a desenhada vira reserva (falha ao gerar; sem o PDF e sem cache).
2. **Largura da capa:** variável, 100 a 132 na grade (antes 120 fixo); 86 a 113 na faixa Continuar (antes 100 fixo).
3. **Coluna da fileira:** 132 + vão mínimo 40 (antes capa 120 + vão 52). O passo de 172 é o mesmo; a lira direita anda 12 px para a direita; o vão entre capas passa a variar (40 a 72).
4. **Faixa Continuar:** a capa ganha uma vaga fixa de 113 para o texto não andar (antes o texto começava logo após a capa de 100, em x = 164; agora em x = 177).
5. **Progresso na capa:** o filete ouro de 3 px passa a ficar sobre um trilho `poco` de 4 px, também na capa desenhada.
6. **Leitor:** menu de contexto novo na página, com um item; aviso no canto inferior direito.
7. **Editar informações:** seção "Capa" nova no topo.
8. **Ícone novo** `capa`.

Sem mudança: legenda, nome acessível, foco, hover, pressionado, selos, menu do livro na Estante, madeira, liras, hera.

Depois da aprovação, transcrevo para `gosto.md` (escolhas e recusas das respostas 1 a 6) e para `receitas.md` (capa com imagem, véu, trilho, ícone `capa`, menu de contexto do Leitor).
