# ALEXANDRIA: instruções de operação (versão 1.0.0)

- **Para:** gestor do projeto.
- **Status:** rascunho do G7, 2026-12-15, escrito por Ulisses. O Setup 1.0.0 ainda não foi gerado.
- **Como ler:** cada afirmação não óbvia traz a fonte entre parênteses. `[NÃO CONFERIDO]` marca o que não foi verificado nesta atualização. "Testado" significa evidência de log, banco ou teste, conforme `docs/G6-RELATORIO.md`, seção 2. "Relato" significa só a palavra do gestor.

---

## 1. Instalar

1. Dê duplo clique no Setup (`Alexandria-1.0.0-Setup.exe`, quando gerado). A versão já testada no G6 é `Alexandria-0.1.0-Setup.exe`, em `artefatos\instalador\`.
2. A instalação é por usuário e não pede administrador (`instalador\Alexandria.iss`, `PrivilegesRequired=lowest`).
3. O Windows pode mostrar o aviso do SmartScreen, porque o Setup não é assinado (`docs/ARCHITECTURE.md`, 9.8, item 4). Na rodada R1 do G6 o aviso **não apareceu** (`docs/G6-RELATORIO.md`, seção 2). Não conte com ele.
4. A pasta de instalação é `%LocalAppData%\Programs\ALEXANDRIA` (`instalador\Alexandria.iss`, `DefaultDirName`).
5. A caixa "Abrir o ALEXANDRIA agora" vem **desmarcada** (`instalador\Alexandria.iss`, linha 107; `memory/DECISIONS.md`, DEC-057).
6. O Setup cria atalho no menu Iniciar. O atalho na Área de Trabalho é opcional e vem desmarcado (`instalador\Alexandria.iss`, `[Tasks]`).
7. **WebView2:** se o runtime não estiver instalado, o Setup mostra uma mensagem com o endereço da Microsoft e não baixa nada (`instalador\Alexandria.iss`, `InitializeSetup`). Teste real: `[NÃO TESTADO]` (I-09; precisa de máquina sem o runtime).
8. **Atualizar:** rode o Setup novo por cima. Os dados ficam em `%LocalAppData%\ALEXANDRIA` e não são tocados (`instalador\Alexandria.iss`, comentários). Atualização real entre duas versões: `[NÃO TESTADO]` (só existe uma versão; I-05 parcial).

## 2. Desinstalar

1. Configurações > Aplicativos > ALEXANDRIA > Desinstalar. `[NÃO CONFERIDO]` o caminho de menu exato no Windows 10.
2. Ao final, o Windows pergunta se você quer apagar também os dados. **O padrão é Não.**
3. Com **Não**, a pasta `%LocalAppData%\ALEXANDRIA` continua com livros, banco, anotações e backups (`instalador\Alexandria.iss`, `CurUninstallStepChanged`). Testado: I-06 e I-08 (`docs/G6-RELATORIO.md`, seção 2).
4. Com **Sim**, a pasta de dados é apagada, sem volta. A pergunta diz isso em tela (`instalador\Alexandria.iss`, mesma rotina). Testado: `[NÃO TESTADO]` (I-07, fora da execução por decisão do gestor; `memory/APPROVALS.md`, "G6 — Rodada 1").
5. A desinstalação silenciosa nunca apaga dados (`instalador\Alexandria.iss`).
6. Observação: após desinstalar com Não, a pasta `%LocalAppData%\Programs\ALEXANDRIA` pode ficar vazia (`memory/RETOMADA.md`, seção 6; baixa gravidade).

**Se for reinstalar depois de desinstalar com Não:** a biblioteca reaparece (I-08, testado).

## 3. Onde ficam os dados

Raiz: `%LocalAppData%\ALEXANDRIA\` (`src\Alexandria.Infrastructure\Armazenamento\PastasDoAplicativo.cs`, linha 27).

| Pasta | Conteúdo | Fonte |
|---|---|---|
| `dados\` | Banco `alexandria.db` e `livros\` (cópias dos PDFs) | `PastasDoAplicativo.cs`, linha 36; `memory/APPROVALS.md` (R1) |
| `dados\migracoes\` | Cópias do banco feitas antes de migrar | `PastasDoAplicativo.cs`, linha 46; `memory/DECISIONS.md`, DEC-051 |
| `logs\` | Logs do aplicativo | `PastasDoAplicativo.cs`, linha 48 |
| `avisos\` | `restauracao.json` e `arquivos-alterados.json` (avisos que sobrevivem a fechar o app) | `PastasDoAplicativo.cs`, linhas 52 a 58 |
| `temp\` | Áreas temporárias de importação (`import-*.part`) e de restauração (`restauracao-*`) | `src\Alexandria.Desktop\Composicao\SequenciaDePartida.cs`, linhas 171 a 173; `docs/G6-RELATORIO.md`, seção 3 |

- Recomendação (não está em documento): não mexer nesses arquivos com o app aberto.
- No menu "…" da Estante há "Abrir pasta da biblioteca" (`src\Alexandria.Desktop\Backup\BackupDaEstanteViewModel.cs`, linha 171).

## 4. Backup

1. Na Estante, abra o menu "…" e escolha **Fazer backup** (`src\Alexandria.Desktop\Views\EstanteView.xaml.cs`, linha 236).
2. Escolha a pasta de destino e confirme. Aparece a barra de progresso e, ao fim, o aviso "Backup concluído" (`docs/G6-ROTEIRO.md`, K-01; roteiro esperado).
3. O arquivo é `.alexandria-backup`. Ele contém `alexandria.db`, `livros\<id>\<nome>.pdf` e `manifesto.json`, sem `config`, `logs`, `wal` ou `shm` (`docs/G6-ROTEIRO.md`, K-02; testado).
4. O arquivo só recebe o nome final quando termina. Se cancelar, não sobra `.partial` (K-04, testado; `docs/ARCHITECTURE.md`, 2.6).
5. Durante o backup, editar título e autor fica bloqueado. Ler, marcar, destacar e anotar continuam (DEC-036; K-05, parcial).

**Testado:** K-01, K-02, K-03 (com aviso "Livros que voltaram sem o PDF"), K-04 e K-10 (ZIP64 com 4,39 GiB sintéticos).
**Não testado:** pen drive, pasta de rede e OneDrive (K-06, K-07); FAT32 (K-09); destino só leitura (K-08, não citado no relatório do G6) `[NÃO CONFERIDO]`.

## 5. Restaurar

1. No menu "…", escolha **Restaurar backup…** e selecione o `.alexandria-backup`.
2. Confira a tela de inspeção (contagens de livros, marcadores, destaques e notas). Ela mostra o que será substituído (`src\Alexandria.Desktop\Backup\DialogosDeBackup.cs`, comentário na linha 56).
3. Confirme com **Restaurar**. O app mostra "Reiniciando…" e **reinicia sozinho**. O novo processo espera o antigo encerrar, por até 30 s (`memory/DECISIONS.md`, DEC-034).
4. Ao voltar, o app deve mostrar "Restaurado: N livros" (`docs/G6-ROTEIRO.md`, K-11, texto esperado). `[NÃO CONFERIDO]` o texto na tela.
5. Pergunta em aberto: se existe backup automático "Fazer backup antes" antes de restaurar (`docs/G6-ROTEIRO.md`, K-11, pergunta 6). `[NÃO CONFERIDO]`.

**Testado:** K-11 (restauração com reinício real) e K-12 (conteúdo idêntico ao pacote, testado pela Shaka) e K-15 (reinício de cerca de 1 s).
**Não testado:** kill logo após "Reiniciando…" (K-14); pacote adulterado e truncado (K-13).

## 6. Onde ver o log

- Pasta: `%LocalAppData%\ALEXANDRIA\logs\` (`PastasDoAplicativo.cs`, linha 48).
- Atalho: o botão **Abrir pasta de logs** aparece na janela de partida (`src\Alexandria.Desktop\Janelas\JanelaDePartida.xaml`), no painel Detalhes dos erros do leitor (`src\Alexandria.Desktop\Leitor\LeitorViewModel.Erros.cs`) e na janela de restauração (`src\Alexandria.Desktop\Tema\DialogosDeBackup.xaml`, linha 235).
- O log grava "<arquivo>" no lugar do nome do arquivo (privacidade; `memory/RETOMADA.md`, seção 6, item 6).
- Nome do arquivo de log e formato: `[NÃO CONFERIDO]`.

## 7. Se o app mostrar "O ALEXANDRIA encontrou um erro"

1. A janela diz "O ALEXANDRIA encontrou um erro" e tem o botão **Continuar** (`src\Alexandria.Desktop\App.xaml.cs`, linha 56; `src\Alexandria.Desktop\Janelas\TextosDePartida.cs`, linha 192).
2. Se o erro for fatal ou se repetir, a janela pede para fechar o app (`App.xaml.cs`, linhas 56 e 82 a 85).
3. Clique em **Continuar** e confira o livro ou a nota. Se o app fechar, abra de novo.
4. Para investigar, clique em **Abrir pasta de logs** e envie o arquivo de log ao desenvolvimento.
5. Afirmação "o que já estava salvo continua salvo": `[NÃO CONFERIDO]` como regra geral. Evidências parciais: 21 exceções do G6-A2 não afetaram os dados (`docs/G6-RELATORIO.md`, seção 3); a parada no meio de importação não deixou órfãos (M-08).
6. Nota não salva ao fechar: o app pergunta antes de sair. A janela aparece só se a última tentativa de gravar a nota falhar (`src\Alexandria.Desktop\MainWindow.xaml.cs`, linhas 160 a 166 e 202 a 204). No G6 a nota foi gravada antes do fechamento e a janela não apareceu (`docs/G6-ROTEIRO.md`, L-21, com nota datada).

## 8. Atalhos de teclado

Lista dos atalhos citados em `docs/ARCHITECTURE.md` (8.3 e 3.10): Ctrl+F (buscar no livro), Ctrl+D (marcador), Ctrl+H (destacar a seleção), Ctrl+J (anotar a seleção), Ctrl+G (ir para a página), Ctrl+O (importar), Ctrl+0, Ctrl+= e Ctrl+- (zoom), F6 (alternar regiões), F9 (painel), Esc e Alt+← (voltar).

- **Não verificados fisicamente.** A rodada R9 foi pulada por decisão do gestor (`memory/APPROVALS.md`, "G6 — Rodada 9 (Atalhos e foco) e Rodada 10 ... puladas").
- O Chromium pode consumir alguns desses atalhos antes do app (`docs/ARCHITECTURE.md`, 8.3; `docs/G6-ROTEIRO.md`, T-06).
- F3 e Shift+F3 não estão implementados (`docs/ARCHITECTURE.md`, 9.7, item 20).

## 9. Limitações conhecidas

**Testado com evidência** (`docs/G6-RELATORIO.md`, seção 2): instalação, desinstalação com Não e reinstalação; importação, duplicata e cancelamento; matar o app no meio de uma importação e reabrir, sem linhas órfãs nem arquivos `.part` sobrando (M-08); estante (E-01 a E-10); leitor (L-02, L-09, L-10, L-11, L-15 a L-18, L-21 no essencial); busca (B-01 a B-09, B-11, B-12, com parte só por relato); backup e restauração (K-01 a K-04, K-10 a K-12, K-15).

**Só relato, sem evidência de log ou banco:** L-01, L-03 a L-08 (o gestor disse que passou; a evidência não confirmou). L-12 a L-14, L-19 e L-20 têm relato. Busca B-01 a B-07 e B-12 também são só relato.

**Não testado:**
- Acessibilidade: leitor de tela, DPI 100/125/150, 1024×700, alto contraste (R8).
- Atalhos físicos (R9) e biblioteca real (R10).
- L-22 (falha ao salvar a nota); L-23 a L-26 não aparecem no relatório do G6 `[NÃO CONFERIDO]`.
- PDF escaneado real e PDF técnico de várias colunas (B-10). O caso da p. 89, "mosqueteiros", não foi investigado (DEC-043).
- Livro com 3.000 páginas. O maior testado tem 1.214 páginas (`docs/POC-1-RELATORIO.md`).
- Restauração: kill logo após "Reiniciando…", pacote adulterado ou truncado, pen drive, rede, OneDrive, FAT32.
- PDF protegido só pelo dono (M-06).

**Limitações de comportamento conhecidas:**
- `bytes_corrompidos.pdf` abre com páginas brancas e sem aviso (M-05).
- Restauração de arquivos acima de 2 GiB não confere o hash dos PDFs (DEC-039; confirmado pelo gestor no G7).
- Arquivo alterado: se o PDF for trocado por outro de mesmo tamanho e mesma data, a troca pode não aparecer (`docs/ARCHITECTURE.md`, 9.8, item 7).
- Instalador e aplicativo não assinados.
- Distribuição só para uso pessoal (DEC-057).
- Teste automático `Regressao_de_vazamento` pode falhar de forma intermitente (DEC-028).
