# G6 — Roteiro de validação real do ALEXANDRIA

- **Status:** rascunho para aprovação do gestor. Nenhuma rodada executada. Nenhum item aprovado.
- **Data:** 2026-12-14
- **Base:** `docs/ARCHITECTURE.md` (9.6, 9.7, 9.8, 9.2.1, 8.3, 8.5, 8.6, R-17 a R-20), `docs/WORKFLOW.md` (G6), `memory/CURRENT_STATUS.md`, `memory/DECISIONS.md` (DEC-020, DEC-026, DEC-033 a DEC-053), `design/alexandria/` (prints dos estados aprovados).
- **Regra:** este documento não aprova nada. Só o gestor aprova, por mensagem explícita, registrada em `memory/APPROVALS.md`. Silêncio não é aprovação.

---

## Como ler este roteiro

**Origem de cada afirmação**

- **[FATO]**: conferido nos documentos, registros ou arquivos citados.
- **[HIPÓTESE]**: suposição a confirmar antes ou durante a rodada.
- **[DÚVIDA]**: pergunta aberta para a Shaka ou para o gestor.

**Resultado de cada item:** Passou, Falhou ou Não testado. Passou exige evidência (observação com detalhe ou print). Não testado precisa de motivo. Um item de "observação sem critério" serve para registrar o comportamento de uma decisão ainda pendente; não é aprovado nem reprovado.

**Severidade sugerida quando falha**

- **Crítica:** perda ou corrupção de dado, app ou instalador que não abre, reinício que deixa a biblioteca inconsistente. Bloqueia o G6.
- **Alta:** fluxo principal do MVP quebrado sem contorno, ou critério de 8.5 não atendido. Bloqueia o G6, salvo aceite por escrito do gestor.
- **Média:** funciona com contorno, ou diverge do desenho aprovado de forma que muda a leitura da tela.
- **Baixa:** cosmético ou texto.

