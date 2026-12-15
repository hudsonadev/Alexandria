# ALEXANDRIA: busca no Leitor (E5-4)

**Autora:** Orochi · **Data:** 2026-12-12 · **Status: APROVADO pelo gestor (2026-12-12)** ("1 A, 2 A, aprovo o desenho"; antes, DEC-042). Respostas na seção 14; fonte da verdade para a Demeter na seção 15. Transcrito para `receitas.md` e `gosto.md` em 2026-12-12. Nada foi alterado em `src/`, `tests/`, `docs/`, `memory/`, `gosto.md` nem `receitas.md`.

**Ver:** `index.html` (índice por grupo; `?s=<ID>`; `&w=&h=` fixa o tamanho; `&limpo=1` sem a faixa) · `prints/<ID>-1280x800.png` e `prints/<ID>-1024x700.png` (25 estados, mais `indice.png`; `&e55=1` mostra as linhas que só valem com o E5-5) · `fonte/prints.sh` (Brave headless, 1×; sem argumentos gera tudo, lendo os IDs do próprio `index.html`).

**Fontes lidas:** CLAUDE.md; `gosto.md` e `receitas.md` do projeto (inclusive backup e restauração de 2026-12-12); FLUXO.md (linhas 29, 48–50, 98–100, 118, 125, 134); `estados/leitor-busca.png`, `leitor-sem-texto.png`; `prototipo.html`; LEITOR-ERROS.md; BACKUP-RESTAURACAO.md; ARCHITECTURE 2.4, 2.5, 3.5, 3.8, 3.10, 4.5, 4.7, 6.4, 9.1 (R-11), 9.2 (A-07), 9.3 (Q-03, Q-08); `memory/DECISIONS.md` (DEC-021), `APPROVALS.md` (início do E5-4); o contrato real em `src/Alexandria.Application/Busca/*`, `Persistencia/IIndiceTexto.cs` (`CausaDoIndice`), `Domain/SituacaoTexto.cs`; `Viewer/Web/teclado.js` e `protocolo.js` (lista `ATALHOS`); `Views/LeitorView.xaml` (reserva de 368 na barra).

**Modo da deslop:** Fluxo (estados de uma tela aprovada, o Leitor, com caminhos: buscar e achar, buscar e não achar, livro sem busca). A organização em aberto (gaveta abaixo de 1180 px) foi decidida pelo gestor: a gaveta não abre sozinha; o wireframe saiu do protótipo. O resto reaproveita a organização aprovada no G3 (`leitor-busca`).

**Dados de exemplo:** "virtude" com 7 ocorrências em 6 páginas, "cora" com 23 em 19, "que" com 14.922 em 338 são do protótipo, **não** medições. As únicas medições usadas são as de latência informadas pela coordenação (seção 3.3).

---

## 1. Papel (PROPOSTO, confirmar junto com a aprovação)

> A busca no Leitor existe para levar você, em segundos, a cada lugar deste livro onde uma palavra aparece, e para dizer com franqueza quando não dá para buscar. Ela não é a tela de pesquisar a biblioteca nem de diagnosticar o PDF.

| Pergunta de prioridade | Resposta |
|---|---|
| Visita | Transitória dentro de uma visita soberana: a pessoa está lendo, busca, pula para o lugar e volta a ler |
| Job story | Quando lembro de uma palavra ou ideia do livro, quero ver todos os lugares onde ela aparece e ir a cada um, para reencontrar o trecho sem folhear |
| Estado sem ler | Na barra, "3 de 7" no campo; na página, o véu marca a atual e o contorno as outras; na régua, os tiques dizem onde no livro. Livro sem busca: lupa cortada e o campo apagado |
| Ação do estado | Uma: **ir para a próxima** (Enter). Sem busca: nenhuma ação (o motivo é escrito); Tentar de novo só no erro passageiro do banco |
| Ordem | Contagem e posição (barra) → a ocorrência na página → a lista com trechos (painel) → detalhes sob demanda (dica, fim da lista) |
| Periferia | Lista do painel (recolhível), tiques, avisos de truncamento |
| Etapas da mesma tarefa | Ctrl+F → digitar → Enter → Enter… → Esc (volta a ler). Uma tecla por passo, sem trocar de lugar |

---

## 2. Conferência: o que o G3 cobre × contrato real

| Contrato real (`ResultadoBusca`) | Coberto no G3? | Falta / decisão aqui |
|---|---|---|
| `Concluida` com ocorrências: "n de N", Enter/Shift+Enter, véu na atual, contorno nas outras, tiques, aba "Resultados N", trecho com termo em negrito, atual com filete mármore | **Sim** (`leitor-busca`, FLUXO 48, 98–100, 118) | Regras finas: de onde começa o "n" (página atual), volta ao início, clique na lista, rolagem manual, foco na lista, reticências (`ComecaNoMeio`/`TerminaNoMeio`), duas ocorrências na mesma página, marca principal × outras marcas do trecho |
| `Concluida` com 0 ocorrências | Não | `sem-resultado`, `sem-resultado-varias`, dica por tipo de consulta |
| `ConsultaVazia` | Não | `consulta-vazia` (só sinais) e campo apagado = sair da busca |
| `ConsultaTruncada` (200 caracteres / 12 termos) | Não | `consulta-truncada` |
| `Truncado` (lista cortada no limite pedido: padrão 500, teto 2000; a UI pede 200, DEC-042) com `TotalOcorrencias`/`TotalPaginas` do livro inteiro | Não | `lista-truncada`, `lista-truncada-fim` (DEC-042ta 4) |
| `TotalPaginas` | Não usado | "23 ocorrências em 19 páginas" na contagem antes do Enter e no anúncio do leitor de tela |
| `LivroSemBusca` · `SemCamadaDeTexto` | **Sim** ("Sem busca: PDF digitalizado", `leitor-sem-texto`) | Só a dica com o foco (`sem-busca-digitalizado`) |
| `LivroSemBusca` · `NaoIndexado` | Não (A-07) | `sem-busca-preparando` |
| `LivroSemBusca` · `ExtracaoFalhou` + `CausaDoIndice` (7 causas) | Não (A-07) | `sem-busca-falhou`; texto por causa; "Tentar de novo" só como FUTURO (`sem-busca-falhou-futuro`) |
| `LivroSemBusca` · `LivroNaoEncontrado` | Não | Leva ao erro já aprovado `livro_nao_encontrado` (LEITOR-ERROS) |
| `BancoIndisponivel` | Não | `banco-indisponivel` (painel) e `-fechado` (faixa) |
| Prefixo no último termo (desligado) | Não (Q-03) | DECIDIDO: opção A (DEC-042); estado `digitando` |
| `Termos` para o viewer contornar (3.8, melhor esforço) e R-11 | Não | `marcacao-nao-achada` e `-fechado`; regra de palavras curtas |
| `SituacaoTexto.Parcial` (fora do `ResultadoBusca`) | Não | `parcial` (pede dado fora do contrato, R-B3) |
| Contagem "N" = ocorrências ou páginas (Q-08, aberta) | G3 desenhou ocorrências | DECIDIDO: ocorrências (DEC-042) |
| Painel fechado (F9) | **Sim** (`leitor-painel-fechado`) | Refeito em `resultados-painel-fechado` com a régua e a barra atuais |
| Gaveta < 1180 com busca | Não | DECIDIDO: não abre sozinha (DEC-042); `resultados-gaveta` |
| Campo vazio com foco; "buscando" | Não | `vazio-foco`, `buscando` |
| Backup/restauração; troca de livro; tema; leitor de tela | Parcial (FLUXO 5) | Seções 6 e 7 |

