# Capa do livro: proposta de dados e cache (DEC-055, 1.1.0)

Autor: Newt · 2026-12-16 · **NÃO APROVADO.** Só proposta por escrito. Nenhum código, banco, `docs/DATA-MODEL.md`, `memory/` ou teste foi alterado. Mudança de modelo e do contrato do extrator precisa de Shaka e do gestor.

Escolha do gestor (entrada): miniatura da página 1, altura 168, largura 100 a 132; outra página via menu "Usar esta página como capa" (Leitor) e rádios Página 1 · Página N · Capa desenhada (Editar informações); cache em `%LOCALAPPDATA%\ALEXANDRIA\cache\covers`, fora do backup.

## 1. Fatos (conferidos em arquivo)

- O esquema tem uma migração só: `src/Alexandria.Infrastructure/Migracoes/0001_inicial.sql`. `book` está nas linhas 8-25 (sem nenhum campo de capa); `book_file` (31-...) guarda `sha256`, `page_count`, `rel_path`; `reading_progress` (75-82) é 1:1 com `book`, com `ON DELETE CASCADE`.
- Os scripts são recursos embutidos `Migracoes\*.sql` (`Alexandria.Infrastructure.csproj:22`), carregados por `ScriptsEmbutidos.cs:9-29`. A versão-alvo é a do último script (`MigradorDeBanco.cs:67`, `VersaoAlvo => _scripts[^1].Versao`). Um `0002_*.sql` novo leva o alvo a 2 sem outra mudança de código no migrador.
- Banco com versão maior que o alvo: o app recusa abrir (`MigradorDeBanco.cs:175-179`; DATA-MODEL.md:767).
- Cópia `VACUUM INTO` antes de migrar banco existente, em `dados\migracoes\pre-migration-v<de>-to-v<para>-<ts>.db`; se não copiar, não migra (DATA-MODEL.md:786-799; `MigradorDeBanco.cs:146`). Não há comando no app para restaurar essa cópia (ARCHITECTURE.md 9.8, item 12, linha 1674).
- O manifesto tem `formato`, `versaoApp`, `versaoEsquema`, `criadoEm`, `contagens`, `arquivos`, `ausentes`, `divergentes` (`ManifestoDoBackup.cs:24-33`). `versaoEsquema` vem do `user_version` do banco do snapshot (`CriarBackup.cs:167` e `:413`). A restauração confere que `user_version` do banco do pacote é igual ao `versaoEsquema` do manifesto (`ExameDoPacote.cs:219-222`).
- Backup de esquema mais novo que o do app é recusado (`LeitorDePacote.cs:95-101`, `BackupMaisNovo`). Backup de esquema mais antigo é migrado só na cópia de preparo (`PrepararRestauracao.cs:129`; ARCHITECTURE.md:921).
- O backup não leva cache de capas: DATA-MODEL.md:834 ("Não entram: -wal/-shm, cache de capas, logs, cópias pré-migração") e o backup só empacota o snapshot do banco e os PDFs de `book_file`. A pergunta 13 (DATA-MODEL.md:1131) diz: cache regenerável em `cache\covers`, fora do backup, geração por Hefesto/Demeter, "não é minha".
- Remoção do livro: `DELETE FROM book` com cascata (DATA-MODEL.md:238); a ordem prevista é banco primeiro, arquivo depois, "cache de capa por último (é regenerável)" (DATA-MODEL.md:243).
- Hash alterado: hoje o fluxo de DATA-MODEL 3.4 (linhas 521-540, "Aceitar o arquivo novo") reescreve `book_file` (`sha256`, `page_count`, índice) e não toca em `book`. A conferência é por tamanho/data e, se preciso, SHA-256 (DATA-MODEL.md:227-228). O estado "arquivo alterado" já existe na Estante (selo "PDF alterado", CAPA-DO-LIVRO.md:54).
- `PastasDoAplicativo.cs` (linhas 33-58) não tem pasta de cache. `Raiz`, `Dados`, `Logs`, `Temporaria`, `Avisos` existem; `cache\` não. O cache fica fora de `dados\`, então já fica fora do backup e da área de restauração.
- O extrator é um processo por operação, NDJSON v1 por stdin/stdout, comandos `inspecionar`, `extrair`, `cancelar` (`ProtocoloDoExtrator.cs:37-42`). Limite de linha 64 KiB, e 1 MiB só na linha `pagina` (`:19`, `:26`). O caminho do PDF vai por stdin (`:10-11`). O Extractor referencia só `PDFiumCore` e `bblanchon.PDFium.Win32`, em `net10.0` sem WPF (`Alexandria.Extractor.csproj:5,16-17`). O Desktop é `net10.0-windows` com `UseWPF` (`Alexandria.Desktop.csproj:4-5`).
- Não há nenhum uso de renderização PDFium (`FPDF_RenderPage*`/bitmap) em `src/` (busca sem resultado fora de `obj`).
- A miniatura de 336 px de altura em JPEG q85 pesa 10 a 32 KB; 16 livros = 0,35 MB (CAPA-DO-LIVRO.md:20).

## 2. Proposta

### 2.1 Dado da escolha (pergunta 1)

Duas colunas em `book` (a lista da Estante já lê `book`; sem JOIN novo):

```sql
-- 0002_capa_do_livro.sql (proposta; sem down: reverter = restaurar a cópia pré-migração)
ALTER TABLE book ADD COLUMN cover_mode TEXT NOT NULL DEFAULT 'first'
    CHECK (cover_mode IN ('first', 'page', 'drawn'));
