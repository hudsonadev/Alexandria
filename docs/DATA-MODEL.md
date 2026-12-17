# ALEXANDRIA: modelo de dados (G4)

**Autor:** Newt (dados e integrações). **Data:** 2026-12-07. **Status:** rascunho do G4, já conferido com `docs/ARCHITECTURE.md` (Hefesto; seção 12 lista o que concorda e o que diverge), aguardando aprovação do gestor. Nenhum código do produto e nenhum banco do produto foram criados (G5 não liberado).

**Convenção de rótulos**

| Rótulo | Significado |
|---|---|
| **[Fato]** | Está em documento aprovado ou nos relatórios das PoCs (citado). |
| **[Executado]** | Eu rodei SQL em banco descartável fora do projeto e vi o resultado (seção 11). |
| **[Estimativa]** | Conta ou extrapolação minha; não foi medida. |
| **[Recomendação]** | Decisão técnica que proponho; o que depender do gestor está na seção 10. |
| **[A verificar no G5]** | Comportamento que não consegui checar sem código .NET. |

## 0. Resumo das decisões

| # | Tema | Decisão (recomendação de Newt) |
|---|---|---|
| 1 | Entidades do MVP | `book`, `book_file`, `reading_progress`, `bookmark`, `highlight`, `note`, `document_page` (+ índice FTS5 `document_page_fts`), `schema_migration`. **Sem `setting`** (a configuração local fica em `config.json`, como Hefesto definiu) e **sem `ExportRecord`** no MVP. |
| 2 | IDs | UUID versão 7 em texto minúsculo (36 caracteres), gerado no app. Só `document_page.id` é inteiro (dado derivado e regenerável). |
| 3 | Tempo | Texto ISO-8601 em UTC com milissegundos e "Z" (`2026-12-07T18:15:00.123Z`), com CHECK de formato. |
| 4 | Versão de linha (sync) | Só `created_at` e `updated_at`. Sem `deleted_at`, sem `rev`, sem `device_id` agora. |
| 5 | Remoção | Física, com `ON DELETE CASCADE`. Sem remoção lógica no MVP. |
| 6 | Página | Sempre a página **física** do PDF, 1-based. Rótulo impresso é só uma coluna opcional em `document_page`. |
| 7 | Estado de extração | Seis estados em `book_file.index_state` (os cinco de `SituacaoTexto` do Hefesto + `running`, usado só se houver gravação em lotes) + código de erro + contagens. |
| 8 | Destaque | Uma linha por página; retângulos normalizados em JSON; citação com prefixo e sufixo; hash do arquivo de origem e estado de âncora. |
| 9 | FTS5 | Tabela externa (`content='document_page'`), uma linha por página, `unicode61 remove_diacritics 2`, mantida por gatilhos. Busca dentro do livro com **faixa de rowid** (ganho de 50 vezes em 162 mil páginas). |
| 10 | Migrações | Scripts SQL numerados e embutidos, executor próprio pequeno, tabela `schema_migration` + `user_version`, backup `VACUUM INTO` antes de migrar. Reversão = restaurar o backup (sem scripts "down"). |
| 11 | Backup | `VACUUM INTO` (escolha de Newt, pedida em ARCHITECTURE 5.4) + PDFs gerenciados + `manifesto.json` com SHA-256, num ZIP `.alexandria-backup`. Restauração em área de preparo e troca por renomeação **no reinício**, com diário de recuperação (desenho de Hefesto, que adoto). |
| 12 | Pragmas | WAL, `foreign_keys=ON`, `synchronous=FULL`, `busy_timeout`, `recursive_triggers=OFF`; escrita sempre com `BEGIN IMMEDIATE`; **uma transação por livro** na indexação (como Hefesto), com lotes só se aparecerem livros muito grandes. |
| 13 | Acesso a dados | `Microsoft.Data.Sqlite` + Dapper para consultas e CRUD; ADO puro nos laços quentes. EF Core não recomendado. **Hefesto e eu estamos de acordo**; Dapper é dependência nova e precisa do aval do gestor. |
| 14 | Divergências com Hefesto | (a) guardar ou não o texto bruto (`text_raw`); (b) excluir destaque que tem nota: nota some ou sobrevive. O esquema aceita as duas posições nos dois casos. Ver seção 12 e perguntas 3 e 6. |

### O que foi executado e o que não foi