---

## 3. Decisões de base

### 3.1 Onde mora a busca (airspace): **WPF na barra e no painel; só o contorno fica no viewer**

- **Campo, contagem e setas:** WPF, na barra do Leitor (já é WPF, acima do WebView2; reserva de 368 em `LeitorView.xaml`). Nada disso fica sobre o hwnd do WebView2.
- **Lista de resultados:** WPF, no painel (coluna fixa ≥ 1180 px; gaveta que empurra < 1180, DEC-026). Sem sobreposição.
- **Dica do campo desabilitado:** `Popup`/`ToolTip` WPF (janela própria; pode cobrir a página, como a dica da régua, ARCHITECTURE 3.5 opção 3).
- **Faixas de aviso** (`banco-indisponivel-fechado`, `marcacao-nao-achada-fechado`): a faixa de 32 aprovada acima da régua, que **encolhe** o WebView2 (não cobre).
- **Contorno e véu na página:** HTML dentro do viewer (PDF.js), por melhor esforço (3.8). O host manda `Termos`, a página e `OrdemNaPagina` da atual; o viewer devolve se achou (para a seção 6.6).
- **Por que não HTML dentro do viewer para o campo:** o campo precisaria de foco dentro do Chromium, perderia `AutomationProperties` e quebraria "um dono por atalho" (3.10). Por que não WPF sobre a página: airspace (R-01) e `WebView2CompositionControl` descartado (DEC-026).

### 3.2 Teclado: Ctrl+F já é do host

- `Ctrl+F` está em `ATALHOS` (`protocolo.js`): com o foco no viewer, o viewer cancela a tecla (o Chromium não abre a busca própria; os aceleradores do navegador estão desligados, 3.10) e manda `atalho`; com o foco no WPF, `KeyBinding`. Um dono só: a tela. **Sem conflito com o Chromium nem com o PDF.js** (o controlador de busca do PDF.js, se usado como motor de contorno, não recebe teclado).
- **Proposta pequena, NÃO aprovada (R-B6; não implementar sem pedido):** `F3` / `Shift+F3` = próxima/anterior de qualquer lugar do Leitor (convenção do Windows). Hoje `F3` está na lista de bloqueio do viewer (`teclado.js`); seria movido para `ATALHOS`. Se a Demeter/Hefesto preferirem não mexer no protocolo agora, fica fora sem prejuízo: Enter/Shift+Enter no campo continuam.

### 3.3 Q-03: DECIDIDO pelo gestor (DEC-042): opção A, ao digitar com atraso de 250 ms e prefixo no último termo também no Enter

Isto substitui em parte a DEC-021 ("prefixo só enquanto digita"). A tabela abaixo fica como registro da escolha; os estados das opções B e C saíram do protótipo e dos prints.

**Situação registrada:** DEC-021 adotou "prefixo no último termo só enquanto digita"; o início do E5-4 (APPROVALS) devolveu a Q-03 ao gestor no desenho. O prefixo está implementado e desligado (`MenorTermoComPrefixo = 3`).

**Medidas (informadas pela coordenação):** consultas típicas p50 4 ms / p95 27 ms; palavra muito frequente p50 45 / p95 105 ms; frase com palavras comuns ~111 ms. Com atraso de 250 ms depois da última tecla, o resultado aparece em ~280 ms no caso típico e ~360 ms no pior medido.

| | **A (recomendada):** ao digitar, atraso de 250 ms, prefixo no último termo **também no Enter** | B: DEC-021 ao pé da letra (prefixo só enquanto digita; Enter busca exato) | C: só no Enter, palavra exata |
|---|---|---|---|
| O que a pessoa vê | A lista e "23 neste livro" aparecem enquanto digita; a página não pula até o Enter | Igual a A enquanto digita; no Enter, a contagem **muda** (ex.: "virtude" acha "virtudes" digitando e deixa de achar no Enter) | Nada até o Enter; "Enter" escrito no lugar da contagem |
| Português sem stemming (4.6 item 9) | "virtude" acha "virtudes"; "inform" acha "informação/informações" | Só enquanto digita | "virtudes" não acha "virtude"; a pessoa reescreve |
| Ruído | "cora" acha coração, coragem, corar (visível no trecho em negrito; aspas = exato) | Idem, depois some | Nenhum |
| Piscar "Nenhuma" no meio da palavra | Evitado: a busca automática só começa com 3 letras no último termo; o Enter busca qualquer coisa | Idem | Não existe |
| Custo para o viewer (R-11) | Contorno por prefixo (mesma regra do índice) | Duas regras | Uma regra, exata |
| Desempenho | Dentro do orçamento; consultas canceladas pelo `CancellationToken` a cada tecla | Idem | Trivial |

