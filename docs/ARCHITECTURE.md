# ALEXANDRIA: arquitetura técnica (G4)

**Autor:** Hefesto (engenharia). **Coordenação de dados:** Newt (`docs/DATA-MODEL.md`). **Data:** 2026-12-07. **Status:** rascunho para o G4, aguardando aprovação do gestor. Nenhum código do produto foi escrito, nenhum projeto .NET foi criado, nada foi instalado.
**Entrada:** `CLAUDE.md`, `memory/*` (DEC-001 a DEC-014), `docs/REQUIREMENTS.md`, `docs/PLANNING.md`, `docs/POC-1-RELATORIO.md` e `docs/POC-2-RELATORIO.md` (com os adendos da amostra real D-05), `design/alexandria/FLUXO.md`, `design/identidade/receitas.md`, e o protótipo `design/alexandria/prototipo.html` (só para conferir o que a tela mostra).

## Resumo para decisão do gestor

Legenda de **Quando**: **Agora** = precisa de resposta no G4, porque muda o contrato, o esquema do banco ou o desenho; **G5** = pode ser decidido durante a implementação, antes do incremento indicado. Detalhes e alternativas na seção 7. Nada aqui foi aprovado.

| # | Decisão | Recomendação | Impacto se mudar | Quando |
|---|---|---|---|---|
| a | Extração de texto | PDFiumCore **[157.0.8100]** + binário bblanchon fixados; PdfPig layout como plano B. Docnet.Core não | Segurança do parser e licenças a redistribuir; isolado atrás de `IExtratorTexto` | **Agora** (aprova a dependência) |
| b | TargetFramework | `net10.0-windows` (LTS) com spike de build no E1-1; fallback `net11.0-windows`. Suporte termina na mesma data (14/11/2028) | Texto do whitepaper; sem retrabalho (PoCs descartáveis) | **Agora** (pode aprovar "net10 com fallback") |
| c | Acesso a dados | Microsoft.Data.Sqlite + Dapper, sem EF Core (Newt concorda) | Uma dependência a mais; ADO puro é a alternativa sem dependência | **Agora** |
| d | Lista de dependências | 12 de produção e 4 de teste (7d) | Cada pacote exige aval | **Agora** |
| e | Distribuição | Pasta autocontida x64, instalador por usuário, WebView2 Evergreen | Só empacotamento | G5 (antes do E7) |
| f | ARM64 | Não suportar no MVP | Matriz de testes e binário | **Agora** (um "sim" basta) |
| g | Local dos dados | `%LocalAppData%\ALEXANDRIA\` (`dados\` = banco + PDFs). Fora do OneDrive | Caminhos relativos permitem mudar depois | **Agora** (entra na migração 1) |
| h | Seleção longa entre páginas | A: no máximo 2 páginas, sem perda silenciosa | Comportamento visível ao usuário | G5 (antes do E4) |
| i | Gaveta do painel (< 1180 px) | A gaveta empurra a página em vez de cobri-la; spike E3-S1 mede | Muda o desenho G3 (parecer de Orochi) | G5 (E3-S1) |
| j | Normalização do índice | Sem colar letras espaçadas e sem filtro de cabeçalhos no MVP (os dois juntos, depois) | Título de capítulo em caixa alta espaçada não é achado | G5 (antes do E5) |
| D1 | Remoção do livro e da nota do destaque | Física com cascata; excluir destaque com nota **mantém a nota** como nota de página (`SET NULL`), com confirmação | Esquema (migração 1) e uma tela de confirmação | **Agora** (divergência, 7(k)) |
| D2 | PDF "só da biblioteca" fica órfão na pasta | Aceitar; o app não apaga sozinho | Disco; limpeza manual | **Agora** (já é o fluxo aprovado) |
| D3 | Backup com PDF ausente no disco | Conclui com aviso e lista no manifesto | Comportamento do backup | G5 (antes do E6) |
| D4 | `dados.anterior` após restaurar | Apagar só depois de abrir e verificar o novo; sem "desfazer" | Disco e promessa de desfazer | G5 (antes do E6) |
| D5 | Limiar de "texto parcial" | 50% das páginas sem texto (ou qualquer página com falha) | Quando o aviso aparece; calibrável | G5 (antes do E5) |
| D6 | `application_id` e `user_version` | `0x414C4558` ("ALEX") e versão do esquema | Identifica o arquivo; recusa banco alheio ou mais novo | **Agora** (entra na migração 1; baixo risco) |
| D7 | Guardar o texto bruto (`text_raw`) | Coluna existe e fica **nula** no MVP; reextrair para reindexar | +55% no banco e no backup se ativado | **Agora** (divergência, 7(k)) |

Perguntas sem decisão técnica (D-03, ampliar a amostra, busca por prefixo, "3 de 7" páginas ou ocorrências etc.): seção 9.3.

---

## 0. Como ler este documento

Cada afirmação carrega um rótulo:

| Rótulo | Significado |
|---|---|
| **[VERIFICADO]** | Li a fonte oficial ou o arquivo nesta sessão (2026-12-07). A fonte vem citada. |
| **[MEDIDO]** | Número saído das PoCs (execução registrada nos relatórios). |
| **[RECOMENDAÇÃO]** | Julgamento de engenharia, sem medição. |
| **[HIPÓTESE]** | Precisa de teste antes de virar fato. Vem com o teste que a confirma. |
| **[NÃO VERIFICADO]** | Não consegui confirmar. Não deve ser tratado como fato. |

Aviso sobre fontes da web: as páginas foram lidas por uma ferramenta que devolve resumo automático da página. Onde a decisão depende do texto literal (licenças a redistribuir), o texto literal deve ser relido no G5 antes do primeiro instalador.

### 0.1 Coordenação com Newt (reconciliado em 2026-12-07 com `docs/DATA-MODEL.md`)

- **Hefesto define:** interfaces de repositório e de índice (seção 2), fluxos (seções 4 e 5), forma das entidades de domínio, o que deve ser atômico.
- **Newt define:** tabelas, colunas, índices, SQL, FTS5, migrações, PRAGMAs, técnica de snapshot. Fonte da verdade para nomes: `DATA-MODEL.md`.
- **Reconciliação feita:** nomes de tabelas, estados de indexação, PRAGMAs, backup por `VACUUM INTO`, migrações, Dapper e as pastas estão alinhados (2.0, 2.7, 5.3, 5.4, 7(c)). **Duas divergências ficam abertas** para o gestor, com as duas posições: `text_raw` e o destino da nota ao excluir um destaque (7(k), D1 e D7).

---

## 1. Visão em camadas

### 1.1 Projetos da solução

Raiz de código (a criar só no G5): `src/` e `tests/`. Namespace raiz `Alexandria` (DEC-011).

```
ALEXANDRIA.sln
global.json                      fixa o SDK (ver 7b)
Directory.Build.props            TFM, nullable, analisadores, versão central
Directory.Packages.props         versões centralizadas dos pacotes (7d)
src/
  Alexandria.Domain/             entidades, valores, regras puras. Sem pacotes.
  Alexandria.Application/        casos de uso, portas (interfaces), DTOs, resultados.
  Alexandria.Infrastructure/     SQLite, arquivos, PDFium/PdfPig, backup, logs, relógio.
  Alexandria.Extractor/          exe de console: hospeda a extração fora do processo do app (4.3).
  Alexandria.Desktop/            WPF: Views, ViewModels, ponte do viewer, composição (DI).
    Viewer/                      HTML/JS/CSS e PDF.js empacotados (3.3).
tests/
  Alexandria.Domain.Tests/
  Alexandria.Application.Tests/
  Alexandria.Infrastructure.Tests/   integração com SQLite e PDFs reais/sintéticos.
  Alexandria.Desktop.Tests/          ViewModels, ponte, regressão do viewer (WebView2 real).
  fixtures/                      PDFs sintéticos pequenos (8.4) e dados esperados.
tools/
  update-pdfjs.ps1               (futuro) vendoriza o pdfjs-dist e grava os hashes.
```

O PLANNING.md previa "Domain, Application, Infrastructure, Desktop e três projetos de teste". Dois ajustes **[RECOMENDAÇÃO]**:

1. **Alexandria.Extractor** entra porque a extração roda em processo separado (4.3).
2. Os testes viram **quatro** projetos (o quarto cobre o Desktop e o viewer), porque o viewer exige WebView2 real e sessão interativa, o que não se mistura com os testes rápidos.

### 1.2 Regras de dependência

```
Domain          -> (nada)
Application     -> Domain  (+ Microsoft.Extensions.Logging.Abstractions)
Infrastructure  -> Application, Domain
Extractor       -> Infrastructure (somente a parte de extração), Application (DTOs)
Desktop         -> Application, Domain; Infrastructure SOMENTE na raiz de composição (pasta Composicao/)
Tests           -> o projeto que testam (+ Domain/Application quando precisam de tipos)
```

- Domain não conhece SQLite, WPF, PDF, arquivos nem relógio. Application não conhece SQLite, WPF nem PDFium: só portas.
- ViewModels e Views não referenciam tipos de `Alexandria.Infrastructure`. A única exceção é `Desktop/Composicao/`, que monta o contêiner de DI.
- **Ponte do viewer** (mensagens com o WebView2) vive no Desktop; o contrato das mensagens (DTOs) fica em `Desktop/Viewer/Protocolo/` e não vaza para Application. Application recebe só tipos de domínio (`RetanguloNormalizado`, `Pagina`).
- ViewModels não usam tipos WPF (`Window`, `MessageBox`, `Dispatcher`). Falam com a UI por interfaces do Desktop (`IDialogos`, `IJanelaDoLeitor`, `IShell`) para serem testáveis sem janela.
- Exceções são para defeitos; falhas esperadas (PDF protegido, duplicata, disco cheio) voltam como `Resultado<T>` com um código de erro tipado. Isso mantém as mensagens do RF-027 num só lugar.
- **Teste de arquitetura** (reflexão sobre as referências dos assemblies, sem pacote novo) falha o build se uma regra acima for quebrada (8.1).

### 1.3 O que NÃO criar agora

| Item | Motivo |
|---|---|
| `Alexandria.Contracts` | O whitepaper e o PLANNING dizem para só criar quando houver segundo consumidor (Android, API). Hoje há um só cliente. Criar agora é abstração prematura. |
| `Alexandria.Mobile` / MAUI | DEC-001: Android fora do MVP. |
| Repositório genérico `IRepository<T>`, mediador (MediatR), CQRS formal, barramento de eventos | O modelo tem cerca de 7 tabelas. Casos de uso são classes pequenas chamadas pelos ViewModels. |
| Plugins, "módulo de IA", provedores | DEC-001: IA, Obsidian e sync ficam fora. O modelo prevê IDs estáveis (GUID) e reindexação, nada além. |
| Tema alternativo (Rota B) | DEC-010/DEC-013: fora do MVP. As cores ficam em `ResourceDictionary` único para não travar o futuro, sem mecanismo de troca. |
| Coleções/tags | DEC-001: o modelo de dados as prevê (Newt), o código não as implementa. |
| Projeto de UI para Windows ARM64 | 7(f). |

---

## 2. Módulos de negócio do MVP

Seis módulos. Cada um é uma pasta dentro de Application (casos de uso) e dos demais projetos. Assinaturas abaixo são **contratos em texto** (C#-like), não código final.

### 2.0 Tipos de domínio compartilhados

```csharp
// Alexandria.Domain
readonly record struct LivroId(Guid Valor);                 // Guid.CreateVersion7(): ordenável no tempo
readonly record struct HashSha256(string Hex);              // 64 caracteres hex minúsculos
readonly record struct NumeroPagina(int Valor);             // 1..N, índice FÍSICO do PDF (não o rótulo impresso)
readonly record struct RetanguloNormalizado(double X0, double Y0, double X1, double Y1);
    // [0,1], origem no canto superior esquerdo da caixa visível (CropBox ∩ MediaBox), SEM rotação (3.4)

enum SituacaoTexto { NaoIndexado, Ok, Parcial, SemCamadaDeTexto, ExtracaoFalhou }

class Livro {
  LivroId Id; string Titulo; string? Autor; string? Editora; int? Ano; string? Descricao;
  string ArquivoRelativo;          // relativo à pasta de dados (5.1), nunca absoluto
  string NomeOriginal; long TamanhoBytes; HashSha256 Hash; int TotalPaginas;
  SituacaoTexto SituacaoTexto; int VersaoIndice;
  DateTimeOffset ImportadoEm; DateTimeOffset? UltimaLeituraEm;
}
class PosicaoLeitura { LivroId LivroId; NumeroPagina Pagina; double FracaoDaPagina; ModoZoom Zoom; DateTimeOffset AtualizadaEm; }
class Marcador { Guid Id; LivroId LivroId; NumeroPagina Pagina; DateTimeOffset CriadoEm; }     // único por (livro, página)
class Destaque  { Guid Id; LivroId LivroId; NumeroPagina Pagina; IReadOnlyList<RetanguloNormalizado> Retangulos;
                  string Citacao; /* informativa (POC-1 R5) */ int VersaoGeometria; DateTimeOffset CriadoEm; }
class Anotacao  { Guid Id; LivroId LivroId; NumeroPagina Pagina; Guid? DestaqueId; string Texto;
                  DateTimeOffset CriadoEm, AtualizadaEm; }  // nota de página (DestaqueId nulo) ou nota de destaque
```

**Correspondência com o esquema de Newt (`DATA-MODEL.md`, nomes em inglês `snake_case`):** `Livro` é persistido em **duas** tabelas, `book` (catálogo) e `book_file` (PDF gerenciado: `rel_path`, `sha256`, `size_bytes`, `file_mtime_utc`, `page_count`, estado de indexação). `PosicaoLeitura` = `reading_progress`; `Marcador` = `bookmark`; `Destaque` = `highlight` (além dos campos acima: cor, prefixo e sufixo da citação, `anchor_file_hash` e `anchor_status` ok/reanchored/needs_review/lost); `Anotacao` = `note` (`highlight_id` opcional, no máximo uma nota por destaque); texto por página = `document_page` (+ rótulo impresso opcional e `text_raw` nulo) com o índice virtual `document_page_fts`. O repositório mapeia `Livro` para `book` + `book_file`; os nomes em português ficam só no código.

**Estado do texto, mapeamento:** `SituacaoTexto.NaoIndexado` = `not_started` (`running` só existiria com gravação em lotes: a indexação por livro é uma transação só, então o app **não usa** `running`, mas o esquema o aceita; na inicialização `running` e `not_started` voltam a ser reindexados); `Ok` = `completed`; `Parcial` = `partial` (+ `page_errors`); `SemCamadaDeTexto` = `no_text`; `ExtracaoFalhou` = `error` com `index_error_code` (`extractor_crash`, `unexpected` etc.). Contagens `pages_with_text` e `pages_failed`, `extractor`/`extractor_version` e `normalizer_version` alimentam `VersaoIndice` (4.7).

Decisões embutidas **[RECOMENDAÇÃO]**:

- `Pagina` é sempre o índice 1-based do PDF (critério de aceite 4; o PoC-1 provou que o rótulo impresso diverge: página 116 do PDF impressa como "113").
- `VersaoGeometria` permite trocar retângulos por quadriláteros (texto inclinado, 3.7) sem migrar tabela: a geometria vai como JSON versionado na coluna de retângulos do `highlight` (Newt).
- Relógio: usar **`TimeProvider`** da BCL em vez de criar `IRelogio`. É a mesma ideia, já existe, e o fake de teste é uma subclasse de 5 linhas. Se o time preferir uma porta explícita, `IRelogio { DateTimeOffset AgoraUtc { get; } }` é trivial; a escolha não afeta mais nada.

### 2.1 Catálogo e importação

**Responsabilidade:** entrada de PDFs (RF-001), metadados (RF-002, RF-003), listagem, ordenação e busca por título/autor (RF-004), remoção (RF-026), classificação de PDFs problemáticos na entrada (RF-027).

**Casos de uso (Application/Catalogo):**

```csharp
interface IImportarLivros {
  Task<ResumoImportacao> ExecutarAsync(IReadOnlyList<string> caminhos, IResolvedorDeDuplicata duplicatas,
                                        IProgress<ProgressoImportacao> progresso, CancellationToken ct);
}
interface IListarLivros     { Task<IReadOnlyList<LivroResumo>> ExecutarAsync(ConsultaLivros consulta, CancellationToken ct); }
   // ConsultaLivros: texto (título/autor, sem acento nem caixa), Ordenacao, "continuar" (último lido)
interface IObterLivro       { Task<Livro?> ExecutarAsync(LivroId id, CancellationToken ct); }
interface IEditarMetadados  { Task<Resultado<Livro>> ExecutarAsync(LivroId id, MetadadosEditaveis novos, CancellationToken ct); }
interface IRemoverLivro     { Task<Resultado<RelatorioRemocao>> ExecutarAsync(LivroId id, ModoRemocao modo, CancellationToken ct); }
   // ModoRemocao: SoDaBiblioteca | ApagarTambemOPdf. Relatório: N destaques, N notas apagados; PDF enviado à Lixeira?
interface IPrevisaoRemocao  { Task<ContagemRemocao> ExecutarAsync(LivroId id, CancellationToken ct); } // "3 destaques e 1 nota"

interface IResolvedorDeDuplicata {          // implementado pelo Desktop (diálogo "já está na biblioteca")
  Task<DecisaoDuplicata> ResolverAsync(LivroResumo existente, string novoCaminho, int restantesNoLote, CancellationToken ct);
}
// DecisaoDuplicata: Pular | ImportarOutraCopia, + "aplicar ao resto do lote" (DEC-003, tela estante-duplicata)
```

**Portas usadas:** `IUnidadeDeTrabalho` (2.7), `IArmazenamentoArquivos` (2.7), `IExtratorTexto` (2.4), `TimeProvider`.

**Regra de remoção:** no modo `SoDaBiblioteca` o PDF **permanece** na pasta (a tela diz "O PDF continua na pasta da biblioteca"); no modo `ApagarTambemOPdf` vai para a **Lixeira do Windows** ("O PDF foi para a Lixeira do Windows"; sem desfazer, DEC-013). Destaques, notas, marcadores, posição e índice do livro saem sempre, na mesma transação (cascata, Newt).

### 2.2 Leitura

**Responsabilidade:** abrir o livro com tudo que o leitor precisa do banco, salvar posição (RF-007), marcadores (RF-008), progresso exibido na estante.

```csharp
interface IAbrirLivroParaLeitura { Task<Resultado<SessaoDeLeitura>> ExecutarAsync(LivroId id, CancellationToken ct); }
   // SessaoDeLeitura: Livro, caminho absoluto resolvido, PosicaoLeitura?, Marcadores, Destaques, Anotacoes, SituacaoTexto
   // Falha tipada: ArquivoAusente (o usuário apagou o PDF por fora), BancoIndisponivel.
interface ISalvarPosicao     { Task ExecutarAsync(PosicaoLeitura posicao, CancellationToken ct); }  // upsert; também atualiza UltimaLeituraEm
interface IAlternarMarcador  { Task<EstadoMarcador> ExecutarAsync(LivroId id, NumeroPagina pagina, CancellationToken ct); }
interface IListarMarcadores  { Task<IReadOnlyList<Marcador>> ExecutarAsync(LivroId id, CancellationToken ct); }
```

Progresso exibido ("33% lido", filete ouro) **[RECOMENDAÇÃO]**: `Pagina / TotalPaginas` da última posição salva. Não é "página mais avançada já lida" (precisaria de coluna a mais). Ver Q-05.

### 2.3 Anotações (destaques e notas)

**Responsabilidade:** RF-009 e RF-010. O viewer detecta a seleção; **quem persiste é o host** (o JS não grava nada).

```csharp
interface ICriarDestaque   { Task<Resultado<Destaque>> ExecutarAsync(NovoDestaque dados, CancellationToken ct); }
   // NovoDestaque: LivroId, Pagina, Retangulos (validados), Citacao. Uma seleção que cruza páginas vira UM destaque POR PÁGINA, na mesma transação.
interface ICriarDestaqueComNota { Task<Resultado<(Destaque, Anotacao)>> ExecutarAsync(NovoDestaque dados, string textoInicial, CancellationToken ct); }
interface IExcluirDestaque { Task<Resultado> ExecutarAsync(Guid destaqueId, CancellationToken ct); }  // a nota NÃO é apagada: vira nota de página (`note.highlight_id` ON DELETE SET NULL); a UI confirma antes. IMPLEMENTADO (E4-3, 2026-12-11), decisão DEC-018 D1 (7(k))
interface ICriarNotaDePagina { Task<Resultado<Anotacao>> ExecutarAsync(LivroId id, NumeroPagina pagina, CancellationToken ct); }
interface IEditarNota      { Task<Resultado<Anotacao>> ExecutarAsync(Guid anotacaoId, string texto, CancellationToken ct); } // autosave com debounce no ViewModel (600 ms [RECOMENDAÇÃO])
interface IExcluirNota     { Task<Resultado> ExecutarAsync(Guid anotacaoId, CancellationToken ct); }          // o destaque permanece
interface IListarAnotacoes { Task<AnotacoesDoLivro> ExecutarAsync(LivroId id, CancellationToken ct); }          // agrupadas por página para o painel
```

Validações no caso de uso (não confiar no JS): página entre 1 e `TotalPaginas`; 1 a 500 retângulos; cada coordenada finita e dentro de [-0,01; 1,01] com `x0<x1`, `y0<y1` (tolerância de arredondamento); `Citacao` com no máximo 10.000 caracteres [SUBSTITUÍDO em 2026-12-11 pelo limite de 20.000 caracteres por página, ver abaixo]; `Texto` da nota com limite (proposta: 20.000).

**Estado de implementação (E4, atualizado em 2026-12-12; registro DEC-030):**

| Limite ou regra | Valor no código | Situação |
|---|---|---|
| Retângulos por destaque (uma página) | 500 (`LimitesDeDestaque.RetangulosPorDestaque`; CHECK do banco) | IMPLEMENTADO (E4-2). Aprovado (DEC-019). |
| Citação por página | 20.000 caracteres (`LimitesDeDestaque.CaracteresDaCitacao`; protocolo `CitacaoMaximaPorPagina`) | IMPLEMENTADO (E4-3). Substitui os 10.000 acima. Aprovado com a condição de manter 20.000 (APPROVALS, "Iniciar E4-3"). |
| Destaques por livro | 2.000 (`LimitesDeDestaque.PorLivro`); acima disso o destaque é recusado com `destaque_limite_do_livro`, nada é gravado | IMPLEMENTADO (E4-2). Pendente de confirmação explícita (DEC-030). |
| Notas por livro | 5.000 (`LimitesDeNota.PorLivro`); acima disso criar é recusado com `nota_limite_do_livro`; editar e excluir continuam | IMPLEMENTADO (E4-3). Pendente de confirmação explícita (DEC-030). |
| Corpo da nota | 20.000 caracteres, sem caractere de controle exceto quebra de linha e tabulação; validado na Application (o DATA-MODEL não tem CHECK de tamanho em `note.body`) | IMPLEMENTADO (E4-3). Pendente de confirmação explícita (DEC-030). |
| Repetição de trecho já destacado | Se a cobertura da área do trecho novo pela própria página for de pelo menos 95%, o trecho é ignorado (`CriarDestaque.LimiteDeRepeticao = 0,95`) | IMPLEMENTADO (E4-2). Pendente de confirmação explícita (DEC-030). |
| Nota vazia | Nota nova que continua vazia ao concluir é removida; nota que já tinha texto e foi esvaziada permanece vazia | IMPLEMENTADO (E4-3). Pendente de confirmação da regra de design (DEC-030). |

### 2.4 Extração e indexação

**Responsabilidade:** RF-012. Abrir o PDF, ler metadados, extrair texto por página, normalizar, classificar, gravar no índice. Roda **em segundo plano com progresso e cancelamento** (RNF-005, RNF-006) e **em processo separado** (4.3).

```csharp
// Application/Extracao  (PORTA)
interface IExtratorTexto {
  Task<InspecaoPdf> InspecionarAsync(string caminhoPdf, CancellationToken ct);
     // abre, conta páginas, lê metadados; classifica: Ok | ProtegidoPorSenha | Danificado | NaoEPdf | Vazio | ErroInesperado
  IAsyncEnumerable<PaginaExtraida> ExtrairAsync(string caminhoPdf, OpcoesExtracao opcoes, CancellationToken ct);
     // uma página por vez; PaginaExtraida(Numero, TextoBruto, Situacao: Ok|SemTexto|Falhou)
     // NUNCA lança por conteúdo do PDF: todo erro vira Situacao/Classe. Cancelamento lança OperationCanceledException.
  string Identificador { get; }   // "pdfium-157.0.8100", "pdfpig-layout-0.1.16": entra na versão do índice
}
record InspecaoPdf(ClasseDoPdf Classe, int TotalPaginas, MetadadosPdf? Metadados, string? DetalheTecnico);
record OpcoesExtracao(int PrimeiraPagina = 1, IReadOnlySet<int>? PaginasAIgnorar = null);   // usado no reinício após queda (4.3)

interface INormalizadorDeTexto { string Normalizar(string textoBruto); string VersaoDoNormalizador { get; } }   // puro, no Domain ou Application
interface IClassificadorDeTexto { SituacaoTexto Classificar(IReadOnlyList<SituacaoDaPagina> paginas); }          // 4.6

// Application/Extracao (CASO DE USO)
interface IExtrairEIndexarLivro   { Task<Resultado<ResultadoIndexacao>> ExecutarAsync(LivroId id, IProgress<ProgressoExtracao> p, CancellationToken ct); }
interface IReindexarBiblioteca    { Task ExecutarAsync(IProgress<ProgressoReindexacao> p, CancellationToken ct); } // versões desatualizadas (4.7)
```

Implementações em Infrastructure: `ExtratorPdfium` (principal), `ExtratorPdfPigLayout` (alternativa, **nunca** `page.Text`, POC-2 A8), e `ExtratorEmProcessoSeparado` (cliente do `Alexandria.Extractor`, é o que o app injeta).

**Estado de implementação (E5, atualizado em 2026-12-13): extração e indexação.** As portas reais, em `src/Alexandria.Application`, diferem do bloco de código acima:

- `IExtratorTexto.InspecionarAsync` existe (devolve `Resultado<InspecaoPdf>`). A extração é `IExtratorDePaginas.ExtrairAsync`, que entrega cada página por **callback** (`Func<PaginaExtraida, CancellationToken, ValueTask>`), e não por `IAsyncEnumerable`. **SUBSTITUÍDO** (desvio aprovado no E5-1, APPROVALS 2026-12-12).
- `IExtrairTextoDoPdf.ExecutarAsync(caminho, totalDePaginas, progresso, ct)` devolve `TextoPreparado(Paginas, Resumo, Reinicios)`. Faz o reinício do extrator até `OpcoesDeIndexacao.MaximoDeReinicios` (3). Não estava no desenho original.
- `IExtrairEIndexarLivro.ExecutarAsync` devolve `Resultado<ResultadoDaIndexacao>` (o desenho dizia `ResultadoIndexacao`).
- `IReindexarBiblioteca.ExecutarAsync(IProgress<ProgressoDaReindexacao>?, ct)` devolve `Task<ResumoDaReindexacao>`. **SUBSTITUÍDO** (o desenho dizia `Task` e `ProgressoReindexacao`).
- `IClassificadorDeTexto.Classificar` recebe `IReadOnlyCollection<ClasseDaPagina>`. **SUBSTITUÍDO** (o desenho dizia `SituacaoDaPagina`). A classe de cada página é decidida antes, por `ClassificadorDeTexto`.
- `INormalizadorDeTexto.Normalizar(string?)` e `VersaoDoNormalizador`. A versão atual é `NormalizadorDeTexto.Versao = 2` (DEC-045).
- O identificador do extrator é `pdfium-157.0.8100` (`MotoresDeExtracao.Pdfium`). Ao gravar, é dividido em `extractor = pdfium` e `extractor_version = 157.0.8100`.
- Implementações: `ExtratorEmProcessoSeparado` (Infrastructure, cliente do `Alexandria.Extractor`, PDFium). **`ExtratorPdfPigLayout` NÃO foi implementado**: a alternativa PdfPig segue só documentada, como plano B.

### 2.5 Busca

**Responsabilidade:** RF-011 (dentro de um livro). Busca por título/autor na estante é do módulo 2.1. Busca em todos os livros é pós-MVP (DEC-013), mas o índice único (todos os livros numa tabela FTS5, `livro_id` e `pagina` não indexados, POC-2 A5) não a impede.

```csharp
interface IBuscarNoLivro { Task<ResultadoBusca> ExecutarAsync(LivroId id, string textoDigitado, int limite, CancellationToken ct); }
   // ResultadoBusca: Ocorrencias[] (Pagina, Trecho com termos marcados, Ordem), TotalOcorrencias, TotalPaginas, Truncado
