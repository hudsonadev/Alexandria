# ALEXANDRIA: backup e restauração (E6-5), estados que o FLUXO não cobria

**Autora:** Orochi · **Data:** 2026-12-12 · **Status: APROVADO pelo gestor em 2026-12-12** ("Contagem, aprovo"; registrado pela coordenação em `memory/APPROVALS.md`). Respostas às perguntas: 1A, 2A, 3A, 4A; T-4: só a contagem na inspeção (6.5). Olhar de fora feito (seção 15.1). Transcrito para `receitas.md` e `gosto.md` em 2026-12-12; FLUXO.md atualizado.

**Revisão 2026-12-12 (decisões do gestor na implementação, "Sim, aplicar e iniciar E5-1", `memory/APPROVALS.md`):** (1) **Editar informações fica bloqueado** durante o backup, o preparo e a restauração agendada (seção 4.4; a lógica já recusa `EditarMetadados`; o desenho dizia "continua"); (2) os textos que a Demeter acrescentou estão aprovados e registrados na seção 17, com revisão final no G6; (3) item desabilitado de menu = **cor tinta3, nunca opacidade** (seção 4.1 e 12; motivo: contraste do texto).

**Ver:** `index.html` (índice; `?s=<estado>`; `&w=&h=` fixa o tamanho; `&limpo=1` sem a faixa) · `prints/` (55 estados × 1280×800 e 1024×700, mais `indice.png`) · `fonte/prints.sh` (Brave headless, 1×, reproduzível). O padrão do projeto (leitor-erros, partida) não exige prints a 125%/150%; o layout é em DIP e a verificação a 100%/125% fica para o G6, no app real.

**Modo da deslop:** Fluxo (backup e restauração ligados, com ramificações). Estende o G3 (Rota A, dose Média), a Estante de madeira (DEC-025) e reaproveita os padrões aprovados de diálogo, aviso (toast), janela de partida (DEC-022) e erro (DEC-029). Ciclo: wireframe com duas organizações (`wireframe`, guardado como registro da escolha) e protótipo da organização **A, escolhida pelo gestor (1A)**. Nada da opção B ficou no desenho.

Fontes lidas: CLAUDE.md, CURRENT_STATUS (E6-1 a E6-4), DECISIONS (DEC-010 a 013, 026 a 029), ARCHITECTURE 2.6, 5.4 e 5.5, FLUXO, `estados/estante-*.png`, `prototipo.html`, LEITOR-ERROS, PARTIDA, ESTANTE-MADEIRA, `src/Alexandria.Application/Backup/*`, `Erros/CodigosDeErro.cs`, `Infrastructure/Backup/CriarBackup.cs` e `MaquinaDaRecuperacao.cs`, `Desktop/Janelas/TextosDePartida.cs`.

---

## 1. Papel (proposto)

> O backup e a restauração existem para guardar a biblioteca inteira (livros, marcadores, destaques e notas) num arquivo fora do computador e trazê-la de volta sem surpresa. Eles não são telas de gerenciar arquivos nem de diagnóstico técnico.

| | Backup | Restauração |
|---|---|---|
| Visita | Transitória e em segundo plano: começa e a pessoa segue lendo | Transitória e grave: a pessoa decide, espera e o app reinicia |
| Job story | Quando quero proteger minhas anotações, quero fazer o backup com um clique na pasta de sempre, para não pensar nisso | Quando perdi ou troquei de computador, quero ver o que o backup tem antes de trocar, para não perder nada por engano |
| Estado sem ler | Na barra, no lugar de Importar PDF: rótulo BACKUP + trilho ouro andando | Diálogo modal; a tabela "Agora × No backup" mostra o que muda |
| Ação do estado | Andamento: nenhuma (Cancelar é periférico). Fim: Mostrar na pasta. Erro: Tentar de novo (ou Escolher outra pasta, quando tentar não resolve) | Inspeção: **Cancelar com foco** (aprovado no G3); Restaurar em perigo-contorno |
| Periferia | Ver quais (PDFs ausentes), dica do Cancelar | Fazer backup antes, Abrir pasta de logs |

**Onde vivem:** só na **Estante** (menu …). O Leitor não tem menu geral (FLUXO §3, receitas "Barra da Estante"); não há diálogo de backup nem de restauração sobre o WebView2, e o airspace não se aplica. Se um backup em andamento terminar (ou falhar) com o Leitor aberto, o aviso fica guardado e aparece ao voltar à Estante (mesma regra do Ctrl+O, LEITOR-ERROS 13.1).

## 2. Organização: **A escolhida pelo gestor (resposta 1A)** · `prints/wireframe-*.png` (registro)