**Por que A e não B:** em B o número que a pessoa viu antes do Enter não é o que fica depois; isso quebra a confiança na contagem, que é a autoridade (R-11). **Por que A e não C:** o livro está em português e o índice não tem radical; sem prefixo, plural, gênero e conjugação viram "Nenhuma ocorrência" com frequência, e a pessoa só descobre depois do Enter.

**Indicador "buscando":** só se a busca passar de **300 ms** (nas medidas, nunca passa). Texto "Buscando…" no lugar da contagem, sem girar, sem esmaecer a lista anterior. Abaixo de 300 ms não há indicador nenhum (spinner onde o resultado é instantâneo é sinal de slop).

---

## 4. Estados (`?s=<ID>`)

| ID | Grupo | Quando | O que muda |
|---|---|---|---|
| `vazio-foco` | Campo | Ctrl+F sem busca | Borda ouro (foco de campo); cursor; nada muda na página nem no painel. Some o "Ctrl+F" do campo |
| `digitando` | Digitando | "cora" e pausa de 250 ms | "23 neste livro" (sem "n de" até o Enter); lista no painel com a linha "23 ocorrências em 19 páginas. Enter leva à primeira a partir desta página."; tiques; página não pula |
| `buscando` | Buscando | Busca > 300 ms | "Buscando…" tinta3 no lugar da contagem; sem setas; lista anterior parada |
| `resultados` | Resultados | Enter | "3 de 7 neste livro"; véu na atual, contorno nas outras; tiques; lista com reticências; p. 112 com duas linhas |
| `resultados-proxima` | Resultados | Enter de novo | "4 de 7"; a 2ª da mesma página: só o véu troca; a página não rola se a ocorrência já está à vista |
| `resultados-lista-foco` | Resultados | F6/Tab até a lista | Anel de foco ouro no item (p. 160); a atual continua com o filete mármore |
| `resultados-painel-fechado` | Resultados | F9 | Página na largura toda; tudo pela barra |
| `resultados-gaveta` | Resultados | < 1180, botão do painel | Gaveta (pedra) aberta direto em Resultados, empurrando a página; X, F9 ou Esc fecham |
| `sem-resultado` | Sem resultado | 0 ocorrências, 1 palavra | "Nenhuma" na barra, sem setas, sem contornos, sem tiques; painel "Resultados 0" com a frase e a dica |
| `sem-resultado-varias` | Sem resultado | 0 ocorrências, várias palavras | Dica "Todas as palavras precisam estar na mesma página…" |
| `consulta-vazia` | Consulta sem palavras | Só sinais | Contagem vazia, sem setas; uma linha tinta3 no painel. O banco não é consultado |
| `consulta-truncada` | Consulta longa | Passou de 12 termos / 200 caracteres | Linha tinta3 sob as abas; contagem normal |
| `lista-truncada` | Palavra muito frequente | `Truncado` (a UI pede limite 200) | "1 de 14.922" (sem "neste livro" a partir de 1.000); aba "Resultados 14.922"; linha "Mostrando as primeiras 200 de 14.922 ocorrências (em 338 páginas)."; régua com um tique por página com ocorrência (exige R-B1) |
| `lista-truncada-fim` | Palavra muito frequente | Rolou até o fim / chegou à 200ª | "200 de 14.922"; fim da lista com o alcance das setas e o que fazer |
| `parcial` | Páginas sem texto | `SituacaoTexto.Parcial` | Linha tinta3 no fim da lista (e no sem resultado) |
| `marcacao-nao-achada` | R-11 | O viewer não achou a ocorrência na página | A contagem e o item atual ficam; linha 12 tinta3 sob o trecho do item atual |
| `marcacao-nao-achada-fechado` | R-11 | Idem, painel fechado | Faixa de 32 com filete **tinta3** (não é erro) acima da régua; some ao ir para outra ocorrência |
| `sem-busca-preparando` | A-07 | `NaoIndexado` | Campo desabilitado "Busca ainda não preparada"; Ctrl+F leva o foco ao campo e abre a dica |
| `sem-busca-falhou` | A-07 | `ExtracaoFalhou` | Campo "Sem busca: o texto não foi lido"; dica com a causa (seção 5.4); **sem botão** |
| `sem-busca-falhou-futuro` | A-07 | Referência | Onde entraria "Tentar de novo" (FUTURO, E5-5); não implementar no E5-4 |
| `sem-busca-digitalizado` | A-07 | `SemCamadaDeTexto` (G3) | O aprovado, com a dica aberta pelo Ctrl+F |
| `banco-indisponivel` | Erros | `BancoIndisponivel`, painel aberto | Contagem vazia, sem setas; no painel: título, causa, Tentar de novo (secundário, foco) |
| `banco-indisponivel-fechado` | Erros | Idem, painel fechado | Faixa terracota acima da régua; Enter no campo tenta de novo |
| `livro-nao-encontrado` | Erros | `LivroNaoEncontrado` | Erro de tela cheia aprovado `livro_nao_encontrado` (LEITOR-ERROS) |
| `a11y` | Acessibilidade | — | Lupa com os anúncios do leitor de tela |

---

## 5. Textos exatos (pt-BR)

### 5.1 Campo e contagem

| Situação | Texto | Cor |
|---|---|---|
| Placeholder | Buscar neste livro | tinta3; "Ctrl+F" à direita só ≥ 1200 e sem foco |
| Antes do Enter (opção A) | `23 neste livro` (≥ 1200) · `23` | tinta2 |
| Com atual | `3 de 7 neste livro` (≥ 1200 e N < 1.000) · `3 de 7` · `3 de 14.922` | tinta2, algarismos tabulares, milhar com ponto |
| Sem resultado | Nenhuma ocorrência | tinta3 (o termo encolhe antes da contagem) |
| Buscando (> 300 ms) | Buscando… | tinta3 |
| Opção C, digitando | Enter para buscar (≥ 1200) · Enter | tinta3 |
| Consulta vazia | (vazio) | — |
| Banco indisponível | Falhou | terracota 12 (5,9:1 sobre poço) |
| Setas | Só quando há ≥ 1 ocorrência (sem resultado, não há setas: controle que não controla nada sai) | Nomes: "Anterior (Shift+Enter)", "Próxima (Enter)" |
| Desabilitado | Busca ainda não preparada · Sem busca: não deu para preparar · Sem busca: PDF digitalizado | tinta3, ícone lupa cortada |