interface IConstrutorDeConsultaFts { ConsultaFts Construir(string textoDigitado); }   // PURO; sanitização (6.4)
// IIndiceTexto (2.7) expõe a busca de baixo nível: páginas + texto marcado.
```

**Observação importante vinda do protótipo:** o painel "Resultados 7" lista **uma linha por ocorrência** (duas na p. 112 de `virtude`) e a barra mostra "3 de 7 neste livro". O FTS5 devolve **uma linha por página**. Solução proposta **[RECOMENDAÇÃO]**: a consulta devolve a página com o texto marcado por `highlight()`; o caso de uso corta uma janela (~60 caracteres) em volta de cada marca e numera as ocorrências em ordem de página e posição. Assim a contagem usa o mesmo tokenizador do índice. A marcação dentro da página do PDF (PDF.js) é feita **por melhor esforço** (3.8) e a contagem do painel é a autoridade. Teste de consistência no E5 (**[HIPÓTESE]**: divergências raras por hifenização e cabeçalhos).

**Estado de implementação (E5, atualizado em 2026-12-13).** A busca no livro está implementada (E5-3 e E5-4). As assinaturas do bloco de código acima foram **SUBSTITUÍDAS** em parte: `IBuscarNoLivro.ExecutarAsync` ganhou o parâmetro `prefixoNoUltimoTermo`; `IConstrutorDeConsultaFts.Construir` ganhou o mesmo parâmetro; `BuscarAsync` está em `IConsultasDoIndice`, não em `IIndiceTexto`. O texto original permanece acima como histórico. As assinaturas reais, os estados e os limites estão em **2.7.1**; a consistência medida (R-11) está em **3.8**; os riscos e as lacunas, em **9.7**.

### 2.6 Backup e restauração

**Responsabilidade:** DEC-005 (versão simples). Detalhes técnicos na seção 5.

```csharp
interface ICriarBackup       { Task<Resultado<InfoBackup>> ExecutarAsync(string pastaDestino, IProgress<ProgressoBackup> p, CancellationToken ct); }
interface IInspecionarBackup { Task<Resultado<InfoBackup>> ExecutarAsync(string arquivoBackup, CancellationToken ct); }  // contagens do backup x atuais (tela estante-restaurar)
interface IRestaurarBackup   { Task<Resultado> ExecutarAsync(string arquivoBackup, IProgress<ProgressoBackup> p, CancellationToken ct); }
   // prepara e verifica em área separada; a troca acontece na reinicialização (5.5)
interface IConfiguracaoLocal { ConfiguracaoLocal Ler(); void Gravar(ConfiguracaoLocal c); }   // config.json FORA do banco: último backup, pasta lembrada
```

#### 2.6.1 Estado de implementação e contratos reais (E6, atualizado em 2026-12-12)

**Status:** IMPLEMENTADO no código (E6-1 a E6-5). Atualização feita lendo o código em 2026-12-12 (Ulisses). Números de testes e medidas citados aqui vêm do registro de verificação em `memory/CURRENT_STATUS.md` e **não foram reexecutados** nesta atualização. O que continua sem prova real está em 9.6.

Os contratos originais acima foram mantidos como texto. A tabela diz o que mudou:

| Contrato original (2.6) | Código real | Situação |
|---|---|---|
| `ICriarBackup.ExecutarAsync(pastaDestino, IProgress<ProgressoBackup>, ct)` | Igual; devolve `Resultado<InfoBackup>` | IMPLEMENTADO (E6-1) |
| `IInspecionarBackup.ExecutarAsync(arquivoBackup, ct)` | Igual; lê só o diretório central e o manifesto. Recusa antes de ler se houver `dados.anterior` pendente (5.5) | IMPLEMENTADO (E6-3, E6-4) |
| `IRestaurarBackup.ExecutarAsync(...)` → `Task<Resultado>` | `Task<Resultado<RestauracaoAgendada>>`, com `IProgress<ProgressoDaRestauracao>?`. O retorno leva o agendamento para a tela de reinício | **SUBSTITUÍDO** no retorno (DEC-035) |
| `IRestaurarBackup` (sem cancelamento) | Ganhou `CancelarAgendadaAsync(Guid, ct)`: desiste de uma restauração ainda não iniciada, sem tocar em `dados\` | **EXTENSÃO** ratificada (DEC-035) |
| `IConfiguracaoLocal { Ler(); Gravar(c) }` | Ganhou `Atualizar(Func<ConfiguracaoLocal, ConfiguracaoLocal>)`: lê, aplica e grava dentro de uma trava, sem perder campo gravado por outro | **EXTENSÃO** ratificada (DEC-035) |

Portas e tipos que o 2.6 original não listava (todos **IMPLEMENTADOS**; extensões ratificadas em DEC-035):

```csharp
interface IServicoDeBackup            // fachada da interface: casos de uso + coordenador + config.json + aviso da restauração. Nada aqui abre janela nem reinicia.
interface ICoordenadorDeBackup        // Estado: Ocioso | FazendoBackup | PreparandoRestauracao | AguardandoReinicio; Iniciar; RecusarEscrita(TipoDeEscrita)
interface IOperacaoDeBackup : IDisposable   // Concluir | Cancelar | Falhar | ConcluirAguardandoReinicio; Dispose sem terminar conta como Falhar
interface IPrepararRestauracao        // Resultado<RestauracaoPreparada>: prepara em temp\restauracao-<guid>\dados\; não toca em dados\
interface IVerificarBackup            // Resultado<RelatorioDeVerificacao>: verificação profunda (E6-2), reutilizada no preparo (E6-3)
interface IAvisosDoApp                // avisos\restauracao.json: ObterAvisoDaRestauracao(); DispensarAvisoDaRestauracao() (idempotente)
interface IReiniciadorDoApp           // Resultado Reiniciar(): inicia o NOVO processo e devolve sucesso; quem chama encerra o atual
interface IPosseDaInstancia           // EhPrimeira: a recuperação só mexe em dados\ quando este processo é o primeiro
interface IVerificadorDePdfs          // AusentesEntreAsync(ids); ListarAusentesAsync() -> LivrosSemPdf(Total, até 200 títulos em ordem alfabética)
interface IConsultasDeArquivosDosLivros  // ListarAsync(): ArquivoDoLivro(Id, Titulo, ArquivoRelativo). Só leitura
record DetalheDoErro(SubcausaDoErro Subcausa, long? BytesNecessarios, long? BytesLivres)   // em Erro.Detalhe; sem caminho absoluto
enum PastaDeResgate { Nenhuma, DadosAnterior, AreaDaRestauracao }   // para a janela de falha de partida; sem caminho absoluto
enum DesfechoDoAviso { Restaurado, NaoRestaurado, Ambiguo }        // Ambiguo: EXTENSÃO (ver 5.5, passo 6)
// LivroResumo ganhou PdfAusente (bool, preenchido pela Estante; não vai ao banco)
```

**Regras de guarda do coordenador (E6-5).** Toda gravação passa por um decorador antes do caso de uso real. Quem recusa devolve `operacao_bloqueada_pelo_backup`, sem tocar em nada:

| Estado | O que é recusado | O que continua |
|---|---|---|
| `Ocioso` | nada | tudo |
| `FazendoBackup` | estruturais: importar, remover, editar metadados | ler, anotar, posição, marcadores, destaques e notas |
| `PreparandoRestauracao` | estruturais | conteúdo (como acima) |
| `AguardandoReinicio` | estruturais **e** conteúdo (posição, marcador, destaque, nota) | leitura |

- Estrutural é recusada em qualquer estado que não seja `Ocioso`. Conteúdo só é recusada em `AguardandoReinicio`.
- **Contagem real:** `RegistroDeServicos` registra 13 serviços embrulhados por guarda (4 estruturais: `ImportarUmLivro`, `ImportarLivros`, `RemoverLivro`, `EditarMetadados`; 9 de conteúdo: `SalvarPosicao`, `AlternarMarcador`, `ExcluirMarcador`, `ReinserirMarcador`, `CriarDestaque`, `ExcluirDestaque`, `CriarNota`, `AtualizarNota`, `ExcluirNota`). São 16 chamadas de `RecusarEscrita` (5 estruturais e 11 de conteúdo). O número 14 que circulou não bate: a 14ª ocorrência de `Guardar<` no arquivo é a definição do método.
- `EditarMetadados` bloqueado durante backup e restauração: DEC-036.

### 2.7 Portas de persistência e de sistema

Contrato dos repositórios (**Hefesto**). O SQL, os tipos e as migrações são de **Newt**.

```csharp
interface IFabricaDeUnidadeDeTrabalho { Task<IUnidadeDeTrabalho> CriarAsync(CancellationToken ct); }
   // UMA conexão de escrita serializada (SemaphoreSlim); leituras em conexões separadas (WAL permite).
interface IUnidadeDeTrabalho : IAsyncDisposable {
  IRepositorioLivros Livros { get; }  IRepositorioPosicoes Posicoes { get; }  IRepositorioMarcadores Marcadores { get; }
  IRepositorioDestaques Destaques { get; }  IRepositorioAnotacoes Anotacoes { get; }  IIndiceTexto Indice { get; }
  Task ConfirmarAsync(CancellationToken ct);      // sem Confirmar, Dispose faz rollback
}
interface IRepositorioLivros {
  Task<Livro?> ObterAsync(LivroId id, CancellationToken ct);
  Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct);            // duplicata (DEC-003)
  Task<IReadOnlyList<LivroResumo>> ListarAsync(ConsultaLivros c, CancellationToken ct);
  Task AdicionarAsync(Livro livro, CancellationToken ct);
  Task AtualizarMetadadosAsync(LivroId id, MetadadosEditaveis m, CancellationToken ct);
  Task AtualizarEstadoDoTextoAsync(LivroId id, SituacaoTexto s, int versaoIndice, CancellationToken ct);
  Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct);
  Task RemoverAsync(LivroId id, CancellationToken ct);                              // cascata
}
interface IRepositorioPosicoes   { Task<PosicaoLeitura?> ObterAsync(LivroId id, CancellationToken ct); Task SalvarAsync(PosicaoLeitura p, CancellationToken ct); }
interface IRepositorioMarcadores { Task<bool> AlternarAsync(LivroId id, NumeroPagina p, DateTimeOffset agora, CancellationToken ct); Task<IReadOnlyList<Marcador>> ListarAsync(LivroId id, CancellationToken ct); }
interface IRepositorioDestaques  { Task AdicionarAsync(Destaque d, CancellationToken ct); Task<IReadOnlyList<Destaque>> ListarAsync(LivroId id, CancellationToken ct); Task ExcluirAsync(Guid id, CancellationToken ct); }
interface IRepositorioAnotacoes  { Task AdicionarAsync(Anotacao a, CancellationToken ct); Task AtualizarTextoAsync(Guid id, string texto, DateTimeOffset agora, CancellationToken ct);
                                   Task ExcluirAsync(Guid id, CancellationToken ct); Task<IReadOnlyList<Anotacao>> ListarAsync(LivroId id, CancellationToken ct); }
