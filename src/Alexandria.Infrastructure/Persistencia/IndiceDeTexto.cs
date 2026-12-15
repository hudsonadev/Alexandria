using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// Indice de texto sobre <c>document_page</c> e <c>book_file</c> (DATA-MODEL 2.4 e 4). Vive dentro da unidade de trabalho, ou seja, dentro da transacao
/// BEGIN IMMEDIATE que a abriu: tudo o que este objeto faz so vale se a unidade for confirmada. Os gatilhos <c>trg_document_page_*</c> mantem a
/// tabela virtual <c>document_page_fts</c> em sincronia; nada aqui escreve nela. O texto bruto nunca e gravado (<c>text_raw</c> fica nulo, D7).
/// </summary>
internal sealed class IndiceDeTexto : IIndiceTexto
{
    /// <summary>Paginas por instrucao multipla do Dapper: espaca os pontos de cancelamento sem fragmentar a transacao.</summary>
    private const int PaginasPorLote = 250;

    private readonly SqliteConnection _conexao;

    public IndiceDeTexto(SqliteConnection conexao) => _conexao = conexao;

    public Task<bool> SubstituirLivroAsync(LivroId id, IReadOnlyList<PaginaIndexada> paginas, ResumoDoIndice resumo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(paginas);
        ArgumentNullException.ThrowIfNull(resumo);
        return Proteger(async () =>
        {
            var arquivo = await ObterArquivoAsync(id, ct).ConfigureAwait(false);
            if (arquivo is null)
            {
                return false;
            }

            Validar(paginas, resumo, arquivo.TotalPaginas);

            // 1. As paginas antigas saem (os gatilhos tiram as linhas do FTS uma a uma).
            await _conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM document_page WHERE book_file_id = @arquivo", new { arquivo = arquivo.Id }, cancellationToken: ct)).ConfigureAwait(false);

            // 2. As novas entram juntas e em ordem: cada livro ocupa uma faixa propria de rowid (DATA-MODEL 4.4).
            for (var inicio = 0; inicio < paginas.Count; inicio += PaginasPorLote)
            {
                ct.ThrowIfCancellationRequested();
                var fim = Math.Min(inicio + PaginasPorLote, paginas.Count);
                await _conexao.ExecuteAsync(new CommandDefinition(
                    MontarInsercao(fim - inicio), ParametrosDoLote(arquivo.Id, paginas, inicio, fim), cancellationToken: ct)).ConfigureAwait(false);
            }

            // 3. O estado do livro, no mesmo instante.
            await AtualizarEstadoAsync(arquivo.Id, resumo, ct).ConfigureAwait(false);
            return true;
        });
    }

    /// <summary>
    /// UM INSERT de varias linhas por lote (E5-3, aprovado): so os placeholders (@p0, @t0, @c0...) dependem da quantidade; nenhum texto vindo de fora entra no SQL.
    /// A ordem do VALUES e a ordem de pagina e define o rowid (cada livro numa faixa propria, DATA-MODEL 4.4). Nunca INSERT OR REPLACE aqui (ver o teste de aviso).
    /// </summary>
    private static string MontarInsercao(int linhas)
    {
        var sql = new System.Text.StringBuilder("INSERT INTO document_page (book_file_id, page, status, text_raw, text_index, char_count) VALUES ", 64 + (linhas * 40));
        for (var i = 0; i < linhas; i++)
        {
            sql.Append(i == 0 ? "" : ", ").Append("(@arquivo, @p").Append(i).Append(", 'ok', NULL, @t").Append(i).Append(", @c").Append(i).Append(')');
        }

        return sql.ToString();
    }

    private static DynamicParameters ParametrosDoLote(string arquivo, IReadOnlyList<PaginaIndexada> paginas, int inicio, int fim)
    {
        var parametros = new DynamicParameters();
        parametros.Add("arquivo", arquivo);
        for (var i = inicio; i < fim; i++)
        {
            var n = i - inicio;
            parametros.Add("p" + n, paginas[i].Pagina);
            parametros.Add("t" + n, paginas[i].TextoNormalizado);
            parametros.Add("c" + n, paginas[i].TextoNormalizado.Length);
        }

        return parametros;
    }