### 5.2 Painel, aba Resultados

- Abas: **Resultados N** · **Marcas e notas** (N com ponto de milhar; vazia no banco indisponível).
- Item: rótulo `P. 112` (display 12, caixa-alta) + trecho Segoe 13 tinta2, **até 2 linhas**; `…` no começo se `ComecaNoMeio`, no fim se `TerminaNoMeio`; a marca principal em 600 mármore; outras marcas do mesmo trecho (outros termos) em 600 tinta2. Duas ocorrências na mesma página = duas linhas, cada uma com o rótulo `P. 112` (como o G3; cada linha se basta para o leitor de tela).
- Antes do Enter (A): `23 ocorrências em 19 páginas. Enter leva à primeira a partir desta página.` (12 tinta3)
- Sem resultado (13 mármore): `Nenhuma ocorrência de “virtudes” neste livro.` Dica (12 tinta3), uma só, pela forma da consulta:
  - 1 palavra, opção A: `A busca ignora acentos e maiúsculas e aceita o começo da palavra, mas não o fim: tente uma parte menor, como “virtu”.` (a sugestão = o termo sem as 3 últimas letras, mínimo 3; se o termo tem 3–5 letras, a frase termina em "…tente uma parte menor.")
  - 1 palavra, opção C: `A busca ignora acentos e maiúsculas, mas procura a palavra inteira: “virtudes” não acha “virtude”.` (exemplo fixo, não gerado)
  - 2+ palavras: `Todas as palavras precisam estar na mesma página. Tente com menos palavras.`
  - Frase entre aspas: `Entre aspas, as palavras precisam estar juntas e nessa ordem. Tente sem as aspas.`
- Consulta vazia (13 tinta2): `Sinais e pontuação não entram na busca. Digite uma palavra.`
- Consulta truncada: `O texto era longo: a busca usou só o começo dele (até 12 palavras ou 200 letras).`
- Lista truncada, topo: `Mostrando as primeiras 200 de 14.922 ocorrências (em 338 páginas).`
- Lista truncada, fim (12 tinta2): `Fim da lista: as primeiras 200 ocorrências, até a p. 17. As setas andam só por elas; daqui, Enter volta à primeira.` + (12 tinta3) `Para chegar às outras, acrescente uma palavra que esteja na mesma página ou busque uma expressão entre aspas.`
- Parcial (fim da lista e sob o sem resultado): `18 das 340 páginas deste livro não têm texto; nelas a busca não encontra nada.`
- Marcação não achada (sob o item atual): `Ela está nesta página, mas não deu para mostrar onde (a palavra pode estar partida no fim de uma linha).`

### 5.3 Faixas (acima da régua, padrão aprovado)

- R-11, filete **tinta3**: `Ocorrência 5 na p. 139.` + tinta2 `Ela está nesta página, mas não deu para mostrar onde (a palavra pode estar partida no fim de uma linha).` · X. Some ao ir para outra ocorrência.
- Banco, filete terracota: `Não deu para buscar agora.` + tinta2 `A biblioteca não respondeu; tecle Enter no campo para tentar de novo. Se não voltar, feche e abra o ALEXANDRIA.` · X.

### 5.4 A-07: dica do campo desabilitado (Popup, pedra, sombra-1, 320 de largura, 12 px)

| Causa | 1ª linha (600 mármore) + causa | Linha 2 | Linha 3 (só com o E5-5 pronto) |
|---|---|---|---|
| `NaoIndexado` | A busca deste livro ainda não foi preparada. | Dá para ler, marcar, destacar e anotar. | A leitura do texto acontece sozinha, em segundo plano; a busca aparece aqui quando ela terminar. |
| `ExtracaoFalhou` | Não deu para preparar a busca deste livro. + causa | Dá para ler, marcar e anotar. + `Se tiver outra cópia do PDF, importe-a: ela entra como um livro novo.` (texto aprovado de LEITOR-ERROS) | O ALEXANDRIA tenta de novo uma vez, na próxima vez que abrir. |
| `SemCamadaDeTexto` (G3) | PDF digitalizado: as páginas são imagens, não há texto para buscar. | Dá para ler, marcar e anotar a página. | — |

Causas de `ExtracaoFalhou` por `CausaDoIndice` (4.5, sem jargão; o código vai só para o log):
`ExtratorCaiu` "A leitura do texto parou no meio, mais de uma vez." · `PaginasComErro` "Nenhuma página deixou o texto ser lido." · `PdfComSenha` "O PDF passou a pedir senha." · `PdfDanificado` "Uma parte do arquivo está danificada: as páginas abrem, mas o texto delas não pôde ser lido." · `NaoEPdf` "O arquivo não é mais um PDF." · `PdfVazio` "O arquivo do PDF está vazio." · `Inesperada` "Um erro inesperado parou a leitura do texto."

**Honestidade com o E5-5:** a linha 3 só entra quando a leitura automática em segundo plano (`NaoIndexado`) e a nova tentativa na abertura (`ExtracaoFalhou`, 4.5) existirem de fato; hoje **não existem** (CURRENT_STATUS: "NÃO está feita"). Se o E5-4 for ao ar antes, a dica tem só as linhas 1 e 2. "Tentar de novo" manual: **FUTURO**, desenhado só como referência em `sem-busca-falhou-futuro`; não implementar.

### 5.5 Banco indisponível (painel)

`Não deu para buscar agora` (13 mármore) · `A biblioteca não respondeu. Às vezes outro programa, como um antivírus ou uma ferramenta de backup, está usando o arquivo dela. Se não voltar, feche e abra o ALEXANDRIA.` (12 tinta3; base no texto de `falha_ao_ler`). Contagem no campo: "Falhou" · **Tentar de novo** (secundário 28, foco). Sem "Nada foi alterado." (buscar não altera nada; seria enchimento).

---

## 6. Comportamento

