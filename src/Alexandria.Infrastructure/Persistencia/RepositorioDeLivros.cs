using Alexandria.Application.Catalogo;
using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// <c>Livro</c> em duas tabelas: <c>book</c> (catalogo) e <c>book_file</c> (PDF gerenciado). O mapeamento e explicito
/// (apelidos de coluna para uma linha tipada; escrita com parametros nomeados): nenhum manipulador global do Dapper
/// e registrado, entao nada aqui muda o comportamento de outro codigo do processo.
/// A conexao pertence a quem a criou (a unidade de trabalho ou a consulta). SqliteException vira
/// <see cref="FalhaDePersistenciaException"/>; qualquer outra excecao e defeito e segue adiante.
/// </summary>
internal sealed class RepositorioDeLivros : IRepositorioLivros
{
    private const string SelecionarLivros =
        "SELECT b.id AS Id, b.title AS Titulo, b.author AS Autor, b.publisher AS Editora, b.year AS Ano, " +
        "b.description AS Descricao, b.meta_source AS Fonte, f.rel_path AS ArquivoRelativo, f.original_filename AS NomeOriginal, " +
        "f.size_bytes AS TamanhoBytes, f.sha256 AS Hash, f.page_count AS TotalPaginas, f.index_state AS EstadoDoIndice, " +
        "f.normalizer_version AS VersaoIndice, f.imported_at AS ImportadoEm, rp.last_read_at AS UltimaLeituraEm, " +
        "b.cover_mode AS CapaModo, b.cover_page AS CapaPagina " +
        "FROM book b JOIN book_file f ON f.book_id = b.id LEFT JOIN reading_progress rp ON rp.book_id = b.id ";

    private const string SelecionarResumos =
        "SELECT b.id AS Id, b.title AS Titulo, b.author AS Autor, f.page_count AS TotalPaginas, f.index_state AS EstadoDoIndice, " +
        "f.imported_at AS ImportadoEm, rp.last_read_at AS UltimaLeituraEm, rp.page AS PaginaAtual, " +
        "b.cover_mode AS CapaModo, b.cover_page AS CapaPagina " +
        "FROM book b JOIN book_file f ON f.book_id = b.id LEFT JOIN reading_progress rp ON rp.book_id = b.id ";

    /// <summary>Substring em search_key (titulo + autor + editora ja normalizados); o termo chega normalizado e com os curingas escapados.</summary>
    private const string FiltroDeTexto = "WHERE (@termo = '' OR b.search_key LIKE '%' || @termo || '%' ESCAPE '\\') ";

    private readonly SqliteConnection _conexao;

    public RepositorioDeLivros(SqliteConnection conexao) => _conexao = conexao;

    public Task<Livro?> ObterAsync(LivroId id, CancellationToken ct) =>
        Proteger(async () =>
        {
            var linha = await _conexao.QuerySingleOrDefaultAsync<LinhaDeLivro>(new CommandDefinition(
                SelecionarLivros + "WHERE b.id = @id", new { id = TextoDoId(id) }, cancellationToken: ct)).ConfigureAwait(false);
            return linha?.ParaLivro();
        });

    public Task<Livro?> ObterPorHashAsync(HashSha256 hash, CancellationToken ct) =>
        Proteger(async () =>
        {
            var linha = await _conexao.QueryFirstOrDefaultAsync<LinhaDeLivro>(new CommandDefinition(
                SelecionarLivros + "WHERE f.sha256 = @hash ORDER BY b.created_at, b.id LIMIT 1",
                new { hash = hash.Hex }, cancellationToken: ct)).ConfigureAwait(false);
            return linha?.ParaLivro();
        });

    public Task<IReadOnlyList<Livro>> ListarAsync(CancellationToken ct) =>
        Proteger<IReadOnlyList<Livro>>(async () =>
        {
            var linhas = await _conexao.QueryAsync<LinhaDeLivro>(new CommandDefinition(
                SelecionarLivros + "ORDER BY b.created_at DESC, b.id DESC", cancellationToken: ct)).ConfigureAwait(false);
            return linhas.Select(l => l.ParaLivro()).ToList();
        });