    public Task<int> RemoverLivroAsync(LivroId id, CancellationToken ct) =>
        Proteger(async () =>
        {
            var arquivo = await ObterArquivoAsync(id, ct).ConfigureAwait(false);
            if (arquivo is null)
            {
                return 0;
            }

            var apagadas = await _conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM document_page WHERE book_file_id = @arquivo", new { arquivo = arquivo.Id }, cancellationToken: ct)).ConfigureAwait(false);
            await AtualizarEstadoAsync(arquivo.Id, ResumoDoIndice.SemIndice, ct).ConfigureAwait(false);
            return apagadas;
        });

    private Task<LinhaDoArquivo?> ObterArquivoAsync(LivroId id, CancellationToken ct) =>
        _conexao.QuerySingleOrDefaultAsync<LinhaDoArquivo>(new CommandDefinition(
            "SELECT id AS Id, page_count AS TotalPaginas FROM book_file WHERE book_id = @livro",
            new { livro = id.Valor.ToString("D") }, cancellationToken: ct));

    private Task AtualizarEstadoAsync(string arquivo, ResumoDoIndice resumo, CancellationToken ct) =>
        _conexao.ExecuteAsync(new CommandDefinition(
            "UPDATE book_file SET index_state = @estado, index_error_code = @codigo, index_error_detail = @detalhe, " +
            "pages_with_text = @comTexto, pages_failed = @falhas, extractor = @extrator, extractor_version = @versaoDoExtrator, " +
            "normalizer_version = @versaoDoNormalizador, indexed_at = @em WHERE id = @arquivo",
            new
            {
                arquivo,
                estado = EstadoDoIndice.Para(resumo.Situacao).Estado,
                codigo = CodigoDaCausa(resumo.Causa),
                detalhe = resumo.DetalheDaCausa,
                comTexto = resumo.PaginasComTexto,
                falhas = resumo.PaginasFalhas,
                extrator = resumo.Extrator,
                versaoDoExtrator = resumo.VersaoDoExtrator,
                versaoDoNormalizador = resumo.VersaoDoNormalizador,
                em = resumo.IndexadoEm is { } instante ? TempoNoBanco.Formatar(instante) : null,
            },
            cancellationToken: ct));

    /// <summary>CausaDoIndice para <c>book_file.index_error_code</c> (DATA-MODEL 2.4).</summary>
    private static string? CodigoDaCausa(CausaDoIndice causa) => causa switch
    {
        CausaDoIndice.Nenhuma => null,
        CausaDoIndice.ExtratorCaiu => "extractor_crash",
        CausaDoIndice.PaginasComErro => "page_errors",
        CausaDoIndice.PdfComSenha => "password_protected",
        CausaDoIndice.PdfDanificado => "damaged",
        CausaDoIndice.NaoEPdf => "not_a_pdf",
        CausaDoIndice.PdfVazio => "empty",
        CausaDoIndice.Inesperada => "unexpected",
        _ => throw new ArgumentOutOfRangeException(nameof(causa), causa, null),
    };

    /// <summary>Defeito de quem chamou, nunca falha esperada: paginas fora de ordem, repetidas ou alem do livro, e resumo que nao bate com a lista.</summary>
    private static void Validar(IReadOnlyList<PaginaIndexada> paginas, ResumoDoIndice resumo, int totalDePaginas)
    {
        var anterior = 0;
        foreach (var pagina in paginas)
        {
            ArgumentNullException.ThrowIfNull(pagina);
            ArgumentNullException.ThrowIfNull(pagina.TextoNormalizado);
            if (pagina.Pagina <= anterior || pagina.Pagina > totalDePaginas)
            {
                throw new ArgumentException("As paginas devem ser unicas, em ordem crescente e dentro do livro (1 a total).", nameof(paginas));
            }

            anterior = pagina.Pagina;
        }

        if (paginas.Count != (resumo.PaginasComTexto ?? 0))
        {
            throw new ArgumentException("A quantidade de paginas nao bate com o resumo do indice.", nameof(resumo));
        }
    }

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

    private sealed class LinhaDoArquivo
    {
        public string Id { get; set; } = "";
        public int TotalPaginas { get; set; }
    }
}