// SUBSTITUÍDO (E5-2 e E5-3, 2026-12-13): as assinaturas reais estão em 2.7.1. Este bloco é mantido como histórico.
interface IIndiceTexto {
  Task SubstituirLivroAsync(LivroId id, IReadOnlyList<PaginaIndexada> paginas, CancellationToken ct);   // apaga as páginas antigas e insere as novas (atômico na UoW)   // SUBSTITUÍDO: real = (id, paginas, ResumoDoIndice resumo, ct) -> Task<bool>
  Task RemoverLivroAsync(LivroId id, CancellationToken ct);   // SUBSTITUÍDO: real = Task<int> (páginas apagadas)
  Task<IReadOnlyList<PaginaEncontrada>> BuscarAsync(LivroId id, ConsultaFts consulta, int limitePaginas, CancellationToken ct);  // página + texto marcado   // SUBSTITUÍDO: mora em IConsultasDoIndice (2.7.1); DESVIO implementado no E5-3, aprovação explícita pendente (DEC-046, item 2)
  Task<string?> ObterTextoDaPaginaAsync(LivroId id, NumeroPagina p, CancellationToken ct);   // NÃO IMPLEMENTADO: não existe no código e não tem consumidor
}
```

```csharp
interface IArmazenamentoArquivos {
  Task<ArquivoEmStaging> CopiarParaStagingAsync(string origem, IProgress<long>? bytes, CancellationToken ct); // copia + SHA-256 numa passada só
  Task<string> ConfirmarAsync(ArquivoEmStaging staging, LivroId id, string nomeOriginal, CancellationToken ct); // move; devolve caminho RELATIVO
  Task DescartarStagingAsync(ArquivoEmStaging staging);
  string ResolverCaminho(string caminhoRelativo);      // valida contra path traversal (6.5); lança CaminhoInvalidoException
  bool Existe(string caminhoRelativo);
  Task EnviarParaLixeiraAsync(string caminhoRelativo, CancellationToken ct);
  long EspacoLivreBytes();
}
interface IBancoDeDados {    // só o que o backup e a inicialização precisam; Newt implementa
  Task MigrarAsync(CancellationToken ct);
  Task CriarSnapshotAsync(string arquivoDestino, CancellationToken ct);          // VACUUM INTO (escolha de Newt); cópia consistente, sem -wal/-shm, com o banco em uso
  Task<ResultadoIntegridade> VerificarIntegridadeAsync(string arquivoBanco, CancellationToken ct);
  int VersaoDoEsquema { get; }
}
```

Regras da fronteira com Newt:

1. Toda operação composta (importar livro + indexar; remover livro + índice; criar destaque + nota) usa **uma** `IUnidadeDeTrabalho`: ou tudo entra ou nada.
2. IDs são GUID gerados pela aplicação (não autoincremento), para futura sincronização e testes determinísticos.
3. Datas gravadas em UTC, texto ISO-8601, vindas do `TimeProvider`.
4. O índice FTS5 é uma tabela **externa** sobre `document_page.text_index` (texto já normalizado), mantida por gatilhos; busca no livro por faixa de `rowid`. A coluna `text_raw` existe e é **nula no MVP** (4.7 e 7(k) D7).
5. Colunas que o MVP não usa mas que a evolução pede (coleções/tags, DEC-001) ficam a cargo de Newt, sem código na aplicação.
6. **Conexões:** quem abre a conexão aplica, em **toda** conexão, `foreign_keys=ON` (por conexão no SQLite; sem ele a cascata não ocorre), `busy_timeout=5000`, `synchronous=FULL`, `recursive_triggers=OFF`; `journal_mode=WAL` e `application_id` são gravados no arquivo. Toda escrita começa com `BEGIN IMMEDIATE` (evita deadlock de upgrade de leitura para escrita). Um teste de integração dedicado confere que a cascata funciona.
7. **Operações sem repositório:** backup e restauração são serviços próprios (5.4 e 5.5), não métodos dos repositórios.

---

### 2.7.1 Busca no livro: estado de implementação (E5, atualizado em 2026-12-13)

Fatos conferidos no código (`src/Alexandria.Application/Busca`, `src/Alexandria.Application/Persistencia`, `src/Alexandria.Infrastructure/Persistencia`). Nenhuma migração nova: o esquema continua em `0001_inicial.sql`.

**Portas e casos de uso**

- **`IConsultasDoIndice`** (Application/Persistencia): leitura do índice em **conexão própria** e transação de leitura deferida (`BEGIN` deferido). Não pega a trava de escrita (WAL). Métodos: `BuscarAsync(id, consulta, limiteDeOcorrencias, ct)` (devolve `PaginasEncontradas?`; nulo se o livro não existe); `ObterSituacaoAsync(id, ct)` (só a linha de `book_file`, sem página nem MATCH); `ListarSituacoesAsync(ct)` (alimenta a fila de reindexação, 4.7). Falha esperada do banco vira `FalhaDePersistenciaException`, com o código SQLite no log e fora da mensagem.
- **Desvio da 2.7 original, implementado no E5-3.** A 2.7 punha `BuscarAsync` em `IIndiceTexto`. Esse objeto vive dentro da `IUnidadeDeTrabalho`, ou seja, dentro de uma transação `BEGIN IMMEDIATE` com a trava de escrita. Com a busca ali, cada consulta esperaria a indexação em andamento. Em `IConsultasDoIndice` a leitura vê um retrato do banco e não espera a escrita. **Situação da aprovação:** o gestor aceitou o E5-3 (APPROVALS, 2026-12-12) sem resposta explícita sobre esta porta; a documentação ficou a cargo de Ulisses. Registrado como pendência em DEC-046, item 2.
- **`IIndiceTexto`** (sem busca): só a escrita. `SubstituirLivroAsync(id, paginas, resumo, ct)` devolve `bool` (`false` se o livro não existe). Valida que as páginas são únicas, em ordem e dentro de 1 a total do livro, e que a quantidade bate com `resumo.PaginasComTexto`. `RemoverLivroAsync(id, ct)` devolve o número de páginas apagadas.
- **`ObterTextoDaPaginaAsync`**: **NÃO IMPLEMENTADO.** Não existe no código e não tem consumidor. Fica fora até haver uso (no E5 não há consumidor).
- **`IBuscarNoLivro.ExecutarAsync(id, textoDigitado, limite, ct, prefixoNoUltimoTermo = false)`** devolve `ResultadoBusca`. Nunca lança por texto hostil nem por livro sem busca; só `OperationCanceledException`, por cancelamento. Também `CausaDaFalhaDeLeituraAsync(id, ct)`: leitura barata da linha do índice, sem busca, usada para a dica do Leitor (E5-5).
- **Limites** (`IBuscarNoLivro`): `LimitePadrao = 500` (padrão do contrato, não muda); `LimiteDaListaDoLeitor = 200` (DEC-042, passado pela tela); `LimiteMaximo = 2000`. O limite pedido é ajustado para o intervalo 1 a 2000. Os totais e `OcorrenciasPorPagina` cobrem o livro inteiro, qualquer que seja o limite.

**Estados** (`EstadoDaBusca`): `Concluida` (com ou sem ocorrências); `ConsultaVazia` (texto vazio ou sem caractere de token; o banco não é consultado); `LivroSemBusca` (com `CausaSemBusca`: `LivroNaoEncontrado`, `NaoIndexado`, `SemCamadaDeTexto` ou `ExtracaoFalhou`, e `CausaDoIndice` com o detalhe da falha); `BancoIndisponivel` (recusa do banco; tentar de novo é razoável).

**Campos do resultado** (`ResultadoBusca`):

- `Truncado`: a **lista** de ocorrências foi cortada pelo limite (`TotalOcorrencias > Ocorrencias.Count`).
- `ConsultaTruncada`: o **texto digitado** foi cortado pelo construtor (200 caracteres ou 12 termos). São dois avisos diferentes; o desenho do E5-4 os trata separadamente.
- `TotalOcorrencias` e `TotalPaginas`: do livro inteiro (o "7" de "3 de 7").
- `OcorrenciasPorPagina` (`ContagemDaPagina`): uma contagem por página com ocorrência, em ordem de página, para a régua. Vale `Sum(Ocorrencias) == TotalOcorrencias` e `Count == TotalPaginas`.
- `PrefixoNoUltimoTermo`: o último termo foi buscado como prefixo (só se pedido, só palavra solta de 3 letras ou mais). O viewer usa a mesma regra para contornar.
- `Texto` (`TextoDoLivro`, estado "parcial"): `Situacao`, `TotalPaginas`, `PaginasComTexto`, `PaginasFalhas`. `PaginasSemTexto = TotalPaginas − PaginasComTexto`, **inclui** as páginas com falha (ver DATA-MODEL 2.4.1). `EhParcial` exige `Parcial` e páginas sem texto. A tela só mostra o aviso depois de uma busca concluída (DEC-043).
- Ocorrência (`OcorrenciaDeBusca`): `Pagina` (física, 1 a N), `Ordem` (o "3" de "3 de 7"), `OrdemNaPagina` (qual contornar no viewer), `Posicao` (UTF-16 no texto normalizado da página) e `Trecho` (`TrechoMarcado`: texto da janela, marcas `MarcaNoTrecho(Inicio, Tamanho)`, índice da marca principal, `ComecaNoMeio`, `TerminaNoMeio`). A janela tem 30 caracteres de cada lado (`OcorrenciasNoTexto.ContextoDeCadaLado`).

**Caminho de leitura** (`ConsultasDoIndice`): a consulta traz página e texto marcado com `highlight()` (marcas U+0002 e U+0003, que o normalizador remove de qualquer texto do PDF). Se o livro tiver até 150 páginas que casam (`PaginasNoCaminhoRapido`), uma consulta só basta, e as contagens saem da própria marcação. Se houver mais, a contagem vem de `SqlContagens` (`length(highlight()) − length(text_index)` dividido por 2), e o texto só até a última página que soma o limite. Toda consulta filtra por `book_file_id` do livro pedido, além da faixa de `rowid` (otimização).

**Construtor de consulta** (`ConstrutorDeConsultaFts`, puro), na ordem:

1. Corta o texto digitado em 200 caracteres (sem partir par substituto) e marca `ConsultaTruncada`.
2. Normaliza com o mesmo `INormalizadorDeTexto` da indexação: NFC, ligaduras, hífen de quebra, controles e invisíveis, e a dobra v2 (DEC-045). Caixa e acento **não** são tirados aqui: quem faz isso é o tokenizador, dos dois lados.
3. Separa termos: o texto entre um par de aspas duplas é **uma frase**; o resto é separado por espaço. Aspas sem par fecham no fim.
4. Corta cada termo em 200 caracteres **depois** de normalizar (ligaduras expandem), descarta termo sem caractere de token (só pontuação) e para no 12º termo (`MaximoDeTermos`), com `ConsultaTruncada`.
5. Monta a expressão `MATCH`: cada termo entre aspas duplas, com as aspas internas dobradas; termos em AND implícito. O `*` de prefixo vai **só** no último termo, fora das aspas, e só se `prefixoNoUltimoTermo` for pedido e o termo tiver 3 ou mais caracteres de token (`MenorTermoComPrefixo`).
6. A expressão entra no SQL **só como parâmetro** (`@consulta`). O SQL é constante. Consulta vazia não chama o banco.

**Testes de referência** (nomes conferidos em `tests/`): `ConstrutorDeConsultaFtsTests` e `EntradasHostis` (entradas hostis, nunca lançam); `ConsultaFtsContraSqliteRealTests` (contra SQLite real); `BuscaDaAmostraTests` (golden de 16 livros, limiar de 97%, consistência ≥ 95%, tempos com p95 ≤ 200 ms para termo típico e ≤ 500 ms para termo comum); `OcorrenciasNoTextoTests`, `BuscarNoLivroTests`, `ContratoDaBuscaDoLeitorTests`; `OcorrenciasJsTests` (paridade JS × C#, protocolo); `OcorrenciasNosLivrosReaisTests` (viewer contra o painel, 4 livros, corte de 90%).

**Marcadores e limites a conferir no G6:** ver 9.7.

---

## 3. Ponte WPF e WebView2/PDF.js

### 3.1 Princípios

1. O viewer é uma **página local** que só sabe desenhar o PDF, detectar seleção e posição, e desenhar destaques que recebe. **Não grava nada, não decide regras.** O host (C#) valida, persiste e responde.
2. A comunicação é por **mensagens JSON** (`PostWebMessageAsJson` e `window.chrome.webview.postMessage`). Sem objetos de host expostos (`AreHostObjectsAllowed = false`).
3. Cada mensagem tem **versão do protocolo**. Host e viewer fazem handshake (`pronto`) e o host aborta com mensagem clara se a versão divergir.
4. O contrato é definido aqui (Hefesto/Newt, como pede o R8 da PoC-1). Demeter implementa o lado JS e a Desktop; mudanças passam por este documento.

### 3.2 Protocolo de mensagens (versão 1)

Envelope: `{ "v": 1, "tipo": "<nome>", "id": "<correlação opcional>", "dados": { ... } }`. Nomes em português; campos em camelCase.

**Host para viewer (comandos):**

| tipo | dados | Efeito |
|---|---|---|
| `abrir` | `url`, `paginaInicial`, `fracao`, `zoom:{modo:"ajustar"\|"fator", valor}`, `altoContraste`, `titulo?` (opcional, só nome acessível da página, até 200 caracteres) | Abre o PDF e **restaura a posição** (3.4). Responde `documentoAberto` e `posicaoRestaurada`. **Estado (2026-12-12):** `destaques[]` foi **SUBSTITUÍDO** por `definirDestaques` enviado depois do `abrir` (ver abaixo). `titulo` IMPLEMENTADO (E3-5). |
| `fechar` | — | Cancela renders, `loadingTask.destroy()`, zera canvases; responde `fechado` (3.9). |
| `irParaPagina` | `pagina`, `fracao?` | Rola. |
| `definirZoom` | `modo`, `valor` | 50% a 400% (FLUXO 5). |
| `definirRotacao` | `graus` (0, 90, 180, 270) | **Não exposto na UI do G3.** Existe para os testes de regressão (8.4). |
| `definirDestaques` | `itens[{id, pagina, retangulos, temNota}]` | Substitui todos. **IMPLEMENTADO (E4-2):** enviado **DEPOIS** do `abrir` concluído, nunca dentro dele (substitui a versão "na abertura" de 2026-12-07). Até 500 itens e 10.000 retângulos somados por comando; o resto do livro vai com `adicionarDestaque`. |
| `adicionarDestaque` / `atualizarDestaque` / `removerDestaque` | `adicionarDestaque` e `atualizarDestaque`: item; `removerDestaque`: `{id}` | **IMPLEMENTADO:** `removerDestaque` (E4-2), `adicionarDestaque` e `atualizarDestaque` (E4-2/E4-3, para criar e para a nota). Incrementais. |
| `rolarParaDestaque` | `id` | Para clique na régua/painel. **Estado (2026-12-12): sem ocorrência no código; não implementado no E4.** Pendente de decisão de quando entra. |
| `limparSelecao` | — (host para viewer) | **IMPLEMENTADO (E4-1).** Tira a seleção no documento e avisa o host. Usado depois de destacar ou anotar, e no Esc (o Esc tira a seleção antes de voltar). |
| `definirBusca` | `termos[]`, `paginaAtual`, `ocorrenciaNaPagina` | **SUBSTITUÍDO (E5-4, 2026-12-13)** pelos comandos `definirOcorrencias` e `limparOcorrencias` (ver 3.2.1). Texto original: contorna ocorrências na página (melhor esforço, 3.8); `limparBusca` encerra. |
| `definirPreferencias` | `altoContraste`, `reduzirMovimento` | Do Windows. |

**Viewer para host (eventos):**

| tipo | dados | Quando |
|---|---|---|
| `pronto` | `protocolo`, `versaoPdfjs` | Ao carregar o viewer. |
| `documentoAberto` | `totalPaginas`, `paginasComTextoNaAmostra?` | Após `getDocument`. |
| `erroDocumento` | `classe: "senha"\|"invalido"\|"ausente"\|"outro"`, `mensagemTecnica` | Falha ao abrir (RF-027 no leitor, ver A-02). |
| `posicaoRestaurada` | `pagina`, `fracao`, `zoom` | Confirma o que foi aplicado (permite o teste "idêntico", PoC-1 d). |
| `posicaoMudou` | `pagina`, `fracao`, `zoom` | Rolagem; **no máximo 4 por segundo** (o host ainda aplica debounce de 750 ms antes de gravar). |
| `selecaoMudou` | `temSelecao`, `paginas[{pagina, retangulos:[[x0,y0,x1,y1]], citacao}]`, `incompleta` | Seleção muda. `incompleta=true` quando páginas do meio estão sem camada de texto (3.6). **IMPLEMENTADO (E4-1; E4-4):** com `temSelecao=true` e `incompleta=true`, `paginas` pode vir **vazio** (nenhuma ponta tinha camada de texto pronta); o aviso aparece e nada é gravado. Com `temSelecao=false`, `paginas` vazio e `incompleta=false` é o único caso válido. |
| `acaoSelecao` | `acao:"destacar"\|"anotar"`, `temSelecao`, `paginas`, `incompleta` | Clique na barra de seleção (HTML) ou atalho no viewer. **IMPLEMENTADO (E4-2/E4-3):** o corpo é o da seleção **completa** (com `retangulos` e `citacao` de cada página, não só o aviso); só é aceito com seleção presente e `incompleta=false`. O host persiste e responde `adicionarDestaque`. |
| `destaqueClicado` / `pinoClicado` | `id` (UUID minúsculo, 36 caracteres) | Abre o item no painel. **IMPLEMENTADO (E4-2/E4-3).** `pinoClicado` vem do pino de nota na margem; `destaqueClicado` vem do clique no destaque ou do foco pelo teclado. |
| `atalho` | `combinacao` | Teclas que o viewer captura mas pertencem ao app (Ctrl+F, Ctrl+D, Ctrl+H, Ctrl+J, Ctrl+G, Ctrl+O, Esc, Alt+Esq, F6, F9, Ctrl+0/+/-). 3.10. **Estado:** lista branca em `LimitesDoProtocolo.AtalhosPermitidos` e `ATALHOS` (protocolo.js); Ctrl+O incluído no E3-5. |
| `fechado` | — | Após `fechar`. |
| `diagnostico` | métricas | Só em build de teste (memória de JS, páginas renderizadas, tempos). |

**Validação no host (obrigatória):** `args.Source` igual à origem do viewer; JSON bem formado; `v` conhecida; campos com tipo e faixa válidos (3.4 e 2.3); tamanho máximo da mensagem (proposta: 2 MB); qualquer violação é logada (sem conteúdo) e a mensagem é descartada. O viewer nunca recebe caminho de arquivo, só a URL do documento autorizado.

**Estado de implementação do protocolo (E4, atualizado em 2026-12-12; registro DEC-030 e DEC-031):**

- **Ordem:** `definirDestaques` é enviado DEPOIS do `abrir` concluído (`LeitorViewModel.Destaques.cs`, `CarregarDestaquesAsync`). Os destaques excedentes a 500 vão com `adicionarDestaque`, um a um.
- **Ids:** UUID em texto minúsculo, 36 caracteres (regex `ID_DE_DESTAQUE` em `protocolo.js`; `LeitorDeEventos.cs` na mesma regra). Id com maiúscula ou fora do formato é descartado.
- **Cor:** o protocolo NÃO tem campo `cor`. Todo destaque sai como `gold` (coluna `highlight.color` fixa no E4, `RepositorioDeDestaques`). A paleta por cor não foi implementada.
- **Limites do protocolo** (espelham a Application, teste de contrato confere os dois lados): 2 páginas por seleção; 500 retângulos por página e por destaque; citação de 20.000 caracteres por página; 500 destaques e 10.000 retângulos por `definirDestaques`; 2.000 destaques guardados por livro no viewer.
- **Seleção longa:** opção A (até 2 páginas); a regra e o aviso estão em 3.6.

### 3.2.1 Protocolo da busca no livro (E5-4, atualizado em 2026-12-13)

O protocolo continua na **versão 1** (`LimitesDoProtocolo.Versao`; `protocolo.js` espelha os mesmos números).

| Sentido | tipo | dados | Limites | Efeito |
|---|---|---|---|---|
| host → viewer | `definirOcorrencias` | `termos[]` (1 a 12 strings; cada uma de 1 a 200 caracteres, sem controle nem substituto solto, não só espaço); `prefixoNoUltimoTermo` (bool); `atual?` = `{pagina, ordemNaPagina}` (`pagina` de 1 a 1.000.000; `ordemNaPagina` de 1 a 100.000) | Os termos vão **já normalizados** (`ConsultaFts.Termos`). Nenhum texto do livro vai ao viewer. | Substitui a busca anterior. Marca as ocorrências nas páginas já prontas, a atual primeiro. Com `atual`, rola até ela e responde `ocorrenciaMarcada` quando a página ficar pronta. |
| host → viewer | `limparOcorrencias` | — | — | Tira todo contorno e véu da busca. Idempotente. Também é enviado ao limpar a busca, ao trocar de livro e ao sair do Leitor. |
| viewer → host | `ocorrenciaMarcada` | `pagina`, `ordemNaPagina`, `achada` (bool) | `ordemNaPagina` de 1 a 100.000 | Só sai se o comando trouxe `atual`. Diz se a ocorrência atual foi achada na camada de texto. O `id` do evento repete o do comando, no formato `b{geracao}-{ordem}` (letras, dígitos, `_` e `-`, até 64). |

Regras e observações:

- Atual com página acima do total do livro, ou com termos que não têm token: o viewer responde `achada=false` na hora, sem marcar nada.
- Validação dos dois lados: `ValidadorDeComandos.ValidarOcorrencias` no host; `validarOcorrenciaMarcada` no viewer, antes de enviar; `LeitorDeEventos` no host revalida (`pagina`, `ordemNaPagina`, `achada`; `SoPermite` recusa campo extra).
- O host só aceita `ocorrenciaMarcada` cujo `id` seja o do último comando enviado (`_idDaMarcaPedida`). Evento atrasado de outra busca ou de outra ocorrência é descartado.
- `achada=false` não muda a contagem: o painel é a autoridade (3.8). Só aparece o aviso "não contornada" na tela.
- A rolagem até a ocorrência atual acontece dentro do próprio `definirOcorrencias` (com `atual`). Não existe comando separado para isso. `rolarParaDestaque`, que é de destaque e não de busca, continua sem ocorrência no código (3.2 acima).

### 3.3 Como o viewer é empacotado

**[RECOMENDAÇÃO]**, a validar no spike E3-S1 (3.11):

- Arquivos **locais, versionados no repositório**: `Viewer/index.html`, `viewer.js` (módulo ES), `viewer.css`, `pdfjs/` (`pdf.mjs`, `pdf.worker.mjs`, `pdf_viewer.mjs` e `.css` se usados, `cmaps/`, `standard_fonts/`, `wasm/`, perfis ICC), copiados do `pdfjs-dist` **fixado em versão exata** (6.5.438 nas PoCs, Apache-2.0 **[VERIFICADO na PoC-1]**). Nada de CDN e nada de `npm install` no build do app; o Node só serve para atualizar o vendor.
- Um arquivo `pdfjs/MANIFESTO.sha256` lista o hash de cada arquivo vendorizado. Um teste confere. Atualizar o PDF.js é uma ação deliberada (8.1), com regressão do viewer.
- **Não** distribuir `@napi-rs/canvas` (dependência opcional que o npm instala; só serve ao Node, PoC-1 seção 9).
- Os arquivos são copiados para `Viewer\` ao lado do executável (conteúdo, não recurso embutido), mapeados por **host virtual**: `CoreWebView2.SetVirtualHostNameToFolderMapping("viewer.alexandria.local", <pasta Viewer>, CoreWebView2HostResourceAccessKind.Deny)`.
- O PDF do livro é servido por um **segundo host virtual** só para a pasta de livros: `livros.alexandria.local` apontando para `<dados>\livros`, `Allow` para o viewer poder buscar (CORS) com leitura por faixas (Range). **[HIPÓTESE]**: leitura por faixa e CORS pelo host virtual funcionam como esperado (a PoC-1 mapeou uma pasta única e não separou origens). Teste no spike. Plano B: entregar os bytes por `PostSharedBufferToScript` (memória duplicada em PDFs grandes) ou serviço via `WebResourceRequested` com token de uso único.
- Perfil do WebView2 (cache, cookies) em `<LocalAppData>\ALEXANDRIA\webview2\`, **não** ao lado do executável.

**CSP** (meta tag no `index.html`; **[HIPÓTESE]**, precisa passar no spike com PDF.js 6.5.438):

```
default-src 'none';
script-src 'self' 'wasm-unsafe-eval';
style-src 'self' 'unsafe-inline';
img-src 'self' blob: data:;
font-src 'self' blob: data:;
connect-src 'self' https://livros.alexandria.local;
worker-src 'self' blob:;
object-src 'none'; base-uri 'none'; form-action 'none';
```

`wasm-unsafe-eval` é o que o PDF.js pede para JBIG2/OpenJPEG (a PoC-1 listou esses WASM nos dados do pacote). Se `'unsafe-inline'` em estilo puder sair, melhor. Configurações do PDF.js: `isEvalSupported:false`, `enableScripting:false` (PDF não executa JavaScript), sem `enableXfa`.

### 3.4 Retângulos normalizados, rotação e restauração de posição

**Definição normativa (herdada da PoC-1, seção 2):** cada destaque guarda `pagina` (1-based do PDF) e `retangulos` em **[0,1]**, normalizados pela **caixa visível da página sem rotação (CropBox ∩ MediaBox)**, **origem no canto superior esquerdo**. Por isso vale em qualquer zoom e rotação (do PDF ou do usuário). A conversão usa `viewport.convertToPdfPoint` e `convertToViewportPoint` do PDF.js. O destaque também pode registrar `pageViewBox` e `pageRotate` só para diagnóstico.

Regras:

1. **Rotação:** o viewer converte de/para o espaço da página no momento do desenho; o host nunca vê pixels. `/Rotate` do PDF e rotação do usuário combinam (PoC-1: 12 combinações, 8/8 corretas, **só em PDFs sintéticos**; a amostra real não tem `/Rotate`, `UserUnit` nem CropBox).
2. **Página atual** = a página com **maior área visível** (empate: a menor numeração). A PoC-1 mostrou que "primeira com algum pixel" erra.
3. **Restaurar posição:** `abrir` carrega `{pagina, fracao, zoom}`; depois do primeiro layout o viewer aplica e devolve `posicaoRestaurada` com os valores efetivos. PoC-1: restauração idêntica em 16/16 livros **[MEDIDO]**.
4. **Posição salva** = `{pagina, fracaoDaAlturaDaPaginaNoTopo, zoom(modo+valor)}` por livro. A rotação do usuário **não** é salva (não existe na UI).
5. **Tolerância de teste:** posição restaurada igual (página igual, fração com diferença ≤ 1e-6, zoom igual); destaque redesenhado com IoU horizontal ≥ 0,98 e erro vertical do centro ≤ 2 pt, exatamente o que a PoC-1 mediu (0,982 a 1,000; 0,8 a 1,9 pt) **[MEDIDO]**.
6. Retângulos são **caixas de linha por trecho** (altura ~16 pt para fonte de 14 pt). Mesclar retângulos da mesma linha é melhoria visual, não requisito.

### 3.5 Airspace (barra de seleção, pino, dica da régua, gaveta)

**O problema [VERIFICADO no FLUXO.md e na doc da Microsoft]:** o `WebView2` do WPF é um controle com HWND. O WPF não consegue desenhar elementos seus por cima dele. O design (G3) pede quatro coisas sobre a área do leitor: **barra de seleção** (Destacar/Anotar), **pino de nota** na margem, **dica da régua** e **gaveta do painel** (abaixo de 1180 px).

A documentação da Microsoft descreve três modos de hospedagem (janela, janela para visual, visual) e o `WebView2CompositionControl` do WPF como "versão de hospedagem visual" **[VERIFICADO, learn.microsoft.com, página atualizada em 2026-11-21]**. Ela diz que esse controle captura o conteúdo com `GraphicsCaptureSession`, de modo que "você pode ter taxas de quadros menores que o controle WebView2 padrão", e que o conteúdo é desenhado numa `Image` com `UseLayoutRounding=true` por padrão, o que "desativa o anti-aliasing" **[VERIFICADO]**.

| Opção | Como funciona | Prós | Contras |
|---|---|---|---|
| **1. Sobreposições em HTML dentro do WebView2** | A barra de seleção, o pino e a dica são elementos do viewer, posicionados com coordenadas do DOM. | Sem airspace. Acompanha rolagem e zoom sem mensagens; sem atraso; sem flicker; seleção não perde foco ao clicar na barra. Leve. | Estilo duplicado (HTML/CSS além do XAML) com as mesmas fichas de cor; acessibilidade vem da árvore do Chromium, não de `AutomationProperties` do WPF; testar via CDP. |
| **2. `WebView2CompositionControl`** | Conteúdo capturado e desenhado como imagem no WPF, que aceita elementos por cima, transformações e efeitos. | Gaveta, barra e dica poderiam ser XAML puro; sombra e opacidade sobre a página funcionam. | Taxa de quadros menor **[VERIFICADO]**; texto sem anti-aliasing por padrão **[VERIFICADO]**; captura de tela por baixo (custo e comportamento em Windows 10 **[NÃO VERIFICADO]**); entrada (mouse, toque, caneta, IME, teclado) passa por reenvio do WPF; ecossistema e correções menos usados. A página do PDF é o conteúdo principal do app e a rolagem fluida é o coração do leitor. |
| **3. Janela/Popup sobreposto** | `Popup` do WPF ou janela transparente sem moldura, posicionada sobre o WebView2 a partir de mensagens com coordenadas. | `Popup` é uma janela própria e aparece sobre o HWND. Serve para dica da régua (a régua é WPF, fora do WebView). | Para a barra e o pino: sincronização por mensagem a cada rolagem (atraso visível), recálculo de DPI (máquina a 125%), foco e ativação (clicar numa janela sobreposta pode tirar o foco do WebView e a seleção deixa de ser "ativa"), z-order ao trocar de janela (Alt+Tab), leitores de tela veem outra janela. Frágil para algo que precisa ficar colado ao texto. |
| **4. Encolher o WebView2 (layout em coluna)** | Para a gaveta: o painel vira uma coluna ao lado, e a área do WebView2 diminui enquanto ele está aberto. | Zero airspace, zero custo de renderização, comportamento previsível, acessível. | **Muda o desenho aprovado:** o G3 mostra a gaveta **cobrindo** a página (sobre ela, com sombra). Com a coluna, a página se reencaixa (largura menor) e se desloca. |

**Recomendação [RECOMENDAÇÃO] por elemento:**

| Elemento | Escolha | Por quê |
|---|---|---|
| Barra de seleção e pino de nota | **1. HTML dentro do viewer** | Precisam ficar colados ao texto e acompanhar rolagem e zoom. Só o viewer sabe a posição exata. |
| Dica da régua | **3. `Popup`/`ToolTip` do WPF** | A régua é do WPF; a dica abre acima dela e invade a área do WebView2. `Popup` é janela própria, aparece por cima do HWND. Sem sincronização de rolagem (a dica é ancorada na régua, não no texto). |
| Gaveta do painel (< 1180 px) | **4. Coluna que empurra a página**, com **2.** como plano B | Deixa a página, que é o conteúdo, no controle mais rápido. Exige o aval do gestor/Orochi porque troca "cobrir" por "empurrar" (7(i)). |

**O risco, dito sem enfeite:** o desenho aprovado supõe elementos WPF sobre a página. A recomendação **não entrega isso** para a gaveta; entrega só a barra, o pino e a dica como o G3 mostra. Se o gestor exigir a gaveta cobrindo a página (com sombra), o caminho é o `WebView2CompositionControl`, pagando taxa de quadros e antialiasing, ou fazer a **gaveta inteira em HTML dentro do viewer** (a lista de notas editáveis em HTML, duplicando o painel fixo: custo alto de manutenção). Por isso o **spike E3-S1** decide com medição, antes de qualquer tela final:

| Critério do spike | Passa se |
|---|---|
| Rolagem com `WebView2` padrão x `WebView2CompositionControl` (mesmo livro, 3 s de rolagem contínua) | Taxa de quadros do composition ≥ 90% do padrão; senão, descartar a opção 2 |
| Texto da página | Sem perda visível de nitidez a 125% |
| Barra HTML | Aparece em ≤ 100 ms após soltar o mouse; sem flicker no redimensionamento |
| Foco | Clicar na barra mantém a seleção; Esc e Tab saem do WebView sem prender |
| Teclado | Ctrl+F, Ctrl+D etc. chegam ao host (3.10) |

### 3.6 Seleção longa entre páginas: opções de comportamento de produto (decisão do gestor)

**Fato [MEDIDO, adendo PoC-1 B]:** a seleção entre páginas **adjacentes** funcionou em 16/16 livros (retângulos nas 2 páginas). Em 8 páginas de distância, 16/16 gerou retângulos só na primeira e na última; **as 7 do meio saíram sem camada de texto**, porque a camada de texto é criada preguiçosamente (só perto da janela visível). O destaque perderia o miolo sem avisar.

| Opção | Comportamento | Prós | Contras |
|---|---|---|---|
| **A. Limite de 2 páginas (recomendada para o MVP)** | A seleção que cruza mais de 2 páginas desabilita Destacar e Anotar, com a mensagem "Selecione até 2 páginas por vez" (texto do viewer; o texto original deste documento, "Selecione no máximo duas páginas por vez", foi SUBSTITUÍDO em 2026-12-11, ver abaixo). Uma seleção de 2 páginas gera um destaque por página. | Sem perda silenciosa. Custo de implementação mínimo e previsível. Nenhum dado incompleto é gravado. | Quem quer destacar um trecho de 5 páginas precisa fazer em partes (caso raro em prosa; a amostra é de romances). |
| **B. Até N páginas (proposta N=10) com camada de texto sob demanda** | Ao soltar o mouse, o viewer cria as camadas de texto (sem canvas) das páginas intermediárias, relê a seleção e persiste um destaque por página. Acima de N, mensagem como na A. | Cobre trechos longos e citações de capítulo. | Mais código e mais teste. **[HIPÓTESE]**: ~10 a 30 ms por camada, sem medição; o Range do DOM atualiza ao inserir nós, mas isso precisa ser provado no spike. |
| **C. Sem limite** | Mesmo mecanismo da B para qualquer distância, com indicador de progresso e cancelamento. | Nunca recusa. | Seleção de centenas de páginas gera milhares de retângulos e travamento; destaque desse tamanho não é útil na estante; aumenta memória (viola o orçamento de 3.9). |

**Recomendação:** **A no MVP**, B depois se o gestor sentir falta. Em todos os casos, `selecaoMudou.incompleta=true` impede gravar um destaque truncado. O teste do E4 cobre 2 páginas, 3 páginas (recusa) e 8 páginas (recusa), com as três saídas esperadas.

**Estado (E4-4, 2026-12-11): opção A IMPLEMENTADA e provada.** Registro DEC-031.

- **Regra:** até 2 páginas adjacentes e crescentes passam (um destaque por página). 3 ou mais páginas são recusadas com aviso visível e nada é gravado. Ctrl+A em livro de 600 páginas foi medido em 141 a 178 ms (E4-4), com o Ctrl+A tratado como seleção de várias páginas e não como uma página só (defeito corrigido no E4-4).
- **Texto do aviso real:** "Selecione até 2 páginas por vez". O texto anterior deste documento ("Selecione no máximo duas páginas por vez") fica registrado como substituído. A escolha do texto foi decisão da coordenação e ainda não tem aprovação explícita do gestor (DEC-031, pendência).
- **Prova:** 16 livros reais, casos de 1, 2, 3 e 8 páginas por roda do mouse e por Shift+clique (16/16 em cada caso); Ctrl+A; corrida entre Ctrl+H/Ctrl+J e o crescimento da seleção (12 rodadas, 0 gravações de seleção incompleta). Defesa contra gravação de seleção incompleta, inclusive por corrida, com teste que falha quando a proteção é removida (mutação).
- **Protocolo:** `selecaoMudou` aceita 0 páginas com `incompleta=true` (3.2).

### 3.7 Texto inclinado ou vertical

- **[MEDIDO]** A amostra real tem itens com matriz rotacionada ou inclinada: Karamázov 1.940, Frankenstein 127, 1984 75, Memórias do Subsolo 60, A República 2 (a maioria deve ser capitular, número de página ou ornamento: **[HIPÓTESE]**, não classifiquei). O verificador da PoC-1 descartava esses itens, então **destacar texto inclinado ou vertical não foi coberto em PDF real**.
  - **Correção de medição (E4-5, 2026-12-11):** a varredura posterior (PdfPig, todas as páginas) refez a contagem: são itens **oblíquos** (matriz com cisalhamento c/a = 0,33, itálico simulado, linha de base horizontal), não girados. Trechos oblíquos: Karamázov 1.915, Frankenstein 112, 1984 87, Memórias do Subsolo 40, A República 1. **Trechos com linha de base girada: 0 nos cinco livros.** Os números da linha acima são substituídos por esses.
- **Comportamento proposto para o MVP [RECOMENDAÇÃO]:** o texto selecionado (a `citacao`) e a página saem corretos; o retângulo é a **caixa envolvente alinhada aos eixos** do trecho inclinado, que pode cobrir mais área que o texto. Aceitável no MVP porque é raro nesta biblioteca. A geometria é versionada (`VersaoGeometria`, 2.0) para trocar por quadriláteros depois sem migração.
- **Teste que falta (E4):** fixtures sintéticas com texto a 30° e a 90° (gerador estendido), confirmando seleção correta, `citacao` correta e retângulo contendo o texto esperado (IoU vertical e horizontal ≥ 0,9 em relação ao envolvente calculado do conteúdo do PDF).
- Se o gestor considerar a caixa grande demais em uso real, a mudança para quadriláteros é decisão de produto (mudança de escopo menor).

**Estado (E4-5, 2026-12-11): IMPLEMENTADO com caixa envolvente alinhada aos eixos.** Registro DEC-032.

- **Divergência de documentação (registrada, não corrigida no código):** o texto acima cita `VersaoGeometria` 2.0. O código e o banco usam **`geom_version` = 1** (`Destaque.VersaoGeometriaAtual = 1`; `highlight.geom_version DEFAULT 1`). A geometria continua sendo retângulos alinhados aos eixos. A versão 2.0 fica reservada para quando (e se) houver quadriláteros. Nada muda no banco.
- **Medidas (viewer real, mouse real e Range, 100% e 200%, com e sem `/Rotate`; fonte: `tests/Alexandria.Desktop.Tests/Viewer/RESULTADO-E4-5.md`):**
  - Seleção e citação exatas em todos os casos.
  - A união dos retângulos contém a caixa esperada (folga máxima de cobertura de 1,5 pt de tolerância).
  - IoU com a caixa tipográfica ou de vidro para texto inclinado a 30°, 45°, 60°, 135° e para parágrafo a 30°: mínimo 0,903 (todos ≥ 0,9).
  - Texto alinhado no eixo transversal: IoU 0,81 a 0,83 (mesma causa do controle horizontal, já existente no E4-1, não é efeito da inclinação).
  - Razão de área (retângulo pelo texto) numa linha inclinada: 30° ≈ 7,1×; 45° ≈ 10,8×; 60° ≈ 6,0×; 135° ≈ 7,8×; parágrafo de 3 linhas a 30° ≈ 3,3×; alinhado ≈ 1,24×. **Esta é a limitação aceita da caixa envolvente**: o destaque pode cobrir bem mais área que o texto em linhas muito inclinadas.
- **Correções no produto dentro da opção aprovada:** separador da citação no referencial do texto (`geometria.js`, `separadorDaCitacao`) e mescla de retângulos por classe de direção (`h`, `v`, `i<n>`; `geometria.js` e `selecao.js`), para não colar palavras nem fundir retângulos de direções diferentes.
- **Ainda não medido (G6):** mouse físico em texto girado; os trechos oblíquos dos livros (só 12 páginas foram medidas; a tabela da varredura soma 2.155 trechos, mas o RESULTADO-E4-5.md cita 2.373: inconsistência interna a conferir); PDF real com texto girado (a amostra não tem); a decisão sobre quadriláteros.

### 3.8 Busca dentro da página (ocorrências contornadas)

O FTS5 diz **quais páginas e quantas ocorrências** (2.5). Contornar as ocorrências na página é feito pelo viewer a partir dos termos (comparação sem acento e sem caixa, como o índice) **por melhor esforço**. Se a contagem da página divergir da do FTS5 (hifenização, cabeçalhos), o painel continua sendo a autoridade e o viewer contorna o que achar, com a ocorrência "atual" escolhida pela ordem. **[HIPÓTESE]** a validar no E5; o PDF.js tem controlador de busca próprio que pode servir de motor de contorno (decidir no spike do E5, sem mudar o contrato da ponte).

**Estado de implementação (E5-4, atualizado em 2026-12-13).** A hipótese foi resolvida na implementação **sem** o controlador de busca do PDF.js. O viewer desenha uma camada própria (`Viewer/Web/ocorrencias.js` e `busca.js`), com `<div>` posicionados em porcentagem, sobre a camada de texto que o PDF.js já monta. A camada tem `pointer-events: none`, então não interfere na seleção, nos destaques nem nos pinos.

- **Equivalência com o índice:** `busca.js` espelha o `NormalizadorDeTexto` (inclusive a dobra v2 das 11 letras, DEC-045, com caixa preservada) e o tokenizador `unicode61 remove_diacritics 2`. Acento só sai de letra latina (decomposição NFD). Acento grego ou cirílico não sai.
- **Melhor esforço, com o painel como autoridade:** o painel conta pelo índice. O viewer só diz se achou a ocorrência atual (`ocorrenciaMarcada`, 3.2.1). Se não achar, a contagem não muda e a tela mostra o aviso de ocorrência não contornada.
- **Limite de marcas por página:** `MARCAS_POR_PAGINA_MAX = 400` (DEC-043). A ocorrência atual é sempre desenhada, mesmo acima do limite. Acima dele, o viewer para de contornar em silêncio. Medida de tempo com páginas grandes: não registrada.
- **Trabalho em fatias:** as páginas prontas são processadas a partir da atual, cedendo ao navegador a cada 8 ms. É cancelável por troca de termos, limpeza, abertura e fechamento. Página podada pelo virtualizador perde a camada; ao ser renderizada de novo, o leitor avisa e a marcação volta.
- **Retângulos:** linhas de uma mesma ocorrência são mescladas quando se sobrepõem em pelo menos metade da menor altura e a lacuna horizontal é de até 0,6 da menor altura (`mesclarDaLinha`).
- **Medição R-11** (4 livros copiados, relatada no E5-4): recall de 99,7%. Uma ocorrência a menos, na p. 89 de *Os Três Mosqueteiros* ("mosqueteiros"), não foi investigada (DEC-043: fica para o G6).
- **Alvo do teste:** `OcorrenciasNosLivrosReaisTests` usa corte de **90%** (`RecallMinimoDoTeste`), aceito pelo gestor como alvo (DEC-043, 2026-12-13). O corte protege pouco, porque a medição ficou em 99,7% (9.7).
- **Diferenças conhecidas JS × SQLite** (listadas em `busca.js`; por isso o painel é a autoridade): (1) o SQLite não normaliza NFC antes do tokenizador, então grego ou cirílico já decomposto (letra e marca solta) perde a marca no viewer e a mantém no índice; (2) a ordem das ocorrências vem da camada do PDF.js, que pode diferir da ordem do PDFium em colunas e notas; (3) espaço que o PDF.js não põe na camada junta palavras; (4) palavra partida em duas linhas sem hífen não se junta, nem no índice; (5) a tabela de acento do SQLite pode não coincidir com NFD em letra latina rara.

### 3.9 Ciclo de vida do documento, memória e condições da PoC-1

**Condições do veredito da PoC-1 (adendo G, itens 1 a 5) e como a arquitetura as cobre:**

| # | Condição | Resposta |
|---|---|---|
| 1 | `loadingTask.destroy()` e teste de vazamento em sequência | O comando `fechar` é **obrigatório** antes de abrir outro livro, de navegar para a estante e de fechar a janela. O viewer guarda o `loadingTask` (em PDF.js 6.x `PDFDocumentProxy` **não** tem `destroy()`, PoC-1 D1: o bug da PoC era silencioso), chama `loadingTask.destroy()`, cancela `RenderTask`s, zera `canvas.width/height` e remove as camadas. Responde `fechado`. **Teste de regressão (E3):** abrir os 16 livros em sequência no mesmo WebView; a memória total do WebView2 após o 16º, depois de `fechar`, não pode passar do valor do 1º mais 150 MB (**proposta**, ver 8.5; medido: sem o conserto 377 para 1.391 MB; com o conserto sem crescimento monótono). Também confere `loadingTask.destroyed === true` via `diagnostico`. |
| 2 | Seleção longa entre páginas | Decisão do gestor, 3.6. |
| 3 | Orçamento de memória | Abaixo. |
| 4 | Verificador independente como regressão, incluindo `/Rotate` e texto inclinado | 8.4. |
| 5 | Teste manual de ~10 minutos pelo gestor; PDF escaneado e técnico de várias colunas | Entra como critério de saída do E3 e do G6 (8.7). A amostra atual só tem prosa de coluna única, digital, de 3 geradores. |

**Orçamento de memória [MEDIDO na PoC-1; metas são PROPOSTA]:**

| Item | Medido | Proposta de orçamento |
|---|---|---|
| WebView2 sem documento (5 processos) | ~170 MB (+ ~57 MB do app WPF) | — |
| Ao abrir um livro | 270 a 375 MB | — |
| Renderer, maior processo | 100 a 233 MB por livro (233 no de 1.214 páginas) | — |
| Fim do roteiro (3 seleções, rotação, zoom 1,7 com relayout) | 400 a 630 MB | **Total do WebView2 ≤ 700 MB** depois de 30 min de leitura contínua com zoom ≤ 200% (**não medido**: a PoC não fez leitura longa) |
| Canvases | Não há descarte (PoC-1 C) | Manter canvas só das páginas visíveis ±3; fora disso, descartar (`canvas.width=0`, `page.cleanup()`). Camadas de texto: manter as das páginas visíveis ±10 e as de qualquer seleção ativa. Valores iniciais, a ajustar com medição no E3. |

Medidas auxiliares do host: tratar `CoreWebView2.ProcessFailed` (queda do renderer) recarregando o viewer na última posição; reduzir consumo quando a janela é minimizada com `MemoryUsageTargetLevel` (existência e versão mínima da API **[NÃO VERIFICADO]**).

### 3.10 Teclado e foco

O WebView2 recebe o teclado quando tem foco e o WPF **não** dispara `KeyBinding` nesse caso. Estratégia:

1. O viewer captura as teclas do app (lista em FLUXO 6) e as envia como `atalho`. O host as traduz em comandos (`ComandoDoLeitor`), os mesmos que os `KeyBinding` do WPF disparam quando o foco está fora do WebView.
2. `CoreWebView2Settings`: `AreBrowserAcceleratorKeysEnabled=false` (sem F5, Ctrl+P, Ctrl+U etc.), `AreDefaultContextMenusEnabled=false`, `AreDevToolsEnabled=false` em release, `IsStatusBarEnabled=false`, `IsZoomControlEnabled=false` (o zoom é do app), `IsGeneralAutofillEnabled=false`, `IsPasswordAutosaveEnabled=false`.
3. F6 (alternar regiões) e Tab saindo do WebView exigem `MoveFocus`/`TabInto`; é ponto de risco de acessibilidade (R-09) e entra no spike.

---

## 4. Importação e extração

### 4.1 Fluxo de importação (um livro)

```
escolher arquivos (Ctrl+O ou soltar)  ->  fila (um por vez; "Na fila" na capa seguinte)
 1. Validar origem: existe, extensão .pdf, tamanho > 0, assinatura "%PDF-" nos primeiros 1.024 bytes.
 2. Espaço livre >= tamanho + margem (proposta: 64 MB). Senão: erro "sem espaço".
 3. Copiar para <dados>\temp\import-<guid>.part CALCULANDO SHA-256 na mesma passada (lê o arquivo uma vez).
 4. Duplicata? ObterPorHash. Se sim, perguntar (DEC-003): Pular (padrão) | Importar outra cópia | "o mesmo para os outros N".
 5. Inspecionar o .part com IExtratorTexto (processo separado): classe, total de páginas, metadados.
      Protegido / Danificado / NaoEPdf / Vazio -> descartar .part, informar (4.5). Livro NÃO entra.
 6. Extrair + normalizar + classificar (4.4 e 4.6), página a página, com progresso e cancelamento.
 7. COMMIT: mover o .part para livros\<id>\<nome>.pdf; numa UoW: inserir Livro + índice + estado do texto. Se o banco falhar, apagar o arquivo movido.
 8. Evento "livro importado" -> estante mostra a capa; avisos conforme 4.5.