    public Task<int> ContarAsync(CancellationToken ct) =>
        Proteger(() => _conexao.ExecuteScalarAsync<int>(new CommandDefinition("SELECT count(*) FROM book", cancellationToken: ct)));

    public Task<IReadOnlyList<LivroResumo>> ListarResumosAsync(ConsultaLivros consulta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        return Proteger<IReadOnlyList<LivroResumo>>(async () =>
        {
            var linhas = await _conexao.QueryAsync<LinhaDeResumo>(new CommandDefinition(
                SelecionarResumos + FiltroDeTexto + " ORDER BY " + Ordenacao(consulta) + " LIMIT @limite OFFSET @deslocamento",
                new { termo = TermoDeBusca.Preparar(consulta.Texto), limite = consulta.Limite ?? -1, deslocamento = consulta.Deslocamento },
                cancellationToken: ct)).ConfigureAwait(false);
            return linhas.Select(l => l.ParaResumo()).ToList();
        });
    }

    public Task<int> ContarCorrespondentesAsync(string? texto, CancellationToken ct) =>
        Proteger(() => _conexao.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM book b " + FiltroDeTexto, new { termo = TermoDeBusca.Preparar(texto) }, cancellationToken: ct)));

    public Task<LivroResumo?> ObterUltimoLidoAsync(CancellationToken ct) =>
        Proteger(async () =>
        {
            var linha = await _conexao.QueryFirstOrDefaultAsync<LinhaDeResumo>(new CommandDefinition(
                SelecionarResumos + "WHERE rp.last_read_at IS NOT NULL ORDER BY rp.last_read_at DESC, b.created_at DESC, b.id DESC LIMIT 1",
                cancellationToken: ct)).ConfigureAwait(false);
            return linha?.ParaResumo();
        });

    public Task<ContagemRemocao> ContarDependentesAsync(LivroId id, CancellationToken ct) =>
        Proteger(async () =>
        {
            var (destaques, notas, marcadores) = await _conexao.QuerySingleAsync<(int, int, int)>(new CommandDefinition(
                "SELECT (SELECT count(*) FROM highlight WHERE book_id = @id), (SELECT count(*) FROM note WHERE book_id = @id), " +
                "(SELECT count(*) FROM bookmark WHERE book_id = @id)",
                new { id = TextoDoId(id) }, cancellationToken: ct)).ConfigureAwait(false);
            return new ContagemRemocao(destaques, notas, marcadores);
        });

    public Task<bool> RemoverAsync(LivroId id, CancellationToken ct) =>
        Proteger(async () =>
        {
            // ON DELETE CASCADE leva book_file, reading_progress, bookmark, highlight, note e (pelos gatilhos) o indice FTS.
            var linhas = await _conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM book WHERE id = @id", new { id = TextoDoId(id) }, cancellationToken: ct)).ConfigureAwait(false);
            return linhas == 1;
        });

    /// <summary>
    /// So fragmentos fixos: o texto do usuario nunca chega aqui. Toda ordenacao termina em book.id (chave unica), entao e total e estavel.
    /// Livros sem autor ficam no fim e nunca abertos ficam no fim da ordem por leitura, nos dois sentidos.
    /// </summary>
    private static string Ordenacao(ConsultaLivros consulta)
    {
        var sentido = consulta.Direcao == DirecaoDaOrdenacao.Crescente ? "ASC" : "DESC";
        return consulta.Campo switch
        {
            CampoDeOrdenacao.Titulo => $"b.title_sort {sentido}, b.id {sentido}",
            CampoDeOrdenacao.Autor => $"(b.author_sort = '') ASC, b.author_sort {sentido}, b.title_sort {sentido}, b.id {sentido}",
            CampoDeOrdenacao.ImportadoEm => $"b.created_at {sentido}, b.id {sentido}",
            CampoDeOrdenacao.LidoEm => $"(rp.last_read_at IS NULL) ASC, rp.last_read_at {sentido}, b.created_at DESC, b.id DESC",
            _ => throw new ArgumentOutOfRangeException(nameof(consulta), consulta.Campo, null),
        };
    }

    public Task AdicionarAsync(Livro livro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(livro);
        if (livro.UltimaLeituraEm is not null)
        {
            throw new ArgumentException("Um livro novo nao tem leitura registrada.", nameof(livro));
        }

        return Proteger(async () =>
        {
            var criadoEm = TempoNoBanco.Formatar(livro.ImportadoEm);
            var titulo = TextoDeBusca.Normalizar(livro.Titulo);
            var autor = TextoDeBusca.Normalizar(livro.Autor);

            await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT INTO book (id, title, author, publisher, year, description, meta_source, title_sort, author_sort, search_key, created_at, updated_at, cover_mode, cover_page) " +
                "VALUES (@id, @titulo, @autor, @editora, @ano, @descricao, @fonte, @tituloSort, @autorSort, @chave, @em, @em, @capaModo, @capaPagina)",
                new
                {
                    id = TextoDoId(livro.Id),
                    titulo = livro.Titulo,
                    autor = livro.Autor,
                    editora = livro.Editora,
                    ano = livro.Ano,
                    descricao = livro.Descricao,
                    fonte = FonteNoBanco.Para(livro.Fonte),
                    tituloSort = titulo,
                    autorSort = autor,
                    chave = TextoDeBusca.Normalizar($"{livro.Titulo} {livro.Autor} {livro.Editora}"),
                    em = criadoEm,
                    capaModo = CapaNoBanco.Modo(livro.Capa.Modo),
                    capaPagina = livro.Capa.Pagina,
                },
                cancellationToken: ct)).ConfigureAwait(false);

            var (estado, codigoDeErro) = EstadoDoIndice.Para(livro.SituacaoTexto);
            await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT INTO book_file (id, book_id, rel_path, original_filename, size_bytes, sha256, page_count, file_mtime_utc, " +
                "imported_at, index_state, index_error_code, normalizer_version, created_at, updated_at) " +
                "VALUES (@id, @livro, @caminho, @nome, @tamanho, @hash, @paginas, @em, @em, @estado, @codigoDeErro, @versao, @em, @em)",
                new
                {
                    id = IdentificadoresV7.Novo(livro.ImportadoEm).ToString("D"),
                    livro = TextoDoId(livro.Id),
                    caminho = livro.ArquivoRelativo,
                    nome = livro.NomeOriginal,
                    tamanho = livro.TamanhoBytes,
                    hash = livro.Hash.Hex,
                    paginas = livro.TotalPaginas,
                    estado,
                    codigoDeErro,
                    versao = livro.VersaoIndice == 0 ? (int?)null : livro.VersaoIndice,
                    em = criadoEm,
                },
                cancellationToken: ct)).ConfigureAwait(false);
            return 0;
        });
    }

    public Task<bool> AtualizarMetadadosManuaisAsync(LivroId id, string titulo, string? autor, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(titulo);
        return Atualizar(id, titulo, autor, FonteDosMetadados.Manual, apenasSeNaoManual: false, ct);
    }

    public Task<bool> AplicarMetadadosAutomaticosAsync(LivroId id, MetadadosResolvidos metadados, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(metadados);
        if (metadados.Fonte == FonteDosMetadados.Manual)
        {
            throw new ArgumentException("Metadados automaticos nao podem ter a fonte manual.", nameof(metadados));
        }

        return Atualizar(id, metadados.Titulo, metadados.Autor, metadados.Fonte, apenasSeNaoManual: true, ct);
    }

    /// <summary>
    /// updated_at nao e tocado aqui: o gatilho trg_book_touch o atualiza porque o valor nao mudou na instrucao.
    /// O filtro <c>meta_source &lt;&gt; 'manual'</c> fica no proprio UPDATE (atomico): nao ha janela entre ler e gravar.
    /// </summary>
    private Task<bool> Atualizar(LivroId id, string titulo, string? autor, FonteDosMetadados fonte, bool apenasSeNaoManual, CancellationToken ct) =>
        Proteger(async () =>
        {
            var editoras = (await _conexao.QueryAsync<string?>(new CommandDefinition(
                "SELECT publisher FROM book WHERE id = @id", new { id = TextoDoId(id) }, cancellationToken: ct)).ConfigureAwait(false)).ToList();
            if (editoras.Count == 0)
            {
                return false;
            }

            var linhas = await _conexao.ExecuteAsync(new CommandDefinition(
                "UPDATE book SET title = @titulo, author = @autor, meta_source = @fonte, title_sort = @tituloSort, " +
                "author_sort = @autorSort, search_key = @chave WHERE id = @id" + (apenasSeNaoManual ? " AND meta_source <> 'manual'" : ""),
                new
                {
                    id = TextoDoId(id),
                    titulo,
                    autor,
                    fonte = FonteNoBanco.Para(fonte),
                    tituloSort = TextoDeBusca.Normalizar(titulo),
                    autorSort = TextoDeBusca.Normalizar(autor),
                    chave = TextoDeBusca.Normalizar($"{titulo} {autor} {editoras[0]}"),
                },
                cancellationToken: ct)).ConfigureAwait(false);
            return linhas == 1;
        });

    public Task<bool> DefinirCapaAsync(LivroId id, EscolhaDaCapa capa, CancellationToken ct) =>
        Proteger(async () =>
        {
            // So as duas colunas da capa; o gatilho trg_book_touch atualiza updated_at (nada na Estante ordena por ele).
            var linhas = await _conexao.ExecuteAsync(new CommandDefinition(
                "UPDATE book SET cover_mode = @modo, cover_page = @pagina WHERE id = @id",
                new { id = TextoDoId(id), modo = CapaNoBanco.Modo(capa.Modo), pagina = capa.Pagina }, cancellationToken: ct)).ConfigureAwait(false);
            return linhas == 1;
        });

    private static string TextoDoId(LivroId id) => id.Valor.ToString("D");

    private static async Task<T> Proteger<T>(Func<Task<T>> operacao)
    {
        try
        {
            return await operacao().ConfigureAwait(false);
        }
        catch (SqliteException e)
        {
            // Sem a mensagem do SQLite (pode trazer SQL e nomes): so o codigo, e a causa fica na InnerException para o log.
            throw new FalhaDePersistenciaException($"O banco recusou a operacao (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    private sealed class LinhaDeResumo
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string? Autor { get; set; }
        public int TotalPaginas { get; set; }
        public string EstadoDoIndice { get; set; } = "";
        public string ImportadoEm { get; set; } = "";
        public string? UltimaLeituraEm { get; set; }
        public int? PaginaAtual { get; set; }
        public string CapaModo { get; set; } = "first";
        public int? CapaPagina { get; set; }

        public LivroResumo ParaResumo() => new(
            new LivroId(Guid.Parse(Id)), Titulo, Autor, TotalPaginas, EstadoDoIndice.ParaSituacao(),
            TempoNoBanco.Ler(ImportadoEm), UltimaLeituraEm is null ? null : TempoNoBanco.Ler(UltimaLeituraEm), PaginaAtual)
        {
            Capa = CapaNoBanco.Ler(CapaModo, CapaPagina),
        };
    }

    private sealed class LinhaDeLivro
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string? Autor { get; set; }
        public string? Editora { get; set; }
        public int? Ano { get; set; }
        public string? Descricao { get; set; }
        public string Fonte { get; set; } = "";
        public string ArquivoRelativo { get; set; } = "";
        public string NomeOriginal { get; set; } = "";
        public long TamanhoBytes { get; set; }
        public string Hash { get; set; } = "";
        public int TotalPaginas { get; set; }
        public string EstadoDoIndice { get; set; } = "";
        public int? VersaoIndice { get; set; }
        public string ImportadoEm { get; set; } = "";
        public string? UltimaLeituraEm { get; set; }
        public string CapaModo { get; set; } = "first";
        public int? CapaPagina { get; set; }

        public Livro ParaLivro() => new(
            new LivroId(Guid.Parse(Id)), Titulo, Autor, Editora, Ano, Descricao, Fonte.ParaFonte(), ArquivoRelativo, NomeOriginal, TamanhoBytes,
            new HashSha256(Hash), TotalPaginas, EstadoDoIndice.ParaSituacao(), VersaoIndice ?? 0,
            TempoNoBanco.Ler(ImportadoEm), LeituraCoerente(), CapaNoBanco.Ler(CapaModo, CapaPagina));

        /// <summary>
        /// O relogio do computador pode voltar (ajuste manual, bateria, fuso): o banco aceita uma leitura anterior a importacao, mas o
        /// dominio nao. Um livro assim nao pode ficar impossivel de abrir ou remover; a leitura sobe ate a data de importacao.
        /// </summary>
        private DateTimeOffset? LeituraCoerente()
        {
            if (UltimaLeituraEm is null)
            {
                return null;
            }

            var importado = TempoNoBanco.Ler(ImportadoEm);
            var leitura = TempoNoBanco.Ler(UltimaLeituraEm);
            return leitura < importado ? importado : leitura;
        }
    }
}