**Como o gestor devolve o resultado:** uma linha por item, no formato `ID | Passou/Falhou/Não testado | observação | print (caminho, se houver)`. Os prints ficam fora de `livros\` e fora do repositório. [DÚVIDA: pasta de evidências; a Shaka define.]

**Pasta de teste sugerida:** `C:\Users\H\Documents\AlexandriaTeste\` (fora do repositório e fora de `livros\`). [HIPÓTESE: caminho sugerido, não definido em documento.]

---

## 0. Pré-requisitos

### 0.1 Do gestor, antes da primeira rodada

1. **Fechar o ALEXANDRIA por completo.** Janela principal, janela do leitor e processos `Alexandria.exe` e `Alexandria.Extractor` (pelo Gerenciador de Tarefas, se restarem). [FATO] `tools\gerar-instalador.ps1` recusa gerar o instalador se algum deles estiver aberto (DEC-052). [FATO] Arquivos em uso impedem a substituição na atualização.
2. **Instalar o Inno Setup 6.3 ou mais novo**, pelo site oficial `jrsoftware.org`. [FATO] `instalador\Alexandria.iss` usa `x64compatible`, que exige 6.3+ (ARCHITECTURE 9.8, item 1). [FATO] A instalação do Inno Setup é do gestor (APPROVALS, E7-4). Não instalar outras ferramentas sem pedir.
3. **Criar uma pasta de teste com cópias dos 16 PDFs.** Copiar de `livros\` para a pasta de teste. Importar sempre a partir da cópia. Nunca apontar o diálogo de importação para `livros\`. [FATO] Em uma verificação anterior, o diálogo abriu em `livros\` e PDFs foram lidos de lá (registro em `memory/CURRENT_STATUS.md`, atualização de E2-5).
4. **Não usar a biblioteca real na primeira rodada.** [DÚVIDA] Forma de isolar os dados: a variável `ALEXANDRIA_RAIZ_DE_DADOS` aponta outra pasta de dados (DEC-020; lida na partida em `src\Alexandria.Desktop\Composicao\OpcoesDePartida.cs`). [DÚVIDA] Se ela vale para o app instalado e aberto pelo atalho, a Shaka confirma antes da rodada 1. Sem isso, o app usa `%LocalAppData%\ALEXANDRIA\dados` [FATO, DEC-017], que é a mesma pasta da biblioteca do gestor se ele já tiver usado a versão de desenvolvimento. [HIPÓTESE] Nesse caso, copiar a pasta inteira antes.
5. **Espaço livre.** [HIPÓTESE] Pelo menos 2 GB para instalação, dados de teste e backups da rodada 1. Para o teste ZIP64 (R-18), é preciso espaço acima de 4 GB no destino. Referências: publicação de teste de 236,4 MB e zip de cerca de 103 MB (CURRENT_STATUS, E7-4).
6. **Dispositivos de destino (R-19).** Pen drive NTFS. Se houver, pen FAT32 e exFAT, mas sem formatar nenhum disco que tenha dados. Pasta em rede e pasta sincronizada pelo OneDrive. [DÚVIDA] Quais destes o gestor tem disponíveis.
7. **Escala do Windows.** Testar em 100%, 125% e 150% (Configurações > Sistema > Tela). [FATO] A máquina do gestor é Windows 10 Home 19045 em cerca de 125% (ARCHITECTURE 8.7). 125% é o caso mais comum.
8. **Recursos de acessibilidade.** O gestor liga o Narrador e o contraste elevado só nas rodadas indicadas, e desliga depois.
9. **Tempo.** [HIPÓTESE] Duas ou três sessões de cerca de 1h30. Ao fim de cada rodada, o gestor registra o que sobrou como "Não testado".

### 0.2 Da Shaka, antes da rodada (sem o gestor)

1. Confirmar que nenhum processo do ALEXANDRIA está rodando.
2. **Build Release completo, com 0 avisos.** [HIPÓTESE] Comando: `dotnet build Alexandria.sln -c Release` (confirmar). [FATO] O Release está desatualizado e precisa ser refeito (CURRENT_STATUS, E7-4; ARCHITECTURE 9.6, item 14).
3. **Suíte completa** (Domain, Application, Infrastructure, Desktop). [FATO] DEC-033 prevê a suíte completa no G6. Última contagem conhecida: 4.496 testes passando (CURRENT_STATUS, 2026-12-14). Registrar a contagem nova.
4. **Publicar:** `tools\publicar.ps1`. Saída: `artefatos\publicacao\Alexandria-<versão>-<data-hora>\`. [FATO] Cabeçalho do script.
5. **Verificar a publicação:** `tools\verificar-publicacao.ps1 -Pasta artefatos\publicacao\<pasta>`. [FATO] Cabeçalho do script.
6. **Hashes dos 16 livros** em `livros\` inalterados (esperado: 0 divergentes). [FATO] Prática de todas as rodadas do E5 e E7.
7. **Gerar o instalador** depois de o gestor instalar o Inno Setup: `tools\gerar-instalador.ps1 -Pasta artefatos\publicacao\<pasta>`. Saída: `artefatos\instalador\Alexandria-0.1.0-Setup.exe`. [FATO] `instalador\Alexandria.iss`, `OutputDir` e `OutputBaseFilename`. [FATO] A versão 0.1.0 é provisória (DEC-047).
8. **Registrar tamanho e SHA-256** do Setup e da pasta publicada. [FATO] O tamanho do Setup é só estimativa ("~100 MB", ARCHITECTURE 9.8, item 6).
9. **Verificar as cópias da pasta de teste** contra `livros\` por hash (script, não pelo app).
10. **Preparar as fixtures de PDF problemático:** protegido só para abrir, truncado, não-PDF, vazio, sem texto (escaneado sintético), texto inclinado e duas colunas. [DÚVIDA] Pasta exata em `tests\fixtures\` (nomes em ARCHITECTURE 8.4).
11. **Preparar as cópias adulteradas** para os testes de recusa de backup (1 byte alterado, pacote mais novo, arquivo que não é backup). Preparar também banco de versão mais nova ou corrompido, só em pasta de teste. [HIPÓTESE] Feito com `ALEXANDRIA_RAIZ_DE_DADOS`, se a Shaka confirmar o item 4 do 0.1.
12. **Limpar os temporários ao fim** de cada rodada: `%TEMP%\alexandria-tests`, rascunhos e cópias criados para o teste (DEC-041).

---

## 1. Rodadas, em ordem

A ordem segue a dependência: cada rodada usa o que a anterior validou. Os itens de risco de dado estão nas rodadas 2, 3, 5 e 7, e os de severidade Crítica são marcados.

| Rodada | Tema | Itens | Sessão sugerida |
|---|---|---|---|
| R1 | Instalador | I-01 a I-10 | 1 |
| R2 | Primeira partida e reindexação | P-01 a P-08 | 1 |
| R3 | Importação | M-01 a M-08 | 1 |
| R4 | Estante | E-01 a E-10 | 1 |
| R5 | Leitor: leitura, marcas, destaques, notas, erros | L-01 a L-22 | 2 |
| R6 | Busca no leitor | B-01 a B-12 | 2 |
| R7 | Backup e restauração, com reinício real | K-01 a K-16 | 2 |
| R8 | Acessibilidade e escala | A-01 a A-10 | 3 |
| R9 | Atalhos e foco | T-01 a T-08 | 3 |
| R10 | Opcional, com biblioteca real (só com acordo do gestor) | O-01 a O-03 | depois |

---

### R1. Instalador

**Pré-condição:** 0.2 itens 1 a 8 feitos. Nenhum ALEXANDRIA aberto. Máquina do gestor.

**I-01 — Compilar o script (Shaka prepara; o gestor só confirma o Inno Setup instalado).** [Crítica]
- Passos: a Shaka roda `tools\gerar-instalador.ps1` com a pasta publicada.
- Esperado: `Alexandria-0.1.0-Setup.exe` gerado, sem erro do ISCC.
- Base: ARCHITECTURE 9.8, item 1. Diretivas a verificar no ISCC: `x64compatible`, `BrazilianPortuguese.isl`, `ForceCloseApplications=no`. [FATO] Os testes automáticos não compilam o `.iss`.

**I-02 — Instalação limpa, por usuário.** [Alta]
- Passos: executar o Setup. Não pedir permissão de administrador. Escolher o caminho padrão. Concluir.
- Esperado: instalação sem UAC; atalho no menu Iniciar; o app abre e mostra a Estante vazia (`design/alexandria/estados/estante-vazia.png`).
- Registrar: caminho de instalação que o Setup propôs (não está fixado em documento). [FATO] Instalação por usuário, `PrivilegesRequired=lowest`, em `instalador\Alexandria.iss`.
- Base: DEC-021 (pasta autocontida, instalador por usuário).

**I-03 — Idioma do instalador.** [Média]
- Passos: na primeira tela do Setup, conferir o idioma.
- Esperado: textos em português do Brasil. [HIPÓTESE] Depende de `BrazilianPortuguese.isl` estar disponível (I-01).

**I-04 — Setup com o app aberto.** [Alta]
- Passos: abrir o ALEXANDRIA. Executar o Setup de novo.
- Esperado: o Setup não substitui arquivos em uso. Registrar o que ele pede ou se recusa. [HIPÓTESE] `ForceCloseApplications` está em "no", então o Setup deve pedir para fechar o app.
- Observação: o script de geração recusa com app aberto (DEC-052), mas isso é outro caso.

**I-05 — Atualização por cima (mesma versão).** [Crítica]
- Passos: com dados de teste criados (1 livro importado, 1 marcador, 1 nota), executar o mesmo Setup por cima da instalação.
- Esperado: o app abre com os mesmos dados. Nenhum arquivo de `dados\` é perdido.
- Limite: não há segunda versão para testar atualização real. [FATO] Só a 0.1.0 existe (DEC-047). Registrar como parcial se a versão for a mesma.

**I-06 — Desinstalar, respondendo "Não" à pergunta sobre os dados.** [Crítica]
- Passos: Configurações > Aplicativos > ALEXANDRIA > Desinstalar. Na pergunta sobre os dados, escolher **Não** (padrão).
- Esperado: o app sai. A pasta `%LocalAppData%\ALEXANDRIA\dados\` continua com livros e banco. [FATO] O padrão da pergunta é "Não" e a desinstalação silenciosa nunca apaga dados (`instalador\Alexandria.iss`).

**I-07 — Desinstalar, respondendo "Sim".** [Alta]
- Passos: repetir a desinstalação escolhendo **Sim**. Antes, a Shaka confere o conteúdo de `dados\` para comparar.
- Esperado: o que o script promete. Registrar exatamente o que sumiu.
- Observação: [DÚVIDA] o comportamento exato de "Sim" está no script, não em documento de produto. Confirmar com a Shaka antes.

**I-08 — Reinstalar depois de desinstalar com "Não".** [Crítica]
- Passos: instalar de novo e abrir.
- Esperado: a biblioteca de I-06 aparece, com livros, marcadores e notas.
- Se a biblioteca não aparecer, parar a rodada e registrar como Crítica.

**I-09 — WebView2 ausente.** [Alta; não testado se não houver máquina sem o runtime]
- Passos: somente em máquina sem o WebView2 Runtime. Executar o Setup.
- Esperado: o Setup mostra uma mensagem com o endereço da Microsoft e **não baixa nada**. A instalação continua. Ao abrir, o app mostra a própria mensagem de WebView2 ausente (estado de partida, `design/alexandria/partida/prints/webview2.png`).
- Base: [FATO] `Alexandria.iss` só informa (pendência do gestor aceita: "só informar", CURRENT_STATUS e DECISIONS, resolução de E7). [FATO] ARCHITECTURE 9.8, item 3.
- Observação: não desinstalar o WebView2 da máquina do gestor para este teste.

**I-10 — SmartScreen e assinatura.** [Baixa; observação]
- Passos: na primeira execução do Setup e do `Alexandria.exe`, registrar o aviso do Windows.
- Esperado: aviso de editor desconhecido. [FATO] Sem assinatura (ARCHITECTURE 9.8, item 4; 7(e) item 6). Não é defeito. Ir para a risco residual no G7.
- Registrar também: ícone do instalador e `AppPublisher` "ALEXANDRIA" (provisórios; ARCHITECTURE 9.8, item 5).

---

### R2. Primeira partida e reindexação

**Pré-condição:** R1 feito. Biblioteca de teste vazia ou com 1 livro da pasta de teste.

**P-01 — Primeira abertura.** [Crítica]
- Passos: abrir o app pelo atalho.
- Esperado: janela principal em menos de 2 segundos (medido 0,4 a 0,6 s para o leitor, a quente; a primeira abertura é mais lenta). [FATO] Medidas do E3-2 são do leitor, não da partida. A janela não pode mostrar erro.
- Observação: anotar o tempo real com cronômetro.

**P-02 — Partida em Windows 10 22H2 (R-03).** [Alta]
- Passos: a máquina do gestor já está em 19045 (22H2). Registrar a versão do Windows (`winver`).
- Esperado: o app abre e roda. [FATO] R-03 pede validação no G6.

**P-03 — Instância única.** [Alta]
- Passos: com o app aberto, abrir de novo pelo atalho.
- Esperado: a segunda abertura não cria outra janela. A primeira recebe o foco. Pode aparecer uma janela de "já está aberto" (`design/alexandria/partida/prints/segunda.png`).

**P-04 — Banco de versão mais nova.** [Alta; Shaka prepara]
- Passos: a Shaka prepara a cópia do banco com versão maior em pasta de teste e aponta o app para ela (se o item 4 do 0.1 for confirmado). O gestor só abre e observa.
- Esperado: o app recusa e mostra a janela própria de banco mais novo (`partida/prints/banco-novo.png`). Nada é alterado no banco.

**P-05 — Banco danificado.** [Alta; Shaka prepara]
- Esperado: janela de banco danificado (`partida/prints/banco-danificado.png`), sem criar banco vazio por cima. [FATO] DEC-022 e `FalhaDePartida`.

**P-06 — Falha de migração e cópia pré-migração.** [Crítica; não testado sem migração real]
- Passos: [DÚVIDA] a Shaka confirma se existe migração pendente no build atual. Se não existir, o item fica Não testado.
- Esperado: cópia em `dados\migracoes\` antes da migração, verificada; se a cópia falhar, a migração não roda (DEC-051; `partida-copia-falhou`).
- Observação: [FATO] "Cópia pré-migração é obrigatória antes da primeira migração real v2" (CURRENT_STATUS, E7-5). Ainda sem comando de restauração da cópia no app (DEC-051, pendência 4).

**P-07 — Reindexação na primeira abertura.** [Média; não aplicável à instalação limpa]
- [HIPÓTESE] A reindexação por versão do normalizador só roda quando há índice de versão anterior. Numa instalação limpa não há o que reindexar. Para medir, a Shaka prepara um banco com índice da versão anterior (v1) em pasta de teste.
- Esperado (quando há índice v1): o app reindexa em segundo plano, uma tentativa por abertura, sem travar a Estante. [FATO] Estimativa de cerca de 15 s para 16 livros (CURRENT_STATUS, E5-5).
- Observação: [FATO] `App.OnStartup` que dispara a fila não tem teste automático (ARCHITECTURE 9.7, item 7). Esta rodada é a única prova.

**P-08 — Estante responde durante a reindexação.** [Média]
- Passos: com P-07 em andamento, rolar a Estante e abrir um livro.
- Esperado: interface responde. A busca mostra "Ainda sem busca" ou equivalente, nunca travada.

---

### R3. Importação

**Pré-condição:** R2 feito. Pasta de teste com as cópias dos PDFs. Nenhum livro de `livros\` aberto no diálogo.

**M-01 — Importar um PDF pelo botão Importar.** [Crítica]
- Passos: Importar (Ctrl+O na Estante). Escolher `DomCasmurro.pdf` **da pasta de teste**.
- Esperado: progresso na barra; livro entra na Estante com capa e título/autor preenchidos. Aviso de fim aparece só se houver pulados ou falhas (DEC-014).
- Base: critério 1 de ARCHITECTURE 8.5.

**M-02 — Importar os 16 PDFs de uma vez.** [Alta]
- Passos: selecionar os 16 na pasta de teste e importar.
- Esperado: os 16 entram. Progresso e tempo total anotados. [FATO] Importar os 16 com texto leva cerca de 23 s (CURRENT_STATUS, E5-2). Medir.

**M-03 — Cancelar a importação no meio.** [Alta]
- Passos: importar 16 livros e cancelar depois de 3 ou 4.
- Esperado: os já importados ficam; o restante não entra; nenhum arquivo sem linha no banco. Shaka confere `dados\livros\` depois, com o app fechado.
- Base: critério 6 de 8.5.

**M-04 — Duplicata.** [Alta]
- Passos: importar de novo `DomCasmurro.pdf` (cópia com outro nome, mesmo conteúdo).
- Esperado: diálogo de duplicata com a opção de fazer o mesmo com os próximos repetidos. O texto é "Fazer o mesmo com os próximos repetidos desta importação" (DEC-023). Importar ou pular, conforme a escolha.
- Base: DEC-003 (hash).

**M-05 — PDF que não abre.** [Alta]
- Passos: importar as fixtures de 0.2, item 10: truncado, não-PDF, vazio, protegido só para abrir.
- Esperado: cada um recusado com mensagem própria (`leitor-erros/prints/pdf-invalido`, `pdf-senha`). O app continua vivo e a Estante continua usável.
- Base: critério 8 de 8.5; DEC-029. [FATO] Protegido só pelo dono é importado (DEC-021, Q-04).

**M-06 — PDF protegido só pelo dono.** [Média]
- Passos: importar a fixture `protegido-dono.pdf`.
- Esperado: importa normalmente (Q-04).

**M-07 — PDF sem texto (escaneado sintético).** [Média]
- Passos: importar `sem-texto.pdf`.
- Esperado: o livro entra. A busca fica desabilitada com o motivo escrito (A-07). Sem erro.
- Observação: [FATO] Só escaneado sintético. Escaneado real não foi testado (Q-02; ver B-09).

**M-08 — Matar o app no meio de uma importação.** [Crítica]
- Passos: iniciar a importação de 16 livros. No Gerenciador de Tarefas, encerrar o `Alexandria.exe` no meio. Abrir o app de novo.
- Esperado: nenhuma linha órfã. Nenhum arquivo em `dados\livros\` sem linha. A biblioteca abre consistente. Shaka confere com o app fechado.
- Base: critério 6 de 8.5 (parte "importação morta no meio").

---

### R4. Estante

**Pré-condição:** R3 feito, com os 16 livros.

**E-01 — Estado vazio.** [Média]
- Comparar com `design/alexandria/estados/estante-vazia.png`.

**E-02 — Estante com 16 livros, em 1280 px e 1024 px.** [Alta se ilegível; Média se só visual]
- Passos: maximizar a janela (1280 px ou mais) e depois reduzir para 1024×700.
- Esperado: livros sobre a estante de madeira, com liras e hera a partir de 1200 px; abaixo disso, só tábuas (DEC-025). Comparar com `design/alexandria/estante-madeira/prints/inteira-varias.png` e `inteira-1366.png`.
- Observação: [FATO] Estante de madeira aprovada como opção A (DEC-025).

**E-03 — Busca por título e autor.** [Crítica se falhar]
- Passos: digitar "dom casmurro", "DÓM" e "Dom Casmurro".
- Esperado: exatamente 1 livro em cada caso (critério 1 de 8.5).

**E-04 — Ordenar.** [Baixa]
- Passos: abrir o menu Ordenar e trocar a ordem.
- Esperado: a grade reordena. O menu não quebra (corrigido em E2-7; confirmar).

**E-05 — Editar título e autor.** [Média]
- Passos: abrir "…" ou o item de editar em um livro; trocar o título; salvar. Cancelar em outro.
- Esperado: o título novo aparece na Estante; cancelar não muda nada.
- Observação: [FATO] Só título e autor são editáveis. Editora, ano e descrição do desenho não existem (DECISIONS, pendência 7).

**E-06 — Remover, opção "só da biblioteca".** [Alta]
- Passos: remover um livro que tenha marcador e nota, escolhendo "Remover da biblioteca" (sem apagar o PDF).
- Esperado: o livro sai da Estante. O PDF continua em `dados\livros\`. Diálogo mostra as contagens de marcadores, destaques e notas (DEC-029). Confirmação do aviso de perda definitiva.

**E-07 — Remover, opção "Remover e apagar o PDF".** [Crítica]
- Passos: remover um livro escolhendo "Remover e apagar o PDF". Antes, a Shaka lista `dados\livros\`.
- Esperado: o diálogo pede confirmação com foco no botão menos destrutivo. Depois, o PDF sai de `dados\livros\` (confirmar se vai para a Lixeira, [DÚVIDA]). Esc cancela.
- Base: DEC-012 (cartões com rádio, botão "Remover e apagar o PDF", Enter = Cancelar em restaurar).

**E-08 — Arquivo ausente (A-01).** [Alta]
- Passos: com o app fechado, a Shaka ou o gestor apaga um PDF em `dados\livros\` (só na pasta de teste). Abrir o app e o livro.
- Esperado: o livro mostra "Sem o PDF" na Estante. Ao abrir, o leitor mostra o erro de arquivo ausente (`leitor-erros/prints/arquivo-ausente-*.png`). Ações: Remover, Mostrar na pasta.
- Observação: "Mostrar na pasta" no Explorer não foi testado (ARCHITECTURE 9.6, item 4 e 9.2.1).

**E-09 — Arquivo alterado (Q-10 a).** [Alta]
- Passos: com o app fechado, trocar o conteúdo de um PDF em `dados\livros\` por outro de tamanho diferente. Abrir o app e o livro.
- Esperado: faixa de aviso "PDF alterado" no leitor e selo na Estante (DEC-049). Destaques são mantidos (sem reancoragem; pós-MVP).
- Limite conhecido: se o PDF trocado tiver o mesmo tamanho e a mesma data que o registro, a troca não aparece (ARCHITECTURE 9.8, item 7). Teste opcional, registrar como observação.

**E-10 — Desempenho visual da grade.** [Média; observação]
- Passos: rolar a grade de 16 livros com o mouse durante 30 s.
- Esperado: rolagem sem travas visíveis. Não há medição de fps (E7-2 pulado, DEC-040). Registrar travas visíveis, se houver.

---

### R5. Leitor: leitura, marcas, destaques, notas, erros

**Pré-condição:** R4 feito. Livros importados.

**L-01 — Abrir um livro pela capa.** [Crítica]
- Passos: clicar na capa de `DomCasmurro` e medir o tempo até a primeira página.
- Esperado: a primeira página aparece. Sem janela de leitor externo (critério 2 de 8.5).
- Observação: [FATO] Medido no harness: 0,38 a 0,57 s a quente; 2,0 a 3,6 s no primeiro abrir (CURRENT_STATUS, E3-2). Pré-aquecimento do WebView2 é decisão pendente.

**L-02 — Abrir os 16 livros em sequência.** [Alta]
- Passos: abrir e voltar nos 16 livros, um a um.
- Esperado: nenhum erro; primeira página em todos. [FATO] Platô de memória medido no harness (sem crescimento). Anotar a memória do processo ao final, pelo Gerenciador de Tarefas.

**L-03 — Navegação.** [Alta]
- Passos: PageDown, PageUp, setas, Home, End, Espaço; Ctrl+G para ir à página 112; campo de página editável.
- Esperado: cada comando funciona. Ir à página 112 mostra essa página.

**L-04 — Zoom.** [Média]
- Passos: Ctrl+= e Ctrl+- ; Ctrl+0 ajusta à largura; roda do mouse com Ctrl.
- Esperado: zoom entre 50% e 400%. "Ajustar à largura" respeita o teto de 125%. [FATO] Teto de 125% aplicado no E3-4 (CURRENT_STATUS). [DÚVIDA] A resposta explícita do gestor sobre o teto não consta em APPROVALS; confirmar (E3-3 registra a decisão como pendente).

**L-05 — Posição de leitura no mesmo processo.** [Alta]
- Passos: ir à página 112 e voltar à Estante. Abrir o livro de novo.
- Esperado: abre na página 112.

**L-06 — Posição de leitura entre processos (critério 3 de 8.5).** [Crítica]
- Passos: ir à página 112 de `DomCasmurro`. Fechar o app inteiro (Alt+F4 na Estante e confirmar que o processo saiu). Abrir o app. Usar "Continuar".
- Esperado: abre exatamente na página 112, mesma fração e zoom. "Continuar" aponta para o livro.
- Base: critério 3 de 8.5 (dois processos). [FATO] Falha ao gravar posição só gera log (CURRENT_STATUS, E3-2).

**L-07 — Número de página: PDF x rótulo impresso (critério 4 de 8.5).** [Crítica]
- Passos: abrir `O-Pequeno-Principe.pdf`. Ir à página 116 do PDF (impressa como "113", conforme o caso de ARCHITECTURE 8.5). Criar um marcador.
- Esperado: o marcador e o painel mostram a página do PDF (116), não o rótulo impresso.

**L-08 — Marcador: criar, listar, remover, desfazer.** [Alta]
- Passos: Ctrl+D e o botão de marcador na página 112. Abrir o painel (F9) na aba Marcadores. Excluir um marcador. Clicar em "Desfazer" em até 5 s.
- Esperado: marcador criado e listado. Excluir oferece "Desfazer" por 5 s (DEC-029). Desfazer restaura. Depois de 5 s, não restaura.
- Observação: [FATO] Desfazer com pausa do tempo ao focar o botão (E7-5, decisão da Demeter) é ponto a confirmar.

**L-09 — Destaque: criar com a seleção.** [Crítica]
- Passos: selecionar uma frase com o mouse. Usar a barra Destacar (Ctrl+H).
- Esperado: a frase fica destacada em ouro. Após reabrir o livro (sair e voltar), o destaque é redesenhado no mesmo lugar (critério 4 de 8.5).
- Base: ARCHITECTURE 8.3, linha "Seleção + destaque + reabrir".

**L-10 — Destaque persiste após fechar o app.** [Crítica]
- Passos: criar 3 destaques em páginas diferentes. Fechar o app. Abrir e conferir.
- Esperado: os 3 destaques aparecem, na página e na posição certas.

**L-11 — Seleção em 2 páginas.** [Alta]
- Passos: selecionar do fim de uma página ao começo da seguinte, arrastando ou com Shift+clique.
- Esperado: 2 destaques, um por página, gravados juntos (DEC-031, opção A).

**L-12 — Seleção em 3 páginas ou mais.** [Alta]
- Passos: selecionar 3 páginas.
- Esperado: aviso visível "Selecione até 2 páginas por vez"; nada é gravado.
- Observação: [DÚVIDA] o texto do aviso ainda não tem aprovação explícita do gestor (DEC-031, item 2). Registrar o texto que aparece, sem aprovar.

**L-13 — Seleção longa com Ctrl+A.** [Média]
- Passos: Ctrl+A em um livro grande.
- Esperado: seleção limitada a 2 páginas, com aviso. Nada gravado além disso.

**L-14 — Seleção na última linha da página e autoscroll na borda.** [Média; não testado]
- Passos: arrastar a seleção até a última linha da página. Arrastar até a borda inferior da janela e segurar.
- Esperado: a página rola na borda; a seleção não some. [FATO] Fica para o G6 (ARCHITECTURE 8.3).

**L-15 — Destaque com texto girado ou inclinado.** [Média; amostra não tem]
- Passos: usar a fixture `texto-inclinado.pdf` (0.2, item 10). Selecionar e destacar.
- Esperado: a seleção devolve o texto esperado e um retângulo que cobre a linha (caixa envolvente, DEC-032). A caixa é maior que o texto; isso é esperado.
- Observação: [FATO] Medido em fixtures, não em PDF real com texto girado (DEC-032, ressalva). Quadriláteros ainda pendentes.

**L-16 — Excluir destaque sem nota.** [Alta]
- Passos: no painel Destaques, usar a lixeira de um destaque sem nota.
- Esperado: o destaque some na hora, com "Desfazer" por 5 s. Dentro de 5 s, Desfazer devolve. Depois, não.
- Base: DEC-048, DEC-049.

**L-17 — Excluir destaque com nota.** [Alta]
- Passos: excluir um destaque que tem nota.
- Esperado: pede confirmação. Depois de confirmar, a nota vira nota de página, sem destaque. "Desfazer" fica indisponível.
- Base: DEC-018 (D1); E7-5.

**L-18 — Nota: criar, editar, salvar.** [Crítica]
- Passos: "+ Nota nesta página". Digitar um texto. Esperar o rodapé mostrar "Salvo". Fechar o app. Abrir e conferir.
- Esperado: o texto aparece idêntico. Autosave em cerca de 600 ms (DEC-030 e E4-3).

**L-19 — Nota não salva: saída bloqueada.** [Crítica]
- Passos: digitar uma nota e, sem esperar o "Salvo", clicar em Voltar ou apertar Esc. Repetir com Alt+← e com outro livro.
- Esperado (DEC-053): a saída é recusada. Aparece a faixa "A nota da p. N não foi salva.". O painel vai à aba Notas e o foco vai para "Copiar o texto".
- Base: DEC-048, item 3.

**L-20 — Nota não salva: Copiar o texto e Descartar.** [Crítica]
- Passos: no caso de L-19, clicar em "Copiar o texto". Tentar sair. Depois, repetir e clicar em "Descartar…".
- Esperado: "Copiar o texto" libera a saída (DEC-049, item 2, aprovado). Depois de copiado, o texto fica só na área de transferência; colar em outro lugar para conferir. "Descartar…" pede confirmação na própria linha.
- Observação: [FATO] Texto copiado sai do banco; trocar a área de transferência perde o texto (DEC-053, consequências).

**L-21 — Fechar o app com nota não salva.** [Crítica]
- Passos: digitar uma nota e fechar a janela do app sem esperar.
- Esperado: janela "JanelaDeNotaNaoSalva" com "Copiar e fechar", "Fechar sem a nota" e "Voltar à nota". Cada botão faz o que diz.
- **NOTA (2026-12-15, Ulisses; texto acima não alterado):** a janela só aparece se a última tentativa de gravar a nota falhar (`src\Alexandria.Desktop\MainWindow.xaml.cs`, `PerguntarSeHaNotaNaoSalvaAsync`, linhas 160 a 166 e 202 a 204). No G6, em 3 de 3 tentativas a nota foi gravada 0,08 a 0,2 s antes do encerramento, e a janela não apareceu (`memory/APPROVALS.md`, "G6 — R5, L-21"). Para observar a janela é preciso provocar falha de gravação, o que não foi feito. O resultado registrado é "passou no essencial"; a janela fica como risco declarado para o G7. Esta nota não altera o status do item.

**L-22 — Falha ao salvar a nota (disco cheio, banco travado).** [Alta; não testado sem ação destrutiva]
- Passos: não recomendado encher o disco do gestor. Simular só em máquina de teste ou não testar.
- Esperado: estado "Não salvo", 6 tentativas a cada 5 s, "Tentar de novo".
- Observação: [FATO] O texto do rodapé depois das 6 tentativas não foi confirmado (ARCHITECTURE 9.2.1, A-06).

**L-23 — Erros do leitor (A-02): 11 estados.** [Alta]
- Passos: abrir cada um dos estados que o gestor consegue reproduzir: senha (`pdf-senha`), PDF inválido (`pdf-invalido`), arquivo ausente (E-08), livro removido (`livro-removido`), falha ao abrir (`falha-abrir`), falha ao ler (`falha-ler`). Usar "Detalhes" e "Copiar".
- Esperado: cada erro com a mensagem do desenho (`design/alexandria/leitor-erros/prints/`). "Copiar" troca o nome para "Copiado" por 2 s.
- Observação: [FATO] Viewer indisponível, não respondeu, versão incompatível e caiu (2 vezes) só podem ser simulados. Não testar por ação destrutiva. Registrar como Não testado, com motivo.

**L-24 — Viewer cai.** [Média; simulação controlada]
- [DÚVIDA] A Shaka define se o gestor pode encerrar o processo do WebView2 da janela de teste. Esperado: a janela de erro aparece; o app continua; a segunda queda também.
- Observação: [FATO] "2ª queda do viewer" ainda não verificada no app real (CURRENT_STATUS, E3-5).

**L-25 — Aviso de PDF digitalizado.** [Média]
- Passos: abrir `sem-texto.pdf`.
- Esperado: aviso de PDF sem texto no leitor, com busca desabilitada.
- Observação: [FATO] Esse aviso não atualiza ao vivo (ARCHITECTURE 9.8, item 10).

**L-26 — Foco ao abrir o leitor.** [Média]
- Passos: abrir um livro pelo teclado (Tab até a capa, Enter).
- Esperado: foco visível e no lugar certo. [FATO] Anel de foco inicial não foi conferido (E3-5).

---

### R6. Busca no leitor

**Pré-condição:** R5 feito. Livros com texto importados (os 16 digitais).

**B-01 — Ctrl+F e busca ao digitar.** [Crítica]
- Passos: abrir `DomCasmurro`. Ctrl+F. Digitar "capitu".
- Esperado: resultados aparecem em cerca de 250 ms; "Buscando…" só aparece se passar de 300 ms. Comparar com `design/alexandria/busca-no-leitor/prints/digitando-1280x800.png` e `resultados-1280x800.png`.
- Base: DEC-042.

**B-02 — Contagem "n de N".** [Alta]
- Passos: anotar N. Pressionar a seta para a próxima ocorrência e conferir a página.
- Esperado: N conta ocorrências; duas ocorrências na mesma página valem 2 (Q-08 resolvido, DEC-042).

**B-03 — Lista com mais de 200 ocorrências.** [Média]
- Passos: buscar um termo comum, por exemplo "que" em `DomCasmurro`.
- Esperado: a lista mostra as primeiras 200, com o total no topo. Um aviso explica o limite.

**B-04 — Termo sem resultado.** [Média]
- Passos: buscar "xyzqwerty".
- Esperado: estado "sem resultado" (`prints/sem-resultado-1280x800.png`). Anúncio "Resultados 0" é desvio aceito (DEC-044, item 2); registrar o texto.

**B-05 — Quantidade mínima de letras.** [Média]
- Passos: digitar "a". Depois "ca". Depois "cap". Depois "a..".
- Esperado: busca ao digitar só com 3 letras ou mais, ou 2 termos (DEC-044). "a.." pode disparar a busca com 2 letras, o que é a lacuna M3 (ARCHITECTURE 9.7, item 13). Registrar o que acontece.

**B-06 — Frase entre aspas, acento e caixa.** [Crítica se falhar]
- Passos: buscar `"os tres mosqueteiros"` e `"Os Três Mosqueteiros"` em `os-tres-mosqueteiros.pdf`; buscar "informacao" e "informação" em um livro que tenha a palavra.
- Esperado: as mesmas páginas nos dois casos. [FATO] Golden 384/384 em teste automático; não em livro real (CURRENT_STATUS, E5-3).

**B-07 — Prefixo no último termo.** [Média]
- Passos: buscar "informac" (sem o "ão") em um livro que tenha "informação".
- Esperado: achar "informação" enquanto digita e no Enter (DEC-042; 3 letras ou mais).

**B-08 — Caso p. 89 "mosqueteiros" (DEC-043).** [Média; causa não investigada]
- Passos: em `os-tres-mosqueteiros.pdf`, buscar "mosqueteiros". Anotar o N do painel. Ir à página 89 e contar as marcas. Repetir com as outras páginas que o painel lista.
- Esperado: o painel é a fonte de verdade (DEC-043). [FATO] No teste de 4 livros, o viewer marcou 357 de 358 ocorrências; a página 89 tinha uma a menos. Registrar a diferença exata (página, quantidade, texto) e não corrigir agora.

**B-09 — Busca em PDF escaneado (A-07).** [Média; só sintético]
- Passos: abrir `sem-texto.pdf` e tentar buscar.
- Esperado: campo desabilitado com o motivo escrito (`busca-no-leitor/prints/sem-busca-digitalizado-1280x800.png`).
- Observação: [FATO] Escaneado real não foi testado (Q-02).

**B-10 — Escaneado real e técnico de várias colunas (Q-02).** [Alta se o gestor usar esse tipo de livro; senão não testado]
- Passos: se o gestor tiver um PDF escaneado real e um técnico de várias colunas, fornecer em cópia. Importar, buscar termos conhecidos e conferir a ordem de leitura.
- Esperado: o livro é classificado (Parcial ou Sem texto) e a busca responde o que pode, com aviso.
- Observação: [FATO] Sem esses PDFs reais, os limiares só foram calibrados nos 16 digitais de coluna única (ARCHITECTURE 9.7, item 1). Se não houver, fica como risco residual.

**B-11 — Isolamento entre livros.** [Alta]
- Passos: buscar "capitu" com `DomCasmurro` aberto. Depois abrir outro livro e buscar o mesmo termo.
- Esperado: só resultados do livro aberto.

**B-12 — Esc na ordem e F3.** [Média]
- Passos: abrir busca, nota, gaveta e seleção, e apertar Esc; conferir a ordem nota > gaveta > seleção > busca > voltar (DEC-044).
- Esperado: a ordem vale. F3 e Shift+F3 **não** foram aprovados (ARCHITECTURE 9.7, item 20): não testar, nem implementar.

---

### R7. Backup e restauração, com reinício real

**Pré-condição:** R5 e R6 feitos. Biblioteca de teste com livros, marcadores, destaques, notas e um arquivo ausente. Anotar as contagens antes de começar (livros, marcadores, destaques, notas, posições) e o texto de uma nota.

**K-01 — Fazer backup para a pasta de teste.** [Crítica]
- Passos: "…" > Backup > escolher a pasta de teste > confirmar.
- Esperado: barra de progresso, depois aviso "Backup concluído". Comparar com `backup-restauracao/prints/backup-ok-1280x800.png`.
- Base: critério 7 de 8.5.

**K-02 — Conteúdo do backup.** [Crítica; Shaka confere]
- Passos: Shaka lista o `.alexandria-backup` sem extrair (ZIP central).
- Esperado: `alexandria.db`, `livros\<id>\<nome>.pdf` e `manifesto.json`. Sem `config`, `logs`, `wal` ou `shm` (DATA-MODEL, E6-1).

**K-03 — Backup com PDF ausente.** [Média]
- Passos: fazer backup com o arquivo ausente de E-08.
- Esperado: conclui com aviso "backup-ok-ausentes" e lista "Livros que voltaram sem o PDF" (DEC-038, aprovado).

**K-04 — Cancelar o backup.** [Alta]
- Passos: iniciar backup de 16 livros e cancelar no meio.
- Esperado: nenhum arquivo sobra na pasta de destino (critério 7 de 8.5). Nenhum `.partial`.

**K-05 — Editar durante o backup.** [Média]
- Passos: iniciar backup. Tentar editar título.
- Esperado: editar fica bloqueado com motivo (DEC-036). Ler, marcar, destacar e anotar continuam.

**K-06 — Backup em pen drive (R-19).** [Alta]
- Passos: fazer backup para o pen drive NTFS. Depois, tirar o pen drive no meio de outro backup.
- Esperado: sem espaço ou sem destino, o app mostra a causa (`backup-erro-indisponivel`). Sem arquivo parcial no pen drive depois.

**K-07 — Backup em pasta de rede e em pasta do OneDrive (R-19).** [Alta]
- Passos: repetir K-01 nos dois destinos.
- Esperado: conclui. Se o OneDrive travar arquivos, o app tenta de novo e informa a causa.
- Observação: [FATO] Antivírus, indexador e OneDrive não foram testados (ARCHITECTURE 9.6, item 7).

**K-08 — Destino só leitura (erro de permissão).** [Média]
- Passos: marcar a pasta de destino como somente leitura (propriedades da pasta). Tentar backup. Desmarcar depois.
- Esperado: mensagem de permissão (`backup-erro-permissao`). Nada gravado.

**K-09 — FAT32 (Q-09, R-18).** [Média; depende de pen FAT32]
- Passos: se houver pen FAT32, fazer backup com pacote acima de 4 GB, o que não é o caso dos 16 livros. Registrar se o app recusa só para o nome exato `FAT32`.
- Observação: [FATO] exFAT não é recusado (DEC-039; DATA-MODEL). Sem pen FAT32, Não testado.

**K-10 — ZIP64 real acima de 4 GB (R-18).** [Alta por impacto; baixa probabilidade]
- Passos: [DÚVIDA] só se o gestor concordar em gerar cerca de 4 GB de PDFs sintéticos (o gerador cria PDFs grandes na hora, ARCHITECTURE 8.4) e tiver espaço no destino. Fazer backup e restaurar.
- Esperado: ZIP64 íntegro; restauração idêntica.
- Observação: [FATO] Só provado com saída virtual de 4 GiB + 1 MiB (ARCHITECTURE 9.6, item 6).

**K-11 — Restaurar um backup válido, com reinício real (R-17).** [Crítica]
- Passos: alterar a biblioteca (remover um livro, apagar uma nota). Menu "…" > Restaurar > escolher o `.alexandria-backup` > conferir a inspeção (contagens) > "Restaurar". Acompanhar "Reiniciando…".
- Esperado: o app reinicia sozinho. O novo processo espera o antigo terminar (até 30 s). Volta com aviso "Restaurado: N livros" (`volta-restaurado`).
- Base: DEC-034. [FATO] O reinício real nunca foi testado; só com processo-sonda (ARCHITECTURE 9.6, item 1).
- Observação: [DÚVIDA] o desenho mostra "Backup antes" antes de restaurar; a Shaka confirma se o backup automático existe no build (`restaurar-backup-antes` no desenho).

**K-12 — Conteúdo idêntico após a restauração (critério 7 de 8.5).** [Crítica]
- Passos: comparar com as contagens e o texto anotados antes de K-11.
- Esperado: contagens, hashes dos PDFs (Shaka confere), texto das notas e geometria dos destaques idênticos aos de antes.

**K-13 — Restauração recusada.** [Alta]
- Passos: tentar restaurar: um arquivo que não é backup; um arquivo vazio; um backup de 1 byte alterado (cópia adulterada de 0.2 item 11); um pacote mais novo; um pacote com nomes suspeitos; um ilegível.
- Esperado: cada um recusado com mensagem própria (`backup-restauracao/prints/recusa-*.png`). A biblioteca não muda.

**K-14 — Matar o app durante a restauração (critério 7 de 8.5).** [Crítica; difícil de temporizar]
- Passos: iniciar K-11. Matar o processo do Alexandria no meio de "Reiniciando…" ou logo depois. Abrir o app.
- Esperado: a recuperação termina a restauração ou volta ao estado anterior. Nunca fica no meio.
- Observação: [FATO] Provado por máquina de estados em teste automático, não no app real. Se o gestor não conseguir temporizar, Não testado.

**K-15 — Espera do reinício.** [Média]
- Passos: cronometrar o tempo entre "Reiniciando…" e a janela voltar.
- Esperado: até cerca de 30 s. Se passar do limite, o novo processo segue e pode virar segunda instância. Registrar o caso.
- Observação: [DÚVIDA] o limite de 30 s está aprovado; o mecanismo de espera foi escolha de engenharia (DEC-034).

**K-16 — Textos novos de backup e restauração.** [Média]
- Passos: ver as telas de "sem espaço na pasta do app", "backup ocupado", "operação bloqueada", "Algo deu errado", "Livros que voltaram sem o PDF" (DEC-038).
- Observação: "Ver quais" pós-restauração **não** está aprovado (DEC-038, pendência 3). Se aparecer, registrar como desvio, sem aprovar.

---

### R8. Acessibilidade e escala

**Pré-condição:** R7 feito. Gestor com Narrador disponível (Win+Ctrl+Enter) e Contraste elevado no Windows.

**A-01 — Teclado puro na Estante.** [Alta]
- Passos: sem mouse, Tab pela barra, Continuar, grade e aviso. Setas na grade. Enter abre o livro.
- Esperado: ordem de tabulação conforme ARCHITECTURE 3.10 (barra > Continuar > grade > aviso). Nenhum ponto sem saída.

**A-02 — Teclado puro no leitor.** [Alta]
- Passos: sem mouse, F6 entre barra, página, régua e painel. Tab dentro do leitor.
- Esperado: sem armadilha de foco (R-09). F6 alterna as regiões.

**A-03 — Diálogos: foco e Enter.** [Alta]
- Passos: abrir Remover, Restaurar e a janela de nota não salva. Conferir qual botão tem foco, qual é o padrão (Enter) e se Esc cancela.
- Esperado: foco no botão menos destrutivo; Enter = padrão; Esc cancela (DEC-012, DEC-014).

**A-04 — Narrador na Estante e no leitor.** [Alta; gestor com o leitor de tela]
- Passos: com o Narrador ligado, ouvir a capa ("Meditações, Marco Aurélio, 33% lido", exemplo de ARCHITECTURE 8.6), a régua ("Posição: página N de M") e os botões de ícone.
- Esperado: nomes e dicas lidos. O aviso de seleção longa é lido (ARCHITECTURE 8.3). [FATO] Não foi testado com leitor de tela real.

**A-05 — DPI 100%.** [Média]
- Passos: Configurações > Sistema > Tela > Escala 100%. Percorrer Estante, leitor, backup, busca e diálogos.
- Esperado: sem texto cortado, sem sobreposição. Comparar com os prints `responsivo/` (1366×768 e 1920×1080).

**A-06 — DPI 125%.** [Alta; escala do gestor]
- Mesmos passos de A-05, em 125%.
- Esperado: igual. Anotar a margem da janela maximizada (DEC-026; "Fechar" não cortado, E2-7).

**A-07 — DPI 150%.** [Média]
- Mesmos passos, em 150%.

**A-08 — Janela 1024×700.** [Alta]
- Passos: reduzir a janela no mínimo (1024×700). Percorrer Estante, leitor (painel aberto e fechado), busca, backup e restauração.
- Esperado: nada cortado. Comparar com `*-1024x700.png` de cada área (`estante-1024x700`, `leitor-nota-1024x700`, `backup-restauracao/prints/*-1024x700`).

**A-09 — Alto contraste do Windows (DEC-040).** [Alta; E7-1 pulado]
- Passos: Configurações > Acessibilidade > Contraste elevado. Abrir Estante, leitor, painel, menus e diálogos.
- Esperado: texto legível, controles com contorno visível. Não há teste automático de alto contraste (E7-1 pulado). Registrar tudo como observação, com print.

**A-10 — Contraste das cores.** [Média; Shaka confere os números]
- [AÇÃO DA SHAKA] Conferir por script as razões de `receitas.md` (texto 4,5:1 ou mais). [FATO] tinta3 tem contraste 5,29:1 (DEC-037; CURRENT_STATUS, Demeter).
- O gestor só confirma visualmente se o texto é legível.

---

### R9. Atalhos e foco

**Pré-condição:** R5 feito.

**T-01 — Ctrl+J (Anotar) com seleção.** [Alta]
- Passos: selecionar um trecho. Pressionar Ctrl+J.
- Esperado: abre a nota daquele trecho. [FATO] O Chromium pode consumir o atalho antes da página; a verificação física não foi feita (ARCHITECTURE 8.3). Registrar se funciona.

**T-02 — Ctrl+H (Destacar) com seleção.** [Alta]
- Passos: idem. Esperado: destaque criado, igual a L-09.

**T-03 — Ctrl+O na Estante.** [Alta]
- Passos: pressionar Ctrl+O. Escolher 1 PDF da pasta de teste. Cancelar em outra vez.
- Esperado: o seletor real do Windows abre (é o primeiro teste dele). O cancelamento não importa nada. [FATO] Não verificado com o seletor real (ARCHITECTURE 9.8, item 15).

**T-04 — Ctrl+O no leitor (DEC-029).** [Alta]
- Passos: com um livro aberto e com uma marcação, pressionar Ctrl+O. Escolher um PDF da pasta de teste.
- Esperado: grava a posição, volta à Estante e importa lá. Nenhuma perda da posição.

**T-05 — F6 (alternar regiões) na Estante e no leitor.** [Alta]
- Passos: pressionar F6 várias vezes.
- Esperado: a Estante passa por barra > Continuar > grade > aviso. O leitor passa por barra > página > régua > painel. Shift+F6 volta (E3-4).

**T-06 — Atalhos do leitor com o foco na página.** [Alta]
- Passos: clicar na página. Pressionar Ctrl+G, Ctrl+D, Ctrl+0, Ctrl+=, Ctrl+-, F9, Esc.
- Esperado: cada um funciona. [FATO] No spike E3-4 o Chromium consumia Ctrl+G, Ctrl+=/-/0, Ctrl+D, F6 e F9 antes da página, e eles chegavam ao app pelo WPF. A confirmação é com mouse e teclado reais.

**T-07 — Ctrl+F com o foco na página.** [Média]
- Esperado: abre a busca (E5-4).

**T-08 — F10 e Alt+←.** [Baixa; observação]
- Passos: pressionar F10. Pressionar Alt+←.
- Esperado: F10 entra no modo de menu do Windows, sem tratamento do app (E3-4). Alt+← volta à Estante. Registrar.

---

### R10. Opcional, com biblioteca real (só com acordo do gestor)

Só depois de R1 a R9 terem resultado, e com backup completo feito antes pelo gestor.

**O-01 — Tempos e espaço com a biblioteca real (R-20).** [Média]
- Medir importação, reindexação, backup e restauração com a biblioteca real. Registrar o volume (D-03 é a pergunta pendente).

**O-02 — Busca com a biblioteca real (B-02 a B-08 nos livros do gestor).** [Média]

**O-03 — Leitura de 30 min com zoom 150%.** [Média; orçamento de memória proposto]
- [FATO] Orçamento de 700 MB é proposta, não medido (ARCHITECTURE 8.3). Registrar a memória do processo ao final.

---

## 2. Itens que a Shaka ou os agentes podem verificar sem o gestor

| Verificação | Como | Estado |
|---|---|---|
| Build Release com 0 avisos | `dotnet build` | Shaka, 0.2 item 2 |
| Suítes automáticas completas | Domain, Application, Infrastructure, Desktop | Shaka, 0.2 item 3 |
| Publicação e verificação da pasta | `tools\publicar.ps1`, `tools\verificar-publicacao.ps1` | Shaka, 0.2 itens 4 e 5 |
| Compilação do `.iss` | `tools\gerar-instalador.ps1` com o ISCC do gestor | Shaka, I-01 |
| Tamanho e SHA-256 do Setup | Script | Shaka, 0.2 item 8 |
| Conteúdo do `.alexandria-backup` (ZIP central e manifesto) | Listagem do ZIP, sem extrair pelo app | Shaka, K-02 |
| Integridade do banco depois do uso (`integrity_check`, `quick_check`, `foreign_key_check`, contagens) | Em cópia, com o app fechado | Shaka, depois de cada rodada |
| Hashes dos 16 livros em `livros\` | Script | Shaka, 0.2 item 6 |
| Hashes dos PDFs restaurados | Script | Shaka, K-12 |
| Estado de `dados\livros\` depois de importar, cancelar e matar (órfãos) | Listagem com o app fechado | Shaka, M-03 e M-08 |
| Recusas de backup e restauração com cópias adulteradas | Cópias preparadas pela Shaka | Shaka, K-13 |
| Textos de tela e de erro (conferência de texto e de ausência de "Ver quais" aprovado) | Busca no código e nos prints | Shaka |
| Comparação dos prints do gestor com `design/alexandria/` | Leitura dos prints enviados | Shaka, com o gestor |
| Limpeza de temporários | `%TEMP%\alexandria-tests` e rascunhos | Shaka, fim de cada rodada (DEC-041) |

## 3. O que só o gestor consegue fazer

- Instalar o Inno Setup, instalar, atualizar, desinstalar e reinstalar na máquina dele (R1).
- Ver o aviso do SmartScreen e a tela de instalação com os próprios olhos (I-10).
- Testar o WebView2 ausente, se houver máquina sem o runtime (I-09).
- Usar o mouse, o teclado e os atalhos físicos (R5, R6, R9).
- Usar o seletor de arquivos e de pasta do Windows (B-03, K-01, T-03, T-04).
- Mostrar na pasta, no Explorer (E-08).
- Usar o pen drive, a rede e a pasta do OneDrive (K-06, K-07, K-10).
- Encerrar o processo no meio de uma operação (M-08, K-14).
- Ligar o Narrador e o alto contraste, e julgar a leitura (A-04, A-09).
- Ver a tela em 100%, 125% e 150%, e em 1024×700 (A-05 a A-08).
- Julgar se as telas batem com o desenho aprovado (todos os itens de "comparar com o print").
- Decidir as pendências de produto listadas em 4.5.
- Aprovar, por mensagem explícita (APPROVALS).

---

## 4. Critério de saída do G6

### 4.1 Regras gerais

1. **Nada aprovado sem teste.** Cada item tem Passou, Falhou ou Não testado, com observação. Um item sem resultado vira Não testado com motivo.
2. **Passou exige evidência.** Observação detalhada, print ou registro de comando.
3. **Crítica e Alta falhadas** são corrigidas e testadas de novo, ou aceitas por escrito pelo gestor antes do G7.
4. **Suíte automática completa** verde depois de qualquer correção (DEC-033).
5. **Não testados** entram na lista de riscos residuais do G7, com motivo (seção 4.4).
6. **Pendências de decisão** (4.5) são resolvidas só por mensagem explícita do gestor. Não tratar silêncio como resposta.
7. **Relatório de qualidade** da Shaka, com a tabela de itens, contagens, falhas e riscos residuais. Ulisses registra em `memory/CURRENT_STATUS.md` e `memory/APPROVALS.md` só o que o gestor responder.

### 4.2 Mapeamento dos critérios do MVP (ARCHITECTURE 8.5)

| Critério | Itens que o cobrem | Parte automática | Parte que depende do gestor |
|---|---|---|---|
| 1. Importar e achar | M-01, E-03 | Sim (integração, 3 livros) | Busca e importação na UI |
| 2. Ler sem leitor externo | L-01, L-02 | Sim (16 livros no viewer) | Confirmação visual |
| 3. Fechar e reabrir com progresso | L-05, L-06 | Sim (dois processos em integração) | Fechar e reabrir o app real |
| 4. Marcadores, destaques, anotações na página certa | L-07, L-09, L-10, L-18 | Sim (verificador independente, 48/48) | Página do PDF x rótulo impresso no app real |
| 5. Pesquisar texto | B-06, B-11 | Sim (golden 384/384) | Consultas no app real |
| 6. Nenhum dado perdido | M-08, K-14, L-19 a L-21 | Parcial (harness de processos) | Matar o app e nota não salva no app real |
| 7. Backup e restauração | K-01 a K-14 | Sim (integração e recusas) | Ida e volta no app real, reinício |
| 8. PDF problemático não derruba o app | M-05, L-23 | Sim (fixtures) | Mensagens no app real |

### 4.3 Verificado por teste automático, não no app real (sem prova real até o G6)

Estas afirmações são de [FATO], conforme ARCHITECTURE 9.6, 9.7 e 9.8, e não serão tratadas como aprovadas sem o item correspondente deste roteiro:

- Reinício do app real, WebView2 aberto e instância única (K-11, K-14).
- DPI 100%, 125%, 150% e 1024×700 em backup, restauração, busca e leitor (A-05 a A-08).
- Leitor de tela e alto contraste (A-04, A-09). E7-1 foi pulado (DEC-040).
- Seletores do Windows e Explorer (T-03, E-08).
- Instalador: compilação, instalação, atualização, desinstalação e WebView2 ausente (R1).
- Destinos USB, rede, exFAT, OneDrive, antivírus (K-06, K-07).
- Ctrl+J, Ctrl+O e F6 físicos (R9).
- Busca com PDF escaneado real e técnico de várias colunas (B-09, B-10).

### 4.4 Riscos residuais para o G7 (se não testados no G6)

- Todos os itens marcados "Não testado" neste roteiro, com motivo.
- Q-02: escaneado e várias colunas reais (B-10).
- OCR ruim sem U+FFFD passa como texto bom (ARCHITECTURE 9.7, item 2).
- Caso p. 89 "mosqueteiros" (B-08), se não investigado (DEC-043).
- Falha persistente de `ExtracaoFalhou` sem backoff (ARCHITECTURE 9.7, item 8).
- Limite de detecção de arquivo alterado (E-09; ARCHITECTURE 9.8, item 7).
- Cópias pré-migração empilham em falha persistente, sem comando de restauração no app (P-06; DEC-051).
- Teste de vazamento `Regressao_de_vazamento` intermitente (DEC-028).
- Tolerância de borda 0,65 × corpo a reavaliar (aceita no início do E4-2 sem ressalvas; ARCHITECTURE 8.3).
- Sem assinatura do Setup e do app (I-10).
- Ícone e `AppPublisher` provisórios (I-10).
- Distribuição a terceiros: assume-se uso pessoal (DEC-026, pendência).
- Licenças: PDFium, EULA do WebView2 e fontes sem conferência final (ARCHITECTURE 9.8).

### 4.5 Pendências de decisão do gestor (não são aprovadas por este roteiro)

Estas pendências não estão decididas. O roteiro só registra o comportamento:

1. Pré-aquecimento do WebView2 (L-01; pendente desde E3-2) e confirmação do teto de 125% no "Ajustar à largura" (L-04).
2. Esc dentro do campo da nota (L-19; pendência desde E4-3).
3. Texto do aviso de seleção longa (L-12; DEC-031, item 2).
4. "Ver quais" pós-restauração (K-16; DEC-038, pendência 3).
5. Limpar `%TEMP%\alexandria-tests` (pendência 8 de E6).
6. Pior caso do backup com banco ocupado: cerca de 15 s ou cerca de 50 s (DEC-039, pendência 6).
7. Limite de 2 GiB para o hash e recusa de `dados.anterior` pendente (DEC-039, pendência 2).
8. Limite de falha persistente de migração e comando para restaurar cópia pré-migração (DEC-051).
9. Ratificação da localização do registro de arquivo alterado e do seam `ALEXANDRIA_PROCESSOS_A_CHECAR` (DEC-050, DEC-052).
10. Quadriláteros para texto inclinado (DEC-032).
11. Gravar a data real do PDF na importação (E-09; 9.8, item 7).
12. D-03 (volume da biblioteca) e Q-02 (amostra com escaneado e várias colunas) seguem pendentes. Q-08 está resolvido (DEC-042).

---

## 5. Dúvidas abertas para a Shaka antes da rodada 1

1. O comando de build Release (0.2, item 2) e o da suíte completa estão certos?
2. `ALEXANDRIA_RAIZ_DE_DADOS` vale para o app instalado e aberto pelo atalho? Se sim, é a forma de isolar a primeira rodada?
3. Existe migração pendente no build atual (P-06)? Qual é a versão de `user_version` que o build cria?
4. A reindexação de P-07 só roda com índice de versão anterior? Confirmar que a instalação limpa não dispara nada.
5. "Sim" na pergunta de desinstalação apaga `dados\` exatamente como (I-07)?
6. O backup automático "Backup antes" existe antes da restauração (K-11)?
7. Onde ficam os logs do app instalado? [FATO] Em `<Raiz>\logs` (`PastasDoAplicativo.Logs`); confirmar que `Raiz` é `%LocalAppData%\ALEXANDRIA`.
8. Quais fixtures de `tests\fixtures\` servem como PDF problemático (0.2 item 10)?
9. Pode o gestor encerrar o processo do WebView2 numa janela de teste para L-24?
10. Onde guardar os prints de evidência (fora de `livros\` e do repositório)?

---

## 6. Fora deste roteiro

- Não há ARM64 no MVP (DEC-017). Windows 10 22H2 é o alvo (DEC-004, R-03); outras versões de Windows não entram neste roteiro.
- Outros idiomas de interface não entram: o app é pt-BR.
- Não há teste de OCR (fora do MVP, DEC-013).
- F3 e Shift+F3 não são testados (não aprovados).
- Troca de tema e Rota B não entram (DEC-010).
- Busca em todos os livros não entra (DEC-013).
