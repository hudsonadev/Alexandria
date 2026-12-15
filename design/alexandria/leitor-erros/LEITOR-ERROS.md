# ALEXANDRIA: erros do Leitor (E3-5, lacunas A-01 e A-02) e pendências de design do Leitor

**Autora:** Orochi · **Data:** 2026-12-10 · **Status: APROVADO pelo gestor em 2026-12-10** ("Adote tudo": recomendações 1a a 7a; registro da coordenação em `memory/APPROVALS.md` e DEC-029). Decisões na seção 12; implementação do Ctrl+O e do desfazer na seção 13. Estende o G3 (Rota A, dose Média) e reaproveita o padrão aprovado em `design/alexandria/partida/PARTIDA.md`. Nada foi alterado em `src/`, `memory/`, `docs/` nem nos outros arquivos do design.

**Ver:** `index.html` (índice; `?s=<estado>`; `&w=&h=` fixa o tamanho) · `prints/` (24 estados × 1280×800 e 1024×700, mais `indice.png`) · `fonte/prints.sh` (gera os prints com o Brave headless, 1×).

**Modo da deslop:** Tela (estados de uma tela aprovada, o Leitor). Wireframe em `prints/wireframe-*.png`; a organização A foi aprovada e está aplicada no protótipo.

---

## 1. Papel (aprovado)

> Os estados de erro do Leitor existem para dizer, numa leitura, por que este livro não abriu ou parou, que as marcas dele continuam salvas, e qual é a próxima saída. Eles não são telas de diagnóstico técnico nem de organizar a biblioteca.

Perguntas de prioridade, respondidas:

| | Resposta |
|---|---|
| Visita | Transitória: a pessoa lê, decide e sai (reabre, volta ou remove) |
| Job story | Quando um livro não abre, quero saber se perdi alguma coisa e o que fazer, para voltar a ler ou seguir para outro livro |
| Estado sem ler | Sem página, com o filete terracota à esquerda do bloco de texto: "algo deu errado aqui". O título diz qual |
| Ação do estado | Uma só em destaque. Erro passageiro: **Tentar de novo** / **Reabrir na p. 112** (principal). Erro que a pessoa precisa resolver fora do app: **Tentar de novo** (secundário). Erro sem conserto dentro do app: **Voltar à biblioteca** (secundário) |
| Ordem | Título (o que houve) → causa provável → linha firme em mármore (o que está salvo) → o que fazer → botões → Detalhes recolhido |
| Periferia | Detalhes (código, log, Copiar). Na barra, só Biblioteca e o título do livro |

## 2. Organização e regras comuns

### 2.1 Wireframe (`prints/wireframe-1280x800.png`)