/// <summary>SituacaoTexto &lt;-&gt; book_file.index_state e index_error_code (ARCHITECTURE 2.0).</summary>
internal static class EstadoDoIndice
{
    public static (string Estado, string? CodigoDeErro) Para(SituacaoTexto situacao) => situacao switch
    {
        SituacaoTexto.NaoIndexado => ("not_started", null),
        SituacaoTexto.Ok => ("completed", null),
        SituacaoTexto.Parcial => ("partial", null),
        SituacaoTexto.SemCamadaDeTexto => ("no_text", null),
        SituacaoTexto.ExtracaoFalhou => ("error", "unexpected"), // o CHECK exige um codigo; o detalhe vem com a extracao (E5)
        _ => throw new ArgumentOutOfRangeException(nameof(situacao), situacao, null),
    };

    /// <summary>"running" nao e usado pelo app (indexacao por livro e uma transacao so) e volta a ser reindexado.</summary>
    public static SituacaoTexto ParaSituacao(this string estado) => estado switch
    {
        "not_started" or "running" => SituacaoTexto.NaoIndexado,
        "completed" => SituacaoTexto.Ok,
        "partial" => SituacaoTexto.Parcial,
        "no_text" => SituacaoTexto.SemCamadaDeTexto,
        "error" => SituacaoTexto.ExtracaoFalhou,
        _ => throw new InvalidOperationException($"index_state desconhecido: {estado}."),
    };
}

