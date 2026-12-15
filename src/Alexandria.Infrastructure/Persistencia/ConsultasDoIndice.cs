using Alexandria.Application.Busca;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// A busca no indice FTS5 (DATA-MODEL 4.4), em conexao propria e transacao de leitura (um retrato so do banco entre as tres consultas). Regras de seguranca:
/// <list type="bullet">
/// <item>O texto do usuario NUNCA entra no SQL: o MATCH recebe <see cref="ConsultaFts.Expressao"/> (montada so pelo construtor) como PARAMETRO; o SQL e constante.</item>
/// <item>Toda consulta filtra por <c>book_file_id</c> do livro pedido, alem da faixa de rowid (otimizacao); o filtro por livro e o que garante o isolamento.</item>
/// <item>As marcas do <c>highlight()</c> sao U+0002/U+0003, que o normalizador da indexacao remove de todo texto.</item>
/// </list>
/// </summary>
public sealed class ConsultasDoIndice : IConsultasDoIndice
{
    /// <summary>As paginas do livro que casam, com a contagem de ocorrencias SEM trazer o texto: cada marca soma 2 caracteres ao texto (as marcas tem 1 caractere).</summary>
    private const string SqlContagens =
        "SELECT dp.page AS Pagina, " +
        "       (length(highlight(document_page_fts, 0, @inicio, @fim)) - length(dp.text_index)) / 2 AS Ocorrencias " +
        "FROM document_page_fts " +
        "JOIN document_page dp ON dp.id = document_page_fts.rowid " +
        "WHERE document_page_fts MATCH @consulta " +
        "  AND document_page_fts.rowid BETWEEN (SELECT min(id) FROM document_page WHERE book_file_id = @arquivo) " +
        "                                  AND (SELECT max(id) FROM document_page WHERE book_file_id = @arquivo) " +
        "  AND dp.book_file_id = @arquivo " +
        "ORDER BY dp.page";

    /// <summary>
    /// CAMINHO RAPIDO: pagina, contagem e texto marcado numa consulta so, limitada a <c>@maximo</c> paginas. Se voltar menos que isso, e o livro todo (uma execucao
    /// do MATCH em vez de duas: o MATCH de frase com palavras comuns custa dezenas de ms).
    /// </summary>
    private const string SqlRapida =
        "SELECT dp.page AS Pagina, highlight(document_page_fts, 0, @inicio, @fim) AS TextoMarcado " +
        "FROM document_page_fts " +
        "JOIN document_page dp ON dp.id = document_page_fts.rowid " +
        "WHERE document_page_fts MATCH @consulta " +
        "  AND document_page_fts.rowid BETWEEN (SELECT min(id) FROM document_page WHERE book_file_id = @arquivo) " +
        "                                  AND (SELECT max(id) FROM document_page WHERE book_file_id = @arquivo) " +
        "  AND dp.book_file_id = @arquivo " +
        "ORDER BY dp.page LIMIT @maximo";

    /// <summary>Ate quantas paginas o caminho rapido traz de uma vez (cada uma carrega o texto: ~7 KB).</summary>
    private const int PaginasNoCaminhoRapido = 150;

    /// <summary>O texto marcado das primeiras paginas (ate <c>@ultima</c>), na mesma forma da consulta de contagem.</summary>
    private const string SqlTextos =
        "SELECT dp.page AS Pagina, highlight(document_page_fts, 0, @inicio, @fim) AS TextoMarcado " +
        "FROM document_page_fts " +
        "JOIN document_page dp ON dp.id = document_page_fts.rowid " +
        "WHERE document_page_fts MATCH @consulta " +
        "  AND document_page_fts.rowid BETWEEN (SELECT min(id) FROM document_page WHERE book_file_id = @arquivo) " +
        "                                  AND (SELECT max(id) FROM document_page WHERE book_file_id = @arquivo) " +
        "  AND dp.book_file_id = @arquivo " +
        "  AND dp.page <= @ultima " +
        "ORDER BY dp.page";

    private const string SqlArquivo =
        "SELECT id AS Id, index_state AS Estado, index_error_code AS Codigo, page_count AS TotalPaginas, pages_with_text AS ComTexto, pages_failed AS Falhas " +
        "FROM book_file WHERE book_id = @livro";

    private const string SqlSituacao =
        "SELECT book_id AS IdDoLivro, index_state AS Estado, index_error_code AS Codigo, extractor AS Extrator, " +
        "       extractor_version AS VersaoDoExtrator, normalizer_version AS VersaoDoNormalizador " +
        "FROM book_file";