1. **Ctrl+F:** foco no campo e seleciona o texto que já houver. Com o painel aberto e busca ativa, a aba Resultados fica à frente. Livro sem busca: foco no campo desabilitado (focável, `IsReadOnly`, não `IsEnabled=false`) e a dica abre; Esc ou Tab fecham a dica.
2. **Digitar (opção A):** 250 ms depois da última tecla, busca se o último termo tem ≥ 3 letras (ou se há mais de um termo). Cada nova busca cancela a anterior (`CancellationToken`). A lista anterior fica até a nova chegar (sem piscar). Os contornos da página atual e os tiques atualizam junto; **a página não pula**.
3. **Enter no campo:** busca já (sem esperar o atraso; qualquer tamanho de termo) e vai à **primeira ocorrência na página atual ou depois dela** (o "3" de "3 de 7"); se não houver depois, vai à primeira do livro. Enter de novo = próxima; Shift+Enter = anterior. **Volta ao começo** depois da última (e ao fim antes da primeira), anunciado ao leitor de tela; sem aviso visual.
4. **Clique num item / Enter na lista:** vai à página e à ocorrência; ela vira a atual; o foco fica na lista.
5. **Rolar a página à mão:** a atual não muda; o próximo Enter segue da atual (previsível).
6. **Página ainda não desenhada (virtualizador):** ir à página → o viewer desenha → contorna. Enquanto a página não tem camada de texto, não há aviso; o viewer responde se achou a ocorrência quando a camada fica pronta (até 1 s). **O painel é a autoridade (R-11):** se o viewer não achar, a contagem não muda e a UI diz isso (5.2/5.3); nunca esconde o item nem "pula" para a próxima sozinha. Se o viewer achar **mais** ocorrências na página do que o índice contou (cabeçalho), contorna todas e põe o véu na de `OrdemNaPagina`.
7. **Palavras curtas na página:** com mais de um termo, palavras de 1–2 letras não são contornadas na página (só poluiriam); a contagem e a lista não mudam.
8. **Lista truncada (DEC-042: 200):** a UI chama `ExecutarAsync(..., limite: 200, ...)`. O padrão do contrato continua `LimitePadrao = 500` (`IBuscarNoLivro`); a UI passa 200 explicitamente, sem mudar o contrato (sugestão a Hefesto: constante da UI `LimiteDaListaDoLeitor = 200`, com teste que confere o valor passado). Enter na 200ª volta à 1ª ("Fim da lista; voltou à primeira" para o leitor de tela). A contagem mostra o total do livro (`TotalOcorrencias`).
9. **Esc:** no campo com texto = limpa a busca (contornos, tiques e aba Resultados somem; o painel volta a Marcas e notas) e devolve o foco à página. Esc na página com busca ativa = o mesmo. Só o Esc seguinte volta à Estante (regra do G3: "Esc fecha antes a busca ou a gaveta"). Apagar todo o texto do campo = o mesmo que Esc, sem mover o foco.
10. **Trocar de livro / fechar o Leitor / voltar à Estante:** a busca é descartada (campo vazio ao reabrir, mesmo livro). Nada é gravado.
11. **Backup (BACKUP-RESTAURACAO):** o backup corre na Estante; o Leitor pode estar aberto e **a busca continua** (só leitura, conexão própria com transação deferida). Nenhuma mudança visual. Se o banco recusar a leitura, é `BancoIndisponivel` (5.5). **Restauração:** só começa na Estante e o Leitor fica indisponível durante o preparo e a espera do reinício (BACKUP-RESTAURACAO 17); não há busca nesse período.
12. **Índice fica pronto com o livro aberto** (só com o E5-5): o campo se habilita sem aviso; se tiver foco, o leitor de tela anuncia "Busca disponível". Sem esse evento, vale ao reabrir o livro.

---

## 7. Foco, teclado e leitor de tela

- **Tab na barra:** Biblioteca → página → zoom → **campo** → anterior → próxima → marcador → painel. Setas só entram no Tab quando existem. F6: barra ↔ página ↔ régua ↔ painel (na aba Resultados, a lista).
- **Lista:** um item focável por vez (roving); ↑/↓ andam, Home/End, Enter vai; Esc volta ao campo.
- **Campo:** `Name` "Buscar neste livro"; `HelpText` "Enter: próxima. Shift+Enter: anterior. Esc: limpar". Desabilitado: "Buscar neste livro, indisponível" + `HelpText` = texto da dica.
- **Anúncios (LiveSetting Polite, um por evento, nada por tecla):**
  - busca concluída, depois de 700 ms sem digitar: "7 ocorrências em 6 páginas" / "Nenhuma ocorrência de virtudes neste livro" / "14.922 ocorrências em 338 páginas; a lista mostra as primeiras 200";
  - Enter: "3 de 7, página 112" (o anúncio de troca de página do Leitor fica calado nessa hora, para não falar duas vezes);
  - volta ao começo: "1 de 7, página 27, voltou ao início do livro";
  - item: "Página 112, ocorrência 3 de 7: A virtude não pede plateia, basta-lhe o próprio ato";
  - marcação não achada: "Ocorrência 5, página 139, não contornada na página";
  - banco: Assertive, "Não deu para buscar agora".
- **Sem depender de cor:** atual = véu + filete; outras = contorno; tique = forma; desabilitado = ícone cortado + texto.

## 8. Tamanhos, DPI, tema

- **≥ 1200:** campo 280; "neste livro" na contagem (N < 1.000).
- **1180–1199 e < 1180:** campo **240** (era 200 no G3/E3; o zoom sai da barra abaixo de 1100 e sobra espaço; 200 cortava "que" em "3 de 14.922"). Contagem curta.
- **< 1180 (gaveta):** DECIDIDO (DEC-042): a gaveta **não** abre sozinha; o botão do painel (e F9) abre direto em Resultados enquanto houver busca. A gaveta é pedra, empurra a página (DEC-026), fecha com X, F9 ou Esc.
- **DPI 125%/150%:** layout em DIP. Um 1280×800 físico a 125% vira 1024×640 DIP (abaixo do mínimo de 700 de altura: fora deste desenho; já é regra da janela). Prints a 1× nos dois tamanhos, como os desenhos aprovados.
- **Tema:** único (escuro). **Alto contraste do Windows:** `SystemColors` no WPF; no viewer, `@media (forced-colors: active)` com contorno `Highlight` 2 px e a atual com `Highlight` de fundo (o véu translúcido some em cores forçadas).

## 9. Tokens e peças