| | A (**aprovada**, aplicada) | B (recusada) |
|---|---|---|
| Forma | Bloco de texto de 440 no lugar da página, sobre o poço, com filete terracota de 2 px à esquerda | Silhueta da página (esqueleto #1A2438) com a mensagem dentro |
| Prós | Lê como texto, não como card; mesmo corpo das janelas de partida; cabe em 1024×700 com folga | Continuidade com "Abrindo na p. 112" (o esqueleto vira o erro no mesmo lugar) |
| Contras | Muda mais a tela entre "Abrindo" e o erro | Texto e botões dentro de um retângulo escuro de 520×680 viram um card; a mensagem fica estreita e alta; a silhueta diz "a página vem aí" quando ela não vem |

### 2.2 Regras que valem para todos os erros de tela cheia (fase `Erro`)

- **Airspace:** o erro substitui a área do viewer. O WebView2 **não** é escondido (Hidden/Collapsed pausa o Chromium); continua tirado da janela pela margem −30000, como hoje (`AreaDoViewerEstilo`). Nada do erro fica sobre o hwnd. Na queda do viewer (`viewer_caiu`) o hwnd morto também sai da tela do mesmo jeito.
- **O que some:** régua, aviso de marcador, painel (fixo ou gaveta) e, na barra, página, zoom, busca, marcador e botão do painel. **Exceção aprovada a partir do E4:** nos estados em que o livro existe mas não abre (`arquivo-ausente`, `pdf-senha`, `pdf-invalido`) o botão do painel fica na barra e o painel abre **só de leitura** (seção 13.3). No E3-5 o painel continua escondido em todos os erros. A barra mostra só **← Biblioteca**, o separador e o título com o autor. Sem o título (livro não lido do banco), some também o separador.
- **Título do livro no erro:** aparece sempre que o livro existe no banco (ver risco T-1: hoje `AbrirLivroParaLeitura` falha antes de entregar o título).
- **Voltar:** Esc e Alt+← voltam à Estante em todos os erros (regra do Leitor). O botão "Voltar à biblioteca" só entra no corpo quando é a única saída (`leitor_pdf_invalido`, `viewer_versao_incompativel`, `livro_nao_encontrado`). Nos outros, a saída é a Biblioteca da barra e o Esc, para não repetir a mesma ação em dois lugares.
- **Foco inicial:** o primeiro botão do bloco (marcado em negrito nas tabelas). Enter aciona o botão com foco.
- **Ordem de Tab:** Biblioteca (barra) → botões do bloco, da esquerda para a direita → Detalhes → (aberto) Copiar → Abrir pasta de logs. F6 alterna só barra ↔ bloco.
- **Detalhes:** só quando o próximo passo pode ser relatar o problema (erros do viewer, `leitor_pdf_invalido`, `leitor_falha_ao_abrir`, `falha_ao_ler`). Recolhido por padrão, à direita da fila de botões. Aberto: "Código: viewer_caiu", "Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs", **Copiar** (vira "✓ Copiado" por 2 s) e **Abrir pasta de logs**. Nunca mostra a mensagem técnica do catálogo (sem acento e em linguagem de código) nem a `mensagemTecnica` do PDF.js: as duas vão para o log. Copiar põe na área de transferência: `ALEXANDRIA 1.0.0 · Leitor · viewer_caiu · 2026-12-10 14:32` (versão do assembly, código, hora local; sem título do livro, sem caminho).
- **Leitor de tela:** o bloco tem `AutomationProperties.Name` = título e `HelpText` = os parágrafos em sequência; o título tem `LiveSetting=Assertive` e a tela dispara `LiveRegionChanged` ao entrar na fase Erro; depois o foco vai ao primeiro botão. Nomes: "Tentar de novo", "Reabrir na página 112", "Abrir a pasta do livro", "Remover o livro da biblioteca…" (HelpText "Abre a confirmação"), "Voltar à biblioteca", Detalhes como `ToggleButton` com nome "Detalhes do erro" e estado expandido/recolhido, "Copiar detalhes do erro" (o "Copiado" anuncia com `LiveSetting=Polite`), "Abrir pasta de logs".
- **Tentar de novo / Reabrir:** volta ao estado `leitor-abrindo` ("Abrindo na p. 112") e repete a abertura inteira (viewer novo se o anterior caiu).
- **Sem grão, sem ícone de estado, sem ouro fora do botão principal e do foco** (regra das janelas de partida).

## 3. Estados de tela cheia: textos e ações

Regras de texto: título display 26; parágrafos Segoe 14 em tinta2; a linha firme em **mármore**, em linha própria. "meditacoes.pdf" e "p. 112" são dados de exemplo (vêm do livro). Ações na ordem em que aparecem; **negrito = foco inicial**.

| Estado (`?s=`) · código | Título | Corpo (parágrafos em ordem; **firme** em mármore) | Ações e hierarquia |
|---|---|---|---|
| `arquivo-ausente` · `arquivo_ausente` (A-01; também `erroDocumento.classe="ausente"`) | O PDF deste livro não está mais na pasta | O arquivo “meditacoes.pdf” pode ter sido movido, renomeado ou apagado por fora do ALEXANDRIA. / **Os marcadores, destaques e notas deste livro continuam salvos.** / Se ele foi apagado, restaure-o pela Lixeira do Windows e tente de novo. Se não precisa mais dele, remova o livro da biblioteca. | **Tentar de novo** (secundário) · Abrir a pasta do livro (fantasma) · Remover… (perigo-contorno, à direita) |
| `pdf-senha` · `leitor_pdf_protegido_por_senha` | Este PDF pede senha | O arquivo “meditacoes.pdf” agora está protegido por senha, e o ALEXANDRIA ainda não abre PDF com senha. / **Os marcadores, destaques e notas deste livro continuam salvos.** / Tire a senha em outro programa, salve o PDF no mesmo lugar e tente de novo. | **Tentar de novo** (secundário) · Abrir a pasta do livro (fantasma) |
| `pdf-invalido` · `leitor_pdf_invalido` (R-10) | Este PDF não abre no leitor | Ele entrou na biblioteca, mas a parte do ALEXANDRIA que mostra as páginas não consegue lê-lo. O arquivo pode estar danificado ou usar um recurso que o leitor ainda não conhece. / **O livro continua na biblioteca, com seus marcadores, destaques e notas.** / Se tiver outra cópia do PDF, baixada ou exportada de novo, importe-a: ela entra como um livro novo. | **Voltar à biblioteca** (secundário) · Detalhes |
| `viewer-indisponivel` · `viewer_indisponivel` | As páginas não carregaram | A parte do ALEXANDRIA que mostra as páginas não iniciou. / **Nada foi alterado.** / Tente de novo. Se o erro voltar, feche e abra o ALEXANDRIA. | **Tentar de novo** (principal) · Detalhes |
| `viewer-nao-respondeu` · `viewer_nao_respondeu` | As páginas não carregaram | A parte do ALEXANDRIA que mostra as páginas demorou demais para responder. / **Nada foi alterado.** / Tente de novo. Se o erro voltar, feche e abra o ALEXANDRIA. | **Tentar de novo** (principal) · Detalhes |
| `viewer-versao` · `viewer_versao_incompativel` | As páginas não carregaram | Os arquivos que mostram as páginas não são desta versão do ALEXANDRIA (1.0.0). A instalação pode ter ficado incompleta. / **Nada foi alterado.** / Instale o ALEXANDRIA de novo. Seus livros e anotações ficam na pasta de dados e não são afetados. **[confirmar no E7 que o instalador não toca na pasta de dados]** | **Voltar à biblioteca** (secundário) · Detalhes |
| `viewer-caiu` · `viewer_caiu` (com o livro aberto) | A leitura foi interrompida | A parte do ALEXANDRIA que mostra as páginas fechou sem aviso. / **Sua posição na p. 112 e as anotações deste livro continuam salvas.** | **Reabrir na p. 112** (principal) · Detalhes |
| `viewer-caiu-de-novo` · `viewer_caiu` (2ª queda ou mais do mesmo livro na mesma sessão do app) | A leitura foi interrompida | A parte do ALEXANDRIA que mostra as páginas fechou sem aviso, pela segunda vez. / **Sua posição na p. 112 e as anotações deste livro continuam salvas.** / Se acontecer de novo, feche e abra o ALEXANDRIA. | **Reabrir na p. 112** (principal) · Detalhes |
| `falha-abrir` · `leitor_falha_ao_abrir` (`erroDocumento.classe="outro"`) | Não deu para abrir este livro | A parte do ALEXANDRIA que mostra as páginas encontrou um erro inesperado ao abrir o PDF. / **Nada foi alterado.** / Tente de novo. Se o erro voltar, feche e abra o ALEXANDRIA. | **Tentar de novo** (principal) · Detalhes |
| `falha-ler` · `falha_ao_ler` (banco, ao abrir) | Não deu para abrir este livro | A biblioteca não respondeu ao buscar as informações dele. Às vezes outro programa, como um antivírus ou uma ferramenta de backup, está usando o arquivo dela. / **Nada foi alterado.** / Espere alguns segundos e tente de novo. | **Tentar de novo** (principal) · Detalhes. Barra sem título |
| `livro-removido` · `livro_nao_encontrado` | Este livro não está mais na biblioteca | (sem corpo) | **Voltar à biblioteca** (secundário). Barra sem título |

Notas por estado:
- **"Reabrir na p. N":** N é a última posição **gravada** (o host descarrega o gravador logo após a queda; se a gravação falhou, vale a posição que já estava no banco). Se N for 1 ou desconhecida, o botão diz "Tentar de novo" e a linha firme vira "As anotações deste livro continuam salvas.". A contagem de quedas é por livro e zera ao fechar o app.
- **Nome do arquivo** (A-01 e senha): é o nome do PDF dentro da pasta da biblioteca (o fim de `rel_path`), nunca o caminho. Acima de 48 caracteres, corta no meio ("um-nome-muito-…-final.pdf").
- **Abrir a pasta do livro:** abre no Explorer a pasta do livro (`dados\livros\<id>\`); se ela não existir, a pasta `dados\livros\`. O caminho não aparece na tela. Se o Explorer falhar, o botão some (como "Abrir pasta de logs" na partida).
- **`erroDocumento` do viewer → estado:** `senha` → `pdf-senha`; `invalido` → `pdf-invalido`; `ausente` → `arquivo-ausente`; `outro` → `falha-abrir`.
- **`leitor_comando_invalido` e `leitor_posicao_invalida`:** defeitos do app, sem tela; só log (como já é).

### 3.1 A-01: Remover… (`arquivo-ausente-remover`)

Abre o diálogo de remoção que já existe (mesmo componente, véu e foco), na variante **sem PDF**: sem os dois rádios, porque não há arquivo para manter ou apagar.

- Título: Remover “Meditações”?
- **Linha firme (mármore):** a perda, contando **marcadores, destaques e notas** (aprovado, 4a; a mesma regra vale para o diálogo da Estante, seção 13.4). Exemplo: "Os 2 marcadores, 3 destaques e 1 nota deste livro são apagados de vez." Sem nenhuma marca, a linha não aparece.
- Linha tinta2: O PDF já não estava na pasta da biblioteca.
- Cancelar (secundário, **foco**, Esc) · Remover (perigo-contorno).
- Airspace: na fase Erro o WebView2 está fora da janela; o véu WPF cobre toda a área abaixo da faixa de título, sem véu em HTML.
- Depois de remover: volta à Estante e mostra o aviso de remoção já aprovado (ícone de lixeira), 1ª linha "“Meditações” saiu da biblioteca", 2ª linha só com o que foi apagado ("2 marcadores, 3 destaques e 1 nota apagados."), **sem** a frase sobre o PDF. Sem marcas, só a 1ª linha.

## 4. Erros durante a leitura (avisos na própria tela)

Nenhum destes troca a página; nenhum fica sobre o WebView2.

### 4.1 Marcador além do fim do PDF (`marcador-fora`, DATA-MODEL 7.5)

- **Régua:** a marca não aparece (o `ModeloDaRegua` já ignora); nada a mudar.
- **Painel:** os marcadores com página maior que o total saem da lista normal e vão para uma seção no fim: rótulo **FORA DO LIVRO** (display 12, caixa-alta, tinta3), embaixo uma vez só, em 12 tinta3: "O PDF atual tem 340 páginas. Estes marcadores apontam para páginas que ele não tem." Depois os itens ("P. 412" / ícone + "Marcador"), tudo em tinta3, **sem ação de ir** (texto, não botão; não entra no Tab), com a lixeira normal.
- Nomes: item "Marcador na página 412, fora do livro"; lixeira "Excluir marcador da página 412".
- A contagem "Marcadores N" inclui estes (eles existem e serão apagados numa remoção).
- Sem terracota: não é algo que a pessoa precise resolver agora.

### 4.2 Aviso de erro de marcador (`aviso-marcador`)

Faixa de 32 acima da régua (já implementada: pedra, borda de cima `linha`, filete terracota 2×14, X para dispensar). Texto em uma linha, 12: o que houve em mármore + a consequência em tinta2.

| Situação | Texto |
|---|---|
| Marcar falhou (`falha_ao_gravar`) | Não deu para marcar a p. 112. Nada foi alterado; tente de novo. |
| Desmarcar falhou | Não deu para desmarcar a p. 112. Nada foi alterado; tente de novo. |
| Excluir do painel falhou | Não deu para excluir o marcador da p. 97. Nada foi alterado; tente de novo. |
| `livro_nao_encontrado` | Este livro não está mais na biblioteca. O marcador não foi salvo. |
| `marcador_pagina_invalida` | A p. 412 não existe neste PDF. O marcador não foi salvo. |

Comportamento: aparece sem tirar o foco; some na próxima operação de marcador que der certo ou no X (Esc continua sendo do Leitor). `LiveSetting=Assertive` (como hoje). X: nome "Dispensar o aviso". Abaixo de ~700 px de coluna o texto corta com reticências e a dica (ToolTip) mostra o texto inteiro.

### 4.3 Campo "Ir para a página" (`pagina-erro`)

- **Um texto só** para os dois casos (não é número; número fora do livro): **Digite uma página de 1 a 340**. O mesmo remédio, sem acusar.
- Viewer recusou ir (raro): **Não deu para ir à p. 120. Tente de novo.**
- Visual: borda do campo em **terracota** (o erro vence a borda ouro do foco; o cursor continua mostrando o foco); mensagem Segoe 12 terracota, 12 à direita do "de 340" (ou do zoom), uma linha, nunca sobre o WebView2.
- Some ao digitar, com Esc (que também devolve a página atual ao campo) ou quando a página muda por outro meio. O texto digitado fica selecionado para a pessoa corrigir.
- Leitor de tela: a mensagem com `LiveSetting=Assertive` (como hoje) e o campo com `HelpText` = a mensagem enquanto ela existir.

## 5. Respostas às pendências de design do Leitor

| Pendência | Resposta | Print |
|---|---|---|
| Texto "Abrindo" para livro nunca aberto | **Abrindo do início** (reabrir continua "Abrindo na p. 112"). O campo da página mostra 1. Como na Estante, o texto aparece só depois de 300 ms; a página-esqueleto aparece na hora | `abrindo-inicio` |
| Aviso de erro de marcador | Tabela 4.2 | `aviso-marcador` |
| Estado vazio do painel | Linha 1 (13 tinta2): **Nenhum marcador neste livro.** Linha 2 (12 tinta3): **Para marcar a página que você está lendo, tecle Ctrl+D ou use o marcador no alto.** No E4 (destaques e notas): "Nada marcado neste livro." / "Ctrl+D marca a página. Selecione um trecho para destacar ou anotar." | `painel-vazio` |
| Erro do campo Ir para a página | Seção 4.3 | `pagina-erro` |
| Respiro de foco entre − / 125% / + | Vão de **4** entre os três (hoje 0, com margem −2). − e + ficam 32×32; o texto vira botão de **48×28** (largura mínima fixa, algarismos tabulares, para o + não andar entre "50%" e "125%"), padding 6. O anel (2 + afastamento 2) encosta na borda do vizinho mas não no glifo (o glifo de 18 tem 7 de folga dentro do botão de 32) | `zoom-foco` (lupa 3× só no protótipo) |
| Anel de foco de 2 px na página após atalho | **Manter** (WCAG 2.4.7): é o único sinal de que o teclado está na página. Regra de `:focus-visible`, já no `viewer.css`: o anel aparece quando a página recebe o foco pelo teclado (Tab, F6, Shift+F6, Esc saindo do campo, Enter no campo) e continua enquanto se lê pelo teclado; **some no primeiro clique do mouse na página** (classe `semAnel`) e volta só com nova chegada pelo teclado. Desenho: 2 px ouro por dentro da área de leitura (offset −2), não em volta da folha | `pagina-foco` |
| Marca da página atual sob o indicador da régua | Quando a página atual tem marca, o **quadrado de posição fica cheio de ouro** (borda mármore 2). Repete o ícone de marcador ouro cheio da barra. Nome da régua: "Posição: página 112 de 340, marcada". No E4, vale para qualquer marca da página (marcador, destaque, nota), como o rótulo "ESTA PÁGINA" do painel | `regua-marcada` |
| Desfazer ao excluir marcador | **Aprovado (2a): desfazer na própria linha por 5 s.** O item vira "Marcador excluído · Desfazer" e depois some. Desfazer recria o marcador na mesma página (id novo). Sem mudança no banco. Implementação: seção 13.2 | `marcador-desfazer` |
| Ctrl+O a partir do Leitor | **Aprovado (3a):** abre o seletor de arquivos **sem sair do Leitor**; com arquivos escolhidos, grava a posição, volta à Estante e importa lá; cancelado, nada muda. Implementação: seção 13.1 | — |
| Região "barra" do F6 | Ordem das regiões: **barra → página → régua → painel** (e Shift+F6 ao contrário). Ao entrar na barra, o foco vai ao **último controle focado nela nesta leitura**; na primeira vez, ao **campo da página** (o mais útil e o que não sai do livro com um Enter por engano; Biblioteca segue a um Shift+Tab). Sem destaque da região inteira: o anel do controle basta. Nome da região: "Barra do leitor" (já existe). Na fase Erro: só barra ↔ bloco do erro | — |
| (extra) nome da página para leitor de tela | Trocar `aria-label="Livro aberto"` do `#leitor` por **"Páginas de “Meditações”"**, para o F6 anunciar o que é a região | — |

## 6. Todos os textos finais do Leitor (para a Demeter)

"N", "T" e "X" são dados. Onde o texto já existe no código e não muda, está marcado "igual".

| Onde | Texto | Situação |
|---|---|---|
| Barra · voltar | Biblioteca · dica "Voltar para a biblioteca (Esc)" · nome "Voltar para a biblioteca" | igual |
| Barra · título | Título (display 17) + autor (13 tinta3) | igual |
| Barra · campo | nome "Ir para a página" · dica "Ir para a página (Ctrl+G)" · HelpText "Digite o número da página e tecle Enter. Esc cancela." | igual |
| Barra · total | "de 340" · nome "Total de páginas: 340" | igual |
| Barra · zoom | "Diminuir zoom (Ctrl+-)" · "Aumentar zoom (Ctrl++)" · texto "125%" · nome "Zoom 125%" · HelpText e dica "Ajustar à largura (Ctrl+0)" | igual |
| Barra · marcador | dica "Marcar página (Ctrl+D)" / "Desmarcar página (Ctrl+D)" · nome "Marcar página" (estado alternado) | igual |
| Barra · painel | dica "Painel (F9)" · nome **"Painel Nesta leitura"** | muda o nome |
| Campo · erro | Digite uma página de 1 a T | **novo** (substitui os dois provisórios) |
| Campo · erro do viewer | Não deu para ir à p. N. Tente de novo. | **novo** |
| Esqueleto | Abrindo na p. N · **Abrindo do início** · Voltando… | "Abrindo do início" é **novo** |
| Página (viewer) | aria-label **Páginas de “T”** | muda |
| Painel · cabeçalho | Nesta leitura | igual |
| Painel · contagens | Marcadores N · Destaques N · Notas N | igual |
| Painel · grupo | P. 97 · Esta página | igual |
| Painel · item | Marcador · nome "Marcador na página 97" · ajuda "Vai para a página do marcador" | igual |
| Painel · excluir | dica "Excluir marcador" · nome "Excluir marcador da página 97" | igual |
| Painel · gaveta | dica e nome "Fechar painel (F9)" / "Fechar painel" | igual |
| Painel · vazio | Nenhum marcador neste livro. / Para marcar a página que você está lendo, tecle Ctrl+D ou use o marcador no alto. | linha 2 **nova** |
| Painel · fora do livro | FORA DO LIVRO / O PDF atual tem T páginas. Estes marcadores apontam para páginas que ele não tem. · nome do item "Marcador na página N, fora do livro" | **novo** |
| Painel · desfazer | Marcador excluído · Desfazer · nome "Desfazer a exclusão do marcador da página N" · anúncio "Marcador da página N excluído." · falha ao desfazer (aviso de marcador): "Não deu para desfazer. O marcador da p. N continua excluído." | **novo** |
| Painel só de leitura (E4) | nome do painel "Nesta leitura, só leitura"; itens sem ação; sem lixeira nem edição | **novo** (E4) |
| Aviso de marcador | 5 textos da tabela 4.2 · X "Dispensar o aviso" | substitui o provisório |
| Régua | nome "Posição: página N de T" (+ ", marcada") · marca "p. 103, Marcador" · HelpText "Enter vai para a página" · dica "p. 103 · Marcador · clique para ir" | ", marcada" **novo** |
| Erros de tela cheia | Seção 3 (11 estados) | **novos** |
| Erro · botões | Tentar de novo · Reabrir na p. N · Abrir a pasta do livro · Remover… · Voltar à biblioteca · Detalhes · Copiar / ✓ Copiado · Abrir pasta de logs | **novos** |
| Erro · Detalhes | Código: X · Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs | **novo** |
| Remover sem PDF | Remover “T”? / Os N marcadores, N destaques e N notas deste livro são apagados de vez. / O PDF já não estava na pasta da biblioteca. / Cancelar · Remover | **novo** (variante) |
| Remover (Estante, com PDF) | Nas duas opções, os N marcadores, N destaques e N notas deste livro são apagados de vez. | **muda**: passa a contar marcadores (13.4) |
| Aviso depois de remover | “T” saiu da biblioteca / N marcadores, N destaques e N notas apagados. + (com PDF) a frase do destino do PDF já aprovada | 2ª linha **muda**: conta marcadores |

## 7. Medidas para WPF

| Elemento | Medida |
|---|---|
| Bloco de erro | `StackPanel` em `AreaDaPagina`, `Width=440` (`MaxWidth` = área − 48), centrado na horizontal; vertical: centro com `Margin="0,0,0,56"` (como hoje). Em volta, `Border` com `BorderThickness="2,0,0,0"` terracota e `Padding="24,0,0,0"` |
| Título | Bahnschrift SemiCondensed 26, linha 31, mármore, `TextWrapping=Wrap`, 12 abaixo |
| Parágrafos | Segoe UI 14, linha 20, tinta2 (firme: mármore), 12 entre parágrafos |
| Ações | 24 abaixo do último parágrafo; botões de 32, 8 entre eles; Remover… e Detalhes encostados à direita do bloco |
| Detalhes aberto | 16 acima; linha de 1 `linha` no topo; 12 de respiro; Segoe 12 tinta3 com algarismos tabulares, linha 16, 4 entre linhas; botões fantasma de 28, 8 acima |
| Barra no erro | Só Biblioteca + separador (1×20, margem 12) + título; o resto `Collapsed` |
| Esqueleto | Sem mudança; texto 13 tinta3 no centro da folha, depois de 300 ms |
| Aviso de marcador | Altura 32; padding 16 esq / 8 dir; filete 2×14 terracota; 12 entre filete e texto; texto 12 (mármore + `Run` tinta2); X 28×28 tinta3 |
| Campo com erro | Borda 1 terracota; mensagem Segoe 12 terracota, 12 à esquerda, centro vertical, sem quebra, reticências |
| Zoom | − 32×32 · vão 4 · texto 48×28 (`MinWidth=48`, padding 6, tabular) · vão 4 · + 32×32 (substitui o `Padding="4,0" Margin="-2,0"`) |
| Painel · fora do livro | 24 acima do rótulo; explicação 12 tinta3, 6 abaixo do rótulo; itens como os normais (16 entre grupos, linha 32), tinta3, sem botão de ir |
| Painel · desfazer | Linha de 32 no lugar do item: "Marcador excluído" 13 tinta3 + "Desfazer" fantasma de 28 à direita; 5 s (pausa com mouse em cima ou foco no botão) |
| Painel só de leitura (E4) | Mesmo painel, 340 fixo (≥ 1180) ou gaveta fechada por padrão (< 1180); itens sem botão de ir, sem lixeira; texto selecionável |
| Régua · posição marcada | Quadrado 14×14, borda 2 mármore, `Fill` ouro |
| Anel da página | HTML: `#leitor:focus-visible { outline: 2px solid ouro; outline-offset: -2px }` (já existe) + `semAnel` no primeiro `pointerdown` |

## 8. Contraste (fórmula WCAG 2.x, cores da régua)

| Par | Razão | Mínimo |
|---|---|---|
| Título mármore sobre poço | 15,2:1 | 4,5:1 |
| Corpo tinta2 sobre poço | 8,6:1 | 4,5:1 |
| Detalhes tinta3 sobre poço | 6,3:1 | 4,5:1 |
| Filete terracota sobre poço | 6,1:1 | 3:1 (1.4.11) |
| Botão perigo-contorno terracota sobre poço | 6,1:1 | 4,5:1 |
| Botão secundário ouro sobre poço | 8,4:1 | 4,5:1 |
| Mensagem do campo terracota sobre noite | 5,8:1 | 4,5:1 |
| Aviso: mármore / tinta2 sobre pedra | 12,9:1 / 7,3:1 | 4,5:1 |
| Painel "fora do livro": tinta3 sobre noite + grão | 5,2:1 (pior pixel, receitas) | 4,5:1 |
| Quadrado de posição: ouro sobre noite | 8,0:1 | 3:1 |

## 9. Critérios de aceite

1. Cada código da seção 3 cai no seu estado; nenhum texto do catálogo técnico (`CodigosDeErro.MensagemPadrao`) aparece na tela.
2. Textos exatamente como nas seções 3, 4 e 6 (dados vêm do livro).
3. Na fase Erro o WebView2 continua fora da janela (margem −30000), nunca Hidden/Collapsed; nada desenhado sobre ele.
4. Foco inicial, Enter, Esc/Alt+← e ordem de Tab como em 2.2; leitor de tela anuncia título e corpo ao entrar no erro (Narrator).
5. "Reabrir na p. N" reabre na posição gravada; a 2ª queda do mesmo livro mostra o texto de `viewer-caiu-de-novo`.
6. Remover… a partir de A-01 abre a variante sem rádios; depois o app está na Estante com o aviso sem a frase do PDF.
7. "Abrir a pasta do livro" e "Abrir pasta de logs" nunca mostram caminho absoluto na tela; se falharem, o botão some.
8. Copiar põe o texto no formato de 2.2; "✓ Copiado" por 2 s.
9. Marcador fora do livro: sem marca na régua, seção "Fora do livro" no painel, sem ação de ir.
10. Prints a 100% e 125% em 1280×800 e 1024×700 comparados com `prints/`.

## 10. Segunda checagem e olhar de fora (leitura crítica minha)

**Segunda checagem (régua e ofício):** cores, fontes, raios e botões da régua; espaçamentos 4/8/12/16/24; um principal por estado (nenhum em A-01, senha, inválido, versão e livro removido, onde não há ação que resolva dentro do app). **Fugas inventadas por mim:** título de 26 (o tamanho do vazio da Estante, num bloco alinhado à esquerda); filete terracota de 2 px à esquerda de um bloco (antes só nos avisos); botão "Detalhes" recolhível (componente novo). Nenhuma cor nova.

**Olhar de fora (eu, lendo os prints como quem não desenhou):**

| Gravidade | Achado | O que fiz / proponho |
|---|---|---|
| Alta | Em A-01, "Remover da biblioteca…" estourava a largura do bloco e chamava mais atenção que a ação segura | Corrigido: "Remover…" (o mesmo rótulo do menu da Estante), à direita, longe do foco |
| Alta | Em A-01, inválido e senha a pessoa não consegue **ver** as anotações do livro antes de decidir remover (o painel some no erro) | **Aprovado (5a):** painel só de leitura nesses três estados a partir do E4 (13.3; print `arquivo-ausente-painel`) |
| Alta | Em A-01, se a pessoa só tiver outra cópia do PDF, reimportar dá "já está na biblioteca" (o hash do arquivo sumido continua no banco) ou cria um livro novo sem as anotações | **Aprovado (6a):** "Localizar o PDF…" registrado como pós-MVP em `gosto.md`. No MVP o texto fala só do que funciona (Lixeira) |
| Média | "A parte do ALEXANDRIA que mostra as páginas" repete-se em 5 estados e é longa | Mantida: evita "viewer", "WebView2" e "PDF.js"; o título curto carrega a leitura em 2 segundos |
| Média | "apagado por fora do ALEXANDRIA" pode soar como acusação | A linha seguinte, em mármore, tira o susto; a frase diz "pode ter sido", sem sujeito |
| Média | Quedas repetidas do viewer podem virar laço (Reabrir → cai → Reabrir) | A partir da 2ª queda o texto manda fechar e abrir o app; o botão continua (pode ser passageiro) |
| Média | Detalhes à direita fica longe do texto em 1280 | Mantido: é periferia; perto do principal competiria com ele |
| Baixa | `livro-removido` sem corpo pode parecer seco | Mantido: qualquer frase ali seria enchimento; o título já é o fato |
| Baixa | O aviso de marcador diz "tente de novo" sem botão | Mantido: tentar de novo é o mesmo gesto (Ctrl+D ou o botão); um botão no aviso exigiria lembrar a operação |
| Achado fora do pedido | O diálogo de remover da Estante contava só destaques e notas, e desde o E3 os marcadores também são apagados | **Aprovado (4a):** conta marcadores, destaques e notas (13.4) |

## 11. Riscos e notas técnicas (Hefesto e Demeter)

- **T-1 Título no erro:** `AbrirLivroParaLeitura` devolve `arquivo_ausente` antes de o `LeitorViewModel` preencher `Titulo`/`Autor`. Para A-01 (e senha/inválido) o título precisa vir junto com a falha, ou do `LivroResumo` que a Estante já tem ao abrir. Sem isso a barra fica sem título nesses estados.
- **T-2 Posição para "Reabrir":** o VM precisa expor a última página gravada depois do `DescarregarEmSegundoPlanoAsync`; até a gravação terminar, mostrar a página que já estava no banco.
- **T-3 Contador de quedas:** por livro, em memória, zera ao fechar o app.
- **T-4 Remover sem PDF:** a prévia de remoção precisa saber que o arquivo não existe (para esconder os rádios) e o aviso final não pode dizer "O PDF continua na pasta da biblioteca". `RemoverLivro` já trata `ArquivoAusente`.
- **T-5 Copiar:** `Clipboard.SetText` pode falhar se outro processo segura a área de transferência; nesse caso o rótulo não muda e nada mais acontece (log).
- **T-6 Reinstalar não apaga dados:** a frase de `viewer-versao` depende do instalador do E7. Se o E7 mudar isso, o texto volta para mim.
- **T-7 Alto contraste:** o filete e o bloco usam `SystemColors` quando `HighContrast` estiver ligado (regra do FLUXO 5); o filete vira a cor de texto do sistema.

## 12. Decisões do gestor (2026-12-10, "Adote tudo", DEC-029)

| # | Pergunta | Escolha |
|---|---|---|
| 1 | Organização da tela de erro | A: bloco de texto no lugar da página, com filete terracota |
| 2 | Desfazer ao excluir marcador | Na própria linha, 5 s |
| 3 | Ctrl+O no Leitor | Seletor sem sair do livro; com arquivos, volta à Estante e importa lá |
| 4 | Diálogo de remover | Conta marcadores, destaques e notas (Estante e A-01) |
| 5 | Painel nos erros do livro | Só de leitura a partir do E4; escondido no E3-5 |
| 6 | Localizar o PDF… | Pós-MVP (registrado em `gosto.md`) |
| 7 | Textos e desenho | Aprovados como estão |

## 13. Implementação (Demeter e Hefesto)

### 13.1 Ctrl+O no Leitor

Vale nas fases Lendo, Esqueleto e Erro. O atalho chega pelo `KeyBinding` do WPF; com o foco no WebView2, conferir se o Chromium o entrega (achado do E3-4: aceleradores do Chromium chegam ao app só pelo `KeyBinding`). Nota em edição (E4) é salva antes de abrir o seletor (o salvamento automático já existe).

| Estado | O que acontece |
|---|---|
| Abriu o seletor | O seletor de arquivos do Windows (o mesmo da Estante, PDFs, várias seleções) abre **sobre o Leitor**. A página continua à vista; nada é gravado ainda |
| Cancelou o seletor | Nada muda: mesmo livro, mesma posição, foco de volta ao elemento que o tinha (página, campo ou botão). Sem aviso |
| Escolheu arquivos | O app faz o **Voltar** normal (grava a posição, fecha o documento, "Voltando…" só depois de 300 ms), mostra a Estante e começa a importação com os arquivos escolhidos: "Importando 1 de N" no lugar de Importar PDF, capas pendentes, avisos no canto. O Continuar já mostra o livro de onde a pessoa saiu. Foco na Estante: o mesmo de quem volta do Leitor (a capa do livro que estava aberto) |
| Duplicata | Igual à importação a partir da Estante: o diálogo de duplicata aparece na Estante, com as regras do DEC-023. Nada novo |
| Livro aberto durante a importação | A importação segue em segundo plano; o Leitor abre normalmente (o mesmo livro ou outro). O progresso só existe na Estante. Se surgir uma **duplicata** com o Leitor aberto, o lote **para nesse arquivo e espera**; o diálogo aparece quando a pessoa voltar à Estante ("Os outros arquivos esperam sua resposta." continua verdadeiro). Erros de arquivo e o resumo final ficam guardados e aparecem como avisos ao voltar à Estante. Nada aparece sobre o WebView2 |
| Ctrl+O com uma importação já em andamento | Não abre o seletor (igual à Estante, onde o botão Importar dá lugar ao progresso). Sem aviso |
| Ctrl+O num estado de erro | Mesmo fluxo; sem posição para gravar |

### 13.2 Desfazer ao excluir marcador

| Tema | Regra |
|---|---|
| Quando | Clique ou Enter/Espaço na lixeira de um marcador do painel. A exclusão é gravada **na hora** (como hoje); régua, contagem e ícone da barra (se for a página atual) atualizam na hora |
| Linha | O item vira "Marcador excluído" (13 tinta3) + **Desfazer** (fantasma de 28, à direita), no mesmo lugar e na mesma altura (32), sob o rótulo "P. 97" |
| Tempo | 5 s. O tempo **pausa** enquanto o mouse está sobre a linha ou o foco está em Desfazer (WCAG 2.2.1) e recomeça com 5 s ao sair. Depois, a linha e o rótulo do grupo somem sem animação (com "Mostrar animações" ligado: 150 ms de opacidade) |
| Foco | Exclusão pelo teclado: o foco vai para Desfazer. Quando a linha some com o foco nela, o foco vai ao próximo item do painel; sem próximo, ao anterior; sem nenhum, ao painel (cabeçalho). Exclusão pelo mouse: o foco não se move |
| Leitor de tela | Ao excluir, anúncio `Polite`: "Marcador da página 97 excluído." O botão: "Desfazer a exclusão do marcador da página 97". Ao desfazer: "Marcador da página 97 de volta." |
| Desfazer | Recria o marcador na mesma página (`AlternarMarcador`, id novo); o item volta ao seu lugar e o foco vai ao botão de ir desse item (se veio do teclado). Se falhar: aviso de marcador "Não deu para desfazer. O marcador da p. 97 continua excluído." |
| Ctrl+D na mesma página durante os 5 s | Marca normalmente; a linha de desfazer some (não há mais o que desfazer) |
| Várias exclusões | Cada linha tem seu próprio tempo |
| Voltar à Estante, abrir outro livro, fechar o painel (F9/X) ou fechar o app dentro dos 5 s | A exclusão vale (já estava gravada); a linha some e não há como desfazer depois. Sem aviso |
| Fora do livro (4.1) | Mesmo comportamento |

### 13.3 Painel só de leitura nos erros do livro (a partir do E4)

- Estados: `arquivo-ausente`, `pdf-senha`, `pdf-invalido` (print `arquivo-ausente-painel`). Não vale para erros do viewer, `falha_ao_ler` nem `livro_nao_encontrado`.
- Barra: aparece o botão do painel (F9 funciona); os outros controles continuam escondidos. O painel abre se estava aberto antes; abaixo de 1180 começa fechado.
- Conteúdo: contagens e itens como na leitura, **sem** ir à página, lixeira, edição de nota, "+ Nota nesta página" nem filtros de busca. O texto das citações e notas pode ser selecionado e copiado (Ctrl+C).
- O bloco do erro continua centrado na coluna que sobra (940 em 1280). Nome do painel: "Nesta leitura, só leitura".
- No E3-5 nada disso entra: o painel fica escondido em todos os erros.

### 13.4 Diálogo de remover contando todas as marcas (Estante e A-01)

- Frase da perda: conta **marcadores, destaques e notas**, só os que existem, nessa ordem, em lista ("os 2 marcadores, 3 destaques e 1 nota"; "o 1 marcador"; "a 1 nota"; "as 2 notas"). O artigo concorda com o primeiro item. Na Estante: "Nas duas opções, … deste livro são apagados de vez." (ou "é apagado"/"é apagada" com um item só). Sem marcas, a frase não aparece (como hoje).
- Aviso depois de remover: 2ª linha "2 marcadores, 3 destaques e 1 nota apagados." (concordância pelo último: "1 nota apagada", "2 notas apagadas"); com PDF, segue a frase do destino do PDF já aprovada.
- Muda `FormatadorDeTextos` (hoje só destaques e notas) e a prévia de remoção precisa da contagem de marcadores (DATA-MODEL 7.5 já a devolve).