ALTER TABLE book ADD COLUMN cover_page INTEGER
    CHECK (cover_page IS NULL OR cover_page >= 1);
-- coerência: 'page' exige cover_page; os outros exigem NULL (CHECK de tabela não cabe em ADD COLUMN;
-- garantir no repositório e, se o gestor quiser, via gatilho BEFORE INSERT/UPDATE)
```

- `first` = Página 1 (padrão, todos os livros existentes). `page` = Página N em `cover_page`. `drawn` = Capa desenhada.
- Alternativa: tabela esparsa `book_cover(book_id PK, mode, page)` no padrão de `reading_progress`. Não recomendo: pede LEFT JOIN na lista e mais um repositório, e o ganho (nenhum ALTER) não existe, porque o ALTER ADD COLUMN com DEFAULT constante é instantâneo no SQLite (sem reescrever a tabela).
- Não guardar o hash do arquivo na escolha: a chave do cache já o carrega (2.3).
- Não alterar `book.updated_at` ao escolher a capa, para não reordenar nada que ordene por atualização. Isto precisa de confirmação do Hefesto (não conferi quem usa `updated_at`).

### 2.2 Compatibilidade e backup (pergunta 1, restante)

| Cenário | Resultado esperado (pelos fatos acima) |
|---|---|
| App 1.1.0 abre o banco da 1.0.0 | Migra 1 para 2 com cópia `pre-migration-v1-to-v2-<ts>.db`. Todos os livros ficam `first`. |
| Restaurar backup 1.0.0 (`versaoEsquema` 1) no app 1.1.0 | Aceito; migrado na área de preparo (`PrepararRestauracao.cs:129`). Livros `first`. Cache continua válido (chave por hash). |
| Restaurar backup 1.1.0 (`versaoEsquema` 2) no app 1.0.0 | **Recusado** com `BackupMaisNovo` (`LeitorDePacote.cs:95`). Comportamento já aprovado, não é regressão. A 1.0.0 também recusa abrir o banco migrado (DATA-MODEL.md:767). |
| Voltar da 1.1.0 para a 1.0.0 | Só restaurando a cópia pré-migração à mão (ARCHITECTURE.md 9.8 item 12). Dizer isto na nota de versão. |

- `manifesto.json`: nenhum campo novo. `versaoEsquema` passa a 2 sozinho (`CriarBackup.cs:413`); `formato` fica em 1; `contagens` não muda; o cache não aparece em `arquivos`. Em consequência, **`ExameDoPacote.cs:219` e o resto da restauração não mudam**.
- A escolha da capa vai no banco, portanto entra no backup e volta na restauração. Só a imagem é cache.
- Impacto em `VerificadorDeBanco` e nos testes de migração (T1, T6, N-1): a versão esperada muda de 1 para 2. Não li esses testes (ver seção 5).

### 2.3 PDF alterado, página inexistente, remoção (pergunta 2)

- **PDF alterado (hash muda), aceitando o arquivo novo:** a escolha é por número de página, então ela **permanece** se `cover_page <= novo page_count`. Se a página deixou de existir, tratar como `first` **em leitura** (sem apagar a escolha, para que voltar o arquivo antigo restaure). Quando o gestor aceita o arquivo novo (DATA-MODEL 3.4), a mesma transação pode normalizar: `UPDATE book SET cover_mode='first', cover_page=NULL WHERE id=:book AND cover_mode='page' AND cover_page > :paginas`. Cabe ao Hefesto dizer onde esse fluxo roda no código (não localizei a implementação).
- **Enquanto o aviso "PDF alterado" está ativo e o gestor não aceitou:** a miniatura em cache continua (CAPA-DO-LIVRO.md estado 10); não gerar capa nova de um arquivo que o app ainda não aceitou.
- **PDF ausente:** com cache, a imagem fica; sem cache, capa desenhada (estados 11-12 do CAPA-DO-LIVRO.md). A geração precisa do PDF, então sem PDF não há como gerar.
- **Livro removido:** as duas colunas somem com a linha (cascata, DATA-MODEL.md:238). Nada a fazer no banco. Arquivo de cache: apagar depois da transação (DATA-MODEL.md:243) **só se nenhum outro `book_file` tem o mesmo `sha256`** (o mesmo PDF reimportado cria outro livro com o mesmo hash). Mais simples e robusto: não apagar na remoção e fazer uma varredura de órfãos na partida (ver 2.4).

### 2.4 Cache (pergunta 3)

- **Pasta:** `<Raiz>\cache\covers\` (nova propriedade `PastasDoAplicativo.CacheDeCapas`, criada sob demanda como `Avisos`; fora de `GarantirCriadas`). Fora de `dados\`, logo fora do backup e fora da área de restauração.
- **Chave do arquivo:** `<sha256>-p<página>-h<altura>.jpg`, por exemplo `…64hex…-p1-h336.jpg`. Pelo hash e não por `book_id`: sobrevive a restaurar backup, mover biblioteca e reimportar; dois livros iguais compartilham a imagem. Sem nome de livro nem caminho do usuário no nome (privacidade, logs).
- **Escala:** gerar uma altura só, 336 px (2x de 168), como na amostra. Largura sai da razão da página; a Estante clampa 100 a 132 e recorta/apoia. Se o gestor quiser telas 150%/200%, gerar `h504` sob demanda; a chave já suporta. Versão do gerador: prefixo de pasta `v1\` (ou campo no nome) para invalidar tudo se mudar o algoritmo (render, encoder, qualidade).
- **Escrita atômica:** gravar `.tmp` na mesma pasta e `File.Move` com sobrescrita; nunca ler `.tmp`. Arquivo corrompido ou zerado lido = tratar como ausente e regenerar.
- **Invalidação:** (a) hash mudou: a chave muda, o arquivo antigo vira órfão; (b) escolha de página mudou: chave nova, a antiga fica até a varredura; (c) mudou o gerador: pasta `v1` para `v2`. Não há invalidação por tempo.
- **Limite e varredura:** na partida, em segundo plano e com baixa prioridade, apagar entradas cujo `sha256` não está em `book_file` ou cuja página não é a escolha atual nem a 1. Cabo de segurança: teto de 200 MB (proposta; por extrapolação 100 livros ≈ 2 MB, então o teto só protege contra bug), apagando as mais antigas por último acesso. O teto é número meu, sem medição além da amostra.
- **Depois de restaurar backup:** o cache não vem no pacote. Em uma máquina nova a pasta está vazia: a Estante mostra a capa desenhada e gera as miniaturas em segundo plano, uma por vez, com o fade de 200 ms do CAPA-DO-LIVRO.md. Na mesma máquina o cache continua válido (chave por hash). Nada a fazer na restauração; **não** tocar em `cache\` no fluxo de restauração.
- **Concorrência:** geração por chave deve ser única (se a Estante pedir a mesma capa duas vezes, uma só gera; a outra espera o arquivo). Trava por chave em memória no app basta; segundo processo do app não existe (`IPosseDaInstancia`).

### 2.5 Quem gera (pergunta 4; só proposta de contrato)

- **Recomendação (hipótese):** o `Alexandria.Extractor`, por isso mesmo que o PDFium já roda fora do processo por segurança (ARCHITECTURE.md R-05, linha 1375; 4.3). Renderizar PDF hostil dentro do app derrubaria o app em caso de queda do PDFium. O app não deve carregar o PDFium.
- Comando novo no protocolo (versão do protocolo continua 1; é comando aditivo):
  - Entrada: `{"v":1,"cmd":"capa","pdf":"<caminho>","pagina":N,"altura":336,"saida":"<arquivo .raw/.bmp temporário em temp\\>"}`.
  - Saída: `inspecao`? não necessária; `{"t":"capa","largura":W,"altura":H,"formato":"bgra"}` e `fim`; ou `erro` com código fixo (`pagina_inexistente`, `render_falhou`, `limite_excedido`), sempre sem texto do livro nem caminho, como nos outros comandos.
  - O extrator **escreve o bitmap em arquivo** (ou o app passa o caminho temporário por stdin) em vez de mandar pixels pelo pipe: uma capa de 336×475 BGRA são ~640 KB, acima do limite de 64 KiB por linha (`ProtocoloDoExtrator.cs:19`), e o canal é de texto.
  - Processo por capa, com tempo-limite e `Job Object` como a extração; falha ou tempo esgotado = capa desenhada, sem aviso (CAPA-DO-LIVRO.md estado 5).
- **Codificar JPEG no Desktop**, não no Extractor: o Extractor é `net10.0` puro, sem WPF; o Desktop tem `JpegBitmapEncoder`/`BitmapSource` do WPF. Ele lê o `.raw`, codifica (q85), grava o `.jpg` do cache e apaga o temporário.
- **Dependência nova (ARCHITECTURE 7(d))? Em princípio, NÃO.** `PDFiumCore` e o binário bblanchon já estão na lista (itens 4 e 5, linhas 1104-1105); a renderização é função do mesmo wrapper (hipótese: `FPDF_RenderPageBitmap`, não vi uso no código nem chequei que o binding da versão 157.0.8100 a expõe). O JPEG sai do WPF (já referenciado). Se na prática o PDFiumCore não expuser render, ou se o gestor quiser gerar no Extractor sem WPF, aí **exigiria** um encoder (SkiaSharp, ImageSharp ou `System.Drawing.Common`) = dependência nova com aprovação. Alternativa sem dependência: o Extractor grava BMP escrito à mão (cabeçalho de 54 bytes) e o Desktop converte.
- **Alternativa descartada:** renderizar no PDF.js do WebView2 (como foi feito para as amostras do protótipo). Funciona, mas amarra a geração à janela do Leitor, não roda em segundo plano sem WebView2 vivo e põe imagem em base64 pela ponte. É opção se o PDFium não renderizar bem; não recomendo como padrão.
- Na importação: gerar a página 1 no fim da indexação (já há fila em segundo plano, ARCHITECTURE 4.7); livros existentes geram na primeira exibição da Estante. Ordem e prioridade são do Hefesto.

### 2.6 Escolher a página no Leitor (contrato com o banco)

`UPDATE book SET cover_mode='page', cover_page=:n WHERE id=:id` (n entre 1 e `page_count`, validado no caso de uso, não só no CHECK). Escolher a página 1 pelo menu do Leitor equivale a `first` (normalizar para `first`/`NULL` para não ter dois estados iguais). "Capa desenhada" é `drawn` com `cover_page` NULL; escolher outra página depois substitui. Uma operação atômica por livro; invalida o item da Estante e dispara a geração da chave nova.

## 3. Hipóteses (não conferidas)

1. O PDFiumCore 157.0.8100 expõe renderização para bitmap sem biblioteca extra. Precisa de um spike pequeno (uma página, 336 px) antes de aprovar o contrato.
2. `ALTER TABLE ... ADD COLUMN` com `CHECK` e `NOT NULL DEFAULT` constante é aceito pelo SQLite embutido e instantâneo (regra geral do SQLite; **não executei**, nem sei qual versão o `Microsoft.Data.Sqlite` carrega aqui; DATA-MODEL.md:1108 cita 3.53.4, não conferi no binário).
3. O migrador roda cada script em transação com `foreign_keys` coerente com ALTER (não li o corpo do `MigradorDeBanco`, só `VersaoAlvo` e a recusa de versão maior).
4. Nada que lê `book` por `SELECT *`/`MatchNamesWithUnderscores` quebra com colunas novas (não revisei o mapeamento Dapper de `ConsultasDeLivros`/`RepositorioDeLivros`).
5. 100 livros ≈ 2 MB de cache e o teto de 200 MB é folgado (extrapolação de 16 amostras, página 1 só).
6. O tempo de gerar uma capa em processo separado é pequeno (não medi; o custo é o de abrir o PDF e renderizar uma página, mais o início do processo).

## 4. Decisões que dependem do gestor (via Shaka)

1. **Aprovar a migração 0002** (duas colunas em `book`, esquema 2) e a consequência: backup 1.1.0 não restaura na 1.0.0.
2. **Comportamento ao aceitar um arquivo novo com a página escolhida:** manter a escolha se a página existir (recomendado) ou sempre voltar para a página 1.
3. **Teto do cache** (200 MB proposto) e se há escala extra para telas 150%/200%.
4. **Contrato do extrator:** aprovar o comando `capa` (aditivo, protocolo v1) e a geração JPEG no Desktop. Se o spike falhar, decidir entre dependência nova (qual) e PDF.js.
5. Registrar em `docs/DATA-MODEL.md` (esquema 2, pergunta 13 resolvida) e DEC-055: **Ulisses**, depois da aprovação. Não escrevi lá.

## 5. Riscos e testes necessários

Riscos:
- **R1** Esquema 2 recusado pela 1.0.0 (por desenho). Mitigar com nota de versão e a cópia pré-migração.
- **R2** Capa de PDF hostil derrubar o renderizador: contido pelo processo separado, tempo-limite e Job Object; falha vira capa desenhada.
- **R3** Cache com arquivo corrompido ou parcial: escrita atômica e leitura que tolera falha.
- **R4** Escolha apontando para página que não existe mais: tratada em leitura.
- **R5** Memória no WPF: decodificar com `DecodePixelHeight` (CAPA-DO-LIVRO.md hipótese 2; pesa no R-07).
- **R6** Cache órfão crescendo: varredura na partida + teto.
- **R7** Disco cheio ao gravar a miniatura: a Estante não pode falhar (capa desenhada).

Testes (a escrever só depois de aprovação):
- Migração: banco novo chega a 2; banco com dados de esquema 1 migra sem perder linhas, todos `first`; falha no meio deixa o banco em 1 (padrão T1/T5/N-1); `user_version` 3 recusado.
- Backup/restauração: backup 1.0.0 restaura no 1.1.0 (migra na cópia); backup 1.1.0 preserva `cover_mode`/`cover_page` no round trip (T15); backup com esquema 3 recusado; manifesto sem campo novo continua válido; `cache\` nunca no pacote.
- Repositório: escolher página, voltar a `first`, `drawn`; página > `page_count` rejeitada; remoção de livro apaga as colunas; "aceitar arquivo novo" com página inexistente.
- Cache: chave por hash+página+altura; dois livros com o mesmo hash; escrita atômica sob queda simulada; arquivo corrompido regenera; varredura de órfãos; teto; restaurar em pasta de cache vazia regenera sem erro.
- Extrator: comando `capa` com página 1, N, N+1 (erro fixo), PDF corrompido, PDF protegido, tempo-limite; saída sem caminho nem texto do livro; processo morre com o app.
- Estante: carregando = capa desenhada; trocar sem animação do cache e com fade ao gerar; PDF ausente com e sem cache.

## 6. O que NÃO conferi

- Corpo do `MigradorDeBanco` (execução do script, `foreign_keys`), `VerificadorDeBanco`, `ConsultasDeLivros`/`RepositorioDeLivros` (mapeamento de colunas e uso de `updated_at`) e os testes existentes.
- Onde o fluxo "aceitar o arquivo novo" (DATA-MODEL 3.4) está implementado no código, e se ele existe como tela hoje.
- Que o PDFiumCore fixado expõe renderização e que a imagem sai correta (nada compilado ou executado).
- Que o SQLite embutido aceita o ALTER proposto (nada executado).
- Medidas de tempo, memória e tamanho além das amostras de CAPA-DO-LIVRO.md (que são da Orochi, não repeti).
- `docs/ARCHITECTURE.md` 2.6 e 4.3 li por trechos (grep), não inteiros; `PrepararRestauracao`/`LeitorDePacote` li só as linhas citadas.
- Nenhum arquivo além deste foi criado ou alterado.