Nenhum hex novo. Cores: `noite`, `pedra`, `poco`, `linha`, `marmore`, `tinta2`, `tinta3`, `ouro` (só foco de campo e de teclado, e as marcas do usuário já existentes), `terracota` (só faixa de erro do banco). Página: contorno 1,5 px `#0E1726`, véu `rgba(14,23,38,.16)` (receitas). Tipos: Segoe 13/12, display 12 caixa-alta, 600 só na marca do trecho. Espaços 4/8/12/16/24. Fora dos tokens, só no protótipo: lupas de especificação (tracejado azul-acinzentado) e o cinza do wireframe.

**Inventado aqui (dizer ao gestor):** (1) faixa de aviso com **filete tinta3** para algo que não é erro (R-11); (2) contagem como texto dentro do campo com estados "Nenhuma"/"Buscando…"/"Enter para buscar"; (3) linha 12 tinta3 sob o trecho do item atual; (4) setas que somem quando não há ocorrência.

## 10. Texto proposto para `receitas.md` e `gosto.md` (transcrever SÓ depois da aprovação)

- receitas, **Barra do Leitor**, substituir o trecho da busca por: "busca ("Buscar neste livro", 280; 240 abaixo de 1200): contagem dentro do campo ("23 neste livro" antes do Enter, "3 de 7 neste livro", "Nenhuma ocorrência", "Falhou" em terracota, "Buscando…" só após 300 ms), setas ↑ ↓ só com ocorrências; desabilitada com o motivo ("Sem busca: PDF digitalizado", "Busca ainda não preparada", "Sem busca: não deu para preparar") e dica em Popup no Ctrl+F".
- receitas, **Painel**, acrescentar: "Resultados: trecho até 2 linhas com reticências, marca principal 600 mármore e as outras 600 tinta2; linhas 12 tinta3 para truncamento, páginas sem texto e ocorrência não contornada; sem resultado = frase em mármore + uma dica."
- receitas, **Avisos dentro do Leitor**, acrescentar: "filete tinta3 para aviso que não é erro".
- gosto, nova linha datada com o papel (seção 1), as respostas DEC-042 (A; ocorrências; gaveta não abre; 200) e o resultado do Olhar de fora.

## 11. Segunda checagem (minha, sobre os prints; o Olhar de fora vem depois das respostas)

| Achado | Onde | O que fiz / proponho |
|---|---|---|
| Setas desabilitadas em tinta3 eram quase iguais às habilitadas (controle que não controla nada) | `sem-resultado` 1ª versão | Corrigido: sem ocorrência, as setas saem |
| Campo de 200 cortava o termo em "3 de 14.922" | `lista-truncada-fim` 1024 | Corrigido: 240 abaixo de 1200 |
| Linha "7 ocorrências em 6 páginas" repetiria a aba "Resultados 7" | `resultados` | Não entrou; só aparece antes do Enter (A) e no truncamento, onde traz dado novo |
| Texto de truncamento citando o último termo ("até “e”") ficava sem sentido com palavras curtas | `consulta-truncada` 1ª versão | Trocado pela regra geral (até 12 palavras ou 200 letras) |
| Com várias palavras, a página fica cheia de contornos | `consulta-truncada` | Regra 6.7 (palavras de 1–2 letras não contornam). "que" (3 letras) ainda contorna: aceitar ou subir para 4? Fica como risco R-B5 |
| Em 1024 sem gaveta, a frase de sem resultado e a dica ficam escondidas (só "Nenhuma ocorrência" na barra) | `sem-resultado` 1024 | Consequência da decisão da pergunta 3; leitor de tela recebe a frase inteira. Ver pergunta 3 |
| Dica de A-07 cobre a página | `sem-busca-*` | É Popup com foco (some com Esc/Tab), como a dica da régua; aceitável |
| A régua com 338 tiques vira uma faixa | `lista-truncada` | É o dado ("está em todo lugar"); mantido |

## 12. Riscos e lacunas (para Hefesto/Demeter; não alteram escopo)

| ID | Risco / lacuna | Proposta |
|---|---|---|
| R-B1 | **DECIDIDO (2026-12-12, resposta 2 A): tiques de todas as páginas com ocorrência, com a contagem por página do livro inteiro exposta no `ResultadoBusca`; a lista segue em 200. O plano B (trilho tracejado) foi recusado e não está no protótipo.** Contexto: **Mais provável com 200:** o contrato só devolve as 200 primeiras ocorrências; sem outro dado, os tiques da régua param na última página listada (p. 17 no exemplo) e dão a entender que o resto do livro não tem a palavra | Recomendado (não muda a decisão do gestor; a lista continua em 200): expor no `ResultadoBusca` a lista de páginas com contagem do livro inteiro (`IReadOnlyList<ContagemDaPagina>`, que `IConsultasDoIndice` já devolve em `PaginasEncontradas.Contagens`; custo: uma linha por página com ocorrência, no máximo o nº de páginas do livro). Os tiques usam essa lista; a lista do painel usa as 200. Plano B, se o contrato não mudar no E5-4: tiques só até a última página listada **e** a régua mostra, depois dela, o trilho em tracejado tinta3 com a dica "Ocorrências depois da p. 17 não estão na lista"; o texto do fim da lista já diz "até a p. 17" |
| R-B2 | Prefixo (A) exige o viewer contornar pela mesma regra do índice (começo da palavra, sem acento/caixa); divergência aumenta R-11 | Teste de consistência do E5 com prefixo ligado |
| R-B3 | `parcial` precisa de `SituacaoTexto.Parcial` e da contagem de páginas sem texto (`ResumoDoIndice`), que não estão no `ResultadoBusca` | O Leitor já sabe a situação do livro (usa para o digitalizado); acrescentar a contagem |
| R-B4 | Linha 3 das dicas A-07 depende do E5-5 (reindexação e nova tentativa automática, hoje inexistentes) | **DECIDIDO (resposta 1 A):** no E5-4 a dica não promete nova tentativa; a linha 3 entra junto com o E5-5 |
| R-B5 | Contornos de palavras comuns de 3 letras ("que") em busca de várias palavras | Avaliar no app real; regra 6.7 pode subir para ≤ 3 letras |
| R-B6 | `F3` hoje bloqueado no viewer | Proposta 3.2, opcional |
| R-B7 | Viewer não avisa quando acha/não acha a ocorrência na página | Resposta nova no protocolo (`ocorrenciaContornada { achou }`), sem mudar o contrato da busca |