```

Decisões de fluxo:

- **A extração acontece dentro da importação** (passo 6), não depois. Motivo: a PoC-2 mediu 14,9 s para as 6.328 páginas das 16 obras no PDFium 157 (426 páginas/s) e 2,6 s para 1.214 páginas **[MEDIDO]**; o livro pronto na estante já tem situação de texto conhecida, o aviso "entrou como PDF digitalizado" (tela `estante-sem-texto`) sai no momento certo e o G3 não desenhou um estado "indexando". Se uma importação mostrar-se lenta em PDFs grandes (acima de ~30 s), o progresso e o cancelamento já existem; não é preciso uma fila separada. **[HIPÓTESE]**: não há PDF assim na amostra (maior: 1.214 páginas, 7,5 MB); D-03 ainda sem resposta.
- **Cancelar** ("Parar importação"): o livro em andamento é descartado por inteiro (.part apagado, nenhuma linha); os que já entraram permanecem (texto da tela). Cancelar também mata o processo de extração (4.3).
- **Progresso (`ProgressoImportacao`):** `{indice, total, livroAtual, etapa, percentual 0..100}`. Pesos propostos: copiar 20%, inspecionar 5%, extrair 70%, gravar 5%. A UI mostra o percentual só na capa em andamento (DEC-012). Atualização ao host: no máximo 10 por segundo; `Progress<T>` captura o contexto de UI.
- **Nome gerenciado:** `<dados>\livros\<livroId-N>\<nome-original-sanitizado>.pdf`. Pasta por livro evita colisão de nomes (e duas cópias do mesmo arquivo, quando o gestor escolhe "importar outra cópia"), e o arquivo tem nome legível se o gestor o abrir na pasta ("O PDF continua na pasta da biblioteca"). Sanitização: remove caracteres inválidos do Windows, nomes reservados (CON, NUL, COM1...), pontos/espaços finais, trunca em 80 caracteres. O caminho gravado no banco é **relativo à pasta de dados**.
- **Pasta de staging** na mesma unidade da pasta de livros: o `move` final é uma renomeação (rápida e atômica no NTFS).
- **Reinício após falha:** na inicialização, apagar `temp\*.part` e `temp\restauracao-*` que não tenham diário de restauração (5.5). Arquivos órfãos em `livros\` **não** são apagados automaticamente (podem ser os do modo "só da biblioteca").

### 4.2 Metadados do PDF (DEC-006)

O extrator devolve `MetadadosPdf { Titulo, Autor, Assunto, Palavras, Criador, Produtor, DataCriacao }` (campos do dicionário Info; leitura pelo PDFium). Mapeamento **[RECOMENDAÇÃO]**:

| Campo do livro | Origem |
|---|---|
| Título | Metadado `Title` se plausível; senão o nome do arquivo sem extensão, com `_` e `-` trocados por espaço. "Plausível" = não vazio, sem terminar em `.doc/.docx/.pdf/.indd`, não começar com "Microsoft Word -", sem ser só números. **[HIPÓTESE]**: heurística a calibrar com os 16 PDFs no E2. |
| Autor | Metadado `Author`, se não vazio. |
| Descrição | `Subject`, se houver. |
| Editora, Ano | **Nunca** automático: o dicionário Info não traz editora, e `CreationDate` é a data do arquivo, não a de publicação. Só edição manual (RF-003). |

Também aplicar o limite de tamanho (título/autor até 500 caracteres) e remover caracteres de controle.

### 4.3 Extrair em processo separado? Decisão: **sim**

**Decisão [RECOMENDAÇÃO]:** a inspeção e a extração rodam num executável próprio, `Alexandria.Extractor.exe`, iniciado pelo app **por importação** (um processo por livro, não por página). O app só enxerga a interface `IExtratorTexto`.

**Justificativa:**

| Fator | Em processo | Processo separado |
|---|---|---|
| Queda nativa do PDFium em arquivo hostil/malformado | Derruba o app e pode perder anotações não gravadas. A PoC-2 não fez fuzzing e diz que "uma queda nativa continua possível" **[MEDIDO: 0 quedas em 30 execuções, sem fuzzing]**. | A queda mata só o worker; o app trata como falha da página e segue. |
| Cancelamento (RNF-006) | Cooperativo, depende de o laço checar o token; um PDF travado dentro do PDFium não cancela. | `Kill()` é cancelamento garantido. |
| Memória | O heap nativo do PDFium cresce e só volta ao SO se descarregar a biblioteca. | O SO devolve tudo quando o processo termina. Limite de memória por `Job Object`. |
| Singleton do PDFium | Biblioteca global e não reentrante (Docnet exigiu `lock`, PoC-2 item 8). | Cada worker tem a sua. |
| Segurança | PDFium roda com as permissões do app. | Dá para reduzir privilégios depois (token restrito) sem tocar no app. Aproveita que o parser de PDF é a superfície de ataque de arquivos que o usuário baixa. |
| Custo | — | Um projeto a mais, protocolo, empacotamento, tempo de inicialização do processo (**[NÃO MEDIDO]**; proposta: ≤ 200 ms), tratamento de zumbis. |

O custo é pequeno perto do ganho. A PoC-2 já usou processo-filho para medir robustez.

**Desenho:**

- **Protocolo:** linhas JSON (NDJSON) pela saída padrão; entrada padrão só para o comando `cancelar`. Argumentos: `--pdf <caminho>`, `--de <pagina>`, `--ignorar <lista>`. Mensagens: `{"t":"inspecao",...}`, `{"t":"pagina","n":12,"s":"Ok","txt":"..."}`, `{"t":"fim","paginas":N}`. Erros viram `{"t":"erro","classe":"...","detalhe":"..."}`; o worker **nunca** escreve conteúdo de livro em log ou erro.
- **Sem acesso ao banco**: o worker só lê o PDF (somente leitura) e escreve no canal. Quem normaliza e grava é o app.
- **Vigilância:** sem mensagem por 30 s (proposta) = página travada: matar o worker. Limite de 1 GB de memória por `Job Object` (proposta). `KillOnJobClose` evita worker órfão se o app cair.
- **Recuperação de queda:** se o worker morre após a página `n` confirmada, o app reinicia com `--de n+2 --ignorar n+1` (pula a página suspeita, marcada `Falhou`). No máximo 3 reinícios por livro; depois, `ExtracaoFalhou` ou `Parcial`. **[HIPÓTESE]**: nenhum PDF da amostra derruba o PDFium; a lógica é testada com um worker de teste que cai de propósito (8.2).
- **Alternativa de extrator:** o worker escolhe `PdfiumExtrator` ou `PdfPigLayoutExtrator` por argumento (`--motor`), mas o padrão é PDFium. O PdfPig (100% gerenciado) serve onde o nativo não existir (7(f)).

### 4.4 Normalização e classificação por página

Cada `PaginaExtraida` chega bruta; o app normaliza (4.6) e conta letras e dígitos. Limiar de "sem texto" por página: **menos de 5 letras ou dígitos** (igual à PoC-2). Páginas sem texto não entram no índice (a PoC-2 fez assim).

### 4.5 Erros por classe e mensagens (RF-027)

Textos finais são de Orochi; os abaixo seguem o estilo do G3 e servem de base. Cada classe tem **código estável** (`ErroImportacao.*`) para teste e log.

| Classe | Como é detectada | O que acontece | Mensagem proposta |
|---|---|---|---|
| **Protegido por senha** (abrir) | `Inspecionar` devolve `ProtegidoPorSenha` (PoC-2: certa/errada tratadas nas 3 configurações) | Não entra. | "Não deu para importar “x”. O PDF pede senha para abrir, e o ALEXANDRIA ainda não abre PDF com senha. Ele não entrou na biblioteca. Tire a senha em outro programa e importe de novo." (DEC-013: pedir senha é pós-MVP) |
| **Protegido só pelo dono** (copiar/imprimir proibidos) | Abre e extrai | **Entra normalmente.** | Sem aviso. O PoC-2 mostrou que as 3 bibliotecas extraem. É decisão de produto: ver Q-04. |
| **Danificado** | `Danificado` (truncado, sem trailer, corrompido) ou `Vazio` | Não entra. Se o PDFium conseguir abrir e achar páginas, trata como `Parcial` (PoC-2: `bytes_corrompidos` abre 6 páginas). | "Não deu para importar “x”. O arquivo está danificado e não abriu. Ele não entrou na biblioteca. Tente baixar ou exportar o PDF de novo." |
| **Não é PDF** | Falta a assinatura `%PDF-` ou `NaoEPdf` | Não entra. | "Não deu para importar “x”. Apesar do final .pdf, o arquivo não é um PDF." |
| **Sem camada de texto** (digitalizado) | Todas as páginas abaixo do limiar | **Entra**; marcadores e notas de página funcionam; busca e destaque de trecho desabilitados (tela `leitor-sem-texto`). | Aviso do G3: "“x” entrou como PDF digitalizado. Dá para ler, marcar e anotar a página; só não dá para buscar nem destacar trechos." |
| **Texto parcial** | mais de 50% das páginas abaixo do limiar (valor de Newt, adotado; a amostra tem até 13,6%: O Meu Pé de Laranja Lima, 29 de 213; calibrar com um PDF misto real) ou qualquer página `Falhou` | **Entra**; busca funciona nas páginas com texto. | Aviso: "“x” tem páginas sem texto. A busca só encontra nas que têm." Até 50%, silêncio (páginas em branco e capas são normais). |
| **Extração falhou** | Worker caiu, estourou tempo ou memória após os reinícios | **Entra**; situação `ExtracaoFalhou`; nova tentativa automática uma vez na próxima abertura do app (sem UI nova). | Aviso: "“x” entrou, mas não deu para preparar a busca neste livro. Dá para ler, marcar e anotar." |
| **Arquivo ilegível** (permissão, em uso, caminho de rede indisponível) | Exceção de E/S na cópia | Não entra. | "Não deu para ler “x”. Confira se ele não está aberto em outro programa." |
| **Sem espaço em disco** | `EspacoLivreBytes` insuficiente ou `IOException` por disco cheio | Não entra; .part apagado. | "Não deu para importar “x”: falta espaço no disco." |
| **Cancelado** | Token cancelado | Descarta o livro em andamento. | Nenhuma. |

Duas lacunas de design que esta tabela expõe estão em A-01 e A-02 (arquivo ausente e erro ao abrir no leitor).

**Atenção a divergência entre motores:** o PDFium aceita na importação, mas o PDF.js pode rejeitar o arquivo (ou o contrário). O leitor trata `erroDocumento` com mensagem própria e mantém o livro na estante (A-02). Teste de importação inclui "abre nos dois motores" para os 16 livros e para as fixtures.

**Estado de implementação (E5-1 a E5-5, atualizado em 2026-12-13).**

- **Classificação** (`ClassificadorDeTexto`, limiares em `LimiaresDeClassificacao`): página sem texto utilizável tem menos de 5 letras e dígitos; julgamento de lixo exige 20 caracteres visíveis, e então vale U+FFFD acima de 2%, controle acima de 5% ou letras e dígitos abaixo de 25%. Escaneado **não** é erro. Os limiares são propostas calibradas nos 16 livros da amostra (E5-1), não valores fechados.
- **Livro Parcial:** mais de 50% das páginas sem texto utilizável (exatamente 50% fica Ok), ou qualquer página com falha. O aviso aparece na tela só depois de uma busca concluída (DEC-043). Aprovado em 2026-12-12 (APPROVALS, E5-1).
- **Livro escaneado** (`SemCamadaDeTexto`): entra, sem busca. A tela mostra o motivo (A-07).
- **Extração falhou** (`ExtracaoFalhou`): o extrator reinicia até 3 vezes (`MaximoDeReinicios`). Estourado o limite, ou em falha que o reinício não resolve, grava `ExtracaoFalhou` com a causa. Se o livro já tinha índice bom (Ok ou Parcial), **o índice anterior é mantido** (`IndiceAnteriorMantido`).
- **Nova tentativa automática:** antes pendente (E5-2 deixou para o E5-5). Implementada no E5-5, ver 4.7.
- **Textos da tela** ("entrou, mas sem busca", "páginas sem texto", "não deu para preparar"): em `Desktop/Leitor/TextosDeBusca.cs`, aprovados no E5-4. A dica do E5-4 não promete nova tentativa; a frase sobre a nova tentativa automática estava prevista para o E5-5 (APPROVALS, 2026-12-12). O texto final dessa frase não foi conferido na tela (G6).

### 4.6 Normalização do texto da indexação

Aplicada a cada página, **nesta ordem** (a ordem importa: `string.Normalize` lança `ArgumentException` com U+FFFE, POC-2 achado 2):

| # | Passo | MVP? | Base |
|---|---|---|---|
| 1 | Remover U+FFFE, U+FFFF e U+00AD (hífen mole) **antes** de normalizar. No PDFium, U+FFFE marca o hífen de quebra de linha; removê-lo junta a palavra (3.529 palavras hifenizadas achadas na página de origem: 3.528 no PDFium) | **Sim** | **[MEDIDO]** POC-2 A4 |
| 2 | Normalização Unicode NFC | **Sim** | **[MEDIDO]** |
| 3 | Ligaduras U+FB00 a U+FB06 para letras comuns (ﬁ para fi). O PDFium já converte; PdfPig layout não | **Sim** | **[MEDIDO]** |
| 4 | Aspas C1 U+0091 a U+0094 para aspas simples/duplas comuns | **Sim** (barato, melhora trechos exibidos) | **[MEDIDO]** 60 a 185 por livro em Da Terra à Lua |
| 5 | Desfazer hifenização "letra, hífen, quebra de linha, minúscula" (quando o extrator emite `\n`) | **Sim** | **[MEDIDO]** PoC-2; junta também compostos legítimos quebrados na linha ("guarda-\nchuva"); aceitável para busca |
| 6 | Quebras de linha e espaços repetidos viram um espaço | **Sim** | — |
| 7 | **Colar letras espaçadas** ("G E N E B R A" para "GENEBRA") | **Não, melhoria** | Ver abaixo |
| 8 | **Detectar e excluir cabeçalhos/rodapés repetidos** (linha que repete em > 25% das páginas) e o número impresso da página | **Não, melhoria** | Ver abaixo |
| 9 | Stemming em português ("informações" acha "informação") | **Não** | Sem stemming no FTS5 padrão; opção de prefixo na consulta (Q-03) |
| 10 | **Dobra de letras sem decomposição Unicode** (versão 2 do normalizador, DEC-045): ø/Ø → o/O, ł/Ł → l/L, đ/Đ → d/D, ħ/Ħ → h/H, ŧ/Ŧ → t/T, ı → i. Caixa preservada. Roda antes da NFC e vale também para a consulta | **Sim** (acrescentado depois do G4; a versão 1 não fazia) | O tokenizador não dobra essas letras: sem a dobra, "soren" não acha "Søren". Exige reindexação de todos os livros (4.7) |

**Por que 7 e 8 ficam juntos fora do MVP [RECOMENDAÇÃO]:** colar as letras espaçadas torna os **cabeçalhos correntes** pesquisáveis: "subsolo" em *Memórias do Subsolo* passaria de 21 páginas para ~101 (80 delas só pelo cabeçalho; medido no xpdf, que cola, POC-2 A4 item 3). Sem o filtro de cabeçalhos isso piora a busca (ruído). Sem a colagem, o cabeçalho espaçado fica fora do índice e a busca do corpo do texto já funciona. Ou se faz os dois, com testes na amostra, ou nenhum. O MVP fica com nenhum. O custo da omissão: quem procurar um título de capítulo em maiúsculas espaçadas não acha (tem o texto do corpo que cita o mesmo nome). Entra como melhoria 1 pós-MVP, com a versão de normalização (4.7) e reindexação.

**Capitulares perdidas** ("’Artagnan" sem o "D" em Os Três Mosqueteiros) ficam como **limitação conhecida**, não corrigível por normalização.

### 4.7 Versões e reindexação

O livro guarda `VersaoIndice` = combinação de `IExtratorTexto.Identificador` + `INormalizadorDeTexto.VersaoDoNormalizador` + versão do tokenizador (Newt). Ao subir o app, se algum livro tem versão menor que a atual, `IReindexarBiblioteca` reextrai em segundo plano, um livro por vez, com baixa prioridade e cancelamento ao fechar o app. **No MVP o texto bruto não é gravado** (`document_page.text_raw` fica nulo): reindexar = reextrair do PDF gerenciado (16 obras em ~15 s **[MEDIDO]**). A PoC-2 sugeria guardar o texto; Newt também. Fica a divergência D7 (7(k)): guardar custa ~8 MB por 16 obras (cerca de +55% no banco e no backup, segundo Newt) e duplica conteúdo possivelmente protegido por direitos autorais, mas permite reindexar sem o PDF e trocar a normalização sem reabrir arquivos. Como a coluna já existe, mudar de ideia depois é só ligar a gravação e reindexar. Se um PDF sumir (A-01), o livro mantém o índice antigo e o aviso.

**Estado de implementação (E5-5, atualizado em 2026-12-13). Reindexação por versão.**

- **Versões gravadas:** `book_file.extractor` (`pdfium`), `extractor_version` (`157.0.8100`) e `normalizer_version` (INTEGER; hoje `NormalizadorDeTexto.Versao` = 2). **O tokenizador não tem versão gravada**: o item "versão do tokenizador" de `VersaoIndice` não foi implementado. Trocar o tokenizador exige o procedimento manual de DATA-MODEL 4.5.
- **Quem entra na fila** (`ReindexarBiblioteca.Avaliar`, função pura, testada sem banco): `ExtracaoFalhou` → `NovaTentativaAposFalha`; `NaoIndexado` (inclusive o que a partida devolveu de `running`) → `SemIndice`; `normalizer_version` ausente ou menor que a atual → `NormalizadorDesatualizado`; extrator diferente, versão do extrator ausente ou mais antiga → `ExtratorDesatualizado`. **Versão igual ou mais nova nunca reindexa**: um app mais antigo não rebaixa um índice feito por um mais novo. Livros Ok, Parcial e SemCamadaDeTexto com versões atuais ficam fora da fila.
- **Uma vez por abertura:** `ReindexacaoEmSegundoPlano` (singleton; `App.OnStartup` chama `Iniciar()`) roda a fila uma vez por processo, 5 s depois do início (`AtrasoInicial`), fora da thread da interface. Cada livro é tentado **uma única vez por fila**. A nova tentativa de `ExtracaoFalhou` é a da próxima abertura. Não há backoff: livro que falha sempre é tentado em toda abertura (9.7).
- **Sequencial e com pausa:** um livro por vez; 300 ms entre dois livros (`PausaEntreLivros`). Se a guarda de backup recusar a escrita (`OperacaoBloqueada`), a fila espera 1 s (`PausaSeRecusado`) e tenta de novo, sem gastar a tentativa do livro.
- **Guarda de backup:** `ExtrairEIndexarLivroGuardado` (decorador de `IExtrairEIndexarLivro`, registrado com `Guardar<>` em `RegistroDeServicos`) recusa a reindexação como escrita **estrutural** enquanto o `ICoordenadorDeBackup` está em backup, em preparo ou com restauração agendada. A fila espera por evento de mudança de estado, sem polling, e segue quando o coordenador volta a `Ocioso`. Esta é uma decisão de engenharia; o gestor não tratou o ponto explicitamente (DEC-046, item 4).
- **Troca segura:** `IExtrairEIndexarLivro` lê o PDF inteiro antes de abrir a transação. Se o extrator falhar e o livro tinha índice bom, o anterior é mantido. Caso contrário, o livro fica em `ExtracaoFalhou`. A troca do índice é uma transação só (`SubstituirLivroAsync` e confirmação).
- **Regra de texto vazio:** se a nova leitura termina bem e não acha texto (`SemCamadaDeTexto`), o índice antigo é **substituído por vazio**. Aprovado no E5-3 (APPROVALS, 2026-12-12).
- **Ausentes:** PDF ausente, caminho inválido ou livro removido no meio são **pulados** (contados em `Pulados`), sem tocar no índice nem no estado. Não contam como falha de extração.
- **Cancelamento:** o `Dispose` do serviço cancela o token. O livro em andamento termina desfeito e o índice antigo fica intacto. O processo-filho do extrator morre com o app (Job Object).
- **Progresso:** `ProgressoMudou` dispara na thread da fila. Uma tela futura deve voltar ao Dispatcher. Não há tela de progresso no E5.
- **Efeito na primeira abertura depois do E5-5:** a versão do normalizador dos livros indexados antes da dobra v2 é 1, e a atual é 2. **Todos os livros indexados com a versão 1 são reindexados na primeira abertura** (tempo não medido com o app).

---

## 5. Pasta de dados, concorrência, integridade e backup

### 5.1 Onde ficam os dados no Windows

**[RECOMENDAÇÃO]**, decisão do gestor em 7(g):

```
%LOCALAPPDATA%\ALEXANDRIA\
  config.json                 configuração local: último backup, pasta de backup lembrada, tamanho da janela. FORA do banco (restaurar não pode desfazer isso)
  dados\                      ←  UNIDADE de backup e de restauração
    alexandria.db             banco (+ alexandria.db-wal e -shm enquanto aberto)
    livros\<livroId>\<nome>.pdf
  logs\                       Serilog, arquivos diários (6.6)
  webview2\                   perfil do WebView2 (cache descartável)
  temp\                       import-*.part, restauracao-* (limpo na inicialização)