    private static readonly string Inicio =OcorrenciasNoTexto.Inicio.ToString();
    private static readonly string Fim = OcorrenciasNoTexto.Fim.ToString();

    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDoIndice(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public async Task<PaginasEncontradas?> BuscarAsync(LivroId id, ConsultaFts consulta, int limiteDeOcorrencias, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        ArgumentOutOfRangeException.ThrowIfLessThan(limiteDeOcorrencias, 1);
        if (consulta.EstaVazia)
        {
            throw new ArgumentException("A consulta vazia nao vai ao banco.", nameof(consulta));
        }

        ct.ThrowIfCancellationRequested();
        try
        {
            using var conexao = _fabrica.Abrir();
            using var leitura = conexao.BeginTransaction(deferred: true); // BEGIN deferido (o padrao do provedor e IMMEDIATE, que pegaria a trava de escrita): um retrato do banco para as consultas

            var arquivo = await conexao.QuerySingleOrDefaultAsync<LinhaDoArquivo>(new CommandDefinition(
                SqlArquivo, new { livro = id.Valor.ToString("D") }, leitura, cancellationToken: ct)).ConfigureAwait(false);
            if (arquivo is null)
            {
                return null;
            }

            var situacao = arquivo.Estado.ParaSituacao();
            var causa = CausaDoCodigo(arquivo.Codigo);
            if (situacao is not (SituacaoTexto.Ok or SituacaoTexto.Parcial))
            {
                return new PaginasEncontradas(situacao, causa, [], []);
            }

            var texto = TextoDoArquivo(arquivo, situacao);
            var parametros = new { consulta = consulta.Expressao, arquivo = arquivo.Id, inicio = Inicio, fim = Fim };
            var rapidas = (await conexao.QueryAsync<LinhaDeTexto>(new CommandDefinition(
                SqlRapida, new { parametros.consulta, parametros.arquivo, parametros.inicio, parametros.fim, maximo = PaginasNoCaminhoRapido }, leitura, cancellationToken: ct)).ConfigureAwait(false))
                .Select(l => new PaginaEncontrada((int)l.Pagina, l.TextoMarcado)).ToList();
            if (rapidas.Count < PaginasNoCaminhoRapido)
            {
                // O livro inteiro veio: as contagens saem da propria marcacao (a mesma que as linhas mostram).
                var todas = rapidas.Select(p => new ContagemDaPagina(p.Pagina, Math.Max(OcorrenciasNoTexto.Separar(p.TextoMarcado).Marcas.Count, 1))).ToList();
                var ate = UltimaPaginaNecessaria(todas, limiteDeOcorrencias);
                return new PaginasEncontradas(situacao, causa, todas, [.. rapidas.Where(p => p.Pagina <= ate)], texto);
            }

            var contagens = (await conexao.QueryAsync<LinhaDeContagem>(new CommandDefinition(
                SqlContagens, parametros, leitura, cancellationToken: ct)).ConfigureAwait(false))
                .Select(l => new ContagemDaPagina((int)l.Pagina, (int)l.Ocorrencias)).ToList();

            var ultima = UltimaPaginaNecessaria(contagens, limiteDeOcorrencias);
            var paginas = new List<PaginaEncontrada>();
            if (ultima > 0)
            {
                var linhas = await conexao.QueryAsync<LinhaDeTexto>(new CommandDefinition(
                    SqlTextos, new { parametros.consulta, parametros.arquivo, parametros.inicio, parametros.fim, ultima }, leitura, cancellationToken: ct)).ConfigureAwait(false);
                paginas.AddRange(linhas.Select(l => new PaginaEncontrada((int)l.Pagina, l.TextoMarcado)));
            }

            return new PaginasEncontradas(situacao, causa, contagens, paginas, texto);
        }
        catch (SqliteException e)
        {
            // Sem a mensagem do SQLite (pode trazer SQL e a expressao digitada): so o codigo; a causa fica na InnerException para o log.
            throw new FalhaDePersistenciaException($"O banco recusou a leitura (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    public async Task<SituacaoDoIndiceDoLivro?> ObterSituacaoAsync(LivroId id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            using var conexao = _fabrica.Abrir();
            var linha = await conexao.QuerySingleOrDefaultAsync<LinhaDaSituacao>(new CommandDefinition(
                SqlSituacao + " WHERE book_id = @livro", new { livro = id.Valor.ToString("D") }, cancellationToken: ct)).ConfigureAwait(false);
            return linha is null ? null : linha.ParaSituacao();
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"O banco recusou a leitura (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    public async Task<IReadOnlyList<SituacaoDoIndiceDoLivro>> ListarSituacoesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            using var conexao = _fabrica.Abrir();
            var linhas = await conexao.QueryAsync<LinhaDaSituacao>(new CommandDefinition(
                SqlSituacao + " ORDER BY book_id", cancellationToken: ct)).ConfigureAwait(false);
            return [.. linhas.Select(l => l.ParaSituacao())];
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"O banco recusou a leitura (codigo SQLite {e.SqliteErrorCode}).", e);
        }
    }

    /// <summary>
    /// Os contadores que o indice guardou (so com texto pesquisavel). Sem eles (coluna nula: livro de um indice antigo) devolve nulo e a tela nao mostra a linha do estado parcial,
    /// em vez de inventar um numero. Sem I/O: tudo veio da linha de <c>book_file</c> que a consulta ja leu.
    /// </summary>
    private static TextoDoLivro? TextoDoArquivo(LinhaDoArquivo arquivo, SituacaoTexto situacao)
    {
        if (situacao is not (SituacaoTexto.Ok or SituacaoTexto.Parcial) || arquivo.ComTexto is not { } comTexto || arquivo.TotalPaginas is not { } total || total < 1)
        {
            return null;
        }

        return new TextoDoLivro(situacao, (int)total, (int)Math.Min(comTexto, total), (int)(arquivo.Falhas ?? 0));
    }

    /// <summary>A primeira pagina em que a soma das ocorrencias chega ao limite (ou a ultima, se nao chegar); 0 se nada casou.</summary>
    private static int UltimaPaginaNecessaria(List<ContagemDaPagina> contagens, int limite)
    {
        var soma = 0;
        foreach (var c in contagens)
        {
            soma += Math.Max(c.Ocorrencias, 1);
            if (soma >= limite)
            {
                return c.Pagina;
            }
        }

        return contagens.Count == 0 ? 0 : contagens[^1].Pagina;
    }

    /// <summary>index_error_code para <see cref="CausaDoIndice"/> (inverso de <c>IndiceDeTexto.CodigoDaCausa</c>); sem codigo, ou codigo desconhecido, e Inesperada se o estado e de erro.</summary>
    private static CausaDoIndice CausaDoCodigo(string? codigo) => codigo switch
    {
        null => CausaDoIndice.Nenhuma,
        "extractor_crash" => CausaDoIndice.ExtratorCaiu,
        "page_errors" => CausaDoIndice.PaginasComErro,
        "password_protected" => CausaDoIndice.PdfComSenha,
        "damaged" => CausaDoIndice.PdfDanificado,
        "not_a_pdf" => CausaDoIndice.NaoEPdf,
        "empty" => CausaDoIndice.PdfVazio,
        _ => CausaDoIndice.Inesperada,
    };

    // Classes simples (e nao os records da porta): sem linhas o SQLite nao informa o tipo das colunas calculadas e o Dapper nao monta o construtor.
    private sealed class LinhaDeContagem
    {
        public long Pagina { get; set; }
        public long Ocorrencias { get; set; }
    }

    private sealed class LinhaDeTexto
    {
        public long Pagina { get; set; }
        public string TextoMarcado { get; set; } = "";
    }

    private sealed class LinhaDaSituacao
    {
        public string IdDoLivro { get; set; } = "";
        public string Estado { get; set; } = "";
        public string? Codigo { get; set; }
        public string? Extrator { get; set; }
        public string? VersaoDoExtrator { get; set; }
        public long? VersaoDoNormalizador { get; set; }

        public SituacaoDoIndiceDoLivro ParaSituacao() => new(
            new LivroId(Guid.Parse(IdDoLivro)), Estado.ParaSituacao(), CausaDoCodigo(Codigo), Extrator, VersaoDoExtrator,
            VersaoDoNormalizador is { } versao ? (int)versao : null);
    }

    private sealed class LinhaDoArquivo
    {
        public string Id { get; set; } = "";
        public string Estado { get; set; } = "";
        public string? Codigo { get; set; }
        public long? TotalPaginas { get; set; }
        public long? ComTexto { get; set; }
        public long? Falhas { get; set; }
    }
}