## 13. Olhar de fora (rodada 1, 2026-12-12, depois das respostas)

Três agentes **novos** (modelo Sonnet, diferente do da autora), sem contexto: só os prints em ordem, um `index.json` com o que a pessoa fez antes de cada tela e uma linha sobre o produto. Primeiro a miniatura borrada (`01-pequena.png`), depois as nítidas. Material em `olhar-de-fora/caminho-1..3/`.
1. **Buscar e achar:** `vazio-foco` → `digitando` → `resultados` → `resultados-proxima` → `resultados-painel-fechado` → `marcacao-nao-achada`.
2. **Buscar e não achar:** `vazio-foco` → `sem-resultado` → `sem-resultado-varias` → `consulta-vazia` → `lista-truncada` → `lista-truncada-fim`.
3. **Livro sem busca:** `sem-busca-digitalizado` → `sem-busca-preparando` → `sem-busca-falhou` → `banco-indisponivel-fechado`.

**O que entenderam bem:** para que serve o painel (vira lista de resultados, "Marcas e notas" continua como 2ª aba); "3 de 7" e o véu que passa de uma palavra para a outra na mesma página ("o passo mais claro"); as dicas de sem resultado ("curtas, neutras, dizem a próxima ação"; "tente virtu" ajudou); as três causas de A-07 distintas entre si.

**Corrigido (dentro das escolhas do gestor):**
| Achado | Gravidade dada | Correção |
|---|---|---|
| F9 fez a contagem voltar de 4 para 3 | Alta | Erro do protótipo: `resultados-painel-fechado` agora mostra 4 de 7 (fechar o painel não muda a atual; regra já era essa) |
| Borda de foco do campo sumia e voltava | Média | Erro do protótipo: depois do Enter o foco fica no campo em todos os estados |
| Página do fim da lista igual à p. 1 e sem o trecho selecionado | Alta | Erro do protótipo: p. 17 própria, com véu em "pensa no que fazes agora" |
| Livro digitalizado de 96 páginas com marcas nas p. 97–198 e texto de outro livro | Baixa | Erro do protótipo: painel e régua do livro certo |
| "200 de 14.922" não diz se as setas passam da 200ª | Alta | Fim da lista: "As setas andam só por elas; daqui, Enter volta à primeira." |
| "…ocorrências, que estão em…" (dois "que") | Baixa | "Mostrando as primeiras 200 de 14.922 ocorrências (em 338 páginas)." |
| "Nenhuma" sozinho no campo parece nome de filtro | Baixa | "Nenhuma ocorrência" |
| Texto da consulta vazia apagado demais | Baixa | 13 tinta2 |
| Aviso R-11 técnico ("não foi contornada") | Média | "Ela está nesta página, mas não deu para mostrar onde (a palavra pode estar partida no fim de uma linha)." |
| "danificado" contradiz o livro que abre normalmente; "o texto não foi lido" confunde com a leitura da pessoa | Alta | Causa: "Uma parte do arquivo está danificada: as páginas abrem, mas o texto delas não pôde ser lido."; "lido para a busca" → "preparar a busca" (mesmo verbo do aviso de importação aprovado, 4.5); campo "Sem busca: não deu para preparar" |
| A-07 falhou sem saída | Alta | Linha com a saída que existe hoje: importar outra cópia do PDF (texto aprovado em LEITOR-ERROS) |
| Banco: "e se falhar de novo?"; nada no campo indica o erro | Alta | "Se não voltar, feche e abra o ALEXANDRIA." na faixa e no painel; contagem "Falhou" em terracota no campo |

**Mantido, com motivo:**
- "virtudes" não acha "virtude" e "cora" acha "coração" sem aviso de prefixo: é a regra da opção A escolhida (prefixo, sem radical). A dica de sem resultado explica; o negrito no trecho mostra a palavra achada.
- O 1º Enter vai à "3 de 7" e não à 1ª: decisão do G3 (a partir da página atual); a frase antes do Enter avisa, e a contagem diz a posição.
- Sem posição ("23 neste livro") e sem pular a página enquanto digita: consequência da opção A, para não mexer na leitura enquanto a pessoa digita.
- Ocorrência sem marca na página (R-11): o painel é a autoridade; não há como apontar a palavra que o viewer não achou.
- Contorno × véu sutis: receita aprovada (ouro nunca na busca); o filete na lista e a contagem completam.
- O painel troca "Tudo/Marcadores…" por duas abas durante a busca: desenho aprovado no G3.
- Aba "Resultados 14.922" com 200 na lista: o N conta ocorrências do livro (DEC-042); o topo da lista diz quantas aparecem.
- Faixa do banco no rodapé, longe do campo: padrão aprovado de aviso do Leitor (sem airspace); agora o campo também mostra "Falhou".
- NaoIndexado sem prazo nem gatilho: o gatilho só existe com o E5-5; até lá, não prometer (R-B4). Ver pergunta 1 no relato da Orochi.
- Dica (Popup) cobre o começo do painel: some com Esc, Tab ou clique fora; mesmo comportamento da dica da régua.
- "PDF digitalizado" e o beco sem saída do digitalizado: texto aprovado no G3; OCR é pós-MVP.
- "marcar, destacar e anotar" × "marcar e anotar": de propósito (no NaoIndexado o PDF.js tem texto; no digitalizado e no falhou, destacar pode não funcionar).

## 14. Respostas do gestor (DEC-042, literais: "1-A;2-ocorrências;3-não;4-primeiras 200")

1. Q-03: **opção A**: busca ao digitar, 250 ms depois da última tecla, prefixo no último termo também no Enter (substitui em parte a DEC-021).
2. Q-08: o "N" conta **ocorrências**.
3. Gaveta (< 1180 px): **não** abre sozinha.
4. Lista: **as primeiras 200** (diferente da recomendação de 500). A UI passa `limite: 200`; o padrão do contrato (500) não muda.