| | **A (escolhida)** | B (recusada) |
|---|---|---|
| Começar | Menu … mostra o destino lembrado ("Fazer backup / em D:\Backups"): um clique começa | Diálogo "Fazer backup em D:\Backups?" com tamanho e espaço livre; Enter começa |
| Andamento | Na barra, no lugar de Importar PDF (como a importação, aprovada). Dá para ler e anotar | Diálogo modal do G3 (`estante-backup`). Nada funciona até acabar |
| Bloqueio de importar/remover | Visível: itens desabilitados com o motivo escrito (receitas: "Desabilitado = tinta3, com o motivo") | Não precisa: o modal já bloqueia tudo |
| Fim e erro | Aviso no canto (como hoje) | Fim em aviso; erro dentro do diálogo |
| Por quê | ARCHITECTURE 5.4: "Durante o backup, o app continua utilizável". Um backup de 1 a 5 GB num pendrive leva minutos. Um passo a menos (Krug; Nielsen #1 pela barra) | Mais simples de implementar; igual ao print aprovado do G3 |
| Contra | Precisa bloquear importar/remover em 6 lugares (seção 4.4) | Prende a pessoa minutos sem ler; o "Fazer backup antes" da restauração já é modal |

O restante (restauração) é modal nas duas: a troca exige reiniciar.

## 3. Estados (ID = `?s=` do protótipo e nome do print)

| # | ID | Quando |
|---|---|---|
| 1 | `menu-primeira` | Menu … sem pasta lembrada |
| 1 | `seletor-pasta` | Seletor de pasta do Windows (primeira vez, ou "Fazer backup em outra pasta…") |
| 1 | `menu-lembrada` | Menu … com pasta lembrada |
| 1 | `backup-preparando` · `backup-andamento` · `backup-verificando` · `backup-concluindo` | As 4 etapas reais (`EtapaDoBackup`) na barra; `backup-andamento` mostra o foco em Cancelar com a dica |
| 1 | `backup-bloqueio-geral` · `backup-bloqueio-livro` · `backup-bloqueio-arrastar` | O que fica desabilitado durante o backup (`backup-bloqueio-livro`: Editar informações e Remover…, revisão 2026-12-12) |
| 1 | `menu-importando` | Menu … durante uma importação (backup e restauração indisponíveis) |
| 2 | `backup-ok` · `backup-ok-ausentes` · `backup-ausentes-lista` · `menu-depois` | Concluído; com PDFs ausentes/divergentes; Ver quais; menu depois |
| 3 | `backup-erro-espaco` · `-indisponivel` · `-permissao` · `-app` · `-fat32` · `-copia` · `-gravacao` · `-verificacao` | A-04 |
| 4 | `seletor-arquivo` · `restaurar-conferindo` · `restaurar` · `restaurar-avisos` · `restaurar-backup-antes` · `restaurar-backup-feito` | Escolher e inspecionar |
| 4 | `recusa-nao-e-backup` · `-vazio` · `-danificado` · `-mais-novo` · `-suspeito` · `-ilegivel` · `-anterior` | Recusas da inspeção (`-anterior`: resposta 3A) |
| 5 | `preparando-verif` · `preparando-extr` · `preparando-conf` | Preparo (`EtapaDaRestauracao`) |
| 5 | `preparo-erro-espaco` · `-danificado` · `-area` · `-migracao` · `-agendar` | Erros do preparo |
| 6 | `reiniciando` · `reinicio-falhou` · `reinicio-cancelado` | A-03 |
| 7 | `volta-restaurado` · `volta-restaurado-ausentes` · `volta-falhou` · `volta-nao-feita` · `volta-ambiguo` | Na volta |
| 8 | `volta-anterior-pendente` | `dados.anterior` pendente |
| 9 | `partida-irrecuperavel` | Falha de partida `RestauracaoIrrecuperavel` |

## 4. Fazer backup (organização A)

### 4.1 Menu … (Estante)
Largura 300 (G3: 280; cresce para caber "Fazer backup em outra pasta…"). Itens Segoe 13; subtítulo e meta 12 tinta3; caminho em Segoe.

| Situação | Itens (ordem) | Linha meta (abaixo do filete) |
|---|---|---|
| Sem pasta lembrada (`menu-primeira`) | **Fazer backup…** · Restaurar backup… · Abrir pasta da biblioteca | Nenhum backup ainda |
| Com pasta lembrada (`menu-lembrada`) | **Fazer backup** / *em D:\Backups* · Fazer backup em outra pasta… · Restaurar backup… · Abrir pasta da biblioteca | Último backup: 5 dez, 09:30 |
| Durante o backup (`backup-bloqueio-geral`) | os três primeiros desabilitados (tinta3, `IsEnabled=False`); Abrir pasta da biblioteca ativo | Backup e restauração indisponíveis até o backup terminar |
| Durante uma importação (`menu-importando`) | idem | Backup e restauração indisponíveis até a importação terminar |
| Depois do backup (`menu-depois`) | como "com pasta lembrada" | Último backup: hoje, 14:02 |

- **Item desabilitado (este menu e o menu do livro):** o texto e o atalho trocam de cor para **tinta3**; o item **não** recebe opacidade. Motivo: o menu é `pedra` e tinta3 sobre pedra dá **5,29:1** (AA para texto de 12–13 px). Com opacidade .45, o texto passaria a ser misturado com o fundo: mármore a .45 cai para 3,70:1, tinta2 para 2,56:1 e o "Remover…" terracota para 2,05:1, todos abaixo de 4,5:1. O motivo do bloqueio é escrito para ser lido; o item que ele explica precisa continuar legível.
- O caminho sai da linha meta quando já está no item (antes aparecia duas vezes). Caminho longo: corta no meio com reticências; o inteiro vai na dica.
- "Fazer backup" **sem** reticências quando começa direto; **com** reticências quando abre o seletor (convenção do Windows).
- A pasta lembrada e a data vêm de `config.json` (`IConfiguracaoLocal`, ARCHITECTURE 2.6). Se a pasta lembrada sumiu, o item continua igual e o backup cai no erro `backup-erro-indisponivel` (não se esconde o destino).

### 4.2 Seletor de pasta (`seletor-pasta`)
Diálogo do próprio Windows (`OpenFolderDialog` do WPF no .NET 8+). Título **Escolha a pasta do backup**. Pasta inicial: a última lembrada; na primeira vez, **Documentos**. Cancelar o seletor = nada acontece, sem aviso, foco volta ao botão …. Escolher = o backup começa na hora e a pasta passa a ser a lembrada **só depois de um backup que deu certo** (pasta que falhou não vira padrão).

### 4.3 Em andamento (barra)
`prog-bar` da importação (receitas "Progresso de importação"), no lugar de **Importar PDF**: rótulo **BACKUP** (display 12, caixa-alta, tinta3) · texto da etapa (Segoe 13 mármore, algarismos tabulares) · trilho 96×2 ouro · **Cancelar** (fantasma 28).

| `EtapaDoBackup` | Texto | Cancelar |
|---|---|---|
| `Snapshot` | Preparando a cópia | sim |
| `Empacotando` | Copiando 5 de 13 arquivos | sim |
| `Verificando` | Conferindo 9 de 13 arquivos | sim |
| `Concluindo` | Concluindo | **some** (depois do Move o backup existe e não se cancela, E6-2) |

- "13" é `ProgressoBackup.Total` (arquivos: os 12 PDFs + o arquivo das anotações). Por isso o texto diz "arquivos", não "livros" (Olhar de fora: "13 não bate com 12 livros"; "Empacotando" era jargão). Nome acessível: "Backup: copiando 5 de 13 arquivos".
- **Janela abaixo de 1200 px:** a palavra "arquivos" sai ("Copiando 5 de 13"), para o botão … não ser empurrado para fora; o nome acessível continua completo.
- **Trilho:** uma barra só para o backup inteiro, porque cada etapa conta os bytes do zero (E6-2). Pesos: Preparando 0–5%, Empacotando 5–75% (pelos bytes), Verificando 75–98% (pelos bytes), Concluindo 98–100%. Nunca volta.
- **Sem "cerca de 1 min"** (o G3 tinha): o tempo por etapa varia demais (disco quente × pendrive) e a estimativa seria chute. Divergência do G3, seção 9.
- **Dica do Cancelar** (mouse ou foco, `backup-andamento`): "Para o backup e apaga o arquivo incompleto" (texto aprovado no G3). Cancelar não pede confirmação e não mostra aviso: a barra volta a Importar PDF e o arquivo `.partial` é apagado (E6-2). **Cancelado pela pessoa = sem erro.**
- Fechar a janela durante o backup: cancela e apaga o incompleto, sem perguntar (nada da biblioteca se perde).

### 4.4 Bloqueio durante o backup (o que fica desabilitado)
O backup bloqueia importação, remoção e **edição de informações** (ARCHITECTURE 5.4; a edição por decisão do gestor em 2026-12-12, porque a lógica recusa `EditarMetadados` com a operação em andamento). Regra única: **igual à importação em andamento**, que já some com o botão. O mesmo bloqueio vale enquanto a restauração é preparada e enquanto ela espera o reinício; só o texto do motivo muda (seção 17.2).

| Onde | O que acontece | Texto |
|---|---|---|
| Barra · Importar PDF | Não existe: o lugar é do progresso | — |
| Ctrl+O (Estante e Leitor) | Não abre o seletor, sem aviso (igual a "Ctrl+O com uma importação já em andamento", LEITOR-ERROS 13.1) | — |
| Arrastar PDFs (`backup-bloqueio-arrastar`) | Véu de arrastar com contorno tracejado **tinta3** (não ouro: não aceita) e etiqueta sem ícone ouro; soltar não faz nada | Espere o backup terminar para importar |
| Menu do livro (`backup-bloqueio-livro`) | **Editar informações** e **Remover…** em tinta3, desabilitados (cor, não opacidade: 4.1); **uma** linha de motivo 12 tinta3 no fim do menu vale para os dois (repetir a mesma frase sob cada item seria ruído) | Indisponível até o backup terminar |
| F2 numa capa | Nada; leitor de tela anuncia (Polite) | Editar indisponível até o backup terminar |
| Del numa capa | Nada; leitor de tela anuncia (Polite) | Remover indisponível até o backup terminar |
| Leitor · "Remover…" do erro A-01 | Desabilitado; dica com o motivo | Indisponível até o backup terminar |
| Menu … (`backup-bloqueio-geral`) | Fazer backup, outra pasta e Restaurar desabilitados | Backup e restauração indisponíveis até o backup terminar |
| Marcar, destacar, anotar, abrir livros | **Continuam** (gravações depois do snapshot não entram no backup; ARCHITECTURE 5.4) | — |

São **8 pontos** de bloqueio (antes 7; entrou o F2). Uma importação em andamento também bloqueia o backup e a restauração (`menu-importando`): os dois mexem na mesma pasta.

## 5. Backup concluído e erro de backup

### 5.1 Concluído (aviso com filete ouro, ícone de backup, fica até ser fechado: tem ação)
| ID | 1ª linha | Demais linhas | Ações |
|---|---|---|---|
| `backup-ok` | Backup salvo | `D:\Backups\ALEXANDRIA-2026-12-12-1402.alexandria-backup` (12 tinta3, caminho completo) · 12 livros · 1,2 GB · hoje, 14:02 | Mostrar na pasta · X |
| `backup-ok-ausentes` | Backup salvo, mas 2 PDFs não estavam na pasta | Elementos e Odisseia entraram com as anotações, sem o PDF. Hagakure mudou desde a importação e entrou como está hoje. · caminho | Ver quais · Mostrar na pasta · X |

- Concordância: "1 PDF não estava na pasta" / "N PDFs não estavam". Nomes: até 2 títulos; com 3 ou mais, "Elementos, Odisseia e mais 3".
- Só divergentes (sem ausentes): 1ª linha "Backup salvo, mas 1 PDF mudou desde a importação"; 2ª "Hagakure entrou como está hoje."
- **Ver quais** (`backup-ausentes-lista`): diálogo "PDFs que ficaram fora do backup" · "Estes livros entraram no backup com as anotações, mas sem o PDF, porque ele não estava na pasta da biblioteca." · lista título + nome do arquivo (12 tinta3) · seção "Mudou desde a importação e entrou como está hoje:" · Fechar (secundário, foco; Esc). Os caminhos de `InfoBackup.Ausentes` são `livros/<id>/<nome>.pdf`: o título vem do banco pelo `<id>` (nunca mostrar o caminho relativo).
- **Mostrar na pasta** abre o Explorer com o arquivo selecionado.
- Nome do arquivo real: `ALEXANDRIA-AAAA-MM-DD-HHmm.alexandria-backup` (ARCHITECTURE 5.4). O G3 mostrava `alexandria-2026-12-12.zip`: divergência corrigida aqui.

### 5.2 Erro de backup · A-04 (aviso com filete terracota, sem ícone, fica até ser fechado)
Regra de texto: 1ª linha "O backup não foi feito: <causa>"; 2ª, a consequência e a ação. Nenhum arquivo incompleto fica no destino (E6-1/2), então o texto não promete limpeza à toa.

| ID · código | 1ª linha | 2ª linha | Ações |
|---|---|---|---|
| `backup-erro-espaco` · `backup_sem_espaco` | O backup não foi feito: falta espaço em D: | Ele precisa de cerca de 1,2 GB, e há 820 MB livres. Libere espaço ou escolha outra pasta. | Tentar de novo (sec) · Escolher outra pasta… (fant) |
| `backup-erro-indisponivel` · `backup_destino_invalido` (pasta não existe / unidade sumiu) | O backup não foi feito: a pasta D:\Backups não está disponível | O disco pode ter sido desconectado ou a pasta, apagada. Conecte o disco e tente de novo, ou escolha outra pasta. | Tentar de novo · Escolher outra pasta… |
| `backup-erro-permissao` · `backup_destino_invalido` (sem permissão) | O backup não foi feito: não é permitido gravar em D:\Backups | Essa pasta não aceita arquivos novos do seu usuário do Windows. Escolha outra pasta. | Escolher outra pasta… (sec) |
| `backup-erro-app` · `backup_destino_invalido` (dentro da pasta do app) | O backup não foi feito: essa é a pasta do próprio ALEXANDRIA | Um backup guardado aí se perderia junto com a biblioteca. Escolha uma pasta fora dela, de preferência em outro disco. | Escolher outra pasta… |
| `backup-erro-fat32` · `backup_destino_invalido` (FAT32 > 4 GB) | O backup não foi feito: o arquivo ficaria grande demais para E: | Esse disco (FAT32) aceita arquivos de até 4 GB, e este backup teria 5,2 GB. Escolha uma pasta em outro disco. | Escolher outra pasta… |
| `backup-erro-copia` · `backup_falha_snapshot` | O backup não foi feito: não deu para copiar a biblioteca com segurança | Às vezes outro programa, como um antivírus, está usando o arquivo dela. Espere alguns segundos e tente de novo. | Tentar de novo |
| `backup-erro-gravacao` · `backup_falha_empacotar` | O backup não foi feito: a gravação em D:\Backups parou no meio | O disco pode ter sido desconectado, ou um PDF da biblioteca estava em uso. Nada ficou pela metade na pasta. Tente de novo. | Tentar de novo · Escolher outra pasta… |
| `backup-erro-verificacao` · `backup_verificacao_falhou` | O backup não foi feito: o arquivo gravado não passou na conferência | O que foi lido de volta não bate com o que foi gravado, e o arquivo foi apagado. O disco pode estar com defeito. Tente de novo ou escolha outra pasta. | Tentar de novo · Escolher outra pasta… |

- Sem números de espaço (o erro hoje não os traz): 2ª linha "O backup precisa de cerca de 1,2 GB livres nesse disco. Libere espaço ou escolha outra pasta." (1,2 GB = estimativa que a UI já conhece pela soma dos arquivos).
- **Sem subcausa de `backup_destino_invalido`** (ver risco T-1): usar o texto genérico "O backup não foi feito: a pasta D:\Backups não pode ser usada" / "Ela pode não existir mais, não aceitar arquivos do seu usuário ou estar num disco que não comporta o backup. Escolha outra pasta." · Tentar de novo · Escolher outra pasta….
- Tentar de novo = mesmo destino; Escolher outra pasta… = seletor (4.2). O aviso não rouba o foco; Narrator lê (`role=alert`, LiveSetting Assertive). X: "Dispensar o aviso".
- Nunca aparece texto do catálogo técnico (`MensagemPadrao`, sem acentos).

## 6. Restaurar

### 6.1 Seletor de arquivo (`seletor-arquivo`)
Diálogo do Windows (`OpenFileDialog`), título **Escolha o backup para restaurar**, filtro **Backup do ALEXANDRIA (\*.alexandria-backup)** (e "Todos os arquivos (\*.\*)" como segunda opção, para quem renomeou), um arquivo só, pasta inicial = a pasta lembrada do backup (senão Documentos). Cancelar = nada muda.

### 6.2 Conferindo (`restaurar-conferindo`)
A inspeção (`IInspecionarBackup`) só lê o índice e o manifesto: em geral é instantânea. O diálogo "Conferindo o backup…" (com o caminho em 12 tinta3 e Cancelar com foco) só aparece **depois de 300 ms** (regra da Estante); antes disso a tela não muda.

### 6.3 Inspeção (`restaurar`, `restaurar-avisos`) · revisão do `estante-restaurar` do G3
Diálogo 480:

1. Título display 20: **Restaurar o backup de 5 dez, 09:30?** (data = `CriadoEm`, hora local; "hoje, 14:02" / "ontem, 22:10" quando couber, como no menu).
2. Caminho completo, Segoe 12 tinta3.
3. **Tabela "Agora × No backup"** (novo, substitui a frase com números): linhas Livros · Marcadores · Destaques · Notas; cabeçalho display 12 caixa-alta tinta3; números mármore, tabulares, à direita; filete `linha` entre linhas. *Motivo:* dado estruturado escrito como frase é sinal de slop (deslop, Auditoria); o G3 também omitia marcadores e destaques.
4. Linha mármore: **A biblioteca atual é substituída pela do backup. O que não estiver nele é apagado.**
5. Avisos, quando houver (tinta2, cada um em parágrafo):
   - backup de esquema mais antigo (`ExigeMigracao`): **Este backup é de uma versão anterior do ALEXANDRIA (0.9.0). Ao restaurar, ele é atualizado para esta versão.** ("0.9.0" = `VersaoDoApp` do manifesto.)
   - ausentes no backup (só a contagem, sem os títulos: decisão T-4, seção 6.5): **2 livros do backup estão sem o PDF. Eles voltam com as anotações, mas sem as páginas.** (1 livro: "1 livro do backup está sem o PDF. Ele volta com as anotações, mas sem as páginas.")
6. **Isso não pode ser desfeito.** em linha própria, mármore (G3).
7. Botões: Fazer backup antes (secundário, à esquerda) · **Cancelar** (secundário, foco, Esc, Enter) · Restaurar (perigo-contorno). (G3, aprovado.)

Versão do app que fez o backup: só aparece no aviso de versão antiga ou na recusa de versão nova (fora disso seria enchimento).

**Fazer backup antes** (`restaurar-backup-antes` → `restaurar-backup-feito`): o backup roda **dentro do diálogo**; o corpo (tabela e avisos) **não muda** em nenhum dos dois estados (os prints usam o caso sem avisos). No lugar dos botões: "Fazer backup antes · Copiando 5 de 13 arquivos" + "em D:\Backups" + trilho + "A pergunta de restaurar continua aqui depois." (12 tinta3) + **Cancelar o backup** (foco; cancela só o backup e volta à pergunta). Sem pasta lembrada, abre antes o seletor de pasta. Ver também 6.5 (T-4). Ao terminar, o diálogo volta à pergunta com a linha "✓ Backup feito antes de restaurar" + caminho (12 tinta3), sem o botão "Fazer backup antes", foco de novo em **Cancelar**. Se o backup falhar, a linha vira "O backup não foi feito: <causa da tabela 5.2>" em terracota 13 e o botão "Fazer backup antes" volta; Restaurar continua possível (decisão da pessoa).

### 6.4 Recusas da inspeção (diálogo de erro simples, padrão "Erro de importação")
Título pela causa; causa (tinta2); **Nada foi alterado.** (mármore, linha própria); Escolher outro arquivo… (fantasma, esquerda) · **OK** (secundário, foco, Enter/Esc). O nome do arquivo vem entre aspas; acima de 48 caracteres, corta no meio.

| ID · código | Título | Causa |
|---|---|---|
| `recusa-nao-e-backup` · `restauracao_nao_e_backup` | Este arquivo não é um backup do ALEXANDRIA | “fotos-2026.zip” não tem o formato de um backup. Os backups do ALEXANDRIA terminam em .alexandria-backup. |
| `recusa-vazio` · `restauracao_arquivo_vazio` | Este backup está vazio | “ALEXANDRIA-2026-12-05-0930.alexandria-backup” tem 0 bytes. A cópia dele pode ter sido interrompida. Use outro backup. |
| `recusa-danificado` · `restauracao_manifesto_invalido`, `restauracao_pacote_corrompido` | Este backup está danificado | Uma parte dele não confere com o que foi gravado, e ele não pode ser usado. Use outro backup. |
| `recusa-mais-novo` · `restauracao_backup_mais_novo`, `restauracao_formato_desconhecido` | Este backup é de uma versão mais nova | Ele foi feito por um ALEXANDRIA mais recente que este (1.0.0). Instale a versão mais recente e restaure por ela. |
| `recusa-suspeito` · `restauracao_pacote_hostil` | Este arquivo foi recusado por segurança | Ele tem nomes de arquivo ou tamanhos que um backup do ALEXANDRIA nunca teria. Pode ter sido alterado por outro programa. Use outro backup. |
| `recusa-ilegivel` · `restauracao_arquivo_inacessivel` | Não deu para ler este arquivo | Ele pode estar em uso por outro programa, num disco desconectado ou sem permissão de leitura. Confira e escolha de novo. |
| `recusa-anterior` · `restauracao_anterior_pendente` (**resposta 3A**: checada na inspeção, antes de preparar) | Antes, resolva uma restauração antiga | Uma restauração antiga deixou a pasta “dados.anterior”, com a biblioteca de antes dela. Enquanto ela estiver lá, outra restauração não é feita, para não perdê-la. / **Nada foi alterado.** / Mova essa pasta para fora da pasta do ALEXANDRIA (a Área de Trabalho serve) e restaure de novo. Assim nada se perde. — Mostrar na pasta (fantasma) · **OK** |

### 6.5 Títulos dos ausentes na inspeção (T-4): decisão de design
**Mostrar só a contagem na inspeção, sem mudar o manifesto** ("2 livros do backup estão sem o PDF. Eles voltam com as anotações, mas sem as páginas."). Os títulos aparecem depois, na volta ("Elementos e Odisseia voltaram sem o PDF" + Ver quais), quando o banco restaurado já os tem. Motivos: (1) o manifesto hoje guarda só `livros/<id>/<nome>.pdf`, e os livros do backup podem não existir no banco atual; (2) pôr títulos no manifesto é mudar o formato do pacote (`formato:1`), com leitura de backups antigos sem o campo e testes de compatibilidade: custo de E6 para um detalhe que não muda a decisão (o que muda a decisão é "faltam PDFs", e a contagem diz isso); (3) "listar no diálogo de restaurar quais livros e notas se perdem" já está registrado como pós-MVP em `gosto.md`. Se o gestor quiser os títulos já no MVP, a alternativa sem mudar o formato é extrair só o banco do pacote para ler os títulos (mais lento na inspeção): fica como opção, não assumida.

`formato_desconhecido` usa o texto de "mais novo" porque, para a pessoa, a saída é a mesma (atualizar o app); o código vai para o log.

## 7. Preparando a restauração (5)

O diálogo da inspeção vira o preparo (mesmo lugar, sem fechar): título **Preparando a restauração**; meta 12 tinta3 "Backup de 5 dez, 09:30 · 11 livros · 1,1 GB"; etapa (13 mármore) + % à direita (tinta2, tabular); trilho 4 ouro (`barra-prog`); **A biblioteca atual só muda depois que tudo estiver conferido. Cancelar não altera nada.** (tinta2); **Cancelar** (secundário, foco, Esc).

| `EtapaDaRestauracao` | Texto |
|---|---|
| `Inspecionando`, `VerificandoBanco` | Verificando o arquivo |
| `Extraindo` | Extraindo 5 de 11 PDFs (1 PDF: "Extraindo 1 de 1 PDF") |
| `Conferindo` | Conferindo |

Trilho com pesos: Verificando 0–10%, Extraindo 10–95% (bytes), Conferindo 95–100%. Cancelar apaga a área e fecha o diálogo, sem aviso. Depois que o diário é gravado, Cancelar some (passa ao estado 6).

**Erros do preparo** (no mesmo diálogo; título pela causa; **Nada foi alterado.** em mármore):

| ID · código | Título | Corpo | Ações |
|---|---|---|---|
| `preparo-erro-espaco` · `restauracao_sem_espaco` | Falta espaço para preparar a restauração | Ela precisa de cerca de 1,1 GB livres no disco C:, onde fica a biblioteca, e há 640 MB. / **Nada foi alterado.** / Libere espaço e tente de novo. | **Tentar de novo** · Fechar |
| `preparo-erro-danificado` · `restauracao_pacote_corrompido` | Este backup está danificado | Um arquivo dentro dele não confere com o que foi gravado no backup, e a restauração parou antes de mudar qualquer coisa. / **Nada foi alterado.** / Use outro backup. | **OK** |
| `preparo-erro-area` · `restauracao_falha_na_area` | Não deu para preparar a restauração | O ALEXANDRIA não conseguiu gravar na pasta temporária do disco C:. / **Nada foi alterado.** / Confira o espaço livre e tente de novo. Se o erro voltar, os detalhes estão no log. | Abrir pasta de logs · **Tentar de novo** · Fechar |
| `preparo-erro-migracao` · `restauracao_migracao_falhou` | Não deu para atualizar este backup | Ele é de uma versão anterior do ALEXANDRIA (0.9.0) e precisava de um ajuste para esta; o ajuste não terminou. / **Nada foi alterado.** / Os detalhes estão no log. | Abrir pasta de logs · **OK** |
| `preparo-erro-agendar` · `restauracao_nao_agendada` | Não deu para agendar a restauração | O registro dela não pôde ser gravado no disco C:. / **Nada foi alterado.** / Confira o espaço livre e tente de novo. | **Tentar de novo** · Fechar |

Sem números de espaço no erro (risco T-1): "Ela precisa de cerca de 1,1 GB livres no disco C:, onde fica a biblioteca." "Disco C:" = letra da unidade de `dados\`, sem caminho nem nome de usuário. Códigos de inspeção que reapareçam no preparo usam o texto da tabela 6.4.

## 8. Reinício (A-03) (6)

| ID | Conteúdo | Ações e teclado |
|---|---|---|
| `reiniciando` (resposta 2A) | Título **Reiniciando para concluir a restauração** · mármore: "O backup de 5 dez, 09:30 foi conferido: 11 livros, 4 marcadores, 6 destaques e 7 notas." · tinta2: "O ALEXANDRIA fecha e abre de novo; a troca acontece na abertura." | Sem botões; fica no mínimo 1,5 s (para ser lido) e o app reinicia. Leitor de tela: título Assertive |
| `reinicio-falhou` | Título **Não deu para reiniciar o ALEXANDRIA** · "A restauração está pronta e acontece na próxima vez que o ALEXANDRIA abrir." · mármore: "Feche e abra o ALEXANDRIA para concluir." (sem a frase "o que for anotado agora se perde": o diálogo não se fecha sem uma das duas escolhas, então não há "agora" para anotar; Olhar de fora a leu como risco de perda silenciosa) | Cancelar a restauração (secundário, esquerda) · **Fechar o ALEXANDRIA** (principal, foco, Enter). Esc = Cancelar a restauração (a opção que não muda nada). O diálogo não se fecha de outro jeito |
| `reinicio-cancelado` | Aviso ouro, ícone de restaurar: "Restauração cancelada" / "A biblioteca continua como estava." | Some em 6 s (sem ação) |

- **Resposta 2A (gestor):** o ARCHITECTURE 5.5/A-03 pedia "Restaurado: N livros. Reiniciando…" **antes** do reinício. Nesse instante nada foi trocado ainda (a troca e a conferência são da partida, E6-4) e ela ainda pode falhar. Dizer "Restaurado" antes seria falso. Adotado: o texto acima, e "Restaurado: N livros" para a volta (7), quando é verdade.
- Antes de reiniciar: guardar o que estiver pendente (não há Leitor aberto: restaurar só existe na Estante) e soltar a instância única antes de iniciar o novo processo (`IReiniciadorDoApp`).

## 9. Na volta (7) e `dados.anterior` (8)

Avisos no canto, **ficam até a pessoa dispensar** (decisão do gestor adotada: o resultado é guardado até a Estante mostrá-lo; se o app fechar antes, mostra na próxima abertura). Ouro para sucesso, terracota para falha.

| ID · desfecho/código | 1ª linha | 2ª linha | Ações |
|---|---|---|---|
| `volta-restaurado` · `Restaurado` | Restaurado: 11 livros do backup de 5 dez, 09:30 | 4 marcadores, 6 destaques e 7 notas. | X |
| `volta-restaurado-ausentes` · `Restaurado` com ausentes | Restaurado: 11 livros do backup de 5 dez, 09:30 | 4 marcadores, 6 destaques e 7 notas. Elementos e Odisseia voltaram sem o PDF. | Ver quais · X |
| `volta-falhou` · `NaoRestaurado` + `restauracao_troca_falhou` | A restauração não terminou. Seus livros foram mantidos. | A biblioteca é a mesma de antes de restaurar. Tente de novo pelo menu de três pontos, no alto da biblioteca. Se falhar outra vez, os detalhes estão no log. | Abrir pasta de logs · X |
| `volta-nao-feita` · `restauracao_area_alterada` | A restauração não foi feita. Seus livros foram mantidos. | Os arquivos preparados para ela mudaram ou sumiram antes da troca; um antivírus ou uma limpeza de disco pode tê-los apagado. Restaure de novo pelo menu de três pontos, no alto da biblioteca. | X |
| idem · `restauracao_diario_invalido` | A restauração não foi feita. Seus livros foram mantidos. | O registro da restauração estava danificado. Restaure de novo pelo menu de três pontos, no alto da biblioteca. | X |
| `volta-ambiguo` · `restauracao_estado_ambiguo` (com `dados\` presente) | A restauração foi interrompida e nada foi apagado | O ALEXANDRIA abriu a biblioteca que está na pasta de dados. Confira se os livros e as notas mais recentes estão aqui. Se faltar algo, não restaure de novo: os detalhes do que houve estão no log. | Abrir pasta de logs · X |
| `volta-anterior-pendente` · `restauracao_anterior_pendente` | A restauração não foi feita. Seus livros foram mantidos. | Uma restauração antiga deixou a pasta “dados.anterior”, com a biblioteca de antes dela. Mova essa pasta para fora da pasta do ALEXANDRIA (a Área de Trabalho serve) e restaure de novo. Assim nada se perde. | Mostrar na pasta · X |

- "Seus livros foram mantidos" só onde o código garante que `dados\` é a biblioteca de antes (`NaoRestaurado`, E6-4). No estado ambíguo, não se promete isso.
- "Mostrar na pasta" abre o Explorer com `dados.anterior` selecionada; o caminho absoluto não aparece na tela.
- `OutraInstanciaViva`: sem aviso (a segunda instância já tem a janela própria).
- **Livro sem o PDF na Estante** (novo, proposto): legenda com ícone de página cortada + "Sem o PDF" (12 tinta2), como "Digitalizado · sem busca". Abrir leva ao erro A-01 já aprovado. Não havia estado para isso, e `RestauracaoAgendada` promete que a Estante o mostre.
- "Restaurado: 1 livro do backup…"; marcas com a regra de lista de LEITOR-ERROS 13.4 ("1 marcador, 2 destaques e 1 nota."); sem nenhuma marca, a 2ª linha some.

## 10. Falha de partida `RestauracaoIrrecuperavel` (9) · `partida-irrecuperavel`

Janela de partida aprovada (480, pedra, faixa com a marca 16 + ALEXANDRIA e só Fechar; farol desde 2026-12-14). Substitui o texto provisório de `TextosDePartida.cs`. Botão secundário: **Abrir a pasta do ALEXANDRIA** (resposta 4A).

- Título: **A restauração não terminou**
- tinta2: Uma restauração de backup foi interrompida, e o ALEXANDRIA não conseguiu pôr a pasta de dados de volta no lugar.
- mármore: **Nada foi apagado e nenhuma biblioteca vazia foi criada.**
- tinta2, **variante pela pasta que existe** (corrigido depois do Olhar de fora, que achou "o log diz qual" um beco sem saída para quem não é técnico):
  - `dados.anterior` existe (print): "Seus livros e anotações estão na pasta “dados.anterior”, dentro da pasta do ALEXANDRIA." / "Para voltar a usar: feche esta janela, renomeie “dados.anterior” para “dados” e abra o ALEXANDRIA de novo. Até lá, ele não abre, para não criar uma biblioteca nova por cima."
  - só a área da restauração existe: "Seus livros e anotações estão na pasta “restauracao-…\dados”, dentro da pasta “temp” do ALEXANDRIA." / "Para voltar a usar: feche esta janela, mova essa pasta “dados” para a pasta do ALEXANDRIA e abra o ALEXANDRIA de novo. Até lá, ele não abre, para não criar uma biblioteca nova por cima."
  - nenhuma das duas (não deveria acontecer): "Seus livros e anotações não foram apagados, mas o ALEXANDRIA não encontrou a pasta deles. O log diz o que foi visto." / "Até lá, ele não abre, para não criar uma biblioteca nova por cima."
- tinta3 12: Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs
- Ações: **Abrir a pasta do ALEXANDRIA** (fantasma, esquerda; abre `%LOCALAPPDATA%\ALEXANDRIA`, que contém `logs`, `dados.anterior` e `temp`) · **Fechar** (secundário, foco, Enter/Esc).

Nenhum caminho absoluto com nome de usuário aparece. **Para o Hefesto (T-8, novo):** a falha de partida precisa dizer qual pasta existe (`dados.anterior`, área ou nenhuma) para a janela escolher a variante; o log repete a instrução em pt-BR.

## 11. Foco, teclado e leitor de tela

- **Menu …:** Tab até o botão; Enter, Espaço ou Alt+↓ abre; setas andam (itens desabilitados são pulados pelo teclado, mas lidos pelo leitor de tela como "indisponível" com o motivo no HelpText); Enter aciona; Esc fecha e devolve o foco ao botão. Sem atalho global novo (backup é periferia).
- **Barra durante o backup:** ordem de Tab: marca → busca → ordenar → progresso (não focável; `role=status`, LiveSetting Polite, anuncia só a troca de etapa, não cada arquivo) → **Cancelar** → …. Esc não cancela o backup (Esc é da busca).
- **Avisos:** não roubam o foco. F6 leva à região do aviso (FLUXO: barra → Continuar → grade → aviso). Ordem dentro: ações da esquerda para a direita → X. Erros com `LiveSetting=Assertive`, sucesso Polite.
- **Diálogos:** modais, prendem o foco, foco inicial no botão marcado em negrito nas tabelas, Enter = botão com foco, Esc = opção menos destrutiva (Cancelar / OK / Cancelar a restauração). Nome do diálogo = título; HelpText = corpo. A tabela "Agora × No backup" é lida linha a linha ("Livros: agora 12, no backup 11").
- **Preparo:** trilho com `RangeValue` (0–100) e nome "Preparando a restauração"; a etapa é anunciada ao mudar.
- **Seletores do Windows:** teclado e leitor de tela do próprio sistema.
- **Sem cor sozinha:** sucesso × erro também pelo texto ("Backup salvo" × "O backup não foi feito"); desabilitado também pela linha de motivo; ausentes com ícone e texto.
- **Alto contraste:** `SystemColors` (regra do FLUXO 5); trilho e filetes viram a cor de destaque do sistema.

## 12. Tokens e componentes usados

Cores: `noite`, `pedra`, `poco`, `linha`, `marmore`, `tinta2`, `tinta3`, `ouro`, `ouro-tinta`, `terracota`; véu rgba(5,9,15,.6) e véu de arrastar rgba(5,9,15,.72) (receitas); `sombra-1` (menu, aviso, dica), `sombra-2` (diálogo, janela de partida). Fontes: Bahnschrift SemiCondensed (títulos 20, rótulos 12 caixa-alta), Segoe UI (13/12, caminhos). Raio 2. Espaçamentos 4/8/12/16/24/32. Nenhum hex novo na interface. Fora dos tokens, só no protótipo: as cores das capas (dado do PDF, iguais ao G3), o cinza do wireframe (como em leitor-erros) e os diálogos do Windows desenhados em esquema **com os tokens** (a aparência real é a do sistema).

Contraste (pedra): mármore 12,9:1 · tinta2 7,3:1 · tinta3 5,3:1 (itens desabilitados, caminhos, meta; recalculado em 2026-12-12: #9A9484 sobre #16213A = 5,29:1. Itens desabilitados usam a cor tinta3, nunca opacidade: a .45 o texto cairia para 2,05–3,70:1, ver 4.1) · terracota 5,2:1 (texto de falha do "backup antes") · ouro sobre pedra 7,1:1 (trilho, filete). Véu de arrastar: etiqueta sobre pedra, as mesmas razões. Nenhum texto sobre a madeira nem sobre o grão.

## 13. Divergências do protótipo, de receitas.md e do FLUXO (propostas de texto para `receitas.md`, sem sobrescrever)

| # | Onde | Hoje | Proposta |
|---|---|---|---|
| D-1 | `estante-backup` (G3) | Diálogo modal "Fazendo backup", "cerca de 1 min" | Progresso na barra (se A for aprovada); sem estimativa de tempo |
| D-2 | `estante-backup` / `estante-backup-ok` | `alexandria-2026-12-12.zip` | `ALEXANDRIA-2026-12-12-1402.alexandria-backup` (nome real) |
| D-3 | `estante-backup-ok` | Aviso sem X; caminho antes do resumo | X adicionado (regra "com ação, fica até ser fechado"); ordem: título · caminho · resumo |
| D-4 | `estante-restaurar` | Frase "A biblioteca atual (12 livros, 9 notas)… (11 livros, 7 notas)" | Tabela Agora × No backup com marcadores, destaques e notas; avisos de versão e ausentes |
| D-5 | `estante-menu-geral` | Largura 280; "Último backup… / D:\Backups" | Largura 300; destino no item "Fazer backup / em D:\Backups"; item "Fazer backup em outra pasta…" |
| D-6 | ARCHITECTURE 5.5 (A-03) | "Restaurado: N livros. Reiniciando…" antes do reinício | "Reiniciando para concluir a restauração" antes; "Restaurado: N livros…" na volta (resposta 2A) |
| D-7 | `TextosDePartida.cs` (`RestauracaoIrrecuperavel`) | Texto provisório citando `dados.anterior` e `restauracao-…` | Seção 10 |
| D-8 | Estante · legenda | Não existe estado para livro sem PDF | "Sem o PDF" com ícone (seção 9) |
| D-9 | Ícones | — | Novos SVG na grade 18, traço 1,5: `restaurar` (seta circular) e `sempdf` (página cortada) |

Texto proposto para `receitas.md` (Componentes), **só depois da aprovação**:
> - **Progresso de backup:** como o de importação, no lugar de Importar PDF: rótulo BACKUP (display 12 tinta3), etapa (Preparando a cópia · Copiando N de M arquivos · Conferindo N de M arquivos · Concluindo), trilho 96×2 ouro com pesos 5/70/23/2, Cancelar (fantasma; some em Concluindo; dica "Para o backup e apaga o arquivo incompleto"). Durante o backup, importar, remover, fazer backup e restaurar ficam indisponíveis, com o motivo "Indisponível até o backup terminar"; arrastar mostra "Espere o backup terminar para importar" com contorno tinta3.
> - **Menu … (backup):** "Fazer backup" com o destino lembrado embaixo (12 tinta3), "Fazer backup em outra pasta…", "Restaurar backup…", "Abrir pasta da biblioteca"; meta "Último backup: …" ou "Nenhum backup ainda".
> - **Restaurar (revisto):** tabela Agora × No backup (Livros, Marcadores, Destaques, Notas), "A biblioteca atual é substituída pela do backup. O que não estiver nele é apagado." (mármore), avisos de versão anterior e de PDFs ausentes, "Isso não pode ser desfeito."; o preparo e o "Fazer backup antes" acontecem dentro do mesmo diálogo.
> - **Aviso de erro de backup:** filete terracota, sem ícone, "O backup não foi feito: <causa>" + ação; Tentar de novo e/ou Escolher outra pasta…; fica até ser fechado.

## 14. Riscos técnicos (Hefesto e Demeter)

- **T-1 Causas que o código não separa:** `backup_destino_invalido` cobre pasta inexistente, sem permissão, dentro do app, FAT32 grande demais e nome inválido; `backup_sem_espaco` e `restauracao_sem_espaco` não trazem os números (precisa × livre). Para os textos da 5.2 e 7: expor uma subcausa (ex.: `MotivoDoDestino`) e os dois números no `Erro`. Sem isso, a UI usa os textos genéricos já escritos acima.
- **T-2 Aviso da volta persistido:** hoje (E6-4) o resultado da recuperação só vive na partida que o executou. A decisão adotada pede guardá-lo (ex.: em `config.json`) até a Estante mostrá-lo e a pessoa dispensar.
- **T-3 Bloqueio de importar/remover:** não existe (E6-1 adiou para o E6-5). Precisa de um estado único "operação de biblioteca em andamento" (importação, backup, restauração) consultado pela barra, pelos menus, pelo Del, pelo arrastar, pelo Ctrl+O e pelo A-01.
- **T-4 Títulos dos ausentes:** `InfoBackup.Ausentes`/`Divergentes` trazem `livros/<id>/<nome>.pdf`; a UI busca o título pelo `<id>`. Na inspeção de um backup, os livros ausentes podem não existir no banco atual: o título tem de vir do manifesto (hoje não vem) ou a lista mostra só a contagem.
- **T-5 Pasta lembrada:** só grava depois de sucesso; `IConfiguracaoLocal` ainda não existe (E6-1).
- **T-6 `dados.anterior` antecipado (resposta 3A, repassado ao Hefesto):** checar `Directory.Exists(dados.anterior)` na inspeção, antes de preparar, evita preparar 1 GB para recusar na partida.
- **T-7 Reinício:** soltar a instância única antes de iniciar o novo processo (`IReiniciadorDoApp`); o "Reiniciando" fica ≥ 1,5 s.

## 15. Segunda checagem (leitura crítica minha; o Olhar de fora com agente novo fica para depois da escolha da organização)

| Gravidade | Achado | O que fiz |
|---|---|---|
| Alta | "Restaurado: N livros. Reiniciando…" afirmava algo que ainda não aconteceu | Texto trocado (resposta 2A) |
| Alta | O G3 restaurava sem dizer que marcadores e destaques também são substituídos | Tabela com as 4 contagens |
| Alta | Sem bloqueio visível, a pessoa importaria durante o backup e o livro ficaria fora sem aviso | Seção 4.4 |
| Média | Caminho repetido no menu (item e meta) | Caminho só no item |
| Média | "cerca de 1 min" sem base confiável | Removido |
| Média | Erro do FAT32 e "dentro do app" com "Tentar de novo" seria um laço | Esses só oferecem "Escolher outra pasta…" (o estado escolhe a ação) |
| Baixa | Em 1024 a busca encurta ("Buscar por título ou …") com o progresso na barra | Igual à importação aprovada; mantido |
| Baixa | Aviso de ausentes tem 3 linhas e 2 ações | Mantido: cada linha carrega um dado; "Ver quais" é a única forma de ver os nomes além de 2 |

Fugas da régua inventadas por mim: tabela no diálogo (componente novo, com tokens existentes), menu de 300, contorno tinta3 no arrastar recusado, linha de motivo sob item de menu desabilitado, ícones `restaurar` e `sempdf`. Nenhuma cor nova.

### 15.1 Olhar de fora (2026-12-12, 3 agentes novos, um por caminho, sem contexto; modelo diferente)

| Caminho | Achado (gravidade dele) | Decisão |
|---|---|---|
| Backup | "Empacotando" é jargão e "5 de 13" não bate com 12 livros (baixa/média, também na restauração) | **Corrigido:** "Copiando 5 de 13 arquivos" / "Conferindo 9 de 13 arquivos" |
| Backup | Cancelar sem confirmação (média) | Mantido: só se perde tempo; a dica diz o que acontece. O backup anterior nunca é tocado (arquivo novo por backup) |
| Backup | Aviso de ausentes denso e "pode sumir" (média) | Já fica até ser fechado (com ação); mantido |
| Backup | Lista de ausentes sem próximo passo (média) | Limite conhecido: "Localizar o PDF…" é pós-MVP (DEC-029). Mantido sem prometer |
| Backup | Véu de arrastar parece travamento; FAT32 é jargão (baixa) | Mantidos: o véu é o aprovado (DEC-025); FAT32 vem explicado ("aceita arquivos de até 4 GB") |
| Restauração | "Até lá… o que for anotado agora se perde" sugere perda silenciosa (alta) | **Corrigido:** frase retirada; o diálogo não se dispensa sem escolher |
| Restauração | `recusa-anterior` manda apagar a biblioteca antiga com base num "se" (alta, também na volta) | **Corrigido:** "Mova essa pasta para fora da pasta do ALEXANDRIA (a Área de Trabalho serve) e restaure de novo. Assim nada se perde." |
| Restauração | Não lista quais livros/notas se perdem (alta) | Pós-MVP já registrado em `gosto.md`; contagens mantidas (decisão anterior) |
| Restauração | Avisos somem no "Fazer backup antes" (média); não diz se o Cancelar cancela tudo (média) | **Corrigido na especificação:** o corpo não muda; linha "A pergunta de restaurar continua aqui depois." |
| Restauração | Seletor pré-seleciona um arquivo do meio (média) | Comportamento do Windows; o esquema deixa claro qual foi clicado. Sem mudança |
| Restauração | "Reiniciando" sem saída se travar (média) | Se o reinício falha, vira `reinicio-falhou` (existe). Mantido |
| Volta | Falha de partida depende de ler o log (alta) | **Corrigido:** a janela diz a pasta e o passo (variantes na seção 10; T-8) |
| Volta | "menu …" não é um caminho claro (média) | **Corrigido:** "pelo menu de três pontos, no alto da biblioteca" (frase já aprovada na partida) |
| Volta | Estado ambíguo vago (alta) | **Corrigido em parte:** "Confira se os livros e as notas mais recentes estão aqui. Se faltar algo, não restaure de novo: os detalhes do que houve estão no log." O app não sabe qual biblioteca abriu; prometer mais seria falso |
| Volta | "Sem o PDF" não diz o que fazer (média) | Abrir o livro leva ao A-01 aprovado, que diz o que fazer. Mantido |
| Volta | Em 1024 o aviso cobre títulos (baixa) | Regra aprovada: a estante rola quando o aviso cobre um livro citado. Mantido |

## 16. Critérios de aceite (para a Demeter, depois da aprovação)

1. Cada código de `CodigosDeErro.Backup` e `.Restauracao` cai no estado das seções 5–10; nenhum texto do catálogo técnico aparece.
2. Textos exatamente como aqui (dados vêm do backup e da biblioteca), com concordância de número.
3. Durante backup, preparo de restauração ou restauração agendada, os 8 pontos da 4.4 se comportam como descrito (Editar informações incluído), com o motivo de cada estado (17.2); durante uma importação, o menu … fica como em `menu-importando`.
4. Cancelar no backup apaga o incompleto e não mostra aviso; em Concluindo não há Cancelar.
5. "Restaurado: N livros…" só aparece depois que a partida confirmou a troca; avisos da volta sobrevivem a fechar o app antes de vê-los.
6. Foco inicial, Enter e Esc como na seção 11 (Narrator).
7. Prints a 100% e 125% em 1280×800 e 1024×700 comparados com `prints/` no G6.

## 17. Textos acrescentados na implementação (aprovados 2026-12-12; revisão final no G6)

Textos que a Demeter escreveu em `src/Alexandria.Desktop/Backup/TextosDeBackup.cs` (e dois avisos em `BackupDaEstanteViewModel*.cs`) para casos que este desenho não cobria. **Aprovados pelo gestor em 2026-12-12** ("Sim, aplicar e iniciar E5-1"); transcritos aqui palavra por palavra. A revisão final acontece no G6, quando o gestor vir a tela. As sugestões da 17.7 **não estão aplicadas**: o código não foi alterado.

### 17.1 Sem espaço na pasta do aplicativo (`backup_sem_espaco` + subcausa `EspacoInsuficienteNaPastaDoAplicativo`) · aviso terracota
| 1ª linha | 2ª linha | Ações |
|---|---|---|
| O backup não foi feito: falta espaço no disco da biblioteca | O ALEXANDRIA precisa de espaço temporário nesse disco para preparar a cópia. Libere espaço e tente de novo. | Tentar de novo |

Também novo: `backup_sem_espaco` **sem os números** usa "O backup precisa de mais espaço livre nesse disco. Libere espaço ou escolha outra pasta." (a 5.2 previa "cerca de 1,2 GB" pela soma dos arquivos; a implementação não tem a estimativa e não a inventa).

### 17.2 Operação em andamento e motivos por estado
`backup_ocupado` e `operacao_bloqueada` (aviso terracota):
| 1ª linha | 2ª linha | Ações |
|---|---|---|
| O backup não foi feito: há outra operação em andamento | Espere a importação ou a restauração terminar e tente de novo. Nada foi alterado. | Tentar de novo |

Motivos do bloqueio (4.4) quando quem bloqueia é a restauração, não o backup:
| Onde | Preparando a restauração | Restauração esperando o reinício |
|---|---|---|
| Menu … (linha meta) | Backup e restauração indisponíveis até a restauração ser preparada | Backup e restauração indisponíveis: a restauração espera o ALEXANDRIA reiniciar |
| Menu do livro e Leitor | Indisponível até a restauração ser preparada | Indisponível até o ALEXANDRIA reiniciar |
| Véu de arrastar | Espere a restauração ser preparada para importar | Espere o ALEXANDRIA reiniciar para importar |
| Del (leitor de tela) | Remover indisponível até a restauração ser preparada | Remover indisponível até o ALEXANDRIA reiniciar |
| F2 (leitor de tela) | Editar indisponível até a restauração ser preparada | Editar indisponível até o ALEXANDRIA reiniciar |

Reserva do menu … (estado não previsto): "Backup e restauração indisponíveis agora". F2 durante o backup: "Editar indisponível até o backup terminar" (o texto do Del com "Editar" no lugar de "Remover").

### 17.3 Reservas para códigos e subcausas desconhecidos
| Onde | Texto |
|---|---|
| Erro de backup (aviso terracota; Tentar de novo · Escolher outra pasta…) | O backup não foi feito: aconteceu um erro inesperado / Nada ficou pela metade na pasta. Os detalhes estão no log. Tente de novo ou escolha outra pasta. |
| Recusa da inspeção (diálogo 6.4; OK) | Não deu para conferir este backup / Algo inesperado impediu a conferência de “<arquivo>”. Os detalhes estão no log. / Nada foi alterado. |
| Erro do preparo (diálogo 7; Abrir pasta de logs · Tentar de novo · Fechar) | Não deu para preparar a restauração / Algo inesperado impediu o preparo. / Nada foi alterado. / Tente de novo. Se o erro voltar, os detalhes estão no log. |
| Volta não restaurada com código desconhecido (aviso terracota; X) | A restauração não foi feita. Seus livros foram mantidos. / Restaure de novo pelo menu de três pontos, no alto da biblioteca. Se falhar outra vez, os detalhes estão no log. |
| Volta restaurada sem data no nome do arquivo | Restaurado: 11 livros do backup |
| Volta restaurada, sem os títulos (ou mais de 100 livros sem PDF) | 1 livro voltou sem o PDF. / 3 livros voltaram sem o PDF. |

### 17.4 Depois de restaurar · "Ver quais" (diálogo de lista, como `backup-ausentes-lista`)
- Título: **Livros que voltaram sem o PDF**
- Texto: **Estes livros voltaram com as anotações, mas sem o PDF, porque ele não estava no backup.**
- Lista título + nome do arquivo; Fechar (secundário, foco; Esc).

### 17.5 Falha ao cancelar a restauração agendada (`CancelarRestauracaoAgendadaAsync` falhou) · aviso terracota, fica até fechar
| 1ª linha | 2ª linha |
|---|---|
| Não deu para cancelar a restauração | Ela acontece na próxima vez que o ALEXANDRIA abrir. Os detalhes estão no log. |

### 17.6 Erro inesperado na tela de backup e restauração · aviso terracota, fica até fechar
| 1ª linha | 2ª linha |
|---|---|
| Algo deu errado | O detalhe técnico foi gravado no registro (log). |

### 17.7 Sugestões de revisão para o G6 (régua do `gosto.md`: sem "Ops"; 1ª linha = o que houve; 2ª = consequência e ação; concordância pt-BR)

| # | Texto | Problema | Sugestão |
|---|---|---|---|
| R-1 (alta) | "Algo deu errado" / "O detalhe técnico foi gravado no registro (log)." | 1ª linha não diz o que houve (frase genérica, a mesma de qualquer app); 2ª não diz consequência nem ação; "registro (log)" destoa do resto ("os detalhes estão no log") | "O backup ou a restauração parou por um erro inesperado" / "Tente de novo pelo menu de três pontos, no alto da biblioteca. Os detalhes estão no log." (sem prometer "nada foi alterado": nesse ponto o código não sabe) |
| R-2 (média) | "falta espaço em {disco}" e "no disco {disco}" quando não há letra de unidade | `Disco()` devolve "esse disco" para pasta de rede; o texto vira **"falta espaço em esse disco"** (falta a contração "nesse"). No preparo, `DiscoDosDados` vazio vira **"no disco esse disco"** (3 textos: sem espaço, falha na área, não agendada) | Sem letra: "O backup não foi feito: falta espaço nesse disco" e "…livres no disco onde fica a biblioteca" / "…na pasta temporária da biblioteca" / "…não pôde ser gravado no disco da biblioteca" |
| R-3 (média) | "O backup não foi feito: falta espaço no disco da biblioteca" / "…espaço temporário nesse disco…" | A pessoa não sabe qual é "o disco da biblioteca"; os outros erros de espaço dizem a letra | "O backup não foi feito: falta espaço em C:, onde fica a biblioteca" / "O ALEXANDRIA precisa de espaço temporário nesse disco para preparar a cópia. Libere espaço e tente de novo." (mesma forma do erro do preparo) |
| R-4 (média) | Reserva do erro de backup: "Nada ficou pela metade na pasta." | Para um erro **desconhecido**, a frase promete uma limpeza que o código pode não garantir (regra da 5.2: "o texto não promete limpeza à toa") | Confirmar com o Hefesto se o `.partial` é apagado em qualquer falha; se não, tirar a frase: "O backup não foi feito: aconteceu um erro inesperado" / "Os detalhes estão no log. Tente de novo ou escolha outra pasta." |
| R-5 (baixa) | "há outra operação em andamento" / "Espere a importação ou a restauração terminar…" | "operação" é palavra de sistema; a 2ª linha faz a pessoa adivinhar qual das duas | Se o código souber qual é: "O backup não foi feito: uma importação está em andamento" / "Espere ela terminar e tente de novo." Se não souber, manter |
| R-6 (baixa) | "Restaure de novo… Se falhar outra vez…" (volta com código desconhecido) | O título diz "não foi feita", e "falhar outra vez" supõe uma falha que o título não nomeou | "Restaure de novo pelo menu de três pontos, no alto da biblioteca. Se não der certo, os detalhes estão no log." |

Sem problema de tom: 17.2 (motivos e véu seguem a forma já aprovada "Indisponível até…"/"Espere… para importar"), 17.3 recusa e preparo, 17.4 e 17.5. Nenhum texto usa "Ops". A concordância de número dos textos contados (1 livro / N livros, voltou / voltaram) está certa.