%LOCALAPPDATA%\Programs\ALEXANDRIA\   programa (instalação por usuário, 7(e))
```

**Adendo E6 (2026-12-12, IMPLEMENTADO):** a árvore acima ficou incompleta em quatro pontos que o código usa:
- `avisos\restauracao.json`: aviso da restauração, guardado até a pessoa dispensar (`IAvisosDoApp`). Fica fora de `dados\`.
- `dados.anterior\` (transitório): cópia da biblioteca anterior durante a troca. Em regime normal não existe. Se já existir ao pedir uma restauração, a restauração é recusada (`restauracao_anterior_pendente`) e nada é apagado.
- `temp\restauracao-<guid>\`: área preparada, com `diario.json` (estados em 5.5) e o marcador `.preparando` enquanto é montada. Área órfã sem diário e com mais de 1 h é varrida na partida.
- `config.json` guarda, além de último backup e pasta lembrada: `LarguraDaJanela`, `AlturaDaJanela`, `OrdenacaoDaEstante` e `LogDeDepuracao` (`ConfiguracaoLocal`).

Por que `%LocalAppData%`: não é roaming (não sobe para domínio), não tem sincronização de nuvem (**o banco SQLite nunca deve ficar dentro do OneDrive/Documentos**: arquivo trancado e sincronizado no meio de uma transação corrompe ou duplica; **[RECOMENDAÇÃO]** consagrada, não medida). Contra: o gestor não vê a pasta no Explorer sem "Mostrar na pasta" (o app oferece). Alternativa: PDFs em `Documentos\ALEXANDRIA\livros` e banco no LocalAppData; descartada porque separa o que o backup e a restauração tratam como um todo e traz o risco do OneDrive para os PDFs. Mudar o local depois é possível porque o banco guarda caminhos **relativos**.

### 5.2 Concorrência: uma instância só

- **Uma instância por usuário** com `Mutex` nomeado (`Local\ALEXANDRIA-<hash do SID>`). Uma segunda abertura chama a primeira à frente (mensagem por pipe nomeado ou mensagem de janela) e sai. Motivo: dois processos escrevendo o mesmo SQLite e o mesmo `config.json`, e duas restaurações ao mesmo tempo, são fonte de corrupção sem benefício para uso pessoal.
- Defesa em profundidade: o SQLite mantém seus próprios bloqueios; `busy_timeout` curto (proposta: 5 s).
- Dentro do processo: **uma conexão de escrita** serializada por `SemaphoreSlim`, **leituras em conexões próprias** (WAL permite leitor com escritor). Transações de escrita **curtas**. A reindexação grava um livro por transação.

### 5.3 Integridade do banco (decisões de Newt confirmando)

| Tema | Proposta de Hefesto | Dono do detalhe |
|---|---|---|
| Modo de journal | **WAL** (fecha: DATA-MODEL 7.1). Gravado no arquivo; reafirmar ao abrir, pois a cópia de `VACUUM INTO` volta em `delete`. Nunca em pasta de rede nem sincronizada. | Newt (fechado) |
| `synchronous` | `FULL` em toda conexão (fecha, Newt mediu ~0,6 ms por commit). Evita perder uma nota em queda de energia; `NORMAL` pode perder os últimos commits sem corromper. | Newt (fechado) |
| `busy_timeout`, `recursive_triggers` | 5000 ms; `OFF` (os gatilhos `touch` fazem `UPDATE` na própria tabela), em toda conexão | Newt (fechado) |
| Escrita | `BEGIN IMMEDIATE`; uma transação por livro na indexação | Hefesto e Newt (fechado) |
| Identidade do arquivo | `application_id = 0x414C4558` ("ALEX") e `user_version` = versão do esquema; recusar banco de outro `application_id` ou de versão mais nova (decisão D6) | Newt (fechado) |
| Chaves estrangeiras | `ON` **por conexão** (vem desligado por padrão); cascata na remoção de livro; `PRAGMA foreign_key_check` na verificação de backup. | Newt (fechado) |
| Migrações | Scripts SQL numerados e embutidos, executor próprio pequeno, tabela `schema_migration` + `user_version`. Antes de migrar: `VACUUM INTO` para `dados\migracoes\pre-migration-v<de>-to-v<para>-<data>.db`, validado por `integrity_check` (se não copiar, **não migra**); guarda as 3 últimas. Cada migração é atômica; falha deixa o banco na versão anterior e o app informa e fecha. **Sem scripts "down"**: reverter = restaurar a cópia. Banco de versão mais nova: recusar abrir. | Newt (fechado) |
| Verificação | `PRAGMA quick_check` na abertura (barato); `integrity_check`, `foreign_key_check` e o `integrity-check` do FTS5 na cópia ao criar e ao verificar backup. | Newt (fechado) |
| Transações compostas | Seção 2.7, regra 1. | Hefesto |
| Encerramento | Ao fechar: salvar posição pendente, esperar gravações em curso (até 5 s), `PRAGMA wal_checkpoint(TRUNCATE)` e fechar conexões. | Hefesto |

Critério de aceite 6 ("nenhum dado perdido ao reabrir") ganha teste de **morte do processo** (8.5, linha 6).

### 5.4 Backup (RF-025, DEC-005)

**Formato:** um único arquivo `ALEXANDRIA-AAAA-MM-DD-HHmm.alexandria-backup`, que é um ZIP (`System.IO.Compression`, sem pacote novo; ZIP64 cobre acima de 4 GB). Conteúdo:

```
manifesto.json     { formato:1, versaoApp, versaoEsquema, criadoEm, contagens{livros,destaques,notas,marcadores}, arquivos[{caminho,tamanho,sha256}] }
alexandria.db      snapshot CONSISTENTE do banco
livros/<id>/<nome>.pdf   cópia dos PDFs (sem recompressão: PDF já é comprimido; ZIP em modo "armazenar" para os .pdf, deflate para o .db e o manifesto)
```

**Criação (sem corromper):**

1. Verificar destino: pasta existe, é gravável, espaço livre ≥ tamanho estimado + margem (a tela de backup mostra "destino, tamanho e Cancelar").
2. Gerar o snapshot do banco com o banco **em uso**, por **`VACUUM INTO`** (escolha de Newt, medida: 785 MB em 1,8 s; a API `BackupDatabase` fica como alternativa, **[A verificar no G5]**). A cópia sai sem -wal/-shm e preserva `user_version` e `application_id`; checar `integrity_check`, `foreign_key_check` e FTS na **cópia** e abortar se falhar. **Nunca copiar o arquivo `.db` com o app aberto** (pode faltar o -wal, resultando em cópia inconsistente).
3. Escrever o ZIP em `<destino>\<nome>.partial` (arquivo temporário no próprio destino), calculando SHA-256 de cada entrada.
4. **Verificar:** reabrir o `.partial`, reler cada entrada contra o manifesto (hash), abrir o `.db` extraído para `integrity_check`.
5. **Renomear** `.partial` para o nome final (atômico). Gravar o último backup em `config.json`. Aviso com caminho completo e "Mostrar na pasta".
6. **Cancelar** (tela `estante-backup`: "Cancelar apaga o arquivo incompleto"): cancela o token, fecha o ZIP e apaga o `.partial`. Falha em qualquer etapa também apaga o `.partial`. O erro de backup tem estado a desenhar (A-04). [SUBSTITUÍDO em 2026-12-12: o erro de backup está entre os 55 estados aprovados.]

O manifesto também registra `ausentes` (PDF listado no banco e ausente no disco: o backup **conclui com aviso**, D3) e o SHA-256 do banco. Em destino FAT32 (arquivo máximo de 4 GB) o app avisa e recusa se o pacote passar disso. Durante o backup, o app continua utilizável; gravações novas depois do snapshot **não** entram no backup (o snapshot é um instante). Os PDFs só crescem por importação; para não gerar backup incoerente, o backup **bloqueia novas importações e remoções** enquanto roda (proposta; botão de importar desabilitado com o motivo escrito, regra do campo desabilitado de receitas.md).

#### Estado de implementação do 5.4 (E6-1 e E6-2, 2026-12-12)

| Item do 5.4 | Situação | Onde |
|---|---|---|
| Arquivo `ALEXANDRIA-AAAA-MM-DD-HHmm.alexandria-backup` (ZIP) | IMPLEMENTADO. Se o nome já existir, ganha sufixo `-2`, `-3`... (limite 9999) | `NomeDoBackup`, `CriarBackup` |
| `manifesto.json` com `formato`, `versaoApp`, `versaoEsquema`, `criadoEm`, `contagens`, `arquivos` | IMPLEMENTADO | `ManifestoDoBackup` |
| `ausentes` (PDF listado no banco e ausente no disco; backup conclui com aviso, D3) | IMPLEMENTADO | idem |
| `divergentes` (PDF cujo hash não confere com o banco) | **EXTENSÃO** não prevista aqui: o backup continua e a lista vai ao manifesto e ao aviso. Pendente de ratificação (9.6) | `ManifestoDoBackup.Divergentes` |
| SHA-256 do banco | IMPLEMENTADO como entrada `alexandria.db` dentro de `arquivos` (não há campo `sha256` avulso) | `ManifestoDoBackup` |
| Snapshot por `VACUUM INTO`, com `integrity_check`, `foreign_key_check` e FTS na cópia | IMPLEMENTADO. O snapshot fica em pasta própria em `temp\`, **não** no destino. O DATA-MODEL 6.1 dizia "arquivo temporário na pasta de destino": divergência a ratificar | `BancoDeDadosSqlite`, `CriarBackup` |
| Banco ocupado no snapshot | IMPLEMENTADO: até 3 tentativas (`TentativasDoSnapshot`), cada uma com busy de 5 s e pausa crescente de 250 ms. **Pelo código, o pior caso fica em torno de 15 s**; o relatório do E6-2 dizia ~50 s. Divergência a confirmar | `BancoDeDadosSqlite` |
| Escrita em `<nome>.partial` (reserva com CreateNew, releitura, fsync) e renomeação sem sobrescrever | IMPLEMENTADO (E6-2). Renomeação: 4 tentativas, pausa de 100 ms x tentativa, só para violação de compartilhamento | `CriarBackup`, `MovedorAtomico` |
| Verificação antes da renomeação: reabrir o pacote, SHA-256 por entrada, CRC-32, banco extraído com `integrity_check`, `foreign_key_check`, FTS, `application_id` e `user_version` | IMPLEMENTADO (E6-2) | `VerificadorDeBackup`, `LeitorDePacote` |
| Cancelar e falhar apagam o `.partial`; depois da renomeação, cancelar não desfaz (sucesso) | IMPLEMENTADO (E6-2). Cancelamento por `OperationCanceledException`; `VACUUM INTO` é interrompido por `sqlite3_interrupt` | `CriarBackup`, `BancoDeDadosSqlite` |
| Espaço livre antes de gravar; `backup_sem_espaco` com bytes necessários e livres | IMPLEMENTADO. Os bytes vão no `DetalheDoErro` só quando são conhecidos | `CriarBackup`, `DetalheDoErro` |
| FAT32: recusa se o pacote passar de 4 GB | IMPLEMENTADO, **só para volume cujo sistema de arquivos seja exatamente `FAT32`** (exFAT não é recusado). Erro `backup_destino_invalido`, subcausa `ArquivoGrandeDemaisParaOVolume` | `CriarBackup` |
| Bloqueio de importar e remover durante o backup | IMPLEMENTADO (E6-5), com editar metadados também bloqueado (DEC-036). Ler e anotar continuam | `Guardas/*`, `CoordenadorDeBackup` |
| Gravar "último backup" em `config.json`; aviso com "Mostrar na pasta" | IMPLEMENTADO no serviço (`IConfiguracaoLocal.Atualizar`). Falha ao gravar o config não derruba o backup (vai ao log). "Mostrar na pasta" na tela **não verificado** no app real (9.6) | `ServicoDeBackup` |
| Destino dentro da pasta do aplicativo | IMPLEMENTADO: recusado com subcausa `DentroDoAplicativo` | `CriarBackup` |

### 5.5 Restauração (sem corromper, atômica)

#### Estado de implementação do 5.5 (E6-3 a E6-5, 2026-12-12)

| Passo do 5.5 | Situação |
|---|---|
| 1. Inspecionar | IMPLEMENTADO (E6-3). Recusa, com `restauracao_backup_mais_novo`, `restauracao_formato_desconhecido`, `restauracao_nao_e_backup`, `restauracao_arquivo_vazio` e `restauracao_manifesto_invalido`, conforme o caso. Recusa `dados.anterior` pendente **antes** de ler o pacote (`restauracao_anterior_pendente`). Devolve só contagens (não títulos) |
| 2. Preparar em `temp\restauracao-<guid>\dados\` | IMPLEMENTADO (E6-3). **SUBSTITUÍDO** em um ponto: o 5.5 pedia "conferir que cada livro do banco tem seu PDF". Agora um livro sem PDF é aceito **só se o próprio backup o registrou em `ausentes`** (D3). Livro sem PDF e sem esse registro faz o pacote ser recusado (`restauracao_pacote_corrompido`). PDF extra no pacote é recusado. Migração do esquema antigo acontece só na cópia. Cancelar ou falhar apaga a área. Órfãs sem diário e com mais de 1 h são varridas |
| 3. Diário e reinício | IMPLEMENTADO (E6-4, E6-5). Diário JSON estrito, versão 1, com selo SHA-256 (`DiarioDaRestauracao`). Estados: `Preparando`, `ProntoParaTrocar`, `Trocando`, `Trocado`, `Concluido`, `Revertendo`, `Falhou`. Reinício real pelo `IReiniciadorDoApp`: o novo processo **espera o antigo terminar** (até 30 s, variável `ALEXANDRIA_REINICIO_AGUARDAR_PID`) antes de adquirir a instância única. **SUBSTITUI** a alternativa de soltar o mutex antes de iniciar o novo (DEC-034). Ao partir, a interface fecha o leitor e guarda o que precisa antes de reiniciar |
| 4. Troca na partida | IMPLEMENTADO (E6-4). A ação vem de `MaquinaDaRecuperacao`: função pura com 10 ações, que decide **pelo disco** (existência de `dados`, `dados.anterior` e da área) e usa o diário só para saber de onde a execução anterior parou. Roda como primeira etapa da partida, depois da instância única e antes de qualquer conexão com o banco; só mexe em `dados\` quando `IPosseDaInstancia.EhPrimeira`. Antes de apagar `dados.anterior`, o banco novo passa por `quick_check`, `foreign_key_check`, hash e contagens. Hash dos PDFs só se a soma dos PDFs for até 2 GiB (`LimiteDeHashDosPdfsEmBytes`); acima disso, só o tamanho. O banco é sempre verificado por hash |
| 5. Falha durante a troca | IMPLEMENTADO: `Reverter` devolve `dados.anterior` e `RestaurarAnterior` cobre o caso sem `dados`. `dados.anterior` **não** é oferecido como "desfazer" (D4) |
| 6. Resultado "Restaurado: N livros" | IMPLEMENTADO como aviso persistente em `avisos\restauracao.json`, com desfecho `Restaurado`, `NaoRestaurado` ou `Ambiguo`. `Ambiguo` (`restauracao_estado_ambiguo`) significa: a biblioteca foi aberta, nada foi apagado, e a tela não pode prometer que os livros foram mantidos. O texto da tela foi desenhado em 12/12 |
| Falha de partida | `FalhaDePartida` com `RestauracaoIrrecuperavel` e `PastaDeResgate` (`DadosAnterior`, `AreaDaRestauracao` ou `Nenhuma`). Não cria banco vazio |

Políticas que o 5.5 não fixava e o código fixa (DEC-039): `dados.anterior` pendente **recusa** a restauração, e não a substitui; a renomeação na troca tenta 6 vezes, com espera crescente a partir de 100 ms, quando o Windows diz "arquivo em uso"; só vale a restauração "pronto" mais recente; área com junction é recusada.

#### Fluxo original do 5.5 (texto mantido)

Fluxo (tela `estante-restaurar`: caminho, contagens atual x backup, "Isso não pode ser desfeito.", "Fazer backup antes", Cancelar com foco, Restaurar):

1. **Inspecionar** o arquivo escolhido: é ZIP? tem `manifesto.json`? `formato` e `versaoEsquema` ≤ os do app (backup de app mais novo é recusado com mensagem)? Contagens para a tela.
2. Depois do "Restaurar": **preparar em área separada** `temp\restauracao-<guid>\dados\` (mesmo volume que `dados\`): extrair, **verificar cada hash** do manifesto, abrir o `.db` extraído com `integrity_check`, aplicar migrações se o esquema do backup for mais antigo, conferir que cada livro do banco tem seu PDF. Progresso e cancelamento até aqui sem tocar nos dados atuais.
3. Gravar o **diário** `temp\restauracao-<guid>\diario.json` com estado `pronto-para-trocar` e **reiniciar o app** (a troca acontece antes de abrir o banco, sem nenhum arquivo aberto).
4. No início seguinte, a **rotina de recuperação** lê o diário e faz a troca por renomeações na mesma unidade: `dados` para `dados.anterior`, depois `restauracao-<guid>\dados` para `dados`; marca o diário como `trocado`. Se o app morrer entre as duas renomeações, a rotina vê `dados` ausente e `dados.anterior` presente e completa (ou desfaz) a operação. Cada estado do diário tem teste.
5. Abre o banco restaurado, confere `quick_check`; só então apaga `dados.anterior` e o diário. **Se qualquer passo falhar, restaura `dados.anterior`** e mostra erro. `dados.anterior` serve apenas para recuperação de falha; **não é oferecido como "desfazer"** (o G3 diz "não pode ser desfeito", DEC-013).
6. O resultado ("Restaurado: N livros") **não está desenhado** (A-03). [SUBSTITUÍDO em 2026-12-12: desenhado no conjunto de 55 estados aprovado; ver a tabela de estado do 5.5, passo 6.]

Por que reiniciar o app: trocar arquivos de banco e a pasta de livros com conexões e o WebView2 abertos é o cenário clássico de corrupção e de "arquivo em uso". Reiniciar é o caminho mais simples e mais seguro; custa uns segundos.

Fora da restauração, o **backup automático do banco antes de uma migração** (5.3) também usa `IBancoDeDados.CriarSnapshotAsync` e guarda um arquivo em `dados\migracoes\` (mantém os 3 mais recentes, proposta).

---

## 6. Segurança e privacidade

### 6.1 Nada sai da máquina (RNF-002)

- O app **não tem** código de rede: sem telemetria, sem verificação de atualização própria, sem HTTP. Teste: busca por referências a `HttpClient`, `System.Net.Sockets` e `WebRequest` nos assemblies do produto falha o build (8.1).
- O WebView2 é bloqueado para qualquer origem que não seja a do viewer e a de livros (6.2). Não há navegação externa.
- **Ressalva honesta [VERIFICADO na doc da Microsoft]:** o **WebView2 Runtime Evergreen atualiza-se sozinho** pelos serviços da Microsoft (mesmo mecanismo do Edge). É tráfego do runtime, fora do controle do app, e a fonte da correção de segurança (6.7). Também se deve desligar a verificação de reputação (SmartScreen) do WebView2 (`IsReputationCheckingRequired = false`, **[NÃO VERIFICADO]** o nome exato da propriedade na versão 1.0.4370.26). O gestor deve ser informado dessa ressalva na documentação de entrega (G7).
- IA e Obsidian: fora do MVP; quando entrarem, qualquer envio de conteúdo exige ação explícita (RNF-002 e restrições do whitepaper).

### 6.2 Isolamento do viewer

- CSP restritiva (3.3) e PDF.js com `enableScripting:false` e `isEvalSupported:false`.
- `NavigationStarting`: cancelar qualquer navegação fora de `https://viewer.alexandria.local/`. `NewWindowRequested`: `Handled=true` e cancelar. `PermissionRequested`: negar tudo. `DownloadStarting`: cancelar. `WebResourceRequested` com filtro `*`: bloquear toda requisição cujo host não seja um dos dois hosts virtuais.
- Sem objetos de host; só mensagens JSON validadas (3.2). O viewer não recebe caminhos; recebe uma URL de documento autorizado pelo host.
- Links dentro do PDF (anotações `Link`) **não** abrem navegador no MVP: o viewer os desativa (`externalLinkTarget` desligado). Abrir link externo seria ação explícita do usuário com confirmação, e não está no escopo aprovado.
- O processo de extração (4.3) é a segunda fronteira: o parser nativo de PDF não roda no processo que tem as notas do usuário.

### 6.3 Dados do usuário em repouso

Notas e destaques ficam em texto no SQLite em `%LocalAppData%`, protegido pelas permissões do perfil do Windows. **Criptografia do banco: fora do MVP** (sem requisito; cifrar o SQLite exigiria outro motor ou extensão, nova dependência). Registrado como limite, não como falha.

### 6.4 Entrada do usuário na busca FTS5

A consulta FTS5 crua dá erro de sintaxe com `C++`, `"aspas`, `a-b`, `AND`, `(`, `-pagina`, `coluna:texto`, `*`, `OR` (POC-2 achado 3). Regras do `IConstrutorDeConsultaFts` (função **pura**, 100% coberta por testes):

1. Cortar o texto digitado em no máximo 200 caracteres; separar em termos por espaço; descartar termos vazios; **no máximo 12 termos**.
2. Cada termo vira uma **string entre aspas duplas**, com aspas internas dobradas. Operadores (`AND`, `OR`, `NOT`, `NEAR`), `*`, `^`, `:`, `-`, parênteses ficam inertes dentro das aspas.
3. Frase literal: se o usuário digitar entre aspas duplas, o trecho vira **uma frase** (aspas dobradas por dentro).
4. Combinação: termos em **AND** (propostas em Q-03: prefixo no último termo).
5. Termo que, depois do tokenizador, vira vazio (só pontuação) é descartado; consulta vazia devolve "sem resultados" sem chamar o banco.
6. **Nunca** concatenar o texto do usuário no SQL: o parâmetro vai ligado, e a expressão `MATCH` é montada só pelo construtor. Colunas e nomes de tabela são constantes.
7. A mesma regra vale para a busca de título/autor na estante (parâmetro ligado, `LIKE` com escape de `%`, `_`, `\`, ou coluna normalizada, Newt).

Testes (8.1): lista de entradas hostis (as do PoC-2 mais `NEAR(`, `"" ""`, `\`, NUL, emoji, 10.000 caracteres) que **nunca** produzem exceção e **nunca** retornam páginas de outro livro.

### 6.5 Caminhos de arquivo (path traversal)

Toda operação em arquivo passa por `IArmazenamentoArquivos` (2.7). Regras:

1. O banco só guarda caminhos **relativos** à pasta de dados. `ResolverCaminho` faz `Path.GetFullPath(Combine(raiz, relativo))` e exige que o resultado **comece pela raiz canônica + separador**. Falha com `CaminhoInvalidoException` (logada sem o caminho).
2. Rejeitar `..`, caminho rooted ou com unidade, UNC, `:` (fluxos alternativos NTFS e `C:`), prefixos `\\?\`, nomes reservados, caracteres de controle.
3. Rejeitar **pontos de reanálise** (junction e symlink) dentro da pasta de livros: `FileAttributes.ReparsePoint` no arquivo e nas pastas.
4. O nome do arquivo importado (do usuário/da origem) só é usado depois da sanitização (4.1). A pasta do livro é o GUID gerado pelo app, **nunca** texto do usuário nem do PDF.
5. O mapeamento de host virtual do WebView2 aponta só para `dados\livros`, e só serve o que o host autorizou ao abrir o livro. O viewer não monta caminhos.
6. Backup/restauração: entradas do ZIP com `..` ou caminho absoluto são **rejeitadas** (zip-slip); só se extrai para a área de restauração, e cada nome é validado antes da extração.
7. "Mostrar na pasta" abre o Explorer só em caminhos resolvidos por `ResolverCaminho` ou escolhidos pelo gestor.

Teste (8.2): `ResolverCaminho` com uma tabela de ~30 entradas hostis; ZIP malicioso com `..\..\x`; junction criada em temp.

### 6.6 Logs (RNF-014)

Serilog em arquivo (`logs\alexandria-AAAAMMDD.log`), nível `Information`, retenção de 14 dias, limite de 10 MB por arquivo. **Regras de conteúdo [RECOMENDAÇÃO]:**

- **Nunca** registrar: texto de livro (extração, citação, nota, trecho de busca), **termos buscados**, título, autor, nome do arquivo, caminho absoluto, senha ou segredo.
- Pode registrar: `LivroId`, códigos de erro, contagens, tempos, versões, classe de PDF, nome do tipo da exceção, pilha.
- Mensagens de exceção do .NET costumam trazer o caminho (`FileNotFoundException`). Um **filtro de saneamento** no pipeline do Serilog troca caminhos por `<caminho>` antes de gravar. Teste: provocar uma exceção com caminho de nome único e verificar que ele **não** aparece no arquivo de log (8.2).
- O nível `Debug` não está disponível na UI; só por `config.json`, e **mesmo assim sem conteúdo**.
- Falha geral (`DispatcherUnhandledException`, `UnobservedTaskException`, `AppDomain.UnhandledException`): registra e mostra diálogo genérico sem detalhe técnico do conteúdo.
- O worker de extração só escreve no canal; seu `stderr` é capturado e passa pelo mesmo filtro.

### 6.7 Atualização do WebView2 e do PDFium

| Componente | Como é atualizado | Risco e prática |
|---|---|---|
| **WebView2 Runtime** | **Evergreen**, automático pela Microsoft **[VERIFICADO]**. O app novo usa a versão nova na próxima inicialização; um app em execução contínua mantém a antiga (a doc alerta para implicações de segurança). | O app trata `NewBrowserVersionAvailable` avisando "Há uma atualização de segurança do leitor; reinicie quando puder". Teste de compatibilidade contra o canal Canary do WebView2 de vez em quando (a doc recomenda), antes de cada release. |
| **Microsoft.Web.WebView2 (SDK)** | Pacote NuGet fixado (1.0.4370.26 estável; há 1.0.4392-prerelease). | Atualizar a cada release do app, com a regressão do viewer. |
| **PDF.js** | Vendorizado (3.3). | Acompanhar avisos de segurança do PDF.js; atualizar com regressão. |
| **PDFium (binário nativo)** | `bblanchon.PDFium.Win32` **fixado em versão exata** (hoje 160.0.8193; publica builds semanais). | PDFium recebe correções de segurança com frequência (PoC-2). Política: **checar a cada release do app** e atualizar para a versão estável mais recente que passe a regressão da amostra; reunir os avisos de licença (7(a)). Sem atualização automática. |
| **PDFiumCore (wrapper)** | NuGet **exato** (`[157.0.8100]`). **Armadilha (7a):** o NuGet lista `4688.0.0` como "mais recente" por ordem de versão, mas é a numeração antiga. Fixar com versão exata e comentário no `Directory.Packages.props`. | O wrapper está atrás do binário (157 x 160); testado compatível em 3 livros com o binário 160 (PoC-2 A4.10). Rodar a bateria completa antes de subir. |
| **.NET** | Autocontido: o runtime vai junto, sem atualização automática. | Rebuild/redistribuição a cada patch de segurança do .NET (a cada release). |

---

## 7. Decisões que exigem aprovação do gestor

### 7(a) Biblioteca de extração e wrapper PDFium

**Fatos [MEDIDOS] (PoC-2 adendo, 16 livros):** PDFium 157 extraiu as 6.328 páginas em 14,9 s (426 páginas/s), pico de 59 MB; PDFium 110 (Docnet) 29,4 s; PdfPig layout 75,9 s e 116 MB; PdfPig bruto inviável (10% das palavras hifenizadas). Qualidade do PDFium: 99,4% a 100% do vocabulário contra o xpdf.

| | **Recomendada: PDFiumCore + binário bblanchon, ambos fixados** | Docnet.Core 2.6.0 | Só PdfPig (layout) |
|---|---|---|---|
| Versões | PDFiumCore **157.0.8100** (15/10/2026) + `bblanchon.PDFium.Win32` **160.0.8193** (30/11/2026) ou 157.0.8100 (a decidir no E1; ver nota) | 2.6.0 (04/09/2023), parado há 3 anos | 0.1.16 estável (22/08/2026); alfa 0.1.17 |
| Binário PDFium | 157/160 (2026) | **110.0.5445** (2023) | nenhum (100% .NET) |
| Licença do pacote | Apache-2.0 **[VERIFICADO nos .nuspec, NuGet API, 2026-12-07]** | MIT (PoC-2) | Apache-2.0 **[VERIFICADO no nuspec]** |
| Qualidade e velocidade | Melhor; 2,5 a 5 vezes mais rápido que PdfPig layout | Mesma qualidade; metade da velocidade | Aceitável (369 x 378 de 384 consultas); 2,5 a 5 vezes mais lento, o dobro da RAM |
| Segurança do binário | Atual; política de atualização por release (6.7) | **Vulnerável por idade**: binário de 2023 (não verifiquei CVEs específicas) | Sem código nativo (superfície menor), mas parser próprio menos testado em arquivos hostis (**[NÃO VERIFICADO]**) |
| ARM64 | `bblanchon.PDFium.Win32` traz win-arm64; PDFiumCore não declara (PoC-2) | Não | Sim (gerenciado) |
| Esforço | ~60 linhas de camada própria (PoC-2) + política de versões + avisos de licença | Menor | Menor ainda; mas é o plano B, não o principal |
| Reversibilidade | Alta: tudo atrás de `IExtratorTexto` | Alta | Alta |

**Impacto:** a escolha afeta E2 e E5 (importação e busca), a segurança (superfície de ataque) e a licença redistribuída. Nenhuma outra camada muda se for revertida.

**Notas importantes:**

1. **Armadilha de versão [VERIFICADO na API do NuGet, 2026-12-07]:** o NuGet lista `PDFiumCore 4688.0.0` como a maior versão, mas pertence à numeração antiga do projeto (a série `4xxx` precede a `113.x` de março de 2023 e a atual `157.x`; as datas dessas versões antigas aparecem como 1900 no índice e o nuspec dela traz o binário embutido, sem dependência do bblanchon). **Fixar sempre com versão exata** (`[157.0.8100]`), nunca com faixa nem `*`.
2. **Colisão de `pdfium.dll`:** Docnet.Core e bblanchon entregam o mesmo caminho `runtimes\win-x64\native\pdfium.dll`; um sobrescreve o outro em silêncio (PoC-2 A2). **Um só wrapper por executável**; o teste de build confere o tamanho/versão da DLL.
3. **Qual binário:** 157 (testado com o wrapper em 16 livros) ou 160 (testado em 3 livros, texto byte a byte igual). **[RECOMENDAÇÃO]** começar com o par testado completo (157/157) e subir para o 160 no E1 só se a bateria completa passar. Quem decide é a regressão, não a data.
4. **Licenças:**
   - **PDFium upstream [VERIFICADO, `pdfium.googlesource.com`, arquivo LICENSE, 2026-12-07]:** o arquivo traz um cabeçalho de licença estilo BSD de 3 cláusulas ("Copyright 2014 The PDFium Authors") e o texto da **Apache License 2.0**. A PoC-2 chamou de "BSD-3-Clause" e depois corrigiu para Apache-2.0 nos pacotes. **Conclusão:** permissivas; a redistribuição exige manter os avisos. **Não verificado:** a lista completa de licenças de terceiros que o binário embutido carrega (libpng, FreeType, zlib, libjpeg-turbo, lcms, openjpeg, ICU etc., listadas pelo `LICENSE` do Docnet na PoC-2). O pacote `bblanchon.PDFium.Win32` **não traz arquivo de licença** (PoC-2). **Ação:** reunir e distribuir um arquivo `AVISOS-DE-TERCEIROS.txt` com todos os textos antes do primeiro instalador, com conferência jurídica se houver distribuição a terceiros.
   - **Fontes Liberation do pdfjs-dist [PARCIALMENTE VERIFICADO, em CONFLITO]:** o repositório oficial da Liberation Fonts declara **SIL Open Font License 1.1** **[VERIFICADO, github.com/liberationfonts, 2026-12-07]**. A PoC-1 leu o pacote `pdfjs-dist 6.5.438` e reportou que ele traz Liberation sob "acordo Red Hat, licença GPL com exceção de incorporação em documentos". As duas informações não batem; provavelmente a versão embutida no PDF.js é antiga (1.x, GPL com exceção). **Status: NÃO RESOLVIDO.** Ação no primeiro incremento do E3: ler o `LICENSE_LIBERATION` do pacote exato. Saídas: (i) se for GPL com exceção, distribuir as fontes como arquivos de dados separados e com aviso (suficiente para uso pessoal), ou (ii) não distribuir `standard_fonts` e deixar o PDF.js cair nas fontes do Windows para PDFs sem fonte embutida (a amostra tem fontes embutidas na maioria, **[HIPÓTESE]**: testar). **Risco só existe se o instalador for entregue a terceiros**; para o uso pessoal do gestor não há redistribuição.
   - **WebView2:** o **SDK** (`Microsoft.Web.WebView2` 1.0.4370.26) tem `LICENSE.txt` estilo BSD de 3 cláusulas da Microsoft **[VERIFICADO na PoC-1 lendo o pacote; o nuspec confirma `license type="file"`]**. O **runtime** é redistribuível pelos instaladores oficiais (bootstrapper de ~2 MB e instalador standalone, que a Microsoft documenta embutir no instalador do app **[VERIFICADO, learn.microsoft.com/microsoft-edge/webview2/concepts/distribution, página atualizada em 2026-10-02]**). **O EULA do runtime não foi lido: NÃO VERIFICADO.** Ação: ler no G5 e registrar.
   - **PdfPig 0.1.16:** Apache-2.0 **[VERIFICADO no nuspec]**.

### 7(b) TargetFramework: .NET 10 LTS ou .NET 11

**Verificado [dotnet.microsoft.com/platform/support/policy/dotnet-core, consultada em 2026-12-07]:**

| Versão | Tipo | Lançamento | Fim do suporte |
|---|---|---|---|
| .NET 8 | LTS | 14/11/2023 | **10/11/2026 (já encerrado)** |
| .NET 9 | STS | 12/11/2024 | **10/11/2026 (já encerrado)** |
| **.NET 10** | **LTS** | 11/11/2025 | **14/11/2028** |
| **.NET 11** | **STS** | **10/11/2026** | **14/11/2028** |

Também **[VERIFICADO]** na mesma página: LTS recebe três anos de suporte gratuito; STS, dois. **Os dois terminam na mesma data (14/11/2028)**: escolher .NET 11 não compra menos nem mais tempo de suporte.

Ambiente **[VERIFICADO na máquina]**: só o SDK 11.0.100 está instalado; os runtimes de área de trabalho são 10.0.15 e 11.0.0. As PoCs compilaram e rodaram em `net11.0` e `net11.0-windows`. **Não** testei `net10.0-windows` com o SDK 11 (a PoC-1 e a PoC-2 dizem o mesmo).

**Sistemas suportados [VERIFICADO, github.com/dotnet/core release-notes 10.0 e 11.0 `supported-os.md`]:** Windows 11 (24H2, 25H2, 26H1...), Windows 10 apenas nas linhas `21H2 (E)`, `21H2 (IoT)`, `1809 (E)` e `1607 (E)`, arquiteturas x64, x86 e Arm64. **A versão 22H2 do Windows 10 não aparece na tabela** (as siglas "(E)" e "(IoT)" não são definidas na página). A DEC-004 fixa Windows 10 22H2 ou superior e as PoCs rodaram nele (build 19045). O fim do suporte do próprio Windows 10 é conhecimento prévio e **não foi verificado nesta sessão**. Registrado como risco R-03.

| | **Recomendada: `net10.0-windows` (LTS)** | `net11.0-windows` |
|---|---|---|
| Alinhamento com o aprovado | É o que o whitepaper e o PLANNING disseram ("direção", G2) | Mudança de direção; precisa de aprovação como esta |
| Janela de suporte | Até 14/11/2028 | Mesma data |
| Atrito hoje | SDK 11 compila para net10 **[NÃO VERIFICADO]**; pode exigir baixar o pacote de alvo net10 uma vez (internet). Pacotes `Microsoft.*` 11.0.0 declaram grupo net10.0 (Microsoft.Data.Sqlite 11.0.0, **[VERIFICADO no nuspec]**) | Zero: é o que está instalado e testado |
| Coerência de pacotes | Preferir a linha 10.x dos pacotes `Microsoft.Extensions.*` quando existir **[a confirmar no E1]** | Linha 11.x |
| Fim do ciclo | Migrar para o LTS seguinte antes de 14/11/2028 | Migrar antes de 14/11/2028, no mesmo prazo |

**Recomendação [RECOMENDAÇÃO]:** `net10.0-windows`, **condicionada** ao incremento E1-1: um projeto WPF vazio compilando para `net10.0-windows` com o SDK 11.0.100 (via `global.json` com `rollForward: latestFeature`) e rodando. Se não compilar sem instalar outro SDK, **cair para `net11.0-windows`**, que é seguro (suporte idêntico) e já está provado. **O gestor decide**, porque trocar de alvo muda o texto do whitepaper. Como as PoCs são descartáveis, não há migração de código.

Publicação **autocontida** (runtime junto) em ambos os casos (7(e)), o que torna irrelevante qual runtime está instalado na máquina do usuário.

### 7(c) Dapper x EF Core

| | **Hefesto: Microsoft.Data.Sqlite + Dapper** | EF Core (SQLite) | Newt |
|---|---|---|---|
| Dependências novas | Dapper 2.1.100 (Apache-2.0 **[VERIFICADO]**) | Microsoft.EntityFrameworkCore.Sqlite 11.0.0 (+ conjunto grande de assemblies) | **De acordo** (DATA-MODEL seção 8): Microsoft.Data.Sqlite + Dapper para consultas e CRUD, ADO puro nos laços quentes (gravar milhares de páginas), no backup e no migrador; EF Core não. Aceita ADO puro se o gestor preferir zero dependência nova. |
| Tamanho do modelo | ~7 tabelas; consultas simples | Sobrecapacidade (rastreamento de mudanças, LINQ) | |
| FTS5, `highlight()`, PRAGMAs, `BackupDatabase`, `VACUUM INTO` | SQL direto, natural | Exige SQL cru de qualquer forma; a parte mais importante do banco fica fora do ORM | |
| Migrações | Scripts SQL numerados, aplicados por um migrador próprio de ~100 linhas (Newt) | Ferramenta de migração do EF (conveniência), mas o FTS5 e gatilhos entram como SQL cru | |
| Tempo de inicialização | Menor (**[HIPÓTESE]**, não medido) | Maior (modelo e contexto) | |
| Quirks do SQLite | Tipos tratados à mão (`Guid` e `DateTimeOffset` como texto, com manipuladores de tipo) | Provedor SQLite já trata alguns; `DateTimeOffset` tem limitações conhecidas em ordenação **[NÃO VERIFICADO]** | |
| Testabilidade | Repositórios finos testados com SQLite real em arquivo temporário (8.2) | Idem, mais um contexto para configurar | |
| Alternativa mínima | **Só Microsoft.Data.Sqlite**, sem Dapper: zero dependência a mais, ~25% mais código de mapeamento. Válida se o gestor quiser o menor número de dependências. | | |

**Fechado com Newt:** sem divergência. Dapper depende de aval do gestor; os conversores (Guid v7 em texto minúsculo, tempo ISO em UTC, enums em texto) e o mapeamento `snake_case` são registrados e testados uma vez (`MatchNamesWithUnderscores`, **[A verificar no G5]**). **Recomendação:** Dapper por cima do Microsoft.Data.Sqlite, **sem EF Core**. Os pontos de dor do banco deste projeto (FTS5, backup, PRAGMAs, migração com virtual table) são justamente os que um ORM não cobre. Se Newt preferir EF Core, a interface `IUnidadeDeTrabalho` e os repositórios da seção 2.7 **não mudam**; só a implementação.

### 7(d) MVVM, logging, testes e lista de TODAS as dependências do MVP

Versões e licenças **[VERIFICADAS na API do NuGet, `api.nuget.org`, 2026-12-07]**, salvo onde marcado. "Última estável" = última versão sem sufixo de pré-lançamento. Nenhuma foi adicionada ao projeto (G4 não instala nada).

**Produção:**

| # | Pacote | Versão proposta | Licença | Projeto | Justificativa |
|---|---|---|---|---|---|
| 1 | Microsoft.Web.WebView2 | 1.0.4370.26 (estável; existe 1.0.4392-prerelease) | LICENSE.txt tipo BSD-3 da Microsoft (**PoC-1**, nuspec `type="file"`) | Desktop | Hospeda o PDF.js (decisão de G2/PoC-1). |
| 2 | Microsoft.Data.Sqlite | 11.0.0 (traz SQLitePCLRaw 3.0.5, Apache-2.0, e SQLite 3.53.4, domínio público, com **FTS5 habilitado**, PoC-2) | MIT | Infrastructure | Acesso ao SQLite; `BackupDatabase`. |
| 3 | Dapper | 2.1.100 | Apache-2.0 | Infrastructure | Mapeamento fino (7c). **Sujeito à aprovação.** |
| 4 | PDFiumCore | **[157.0.8100]** exata | Apache-2.0 | Infrastructure (usado pelo Extractor) | Extração (7a). |
| 5 | bblanchon.PDFium.Win32 | 157.0.8100 (dependência exata do 4) ou 160.0.8193 | Apache-2.0 (nuspec); sem arquivo de licença no pacote | Infrastructure | Binário nativo; avisos de terceiros (7a). |
| 6 | PdfPig | 0.1.16 (**id `PdfPig`**; **não** `UglyToad.PdfPig`, outro pacote) | Apache-2.0 | Infrastructure | Extrator alternativo; plano B sem nativo. |
| 7 | CommunityToolkit.Mvvm | 8.4.2 | MIT | Desktop | `ObservableObject`, comandos, geradores; menos código que Prism/ReactiveUI. Aprovável: é o padrão do PLANNING. |
| 8 | Microsoft.Extensions.DependencyInjection | 11.0.0 (ou 10.x se TFM net10, a confirmar) | MIT | Desktop | Contêiner de DI na raiz de composição. Sem `Microsoft.Extensions.Hosting` (não precisamos do host genérico). |
| 9 | Microsoft.Extensions.Logging.Abstractions | 11.0.0 (ou 10.x) | MIT | Application, Infrastructure | `ILogger<T>` nas camadas sem acoplar ao Serilog. |
| 10 | Serilog | 4.4.2 | Apache-2.0 | Infrastructure | Log estruturado, saneamento de caminhos por filtro. |
| 11 | Serilog.Sinks.File | 8.0.0 | Apache-2.0 | Infrastructure | Arquivo rotativo diário. |
| 12 | Serilog.Extensions.Logging | 11.0.1 (ou 10.x) | Apache-2.0 | Infrastructure | Liga o Serilog ao `ILogger` (traz `Microsoft.Extensions.Logging`, 11.0.0, MIT). |

**Teste:**

| # | Pacote | Versão proposta | Licença | Justificativa |
|---|---|---|---|---|
| 13 | xunit | 2.9.3 (alternativa: `xunit.v3` 4.0.4, Apache-2.0) | Apache-2.0 | Já decidido no whitepaper. v2 escolhida por estabilidade e compatibilidade com projetos WPF de teste. |
| 14 | xunit.runner.visualstudio | 4.0.2 | Apache-2.0 | Executor para `dotnet test`. |
| 15 | Microsoft.NET.Test.Sdk | 18.12.0 | MIT | Hospedeiro de testes. |
| 16 | coverlet.collector | 10.1.1 (opcional) | MIT | Cobertura de código. |

**Dependências avaliadas e NÃO adotadas:**

| Pacote | Motivo |
|---|---|
| FluentAssertions 8.11.0 | A licença é por arquivo (`type="file"`) e eu **não li**; a série 8 mudou de licenciamento segundo o meu conhecimento prévio (**NÃO VERIFICADO**). Usar `Assert` do xUnit. |
| NSubstitute 6.2.0 (BSD-3-Clause) | Fakes escritos à mão para as portas são pequenos e mais claros. Fora para reduzir dependências. |
| Microsoft.Extensions.Hosting | Host genérico não é necessário. |
| MediatR, AutoMapper, Polly, Newtonsoft.Json | `System.Text.Json` (no framework) cobre o JSON; os demais são supérfluos. |
| FlaUI / Playwright | Automação de UI externa; **recomendada opcional** só se o gestor aprovar mais uma dependência de teste (8.6). |
| Pacotes de instalador | Instalador é ferramenta de build, não dependência de runtime (7e). |

**Itens que NÃO são pacotes mas entram na entrega:** PDF.js `pdfjs-dist` 6.5.438 (Apache-2.0, **VERIFICADO na PoC-1**) vendorizado em `Viewer/pdfjs/`; WebView2 Runtime (instalado separadamente, 7e); fontes Bahnschrift e Segoe UI são do Windows e **não** são embarcadas (receitas.md). Se Bahnschrift faltar, o WPF cai em Segoe UI sem aviso (PoC-1 E); o design já tem o Plano B.

### 7(e) Distribuição

**Recomendação [RECOMENDAÇÃO]:**

1. **Publicação autocontida `win-x64`, em pasta** (não arquivo único: o PDFium, o `WebView2Loader.dll` e os arquivos do viewer não cabem num exe único sem extração em tempo de execução). Sem *trimming* (não suportado de forma segura para WPF). **ReadyToRun** é uma otimização opcional de inicialização, a medir (**[NÃO MEDIDO]**).
2. **Instalador por usuário** (sem administrador) em `%LocalAppData%\Programs\ALEXANDRIA\`, com atalho. Ferramenta de empacotamento a escolher no E7 (por exemplo Inno Setup; licença **não verificada**), sem entrar no produto. Verificar e instalar o **WebView2 Runtime** se faltar: usar o *bootstrapper* oficial de ~2 MB (cliente online) ou o instalador *standalone* (offline) **[VERIFICADO, doc da Microsoft]**; a detecção é pela chave `pv` do registro `EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}` (HKLM e HKCU) ou por `GetAvailableCoreWebView2BrowserVersionString`. A doc diz que a maioria dos Windows 10 já tem o runtime e que "uma pequena parte" não; o app também verifica ao iniciar e mostra uma mensagem clara com o link se não achar.
3. **Pasta portátil (zip):** é a mesma pasta publicada, útil para testes. Os dados continuam em `%LocalAppData%\ALEXANDRIA\`; "portátil de verdade" (dados ao lado do exe) fica fora do MVP.
4. **Evergreen** do WebView2 (não "Fixed Version": ~250 MB a mais e o gestor assumiria o patch de segurança). **[VERIFICADO]** a doc.
5. **MSIX:** descartado para o MVP (exige assinatura confiável; um certificado para uso pessoal é atrito).
6. **Assinatura de código:** sem certificado, o SmartScreen avisará. Para uso pessoal é aceitável; se houver distribuição a terceiros, comprar certificado (custo e decisão do gestor).
7. **Atualização automática do app:** fora do MVP. Atualizar = rodar o instalador novo por cima (os dados em `LocalAppData` ficam).

Impacto: E7. Tamanho do pacote autocontido **[NÃO MEDIDO]** (estimar no E1; em geral dezenas a algumas centenas de MB com o runtime desktop).

**Estado de implementação (E7-4, atualizado em 2026-12-14; lido nos scripts, no `.iss` e no código).** Decisões de origem: DEC-047 (distribuição), DEC-021 (itens "e" do G4) e aprovação do G5 de 2026-12-13 ("Sim, seguir"). Os números abaixo vêm de `memory/CURRENT_STATUS.md` (E7-4 partes A e B) e não foram reexecutados aqui.

*Implementado (conferido nos arquivos):*

- `tools/publicar.ps1`: publica `win-x64`, autocontido, em pasta (`artefatos\publicacao\Alexandria-<versão>-<data-hora>\`). Não publica por cima de pasta com arquivos. Aborta se `Alexandria` ou `Alexandria.Extractor` estiver em execução. ReadyToRun desligado (liga só com `-ReadyToRun`). `.pdb` fora do pacote (`-ManterSimbolos` mantém). Termina rodando `verificar-publicacao.ps1`.
- `tools/verificar-publicacao.ps1`: confere os arquivos obrigatórios da pasta e roda o Extractor da própria pasta com stdin vazio.
- `tools/gerar-avisos.ps1`, `tools/avisos-fixos.txt` e `THIRD-PARTY-NOTICES.txt` (raiz): o aviso é gerado do modelo e dos pacotes restaurados. O que não for lido de um arquivo sai como "NAO VERIFICADO" ou "TEXTO-PADRAO". `-Verificar` não grava.
- `tools/gerar-instalador.ps1` e `instalador/Alexandria.iss`: Inno Setup 6, por usuário (`PrivilegesRequired=lowest`, instalação em `{localappdata}\Programs\ALEXANDRIA`, `MinVersion=10.0.19045`, só x64). Desinstalação pergunta sobre `dados\` (padrão Não) e a silenciosa nunca apaga dados. Não baixa nem executa nada da internet. Códigos de saída 0 a 8 (cabeçalho do script).
- `tools/atualizar-manifesto-pdfjs.ps1`: existe e regrava o `MANIFESTO.sha256` do viewer. Não faz parte da distribuição; é a ferramenta de atualização do PDF.js (3.3).
- Extrator autocontido em `extractor\` (runtime duplicado): **+84,5 MB** no pacote. Publicação de teste: 236,4 MB, 825 arquivos (zip de ~103 MB).
- Testes de distribuição: em `tests/Alexandria.Infrastructure.Tests/Distribuicao/` (os 4 arquivos com referência aos scripts; 26 testes segundo o relato do E7-4 parte B).
- Versão provisória `0.1.0` em `Directory.Build.props`. A versão de entrega é decisão do G7.

*Não provado ou não feito:*

- **ReadyToRun não ativado.** Não há `PublishReadyToRun` em `src/` nem nos `.props`. Medição não feita (7(e) item 1 segue "[NÃO MEDIDO]").
- **Inno Setup 6 instalado pelo gestor.** Compilação do `.iss` **NÃO provada**. Diretivas marcadas "VERIFICAR NO ISCC": `x64compatible` (exige Inno Setup 6.3 ou mais novo), o padrão de `ForceCloseApplications` (fixado em "no") e o arquivo de idioma `BrazilianPortuguese.isl`.
- Instalar, atualizar por cima e desinstalar em máquina limpa: não feito.
- Tamanho do Setup: "~100 MB" é estimativa; não medida.
- `AppPublisher` ("ALEXANDRIA") e ícone do instalador: provisórios.
- WebView2 ausente: o `.iss` só mostra mensagem informativa (item 2 deste 7(e) prevê instalar pelo bootstrapper). Ver divergência em 9.8.
- Avisos de terceiros NÃO VERIFICADOS: LICENSE do PDFium e componentes do `pdfium.dll` 157, EULA do WebView2 Runtime, procedência das imagens `grao.png` e Madeira. `standard_fonts/` não é distribuída (DEC-026).
- Assinatura: o Setup e o `Alexandria.exe` não são assinados. O SmartScreen pode avisar no primeiro uso (item 6 deste 7(e)). Não verificado.

### 7(f) Arquitetura ARM64

**Recomendação [RECOMENDAÇÃO]: não suportar ARM64 nativamente no MVP; publicar só `win-x64`.**

Fatos: o .NET 10 e 11 suportam Arm64 no Windows **[VERIFICADO]**; o WebView2 tem instalador ARM64 **[VERIFICADO na doc]**; `bblanchon.PDFium.Win32` traz `win-arm64` (PoC-2); Docnet.Core não; o PDFiumCore **não declara** suporte ARM (PoC-2); a máquina do gestor é x64 e a DEC-004 é só "Windows 10 22H2 ou superior". **[VERIFICADO]** que a página de suportados lista que o emulador x64 roda no Windows 11 Arm64, então um app x64 poderia funcionar ali por emulação (não testado por nós; no Windows 10 ARM, **NÃO VERIFICADO**).

Mantemos a porta aberta: tudo nativo está atrás de `IExtratorTexto`, e há o extrator gerenciado PdfPig. Para ligar ARM64 depois: publicar `win-arm64`, trocar para o binário ARM64 do bblanchon (ou usar PdfPig layout) e passar a bateria. **Custo adiado**: matriz de testes e uma máquina ARM64 para validar (o gestor não tem, até onde consta).

### 7(g) Local dos dados

Ver 5.1. Alternativa (PDFs em `Documentos`) com os riscos descritos. **Decisão pedida:** `%LocalAppData%\ALEXANDRIA\` como padrão, com mudança de pasta fora do MVP. Newt sugeriu escolher a pasta no primeiro uso, com padrão `...\library`; adotou a estrutura `dados\` deste documento (DATA-MODEL 2.8). Para o MVP **recomendo sem escolha no primeiro uso** (menos uma tela não desenhada). Se D-03 indicar dezenas de GB, o `C:` pode não bastar e a escolha de pasta sobe de prioridade.

### 7(h) Seleção longa entre páginas

Ver 3.6. **Decisão pedida:** A (recomendada), B ou C.

### 7(i) Gaveta do painel abaixo de 1180 px

Ver 3.5. **Decisão pedida:** aceitar que a gaveta **empurre** a página em vez de cobri-la (recomendado), ou manter "cobrir" e arcar com o `WebView2CompositionControl` (taxa de quadros menor, sem anti-aliasing por padrão) ou com o painel em HTML. Pede-se o parecer de Orochi sobre a mudança visual. O spike E3-S1 mede antes de qualquer commit na tela final.

### 7(j) Normalização de indexação

Ver 4.6. **Decisão pedida:** MVP sem os passos 7 e 8 (cabeçalho espaçado e filtro de cabeçalhos), que entram juntos como melhoria. Aceitar que título de capítulo em maiúsculas espaçadas não seja achado.

### 7(k) Decisões de dados vindas de Newt (não repetem as letras a a j)

Dapper está em 7(c); a pasta de dados, em 7(g). As demais, com as **duas divergências abertas** marcadas.

| # | Decisão | Newt | Hefesto | Recomendação final | Impacto | Quando |
|---|---|---|---|---|---|---|
| D1 | **Remoção física com cascata** e **destino da nota ao excluir um destaque** (**divergência b**) | Remoção física. `note.highlight_id` `ON DELETE SET NULL`: a nota sobrevive como nota de página | Eu havia proposto que a nota saísse junto com o destaque | **Aceito a posição de Newt**: `SET NULL`, com confirmação na tela. Perder texto escrito pelo gestor em silêncio é pior que sobrar uma nota. A alternativa (apagar junto) é uma linha de esquema (`CASCADE`) e um texto de confirmação diferente | Esquema da migração 1 e uma tela de confirmação que Orochi ainda não desenhou (A-05) | **Agora** |
| D2 | PDF fica **órfão** em `livros\` no modo "só da biblioteca" | Aceitar; comando opcional lista os órfãos | Igual (o fluxo G3 já diz que o PDF continua na pasta) | Aceitar; o app não apaga sozinho; reimportar cria outra cópia em disco | Disco | **Agora** (já aprovado no fluxo) |
| D3 | **Backup com PDF ausente** no disco | Concluir com aviso e listar no manifesto | Igual | Concluir com aviso; recusar impediria proteger o resto | Comportamento do backup | G5 (antes do E6) |
| D4 | Destino de **`dados.anterior`** após restaurar | Apagar só depois de o novo estado abrir e passar na verificação, depois de oferecer "Fazer backup antes" | Igual (5.5, passo 5) | Apagar; sem "desfazer" (o G3 diz "não pode ser desfeito") | Disco e promessa de desfazer | G5 (antes do E6) |
| D5 | **Limiar de `partial`** | 50% de páginas sem texto, ou falha em qualquer página; a calibrar | Eu propunha 30% | **Aceito 50%** (menos falsos avisos; amostra chega a 13,6%); calibrar com um PDF misto real | Quando o aviso de "páginas sem texto" aparece | G5 (antes do E5) |
| D6 | **`application_id`** e **`user_version`** | `0x414C4558` e versão do esquema; recusar arquivo alheio ou mais novo | Igual | Aceitar | Identidade do arquivo; migração 1 | **Agora** (baixo risco) |
| D7 | **Guardar `text_raw`** (**divergência a**) | Guardar: reindexação barata e independente do PDF; custa ~8 MB para 16 obras (+55% no banco) | Não guardar: o PDF gerenciado está sempre à mão, reextrair 16 obras leva ~15 s, e é conteúdo possivelmente protegido duplicado no banco e no backup | **Coluna `text_raw` nula no MVP.** O esquema serve às duas posições; ligar a gravação depois exige só mudar a política do app e reindexar. Se o gestor valorizar reindexar sem o PDF (ex.: livro cujo arquivo sumiu, A-01) ou prever muitas trocas de normalização, ligar desde já | +55% de banco e backup se ligado; privacidade (conteúdo em claro) | **Agora** (decide se a migração 1 grava ou não) |

Outras respostas de Newt que **não** são decisões do gestor e foram adotadas: UUID v7 em texto minúsculo; tempo ISO-8601 UTC com ms; só `created_at` e `updated_at`; página sempre física, rótulo só opcional; FTS5 externo com busca por faixa de `rowid`; sem tabela `setting` (config em `config.json`); `ExportRecord` fora do MVP.

---

## 8. Plano de testes

Princípio: o que dá para testar sem janela, sem relógio e sem banco real é testado assim. Cada camada tem o tipo de teste mais barato que a cobre. **Nada abaixo foi executado:** é plano para o G5.

### 8.1 Unidade (Domain, Application)

| Alvo | O que se testa | Dados |
|---|---|---|
| Domain | Invariantes de `RetanguloNormalizado` (faixa, ordem), `NumeroPagina`, `HashSha256`, `Livro`, `Destaque`, `Anotacao`. | Tabelas de casos |
| `INormalizadorDeTexto` | Cada passo de 4.6, na ordem; **U+FFFE antes de `Normalize`** (regressão do achado 2); ligaduras; aspas C1; hifenização; idempotência; textos vazios e enormes. | Strings e golden files |
| `IClassificadorDeTexto` | Limiares: 0% (sem texto), 49,9% e 50% (parcial), 100% sem texto, 1 página, página com falha. | Tabela |
| `IConstrutorDeConsultaFts` | As regras de 6.4 com entradas hostis; nunca lança; limites (200 caracteres, 12 termos). | Lista de entradas hostis |
| Casos de uso | Com fakes em memória das portas: importação feliz; duplicata (pular, importar outra cópia, "aplicar ao resto"); cada classe de erro (4.5); cancelamento no meio (nada persiste); remoção nos dois modos; destaque que cruza páginas; nota (criar/editar/excluir); marcador alterna; posição upsert. `TimeProvider` falso. | Fakes manuais |
| Teste de arquitetura | Regras de dependência (1.2) por reflexão das referências dos assemblies; ausência de `System.Net.Http`, `Sockets`, `WebClient` no produto (RNF-002); cada `Application` sem referência a `Microsoft.Data.Sqlite`/WPF. | Assemblies |
| ViewModels | Máquina de estados da estante e do leitor (FLUXO: `estante-importando`, `estante-duplicata`, `leitor-nota` etc.) sem janela. | Fakes |

Meta de cobertura **[PROPOSTA]**: ≥ 90% de linhas em Domain e Application; não é exigida em Infrastructure e Desktop (os testes de integração cuidam).

### 8.2 Integração (Infrastructure)

**SQLite real em arquivo temporário** (um por teste, `Path.GetTempPath()`), nunca `:memory:` (WAL e backup dependem de arquivo).

| Alvo | O que se testa |
|---|---|
| Migrações (Newt) | Banco novo chega à versão atual; banco de versão N-1 migra sem perder dados; versão mais nova que a do app é recusada; backup pré-migração criado. |
| Repositórios | Inserir/ler/atualizar/remover; cascata (livro apagado leva destaques, notas, marcadores, posição e índice); unicidade do marcador; `ObterPorHash`; transação com rollback ao falhar no meio. |
| FTS5 | Acento e caixa (`Aliócha`/`aliocha`/`ALIÓCHA` devolvem as mesmas páginas); consulta hostil não lança; `highlight()` devolve marcas; busca limita ao livro pedido; remover livro tira do índice; `SubstituirLivro` é atômico. |
| Extração real | **PDFium** nos 16 livros da amostra (somente leitura): total de páginas bate com o do PDF.js (`documentoAberto`); páginas sem texto ≤ valores medidos; sem U+FFFD; recuperação de vocabulário contra um arquivo de verdade esperada. **PdfPig layout** como segundo motor: resultado de busca equivalente nas consultas golden (≥ 97%, **proposta**; medido 369 de 384). |
| Corpus problemático (8.4) | Cada fixture produz a classe de erro esperada (4.5) **sem derrubar o processo**; o worker que cai de propósito produz recuperação e `Parcial`/`ExtracaoFalhou`. |
| Extractor | Protocolo NDJSON completo; cancelamento mata o processo (sem zumbi: verificar que o PID some); limite de memória do Job Object; saída sem conteúdo de livro em `stderr`. |
| Armazenamento | Copia + hash numa passada (o hash confere com `Get-FileHash`); `ResolverCaminho` contra ~30 entradas hostis (6.5); junction rejeitada; sem espaço (simulado por falso `EspacoLivreBytes`); mover atômico; Lixeira (em teste, apontar para pasta temporária por um adaptador de teste e verificar que **não** apaga definitivamente). |
| Backup/restauração | Seção 8.5, linha 7. |
| Logs | Exceção com caminho único não vaza no arquivo; nenhum teste de caso feliz produz título/termo nos logs. |

**Regras para a amostra `livros/`:** os testes só **leem** os arquivos; qualquer teste que precise de uma cópia gerenciada **copia para a pasta temporária do teste**. Um teste de segurança (SHA-256 dos 16 arquivos antes e depois da suíte) garante que não houve alteração. O caminho da amostra vem da variável `ALEXANDRIA_AMOSTRA` (padrão: `<raiz>\livros`); sem a amostra, esses testes são **pulados com aviso**, não falham.

**Dados esperados (golden):** `tests/fixtures/esperado/*.json` com termo → páginas (fato, sem trecho de livro) gerados uma vez a partir dos resultados da PoC-2 (`real-d05/busca-*.txt`) e conferidos por segundo motor. Não se versiona texto dos livros (direitos autorais).

### 8.3 Testes do viewer (WebView2 real)

Local: `Alexandria.Desktop.Tests`, categoria `Viewer`, **precisa de sessão interativa e do WebView2 Runtime**; roda local e antes de cada release, **fora** da execução rápida.

**Base:** o **verificador independente da PoC-1** vira regressão. Ele (a) injeta mouse real por DevTools Protocol, (b) calcula a posição esperada **a partir do conteúdo do PDF** (`getTextContent`, matriz e largura do próprio PDF.js) e compara com os retângulos salvos e com os elementos desenhados, e (c) reabre em **processo novo** a partir do que foi gravado. Isso evita o teste circular que a PoC-1 já reconheceu ("o item (1) e o item (2) usam a mesma conversão").

| Teste | Dados | Passa se |
|---|---|---|
| Seleção + destaque + reabrir | 16 livros, 3 páginas cada (início, meio, fim): 48 casos | 48/48: texto selecionado = esperado; IoU horizontal ≥ 0,98; erro vertical ≤ 2 pt; após reabrir, mesmos valores (= **MEDIDO** na PoC-1) |
| Restaurar posição | 16 livros | 16/16 idênticos (página igual; fração ≤ 1e-6; zoom igual) |
| **`/Rotate` 90, 180 e 270** | Fixtures sintéticas (`texto-variado.pdf`, `borda-cropbox.pdf` da PoC-1, reaproveitadas) + **novas** com `/Rotate` em A4 e Letter | Seleção e destaque corretos em todas; varredura rotação do usuário {0,90,180,270} × zoom {0,6; 1,0; 1,7}: 100% das 12 combinações |
| CropBox e origem negativa | `borda-cropbox.pdf` | Destaque correto |
| Camada de texto de página rotacionada | Fixture com `/Rotate 90` sem as variáveis CSS `--scale-round-x/-y` (regressão do bug da PoC-1, limitação 1) | O teste **falha de propósito** se o viewer deixar de definir `--total-scale-factor`, `--scale-factor`, `--scale-round-x`, `--scale-round-y` |
| **Texto inclinado** (30°) e **vertical** (90°) | Fixtures sintéticas novas (gerador estendido) | Seleção devolve o texto esperado e a página; retângulo contém o envolvente esperado (IoU ≥ 0,9, **proposta**); documentado como limite se não passar |
| Seleção entre páginas | 2 páginas adjacentes; 3; 8 páginas de distância | Conforme a opção escolhida em 3.6 (A: 2 passa; 3 e 8 recusam com `incompleta`) |
| Vazamento em sequência | Abrir os 16 livros, com `fechar` entre eles | Memória total do WebView2 ao final ≤ memória do 1º + 150 MB (**proposta**); `loadingTask.destroyed === true` em cada fechamento |
| Orçamento | Ler 30 min em rolagem automática com zoom 150% | Total ≤ 700 MB (**proposta**; não medido ainda) |
| Segurança do viewer | Tentar navegar para `https://exemplo.com`, `window.open`, `fetch` externo, `file:///`, mensagem com origem errada | Tudo bloqueado, nada de rede; a mensagem inválida é descartada |
| Teclado | Ctrl+F, Ctrl+D, Ctrl+H, Ctrl+J, Ctrl+G, Esc, F9, F6 com o foco no WebView | O host recebe `atalho` e executa o comando |
| PDF escaneado | Fixture `sem-texto.pdf` | `selecaoMudou` nunca tem seleção; app não quebra |
| Alto contraste e DPI | Janela a 100%, 125%, 150% (as PoCs só cobriram ~125%) | Seleção e destaque corretos; retângulos coerentes |

**Execução do bloco E4 (registro de 2026-12-12; números de `memory/CURRENT_STATUS.md`):**

| Caso do 8.3 | Situação | Resultado medido |
|---|---|---|
| Seleção + destaque + reabrir (48 casos) | EXECUTADO (E4-1) | Verificador independente 48/48 com tolerância de borda X ≤ max(1,5 pt; 0,65 × corpo) (aceita no início do E4-2). Medido com 0,30 × corpo: 44/48. A tolerância de 0,65 fica para reavaliação no G6. |
| `/Rotate` 90, 180, 270 e rotação do usuário | EXECUTADO (E4-1, E4-2, E4-5) | Rotação de seleção 12/12 (100% e 200%); destaque desenhado 12/12. |
| Texto inclinado (30°) e vertical (90°) | EXECUTADO (E4-5) | Fixtures a 30°, 45°, 90° e 270°; seleção e citação exatas; IoU ≥ 0,9 (3.7). Vertical e 90° conferidos em fixtures, não em PDF real. |
| Seleção entre páginas (2, 3 e 8) | EXECUTADO (E4-4) | 16 livros reais, 16/16 em cada caso. Opção A (3.6). |
| Seleção longa com Ctrl+A e corrida | EXECUTADO (E4-4) | Ctrl+A em livro de 600 páginas: 141 a 178 ms. Corrida: 12 rodadas, 0 gravações indevidas. |
| Suítes automatizadas | EXECUTADO (E4-5, 2026-12-12) | Domain 106, Application 455, Infrastructure 858, Desktop 1.113 = **2.532 testes**, 0 falhas. Duas rodadas completas do Desktop limpas (Hefesto e Shaka). |

**Fica para o G6 (não executado):**

- Ctrl+J físico no Chromium (o Chromium pode consumir o atalho; a verificação real não foi feita).
- Leitor de tela no aviso de seleção longa e nos destaques focáveis.
- DPI real (100%, 125%, 150%) no destaque e na barra.
- Gesto de seleção na última linha da página.
- Autoscroll ao arrastar na borda da janela.
- PDF real com texto girado (a amostra não tem).
- Mouse físico em texto girado e medição nos trechos oblíquos completos.
- Tolerância 0,65 × corpo (reavaliar).

**Teste manual do gestor (condição 5 da PoC-1):** ~10 minutos com mouse, teclado e janela reais, e, **se possível**, adicionar à amostra um PDF **escaneado** e um **técnico de várias colunas** (a amostra atual é homogênea: prosa de coluna única, digital).

### 8.4 Fixtures sintéticas (a gerar no E1; ferramenta de desenvolvimento, não vai ao produto)

Reaproveitar `poc/poc1-pdfjs-webview2/tools/gen_pdfs.py` e `poc/poc2-extracao-fts5/gerador/gerar_pdfs.py` (cópia para `tests/fixtures/gerador/`; **a PoC não é alterada**):

| Fixture | Para que serve |
|---|---|
| `texto-variado.pdf` (A4, Letter, A5, paisagem, `/Rotate 90`, `/Rotate 270`, rótulos romanos) | Seleção, página do PDF x rótulo |
| `rotate-180.pdf` e `rotate-uniforme-{90,180,270}.pdf` (**novos**) | `/Rotate` em todas as páginas, A4 e Letter |
| `borda-cropbox.pdf` | CropBox, origem negativa, `/Rotate 180` |
| `texto-inclinado.pdf`, `texto-vertical.pdf` (**novos**) | 7.3 |
| `sem-texto.pdf`, `misto.pdf` | RF-027 |
| `protegido-abrir.pdf`, `protegido-dono.pdf` | Classes de proteção |
| `truncado.pdf`, `truncado-fim.pdf`, `bytes-corrompidos.pdf`, `nao-e-pdf.pdf`, `vazio.pdf` | Danificado, não é PDF, vazio |
| `duas-colunas.pdf`, `colunas-intercaladas.pdf` | Ordem de leitura (limite conhecido do PDFium: 0/3 no intercalado) |
| `quarenta-paginas.pdf`, `grande-600.pdf` | Navegação, desempenho |
| Worker de teste que cai | Recuperação de queda |

PDFs sintéticos pequenos são versionados no repositório; os grandes são gerados na hora.

### 8.5 Aceitação por critério do MVP (os 8 de `docs/REQUIREMENTS.md`)

| # | Critério | Teste observável | Onde | Dados |
|---|---|---|---|---|
| 1 | Importar um PDF e achá-lo | Importar 3 livros da amostra (cópia temporária); `ListarLivros` com texto "Dom Casmurro" (e "dom casmurro", "DÓM") devolve exatamente 1 livro; capa e metadados presentes. UI: roteiro manual do gestor (G6). | Integração + manual | 16 livros |
| 2 | Abrir e ler sem leitor externo | Abrir cada um dos 16 livros no viewer: `documentoAberto.totalPaginas` = total do extrator; primeira página renderizada (canvas com variância de pixels > 0); **nenhum** processo filho externo (`Process.Start` não chamado; lista de processos filhos = só WebView2). | Viewer | 16 livros |
| 3 | Fechar e reabrir mantém livro e progresso | Teste em **dois processos**: o 1º importa, abre, vai à p. 112, grava posição e **encerra**; o 2º, novo, lista o livro e abre exatamente na p. 112, mesma fração e zoom; "Continuar" aponta para ele. | Integração + viewer | 3 livros |
| 4 | Marcadores, destaques e anotações na página correta | O verificador independente (8.3) cria destaques e a leitura do banco confirma `pagina` = **índice do PDF**, não o rótulo (caso `O-Pequeno-Principe`: PDF 116, impresso "113"); marcador e nota na página criada; redesenho após reabrir. | Viewer + integração | 16 livros e fixtures |
| 5 | Pesquisar texto em PDFs com texto | Para os 16 livros: as consultas golden (nomes, palavras raras, frases; com e sem acento; em maiúsculas) devolvem as páginas esperadas (conjunto igual ao golden em ≥ 97% das consultas, medido: 378 de 384 com PDFium 157) e **toda** página devolvida contém o termo. | Integração | 16 livros + golden |
| 6 | Nenhum dado perdido ao reabrir | **Morte do processo:** um processo grava 200 notas/destaques em laço e é morto (`Kill`) em instantes aleatórios (20 repetições); o reaberto tem **todas** as gravações confirmadas antes da morte e `integrity_check` ok; sem `.part` nem diário pendente depois da recuperação de início. Importação morta no meio: nenhuma linha órfã e nenhum arquivo em `livros\` sem linha (exceto o modo "só da biblioteca"). | Integração (processos) | Fixtures |
| 7 | Backup e restauração | Ida e volta: backup → alterar (remover livro, apagar nota) → restaurar → contagens, hashes dos PDFs, texto das notas e geometria dos destaques **idênticos** ao original. Backup com 1 byte alterado em qualquer entrada é **recusado**. Cancelar deixa **zero** arquivo no destino. ZIP malicioso (`..\`) recusado. **Matar o app entre as duas renomeações da troca** → a recuperação completa a restauração ou volta ao estado anterior, nunca meio a meio. Backup de esquema mais novo recusado. | Integração (processos) | Fixtures + 3 livros |
| 8 | PDF problemático não derruba o app | Para cada fixture protegida, truncada, corrompida, não-PDF, vazia, escaneada: o caso de uso devolve a **classe e o código de mensagem** certos, o processo do app continua vivo, a estante continua utilizável (VM). Worker que cai de propósito: o app segue, o livro entra com `Parcial` ou `ExtracaoFalhou`. | Integração + ViewModel | Fixtures |

### 8.6 Testes de interface e de acessibilidade

- **ViewModels** cobrem os estados do FLUXO sem janela (8.1).
- **Views (WPF)**, testes em thread STA no Desktop.Tests: instanciar cada tela e conferir `AutomationProperties.Name` e `HelpText` dos controles críticos (capa "Meditações, Marco Aurélio, 33% lido", régua "Posição: página 112 de 340", botões de ícone, diálogos com foco inicial no botão menos destrutivo e Enter = o padrão, Esc cancela), ordem de tabulação, e que o `SystemParameters.HighContrast` troca os recursos.
- **Contraste:** teste que lê as cores do `ResourceDictionary` e confere as razões de `receitas.md` (≥ 4,5:1 para texto).
- **Automação externa (FlaUI/UIA):** **não incluída**; opcional com aprovação de nova dependência de teste. Em vez disso, **roteiro manual de G6** (teclado, DPI 100/125/150%, dois monitores, leitor de tela básico, alto contraste).
- **Fonte:** teste de que `FontFamily="Bahnschrift SemiCondensed"` resolve para a face semicondensada (a PoC-1 mediu 515,5 DIP contra 608,1 da Segoe UI) e que há queda para Segoe UI quando ausente.
- **Desempenho da estante:** rolagem com 50+ capas com sombra (risco do G3, R-07): medir quadros por segundo no E7.

### 8.7 Metas de desempenho

Rótulos: **M** = medido nas PoCs; **P** = proposta (nenhuma foi medida no produto). Máquina das medições: a do gestor (Windows 10 Home 19045, ~125% de escala; CPU não registrada: **usar só como comparação relativa**).

| Métrica | Medido (M) | Meta proposta (P) | Como verificar |
|---|---|---|---|
| Extração de texto (só extração) | PDFium 157: 14,9 s para 6.328 páginas (426 págs/s); 1.214 págs em 2,6 s; pior caso de tempo por livro: a-republica 2,9 s (525 págs) | Importação ponta a ponta (cópia, hash, extração, normalização, gravação) **≥ 150 págs/s** na amostra; livro de 1.200 págs **≤ 15 s**; sem travar a UI (nenhuma pausa de UI > 100 ms) | Teste de integração cronometrado + medição de UI |
| Memória do extrator | Pico 28 a 59 MB por livro (incluindo runtime) | Worker ≤ 300 MB (Job Object limita a 1 GB) | Teste |
| Abertura do livro até o 1º texto | 160 a 550 ms (a frio, sem o WebView já iniciado; PDFs de até 1.214 págs, 7,5 MB) | **≤ 1,5 s** (p95) com o WebView já iniciado; **≤ 3 s** do clique até o 1º texto na **primeira** abertura do app (inclui a criação do WebView2: **não medida**) | Viewer, 16 livros × 5 repetições |
| Início do app até a estante visível | **Não medido** | **≤ 3 s** (P) | Medição no E1/E7 |
| `getPage(2..N)` na abertura | 7 a 172 ms (até 1.214 págs) | Sem mudança até 2.000 págs; acima, carregar sob demanda (R3 da PoC-1) | Já cumprido na amostra |
| Busca FTS5 (arquivo em disco, aquecido) | Mediana 0,29 ms (384 consultas), máx. 4,0 ms; palavra comuníssima 15,9 ms; índice de 16 livros 14,9 MB | **p95 ≤ 50 ms** por consulta num livro; painel de resultados preenchido **≤ 200 ms**; biblioteca de até 100 livros (**D-03 não respondida: dimensionamento ainda é hipótese**) | Integração + amostra replicada |
| Indexação FTS5 | ~0,9 s para 16 livros (texto já extraído) | Transação de indexação de um livro **≤ 1 s** | Integração |
| Tamanho do índice | 14,9 MB para 6.285 páginas (~2,4 KB/página); 1,8 byte de banco por caractere | Documentar; revisar quando o D-03 chegar | Medição |
| Memória do WebView2 | Base ~170 MB; renderer 100 a 233 MB; total 400 a 630 MB ao fim do roteiro | Total ≤ 700 MB em 30 min (3.9) | Viewer |
| Vazamento ao abrir livros em sequência | Sem o conserto: 377 para 1.391 MB; com o conserto: não monotônico | Crescimento ≤ 150 MB entre o 1º e o 16º livro | Viewer |
| Salvar posição | — | Perda máxima de 1 s de leitura num encerramento forçado (debounce de 750 ms) | Teste de morte do processo |
| Backup | — | ≥ 100 MB/s no disco local; os 52 MB da amostra em ≤ 10 s; verificação inclusa | Integração |
| Troca da restauração | — | Reinício e troca em ≤ 10 s para a amostra | Integração |
| Rolagem da estante com sombra | — | ≥ 55 quadros/s com 50+ capas visíveis | E7 |

---

## 9. Riscos, questões abertas, mapeamento e sequência

### 9.1 Riscos

| ID | Risco | Probabilidade / impacto | Mitigação | Dono |
|---|---|---|---|---|
| R-01 | Airspace: a gaveta sobre a página não pode ser WPF sobre o WebView2 padrão | Alta / médio (o desenho G3 muda ou o custo sobe) | 3.5; spike E3-S1 antes das telas finais; decisão do gestor 7(i) | Hefesto, Demeter, Orochi |
| R-02 | Seleção entre páginas perde o miolo (CONFIRMADO em 16/16 livros) | Certa / alto se ignorado | 3.6, opção A no MVP; `incompleta` impede gravar truncado | Gestor |
| R-03 | Windows 10 22H2 não consta nas tabelas de SO suportados do .NET 10 e 11 (só 21H2/1809/1607 de edições E e IoT) | Média / médio | Rodou nas PoCs (19045); validar no E1 e no G6; informar o gestor (DEC-004) | Hefesto |
| R-04 | Amostra homogênea: prosa digital de coluna única, 3 geradores (UPDF, calibre, Distiller); nada de escaneado, várias colunas, `/Rotate`, CropBox, protegido | Alta / médio | Fixtures sintéticas (8.4); ampliar a amostra (pedir ao gestor 1 escaneado e 1 técnico) | Gestor |
| R-05 | Qualidade e travamentos do PDFium em arquivo hostil (sem fuzzing) | Baixa / alto | Processo separado (4.3); Job Object; reinício com página pulada; PdfPig de plano B | Hefesto |
| R-06 | Licença Liberation (conflito entre repositório oficial e o `pdfjs-dist` lido na PoC-1) e avisos de terceiros do PDFium; EULA do WebView2 não lido | Média / baixo no uso pessoal, alto se distribuir | 7(a); auditoria no primeiro incremento do E3 | Hefesto, gestor |
| R-07 | Custo das sombras (`DropShadowEffect` em 50+ capas) | Média / médio | Capa em PNG 9-slice estático; sombra de diálogos em `Border` irmão; medir no E7; se pesar, **volta ao gestor** a dose Leve nas capas (conforme G3) | Demeter |
| R-08 | Wrapper PDFium fica para trás do binário (157 x 160) e é mantido por uma pessoa; a armadilha da numeração `4688.0.0` | Média / médio | Versão exata fixada; PdfPig como plano B; checagem a cada release | Hefesto |
| R-09 | Acessibilidade do WebView2 (Tab, F6, foco entre WPF e WebView, leitor de tela na página) | Média / médio | Spike no E3; teclas forwarded; limitação declarada: o conteúdo do PDF depende da camada de texto do Chromium | Demeter |
| R-10 | Mesma página, dois motores: o PDFium aceita um PDF que o PDF.js rejeita (ou o inverso) | Baixa / médio | Teste "abre nos dois" para os 16; erro de leitor com mensagem (A-02) | Hefesto |
| R-11 | Contagem de ocorrências do painel diverge da marcação na página (hifenização, cabeçalho) | Média / baixo | Painel é a autoridade; teste de consistência no E5 (3.8) | Hefesto |
| R-12 | Volume desconhecido (D-03) | — | Metas de 8.7 marcadas como hipótese; reavaliar quando o gestor responder | Gestor |
| R-13 | Nome ALEXANDRIA sem verificação de conflito de marca (DEC-011) | — / baixo | Fora de engenharia; não bloqueia o G4 | Gestor |
| R-14 | Corrupção do banco por OneDrive/antivírus/falha de energia | Baixa / alto | Fora do OneDrive (5.1), WAL + `synchronous=FULL`, `quick_check`, backup pré-migração | Newt, Hefesto |
| R-15 | Uma instância só: o app morre sem liberar o mutex? | Baixa / baixo | Mutex é liberado pelo SO ao morrer o processo | Hefesto |
| R-16 | `net10.0-windows` não compila com o SDK 11 sem instalar nada | Média / baixo | Cair para `net11.0-windows` (mesmo suporte, 7b) | Gestor |
| R-17 | E6 (2026-12-12): reinício e troca de `dados\` no app real (WebView2 aberto, leitor, instância única) não provados; só com processo-sonda | Média / alto | Máquina de estados e reinício com processos reais testados; falha da partida tem janela própria. Prova no app real no G6 | Hefesto, Shaka, G6 |
| R-18 | E6: ZIP64 real (acima de 4 GB) não gerado em disco; provado só com saída virtual | Baixa / alto | Recusa de FAT32 acima de 4 GB; teste de ZIP64 em disco real antes do G7 | Hefesto, G6 |
| R-19 | E6: destinos USB, rede, exFAT e disco frio, e antivírus ou OneDrive segurando arquivos durante backup e recuperação, não testados | Média / médio | Retentativas (4 no backup, 6 na recuperação). Teste em hardware do gestor no G6 | Hefesto, G6 |
| R-20 | E6: tempos e espaço reais dependem de D-03 (volume desconhecido); as estimativas de DATA-MODEL 6.5 não foram medidas em disco de destino real | Média / médio | Medir no G6 com a biblioteca do gestor; D-03 segue pendente | Newt, gestor |

### 9.2 Lacunas do design G3 detectadas pela arquitetura (para Orochi e o gestor; **não** alteram escopo)

| ID | Lacuna | Proposta |
|---|---|---|
| A-01 | O arquivo do livro sumiu da pasta (o gestor apagou por fora) | Ao abrir: aviso "O arquivo deste livro não está mais na pasta"; ações Mostrar na pasta e Remover da biblioteca. Estado não desenhado. **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |
| A-02 | Erro ao abrir no leitor (PDF.js rejeita; ou arquivo ausente) | Estado `leitor-erro` com a mensagem do RF-027, volta para a estante. Não desenhado. **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |
| A-03 | Resultado da restauração e o reinício do app | Tela breve "Restaurado: N livros. Reiniciando…" e aviso na volta. Não desenhado. **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |
| A-04 | Erro de backup (o FLUXO já cita como "ainda não desenhado") | Aviso terracota com a causa (sem espaço, destino indisponível). **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |
| A-05 | Remoção de destaque | O FLUXO não desenha como remover um destaque (só "Excluir nota"). RF-009/010 pedem criar e excluir anotações; a arquitetura prevê `IExcluirDestaque`. Falta o gesto (menu do item no painel?). **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |
| A-06 | Falha ao salvar nota (disco cheio, banco travado) | O rodapé mostra "Salvo"; falta o estado "Não salvou". **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |
| A-07 | Livros com busca ainda indisponível por `ExtracaoFalhou` ou `NaoIndexado` | O campo de busca desabilitado com o motivo escrito (como no digitalizado). Reindexação automática, sem botão. **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |

### 9.3 Questões abertas para o gestor

| ID | Questão | Recomendação |
|---|---|---|
| Q-01 | **D-03**: quantos livros e qual o maior PDF? | Ordem de grandeza basta (afeta metas 8.7) |
| Q-02 | Ampliar a amostra com 1 PDF escaneado e 1 técnico de várias colunas | Sim, antes do E5 |
| Q-03 | Busca em um livro: AND dos termos com **prefixo no último termo** (`informac` acha `informação`) ou palavra exata? | AND, prefixo no último termo só enquanto digita; frase entre aspas. **RESOLVIDA (E5-4, 2026-12-12):** DEC-021 adotou o padrão; DEC-042 (resposta "1-A") manda o prefixo também no Enter, com 3 letras ou mais. |
| Q-04 | PDF "protegido só pelo dono" (copiar/imprimir proibidos): importar normalmente? | Sim, uso pessoal |
| Q-05 | Progresso do livro = última página lida / total? Ou página mais avançada? | Última posição / total |
| Q-06 | Mudança de local da biblioteca (para outro disco) | Fora do MVP |
| Q-07 | Excluir a nota do destaque criado por "Anotar": apaga só a nota (destaque fica)? | Sim, só a nota |
| Q-08 | "3 de 7 neste livro": 7 é **ocorrências** (como o protótipo mostra, duas linhas na p. 112) ou **páginas** (Newt propôs contar páginas no MVP por ser o que o FTS5 devolve)? | Ocorrências, via `highlight()` (2.5); se o custo pesar, páginas. Precisa de parecer de Orochi e Demeter. **RESOLVIDA (E5-4, 2026-12-12):** resposta do gestor "2-ocorrências" (DEC-042): "n de N" conta ocorrências, e duas na mesma página valem 2. |
| Q-09 | Destino em FAT32 (pen drive): recusar backup acima de 4 GB com aviso? | Sim |
| Q-10 | Erros de dados sem desenho no G3: arquivo alterado (hash mudou), banco de versão mais nova, falha de migração, restauração que falhou | Pedir telas mínimas a Orochi (junto com A-01 a A-07) **[SUBSTITUÍDO em 2026-12-14: ver 9.2.1.]** |

### 9.2.1 Estado das lacunas A-01 a A-07 e Q-10 (E7-5, atualizado em 2026-12-14)

Atualização de 2026-12-14 (Ulisses), lendo o código e os registros. Os textos "Não desenhado" e "falta" de 9.2 ficam como histórico e estão marcados como SUBSTITUÍDO. Legenda: **Implementado** = código no repositório; **Testado** = há arquivo de teste automático com o nome indicado (conteúdo não relido linha a linha); **Desenhado** = desenho aprovado pelo gestor, com o arquivo onde está. Nada desta tabela prova o comportamento no app real: isso é o G6.

| ID | Implementado | Testado (automático) | Desenhado (aprovado) | Decisão | Falta para o G6 |
|---|---|---|---|---|---|
| A-01 arquivo ausente | Sim. `PdfAusente` na Estante e no Leitor; ações do erro no Leitor (E3-5) | Sim: `LeitorViewModelLacunasTests`, `LeitorLacunasUiTests`, `ErrosDoLeitorPelaJanelaTests` | Sim: `design/alexandria/leitor-erros/` (2026-12-10) | DEC-029 | Livro com PDF sumido no app real; "Mostrar na pasta" no Explorer |
| A-02 erro ao abrir no leitor | Sim. 11 estados de erro do Leitor, com Detalhes e Copiar (E3-5) | Sim: `ErrosDoLeitorPelaJanelaTests` | Sim: `design/alexandria/leitor-erros/` | DEC-029 | Viewer indisponível, versão incompatível, falha ao abrir e ao ler, no app real |
| A-03 resultado da restauração e reinício | Sim. Tela da restauração; reinício com `ReiniciadorDoApp` (o novo processo espera o antigo, até 30 s); aviso persistente em `avisos\restauracao.json` | Sim: `ReinicioComProcessosReaisTests` (processo-sonda), `BackupUiTests` | Sim: `design/alexandria/backup-restauracao/` (2026-12-12, 55 estados) | DEC-034, DEC-038 | Reinício do app real (R-17). "Ver quais" pós-restauração sem aprovação (DEC-038) |
| A-04 erro de backup | Sim. `DetalheDoErro` (subcausa e bytes); aviso terracota com a causa | Sim: `BackupUiTests`, `BackupDaEstanteViewModelTests` | Sim: `backup-restauracao/` | DEC-036, DEC-037, DEC-038 | Textos novos (DEC-038) e revisão da Orochi depois do G6 |
| A-05 remover destaque | Sim. Lixeira por item no painel. Sem nota: apaga e oferece "Desfazer" por 5 s (`DesfazerExclusaoDeDestaque`). Com nota: confirmação, e a nota vira nota de página (`ON DELETE SET NULL`); o desfazer é recusado (`DesfazerIndisponivel`) | Sim: `DesfazerExclusaoDeDestaqueNoBancoTests`, `LeitorViewModelDestaquesTests`; falhas do caminho de exclusão testadas (relato do Hefesto) | Sim: `design/alexandria/e7-5-lacunas/` (2026-12-14) | DEC-048, DEC-049 | Gesto no app real; o desenho cobre só o caso sem nota |
| A-06 falha ao salvar nota | Sim. `GravadorDeNota`: Salvo, Salvando, Não salvo; 6 novas tentativas a cada 5 s; "Descartar…" com confirmação na própria linha; "Copiar o texto"; "Tentar de novo"; saída do livro e fechamento do app recusados com texto não gravado | Sim: `GravadorDeNotaTests`, `FecharOAppComNotaUiTests`, `LeitorViewModelNotasTests` | Sim: `e7-5-lacunas/` | DEC-048, DEC-049, DEC-053 | Disco cheio e banco travado no app real. Texto do rodapé depois das 6 tentativas (lacuna apontada pelo Newt, não confirmada como corrigida) |
| A-07 busca indisponível | Sim. Campo desabilitado com o motivo (E5-4). Linha 3 da dica e atualização ao vivo com `IObservarReindexacao` e `SituacaoDoTextoAsync` (E7-5) | Sim: testes de busca do Leitor (E5-4) e `ReindexacaoEmSegundoPlanoTests` | Sim: `design/alexandria/busca-no-leitor/` (2026-12-12, 25 estados) | DEC-042, DEC-044, DEC-046 | `PdfSemTexto` não atualiza ao vivo (9.8). Frase de nova tentativa na tela real |
| Q-10 a arquivo alterado | Sim. `IConferirArquivoDoLivro`, `IDispensarAvisoDeArquivoAlterado`, registro em `avisos\arquivos-alterados.json` (DATA-MODEL 2.4.2), faixa no Leitor, selo na Estante | Sim: `ArquivoAlteradoTests`, `ArquivoAlteradoNoBancoTests`, `RegistroDeArquivosConferidosEmArquivoTests` | Sim: `e7-5-lacunas/` | DEC-048, DEC-049, DEC-050 | Limite da detecção (9.8, item 7). Selo só depois de uma abertura quando o tamanho é igual |
| Q-10 b banco de versão mais nova | Sim. `MotivoFalhaMigracao.BancoMaisNovo` | Sim: `MigradorDeBancoMotivosTests`, `MigradorDeBancoTests` | Sim: `design/alexandria/partida/` (`banco-novo`, 2026-12-08) | DEC-022 | Janela de partida no app real |
| Q-10 c falha de migração | Sim. Cópia pré-migração verificada antes de migrar (DATA-MODEL 5.3); falha impede a migração; janela `CopiaDeSegurancaFalhou` e `banco-atualizacao` | Sim: `CopiaPreMigracaoTests`, `MigradorDeBancoTests`, `SequenciaDePartidaTests` | Sim: `partida/` (`banco-atualizacao`, DEC-022) e `e7-5-lacunas/` (`partida-copia-falhou`, 2026-12-14) | DEC-022, DEC-049, DEC-051 | Cópias empilham em falha persistente e não há comando para restaurar uma cópia (9.8) |
| Q-10 d restauração que falhou | Sim. Códigos `restauracao_*`; janela "A restauração não terminou" | Sim: `BackupUiTests`; testes de restauração (E6-3 e E6-4) | Sim: `backup-restauracao/` (2026-12-12) | DEC-034, DEC-038 | Mesmo item do A-03 (reinício real) |

Observações:

- A cobertura de desenho de A-01 a A-07 e Q-10 está completa, com a ressalva de que o desenho de A-05 cobre só o caso sem nota.
- Nenhuma lacuna destas foi provada com o app real. Os itens para o G6 estão em 9.8.

### 9.4 Mapeamento requisito para módulo

| Requisito | Módulo / local |
|---|---|
| RF-001 Importar PDFs | 2.1 Catálogo e importação (4.1) |
| RF-002 Registrar metadados | 2.1 (4.2) |
| RF-003 Corrigir metadados | 2.1 `IEditarMetadados` |
| RF-004 Listar, abrir, ordenar, pesquisar livros | 2.1 `IListarLivros` (+ 2.2 para abrir) |
| RF-006 Abrir e navegar | 2.2 Leitura + seção 3 (viewer) |
| RF-007 Última posição | 2.2 `ISalvarPosicao` + 3.4 |
| RF-008 Marcadores | 2.2 `IAlternarMarcador` |
| RF-009 Destaques | 2.3 + 3.2, 3.4, 3.6 |
| RF-010 Anotações | 2.3 |
| RF-011 Busca no livro | 2.5 Busca (6.4, 3.8) |
| RF-012 Extração de texto | 2.4 Extração e indexação (4.3 a 4.7) |
| RF-025 Backup e restauração (DEC-005) | 2.6 Backup (5.4 e 5.5) |
| RF-026 Remover livro | 2.1 `IRemoverLivro` |
| RF-027 Mensagens de PDF problemático | 4.5; 2.1 e 2.4 |
| RNF-001 Offline | 6.1 |
| RNF-002 Privacidade | 6.1, 6.2 |
| RNF-004 Integridade | 5.3, 5.4, 5.5, 2.7 |
| RNF-005 Interface responsiva | 4.1 (extração em segundo plano), 4.3 (processo separado) |
| RNF-006 Tarefas longas com progresso e cancelamento | 4.1, 4.3, 5.4, 5.5 |
| RNF-007 Manutenibilidade | 1 (camadas e regras de dependência) |
| RNF-008 Testabilidade | 1.2, 8 (portas, `TimeProvider`, fakes) |
| RNF-011 Acessibilidade e usabilidade | 3.10, 8.6 |
| RNF-014 Logs sem segredos | 6.6 |

### 9.5 Sequência recomendada de implementação (E1 a E7) para o G5

Cada incremento é pequeno, compila e tem um teste que o fecha. TDD onde viável (teste primeiro, depois o mínimo para passar). **Nenhum incremento é iniciado sem a aprovação do G4 e a liberação do G5.**

**E1. Fundação**

| # | Incremento | Pronto quando |
|---|---|---|
| E1-1 | Solução, `global.json`, `Directory.Build.props`, versões centrais; **spike TFM** (WPF vazio em `net10.0-windows` com o SDK 11) | Compila e abre uma janela; decisão do TFM confirmada ou revertida a `net11` |
| E1-2 | Domain: IDs, `RetanguloNormalizado`, entidades, `Resultado<T>`; testes | Testes verdes; teste de arquitetura de dependências criado |
| E1-3 | Conexão SQLite, migrador, migração 1 (Newt), WAL e PRAGMAs; fixture de banco temporário | Migrar banco novo e de N-1; `quick_check` |
| E1-4 | Pastas de dados, `config.json`, instância única, logging com saneamento de caminhos | Segunda instância ativa a primeira; teste de log sem caminho |
| E1-5 | Raiz de composição (DI), janela vazia, verificação do WebView2 Runtime com mensagem | App abre e fecha limpo |
| E1-6 | Fixtures sintéticas e gerador; leitura somente da amostra com checagem de hash | Suíte confere SHA-256 dos 16 antes/depois |

**E2. Importação e catálogo**

| # | Incremento | Pronto quando |
|---|---|---|
| E2-1 | `IArmazenamentoArquivos`: staging, hash numa passada, caminho seguro, Lixeira | Testes hostis de caminho |
| E2-2 | `Alexandria.Extractor` mínimo: `Inspecionar` com PDFium; protocolo NDJSON; Job Object | Classe correta para as fixtures; app sobrevive à queda |
| E2-3 | Repositório de livros + caso de uso de importação (um livro, sem extração) | Livro aparece na listagem; duplicata por hash |
| E2-4 | Duplicata com decisão, lote, cancelamento, progresso | Testes de máquina de estados |
| E2-5 | Metadados do PDF e heurística de título | Calibrada nos 16 |
| E2-6 | Estante (ViewModel + tela): vazia, importando, duplicata, erros, busca por título/autor, editar, remover nos 2 modos | Critérios 1 e 8 (parte) |

**E3. Leitor**

| # | Incremento | Pronto quando |
|---|---|---|
| E3-S1 | **Spike do viewer**: host virtual com Range e CORS, CSP, `WebView2` padrão x `CompositionControl`, barra HTML, Popup da dica, gaveta empurrando (3.5); **auditoria das licenças** (Liberation, EULA) | Critérios do spike (3.5) medidos; decisões 7(i) e 7(a)-4 registradas |
| E3-1 | Viewer: abrir, navegar, zoom, `fechar` com `destroy`, protocolo v1 | Regressão de vazamento (16 livros em sequência) |
| E3-2 | Posição: salvar com debounce, restaurar, "Continuar" | Critério 3 (dois processos) |
| E3-3 | Marcadores e régua | Ordem de tabulação, dica |
| E3-4 | Teclado e foco | Teste de atalhos |
| E3-5 | Erros do leitor (A-02), arquivo ausente (A-01) | Mensagens corretas |

**E4. Destaques e anotações**

| # | Incremento | Pronto quando |
|---|---|---|
| E4-1 | Seleção no viewer e `selecaoMudou`; geometria normalizada | Verificador independente: 48/48 — **IMPLEMENTADO (E4-1, 2026-12-10)**: verificado com tolerância de borda (3.2 e 8.3). |
| E4-2 | Destaque persistido e redesenhado (normal e com `/Rotate`) | Regressão de rotação 12/12; critério 4 — **IMPLEMENTADO (E4-2, 2026-12-10)**. |
| E4-3 | Notas: criar, editar com autosave, excluir; painel | Estados do FLUXO — **IMPLEMENTADO (E4-3, 2026-12-11)**; verificação real pendente do G6 (2.3, 3.2). |
| E4-4 | Seleção longa conforme a opção aprovada (3.6) | Casos 2, 3 e 8 páginas — **IMPLEMENTADO (E4-4, 2026-12-11)**: opção A, 16/16 nos livros reais (3.6). |
| E4-5 | Texto inclinado e vertical (fixtures) | Documentar o resultado — **IMPLEMENTADO (E4-5, 2026-12-11)**: caixa envolvente (3.7; resultado em `tests/Alexandria.Desktop.Tests/Viewer/RESULTADO-E4-5.md`). |

Bloco E4 concluído no código em 2026-12-11; documentação atualizada em 2026-12-12. Fica para o G6 o que está listado em 8.3.

**E5. Extração e busca**

| # | Incremento | Pronto quando |
|---|---|---|
| E5-1 | `Extrair` no worker + normalizador + classificador | Testes de 8.1; 16 livros sem U+FFFD — **IMPLEMENTADO (E5-1, 2026-12-12)**: 6.328 páginas, 0 U+FFFD; estado em 2.4 e 4.5. |
| E5-2 | Índice FTS5 (Newt) e `IIndiceTexto`; indexação na importação; recuperação de queda do worker | Critérios 8 e 5 (parte) — **IMPLEMENTADO (E5-2, 2026-12-12)**; meta de 1 s para 16 livros NÃO atingida (1,3 a 1,5 s, aceita pelo gestor); DATA-MODEL 4.8. |
| E5-3 | Construtor de consulta e busca no livro; ocorrências com `highlight()` | Entradas hostis; golden 97% — **IMPLEMENTADO (E5-3, 2026-12-12)**: golden 384/384; 2.7.1. |
| E5-4 | Painel de resultados e barra de busca no leitor; marcação na página | Consistência de contagem — **IMPLEMENTADO (E5-4, 2026-12-13)**: viewer e telas; R-11 medido em 99,7% (3.8); verificação visual no G6 (9.7). |
| E5-5 | Reindexação por versão | Troca de versão reindexa — **IMPLEMENTADO (E5-5, 2026-12-13)**: 4.7 (estado) e normalizador v2 (DEC-045). |

Bloco E5 fechado no código em 2026-12-13 (suíte completa do Desktop na rodada de fechamento, conforme CURRENT_STATUS: 4.252 testes passando). Pendências de decisão e o que não foi provado estão em 9.7. DEC-046 registra os desvios sem aprovação explícita.

**E6. Backup e restauração**

| # | Incremento | Pronto quando |
|---|---|---|
| E6-1 | Snapshot do banco e empacotamento ZIP com manifesto | Ida e volta — **IMPLEMENTADO (E6-1, 2026-12-12)**; 5.4 |
| E6-2 | Verificação, cancelamento, `.partial`, renomeação atômica | Byte alterado recusado — **IMPLEMENTADO (E6-2, 2026-12-12)**; recusas provadas em teste (5.4) |
| E6-3 | Inspeção e preparo da restauração | ZIP malicioso recusado — **IMPLEMENTADO (E6-3, 2026-12-12)**; 5.5, passos 1 e 2 |
| E6-4 | Troca na reinicialização com diário e recuperação | Morte entre as renomeações — **IMPLEMENTADO (E6-4, 2026-12-12)**; máquina de estados testada por mutação; 5.5, passos 3 a 5 |
| E6-5 | Telas de backup e restauração (menu geral) | Critério 7 — **IMPLEMENTADO (E6-5, 2026-12-12)**: 55 estados do design aprovado. Verificação real no G6 (9.6) |

Bloco E6 fechado no código em 2026-12-12 (suíte completa do Desktop na 2ª rodada, conforme CURRENT_STATUS). Decisões: DEC-034 a DEC-039. O que não foi provado está em 9.6.

**E7. Acabamento**

| # | Incremento | Pronto quando |
|---|---|---|
| E7-1 | Acessibilidade (AutomationProperties, foco, alto contraste), DPI | Testes 8.6. **PULADO (DEC-040, 2026-12-12)**: risco residual declarado para G6/G7 (9.8) |
| E7-2 | Desempenho da estante e sombras (R-07) | ≥ 55 fps. **PULADO (DEC-040, 2026-12-12)**: risco residual declarado para G6/G7 (9.8) |
| E7-3 | Medição das metas 8.7 e ajuste dos orçamentos | Tabela medida substitui a proposta. **PULADO (DEC-040, 2026-12-12)**: risco residual declarado para G6/G7 (9.8) |
| E7-4 | Instalador por usuário, verificação do WebView2, avisos de terceiros | Instalação limpa em máquina sem o runtime (se houver). **PARCIAL (2026-12-13)**: partes A e B implementadas (7(e)); compilação do `.iss`, instalação real e máquina limpa **NÃO provadas** (9.8) |
| E7-5 | Lacunas A-01 a A-07 conforme aprovadas | Revisão com Orochi. **IMPLEMENTADO (E7-5, 2026-12-14)**: desenho `design/alexandria/e7-5-lacunas/` aprovado (DEC-049); estado na 9.2.1; verificação real no G6 |

Bloco E7 em 2026-12-14: E7-1, E7-2 e E7-3 pulados (DEC-040). E7-4 em parte (7(e)): o que falta é a prova real do instalador (9.8). E7-5 implementado e com a suíte completa do Desktop verde (4.496 testes no total, CURRENT_STATUS 2026-12-14). O que não foi provado está em 9.8.

---

### 9.6 E6 (backup e restauração): o que foi provado e o que não foi (pendente do G6)

Atualização de 2026-12-12 (Ulisses), lendo o código. **Provado por teste automático** (relato do registro de verificação; números não reexecutados aqui): verificação profunda com recusas de byte alterado, entrada faltando, sobrando ou duplicada, truncamento, diretório central corrompido, ZIP-bomba, nomes hostis e banco alheio (E6-2); recusas de traversal e de pacote hostil (E6-3); morte entre as renomeações, por máquina de estados com mutações (E6-4); processo-sonda em dois processos reais para a regra da instância única no reinício (`ReinicioComProcessosReaisTests`, 3 testes); telas com 78 testes de ViewModel, 17 de UI sem cabeça e 2 de integração com 16 livros copiados (E6-5).

**NÃO provado (fica para o G6, sem marcar como feito):**

1. Reinício do app real (`Alexandria.exe` com leitor aberto, WebView2 e instância única). Só foi provado com processo-sonda.
2. DPI 100%, 125% e 150%, e janela de 1024×700, nas telas de backup e restauração.
3. Leitor de tela nos diálogos de backup, restauração, reinício e falha de partida.
4. Diálogos reais do Windows (seletor de pasta e de arquivo) e "Mostrar na pasta" no Explorer.
5. Destinos USB, rede, exFAT e disco frio. FAT32 real não foi testado; a recusa existe só para o nome exato `FAT32`.
6. ZIP64 real acima de 4 GB. Provado só com saída virtual (4 GiB + 1 MiB).
7. Antivírus, indexador e OneDrive segurando arquivos durante backup e recuperação.
8. Dois processos reais disputando o mesmo destino de backup (recomendado pelo Hefesto no E6-2; não feito).
9. `VACUUM INTO` cancelado em banco de cerca de 800 MB. O cancelamento foi medido em banco de 9.000 páginas.
10. Tempos e espaço em disco real. As medidas do E6 foram com cache quente (NVMe ou SSD) e 16 livros ou 100 MB sintéticos. A tabela de DATA-MODEL 6.5 continua sendo estimativa.
11. Textos novos da tela (DEC-038) e a revisão da Orochi depois que o gestor vir a tela.
12. Conferência de fim de linha: o E6-3 relatou que uma limpeza CRLF/LF tocou arquivos sem relação. Sem baseline git, não confirmado.
13. Pasta `%TEMP%\alexandria-tests` com execuções antigas. Não foi limpa (sem resposta do gestor).
14. Build Release desatualizado: precisa de app fechado para refazer.
15. Teste intermitente `Regressao_de_vazamento` (DEC-028): continua intermitente, sem mudança.

**Divergências entre documento e código (a ratificar ou ajustar o documento):**

- Snapshot do backup fica em `temp\` e não na pasta de destino (5.4 e DATA-MODEL 6.1).
- Manifesto tem `divergentes` (não previsto). Não há campo `sha256` avulso para o banco (está em `arquivos`).
- Pior caso do snapshot com banco ocupado: cerca de 15 s pelo código (3 tentativas x busy de 5 s, mais pausas). O relatório do E6-2 dizia ~50 s.
- Limite de hash na recuperação é sobre a soma dos PDFs (2 GiB), não por arquivo.
- Restauração aceita livro sem PDF só quando o backup o registrou em `ausentes` (D3).

---

### 9.7 Riscos e lacunas do E5 (busca e reindexação; pendente do G6)

Atualização de 2026-12-13 (Ulisses), lendo o código. Mesmo formato do 9.6: o que foi provado por teste automático, o que não foi, e as divergências. Números vêm dos registros (CURRENT_STATUS, CHANGELOG, APPROVALS) e não foram reexecutados aqui.

**Provado por teste automático ou medido nos relatórios:**

- Fechamento do bloco (2026-12-13): build com 0 avisos; Domain 106, Application 994, Infrastructure 1.774, Desktop 1.378, total **4.252 testes passando** em rodada completa; hashes dos 16 livros inalterados.
- Extração da amostra: 6.328 páginas lidas, 6.285 com texto, zero U+FFFD (CURRENT_STATUS, E5-1/E5-2).
- Índice: 16 livros copiados geram 6.285 linhas em `document_page`; `integrity-check` ok; a palavra de cada livro acha a página; `VACUUM INTO` preserva o FTS (CURRENT_STATUS, E5-2).
- Construtor de consulta: entradas hostis nunca lançam (`EntradasHostis`); golden 384/384 contra limiar de 97% (E5-3, CHANGELOG 2026-12-12).
- Viewer: recall de 99,7% em 4 livros (R-11, relatado no E5-4); testes de paridade JS × C# do casador (`OcorrenciasJsTests`).
- Reindexação: avaliação de versões, fila, uma tentativa por abertura, guarda de backup, cancelamento e pulados, com testes de unidade e de banco (E5-5; relatório do Hefesto).
- Mutações (relatadas em CURRENT_STATUS, E5-2): não apagar páginas antigas derruba 11 testes; commit no `Dispose` derruba 6.

**NÃO provado (fica para o G6, sem marcar como feito):**

1. **Q-02** (`docs/ARCHITECTURE.md` 9.3): a amostra não tem PDF escaneado real nem técnico de várias colunas. O escaneado foi só sintético (1×1). Os limiares de "Parcial" e de "sem texto" foram calibrados só nos 16 livros digitais de coluna única. O gestor não respondeu. Lacuna declarada, não provada.
2. **OCR ruim passa como texto bom:** o classificador olha U+FFFD, controle e proporção de letras. Um OCR com letras trocadas, sem U+FFFD, entra como `Ok`.
3. **Caso p. 89 "mosqueteiros"** (*Os Três Mosqueteiros*): o viewer acha uma ocorrência a menos no painel. Causa não investigada (DEC-043).
4. **Visual real da busca nunca comparado com os prints** de `design/alexandria/busca-no-leitor/`: barra, painel Resultados, régua com tiques, faixa de aviso, estados A-07 e anúncios. Foi tudo verificado só por teste automático.
5. **Alto contraste do WPF** (DEC-040: E7-1 foi pulado) e **DPI real** (100%, 125%, 150%; janela de 1024×700) nas telas de busca.
6. **Roving focus, Home, End e F6** no painel de Resultados: sem teste (E5-4).
7. **Partida real e fila com 16 livros:** a reindexação da primeira abertura não foi medida com o app. `App.OnStartup`, que chama `Iniciar()` da fila, não tem teste automático (nenhum arquivo de teste referencia `OnStartup`).
8. **Falha persistente sem backoff:** um livro que falha sempre (`ExtracaoFalhou`) é tentado em toda abertura, sem limite acumulado nem espera crescente.
9. **Fila não cede à importação:** a fila só espera o coordenador de backup, não a importação do usuário. As duas escritas se serializam pela transação, mas a importação pode ficar mais lenta durante a reindexação.
10. **R3** (revisão do Newt, E5-4): a frase do Enter com lista truncada (200 de N) e a página atual além da última página listada podem confundir. Código: `LinhaAntesDoEnter`, `ConfirmarBuscaAsync`.
11. **M1** (Newt): cerca de 28 notificações `PropertyChanged` por mudança de estado da busca. Custo de interface a medir.
12. **M2** (Newt): cores duplicadas em `TrechoDeBusca`. Manutenção.
13. **M3** (Newt, confirmado no código): o gatilho de busca ao digitar (`QualificaParaABuscaAoDigitar`) usa `Termos[0].Length >= 3` sobre o texto **normalizado**, que ainda tem pontuação. Um termo como `a..` dispara a busca com duas letras.
14. **R5** (Newt): `ConsultasDoIndice` verifica o cancelamento só antes da execução. Uma consulta FTS em andamento não é interrompida. Termo que passa de 200 caracteres depois da normalização de ligaduras é cortado (correção parcial, aplicada no E5-5).
15. **Exceção não observada no envio ao viewer** (confirmado no código): `EnviarAoViewerAsync` é disparado com `_ =` (por exemplo `LimparOcorrenciasAsync` e `DefinirOcorrenciasAsync`, `LeitorViewModel.Busca.cs`). Só captura `OperationCanceledException`, `ObjectDisposedException` e `InvalidOperationException`. Outra exceção fica no `Task` descartado.
16. **Lacunas de teste** (Newt): Esc na ordem completa (nota, gaveta, seleção, busca, voltar), troca de livro com busca em andamento, Enter duplo e ocorrência atrasada.
17. **Corte de 90% do R-11** protege pouco: a medição ficou em 99,7%, e o teste só falha abaixo de 90%.
18. **OCR e escaneado reais:** nenhum dos dois foi exercido no app.
19. **Marcação de ocorrências em página com `/Rotate` ou em layout multi-coluna:** não medida. A medição de `/Rotate` do E4 (12 páginas) é de seleção e destaque. A do E5-4 cobre só 4 livros de texto comum.
20. **F3 e Shift+F3 (R-B6): NÃO aprovados.** A proposta está em `design/alexandria/busca-no-leitor/BUSCA-NO-LEITOR.md` (seção 15) e não foi implementada. Não implementar sem pedido.
21. **Aba "Marcas e notas"** (DEC-044, item 3): aceita pelo gestor em 2026-12-13, com as 3 abas de sempre. A tela real não foi vista (G6).
22. **Texto da frase de nova tentativa** na dica (4.5): não conferido na tela.

**Pendências de decisão (não são decisões):** Q-02; caso p. 89 (investigar no G6); F3 (não aprovado); quando o cancelamento SQLite e a fila de reindexação devem ceder à importação (não decidido); backoff para livro que falha sempre (não decidido). Pendências herdadas de E4 e E6 continuam em `memory/DECISIONS.md`.

**Divergências documento × código (registradas aqui; o código não foi alterado):**

| Assunto | Documento | Código | Situação |
|---|---|---|---|
| Comandos de busca na viewer | 3.2: `definirBusca` / `limparBusca` | `definirOcorrencias` / `limparOcorrencias` | SUBSTITUÍDO (3.2.1); DEC-046, item 3 |
| `IIndiceTexto.BuscarAsync` e `ObterTextoDaPaginaAsync` | 2.7 | Só `IConsultasDoIndice.BuscarAsync`; `ObterTextoDaPaginaAsync` não existe | SUBSTITUÍDO (2.7.1); DEC-046, item 2 |
| `IExtratorTexto.ExtrairAsync` (`IAsyncEnumerable`) | 2.4 | `IExtratorDePaginas` com callback | SUBSTITUÍDO; desvio aprovado no E5-1 |
| `IReindexarBiblioteca` (`Task`, `ProgressoReindexacao`) | 2.4 | `Task<ResumoDaReindexacao>`, `ProgressoDaReindexacao` | SUBSTITUÍDO (2.4) |
| `IClassificadorDeTexto` (`SituacaoDaPagina`) | 2.4 | `ClasseDaPagina` | SUBSTITUÍDO (2.4) |
| `ResultadoIndexacao` | 2.4 | `ResultadoDaIndexacao` | Nome diferente no código; sem efeito de comportamento |
| Tokenizador como parte de `VersaoIndice` | 4.7 | Não gravado | Não implementado |
| Nova tentativa automática de `ExtracaoFalhou` | 4.5 | Feita na abertura seguinte (E5-5) | Implementado |
| Dobra v2 das 11 letras | 4.6 (não existia) | `NormalizadorDeTexto` v2 | Acrescentado (DEC-045) |
| `ExtratorPdfPigLayout` | 2.4 (alternativa) | Não existe | Plano B só no papel |
| `Truncado` | 2.5 (um só aviso) | Dois: `Truncado` (lista) e `ConsultaTruncada` (texto) | Detalhado em 2.7.1 |
| `IIndiceTexto.SubstituirLivroAsync` e `RemoverLivroAsync` | 2.7 | Recebem `ResumoDoIndice` e devolvem `bool` / `int` | SUBSTITUÍDO (2.7) |

---

### 9.8 Riscos e lacunas do E7 para o G6 (distribuição e E7-5)

Atualização de 2026-12-14 (Ulisses), lendo o código. Mesmo formato de 9.6 e 9.7: o que foi provado por teste automático, o que não foi, e as divergências. Os números vêm de `memory/CURRENT_STATUS.md` e não foram reexecutados aqui.

**Provado por teste automático ou relatado nos registros:**

- Suíte completa do Desktop com o E7-5: 4.496 testes passando, com build 0 avisos. Por projeto: Domain 106, Application 1.037, Infrastructure 1.885, Desktop 1.468 (CURRENT_STATUS, 2026-12-14).
- Scripts de distribuição com testes próprios em `tests/Alexandria.Infrastructure.Tests/Distribuicao/`. O `.iss` **não** é compilado nos testes.
- Estado de A-01 a A-07 e Q-10: 9.2.1.

**NÃO provado (fica para o G6, sem marcar como feito):**

1. **Compilar `instalador\Alexandria.iss` no ISCC.** Diretivas marcadas "VERIFICAR NO ISCC": `x64compatible` (exige Inno Setup 6.3 ou mais novo), `ForceCloseApplications` (fixado em "no") e `BrazilianPortuguese.isl` (acompanha o Inno Setup 6; não conferido).
   **Atualização G7 (2026-12-15, Ulisses): trecho sobre `ForceCloseApplications` SUBSTITUÍDO.** `ForceCloseApplications` não existe no Inno 6.7.4. O `.iss` usa `CloseApplications=yes` (`instalador\Alexandria.iss`, linhas 70 a 74) e compila no ISCC: comentário "CONFERIDO NO ISCC (G6)" no próprio `.iss` e CHANGELOG, 2026-12-14. `x64compatible` e `BrazilianPortuguese.isl`: [NÃO CONFERIDO nesta atualização].
2. **Instalar, atualizar por cima e desinstalar** em máquina limpa, com e sem WebView2. Conferir que `dados\` sobrevive à desinstalação (o script pergunta; o padrão é Não).
3. **WebView2 ausente de verdade.** O instalador só informa. O app verifica na partida (mensagem própria com o endereço).
4. **SmartScreen e assinatura.** Setup e `Alexandria.exe` sem assinatura; aviso esperado no primeiro uso (7(e) item 6).
5. **Ícone do instalador e `AppPublisher` ("ALEXANDRIA")** são provisórios.
6. **Tamanho do Setup.** "~100 MB" é estimativa (publicação de teste: 236,4 MB; zip de ~103 MB). Não medido com o ISCC.
   **Atualização G7 (2026-12-15, Ulisses): SUBSTITUÍDO.** Medido o arquivo `artefatos\instalador\Alexandria-0.1.0-Setup.exe`: 78.793.899 bytes (75,1 MiB); SHA-256 `ce2344d848e2dcb082905a56935558c6f45b95d02a699d7f34855459d5e4b2eb`, igual ao `.sha256` ao lado do arquivo. Este Setup é o da versão 0.1.0 testado no G6. O Setup 1.0.0 ainda não foi gerado.
7. **Detecção de arquivo alterado: limite do hash e da data.** `file_mtime_utc` guarda o instante da importação, não a data de modificação do PDF (`IConsultasDeReferenciaDosArquivos.cs`, comentário de ATENCAO). Por isso `ConferirArquivoDoLivro` quase nunca vê a igualdade de tamanho e data e vai ao SHA-256. O hash fica guardado por (tamanho, data observada) em `avisos\arquivos-alterados.json`. Se o PDF for trocado por outro de mesmo tamanho e mesma data de modificação, e já houve uma conferência anterior, o hash guardado é reaproveitado e a troca não aparece. Não verifiquei se há teste para esse caso. Corrigir na origem (gravar a data real na importação) muda `ImportarUmLivro` e exige decisão própria.
8. **Selo "PDF alterado" na Estante.** Com tamanho diferente, aparece direto. Com tamanho igual, só aparece depois de uma conferência guardada (`VerificadorDeArquivosAlterados.EstaAlterado`). Ou seja, depois do 1º abrir do livro.
9. **Encerramento da sessão do Windows.** `MainWindow.xaml.cs` tenta gravar só as notas, em até 2 s (`PrazoDoEncerramentoDaSessao`). A posição de leitura não é gravada nesse caminho.
10. **Aviso de PDF digitalizado (`PdfSemTexto`) não atualiza ao vivo.** É definido na abertura (`LeitorViewModel.cs`, linha 250). Relato do Hefesto (E7-5).
11. **Texto "A lista foi atualizada."** (`TextosDeNotas.cs`, linhas 203 e 208) é apontado como inalcançável no caminho `DestaqueNaoEncontrado` (relato do Hefesto). Não reconfirmei a inalcançabilidade: o código de erro também é tratado em `LeitorViewModel.Notas.cs`, linha 736.
12. **Cópias pré-migração (DATA-MODEL 5.3).** Em falha persistente da migração, cada tentativa cria uma cópia nova; a poda só roda após sucesso. Não há comando no app para restaurar uma cópia (a restauração pela pasta é manual).
13. **`EstadoDoIndice.Para(ExtracaoFalhou)` devolve `unexpected` fixo** no caminho do INSERT (`RepositorioDeLivros.cs`, linha 161). Em `IndiceDeTexto.cs`, linha 113, só o campo de estado vem de `Para`; o código de erro vem de `CodigoDaCausa`. Não conferi se `ExtracaoFalhou` chega ao INSERT (DATA-MODEL 2.4.1 diz que não). Sem efeito conhecido; pendente do Newt.
14. **F10 não tratado.** Não há ocorrência de `F10` no Desktop: a tecla entra no modo de menu do Windows (E3-4).
15. **Ctrl+O no Leitor** está implementado (E3-5, `ColaboradoresDoLeitor`). Não foi verificado com o seletor real do Windows.

**Atualização G7 (2026-12-15, Ulisses):** versão de entrega **1.0.0** (`Directory.Build.props`, DEC-057). A caixa "Abrir o ALEXANDRIA agora" fica desmarcada por padrão (`instalador\Alexandria.iss`, linha 107, `unchecked`; APPROVALS, "G7 — Decisões de entrega"). Nome previsto do Setup final: `Alexandria-1.0.0-Setup.exe`, ainda não gerado (a Shaka gera). Os trechos 1 e 6 acima foram marcados como substituídos; o texto original foi mantido.

**Divergências documento × código (registradas; o código não foi alterado):**

| Assunto | Documento | Código | Situação |
|---|---|---|---|
| WebView2 ausente no instalador | 7(e) item 2: verificar e instalar (bootstrapper ou standalone) | `Alexandria.iss` só mostra mensagem informativa; nada é baixado | Divergência. Pendência do gestor (DECISIONS, pendências do E7) |
| ReadyToRun | 7(e) item 1: "a medir" | Não ativado | Consistente com DEC-021 |
| Validação da cópia pré-migração | DATA-MODEL 5.3, item 1: `integrity_check` | `application_id`, `user_version` e `quick_check` (`CopiaPreMigracao.cs`) | Divergência. Atualizado em DATA-MODEL 5.3 |
| Data do arquivo na detecção | DATA-MODEL 2.4: "data de modificação do arquivo" | `file_mtime_utc` guarda o instante da importação | Divergência (item 7 acima) |
| Marcação de `anchor_status` na detecção | DATA-MODEL 3.4, passo 6: detecção marca `needs_review` no MVP | Detecção não grava nada no banco (`ConferenciaDoArquivo.cs`) | Divergência. DEC-048 manda só avisar; decidir se fica pós-MVP |
| Contratos de arquivo alterado | ARCHITECTURE 2.x não cita `IConferirArquivoDoLivro`, `IDispensarAvisoDeArquivoAlterado` nem `IRegistroDeArquivosConferidos` | Existem em `Application/Leitura` | Extensão sem ratificação. Proposta: ratificar, como em DEC-035 |
| Ferramenta de empacotamento | 7(e) item 2: "a escolher no E7 (por exemplo Inno Setup)" | Inno Setup 6 escolhido (G5, 2026-12-13) | Consistente. Licença do Inno Setup não conferida |

---

## Apêndice. Fontes consultadas em 2026-12-07

| Assunto | Fonte | Observação |
|---|---|---|
| Política de suporte do .NET | `https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core` | Datas de lançamento e fim de suporte de .NET 8, 9, 10 e 11 |
| SOs suportados .NET 10 e 11 | `https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md` e `.../11.0/supported-os.md` | Linhas do Windows 10 sem 22H2; siglas "(E)" e "(IoT)" não definidas na página |
| Distribuição do WebView2 | `https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution` (atualizada em 2026-10-02) | Evergreen, bootstrapper ~2 MB, Fixed Version > 250 MB, detecção pela chave `pv`, atualização do runtime |
| Hospedagem do WebView2 | `https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/windowed-vs-visual-hosting` | Janela, janela para visual, visual |
| `WebView2CompositionControl` | `https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.wpf.webview2compositioncontrol` (atualizada em 2026-11-21) | Captura por `GraphicsCaptureSession`, taxas de quadros menores, `UseLayoutRounding` |
| Licença do PDFium | `https://pdfium.googlesource.com/pdfium/+/refs/heads/main/LICENSE` | BSD-3 no cabeçalho e Apache 2.0 no texto |
| Licença das fontes Liberation | `https://github.com/liberationfonts/liberation-fonts/blob/main/LICENSE` | SIL OFL 1.1 no repositório oficial; **conflita** com o relato da PoC-1 sobre o pdfjs-dist |
| Versões e licenças de pacotes | `https://api.nuget.org/v3-flatcontainer/<id>/...` e `.nuspec` | Dapper 2.1.100, CommunityToolkit.Mvvm 8.4.2, Serilog 4.4.2, Serilog.Sinks.File 8.0.0, Serilog.Extensions.Logging 11.0.1, Microsoft.Extensions.* 11.0.0, Microsoft.Data.Sqlite 11.0.0, xunit 2.9.3, xunit.runner.visualstudio 4.0.2, Microsoft.NET.Test.Sdk 18.12.0, coverlet.collector 10.1.1, PdfPig 0.1.16, PDFiumCore 157.0.8100, bblanchon.PDFium.Win32 160.0.8193, WebView2 1.0.4370.26 |
| Resultados das PoCs | `docs/POC-1-RELATORIO.md`, `docs/POC-2-RELATORIO.md` | Todos os rótulos **[MEDIDO]** vêm daqui |

**Pendências deste documento:** parecer de Orochi sobre 7(i), A-01 a A-07 e Q-10; respostas do gestor às decisões 7(a) a 7(k) e Q-01 a Q-10. Reconciliação com `DATA-MODEL.md`: concluída em 2026-12-07; as divergências D1 e D7 aguardam o gestor.