Rodada final (2026-12-12, literal: "1 A, 2 A, aprovo o desenho"):
5. A-07: **sem promessa** de nova tentativa no E5-4; a frase de nova tentativa/preparo automático entra com o E5-5.
6. Régua: **tiques de todas as páginas com ocorrência** (contagem por página do livro inteiro no `ResultadoBusca`); lista em 200. Plano B (tracejado) recusado.
7. **Desenho APROVADO como está** (inclui a frase do papel, seção 1). Seção 10 transcrita para `receitas.md` e `gosto.md`.

---

## 15. Fonte da verdade para a Demeter (E5-4)

Prints em `design/alexandria/busca-no-leitor/prints/<ID>-1280x800.png` e `<ID>-1024x700.png`; ao vivo em `index.html?s=<ID>`. Textos exatos na seção 5; comportamento na seção 6. **"A estender"** = depende de contrato ou protocolo novo, que Hefesto e Demeter combinam (não é mudança de desenho).

| # | ID | Origem que dispara (ResultadoBusca / viewer / ViewModel) |
|---|---|---|
| 1 | `vazio-foco` | ViewModel: comando Ctrl+F (`AtalhoPressionado` do viewer ou `KeyBinding`) com o campo vazio |
| 2 | `digitando` | ViewModel: texto mudou + 250 ms sem tecla e último termo ≥ 3 letras → `ExecutarAsync(..., limite: LimiteDaListaDoLeitor, prefixoNoUltimoTermo: true)`; `Estado=Concluida`, sem atual ("N neste livro"); `TotalOcorrencias`, `TotalPaginas`, `Ocorrencias` |
| 3 | `buscando` | ViewModel: tarefa da busca em andamento há > 300 ms (temporizador); lista anterior mantida |
| 4 | `resultados` | ViewModel: Enter com `Concluida` e `TotalOcorrencias > 0`; atual = 1ª `Ocorrencia` com `Pagina ≥ página atual` (senão a 1ª); viewer recebe `Termos`, `Pagina`, `OrdemNaPagina` |
| 5 | `resultados-proxima` | ViewModel: Enter/↓ (Shift+Enter/↑) avança `Ordem`; volta ao começo no fim |
| 6 | `resultados-lista-foco` | ViewModel/tela: foco na lista (F6/Tab); Enter ou clique no item define a atual |
| 7 | `resultados-painel-fechado` | ViewModel: painel fechado (F9) com busca ativa; nada muda na busca |
| 8 | `resultados-gaveta` | ViewModel: largura < 1180 e botão do painel/F9 com busca ativa → gaveta abre na aba Resultados (nunca sozinha) |
| 9 | `sem-resultado` | ResultadoBusca: `Concluida`, `TotalOcorrencias = 0`, 1 termo (`Termos.Count = 1`, não frase) |
| 10 | `sem-resultado-varias` | ResultadoBusca: `Concluida`, `TotalOcorrencias = 0`, `Termos.Count > 1` (frase entre aspas: dica da frase; a UI sabe pelo texto digitado) |
| 11 | `consulta-vazia` | ResultadoBusca: `Estado=ConsultaVazia` com texto não vazio no campo (campo vazio = sair da busca) |
| 12 | `consulta-truncada` | ResultadoBusca: `ConsultaTruncada = true` (com qualquer estado) |
| 13 | `lista-truncada` | ResultadoBusca: `Truncado = true` (`TotalOcorrencias > Ocorrencias.Count`); régua: **a estender** (contagem por página do livro inteiro) |
| 14 | `lista-truncada-fim` | ViewModel: atual = última `Ocorrencia` da lista, ou lista rolada até o fim, com `Truncado` |
| 15 | `parcial` | **A estender:** situação `Parcial` do livro e nº de páginas sem texto (de `ResumoDoIndice`), fora do `ResultadoBusca` |
| 16 | `marcacao-nao-achada` | **A estender (protocolo):** sinal do viewer "ocorrência achada / não achada na página" para a atual; painel aberto |
| 17 | `marcacao-nao-achada-fechado` | Idem 16 com o painel fechado (faixa neutra) |
| 18 | `sem-busca-preparando` | ResultadoBusca: `LivroSemBusca` + `CausaSemBusca=NaoIndexado` (o Leitor pode saber antes, pela situação do livro, e já abrir o campo desabilitado) |
| 19 | `sem-busca-falhou` | ResultadoBusca: `LivroSemBusca` + `ExtracaoFalhou` + `CausaDoIndice` (texto por causa, 5.4). Sem a linha de nova tentativa (entra com o E5-5) |
| 20 | `sem-busca-falhou-futuro` | **Não implementar no E5-4** (referência do E5-5) |
| 21 | `sem-busca-digitalizado` | ResultadoBusca: `LivroSemBusca` + `SemCamadaDeTexto` (G3) |
| 22 | `banco-indisponivel` | ResultadoBusca: `Estado=BancoIndisponivel`, painel aberto |
| 23 | `banco-indisponivel-fechado` | Idem 22 com o painel fechado (faixa terracota) |
| 24 | `livro-nao-encontrado` | ResultadoBusca: `LivroSemBusca` + `LivroNaoEncontrado` → fase de erro aprovada `livro_nao_encontrado` (LEITOR-ERROS) |
| 25 | `a11y` | Tela: `AutomationProperties` e anúncios (seção 7) |

**A estender (lista consolidada):**
| Item | Onde | Situação |
|---|---|---|
| Contagem por página do livro inteiro (tiques da régua) | `ResultadoBusca` (vinda de `PaginasEncontradas.Contagens`) | **Aprovado** (2026-12-12, resposta 2 A); contrato a estender |
| Dados do estado Parcial (situação e nº de páginas sem texto) | Leitor/ViewModel (de `ResumoDoIndice`) | Aprovado no desenho; dado a expor |
| Sinal de ocorrência achada/não achada na página | Protocolo do viewer (ex.: `ocorrenciaContornada { achou }`) | Aprovado no desenho; protocolo a estender |
| `LimiteDaListaDoLeitor = 200` | Constante da UI passada em `ExecutarAsync(limite:)`; contrato mantém `LimitePadrao = 500` | **Aprovado** (DEC-042) |
| F3 / Shift+F3 = próxima/anterior (R-B6) | `ATALHOS` do viewer + `KeyBinding` | **NÃO aprovada** (proposta opcional; não implementar sem pedido) |