/// <summary>FonteDosMetadados &lt;-&gt; book.meta_source (DATA-MODEL 2.1: 'pdf', 'filename', 'manual').</summary>
internal static class FonteNoBanco
{
    public static string Para(FonteDosMetadados fonte) => fonte switch
    {
        FonteDosMetadados.Pdf => "pdf",
        FonteDosMetadados.NomeDoArquivo => "filename",
        FonteDosMetadados.Manual => "manual",
        _ => throw new ArgumentOutOfRangeException(nameof(fonte), fonte, null),
    };

    public static FonteDosMetadados ParaFonte(this string meta) => meta switch
    {
        "pdf" => FonteDosMetadados.Pdf,
        "filename" => FonteDosMetadados.NomeDoArquivo,
        "manual" => FonteDosMetadados.Manual,
        _ => throw new InvalidOperationException($"meta_source desconhecido: {meta}."),
    };
}

/// <summary>EscolhaDaCapa &lt;-&gt; book.cover_mode e book.cover_page (DATA-MODEL, esquema 2).</summary>
internal static class CapaNoBanco
{
    public static string Modo(ModoDaCapa modo) => modo switch
    {
        ModoDaCapa.Primeira => "first",
        ModoDaCapa.Pagina => "page",
        ModoDaCapa.Desenhada => "drawn",
        _ => throw new ArgumentOutOfRangeException(nameof(modo), modo, null),
    };

    /// <summary>
    /// Leitura tolerante: o banco garante coerencia (CHECK e gatilhos), mas um valor que escape (banco editado a mao) nunca impede abrir a Estante.
    /// Modo desconhecido ou "page" sem pagina valida vira pagina 1; pagina em modo que nao a usa e ignorada.
    /// </summary>
    public static EscolhaDaCapa Ler(string? modo, int? pagina) => modo switch
    {
        "drawn" => EscolhaDaCapa.Desenhada,
        "page" when pagina is >= 1 => EscolhaDaCapa.DaPagina(pagina.Value),
        _ => EscolhaDaCapa.Primeira,
    };
}