- **Executado:** o esquema completo (seção 2.6) e as consultas das seções 4 e 7 foram rodados em arquivos SQLite descartáveis na pasta temporária do sistema (fora do projeto), com Python 3.15.2 e o módulo `sqlite3` (SQLite **3.53.4**, com FTS5 e JSON; é a mesma versão que a PoC-2 registrou no `Microsoft.Data.Sqlite` 11.0.0). Detalhes e números na seção 11.
- **Não executado:** nada em .NET, `Microsoft.Data.Sqlite`, Dapper, ZIP do app, restauração real, PDFs reais. O texto dos testes de escala é **sintético** (vocabulário aleatório com distribuição de Zipf): serve para formato de consulta e para comparar planos, **não** para tamanho de índice. Tamanhos reais vêm só das medições da PoC-2. O pacote nativo do SQLite do app pode ter opções de compilação diferentes das do Python (a PoC-2 só confirmou FTS5 nele): ver risco R7.
- **Alinhamento com Hefesto:** li `docs/ARCHITECTURE.md` (as seções 2, 4, 5, 6, 7(c), 7(g), 8.2 e 9) depois de escrever a primeira versão deste documento e ajustei o que era meu para concordar com ele (pasta `dados\`, `config.json`, uma transação por livro, formato do backup, restauração no reinício, remoção de `setting` e de `rotation`). O que ainda diverge está na seção 12.

---

## 1. Entidades e relações

### 1.1 Entidades do MVP

| Tabela | Papel | Requisitos e decisões que a justificam |
|---|---|---|
| `book` | Dados bibliográficos e de catálogo: título, autor, editora, ano, descrição, origem dos metadados. | RF-002, RF-003, RF-004 (listar, ordenar, pesquisar), DEC-006 (leitura automática + correção manual). |
| `book_file` | O PDF gerenciado: caminho relativo, nome original, tamanho, SHA-256, total de páginas, estado de extração e indexação. | RF-001, DEC-002 (copia para pasta gerenciada), DEC-003 (duplicata por hash), RF-012, RF-027, RNF-004. |
| `reading_progress` | Última posição (página, fração da altura da página no topo, zoom) e quando foi lida. Uma linha por livro. A rotação do usuário **não** é salva (ARCHITECTURE 3.4: não existe na UI). | RF-007, critério de aceite 3, "Continuar" e "Lidos recentemente" (FLUXO.md). |
| `bookmark` | Marcador de página (liga/desliga com Ctrl+D). | RF-008. |
| `highlight` | Trecho destacado: página, retângulos normalizados, citação, cor, estado da âncora. | RF-009, critério de aceite 4, POC-1. |
| `note` | Anotação de texto, ligada a um destaque ou solta na página. | RF-010 ("notas de página funcionam" até em PDF sem texto, FLUXO.md). |
| `document_page` | Texto extraído por página (normalizado, e opcionalmente o bruto) e metadados da página. | RF-011, RF-012, RNF-005, RNF-006, POC-2 (A8.6: guardar o texto para reindexar; Hefesto diverge, seção 12). |
| `document_page_fts` | Índice FTS5 (tabela virtual) sobre `document_page.text_index`. | RF-011, POC-2. |
| `schema_migration` | Histórico das migrações aplicadas. | RNF-004, RNF-007, RNF-008. |

**`ExportRecord`: não entra.** Exportação (RF-019 a RF-021) é pós-MVP (DEC-001). **`setting`: não entra.** Hefesto colocou toda a configuração local (último backup, pasta de backup lembrada, tamanho da janela) em `config.json`, **fora do banco**, de propósito: restaurar um backup antigo não pode desfazer isso (ARCHITECTURE 5.1). Sem consumidor no MVP, uma tabela de chave/valor seria só superfície a mais. Entra por migração quando aparecer uma configuração **da biblioteca** (que deva viajar no backup), por exemplo um identificador da biblioteca para o sync. Histórico de backups também não vira tabela: o pacote tem o próprio manifesto.

### 1.2 Diagrama de relações

```
book 1 ──── 1 book_file ──── 0..N document_page ──(rowid)── document_page_fts
  │
  ├──── 0..1 reading_progress        (PK = book_id)
  ├──── 0..N bookmark                (único por livro + página)
  ├──── 0..N highlight ──── 0..1 note   (nota pode existir sem destaque)
  └──── 0..N note                    (nota solta = só livro + página)

schema_migration: sem relação com as demais.
```

Cardinalidades e razões:

- `book` 1:1 `book_file` no MVP, imposto por um índice único separado (`ux_book_file_book`). A tabela já é "1:N pronta": para aceitar vários arquivos por livro (outro formato, versão substituída) basta **apagar esse índice** (sem reconstruir a tabela). [Recomendação]
- `highlight` 0..1 `note`: o fluxo "Anotar a seleção" cria um destaque e uma nota (FLUXO.md, `leitor-nota`). Imposto por índice único parcial em `note.highlight_id`.
- `note` pode ter `highlight_id` nulo: "marcadores e notas de página funcionam" no PDF sem texto, onde não há destaque (FLUXO.md, `leitor-sem-texto`).

### 1.3 O que apenas PREVER (não criar, não implementar)

| Entidade futura | Requisito | Como entra depois | O que o MVP já garante |
|---|---|---|---|
| `collection`, `tag`, `book_tag` | RF-005 (DEC-001: "prever sem implementar") | Três tabelas novas com FK para `book(id)`; migração só aditiva. | `book.id` estável; nada em `book` assume coleção única. |
| `text_chunk` | RF-015 a RF-018 (IA/RAG) | Nova tabela derivada de `document_page`: `(id, book_file_id, page, ordinal, char_start, char_end, text_hash, chunker_version)`. Texto continua em `document_page`. | `document_page` guarda texto por página, versão do extrator e do normalizador (`book_file.extractor*`, `normalizer_version`). |
| `embedding_record` | RF-015 a RF-018 | `(chunk_id, model_id, dim, vector ou referência, created_at)`; vetor fica em armazenamento próprio, nunca é fonte do conteúdo (whitepaper §10). | Idem. |
| `ai_provider_config` | RF-016, RNF-003 | Só configuração **não secreta**; chaves no cofre do Windows (Credential Manager/DPAPI), nunca no banco. | Preferências não secretas ficam em `config.json`; segredos não entram em lugar nenhum do banco. |
| `query_history` | D-11 (adiada) | Tabela nova, opcional e desligável (privacidade). | Nada a fazer. |
| `export_record` | RF-019 a RF-021 | Tabela nova com `(book_id, kind, target, exported_at, content_hash)`. | `note.updated_at` e `highlight.updated_at` permitem "mudou desde a última exportação". |
| Sincronização | RF-022 a RF-024 | Tabela de lápides (`deleted_record`), identificação de dispositivo e, se preciso, contador de versão por linha, **quando o desenho de sync existir** (whitepaper §12.3 deixa a decisão em aberto). | UUIDs estáveis, `updated_at` em UTC em toda entidade mutável, remoção física concentrada em poucos pontos. |

### 1.4 Rastreabilidade (requisito para tabela)

| Requisito | Onde está |
|---|---|
| RF-001, DEC-002, DEC-003 | `book_file` (`rel_path`, `sha256`, índice não único `ix_book_file_sha256`) |
| RF-002, RF-003, DEC-006 | `book` (`meta_source` diz se o título/autor atual veio do PDF, do nome do arquivo ou foi corrigido à mão) |
| RF-004 | `book.title_sort`, `author_sort`, `search_key`, `created_at`; `reading_progress.last_read_at` |
| RF-006, RF-007 | `reading_progress` |
| RF-008 | `bookmark` |
| RF-009 | `highlight` |
| RF-010 | `note` |
| RF-011, RF-012 | `document_page`, `document_page_fts`, `book_file.index_state` |
| RF-026 | `ON DELETE CASCADE` a partir de `book`; seção 2.5 |
| RF-027 | `book_file.index_state`, `index_error_code` |
| DEC-005 | seção 6; `config.json` (Hefesto) |
| RNF-001 (offline), RNF-002 (privacidade) | Tudo local; seção 1.5 |
| RNF-004 (integridade) | FKs, CHECKs, `synchronous=FULL`, backup, verificação de integridade |
| RNF-005, RNF-006 | Indexação em lotes curtos, estado `running`, cancelamento por lote (seção 7) |
| RNF-007, RNF-008 | Migrações versionadas e testes com SQLite real (seções 5 e 9) |
| RNF-014 | Nenhuma coluna de log; o texto dos livros e das notas não vai para log |

### 1.5 Sensibilidade dos dados

| Dado | Sensibilidade | Observação |
|---|---|---|
| `document_page.text_raw/text_index` | Alta | É o conteúdo dos livros do gestor (pode ser material com direitos autorais). Fica em claro no banco e nos backups. |
| `note.body`, `highlight.quote` | Alta | Pensamento do gestor; idem. |
| `book.*`, `reading_progress` | Média | Revela hábitos de leitura. |
| `book_file.rel_path` | Baixa | Caminho relativo, sem nome de usuário do Windows. |
| `config.json` (fora do banco) | Baixa | Contém o caminho da pasta do último backup. Nenhuma credencial entra aqui. |

O MVP **não cifra** o banco nem o backup (nenhum RNF do MVP pede isso). Exclusão não é "apagamento seguro": o texto removido pode permanecer em páginas livres do arquivo até um `VACUUM` ou até o espaço ser reaproveitado (R11). Logs nunca incluem texto de livro, nota ou citação (RNF-014).

---

## 2. Esquema SQLite

### 2.1 IDs estáveis: UUIDv7 em texto

**[Recomendação]** `TEXT` com 36 caracteres minúsculos (`019b1c2e-...`), gerado no app com `Guid.CreateVersion7()`. Para `book`, `book_file`, `bookmark`, `highlight`, `note`.

| Opção | Prós | Contras |
|---|---|---|
| **UUIDv7 em texto (escolhida)** | Padrão (RFC 9562), ordenável por tempo (boa localidade no índice), sem dependência nova (API do .NET 9 em diante **[A verificar no G5]** no SDK escolhido), legível no depurador, sem colisão entre dispositivos (sync, restauração, Android). | 36 bytes por chave contra 16 do BLOB; irrelevante neste volume. Precisa de disciplina de caixa (ver abaixo). |
| ULID | Mais curto (26), ordenável. | Exige biblioteca ou código próprio; não é padrão. |
| Inteiro autoincrementado | Compacto. | Não é estável entre bancos (restauração, importação, sync). Rejeitado para entidades do usuário. |
| UUIDv4 | Simples. | Aleatório: fragmenta índices; sem ordem temporal. |

Regras:

- O `CHECK` obriga o formato e a **caixa minúscula** (`id = lower(id)`). O `Microsoft.Data.Sqlite` grava `Guid` em texto **maiúsculo** por padrão **[A verificar no G5]**; por isso o app deve gravar sempre `guid.ToString("D")` (minúsculo) ou registrar um conversor único. O CHECK transforma esquecimento em erro imediato.
- `document_page.id` é `INTEGER PRIMARY KEY` (alias do rowid) porque é o rowid do índice FTS5. É dado derivado e regenerável; nunca é referenciado por outra tabela nem sincronizado.

### 2.2 Tempo: UTC, texto ISO-8601 com milissegundos

**[Recomendação]** `TEXT` no formato fixo `YYYY-MM-DDTHH:MM:SS.fffZ`, imposto por `CHECK (col GLOB '????-??-??T??:??:??.???Z')`. O padrão das colunas é `strftime('%Y-%m-%dT%H:%M:%fZ','now')`, que gera exatamente esse formato **[Executado]**.

- Ordem lexicográfica = ordem cronológica, então `ORDER BY last_read_at DESC` funciona e indexa.
- Legível no depurador e em backups; funciona com as funções de data do SQLite.
- O `Microsoft.Data.Sqlite` grava `DateTime` com espaço no lugar do "T", sem "Z" e com fração de tamanho variável **[A verificar no G5]**. O app deve usar um conversor único que escreve `ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", InvariantCulture)`. O CHECK impede o formato errado de entrar.
- Nunca hora local no banco. A interface converte ("Lido hoje, 15:12" é local; o dado é UTC).
- Alternativa descartada: inteiro (milissegundos desde 1970). Mais compacto, mas ilegível, e o ganho é nulo neste volume.

### 2.3 Versionamento mínimo para sync futuro

**[Recomendação]** Em toda entidade mutável: `created_at` e `updated_at` (UTC). Em `reading_progress`, `last_read_at` faz o papel de `updated_at` (cada gravação de posição é uma "leitura").

Um gatilho `trg_*_touch` mantém `updated_at` quando o app não o alterou (`WHEN NEW.updated_at = OLD.updated_at`). Funciona com `recursive_triggers=OFF` (seção 7) e é validado em teste **[Executado]**. Assim nenhum `UPDATE` esquecido deixa a linha com data velha, o que quebraria o sync depois.

**O que fica de fora de propósito:**

| Item | Por que não agora |
|---|---|
| `deleted_at` (remoção lógica) | RF-026 e o fluxo aprovado (DEC-012) tratam a remoção de livro, destaque e nota como **perda definitiva**. Remoção lógica seria dado que o gestor acha que apagou. |
| `rev` (contador de versão por linha) | Só é útil com um protocolo de sync. O whitepaper §12.3 deixa o serviço em aberto. Adicionar coluna é migração barata; remover depois, não. |
| `device_id` | Idem. |
| Relógio híbrido | Sobreengenharia para um único usuário. |

Quando o sync for desenhado, a migração adiciona uma tabela de lápides (`deleted_record(entity, id, deleted_at)`) e o que mais o protocolo pedir. Com UUIDs estáveis e `updated_at` já presentes, nenhuma tabela existente precisa ser reescrita. **Risco conhecido:** "último a escrever vence" com `updated_at` depende dos relógios dos dispositivos estarem certos (R9).

### 2.4 Hash, página física e rótulo, estado de extração

**Hash do arquivo (SHA-256).** `book_file.sha256` em hexadecimal minúsculo (64 caracteres, CHECK). Calculado **durante a cópia** para a pasta gerenciada (uma passada só). Índice **não único**: o gestor pode escolher "importar mesmo assim" (DEC-003). Política de verificação **[Recomendação]**:

| Momento | Verificação | Custo |
|---|---|---|
| Ao abrir o livro | Tamanho e data de modificação do arquivo contra `size_bytes` e `file_mtime_utc` | Desprezível. |
| Se divergir, ou no backup e na restauração | SHA-256 completo contra `sha256` | A ~900 MB/s (medido em Python/OpenSSL; no .NET **[A verificar no G5]**), 52 MB leva cerca de 0,06 s e 50 GB cerca de 1 minuto, se o disco acompanhar. |
| Comando "Verificar biblioteca" (opcional) | SHA-256 de todos | Proporcional ao total. |

**Página física x rótulo impresso.** Toda coluna `page` do modelo é a **página física do PDF, a partir de 1**, a mesma que o PDF.js devolve (POC-1, critério b, e critério de aceite 4). O rótulo impresso é só `document_page.label` (texto, pode ser nulo), preenchido se o PDF tiver `/PageLabels`. Evidências **[Fato]**: na amostra real, o número impresso diverge do índice (POC-1: `O-Pequeno-Principe`, página 116 do PDF impressa como "113"; POC-2 A5: "62" na página física 67). Como a PoC não confirmou que esses livros tenham `/PageLabels`, o MVP **não depende do rótulo**: a interface mostra a página física ("Posição: página 112 de 340", FLUXO.md). Mapear numeração impressa fica como evolução (whitepaper §10: "quando esta puder ser identificada").

**Estado de extração e indexação, por livro** (`book_file.index_state`):

| Estado | Significado | Mensagem/efeito na interface (FLUXO.md) |
|---|---|---|
| `not_started` | Importado, extração ainda não rodou (ou foi cancelada/interrompida). | Busca no livro indisponível por enquanto. |
| `running` | Extraindo e indexando (RNF-005/006). Páginas já gravadas podem ser buscadas. | "Indexando…" |
| `completed` | Extração terminou e há texto suficiente. | Busca normal. |
| `partial` | Há texto, mas parte das páginas falhou (`pages_failed > 0`) ou a proporção de páginas com texto ficou abaixo do limiar. | Busca funciona; aviso discreto de cobertura. |
| `no_text` | Nenhuma página com texto (PDF digitalizado). | `estante-sem-texto`, `leitor-sem-texto`: "Sem busca: PDF digitalizado". Marcadores e notas de página continuam. |
| `error` | Falha que impediu a extração. Exige `index_error_code` (CHECK). | Mensagem do RF-027; o app não cai. |

Códigos de erro (`index_error_code`), mapeados para a enumeração `Situacao` da PoC-2: `password_protected`, `damaged`, `not_a_pdf`, `empty`, `extractor_crash`, `unexpected` (estado `error`) e `page_errors` (estado `partial`). Observação: PDF protegido por senha, danificado ou que não é PDF **não chega a entrar na biblioteca** (FLUXO.md: "Ele não entrou na biblioteca"; DEC-013 deixa "pedir a senha" fora do MVP). Esses códigos existem para o caso de a falha aparecer **depois** da importação (queda do extrator, arquivo que abriu para metadados e falhou na extração).

Campos de apoio: `pages_with_text`, `pages_failed`, `extractor` e `extractor_version` (por exemplo `pdfium` / `157.0.8100`), `normalizer_version`, `indexed_at`. Servem para decidir **reindexação** quando o extrator ou a normalização mudar (seção 4.5).

Regras de transição **[Recomendação]**:

- Ao iniciar o app, todo livro em `running` volta para `not_started` e suas linhas parciais em `document_page` são apagadas antes de recomeçar (na amostra, a extração de um livro levou de 0,06 s a 7,7 s no PDFium, POC-2 A3, então recomeçar é barato e evita meio-estado). Esta consulta foi testada: `SELECT id FROM book_file WHERE index_state IN ('not_started','running')` [Executado].
- `no_text` vale quando **nenhuma** página passa do limiar de "tem texto" da PoC-2 (5 letras ou dígitos). Páginas abaixo do limiar **não são gravadas** em `document_page` (a PoC-2 também as deixava fora do índice). A contagem de páginas sem texto é `page_count - pages_with_text - pages_failed`. **SUBSTITUÍDO (E5-3):** o código calcula `page_count - pages_with_text`, que já inclui as páginas com falha (2.4.1).
- O limiar de `partial` (proporção mínima de páginas com texto) é regra de domínio, não do banco. Sugestão inicial: `partial` se `pages_failed > 0` ou `pages_with_text < 50% de page_count`, **a calibrar** com um PDF misto real (a amostra D-05 tem 0 a 9 páginas sem texto por livro e nenhum escaneado). Capas e páginas em branco não são erro (PoC-2 A: "mostrar como informação, não como erro").

### 2.4.1 Estado de implementação (E5, atualizado em 2026-12-13)

Registro sem mudança de esquema: **nenhuma migração nova** (continua valendo só `0001_inicial.sql`). Conferido em `Alexandria.Infrastructure/Migracoes/0001_inicial.sql`, `Persistencia/IndiceDeTexto.cs`, `Persistencia/RepositorioDeLivros.cs` (`EstadoDoIndice`) e `Persistencia/RecuperacaoDoIndiceInterrompido.cs`.

- **Estados gravados pelo app:** `not_started` (`NaoIndexado`), `completed` (`Ok`), `partial` (`Parcial`), `no_text` (`SemCamadaDeTexto`) e `error` (`ExtracaoFalhou`). **`running` nunca é gravado**: a indexação de um livro é uma transação só. `RecuperacaoDoIndiceInterrompido` converte `running`, se vier de fora, em `not_started` na partida e apaga as linhas parciais de `document_page` (E5-2; código em `Persistencia/RecuperacaoDoIndiceInterrompido.cs`).
- **Regra de `partial`, como implementada:** qualquer página com falha torna o livro `Parcial`. Mais de 50% das páginas sem texto utilizável também (exatamente 50% fica `Ok`; aprovado em 2026-12-12). Isto substitui a sugestão "`pages_with_text < 50% de page_count`" da seção 2.4 acima, que não tratava páginas com falha da mesma forma.
- **`index_error_code`:** gravado a partir da causa (`CodigoDaCausa`): `extractor_crash`, `page_errors` (com `partial`), `password_protected`, `damaged`, `not_a_pdf`, `empty` e `unexpected`. Respeita o CHECK do esquema: código só com `error` ou `partial`.
- **`index_error_detail`:** código curto, nunca caminho nem texto de livro. Exemplos: `paginas_com_erro`, `paginas_divergentes` e o código de erro do extrator (ex.: `limite_excedido`).
- **`ExtracaoFalhou`** grava `pages_with_text`, `pages_failed`, `extractor`, `extractor_version`, `normalizer_version` e `indexed_at` como **NULL**. Assim a falha nunca conta como indexação, e a fila de reindexação (4.5) a reconhece.
- **Livro em `error` com índice anterior bom:** o índice anterior é mantido e o estado do livro não muda (`IndiceAnteriorMantido`, ARCHITECTURE 4.5).
- **Contadores:** `pages_with_text` conta páginas gravadas no índice; `pages_failed` conta páginas com erro. `TextoDoLivro.PaginasSemTexto` (código) = `page_count − pages_with_text`, e **inclui** as páginas com falha.
- **Versões:** `extractor = 'pdfium'`, `extractor_version = '157.0.8100'` e `normalizer_version = 2` (INTEGER; a versão 1 vale para os livros indexados antes do E5-5, que a fila reindexa, ver 4.8).
- **Divergência de código a confirmar:** `EstadoDoIndice.Para(ExtracaoFalhou)` devolve o código fixo `unexpected`. O `UPDATE` de `IndiceDeTexto` grava a causa real, por `CodigoDaCausa`. A função antiga continua no caminho de inserção do livro (`RepositorioDeLivros`), onde o estado `ExtracaoFalhou` não ocorre. Sem efeito conhecido hoje; registrado para revisão de Newt. **Atualização (E7-5, 2026-12-14):** o código fixo `unexpected` sai de `EstadoDoIndice.Para` no caminho do INSERT do livro (`RepositorioDeLivros.cs`, linha 161). Em `IndiceDeTexto.cs` (linha 113), só o campo de estado usa `Para`; o código de erro vem de `CodigoDaCausa`. Não conferi se `ExtracaoFalhou` chega ao INSERT. Pendente de Newt.

### 2.4.2 Arquivo alterado: registro fora do banco (E7-5, atualizado em 2026-12-14)

Registro sem mudança de esquema: nenhuma migração nova. Conferido em `src/Alexandria.Application/Leitura/ConferirArquivoDoLivro.cs`, `DispensarAvisoDeArquivoAlterado.cs`, `src/Alexandria.Infrastructure/Armazenamento/RegistroDeArquivosConferidosEmArquivo.cs` e `src/Alexandria.Application/Catalogo/Estante/VerificadorDeArquivosAlterados.cs`. Decisão de localização e formato: DEC-050.

- **Onde fica:** `avisos\arquivos-alterados.json`, na raiz do app (ao lado de `dados\`, não dentro dele). Padrão de `avisos\restauracao.json`. Backup e restauração não o tocam.
- **Formato 1, JSON estrito:** `{"formato":1,"livros":[{"id","tamanho","modificadoEm","hash"[,"dispensadoPara"]}]}`. Uma entrada por livro: id, tamanho e data de modificação observados (UTC, milissegundos), SHA-256 observado e, se houve dispensa, o SHA-256 da versão dispensada. Sem caminho absoluto e sem nome de arquivo.
- **Validação:** campo desconhecido, tipo errado, id repetido ou inválido, hash que não seja SHA-256 minúsculo, mais de 10.000 entradas ou mais de 2 MiB = arquivo corrompido. Ele é movido para `arquivos-alterados.json.corrompido-<AAAAMMDDHHMMSSfff>` e o registro recomeça vazio. Efeito: a dispensa se perde e o aviso volta.
- **Gravação:** arquivo temporário com write-through, depois troca do arquivo (até 8 tentativas, com 25 ms de pausa). Passando de 10.000 entradas, sai a conferência mais antiga que não tenha dispensa.
- **Dispensa:** vale só para o SHA-256 dispensado. Se o PDF mudar de novo, o hash é outro e a faixa volta.
- **Detecção (`IConferirArquivoDoLivro`):** compara tamanho e data observados com `book_file.size_bytes` e `book_file.file_mtime_utc`. Quando a comparação não basta, calcula o SHA-256 e guarda a medida por (tamanho, data observada).
- **Atenção sobre `file_mtime_utc`:** a importação grava nessa coluna o **instante da importação**, e não a data de modificação do PDF (comentário de ATENCAO em `IConsultasDeReferenciaDosArquivos.cs`). Por isso a igualdade quase nunca ocorre e a conferência vai ao hash. Isto diverge da linha "Ao abrir o livro" da tabela de 2.4 ("Desprezível"). O custo real é o do SHA-256: 7 a 18 ms por PDF da amostra (relato do Hefesto, E7-5). Limite e correção na origem: ARCHITECTURE 9.8, item 7.
- **Estante:** o selo "PDF alterado" aparece direto quando o tamanho é diferente. Com tamanho igual, só depois de uma conferência guardada (`VerificadorDeArquivosAlterados`).
- **Nada disto muda o banco do livro:** a conferência não altera `book_file` nem `highlight.anchor_status` (ver 3.5).

### 2.5 Remoção: lógica ou física? (RF-026)

**[Recomendação] Física**, em transação, com cascata. O fluxo aprovado (DEC-012, FLUXO.md `estante-remover`) diz que a perda de destaques e notas "vale para as duas opções" e é definitiva.

| Ação do gestor | O que acontece no banco | O que acontece no disco |
|---|---|---|
| **Remover só da biblioteca** | `DELETE FROM book WHERE id = ?` com `foreign_keys=ON`: apaga `book_file`, `reading_progress`, `bookmark`, `highlight`, `note`, `document_page` e as entradas do FTS (os gatilhos de `document_page` disparam nas exclusões em cascata **[Executado]**). | O PDF **continua** em `dados\livros\<book_id>\` (aviso do fluxo: "O PDF continua na pasta da biblioteca"). Vira arquivo órfão (ver pergunta 2 da seção 10). |
| **Remover e apagar o PDF** | Idem. | Depois do `COMMIT`, o PDF vai para a **Lixeira do Windows** (aviso do fluxo). Se a operação de arquivo falhar, o livro já saiu do banco: o app avisa e deixa o arquivo como órfão (nunca o contrário: nunca apagar arquivo antes de confirmar o banco). |
| **Excluir destaque que tem nota** | `note.highlight_id` vira `NULL` (`ON DELETE SET NULL`): a nota **não se perde**; passa a ser nota de página. | Nada. **IMPLEMENTADO (E4-3, 2026-12-11)**, decisão DEC-018 D1 (aprovada); a UI confirma antes de excluir e a nota vira nota de página. (Antes: "Decisão em aberto: pergunta 3".) |
| **Excluir nota** | `DELETE` na nota; o destaque permanece. | Nada. |

Antes de confirmar a remoção, o diálogo precisa das contagens ("3 destaques e 1 nota"): consulta na seção 7.5 [Executado]. **Ordem das operações:** transação no banco primeiro; operação de arquivo depois; cache de capa por último (é regenerável).

`foreign_keys=ON` é **por conexão** e vem desligado por padrão no SQLite. Sem ele, a cascata não ocorre e o banco fica com órfãos em silêncio (R2). O abridor de conexões deve aplicá-lo sempre, e há teste de integração só para isso (seção 9).

### 2.6 Script completo: `0001_initial.sql`

Este é o conteúdo exato que executei (seção 11), com `PRAGMA foreign_keys=ON` e `recursive_triggers=OFF`. Os pragmas **por conexão** (`foreign_keys`, `busy_timeout`, `synchronous`, `recursive_triggers`) não ficam no script: quem abre a conexão os aplica. `journal_mode=WAL` e `application_id` são gravados no arquivo e aplicados pelo executor de migrações (seção 5). A tabela `schema_migration` é criada pelo executor antes da migração 1 (DDL na seção 5.2).

```sql
-- ALEXANDRIA - migracao 0001 (esquema inicial do MVP)
-- Pragmas por conexao (foreign_keys, busy_timeout, synchronous) NAO ficam aqui: o abridor de conexoes aplica.
-- journal_mode e application_id sao gravados no arquivo e ficam fora de transacao (aplicados pelo executor).

------------------------------------------------------------------ book
CREATE TABLE book (
    id           TEXT    NOT NULL PRIMARY KEY
                 CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    title        TEXT    NOT NULL CHECK (length(trim(title)) > 0),
    author       TEXT,
    publisher    TEXT,
    year         INTEGER CHECK (year IS NULL OR year BETWEEN 1 AND 9999),
    description  TEXT,
    meta_source  TEXT    NOT NULL DEFAULT 'filename'
                 CHECK (meta_source IN ('pdf', 'filename', 'manual')),
    title_sort   TEXT    NOT NULL,            -- titulo normalizado pelo app (minusculas, sem acento)
    author_sort  TEXT    NOT NULL DEFAULT '', -- idem
    search_key   TEXT    NOT NULL,            -- titulo + autor + editora normalizados, para LIKE
    created_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (updated_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_book_created_at ON book (created_at DESC);
CREATE INDEX ix_book_title_sort ON book (title_sort, id);
CREATE INDEX ix_book_author_sort ON book (author_sort, title_sort, id);

------------------------------------------------------------------ book_file
CREATE TABLE book_file (
    id                 TEXT    NOT NULL PRIMARY KEY
                       CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id            TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    rel_path           TEXT    NOT NULL
                       CHECK (length(rel_path) > 0 AND rel_path NOT LIKE '/%' AND rel_path NOT LIKE '%:%'
                              AND instr('/' || rel_path || '/', '/../') = 0 AND instr(rel_path, char(92)) = 0),
    original_filename  TEXT    NOT NULL CHECK (length(original_filename) > 0),
    format             TEXT    NOT NULL DEFAULT 'pdf' CHECK (format IN ('pdf')),
    size_bytes         INTEGER NOT NULL CHECK (size_bytes > 0),
    sha256             TEXT    NOT NULL CHECK (length(sha256) = 64 AND sha256 = lower(sha256)),
    page_count         INTEGER NOT NULL CHECK (page_count >= 1),
    file_mtime_utc     TEXT    NOT NULL CHECK (file_mtime_utc GLOB '????-??-??T??:??:??.???Z'),
    imported_at        TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                       CHECK (imported_at GLOB '????-??-??T??:??:??.???Z'),
    verified_at        TEXT    CHECK (verified_at IS NULL OR verified_at GLOB '????-??-??T??:??:??.???Z'),
    -- estado de extracao e indexacao
    index_state        TEXT    NOT NULL DEFAULT 'not_started'
                       CHECK (index_state IN ('not_started', 'running', 'completed', 'partial', 'no_text', 'error')),
    index_error_code   TEXT
                       CHECK (index_error_code IS NULL OR index_error_code IN
                              ('password_protected', 'damaged', 'not_a_pdf', 'empty', 'extractor_crash',
                               'page_errors', 'unexpected')),
    index_error_detail TEXT,
    pages_with_text    INTEGER CHECK (pages_with_text IS NULL OR pages_with_text >= 0),
    pages_failed       INTEGER CHECK (pages_failed IS NULL OR pages_failed >= 0),
    extractor          TEXT,                  -- ex.: 'pdfium'
    extractor_version  TEXT,                  -- ex.: '157.0.8100'
    normalizer_version INTEGER,
    indexed_at         TEXT    CHECK (indexed_at IS NULL OR indexed_at GLOB '????-??-??T??:??:??.???Z'),
    created_at         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                       CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at         TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                       CHECK (updated_at GLOB '????-??-??T??:??:??.???Z'),
    CHECK (index_state <> 'error' OR index_error_code IS NOT NULL),
    CHECK (index_error_code IS NULL OR index_state IN ('error', 'partial'))
);
-- MVP: um arquivo por livro. Para permitir varios arquivos no futuro, basta DROP deste indice.
CREATE UNIQUE INDEX ux_book_file_book ON book_file (book_id);
-- NAO e unico: o gestor pode escolher "importar mesmo assim" (DEC-003).
CREATE INDEX ix_book_file_sha256 ON book_file (sha256);
CREATE UNIQUE INDEX ux_book_file_rel_path ON book_file (rel_path);

------------------------------------------------------------------ reading_progress
CREATE TABLE reading_progress (
    book_id      TEXT    NOT NULL PRIMARY KEY REFERENCES book (id) ON DELETE CASCADE,
    page         INTEGER NOT NULL CHECK (page >= 1),
    page_fraction REAL   NOT NULL DEFAULT 0 CHECK (page_fraction >= 0 AND page_fraction <= 1),  -- fracao da altura da pagina no topo
    zoom         REAL    CHECK (zoom IS NULL OR (zoom >= 0.5 AND zoom <= 4.0)),   -- NULL = "ajustar"
    last_read_at TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (last_read_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_reading_progress_last_read ON reading_progress (last_read_at DESC);

------------------------------------------------------------------ bookmark
CREATE TABLE bookmark (
    id         TEXT    NOT NULL PRIMARY KEY
               CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id    TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    page       INTEGER NOT NULL CHECK (page >= 1),
    created_at TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
               CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    UNIQUE (book_id, page)
);

------------------------------------------------------------------ highlight
CREATE TABLE highlight (
    id               TEXT    NOT NULL PRIMARY KEY
                     CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id          TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    page             INTEGER NOT NULL CHECK (page >= 1),          -- pagina FISICA do PDF, 1-based
    rects            TEXT    NOT NULL                              -- [[x0,y0,x1,y1],...] normalizados 0..1
                     CHECK (json_valid(rects) AND json_type(rects) = 'array'
                            AND json_array_length(rects) BETWEEN 1 AND 500),
    geom_version     INTEGER NOT NULL DEFAULT 1,
    page_width_pt    REAL    CHECK (page_width_pt IS NULL OR page_width_pt > 0),    -- diagnostico (opcional): caixa visivel, sem rotacao
    page_height_pt   REAL    CHECK (page_height_pt IS NULL OR page_height_pt > 0),
    page_rotate      INTEGER CHECK (page_rotate IS NULL OR page_rotate IN (0, 90, 180, 270)),  -- /Rotate da pagina (diagnostico)
    quote            TEXT    NOT NULL CHECK (length(quote) > 0),
    quote_prefix     TEXT    NOT NULL DEFAULT '',
    quote_suffix     TEXT    NOT NULL DEFAULT '',
    color            TEXT    NOT NULL DEFAULT 'gold' CHECK (length(color) BETWEEN 1 AND 32),
    anchor_file_hash TEXT    NOT NULL CHECK (length(anchor_file_hash) = 64),
    anchor_status    TEXT    NOT NULL DEFAULT 'ok'
                     CHECK (anchor_status IN ('ok', 'reanchored', 'needs_review', 'lost')),
    created_at       TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                     CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at       TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                     CHECK (updated_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_highlight_book_page ON highlight (book_id, page);

------------------------------------------------------------------ note
CREATE TABLE note (
    id           TEXT    NOT NULL PRIMARY KEY
                 CHECK (id GLOB '????????-????-????-????-????????????' AND id = lower(id)),
    book_id      TEXT    NOT NULL REFERENCES book (id) ON DELETE CASCADE,
    page         INTEGER NOT NULL CHECK (page >= 1),
    highlight_id TEXT    REFERENCES highlight (id) ON DELETE SET NULL,
    body         TEXT    NOT NULL DEFAULT '',
    created_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (created_at GLOB '????-??-??T??:??:??.???Z'),
    updated_at   TEXT    NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%fZ', 'now'))
                 CHECK (updated_at GLOB '????-??-??T??:??:??.???Z')
);
CREATE INDEX ix_note_book_page ON note (book_id, page);
CREATE UNIQUE INDEX ux_note_highlight ON note (highlight_id) WHERE highlight_id IS NOT NULL;

-- Nota ligada a destaque deve ser do mesmo livro e da mesma pagina (CHECK nao enxerga outra tabela).
CREATE TRIGGER trg_note_link_ins BEFORE INSERT ON note
WHEN NEW.highlight_id IS NOT NULL
BEGIN
    SELECT RAISE(ABORT, 'note.highlight_id: destaque de outro livro ou outra pagina')
    WHERE NOT EXISTS (SELECT 1 FROM highlight h
                      WHERE h.id = NEW.highlight_id AND h.book_id = NEW.book_id AND h.page = NEW.page);
END;
CREATE TRIGGER trg_note_link_upd BEFORE UPDATE OF highlight_id, book_id, page ON note
WHEN NEW.highlight_id IS NOT NULL
BEGIN
    SELECT RAISE(ABORT, 'note.highlight_id: destaque de outro livro ou outra pagina')
    WHERE NOT EXISTS (SELECT 1 FROM highlight h
                      WHERE h.id = NEW.highlight_id AND h.book_id = NEW.book_id AND h.page = NEW.page);
END;

------------------------------------------------------------------ document_page (texto por pagina)
CREATE TABLE document_page (
    id           INTEGER NOT NULL PRIMARY KEY,   -- alias de rowid: e o rowid do indice FTS5
    book_file_id TEXT    NOT NULL REFERENCES book_file (id) ON DELETE CASCADE,
    page         INTEGER NOT NULL CHECK (page >= 1),   -- pagina FISICA (a mesma do PDF.js)
    label        TEXT,                                 -- rotulo impresso (/PageLabels), NULL se o PDF nao tiver
    status       TEXT    NOT NULL DEFAULT 'ok' CHECK (status IN ('ok', 'error')),   -- paginas sem texto NAO sao gravadas
    text_raw     TEXT,                                 -- saida do extrator antes da normalizacao; NULL = nao guardado (decisao em aberto)
    text_index   TEXT    NOT NULL DEFAULT '',          -- normalizado: o que o FTS5 indexa e o snippet mostra
    char_count   INTEGER NOT NULL DEFAULT 0 CHECK (char_count >= 0),
    UNIQUE (book_file_id, page)
);

CREATE VIRTUAL TABLE document_page_fts USING fts5 (
    text_index,
    content = 'document_page',
    content_rowid = 'id',
    tokenize = 'unicode61 remove_diacritics 2'
);

CREATE TRIGGER trg_document_page_ai AFTER INSERT ON document_page BEGIN
    INSERT INTO document_page_fts (rowid, text_index) VALUES (NEW.id, NEW.text_index);
END;
CREATE TRIGGER trg_document_page_ad AFTER DELETE ON document_page BEGIN
    INSERT INTO document_page_fts (document_page_fts, rowid, text_index) VALUES ('delete', OLD.id, OLD.text_index);
END;
CREATE TRIGGER trg_document_page_au AFTER UPDATE OF text_index ON document_page BEGIN
    INSERT INTO document_page_fts (document_page_fts, rowid, text_index) VALUES ('delete', OLD.id, OLD.text_index);
    INSERT INTO document_page_fts (rowid, text_index) VALUES (NEW.id, NEW.text_index);
END;

------------------------------------------------------------------ updated_at automatico (so se o app nao o alterou)
CREATE TRIGGER trg_book_touch AFTER UPDATE ON book
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE book SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
CREATE TRIGGER trg_book_file_touch AFTER UPDATE ON book_file
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE book_file SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
CREATE TRIGGER trg_highlight_touch AFTER UPDATE ON highlight
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE highlight SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
CREATE TRIGGER trg_note_touch AFTER UPDATE ON note
WHEN NEW.updated_at = OLD.updated_at
BEGIN UPDATE note SET updated_at = strftime('%Y-%m-%dT%H:%M:%fZ', 'now') WHERE id = NEW.id; END;
```

**Pontos de projeto no script**

| Ponto | Razão |
|---|---|
| `rel_path` relativo, sem `..`, sem `\`, sem `:`, sem `/` inicial | Relativo à pasta da biblioteca, para o pacote de backup e a restauração em outra pasta ou máquina funcionarem. O CHECK barra caminho absoluto e travessia de diretório (um nome legítimo como `Vol..1.pdf` passa **[Executado]**). |
| `ux_book_file_rel_path` único | Duas linhas nunca apontam para o mesmo arquivo; a remoção física de um livro não apaga o PDF de outro. |
| `title_sort`, `author_sort`, `search_key` calculados pelo app | O SQLite não ordena nem compara sem acento (`LIKE` só ignora maiúsculas ASCII). Colação própria registrada no .NET deixaria o arquivo ilegível fora do app (o `sqlite3` e ferramentas de diagnóstico falham com "no such collation"). Colunas simples não têm esse problema. Algoritmo: NFD, remover marcas combinantes, minúsculas, colapsar espaços (a mesma função na gravação e na consulta). |
| `reading_progress.zoom NULL` | Significa "ajustar" (FLUXO.md: ajustar com teto de 125%). Faixa 0,5 a 4,0 = 50% a 400% (FLUXO.md, seção 5). |
| `highlight.rects` em JSON | Os retângulos sempre são lidos e escritos juntos com o destaque e nunca consultados individualmente. JSON evita uma tabela filha, uma junção e mantém o sync futuro por linha. Valida formato (`json_valid`, array, 1 a 500 itens). Intervalo 0..1 de cada número **não** cabe em CHECK (sem subconsulta); fica no domínio e num teste (seção 9). |
| `highlight.color` é **chave de paleta** (`gold`), não hexadecimal | Se o tema alternativo (Rota B, DEC-010) um dia existir, a cor se adapta sem migrar dados. |
| Gatilhos de coerência da nota | `CHECK` não enxerga outra tabela. O gatilho impede nota ligada a destaque de outro livro ou outra página **[Executado]**. |
| `document_page` só com páginas que têm texto | Mesma regra da PoC-2. Capas e ilustrações não geram linha. |

### 2.7 Configuração local fora do banco (alinhado com Hefesto)

Não há tabela `setting`. A configuração local (último backup, pasta de backup lembrada, tamanho da janela, ordenação da Estante) fica em `config.json` (ARCHITECTURE.md 5.1, `IConfiguracaoLocal`), **fora** do banco, porque restaurar um backup não pode desfazer preferências da máquina. A versão da normalização vive em constante do código e em `book_file.normalizer_version` (seção 4.5). **[Recomendação]** Se algum dia houver preferência que deva viajar com a biblioteca (por exemplo, ordenação), criar `setting` por migração; hoje seria tabela sem uso.

**Adendo E6 (2026-12-12, IMPLEMENTADO [REAL]):** `ConfiguracaoLocal` tem os campos `UltimoBackupEm`, `UltimoBackupNome` (só o nome do arquivo, nunca o caminho), `UltimoBackupLivros`, `UltimoBackupComAviso`, `PastaDeBackup`, `LarguraDaJanela`, `AlturaDaJanela`, `OrdenacaoDaEstante` e `LogDeDepuracao`. Todos opcionais. Leitura tolerante, gravação atômica, e `Atualizar` faz ler-alterar-gravar dentro de uma trava. Nenhuma tabela nova.

### 2.8 Pasta de dados (adotada de ARCHITECTURE.md 5.1)

```
%LOCALAPPDATA%\ALEXANDRIA  config.json
  dados\                       unidade de backup e restauração
    alexandria.db  (+ -wal, -shm enquanto aberto)
    livros\<book_id>\<nome-original-saneado>.pdf
```

**Adendo E6 (IMPLEMENTADO):** fora de `dados\` há `avisos\restauracao.json` (aviso da restauração) e, durante uma restauração, `dados.anterior\` e `temp\restauracao-<guid>\` com `diario.json`. Ver ARCHITECTURE 5.1 (adendo E6). Nada disso entra no banco.

`book_file.rel_path` é relativo a `dados\` e usa `/` como separador gravado (ex.: `livros/<book_id>/nome.pdf`; o CHECK rejeita `\`). O diretório é por **livro** (`book_id`), como em Hefesto; com `ux_book_file_book` único isso equivale a um por arquivo. Limitar o nome salvo a cerca de 120 caracteres; o nome completo fica em `original_filename`. Mudar o local depois é possível porque o banco guarda caminhos relativos.

---

### 2.9 Esquema 2: capa do livro (versão 1.1.0, aprovado em 2026-12-17)

**Status:** versão 1.1.0, aprovado em 2026-12-17 (`memory/APPROVALS.md`, "1.1.0 — Aprovação do desenho final da capa e da proposta de dados", resposta "Aprovo tudo"; registro em `memory/DECISIONS.md`, DEC-058). Origem técnica: `design/alexandria/capa-do-livro/PROPOSTA-DADOS.md` (Newt). **Não implementado ainda** (migração 0002 pendente).

**Colunas novas na tabela `book`:**

| Coluna | Definição | Regra |
|---|---|---|
| `cover_mode` | `TEXT NOT NULL DEFAULT 'first' CHECK (cover_mode IN ('first', 'page', 'drawn'))` | Valor padrão para livros existentes: `first`. |
| `cover_page` | `INTEGER CHECK (cover_page IS NULL OR cover_page >= 1)` | Preenchida só com `page`. Com `first` e `drawn`, fica nula. |

**Valores de `cover_mode`:**

- `first`: capa é a página 1 do PDF. Padrão.
- `page`: capa é a página `cover_page`, escolhida no Leitor pelo menu "Usar esta página como capa", ou em Editar informações (seção Capa, opção "Página N").
- `drawn`: capa desenhada (reserva). `cover_page` fica nula.

**Regras:**

1. A migração 0002 é aditiva: `ALTER TABLE ... ADD COLUMN` com padrão constante, sem reescrever a tabela e sem alterar `book.updated_at`. Não há script de reversão. Reverter é restaurar a cópia pré-migração `dados\migracoes\pre-migration-v1-to-v2-<timestamp>.db` (DEC-051).
2. Coerência: `page` exige `cover_page`; os outros modos exigem `cover_page` nula. O CHECK de tabela não cabe em `ADD COLUMN`, então a regra fica no repositório. Um gatilho é opcional e não foi decidido.
3. Escolher a página 1 pelo Leitor grava `first`, com `cover_page` nula. Escolher outra página grava `page` com o número. Escolher "Capa desenhada" grava `drawn`. Uma operação atômica por livro. A página escolhida é validada entre 1 e `page_count` no caso de uso, além do CHECK.
4. Trocar o PDF (seção 3.4): a escolha permanece se `cover_page <= novo page_count`. Se a página não existir mais, a Estante mostra a página 1 em leitura e **não apaga** a escolha. Assim, voltar ao arquivo anterior restaura a escolha. Decidido e aprovado em 2026-12-17.
5. Remoção do livro: as colunas saem com a linha, por cascata (seção 2.5).
6. Backup: as colunas entram no banco e, portanto, no backup. O cache de imagens não entra (seção 6.2).
7. Compatibilidade (DEC-058): backup 1.0.0 (`versaoEsquema` 1) restaura na 1.1.0 e é migrado na área de preparo, com os livros em `first`. Backup 1.1.0 (`versaoEsquema` 2) é recusado pela 1.0.0 com `BackupMaisNovo`. Voltar à 1.0.0 só pela cópia pré-migração.
8. Testes de migração (T1, T6 e N-1, seção 9) passam a esperar a versão 2 no lugar da 1.

**Cache de capas (fora do banco):** pasta `%LocalAppData%\ALEXANDRIA\cache\covers`, fora de `dados\`, com teto de 200 MB (aprovado em 2026-12-17). A geração é pelo comando `capa` do `Alexandria.Extractor`, com JPEG codificado no Desktop. **Condicionada a spike de renderização** (em andamento, a cargo do Hefesto). Detalhes de chave, escrita atômica e varredura são propostas da Newt e não fazem parte do texto aprovado; ver DEC-058.

---

## 3. Destaques

### 3.1 O que é gravado

Um destaque é **uma página**. A PoC-1 (R4) mostrou que uma seleção que cruza páginas só tem camada de texto nas páginas já renderizadas, então a regra do produto é: **um destaque por página**, e uma seleção em duas páginas vira dois destaques independentes. Selecionar 8 páginas de uma vez perderia o miolo (POC-1, adendo B): limitar a seleção a poucas páginas é decisão de produto/UI (R4 da PoC-1, ainda sem resposta; pergunta 12).

| Coluna | Conteúdo | Origem |
|---|---|---|
| `page` | Índice físico do PDF, a partir de 1. | POC-1 critério (b). |
| `rects` | JSON `[[x0,y0,x1,y1], ...]`, números em [0,1]. | POC-1 seção 2. |
| `geom_version` | Versão da convenção de coordenadas (hoje 1). | Permite mudar a convenção sem ambiguidade. **Estado (E4-5, 2026-12-11): valor 1, igual ao código; a ARCHITECTURE 3.7 cita "VersaoGeometria 2.0" como plano futuro (quadriláteros).** |
| `page_width_pt`, `page_height_pt` | Tamanho da caixa visível da página, sem rotação, em pontos, na criação. | Diagnóstico, conversão para pontos do PDF, detecção de mudança de geometria. |
| `page_rotate` | `/Rotate` da página na criação (0, 90, 180, 270). | Contexto para interpretar/exportar. |
| `quote`, `quote_prefix`, `quote_suffix` | Citação e até cerca de 32 caracteres de contexto antes e depois. | Informativo e âncora textual (3.3). **Estado (E4-2, 2026-12-12): `quote` IMPLEMENTADO (até 20.000 caracteres por página, 3.5). `quote_prefix` e `quote_suffix` são gravados VAZIOS no E4-2 (`RepositorioDeDestaques.cs`): divergência com este texto, a conferir.** |
| `color` | Chave de paleta. | Seção 2.6. **Estado (E4): sempre `gold`; o protocolo não envia cor (ARCHITECTURE 3.2).** |
| `anchor_file_hash`, `anchor_status` | SHA-256 do PDF contra o qual o destaque foi criado e estado da âncora. | 3.4. |

Exemplo de linha (`rects` com duas linhas de texto):

```json
[[0.112, 0.204, 0.503, 0.221], [0.112, 0.224, 0.397, 0.241]]
```

**Convenção de coordenadas [Fato, POC-1 seção 2]:** normalizadas em [0,1] pela **caixa visível da página sem rotação** (CropBox interseção MediaBox), com **origem no canto superior esquerdo**. Por isso valem em qualquer zoom e em qualquer rotação (do PDF ou do usuário): a conversão para a tela usa a transformação do próprio PDF.js na hora de desenhar. Na PoC-1, 48 de 48 destaques da amostra real e 11 de 11 dos sintéticos (incluindo `/Rotate` 90, 180 e 270, CropBox e origem negativa) foram reconferidos depois de fechar e reabrir.

**Resposta à "sensibilidade à rotação":** a armazenagem é **insensível** de propósito. Guardar em coordenadas da página sem rotação evita regravar o destaque quando o usuário gira a página ou quando o PDF tem `/Rotate`. A sensibilidade existe só na **renderização** (transformação do viewport). `page_rotate` é gravado apenas como contexto. **Pendência de alinhamento com Demeter:** congelar por escrito, num contrato único, o eixo Y (cresce para baixo) e o sentido de `x0<x1`, `y0<y1`, porque descrevi a convenção a partir do relatório, não do código da PoC.

### 3.2 Validação (no domínio, não no banco)

`x0<x1`, `y0<y1`, todos em [0,1] com pequena tolerância de arredondamento, no máximo 500 retângulos, `quote` não vazia. O banco garante só o formato JSON, o tamanho do array e a `quote` não vazia (testes na seção 9). **Estado (E4-2 a E4-4, 2026-12-12):** validação implementada na Application (`LimitesDeDestaque`, `PlanoDeDestaques`); limite de 2.000 destaques por livro implementado (`LimitesDeDestaque.PorLivro`, DEC-030, pendente de confirmação explícita). Nada foi acrescentado ao banco.

### 3.3 Âncoras para reindexação

- **Os retângulos são a âncora primária.** Vêm da camada de texto do PDF.js e **não dependem** do extrator (PDFium) nem da normalização do índice. Reindexar (trocar tokenizador, extrator ou normalização) **não afeta nenhum destaque**: não há deslocamento de caracteres gravado em `highlight`. Essa foi uma escolha deliberada: guardar `char_start/char_end` em `document_page.text_index` quebraria a cada reindexação.
- **A citação é informativa (POC-1 R5).** O texto autoritativo para busca, RAG e exportação vem de `document_page`. Citação (PDF.js) e texto indexado (PDFium) podem divergir em hifenização, ligaduras e espaçamento de letras (POC-2 A4).
- **`quote_prefix` e `quote_suffix`** (estilo "seletor de citação" do W3C) servem para **reencontrar** o trecho se o PDF mudar (3.4) e para exibir o contexto. São gravados no momento da criação, a partir da camada de texto.

### 3.4 Se o PDF for substituído (o hash muda)

**No MVP não existe recurso de "substituir PDF".** O caso ocorre se o arquivo gerenciado for alterado fora do app, ou se um backup/restauração trouxer um arquivo diferente do esperado. **[Recomendação]**:

1. **Detecção** (seção 2.4): tamanho/data diferente ao abrir, então SHA-256 completo. Se `sha256` divergir: o app **não** abre o livro em silêncio. (Estado sem desenho no G3: pergunta 8.)
2. **Opções ao gestor:** (a) restaurar do backup; (b) aceitar o arquivo novo.
3. **Aceitar o arquivo novo** é uma transação única (testada **[Executado]**):

```sql
BEGIN IMMEDIATE;
UPDATE highlight SET anchor_status = 'needs_review'
 WHERE book_id = :book AND anchor_file_hash <> :novo_hash;
DELETE FROM document_page WHERE book_file_id = :file;   -- o gatilho limpa o FTS
UPDATE book_file SET sha256 = :novo_hash, size_bytes = :tam, page_count = :paginas,
       file_mtime_utc = :mtime, index_state = 'not_started', pages_with_text = NULL,
       pages_failed = NULL, indexed_at = NULL, verified_at = :agora
 WHERE id = :file;
COMMIT;
```

4. **Nada é apagado automaticamente.** Destaques, notas e marcadores permanecem. Marcadores e notas só guardam número de página; se a nova versão tiver menos páginas, o que passar do total é listado como "fora do intervalo" (consulta de integridade na seção 7.5) e a posição de leitura é limitada ao novo total.
5. **Reancoragem de destaques** (pós-MVP, só desenho): depois da nova extração, procurar a citação no texto novo perto da página antiga. A consulta que usei, em teste, devolve a página mais próxima **[Executado]**:

```sql
SELECT dp.page, abs(dp.page - :pagina_antiga) AS distancia
FROM document_page_fts f
JOIN document_page dp ON dp.id = f.rowid
WHERE document_page_fts MATCH :frase_da_citacao
  AND f.rowid BETWEEN :id_min AND :id_max AND dp.book_file_id = :file
ORDER BY distancia, dp.page LIMIT 3;
```

   Achou: `anchor_status='reanchored'` (os retângulos precisam ser **recalculados pelo leitor** procurando `prefixo + citação + sufixo` na camada de texto da nova página, o que é papel do viewer, não do banco). Não achou: `lost` (a linha fica, com citação e nota, mas sem posição na página). Estados: `ok` (criado contra este arquivo), `reanchored`, `needs_review` (arquivo mudou, ainda não verificado), `lost`.
6. **Mínimo para o MVP:** detecção + aviso + a transação acima + `anchor_status`. O algoritmo de reancoragem e a tela de revisão ficam fora (sem desenho aprovado).

---

### 3.5 Estado de implementação (E4, atualizado em 2026-12-12)

Registro sem mudança de esquema: **nenhuma migração nova** no E4 (continua valendo só `0001_inicial.sql`).

- **Um destaque por página.** Seleção de 2 páginas gera 2 linhas de `highlight`, na mesma transação (`CriarDestaque`). Limite de 2 páginas por seleção (ARCHITECTURE 3.6).
- **Repetição:** trecho cuja área já está coberta em pelo menos 95% pelos destaques da mesma página não gera linha nova (`CriarDestaque.LimiteDeRepeticao`).
- **Citação (`highlight.quote`):** até 20.000 caracteres por página. Validado na Application; o banco não tem CHECK de tamanho para isto.
- **Nota (`note`):**
  - Corpo de até 20.000 caracteres, validado na Application (`NotasDoLivro.CaracteresDoCorpo`). O banco não tem CHECK de tamanho em `note.body`.
  - Limite de 5.000 notas por livro (`NotasDoLivro.PorLivro`).
  - Nota NOVA que continua vazia ao concluir a edição é removida. Nota que já tinha texto e foi esvaziada permanece vazia (a exclusão é feita pela pessoa, com "Excluir nota").
- **Excluir destaque com nota (DEC-018 D1):** `note.highlight_id` vira `NULL` (`ON DELETE SET NULL`); a nota continua no livro, como nota de página. A UI confirma antes.
- **Ids:** UUID minúsculo de 36 caracteres (2.1); o protocolo confere o formato antes de aceitar qualquer id vindo do viewer.
- **Divergência de implementação (não corrigida aqui):** `quote_prefix` e `quote_suffix` (3.1) ficam vazios no E4-2, embora este documento diga que são gravados na criação. Pendência registrada em DECISIONS.md.
- **`anchor_file_hash` e `anchor_status` (E7-5, 2026-12-14):** continuam sem uso para decisão. `anchor_file_hash` é gravado na criação do destaque e volta no instantâneo que o desfazer usa para regravar o destaque (`RepositorioDeDestaques.cs`). `anchor_status` recebe o valor do instantâneo. Os valores `reanchored`, `needs_review` e `lost` são validados (`EstadosDaAncora`), mas nenhum fluxo de produção os grava. Só um teste de ida e volta pelo desfazer usa `needs_review`. A detecção de arquivo alterado não toca nenhum dos dois (2.4.2). Reancoragem é pós-MVP (DEC-048). Divergência com 3.4, passo 6: ARCHITECTURE 9.8.

---

## 4. Busca de texto: FTS5

### 4.1 Tabela, tokenizador e por que "externa"

```sql
CREATE VIRTUAL TABLE document_page_fts USING fts5 (
    text_index,
    content = 'document_page', content_rowid = 'id',
    tokenize = 'unicode61 remove_diacritics 2'
);
```

- **Uma linha por página** (`document_page`), como na PoC-2. As colunas `livro_id` e `pagina` do PoC (UNINDEXED dentro do FTS) saem do FTS e ficam na tabela de conteúdo.
- **Tokenizador `unicode61 remove_diacritics 2`** [Fato, POC-2]: ignora acento e caixa nos dois sentidos (`coracao` = `CORAÇÃO`); texto em NFD também casa. **[Executado]** de novo aqui (`ACAO` acha "ação"; `informac*` acha "informação").
- **Conteúdo externo** (`content='document_page'`): o texto existe **uma vez** em `document_page.text_index`; o FTS guarda só o índice invertido. `snippet()` funciona, porque lê o texto da tabela de conteúdo **[Executado]**. Alternativas:

| Alternativa | Por que não |
|---|---|
| FTS5 com conteúdo próprio (como na PoC-2) | Duplica o texto (a PoC: 8,2 MB de texto dentro do FTS). Como já guardamos o texto por página para reindexar, seria uma segunda cópia. |
| `contentless` / `contentless_delete` | Não guarda o texto, então `snippet()` não teria de onde ler (não testei). |
| Uma tabela FTS por livro | Explosão de tabelas; backup e migração piores. |

### 4.2 Sincronia com `document_page`: gatilhos

**[Recomendação] Gatilhos** (`trg_document_page_ai/ad/au`, no script): a consistência fica no banco, vale para qualquer escritor (executor de migrações, restauração, ferramentas de diagnóstico) e a exclusão em cascata de um livro já limpa o índice **[Executado]**.

| | Gatilhos (escolhida) | Aplicação grava nas duas tabelas |
|---|---|---|
| Consistência | Garantida pelo banco | Depende de cada caminho de código |
| Custo | Pequeno: indexar 6.000 páginas sintéticas com gatilhos levou 0,94 s **[Executado]**, o mesmo patamar da PoC-2 (6.285 páginas em 0,75 a 0,9 s) | Igual |
| Risco | A regra do `'delete'` com **valores antigos exatos** precisa ficar como está (já testada) | Divergência silenciosa |

Verificação de consistência: `INSERT INTO document_page_fts(document_page_fts, rank) VALUES('integrity-check', 1)` compara o índice com a tabela de conteúdo e dá erro se divergirem. Passou depois de inserções, atualização, remoção em cascata, troca de PDF, reconstrução e `VACUUM INTO` **[Executado]**. Reparo: `INSERT INTO document_page_fts(document_page_fts) VALUES('rebuild')`.

Linha de partida: `document_page.id` precisa ser `INTEGER PRIMARY KEY` explícito (alias do rowid), porque `VACUUM` pode renumerar rowids de tabelas sem esse alias e o índice FTS5 referencia o rowid.

### 4.3 Consulta: sanitização (porte da `MontarConsulta` da PoC-2)

A PoC-2 provou que a consulta crua do usuário quebra o FTS5 (`C++`, `"aspas`, `a-b`, `AND`, `(`, `-pagina`, `coluna:texto`, `*`, `OR`). **[Executado]** de novo aqui com o mesmo conjunto: cada um desses dá erro de sintaxe na forma crua e funciona depois de sanitizado. Regras do porte **[Recomendação]**:

1. Remover caracteres de controle (U+0000 a U+001F) da entrada. **Achado novo:** um NUL na entrada derruba a consulta mesmo sanitizada (`unterminated string`) **[Executado]**.
2. Separar por espaço em branco, descartar termos vazios.
3. Cada termo vira uma string entre aspas, com aspas internas dobradas: `"termo"`. Termos viram AND implícito. Dentro das aspas, `AND`, `OR`, `NEAR`, `-`, `:` e `*` perdem o sentido de operador.
4. **Frase exata:** a entrada inteira em um único par de aspas (`"duas palavras"`), com termos adjacentes e na ordem. Hifens e pontuação dentro do termo viram uma frase de tokens (`"a-b"` acha "a-b" e "a b").
5. **Prefixo:** sufixo `*` **fora** das aspas (`"informac"*`), **só quando o último termo tiver 3 ou mais caracteres** (item 4.6).
6. Se não sobrar nenhum termo, **não executar** a consulta (não é erro; é lista vazia).
7. Limitar o tamanho da entrada (sugestão: 200 caracteres) e passar **sempre por parâmetro** (`MATCH :q`), nunca por concatenação.
8. Entradas que o tokenizador reduz a nada (`---`) não dão erro: devolvem zero linhas **[Executado]**.

Não existe stemming em português (POC-2): "informações" não acha "informação". O prefixo ameniza ("informac*" achou 72 páginas contra 23). A decisão de a interface usar prefixo por padrão é do G5/UX.

**Estado de implementação (E5-3 e E5-4, atualizado em 2026-12-13).** Regras de 4.3 implementadas em `ConstrutorDeConsultaFts` (Application/Busca), com o detalhamento em ARCHITECTURE 2.7.1:

- Itens 1, 2, 3, 6, 7 e 8: implementados. A normalização remove controles, NUL inclusive (item 1). Termo que vira só pontuação é descartado (item 8). Consulta vazia não chama o banco (`ConsultaVazia`, item 6). A expressão entra como parâmetro `@consulta` (item 7).
- Item 4 (frase), **DIVERGÊNCIA**: o item diz que "a entrada inteira" vai em um par de aspas. O código trata **cada** par de aspas como uma frase, como ARCHITECTURE 2.7.1 (passo 3) descreve. Vale o código.
- Item 5 (prefixo): `*` só no último termo, fora das aspas, e só com 3 ou mais caracteres de token (`MenorTermoComPrefixo`). Adotado em DEC-021 (padrão) e ampliado por DEC-042 (também no Enter).
- Limites novos, não previstos aqui: 200 caracteres do texto digitado (cortados antes **e** depois da normalização de cada termo) e 12 termos.
- Aspas sem par fecham no fim do texto.

### 4.4 Consultas prontas

**Busca dentro do livro** (RF-011). Devolve página, rótulo e trecho, em ordem de página (a ordem natural de "3 de 7 neste livro" e dos tiques da régua). O `BETWEEN` no rowid é uma otimização **sempre correta**, porque o filtro `book_file_id` continua valendo; só deixa de ajudar se as páginas do livro não forem contíguas (4.6).

```sql
SELECT dp.page, dp.label,
       snippet(document_page_fts, 0, char(2), char(3), '…', 12) AS trecho
FROM document_page_fts
JOIN document_page dp ON dp.id = document_page_fts.rowid
WHERE document_page_fts MATCH :q
  AND document_page_fts.rowid BETWEEN (SELECT min(id) FROM document_page WHERE book_file_id = :f)
                                  AND (SELECT max(id) FROM document_page WHERE book_file_id = :f)
  AND dp.book_file_id = :f
ORDER BY dp.page
LIMIT :limite;
```

- `char(2)` e `char(3)` marcam o início e o fim do trecho achado. O app troca por formatação visual. Evita colidir com `[`/`]` do texto. (A PoC usava `[` e `]`.)
- Contagem de páginas com ocorrência (para "N de M"): o mesmo `FROM/WHERE` com `SELECT count(*)`: 0,1 ms contra 21 ms sem a faixa, em 7,7 mil páginas **[Executado]**.
- **Atenção ao texto do design:** o FTS5 devolve **páginas**, não ocorrências. O FLUXO.md fala em "3 de 7 neste livro" e em "ocorrências contornadas na página". Se "7" for ocorrências, há duas saídas: contar no app sobre as páginas devolvidas (com a mesma normalização), ou usar `fts5vocab` tipo `instance` para um termo simples (funciona **[Executado]**, 0,8 ms em 460 páginas, mas exige passar o termo já normalizado, ex. `anmubocao`, e não cobre frases). O desenho das ocorrências na página é do PDF.js (camada de texto), e pode divergir do FTS em hifenização (pergunta 7).

**Estado de implementação (E5-3, atualizado em 2026-12-13).** `ConsultasDoIndice` (Infrastructure/Persistencia) implementa a busca no livro com estas diferenças em relação ao SQL acima:

- **`highlight()` no lugar de `snippet()`:** a linha traz a página e o texto inteiro marcado (U+0002 e U+0003). A janela de ~60 caracteres é cortada pela aplicação (`OcorrenciasNoTexto`). Decisão do desenho (ARCHITECTURE 2.5), que pede contar ocorrências e não páginas.
- **Sem `dp.label`:** a consulta não traz o rótulo impresso; a tela mostra a página física (2.4).
- **Três consultas, não uma:** `SqlRapida` (página, texto marcado e `LIMIT 150`) para livros pequenos; se houver 150 ou mais páginas que casam, `SqlContagens` (contagem por `length(highlight())`) e `SqlTextos` (texto só até a última página necessária). Toda consulta mantém o filtro por `book_file_id` e a faixa de `rowid` (`BETWEEN` com `min`/`max` do livro).
- **Conexão própria e transação deferida** (`BEGIN` deferido): a leitura não espera a escrita (ARCHITECTURE 2.7.1). A consulta de situação (`ObterSituacaoAsync`, `ListarSituacoesAsync`) não toca no FTS.

**Busca na biblioteca inteira** (RF-014, fora do MVP, só informativa): mesma forma sem filtro de livro, `ORDER BY bm25(document_page_fts)` ou por livro e página.

### 4.5 Reindexação

| Situação | Procedimento | Custo medido |
|---|---|---|
| Trocar tokenizador/opções do FTS | Em uma transação: `DROP TABLE document_page_fts`; recriar com o novo `tokenize`; `INSERT INTO document_page_fts(document_page_fts) VALUES('rebuild')`. Os gatilhos continuam valendo **[Executado]**. Não usa os PDFs. | 24.916 páginas sintéticas em 0,84 s **[Executado]**; `optimize` 0,21 s |
| Mudar a **normalização** (por exemplo filtro de cabeçalho, POC-2 A8.5) | Recalcular `text_index` a partir de `text_raw` (o `UPDATE OF text_index` dispara o gatilho); atualizar `normalizer_version`. Sem reabrir os PDFs. **SUBSTITUÍDO (E5-5):** `text_raw` é nulo, então a mudança de normalização é feita por reextração do PDF, pela fila por versão (4.8). | Linear no texto |
| Mudar o **extrator** (PDFium 157 para 160, PdfPig) | Reextrair o livro: apagar as linhas de `document_page` do arquivo e inserir de novo (estado `not_started`). | PoC-2 A: 14,9 s para 6.328 páginas (PDFium 157) |
| Livro em `running` ao iniciar o app | Apagar parciais e recomeçar (2.4). | |

Disparo: ao iniciar, comparar `book_file.normalizer_version` e `extractor_version` com os atuais do app; os desatualizados entram na fila de reindexação em segundo plano. **SUBSTITUÍDO (DEC-018, D7):** o texto bruto **não** é guardado no MVP; `text_raw` fica nulo. A frase original dizia que o texto bruto era guardado para tornar o segundo caso barato e permitir reindexar sem o PDF. Hoje reindexar é reextrair do PDF gerenciado (ARCHITECTURE 4.7; fila implementada no E5-5, ver 4.8). Custo de guardar: ver 4.7 e pergunta 6.

### 4.6 Desempenho e escala (executado em dados sintéticos)

Banco de teste: 400 livros, 162.568 páginas, 247 milhões de caracteres, 785 MB. A palavra mais comum está em **100% das páginas** (pior caso; na amostra real, "que" está em 5.963 de 6.285, 95%). Mediana de 5 execuções, em ms, SSD NVMe:

| Termo (páginas no livro) | Filtro só por `book_file_id` (V1) | Com faixa de rowid (V2) |
|---|---|---|
| muito comum (434) | 476 | **9,2** |
| comum (225) | 238 | **3,2** |
| médio (15) | 25,5 | **0,3** |
| raro (1) | 2,7 | **0,1** |

Com 7.723 páginas (o tamanho da amostra real): muito comum 25,8 contra **4,7** ms. Ou seja, **V1 degrada linearmente com o tamanho da biblioteca** (a PoC-2 mediu 15,9 ms para "que" com 6.285 páginas, coerente), enquanto V2 não. Em 6 mil páginas a diferença é imperceptível; em dezenas de GB seria de segundos (V1 em 162 mil páginas: 0,5 s; em milhões de páginas, de ordem de segundos a dezenas de segundos **[Estimativa]**). Por isso a recomendação é usar V2 desde o início. A faixa só ajuda se as páginas de um livro forem contíguas no rowid: com **um livro por vez** na indexação (a PoC-2, achado 8, já impunha isso com o Docnet) isso vale; se dois livros indexarem intercalados, a faixa fica mais larga e a consulta fica correta, só mais lenta.

Outros números **[Executado, sintético]**:

| Item | Resultado |
|---|---|
| Frase de 3 palavras dentro do livro (162 mil páginas) | 0,5 ms |
| Prefixo de 3 ou 4 letras dentro do livro, termo muito comum (162 mil páginas) | 480 ms. Com 1 ou 2 letras: 1,85 s |
| Remover um livro de 928 páginas com 162 mil no banco | 52 ms |
| `PRAGMA integrity_check` em 785 MB / 38 MB | 2,9 s / 0,14 s |
| FTS `integrity-check` em 785 MB / 38 MB | 3,3 s / 0,16 s |

**Prefixo curto é o ponto caro:** o custo cresce com o número de termos que o prefixo expande. O vocabulário sintético é muito mais "aberto" que português real, então **o número real deve ser menor**, mas a regra segura é aplicar prefixo só com 3 ou mais caracteres e medir com a amostra real no G5. Para limitar custo também se pode definir `LIMIT` e ordenar por página.

### 4.7 Tamanho esperado

**Medido (POC-2 A5):** 16 livros, 52 MB de PDFs, 6.328 páginas, 6.285 com texto, 8,56 milhões de caracteres: banco de **14,9 MB** (texto 8,2 MB + índice invertido 4,0 MB + estrutura), com texto dentro do FTS (cópia única), após `optimize` + `VACUUM`. Sem `VACUUM`, 19,2 MB.

**Neste modelo** o banco guarda também `text_raw`:

| Parte | Tamanho | Base |
|---|---|---|
| `text_index` | ~8,2 MB | Medido (PoC-2) |
| Índice invertido FTS5 | ~4,0 MB | Medido (PoC-2) |
| `text_raw` | ~8,2 MB | **[Estimativa]**: mesma ordem do texto normalizado (o bruto tem hifens e ligaduras, é um pouco maior) |
| Estrutura, demais tabelas | ~2,7 MB | Diferença do medido (14,9 − 12,2) |
| **Total** | **~23 MB** | **[Estimativa]**, cerca de 0,44 byte de banco por byte de PDF **nesta amostra** |

Extrapolação **[Estimativa]**, linear em páginas (cerca de 3,7 KB de banco por página com texto, com `text_raw`; cerca de 2,4 KB sem ele):

| Cenário | Páginas | Banco |
|---|---|---|
| Amostra D-05 (52 MB de PDFs) | 6,3 mil | ~23 MB |
| 10 vezes a amostra (~0,5 GB de PDFs) | 63 mil | ~230 MB |
| 100 vezes (~5 GB de PDFs, se forem como os da amostra) | 630 mil | ~2,3 GB |
| 1.000 vezes (~50 GB, mesmo pressuposto) | 6,3 milhões | ~23 GB (limite superior) |

A amostra é de romances em PDF com texto leve por byte (8 KB de PDF por página). PDFs com muitas imagens têm **menos** texto por byte, então a proporção cai; PDFs técnicos densos podem ter mais. **D-03 (volume esperado) continua sem resposta e é o que fecha esta conta.** Tempo de extração e indexação, extrapolando as 426 páginas por segundo do PDFium 157 (POC-2 A3, só comparação relativa): ~25 minutos para 630 mil páginas **[Estimativa]**.

Dado sintético, para não confundir: o meu teste deu 3,2 bytes por caractere (vocabulário aleatório, índice maior) contra 1,7 bytes da PoC-2 com texto real. **Use os números da PoC-2, não os meus.**

---

### 4.8 Estado de implementação (E5, atualizado em 2026-12-13)

Registro sem mudança de esquema: **nenhuma migração nova** (`0001_inicial.sql`).

- **Escrita do índice:** `IndiceDeTexto` roda dentro da unidade de trabalho (`BEGIN IMMEDIATE`). Cada livro entra numa transação só: apaga as páginas antigas, insere as novas em lotes de 250 linhas (`PaginasPorLote`) e atualiza o estado em `book_file`. Os gatilhos `trg_document_page_*` mantêm o FTS. A escrita não usa `INSERT OR REPLACE` (código de `IndiceDeTexto`).
- **`text_raw` é sempre nulo** (código, `IndiceDeTexto`). `document_page.id` é `INTEGER PRIMARY KEY` sem `AUTOINCREMENT`: os rowids de um livro reindexado ficam em faixa mais alta. O filtro por `book_file_id` mantém a resposta correta; a faixa de `rowid` fica mais larga (Newt, E5-2 e E5-3).
- **Medidas dos incrementos** (relatadas, não reexecutadas aqui):
  - Indexação em lote (E5-3, CHANGELOG 2026-12-12): cerca de 1,0 s para os 16 livros, depois da otimização por lote. A meta original de 1 s foi tratada como alvo; o gestor aceitou 1,3 a 1,5 s e a meta não foi cumprida com folga (APPROVALS, E5-2).
  - Importar 16 livros com texto: 23,4 s (CURRENT_STATUS, E5-5). Em uso real, a extração domina; a medida por fase não está registrada aqui.
  - Consulta no livro: p95 de 27 ms (E5-3, CHANGELOG 2026-12-12). A meta de p95 é 200 ms para termo típico e 500 ms para termo comum (teste `BuscaDaAmostraTests`).
  - Golden (`tests/fixtures/esperado`): 384/384 consultas (E5-3), contra o limiar de 97%. As 32 frases de 4 palavras foram aceitas pelo gestor (APPROVALS, 2026-12-12).
  - `rebuild` do FTS, `quick_check` na partida e tamanho do banco com 200 livros: **sem medição registrada no E5.** Os valores de 4.7 seguem como referência; o tamanho depende de D-03.
- **Normalizador v2** (DEC-045): dobra ø, Ø, ł, Ł, đ, Đ, ħ, Ħ, ŧ, Ŧ e ı. Todo livro indexado com a versão 1 é reindexado na primeira abertura do app depois do E5-5 (ARCHITECTURE 4.7).
- **Tamanho do banco:** os números de 4.7 continuam sendo a referência. Não houve medição nova de tamanho no E5.
- **Divergências deste arquivo** (código é a fonte da verdade): 2.4 (contagem de páginas sem texto), 4.3 item 4 (frase entre aspas), 4.4 (`highlight()` e sem `label`) e 4.5 (`text_raw`). Estão marcadas como SUBSTITUÍDO ou DIVERGÊNCIA no próprio trecho.

---

## 5. Migrações

### 5.1 Estratégia

**[Recomendação]**

- **Scripts SQL numerados e embutidos como recurso** no assembly de dados: `0001_initial.sql`, `0002_*.sql`... Um arquivo = uma versão. Nunca editar um script já liberado (um checksum protege isso).
- **Executor próprio e pequeno** (cerca de 100 a 150 linhas de C#, escrito no G5 por Hefesto/Newt) em vez de EF Migrations, DbUp ou FluentMigrator:

| Ferramenta | Veredito |
|---|---|
| Executor próprio | Escolhida: zero dependência nova; controla backup, checksum, `foreign_keys` e `user_version` exatamente como o SQLite exige; DDL de FTS5 e gatilhos é SQL puro. |
| EF Core Migrations | Não: o modelo tem tabela virtual FTS5, gatilhos e CHECKs que o EF não gera; as reconstruções de tabela do SQLite ficam opacas. |
| DbUp / FluentMigrator | Funcionam, mas são dependências novas (aval do gestor) para ~150 linhas de código e não resolvem backup nem `foreign_keys=OFF`. |

- **Controle de versão:** `PRAGMA user_version` (inteiro, leitura instantânea, existe antes de qualquer tabela) **e** a tabela `schema_migration` (auditoria e checksum). Os dois são atualizados **na mesma transação**; o executor desconfia se divergirem.
- **Cada migração roda em transação** (`BEGIN IMMEDIATE` ... `COMMIT`). O DDL do SQLite é transacional, inclusive a criação de tabela virtual FTS5 **[Executado]**: uma migração com erro no meio **não deixa nada pela metade** (coluna adicionada, tabela criada e `user_version` voltam) **[Executado]**.
- **Compatibilidade:** preferir mudanças aditivas (nova tabela, `ADD COLUMN` com valor padrão). Mudanças que o SQLite não faz com `ALTER` (alterar CHECK, mudar tipo, remover restrição) usam a **reconstrução de tabela**: `PRAGMA foreign_keys=OFF` *antes* da transação; criar tabela nova; copiar; apagar a antiga; renomear; `PRAGMA foreign_key_check` *antes* do `COMMIT`; religar `foreign_keys`. Testei a receita com FTS e gatilhos presentes, 67 ms, sem violações **[Executado]**. O cabeçalho do script declara que precisa disso (por exemplo `-- requires: foreign_keys=off`).
- **Migrações de dados que dependem de código** (reindexar, recalcular `title_sort` com algoritmo novo) **não** ficam em SQL: são tarefas idempotentes disparadas pela comparação de versões (seção 4.5), com estado em `book_file` (`normalizer_version`, `extractor_version`).
- **Banco de versão mais nova que o app** (`user_version` maior que a última migração conhecida): o app **recusa abrir** e diz por quê. Nada de "tentar mesmo assim". Isso protege a restauração de um backup feito por um app mais novo.
- **Banco inexistente:** o executor cria o arquivo, aplica `journal_mode=WAL`, `application_id` e todas as migrações. `application_id` fixo (`0x414C4558`, "ALEX" = 1095517528) identifica arquivo do app: a restauração recusa banco SQLite estranho.

### 5.2 Tabela de controle

```sql
CREATE TABLE IF NOT EXISTS schema_migration (
    version       INTEGER NOT NULL PRIMARY KEY,
    name          TEXT    NOT NULL,
    script_sha256 TEXT    NOT NULL CHECK (length(script_sha256) = 64),
    applied_at    TEXT    NOT NULL CHECK (applied_at GLOB '????-??-??T??:??:??.???Z'),
    app_version   TEXT    NOT NULL
);
```

### 5.3 Backup automático antes de migrar e rollback

**[Recomendação]**

1. Se o banco existe e `user_version` < versão-alvo, o executor faz `VACUUM INTO` para `%LOCALAPPDATA%\ALEXANDRIA\dados\migracoes\pre-migration-v<de>-to-v<para>-<timestamp>.db` (local de Hefesto, 5.4 final) e valida a cópia (`integrity_check`). Se não conseguir copiar, **não migra**.
2. Mantém as 3 últimas cópias automáticas (podar as mais antigas depois de uma migração bem-sucedida).
3. Aplica as migrações uma a uma, cada qual atômica.
4. **Falha no meio:** a transação desfaz tudo; o banco fica na versão anterior e consistente. O app informa e segue na versão antiga **ou** fecha, conforme a regra (uma versão nova do app não funciona com esquema velho: fecha com mensagem). A cópia pré-migração permanece.
5. **Rollback** é restaurar a cópia pré-migração (não existem scripts "down"). Motivo honesto: reverter DDL de SQLite exige reconstruções de tabela que quase nunca são testadas; uma cópia testada vale mais. Para migrações puramente aditivas, a reversão manual também é possível mas **não é prometida**.
6. Cópia pré-migração guarda só o **banco**; os PDFs não mudam em migrações de esquema.

Tamanho e tempo: `VACUUM INTO` copiou 785 MB em 1,8 s (e a API de backup online 2,4 s) em NVMe **[Executado]**; para 23 MB, algo como 0,1 s **[Estimativa]**.

**Estado de implementação (E7-5, atualizado em 2026-12-14).** Nenhuma migração nova (continua valendo só `0001_inicial.sql`). Conferido em `src/Alexandria.Infrastructure/Persistencia/CopiaPreMigracao.cs`, `MigradorDeBanco.cs` e `src/Alexandria.Desktop/Composicao/RegistroDeServicos.cs`. Retenção de 3 cópias: DEC-051.

- **Implementado.** A cópia é feita antes de migrar um banco existente com dados (`user_version` > 0 e migração pendente). Banco novo não passa por ela. Pasta: `dados\migracoes\` (`PastasDoAplicativo.Migracoes`).
- **Nome:** `pre-migration-v<de>-to-v<para>-<AAAAMMDD>T<HHMMSS>Z.db`, em UTC. No mesmo segundo: `-2`, `-3` etc. A cópia sai de `VACUUM INTO` para `<nome>.partial` e só depois é renomeada, sem sobrescrever (`File.Move` com `overwrite: false`).
- **Verificação antes de renomear:** `application_id` = `0x414C4558`, `user_version` igual ao de antes da migração e `quick_check` sem erro. O item 1 acima diz `integrity_check`; o código usa `quick_check`. Divergência registrada em ARCHITECTURE 9.8.
- **Espaço:** antes de copiar, confere o espaço livre do volume para o banco, o `-wal` e 16 MiB de margem.
- **Falha** em qualquer etapa (espaço, cópia, verificação, renomeação): apaga o `.partial`, lança `CopiaPreMigracaoFalhou` e a migração **não começa**. Erros do SQLite BUSY, LOCKED, CORRUPT e NOTADB não entram nessa classe: sobem com o motivo próprio de partida.
- **Poda:** só depois de a migração concluir. Mantém 3 cópias (a desta migração e as 2 mais recentes). Erro ao apagar uma cópia antiga só vai ao log.
- **Falha da migração:** a cópia fica. O banco volta à versão anterior pela transação (itens 3 e 4 acima).
- **Restauração:** a cópia está dentro de `dados\`. Por isso acompanha `dados\` na troca da restauração (E6-4) e vai junto com `dados.anterior` quando ele for apagado.
- **Lacunas:** (1) falha persistente da migração cria uma cópia por tentativa, sem poda; (2) o app não tem comando para restaurar uma cópia. O rollback do item 5 é manual, pela pasta.

**Observação (E7-5): arquivo alterado fica fora do banco.** Hash e dispensa do PDF não são gravados no banco e não exigem migração. Ficam em `avisos\arquivos-alterados.json`, descrito em 2.4.2.

---

## 6. Backup e restauração (DEC-005)

### 6.1 Cópia consistente do banco

**[Executado]** O banco está em WAL. **Copiar só o arquivo `.db` de um banco aberto perde dados**: no teste, o original tinha 101 linhas e a cópia do `.db` apenas 1 (o resto estava no `-wal` de 412 KB). Portanto **nunca** copiar arquivos soltos.

| Método | Resultado medido (785 MB, NVMe) | Observações |
|---|---|---|
| **`VACUUM INTO 'destino'` (escolhido)** | 1,8 s; 780 MB (compacta, 0,6% menor) | Um único instantâneo consistente (uma transação de leitura; em WAL isso não deveria bloquear escritores, comportamento documentado do SQLite que **não medi**); **preserva** `user_version` e `application_id`; a cópia sai **sem WAL** (`journal_mode=delete`), então o app liga WAL ao abrir; busca FTS e `integrity-check` funcionam na cópia. Precisa de espaço livre igual ao tamanho da cópia. Segura uma transação de leitura durante a cópia (o WAL não esvazia além dela). |
| API de backup online (`SqliteConnection.BackupDatabase`) | 2,4 s; 785 MB | Alternativa; existe no `Microsoft.Data.Sqlite` **[A verificar no G5]**; não compacta. |

Sequência: (1) `VACUUM INTO` para um arquivo temporário na pasta de destino; (2) `PRAGMA integrity_check`, `PRAGMA foreign_key_check` e o `integrity-check` do FTS5 **na cópia**; se falhar, **abortar** e avisar (não gerar backup ruim); (3) entra no pacote.

### 6.2 O que entra no pacote (formato de Hefesto, ARCHITECTURE.md 5.4)

Um **ZIP** com extensão `.alexandria-backup`, nome `ALEXANDRIA-AAAA-MM-DD-HHmm.alexandria-backup`. Por que ZIP: um arquivo só, fácil de guardar e mover, abre em qualquer ferramenta, ZIP64 para mais de 4 GB (`System.IO.Compression`, **[A verificar no G5]**).

```
manifesto.json
alexandria.db                    (VACUUM INTO + checagens)
livros/<book_id>/<nome>.pdf      (cada PDF gerenciado; mesmo caminho relativo a dados\ de book_file.rel_path)
```

Não entram: `-wal`/`-shm`, cache de capas, logs, cópias pré-migração. PDFs vão **sem recompressão** (modo "armazenar"); só o banco e o manifesto são deflacionados.

`manifesto.json` (campos de Hefesto; **[Recomendação]** acrescentar `sha256` do banco e `missing`):

```json
{
  "formato": 1,
  "versaoApp": "0.1.0",
  "versaoEsquema": 1,
  "criadoEm": "2026-12-07T18:30:00.000Z",
  "contagens": { "livros": 16, "marcadores": 5, "destaques": 48, "notas": 12 },
  "arquivos": [
    { "caminho": "alexandria.db", "tamanho": 24117248, "sha256": "…64 hex…" },
    { "caminho": "livros/019b…/Dom Casmurro.pdf", "tamanho": 1887436, "sha256": "…" }
  ],
  "ausentes": []
}
```

- `contagens` alimenta o diálogo `estante-restaurar` sem abrir o banco do pacote.
- O hash de cada PDF é calculado durante a leitura para escrever no ZIP (uma passada) e comparado com `book_file.sha256`. Divergência: o backup continua, o arquivo vai para a lista de problemas e o app avisa.
- PDF listado no banco e ausente no disco: backup conclui **com aviso** (recusar impediria proteger o resto). Pergunta 14.
- O manifesto protege contra corrupção, não contra adulteração.

**Estado do manifesto (E6-1 e E6-2, IMPLEMENTADO [REAL]):** os campos são `formato`, `versaoApp`, `versaoEsquema`, `criadoEm`, `contagens`, `arquivos` (com `alexandria.db` e SHA-256 dentro de `arquivos`), `ausentes` e `divergentes`. **Não existe** `missing` (o nome é `ausentes`) e não há campo `sha256` do banco fora de `arquivos`. `divergentes` é acréscimo nosso (ARCHITECTURE 9.6). Entradas: `livros/<id>/<nome>.pdf`, com o nome seguindo o layout de 2.8.

**Consistência banco x arquivos:** o backup bloqueia novas importações e remoções enquanto roda (proposta de Hefesto, 5.4). Leitura e anotação continuam; o que for anotado depois do instantâneo não entra.

**Gravação atômica:** escrever em `<nome>.alexandria-backup.partial`, validar e **renomear** no fim; cancelar ou falhar apaga o `.partial`. Antes de começar, checar espaço livre e o sistema de arquivos: **FAT32 limita arquivo a 4 GB** (R12).

### 6.3 Verificação do pacote

1. **Ao gerar:** hash do banco e dos PDFs, `integrity_check` da cópia, depois releitura do `.partial` contra o manifesto.
2. **Antes de restaurar** (obrigatório): ler o manifesto; `formato` e `versaoEsquema` suportados (esquema **mais novo** que o do app: recusar); extrair para a área de preparo conferindo cada SHA-256; `application_id` do banco = `0x414C4558`; `integrity_check`, `foreign_key_check` e FTS `integrity-check` no banco extraído; cada `book_file.rel_path` tem o PDF correspondente.

### 6.4 Restauração atômica (fluxo de Hefesto, ARCHITECTURE.md 5.5)

Princípio: **o estado atual só é substituído depois de o novo estar completo e verificado.** Adotei o fluxo dele por inteiro; a parte de banco é minha:

1. Inspecionar o arquivo (ZIP, manifesto, `formato`, `versaoEsquema`, contagens).
2. Preparar em `temp\restauracao-<guid>\dados\` (mesmo volume que `dados\`): extrair, verificar hashes, `integrity_check`, aplicar migrações **na cópia** se o esquema for mais antigo (com o runner da seção 5, sem backup pré-migração, pois a cópia é descartável).
3. Gravar o diário e **reiniciar o app**; a troca (`dados` para `dados.anterior`, preparo para `dados`) ocorre antes de abrir qualquer conexão.
4. **Remover `alexandria.db-wal` e `-shm` antigos** não é necessário se o diretório `dados` inteiro é trocado; mas a rotina de recuperação deve garantir que nenhum `-wal`/`-shm` de outra origem esteja ao lado do `.db` restaurado (um `-wal` alheio corromperia o banco).
5. Abrir o banco, `quick_check`; só então apagar `dados.anterior`. Falha: devolver `dados.anterior`.

Falhas previstas: pacote corrompido (recusa antes de tocar no estado atual); pouco espaço (recusa antes); arquivo travado (desfaz); queda no meio (diário, cada estado com teste).

### 6.5 Tamanho e tempo

**[Executado]** em NVMe, dados sintéticos incompressíveis de 500 MB: SHA-256 a **905 MB/s** (OpenSSL via Python), ZIP sem compressão a **1.295 MB/s**, leitura do ZIP com SHA-256 a **776 MB/s**. São números de uma máquina e de uma ferramenta; no .NET o SHA-256 pode ser mais lento e o gargalo real é o disco de destino (um HD externo ou USB fica na casa de dezenas de MB/s).

| Cenário | Tempo de backup | Tempo de restauração | Base |
|---|---|---|---|
| Amostra (52 MB de PDFs, ~23 MB de banco) | cerca de 1 a 3 s | cerca de 2 a 6 s (extrai e verifica) | **[Estimativa]**; dominado por arquivos pequenos e pelo diálogo |
| 50 GB, destino SSD (~500 MB/s) | ~2 a 3 min | ~4 a 7 min | **[Estimativa]**: tamanho ÷ vazão; a restauração lê e escreve e depois verifica |
| 50 GB, destino HD ou USB (~100 MB/s) | ~9 min | ~15 a 20 min | **[Estimativa]** |
| 50 GB, destino a ~30 MB/s | ~30 min | ~1 hora | **[Estimativa]** |

Como 50 GB exigem espaço duplicado durante a restauração (pacote + preparo + estado atual), é preciso avisar com antes. Para bibliotecas grandes, o ZIP único tem a desvantagem de uma falha tardia perder muito trabalho; a alternativa **pasta de backup** (cópia do `.db` + `livros\` + manifesto, sem ZIP) é igualmente verificável e simples de retomar. Fica como evolução se D-03 mostrar bibliotecas de dezenas de GB (pergunta 5).

---

### 6.6 Estado de implementação (E6, atualizado em 2026-12-12)

- **Esquema: nenhuma migração nova.** O repositório tem só `src/Alexandria.Infrastructure/Migracoes/0001_inicial.sql`. O backup usa `VACUUM INTO` sobre o banco da migração 1.
- **Portas:** `IBancoDeDados` ganhou `LerInventarioAsync` e `ContarEmUsoAsync` (contagens usadas pela inspeção e pelo preparo). Isso é código, não tabela.
- **Divergência de 6.1 (aceita no código, a ratificar):** o snapshot `VACUUM INTO` vai para uma pasta de trabalho em `temp\`, e não para um arquivo na pasta de destino. A cópia continua sendo verificada antes de empacotar.
- **Divergência de 6.2:** o `.partial` é o nome final com o sufixo `.partial` (ex.: `ALEXANDRIA-...alexandria-backup.partial`), reservado com CreateNew antes de gravar. O manifesto tem `divergentes`, como em 6.2.
- **Diário e aviso não são tabela:** `diario.json` (versão 1, JSON estrito, com selo SHA-256) e `avisos\restauracao.json` são arquivos fora de `dados\`. Assim a troca de `dados\` não os apaga.
- **Passo 4 de 6.4 (`-wal`/`-shm` alheios ao `.db` restaurado):** o código do preparo confere que a área tem só o banco e os PDFs esperados, sem `-wal`/`-shm`. A garantia para o `.db` já trocado na partida **não foi verificada nesta atualização**.
- **Medidas do E6 (relato, não reexecutadas; cache quente em disco local):** backup de 16 livros (cerca de 51 MB) em 0,15 a 0,18 s (E6-1); preparo da restauração de 16 livros em 0,28 s (E6-3); revalidação na partida em 44 ms (E6-4). Sintético de 100 MB: backup em 0,37 s (E6-1), preparo em 0,41 s (E6-3), recuperação inteira em 144 ms (E6-4). As estimativas de 6.5 continuam sendo estimativas.
- **Pendências de dados** (com ARCHITECTURE 9.6): tempo e espaço em destino real (USB, rede, disco frio), ZIP64 real, e o pior caso do snapshot com banco ocupado (pelo código, cerca de 15 s, não os ~50 s citados antes).

---

## 7. Desempenho, pragmas e concorrência

### 7.1 Pragmas

| Pragma | Valor | Quando | Razão |
|---|---|---|---|
| `journal_mode` | `WAL` | Gravado no arquivo; reafirmar ao abrir (a cópia de `VACUUM INTO` volta como `delete`) | Leitores não bloqueiam o escritor e vice-versa **[Executado]**. Não usar em pasta de rede nem sincronizada por nuvem (R3). |
| `foreign_keys` | `ON` | **Toda** conexão | A cascata depende disso (R2). |
| `synchronous` | `FULL` | Toda conexão | Medido no NVMe desta máquina: 0,6 ms por commit contra ~0 em `NORMAL`. Com gravações raras e em lote, `FULL` é barato e evita perder a última nota em queda de energia (RNF-004, critério 6). `NORMAL` em WAL não corrompe, mas pode perder os últimos commits. Em HD o custo por commit é maior (ordem de ms a dezenas de ms **[Estimativa]**): por isso gravar progresso com debounce. |
| `busy_timeout` | 5000 ms | Toda conexão | Aguarda o escritor em vez de falhar na hora. O `Microsoft.Data.Sqlite` tem "Default Timeout" que pode já aplicar isso **[A verificar no G5]**; aplicar explicitamente. |
| `recursive_triggers` | `OFF` | Toda conexão | Os gatilhos `touch` fazem `UPDATE` na própria tabela; com recursão ligada (o Python vem assim) ficariam em laço no mesmo milissegundo. |
| `cache_size` | opcional (`-20000` = 20 MB) | | Sem medição; deixar o padrão até haver motivo. |
| `wal_autocheckpoint` | padrão (1000 páginas) | | Depois de indexar, `PRAGMA wal_checkpoint(PASSIVE)`; ao fechar, `TRUNCATE`. |
| `PRAGMA optimize` | ao fechar a conexão principal | | Mantém estatísticas. |
| `locking_mode=EXCLUSIVE` | **não usar** | | Bloquearia o backup e outras conexões. |

### 7.2 Concorrência entre a interface e a indexação

Papéis de conexão **[Recomendação]**:

| Papel | Quem usa | Regra |
|---|---|---|
| Leitura | Estante, Leitor, busca | Várias, curtas, **sem manter transação de leitura aberta** (nem para "streamar" resultados para a tela: ler para a memória e soltar). Transação de leitura longa impede o checkpoint e faz o WAL crescer. |
| Escrita da interface | Progresso, marcador, destaque, nota, importação | **`BEGIN IMMEDIATE`**. |
| Escrita da indexação | Gravação de páginas | **`BEGIN IMMEDIATE`**, em **lotes de 50 a 100 páginas por transação**. |

Evidências **[Executado]**:

- **Transação adiada que lê e depois escreve falha na hora** (`database is locked` em 1 ms, sem esperar o `busy_timeout`) se outro escritor confirmar no meio; com `BEGIN IMMEDIATE` funcionou. Logo: **sempre `BEGIN IMMEDIATE` para escrever**. O `Microsoft.Data.Sqlite` deve ser verificado quanto ao modo do `BeginTransaction` **[A verificar no G5]**; se não der controle, executar o `BEGIN IMMEDIATE` explicitamente.
- **Escrita e leitura concorrentes em WAL:** durante a indexação de 6.000 páginas, a busca no livro continuou respondendo (mediana 11 ms contra 4,7 ms sem concorrência; o teste usa Python e disputa o GIL). Com a transação única de 6.000 páginas houve um pico de 423 ms que não investiguei; com lotes de 100 o máximo foi 14 ms.
- **Tamanho do lote:** com todas as 6.000 páginas em uma transação, a gravação do progresso da interface esperou até **1.031 ms** (a transação do indexador durou 940 ms). Com lotes de 1.200: espera máxima 728 ms. Com lotes de 100: espera máxima 185 ms (mediana 12 ms). O teste usou Python e uma janela de 1 s, com poucas amostras; a ordem de grandeza é o que vale. **Medir de novo no G5 com o .NET.** O conserto é pequeno: lote pequeno + debounce de progresso.
- A indexação (extração fora do banco, escrita só do resultado) mantém a transação **curta**: a extração (PDFium) leva segundos e não segura o banco.

Regras adicionais:

- **A escrita do banco acontece só no processo principal.** Se o extrator rodar em processo separado (PoC-2 recomenda, para isolar queda nativa do PDFium), ele devolve páginas por pipe e o processo principal grava. Evita dois escritores e problemas de bloqueio entre processos.
- **`async` do `Microsoft.Data.Sqlite` não é assíncrono de verdade** (as chamadas executam de forma síncrona por baixo) **[A verificar no G5]**: usar fio de segundo plano para manter a interface fluida (RNF-005).
- Gravação de progresso de leitura com **debounce** (por exemplo, 500 ms parado) e ao fechar o livro; a perda máxima é meio segundo de posição.
- Cancelamento (RNF-006): entre lotes. O livro volta a `not_started` e as páginas parciais são apagadas na próxima vez (2.4).

### 7.3 Consultas críticas da Estante

Resultados **[Executado, sintético]**, SSD NVMe, mediana de 5:

| Consulta | 400 livros | 10.000 livros |
|---|---|---|
| Lidos recentemente, 60 primeiros | 0,39 ms | 28,7 ms (73,8 ms para a lista inteira de 10.000) |
| Título A a Z, 60 primeiros | 0,03 ms | 0,03 ms |
| Autor, 60 primeiros | 0,03 ms | n/d |
| Adicionados recentemente, 60 primeiros | 0,06 ms | 0,06 ms |
| "Continuar" (um livro) | 0,06 ms | 0,00 ms |
| Busca por título/autor (`LIKE` em `search_key`) | 0,11 ms | 4,0 ms |

Ninguém terá 10.000 livros neste MVP; o número mostra que **não há necessidade de desnormalizar** `last_read_at` para dentro de `book`. O plano de "Lidos recentemente" faz uma ordenação temporária (`USE TEMP B-TREE FOR ORDER BY`), aceitável. Se um dia pesar, a saída é uma consulta em duas partes (lidos pelo índice `ix_reading_progress_last_read`, depois os nunca lidos por `created_at`).

**Lidos recentemente** (a ordem padrão do design: "Ordenar: Lidos recentemente"), **com filtro opcional** de título/autor, progresso e estado de indexação:

```sql
SELECT b.id, b.title, b.author,
       bf.page_count, bf.index_state,
       rp.page, rp.last_read_at,
       CASE WHEN rp.page IS NULL THEN 0
            ELSE CAST(round(100.0 * rp.page / bf.page_count) AS INTEGER) END AS percent
FROM book b
JOIN book_file bf ON bf.book_id = b.id
LEFT JOIN reading_progress rp ON rp.book_id = b.id
WHERE (:term = '' OR b.search_key LIKE '%' || :term || '%' ESCAPE '\')
ORDER BY (rp.last_read_at IS NULL), rp.last_read_at DESC, b.created_at DESC, b.id
LIMIT :limite OFFSET :deslocamento;
```

- **Percentual:** o exemplo do design ("Meditações, Marco Aurélio, 33% lido" com "página 112 de 340") bate com `página / total` (112/340 = 32,9%, arredondado a 33%). Não é regra aprovada: é a conta que o exemplo sugere; confirmar com Hefesto/Demeter.
- **Busca "ignora acentos e maiúsculas"** (FLUXO.md `estante-busca`): o app normaliza o termo com a **mesma função** que gerou `search_key` e **escapa** `%`, `_` e `\` no termo (`ESCAPE '\'`). Isso é substring (acha "ditações" em "Meditações"), o que bate com "N livros com “x” no título ou autor".
- **Ordenações alternativas** (a preferência fica em `config.json`): `title` (`ORDER BY b.title_sort, b.id`), `author` (`b.author_sort, b.title_sort, b.id`), `added` (`b.created_at DESC, b.id`). A coluna de ordenação **nunca** vem do usuário por texto: o app escolhe entre fragmentos SQL fixos.
- **Faixa "Continuar":** `SELECT ... FROM reading_progress rp JOIN book b ON b.id = rp.book_id JOIN book_file bf ON bf.book_id = b.id ORDER BY rp.last_read_at DESC LIMIT 1` (0,06 ms).
- **Salvar progresso** (upsert; a linha nasce no primeiro abrir):

```sql
INSERT INTO reading_progress (book_id, page, page_fraction, zoom, last_read_at)
VALUES (:b, :page, :fracao, :zoom, :agora)
ON CONFLICT (book_id) DO UPDATE SET
    page = excluded.page, page_fraction = excluded.page_fraction, zoom = excluded.zoom,
    last_read_at = excluded.last_read_at;
```

### 7.4 Consultas do Leitor

```sql
-- contagens do painel (Marcadores 2 · Destaques 3 · Notas 1)
SELECT (SELECT count(*) FROM bookmark  WHERE book_id = :b) AS marcadores,
       (SELECT count(*) FROM highlight WHERE book_id = :b) AS destaques,
       (SELECT count(*) FROM note      WHERE book_id = :b) AS notas;

-- marcas da régua (posição de marcadores, destaques e notas no livro)
SELECT 'bookmark' AS kind, page FROM bookmark  WHERE book_id = :b
UNION ALL SELECT 'highlight', page FROM highlight WHERE book_id = :b
UNION ALL SELECT 'note',      page FROM note      WHERE book_id = :b
ORDER BY page, kind;

-- destaques e nota de uma página (para desenhar e para o painel)
SELECT h.id, h.rects, h.color, h.quote, h.anchor_status, n.id AS note_id, n.body
FROM highlight h LEFT JOIN note n ON n.highlight_id = h.id
WHERE h.book_id = :b AND h.page = :p
ORDER BY h.created_at;
```

### 7.5 Remoção, duplicata e integridade

```sql
-- diálogo de remover: o que será apagado ("3 destaques e 1 nota")
SELECT (SELECT count(*) FROM highlight WHERE book_id = :b) AS destaques,
       (SELECT count(*) FROM note      WHERE book_id = :b) AS notas,
       (SELECT count(*) FROM bookmark  WHERE book_id = :b) AS marcadores;

-- duplicata por hash (DEC-003), antes de importar
SELECT b.id, b.title FROM book_file bf JOIN book b ON b.id = bf.book_id WHERE bf.sha256 = :hash;

-- marcador, nota ou destaque além do total de páginas (arquivo trocado ou dado ruim)
SELECT 'highlight' AS kind, h.id FROM highlight h JOIN book_file bf ON bf.book_id = h.book_id WHERE h.page > bf.page_count
UNION ALL SELECT 'note', n.id FROM note n JOIN book_file bf ON bf.book_id = n.book_id WHERE n.page > bf.page_count
UNION ALL SELECT 'bookmark', m.id FROM bookmark m JOIN book_file bf ON bf.book_id = m.book_id WHERE m.page > bf.page_count;

-- resumo de indexação divergente do conteúdo real
SELECT bf.id FROM book_file bf
WHERE bf.index_state IN ('completed', 'partial')
  AND bf.pages_with_text IS NOT (SELECT count(*) FROM document_page dp WHERE dp.book_file_id = bf.id AND dp.status = 'ok');

-- livros que ficaram no meio da indexação (na inicialização)
SELECT id, index_state FROM book_file WHERE index_state IN ('not_started', 'running');
```

Todas as consultas desta seção rodaram sem erro **[Executado]**.

### 7.6 Integridade periódica

`PRAGMA integrity_check` leva 0,14 s em 38 MB e 2,9 s em 785 MB (e o `integrity-check` do FTS5, 0,16 s e 3,3 s). **[Recomendação]** na inicialização: só `PRAGMA quick_check` e `foreign_key_check`; a verificação completa antes de cada backup, antes de migrar e no comando de verificação.

---

## 8. Acesso a dados: Dapper, EF Core ou ADO puro

Esta é a **minha** recomendação. Hefesto consolida em `ARCHITECTURE.md` seção 7; **se discordarmos, as duas posições ficam registradas** e o gestor decide. Ainda não li a posição dele (o arquivo não existia). O PLANNING.md já registrava "SQL direto com Dapper [Proposta]; decidir no G4 com Newt".

O que este modelo exige do acesso a dados: nove tabelas pequenas; consultas feitas à mão e ajustadas (Estante, busca com `snippet()` e faixa de rowid); uma tabela virtual FTS5; `VACUUM INTO`; pragmas por conexão; gatilhos; migrações em SQL puro; tipos que precisam de conversão (UUID minúsculo, tempo ISO em UTC, enumerações em texto); laços quentes (gravar milhares de páginas).

| Critério | ADO puro (`Microsoft.Data.Sqlite`) | Dapper sobre `Microsoft.Data.Sqlite` | EF Core (provedor SQLite) |
|---|---|---|---|
| Dependência nova | Nenhuma (o `Microsoft.Data.Sqlite` já é obrigatório) | Uma (Dapper; licença a confirmar no G4, creio Apache-2.0; **precisa de aval**) | Várias, grandes |
| FTS5 + `snippet()` + faixa de rowid | Direto | Direto (SQL) | Só por SQL cru; o modelo do EF não representa tabela virtual |
| `VACUUM INTO`, pragmas, backup | Direto | Direto | Direto por SQL/conexão, fora do modelo |
| Migrações | Executor próprio | Executor próprio | EF Migrations não gera FTS5, gatilhos, nem as reconstruções de tabela; teria de ser escrito em SQL de qualquer modo |
| Código de CRUD e mapeamento | Mais verboso (um leitor manual por consulta) | Curto (`Query<T>`, `Execute`) | Mínimo (LINQ, rastreamento de mudança) |
| Controle do SQL e do plano | Total | Total | Médio; LINQ esconde o SQL (e o `LIKE` com `ESCAPE`, o `ORDER BY`) |
| Conversores (UUID, tempo, enum) | Escritos à mão em cada ponto | Registrados uma vez (type handlers) | Convenções/conversores de valor, bem suportados |
| Laços quentes (milhares de páginas) | Ótimo (comando preparado reutilizado) | Bom; para o laço quente usar ADO por baixo | Pior (rastreamento, lotes) |
| Teste com SQLite real | Fácil | Fácil | Fácil, mas o que o EF gera é parte do que se testa |
| Risco de aprendizado/manutenção | Baixo | Baixo | Médio (convenções, comportamento do provedor SQLite) |
| Peso para "9 tabelas e uma busca" | Adequado | Adequado | Excessivo |

**Recomendação [Newt]:** `Microsoft.Data.Sqlite` + **Dapper** para consultas e CRUD, com **ADO puro nos laços quentes** (gravação de páginas, backup, executor de migrações). **EF Core: não recomendado** para este modelo (o ganho de LINQ e rastreamento é pequeno com nove tabelas e o custo é lutar com FTS5, gatilhos e migrações).

**Contras honestos do Dapper aqui:**

1. É uma dependência a mais para ~10 repositórios pequenos. O **ADO puro é viável** (cerca de 15 a 25 linhas por consulta); a economia do Dapper é de boilerplate, não de capacidade. Se o gestor preferir **zero dependências novas**, ADO puro com uma pequena classe auxiliar de mapeamento é uma escolha defensável, e eu a aceito.
2. O Dapper **não resolve** as armadilhas do SQLite: UUID em maiúsculas, `DateTime` com formato variável, `foreign_keys` por conexão, `BEGIN IMMEDIATE`, `async` que não é assíncrono. Tudo isso continua na minha camada de abertura de conexão e nos conversores. Os conversores têm de ser registrados uma vez e testados.
3. Mapeamento por nome (`snake_case` para PascalCase) exige a opção `MatchNamesWithUnderscores` ou apelidos nas consultas **[A verificar no G5]**.

Independente da escolha: **repositórios devem esconder SQL e conexão atrás de interfaces definidas pelo Hefesto**, de modo que trocar Dapper por ADO (ou o contrário) seja local e não mude o domínio.

> **Bloco para colar em `ARCHITECTURE.md` seção 7 (rascunho):** "Dados: SQLite via `Microsoft.Data.Sqlite`; consultas e CRUD com Dapper (a aprovar); ADO puro nos laços quentes e no backup; sem EF Core. Esquema e migrações em SQL numerado e embutido (`docs/DATA-MODEL.md`). `foreign_keys=ON`, WAL, `synchronous=FULL`, `BEGIN IMMEDIATE` e lotes curtos em toda escrita. Escrita do banco só no processo principal."

---

## 9. Plano de testes de dados

Princípio: **SQLite real em arquivo temporário** (não `:memory:`: WAL, bloqueio de arquivo, `VACUUM INTO` e `-wal`/`-shm` não existem em memória). Cada teste cria uma pasta única em `Path.GetTempPath()`, aplica as migrações reais e apaga tudo no fim (chamando `SqliteConnection.ClearAllPools()` antes, senão o Windows mantém o arquivo travado). Nenhum teste toca a biblioteca real do gestor.

| # | Grupo | Casos |
|---|---|---|
| T1 | **Migração do zero** | Banco novo chega na versão atual; `application_id`, `user_version`, `journal_mode=WAL`; `schema_migration` completa; `PRAGMA foreign_key_check` vazio. |
| T2 | **Equivalência de esquema** | Banco migrado versão a versão tem o **mesmo** esquema (`sqlite_master` normalizado) que o criado do zero na versão atual. Bloqueia migração divergente. |
| T3 | **Migração com dados** | Banco-modelo da versão N-1 (com livros, destaques, notas, texto) migra para N: contagens iguais, `foreign_key_check` vazio, FTS `integrity-check` ok, consultas da Estante iguais. Um arquivo-modelo por versão liberada, guardado no repositório de testes. |
| T4 | **Falha no meio da migração** | Script defeituoso injetado: o banco volta à versão anterior (**já validado [Executado]** em Python), a cópia pré-migração existe e abre. |
| T5 | **Processo morto no meio** | Processo filho executa migração/indexação/backup e é morto no meio (`Kill`); reabrir: banco consistente, `integrity_check` ok, livro em `running` volta a `not_started`. |
| T6 | **Versão futura e banco estranho** | `user_version` maior que o do app: recusa abrir com mensagem. Arquivo SQLite sem o `application_id` do app: recusa. Checksum de script adulterado: recusa. |
| T7 | **Restrições** | Cada CHECK, UNIQUE e FK do script recusa o que deve (as 19 verificações que rodei em Python viram testes xUnit): ID maiúsculo, título vazio, `rel_path` absoluto/`..`, 2º arquivo no mesmo livro, `index_state='error'` sem código, marcador duplicado, zoom e rotação inválidos, `rects` inválido/vazio, `quote` vazia, hash curto, 2ª nota no mesmo destaque, nota com destaque de outra página/livro. `Vol..1.pdf` passa. |
| T8 | **Cascata (RF-026)** | `DELETE book` apaga tudo dependente e o FTS; `foreign_key_check` vazio; apagar destaque deixa a nota como nota de página; **teste dedicado:** conexão aberta pelo abridor padrão tem `PRAGMA foreign_keys = 1` (falha de configuração é o risco R2). |
| T9 | **FTS** | Gatilhos: inserir, atualizar `text_index`, apagar e cascata mantêm o índice (`integrity-check`); `rebuild` produz o mesmo resultado; acento e caixa nos dois sentidos; frase exata; prefixo; zero resultado; `snippet` com marcadores; busca dentro do livro devolve só páginas do livro; faixa de rowid dá o mesmo resultado que o filtro simples (propriedade); páginas de dois livros intercaladas continuam corretas. |
| T10 | **Consulta hostil** | Tabela de casos da PoC-2 (`C++`, `"aspas`, `a-b`, `AND`, `(`, `-pagina`, `coluna:texto`, `*`, `OR`, `NEAR(a b)`, `^x`, `""`, `'`, `---`, NUL, só espaços): nenhum lança exceção. Teste de propriedade com texto Unicode aleatório (500 mil entradas): `MontarConsulta` + `MATCH` nunca falha. |
| T11 | **Integridade de domínio** | `rects` com valores fora de [0,1] ou `x0>=x1` são recusados **pelo domínio**; consultas de integridade da 7.5 detectam página fora do intervalo e resumo divergente. |
| T12 | **Normalização de busca** | `title_sort` e `search_key` para casos com acento, NFD, caixa mista, `%` e `_` no termo (escape), nome com `Ç`, `ã`, ordem A-Z com acentos. |
| T13 | **Concorrência** | Indexação de livro de ~1.200 páginas em lotes enquanto fios gravam progresso e leem a Estante: sem `SQLITE_BUSY` além do `busy_timeout`; latência do salvar progresso abaixo de um limite (a calibrar no G5; no meu teste, Python, o máximo foi 185 ms com lote de 100); leitura não bloqueada. Demonstração de que `BEGIN` adiado falha e `BEGIN IMMEDIATE` não. |
| T14 | **Backup** | Gerar pacote de uma biblioteca de teste: manifesto bate com o conteúdo; SHA-256 de cada PDF e do banco; `integrity_check` do banco do pacote; **cópia só do `.db` perde dados** (teste de regressão do que medi); cancelamento apaga o `.partial`; destino sem espaço/FAT32 acima de 4 GB falha **antes** de gravar. |
| T15 | **Restauração (round trip)** | Biblioteca A com dados e PDFs, backup, mudar A (apagar livro, nova nota), restaurar: A igual ao instante do backup (contagens, hashes, destaques, busca funcionando); estado antigo tratado conforme a decisão da pergunta 4; **sem `-wal` antigo** sobrando. |
| T16 | **Restauração com defeito** | Entrada do ZIP corrompida (um byte), manifesto com hash errado, PDF ausente, `versaoEsquema` futura, ZIP truncado, pouco espaço, arquivo travado: em todos, o estado atual permanece **intacto** e o erro é claro. Queda no meio da troca: o diário desfaz ou conclui. |
| T17 | **Arquivo alterado** | Trocar o PDF gerenciado: detectado por tamanho/hash; a transação da seção 3.4 deixa destaques com `needs_review`, apaga o texto e o FTS, e nada se perde. |
| T18 | **Desempenho (fumaça)** | 6,3 mil páginas sintéticas: indexar em pouco mais de 1 s; busca dentro do livro em menos de 50 ms para a palavra mais comum; Estante com 1.000 livros abaixo de 20 ms. Limites a calibrar no hardware-alvo. |
| T19 | **Amostra real** | Em máquina do gestor, com `livros/` como entrada **somente leitura**: importar, extrair, buscar os termos conhecidos (PoC-2), conferir contagens por livro com os números da PoC-2 (6.328 páginas, 6.285 com texto). |
| T20 | **Migração de esquema do FTS** | Trocar `tokenize` e reconstruir; mesmos resultados nos termos de teste. |

Critérios de aceite do G1 cobertos: 1 (T19), 3 e 6 (T5, T15, T8), 4 (T7 e T11, com o teste do viewer na PoC-1), 5 (T9), 7 (T14, T15, T16), 8 (estados de `index_state`, T16).

---

## 10. Riscos e perguntas em aberto

### 10.1 Perguntas para o gestor (decisão ou confirmação)

| # | Pergunta | Minha recomendação |
|---|---|---|
| 1 | **Onde fica a pasta da biblioteca** (banco + PDFs gerenciados)? | Escolher no primeiro uso; padrão `%LOCALAPPDATA%\ALEXANDRIA\library`, **não** em `Documentos` (que o OneDrive pode sincronizar, e SQLite em WAL não é seguro em pasta sincronizada, R3). Depende de D-03 (volume): se forem dezenas de GB, o disco `C:` pode não comportar. |
| 2 | "Remover só da biblioteca" deixa o PDF na pasta (conforme o fluxo aprovado). Isso gera **arquivos órfãos** que ninguém limpa. Aceitar assim? | Aceitar; **não** apagar sozinho; o comando de verificação lista os órfãos. Reimportar o mesmo PDF cria nova cópia (duplicando em disco). |
| 3 (RESOLVIDA: DEC-018 D1, IMPLEMENTADO no E4-3, 2026-12-11) | **Excluir um destaque que tem nota:** a nota some junto ou vira nota de página? O fluxo G3 não desenhou a exclusão de destaque. | Virar nota de página (`SET NULL`) e confirmar na interface: perder texto do gestor em silêncio é pior que sobrar uma nota. Precisa de desenho da Orochi. |
| 4 | **Restauração:** apagar o estado atual depois de restaurar com sucesso (combina com "Isso não pode ser desfeito"), ou guardar uma cópia `before-restore` por alguns dias (custa disco)? | Apagar **só depois** de o novo estado abrir e passar na verificação, depois de oferecer "Fazer backup antes". |
| 5 | **Formato do pacote**: ZIP único está bom? Em destino FAT32 (muito comum em pen drive), arquivo acima de 4 GB falha. | ZIP no MVP; avisar e recusar quando o destino for FAT32 e o pacote passar de 4 GB. Rever se D-03 indicar dezenas de GB (pasta de backup). |
| 6 | Guardar o **texto bruto** (`text_raw`) além do normalizado? Custa ~8 MB para a amostra (de ~15 para ~23 MB, cerca de +55% no banco) e dá reindexação barata e independente do PDF. | Guardar. É decisão técnica minha; informo por custo de disco. |
| 7 | "**3 de 7 neste livro**": 7 é número de **páginas** ou de **ocorrências**? O FTS5 dá páginas. | Contar páginas no MVP (ou acordar a contagem com Demeter), pois ocorrências na página dependem do PDF.js. |
| 8 | **Estados de erro de dados sem desenho no G3:** PDF ausente da pasta, PDF alterado (hash mudou), banco de versão mais nova, falha de migração, restauração que falhou, backup com arquivos ausentes. Pedir desenho à Orochi (é mudança de escopo de design, então passa por Shaka e gestor)? | Sim: telas mínimas de diálogo; sem isso, o app teria que improvisar mensagens. **ATUALIZADO (2026-12-14):** desenhado e implementado para os quatro casos (arquivo alterado, banco de versão mais nova, falha de migração, restauração que falhou). Ver ARCHITECTURE 9.2.1. |
| 9 | **D-03:** quantos livros e qual o maior PDF? Fecha o dimensionamento (4.7, 6.5). | Responder (ordem de grandeza basta). |
| 10 | Banco e backup **sem criptografia**. O conteúdo (livros, notas) fica em claro em disco e no pacote. Aceitável para o MVP? | Aceitar no MVP e dizer isso na interface do backup; cifrar (SQLCipher ou senha no pacote) exigiria dependência nova. |
| 11 | **Dapper** (dependência nova; licença a confirmar) ou **ADO puro**? | Dapper (seção 8); ADO puro é aceitável se o gestor preferir nenhuma dependência nova. |
| 12 | **Seleção que cruza páginas:** um destaque por página e limite de páginas por seleção (R4 da PoC-1)? | Um por página; limite de 2 a 3 páginas (decisão de produto/UX). |
| 13 | Quem gera as **capas** e onde ficam? | Cache regenerável em `%LOCALAPPDATA%\ALEXANDRIA\cache\covers`, fora do backup; geração por Hefesto/Demeter (não é minha). **RESOLVIDA (versão 1.1.0, aprovado em 2026-12-17):** cache em `%LOCALAPPDATA%\ALEXANDRIA\cache\covers`, fora do backup, teto de 200 MB; geração pelo comando `capa` do `Alexandria.Extractor`, com JPEG no Desktop, condicionada a spike de renderização. Ver seção 2.9 e DEC-058. |
| 14 | Backup com PDF **ausente** no disco: concluir com aviso ou recusar? | Concluir com aviso e listar no manifesto. |

### 10.2 Riscos

| # | Risco | Impacto | Mitigação |
|---|---|---|---|
| R1 | A busca e o índice foram dimensionados com PDFs **homogêneos** (16 romances nativos) e texto sintético para escala | Tamanho/tempo em escaneados, técnicos, colunas, notas de rodapé podem fugir da estimativa | D-03 e mais amostra antes do G5; repetir T19. |
| R2 | `foreign_keys` desligado numa conexão: a cascata não ocorre e o banco acumula órfãos em silêncio | Perda de integridade (RNF-004) | Abridor único de conexões; T8 verifica `PRAGMA foreign_keys`; `foreign_key_check` na verificação. |
| R3 | Pasta da biblioteca em OneDrive/Dropbox/rede | Corrupção ou bloqueio do banco em WAL | Padrão fora de `Documentos`; aviso no primeiro uso se o caminho for de nuvem/rede. |
| R4 | Escrita da indexação atrasando a gravação da interface | Interface travando ao salvar progresso | `BEGIN IMMEDIATE`, lotes de 50 a 100 páginas, debounce; medir no G5 (T13). |
| R5 | Qualidade da extração (cabeçalhos repetidos, letras espaçadas, capitulares, hifenização) polui ou perde achados | Busca com ruído ou falhas | Normalização versionada (`normalizer_version`) e `text_raw` para reaplicar sem reabrir PDFs (POC-2 A8.5). |
| R6 | Reindexação quando o extrator for atualizado (PDFium recebe correções com frequência) | Trabalho em segundo plano de horas em bibliotecas grandes | Fila em segundo plano, por livro, cancelável; versão do extrator por arquivo. |
| R7 | O SQLite empacotado no app pode ter opções de compilação diferentes das do meu teste (JSON, FTS5, `json_valid` no CHECK de `rects`) | A migração 0001 falharia **alto e cedo** (no primeiro uso), não em silêncio | Autoteste de inicialização (`SELECT json_valid('[]')`, criar tabela FTS5 temporária) e T1. Se o JSON faltar, a alternativa é tabela filha de retângulos. |
| R8 | `Microsoft.Data.Sqlite`: UUID em maiúsculas, `DateTime` com formato variável, `BeginTransaction` adiado | Violação dos CHECKs ou `database is locked` inesperado | Conversores únicos; `BEGIN IMMEDIATE` explícito; testes T7, T13. |
| R9 | Sincronização futura com "último a escrever vence" e relógios errados | Edição perdida em conflito | Decisão do protocolo no G2 de sync; registrar conflitos em vez de descartar (whitepaper §12.2). |
| R10 | Corrupção do arquivo do banco (disco, queda de energia, antivírus) | Perda de destaques e notas | `synchronous=FULL`, WAL, `quick_check` na inicialização, **backup** e cópia pré-migração. Nota: o texto dos livros pode ser reconstruído dos PDFs, mas destaques e notas **não**; é isso que o backup protege. |
| R11 | Texto removido (nota, livro) permanece em páginas livres do arquivo | Privacidade residual | Aceito no MVP; `VACUUM` ocasional compacta. `secure_delete` fica fora (custo e benefício baixos para app pessoal). |
| R12 | Restauração e backup em Windows: arquivos abertos, antivírus, destino FAT32, espaço duplicado | Falha no meio | Verificações antes, área de preparo, diário de recuperação, T16. |
| R13 | `Guid.CreateVersion7` indisponível no SDK final | Troca de gerador de ID | A interface do app gera o ID; o formato no banco é só o texto de 36 caracteres. |
| R14 | Gatilho `trg_*_touch` e `recursive_triggers` | Laço de gatilhos se a configuração mudar | Pragma explícito em todas as conexões; teste. |
| R15 | `VACUUM INTO` e o FTS `integrity-check` custam tempo e espaço em bancos muito grandes (milhões de páginas) | Backup mais longo | Proporcional ao tamanho; ver 6.5. |
| R16 | Pacote nativo do SQLite duplicado ou misturado no mesmo executável (a PoC-2 achou colisão de `pdfium.dll` entre pacotes) | Biblioteca errada carregada em silêncio | Um só pacote nativo do SQLite; conferir a versão em runtime e no teste. |

---

## 11. O que executei (rastro)

Tudo em `C:\Users\H\AppData\Local\Temp\claude\s\994600805150\scratchpad\dm\` (pasta temporária do sistema, **fora do projeto**; nenhum arquivo do projeto, de `poc/`, `livros/`, `design/` ou `memory/` foi tocado). Python 3.15.2, SQLite 3.53.4, com FTS5 e JSON. SSD NVMe. Sem instalar nada.

| Verificação | Resultado |
|---|---|
| Aplicar `0001_initial.sql` em banco novo em WAL | Criou 9 tabelas + FTS5; `user_version`, `application_id`; sem erro. |
| 19 verificações de restrição (CHECK, UNIQUE, FK, gatilhos de coerência) | Todas recusaram o que deviam; `Vol..1.pdf` aceito. |
| `updated_at` automático | Mudou no `UPDATE` sem o app informar. |
| `ON DELETE SET NULL` do destaque na nota; cascata do livro; gatilhos no filho; FTS `integrity-check` | Corretos; `foreign_key_check` e `integrity_check` limpos. |
| Consultas hostis (17 entradas) | Cruas dão erro; sanitizadas não; NUL exige remoção prévia. |
| Escala: 400 livros, 162.568 páginas | Seção 4.6. |
| Estante com 400 e com 10.000 livros | Seção 7.3. |
| `VACUUM INTO` x API de backup, em 785 MB | 1,8 s x 2,4 s; cópia preserva `user_version`/`application_id`, sai sem WAL. |
| Cópia só do `.db` de um banco WAL aberto | Perdeu dados (1 de 101 linhas). |
| `BEGIN` adiado x `BEGIN IMMEDIATE` com outro escritor | `database is locked` x sucesso. |
| Indexação concorrente com gravação de progresso e leitura | Seção 7.2. |
| Migração que falha no meio | Reverteu por completo (DDL transacional). |
| Reconstrução de tabela com FTS e gatilhos | 67 ms, sem violação. |
| Troca de tokenizador e `rebuild` | 24.916 páginas em 0,84 s. |
| Transação de troca de PDF | Destaques `needs_review`; texto e FTS limpos; nada perdido. |
| Reancoragem por citação com FTS | Achou a página mais próxima. |
| `fts5vocab` tipo `instance` | Contagem por página funciona (termo já normalizado). |
| SHA-256 e ZIP sem compressão em 500 MB sintéticos | 905, 1.295 e 776 MB/s. |

**Não executado:** qualquer código .NET; `Microsoft.Data.Sqlite`; Dapper; geração e leitura real do ZIP de backup com o app; restauração com troca de pasta; PDFs reais; HD mecânico; Windows 11; ARM. As afirmações sobre essas coisas estão marcadas **[A verificar no G5]** ou **[Estimativa]**.

---

## 12. Alinhamento com Hefesto (`ARCHITECTURE.md`)

`docs/ARCHITECTURE.md` não existia quando fechei este documento. **A conferir quando ele gravar:**

| Ponto | Minha proposta | Dono da decisão |
|---|---|---|
| Nomes de tabelas e colunas | `snake_case` em inglês, iguais às entidades do whitepaper §10 (`book`, `book_file`, `reading_progress`, `bookmark`, `highlight`, `note`, `document_page`). A PoC-2 usou nomes em português (`pagina_fts`, `livro_id`); os desta tabela substituem. | Newt e Hefesto |
| Tipos do domínio | IDs como `Guid` v7 convertidos para texto minúsculo; tempo como UTC com milissegundos (`DateTimeOffset` ou tipo próprio); enumerações em texto `snake_case` (`index_state`, `anchor_status`, `meta_source`) | Hefesto |
| Repositórios (operações que o banco precisa suportar) | Listar a Estante (termo, ordenação, página); obter livro + arquivo + progresso; inserir livro e arquivo na importação (transação); atualizar metadados; **prévia de remoção** (contagens) e remover (transação); salvar progresso (upsert); alternar marcador; inserir/atualizar/excluir destaque e nota; contagens e marcas do painel; gravar lote de páginas; trocar estado de indexação; buscar no livro (consulta 4.4) e contar; achar duplicata por hash; verificações de integridade; backup e restauração (serviço próprio, fora dos repositórios) | Hefesto define as interfaces; eu entrego o SQL |
| Normalização | Uma função única de normalização de busca de título/autor (NFD, sem marcas, minúsculas) e uma de normalização de texto para índice (a da PoC-2 + versão), ambas no núcleo, com `normalizer_version` | Hefesto (código) e Newt (versão e contrato) |
| `MontarConsulta` | Mantida no núcleo, com as regras da 4.3 e os testes T10 | Hefesto |
| Processo de extração | Se for processo separado, só devolve páginas; o banco é escrito pelo processo principal | Hefesto |
| Contrato dos destaques com o viewer | Convenção de coordenadas congelada por escrito (3.1) | Demeter, Hefesto e Newt (nenhum altera unilateralmente) |
| Abridor de conexões | Aplica `foreign_keys`, `busy_timeout`, `synchronous`, `recursive_triggers`; `BEGIN IMMEDIATE` para escrita | Hefesto e Newt |

---

**Status de aprovação G4 (dados):** pendente. Este documento é insumo de `docs/ARCHITECTURE.md` e do gate G4; não foi aprovado pelo gestor. Qualquer mudança de contrato aprovado passa por Shaka e pelo gestor.
