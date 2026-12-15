using System.Buffers;
using System.Text.Json;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// <c>highlight</c> (DATA-MODEL 2.6 e 3.2), mapeamento explicito como em <see cref="RepositorioDeMarcadores"/>. Os retangulos vao em JSON
/// <c>[[x0,y0,x1,y1],...]</c> (normalizados 0..1, geom_version 1); a cor e a chave de paleta "gold"; citacao, prefixo e sufixo ficam como o
/// banco pede (prefixo e sufixo vazios no E4-2). A conexao pertence a quem a criou. SqliteException vira
/// <see cref="FalhaDePersistenciaException"/>; o resto e defeito.
/// </summary>
internal sealed class RepositorioDeDestaques : IRepositorioDestaques
{
    /// <summary>Chave de paleta do destaque (DATA-MODEL 3.2: a cor e uma chave, nunca um hexadecimal).</summary>
    internal const string CorPadrao = "gold";

    private readonly SqliteConnection _conexao;

    public RepositorioDeDestaques(SqliteConnection conexao) => _conexao = conexao;

    public async Task<IReadOnlyList<Destaque>> ListarAsync(LivroId id, CancellationToken ct)
    {
        try
        {
            // Ordem estavel e total: pagina, instante, id (UUID v7 e ordenavel no tempo).
            var linhas = await _conexao.QueryAsync<LinhaDeDestaque>(new CommandDefinition(
                "SELECT id AS Id, page AS Pagina, rects AS Retangulos, quote AS Citacao, geom_version AS VersaoGeometria, created_at AS CriadoEm " +
                "FROM highlight WHERE book_id = @livro ORDER BY page, created_at, id",
                new { livro = Texto(id) }, cancellationToken: ct)).ConfigureAwait(false);
            var lista = new List<Destaque>();
            foreach (var linha in linhas)
            {
                if (linha.ParaDestaque(id) is { } destaque)
                {
                    lista.Add(destaque);
                }
            }

            return lista;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task InserirAsync(Destaque destaque, HashSha256 hashDoArquivo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(destaque);
        try
        {
            await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT INTO highlight (id, book_id, page, rects, geom_version, quote, color, anchor_file_hash, created_at) " +
                "VALUES (@id, @livro, @pagina, @rects, @geom, @citacao, @cor, @hash, @em)",
                new
                {
                    id = Texto(destaque.Id),
                    livro = Texto(destaque.LivroId),
                    pagina = destaque.Pagina.Valor,
                    rects = SerializarRetangulos(destaque.Retangulos),
                    geom = destaque.VersaoGeometria,
                    citacao = destaque.Citacao,
                    cor = CorPadrao,
                    hash = hashDoArquivo.Hex,
                    em = TempoNoBanco.Formatar(destaque.CriadoEm.AddTicks(-(destaque.CriadoEm.Ticks % TimeSpan.TicksPerMillisecond))),
                },
                cancellationToken: ct)).ConfigureAwait(false);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<bool> ExcluirAsync(LivroId livro, Guid destaqueId, CancellationToken ct)
    {
        try
        {
            var removidos = await _conexao.ExecuteAsync(new CommandDefinition(
                "DELETE FROM highlight WHERE id = @id AND book_id = @livro",
                new { id = Texto(destaqueId), livro = Texto(livro) }, cancellationToken: ct)).ConfigureAwait(false);
            return removidos > 0;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<InstantaneoDeDestaque?> ObterInstantaneoAsync(LivroId livro, Guid destaqueId, CancellationToken ct)
    {
        try
        {
            var linha = await _conexao.QueryFirstOrDefaultAsync<LinhaDeInstantaneo>(new CommandDefinition(
                "SELECT h.id AS Id, h.page AS Pagina, h.rects AS Retangulos, h.quote AS Citacao, h.geom_version AS VersaoGeometria, " +
                "h.created_at AS CriadoEm, h.updated_at AS AtualizadoEm, h.color AS Cor, h.quote_prefix AS Prefixo, h.quote_suffix AS Sufixo, " +
                "h.anchor_file_hash AS HashDaAncora, h.anchor_status AS EstadoDaAncora, h.page_width_pt AS LarguraPt, h.page_height_pt AS AlturaPt, " +
                "h.page_rotate AS Rotacao, EXISTS (SELECT 1 FROM note n WHERE n.highlight_id = h.id) AS TemNota " +
                "FROM highlight h WHERE h.id = @id AND h.book_id = @livro",
                new { id = Texto(destaqueId), livro = Texto(livro) }, cancellationToken: ct)).ConfigureAwait(false);
            return linha?.ParaInstantaneo(livro);
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    public async Task<ResultadoDaReinsercao> ReinserirAsync(InstantaneoDeDestaque instantaneo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(instantaneo);
        try
        {
            var dono = await _conexao.QueryFirstOrDefaultAsync<string?>(new CommandDefinition(
                "SELECT book_id FROM highlight WHERE id = @id", new { id = Texto(instantaneo.Id) }, cancellationToken: ct)).ConfigureAwait(false);
            if (dono is not null)
            {
                var igual = dono == Texto(instantaneo.Livro)
                    && await ObterInstantaneoAsync(instantaneo.Livro, instantaneo.Id, ct).ConfigureAwait(false) is { } atual
                    && atual.EhOMesmoQue(instantaneo);
                return igual ? ResultadoDaReinsercao.JaExistiaIgual : ResultadoDaReinsercao.Conflito;
            }

            var destaque = instantaneo.Destaque;
            await _conexao.ExecuteAsync(new CommandDefinition(
                "INSERT INTO highlight (id, book_id, page, rects, geom_version, page_width_pt, page_height_pt, page_rotate, quote, quote_prefix, " +
                "quote_suffix, color, anchor_file_hash, anchor_status, created_at, updated_at) " +
                "VALUES (@id, @livro, @pagina, @rects, @geom, @largura, @altura, @rotacao, @citacao, @prefixo, @sufixo, @cor, @hash, @estado, @criado, @atualizado)",
                new
                {
                    id = Texto(destaque.Id),
                    livro = Texto(destaque.LivroId),
                    pagina = destaque.Pagina.Valor,
                    rects = SerializarRetangulos(destaque.Retangulos),
                    geom = destaque.VersaoGeometria,
                    largura = instantaneo.LarguraDaPaginaPt,
                    altura = instantaneo.AlturaDaPaginaPt,
                    rotacao = instantaneo.RotacaoDaPagina,
                    citacao = destaque.Citacao,
                    prefixo = instantaneo.Prefixo,
                    sufixo = instantaneo.Sufixo,
                    cor = instantaneo.Cor,
                    hash = instantaneo.HashDoArquivo.Hex,
                    estado = instantaneo.EstadoDaAncora,
                    criado = TempoNoBanco.Formatar(destaque.CriadoEm),
                    atualizado = TempoNoBanco.Formatar(instantaneo.AtualizadoEm),
                },
                cancellationToken: ct)).ConfigureAwait(false);
            return ResultadoDaReinsercao.Inserido;
        }
        catch (SqliteException e)
        {
            throw Falha(e);
        }
    }

    /// <summary><c>[[x0,y0,x1,y1],...]</c> com o menor texto que volta igual (formato "R"), sempre com ponto decimal.</summary>
    internal static string SerializarRetangulos(IReadOnlyList<RetanguloNormalizado> retangulos)
    {
        var buffer = new ArrayBufferWriter<byte>(64 + (retangulos.Count * 48));
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartArray();
            foreach (var r in retangulos)
            {
                w.WriteStartArray();
                w.WriteNumberValue(r.X0);
                w.WriteNumberValue(r.Y0);
                w.WriteNumberValue(r.X1);
                w.WriteNumberValue(r.Y1);
                w.WriteEndArray();
            }

            w.WriteEndArray();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Le o JSON do banco; qualquer retangulo que o dominio nao aceita (dado ruim) faz o conjunto inteiro ser descartado (nulo).</summary>
    internal static IReadOnlyList<RetanguloNormalizado>? LerRetangulos(string json)
    {
        try
        {
            using var documento = JsonDocument.Parse(json);
            if (documento.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var lista = new List<RetanguloNormalizado>(documento.RootElement.GetArrayLength());
            Span<double> v = stackalloc double[4];
            foreach (var item in documento.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 4)
                {
                    return null;
                }

                var i = 0;
                foreach (var n in item.EnumerateArray())
                {
                    if (n.ValueKind != JsonValueKind.Number || !n.TryGetDouble(out v[i++]))
                    {
                        return null;
                    }
                }

                if (!RetanguloNormalizado.TentarCriar(v[0], v[1], v[2], v[3], out var r))
                {
                    return null;
                }

                lista.Add(r);
            }

            return lista.Count == 0 ? null : lista;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Texto(LivroId id) => id.Valor.ToString("D");

    private static string Texto(Guid id) => id.ToString("D");

    private static FalhaDePersistenciaException Falha(SqliteException e) =>
        new($"O banco recusou a operacao (codigo SQLite {e.SqliteErrorCode}).", e);

    private sealed class LinhaDeInstantaneo : LinhaDeDestaque
    {
        public string AtualizadoEm { get; set; } = "";
        public string Cor { get; set; } = "";
        public string Prefixo { get; set; } = "";
        public string Sufixo { get; set; } = "";
        public string HashDaAncora { get; set; } = "";
        public string EstadoDaAncora { get; set; } = "";
        public double? LarguraPt { get; set; }
        public double? AlturaPt { get; set; }
        public int? Rotacao { get; set; }
        public int TemNota { get; set; }

        /// <summary>Nulo se a linha esta fora do que o dominio aceita (dado ruim): sem instantaneo, a exclusao segue sem desfazer.</summary>
        public InstantaneoDeDestaque? ParaInstantaneo(LivroId livro)
        {
            try
            {
                return ParaDestaque(livro) is { } destaque
                    ? new InstantaneoDeDestaque(
                        destaque, new HashSha256(HashDaAncora), Cor, Prefixo, Sufixo, EstadoDaAncora, LarguraPt, AlturaPt, Rotacao,
                        TempoNoBanco.Ler(AtualizadoEm), TemNota != 0)
                    : null;
            }
            catch (Exception e) when (e is ArgumentException or FormatException)
            {
                return null;
            }
        }
    }

    private class LinhaDeDestaque
    {
        public string Id { get; set; } = "";
        public int Pagina { get; set; }
        public string Retangulos { get; set; } = "";
        public string Citacao { get; set; } = "";
        public int VersaoGeometria { get; set; }
        public string CriadoEm { get; set; } = "";

        public Destaque? ParaDestaque(LivroId livro)
        {
            if (LerRetangulos(Retangulos) is not { } retangulos || string.IsNullOrWhiteSpace(Citacao) || Pagina < 1 || VersaoGeometria < 1)
            {
                return null;
            }

            return new Destaque(Guid.Parse(Id), livro, new NumeroPagina(Pagina), retangulos, Citacao, VersaoGeometria, TempoNoBanco.Ler(CriadoEm));
        }
    }
}

/// <summary>Leitura de destaques em conexao propria por chamada (o WAL permite ler durante uma escrita).</summary>
public sealed class ConsultasDeDestaques : IConsultasDeDestaques
{
    private readonly FabricaDeConexaoSqlite _fabrica;

    public ConsultasDeDestaques(FabricaDeConexaoSqlite fabrica)
    {
        ArgumentNullException.ThrowIfNull(fabrica);
        _fabrica = fabrica;
    }

    public async Task<IReadOnlyList<Destaque>> ListarAsync(LivroId id, CancellationToken ct)
    {
        SqliteConnection conexao;
        try
        {
            conexao = _fabrica.Abrir();
        }
        catch (SqliteException e)
        {
            throw new FalhaDePersistenciaException($"O banco nao abriu para leitura (codigo SQLite {e.SqliteErrorCode}).", e);
        }

        using (conexao)
        {
            return await new RepositorioDeDestaques(conexao).ListarAsync(id, ct).ConfigureAwait(false);
        }
    }
}
