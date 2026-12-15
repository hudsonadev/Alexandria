using System.Diagnostics;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// O app continua usavel durante o backup (ARCHITECTURE 5.4): um escritor grava sem parar enquanto o snapshot roda. O snapshot nao pode
/// travar o escritor nem sair incoerente (cada gravacao do escritor e UMA transacao com marcador + destaque + nota: ou entra inteira ou nao entra).
/// </summary>
public sealed class CriarBackupComEscritasConcorrentesTests : IDisposable
{
    private const int PrimeiraPagina = 1000;
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly ITestOutputHelper _saida;

    public CriarBackupComEscritasConcorrentesTests(ITestOutputHelper saida) => _saida = saida;

    public void Dispose() => _ambiente.Dispose();

    private static readonly string[] Palavras = Enumerable.Range(0, 4000).Select(i => $"palavra{i}x{i * 7919 % 10007}").ToArray();

    /// <summary>Paginas indexadas o bastante para o VACUUM INTO levar um tempo mensuravel.</summary>
    private void EncherComPaginas(string livroId, int paginas)
    {
        using var c = _ambiente.Biblioteca.AbrirBanco();
        var arquivoId = c.Escalar<string>("SELECT id FROM book_file WHERE book_id = @b", ("@b", livroId))!;
        var aleatorio = new Random(7);
        using var transacao = c.IniciarEscrita();
        using var comando = c.CreateCommand();
        comando.CommandText = "INSERT INTO document_page (book_file_id, page, text_index, char_count) VALUES ($f, $p, $t, length($t))";
        var f = comando.Parameters.AddWithValue("$f", arquivoId);
        var p = comando.Parameters.AddWithValue("$p", 0);
        var t = comando.Parameters.AddWithValue("$t", "");
        var texto = new System.Text.StringBuilder();
        for (var i = 1; i <= paginas; i++)
        {
            texto.Clear();
            for (var w = 0; w < 220; w++)
            {
                texto.Append(Palavras[aleatorio.Next(Palavras.Length)]).Append(' ');
            }

            p.Value = i;
            t.Value = texto.ToString();
            comando.ExecuteNonQuery();
        }

        transacao.Confirmar();
    }

    [Fact]
    public async Task Escritor_continua_gravando_durante_o_snapshot_e_o_pacote_sai_coerente()
    {
        var livro = await _ambiente.SemearLivroAsync("Livro grande", semente: 3);
        EncherComPaginas(livro.Id.ToString(), 9_000);
        var banco = new BancoFalso(_ambiente.Banco);
        var cronometro = Stopwatch.StartNew();
        long inicioDoSnapshot = 0, fimDoSnapshot = 0;
        banco.AoCriarSnapshot = () => inicioDoSnapshot = cronometro.ElapsedTicks;
        banco.DepoisDoSnapshot = () => fimDoSnapshot = cronometro.ElapsedTicks;

        var parar = false;
        var commits = new List<(long Inicio, long Fim)>();
        var escritor = Task.Run(() =>
        {
            for (var i = 1; !Volatile.Read(ref parar); i++)
            {
                var antes = cronometro.ElapsedTicks;
                using var c = _ambiente.Biblioteca.AbrirBanco();
                using (var tx = c.IniciarEscrita())
                {
                    Semente.Marcador(c, livro.Id.ToString(), PrimeiraPagina + i);
                    var destaque = Semente.Destaque(c, livro.Id.ToString(), PrimeiraPagina + i);
                    Semente.Nota(c, livro.Id.ToString(), PrimeiraPagina + i, destaque);
                    tx.Confirmar();
                }

                commits.Add((antes, cronometro.ElapsedTicks));
            }
        });
        await Task.Delay(100); // o escritor ja esta rodando quando o backup comeca

        var resultado = await _ambiente.Criar(banco: banco).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Volatile.Write(ref parar, true);
        await escritor;

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        var duracaoDoSnapshotMs = (fimDoSnapshot - inicioDoSnapshot) * 1000.0 / Stopwatch.Frequency;
        var durante = commits.Where(c => c.Fim > inicioDoSnapshot && c.Inicio < fimDoSnapshot).ToList();
        var piorEspera = durante.Count == 0 ? 0 : durante.Max(c => (c.Fim - c.Inicio) * 1000.0 / Stopwatch.Frequency);
        _saida.WriteLine($"snapshot (VACUUM INTO) {duracaoDoSnapshotMs:F0} ms; gravacoes concluidas durante ele: {durante.Count} de {commits.Count}; pior gravacao: {piorEspera:F0} ms");

        // O snapshot nao bloqueou o escritor: houve gravacao DURANTE ele e nenhuma esperou perto do limite de 5 s.
        Assert.True(duracaoDoSnapshotMs > 20, "o snapshot foi rapido demais para provar concorrencia; aumente o banco do teste");
        Assert.NotEmpty(durante);
        Assert.True(piorEspera < 2000, $"uma gravacao esperou {piorEspera:F0} ms pelo snapshot");

        // Coerencia: tem prefixo contiguo de gravacoes inteiras (marcador, destaque e nota da mesma pagina), nunca meia gravacao.
        using var pacote = new PacoteLidoDeFormaIndependente(resultado.Valor.CaminhoDoArquivo);
        using var copia = PacoteLidoDeFormaIndependente.AbrirPuro(pacote.ExtrairBanco(Path.Combine(_ambiente.Raiz, "trabalho")));
        Assert.Equal("ok", Colunas(copia, "PRAGMA integrity_check").Single());
        Assert.Empty(Colunas(copia, "PRAGMA foreign_key_check"));
        var marcadores = Paginas(copia, "bookmark");
        var destaques = Paginas(copia, "highlight");
        var notas = Paginas(copia, "note");
        Assert.Equal(marcadores, destaques);
        Assert.Equal(marcadores, notas);
        Assert.Equal(Enumerable.Range(PrimeiraPagina + 1, marcadores.Count).Select(n => (long)n).ToList(), marcadores);
        _saida.WriteLine($"o snapshot tem {marcadores.Count} gravacoes inteiras do escritor (de {commits.Count} no total)");
        Assert.True(marcadores.Count <= commits.Count);
    }

    [Fact]
    public async Task Cancelar_durante_o_VACUUM_INTO_interrompe_o_SQLite_e_nada_sobra()
    {
        var livro = await _ambiente.SemearLivroAsync("Livro grande", semente: 3);
        EncherComPaginas(livro.Id.ToString(), 9_000);
        var cronometro = Stopwatch.StartNew();
        var completo = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        var duracaoCompleta = cronometro.ElapsedMilliseconds;
        Assert.True(completo.Sucesso);
        File.Delete(completo.Valor.CaminhoDoArquivo);

        var banco = new BancoFalso(_ambiente.Banco);
        using var cts = new CancellationTokenSource();
        long canceladoEm = 0;
        banco.AoCriarSnapshot = () => _ = Task.Run(async () =>
        {
            await Task.Delay(40);
            canceladoEm = cronometro.ElapsedMilliseconds;
            cts.Cancel();
        });
        cronometro.Restart();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _ambiente.Criar(banco: banco).ExecutarAsync(_ambiente.Destino, null, cts.Token));
        var espera = cronometro.ElapsedMilliseconds - canceladoEm;

        _saida.WriteLine($"CANCELAR VACUUM INTO (9.000 paginas): backup completo {duracaoCompleta} ms; cancelado 40 ms depois do inicio; espera ate parar: {espera} ms");
        Assert.True(espera < 1500, $"o cancelamento demorou {espera} ms");
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Destino));
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
    }

    private static List<long> Paginas(Microsoft.Data.Sqlite.SqliteConnection c, string tabela) =>
        Colunas(c, $"SELECT page FROM {tabela} WHERE page > {PrimeiraPagina} ORDER BY page").Select(long.Parse).ToList();

    private static List<string> Colunas(Microsoft.Data.Sqlite.SqliteConnection c, string sql)
    {
        using var comando = c.CreateCommand();
        comando.CommandText = sql;
        using var leitor = comando.ExecuteReader();
        var r = new List<string>();
        while (leitor.Read())
        {
            r.Add(Convert.ToString(leitor.GetValue(0), System.Globalization.CultureInfo.InvariantCulture)!);
        }

        return r;
    }

    [Fact]
    public async Task Gravacao_confirmada_antes_do_backup_entra_e_a_confirmada_depois_do_snapshot_nao_entra()
    {
        var livro = await _ambiente.SemearLivroAsync("Livro", semente: 4);
        var banco = new BancoFalso(_ambiente.Banco);
        // Depois do snapshot e antes de o pacote terminar: o instante do backup ja foi fixado.
        banco.DepoisDoSnapshot = () =>
        {
            using var c = _ambiente.Biblioteca.AbrirBanco();
            Semente.Marcador(c, livro.Id.ToString(), 77);
        };
        using (var c = _ambiente.Biblioteca.AbrirBanco())
        {
            Semente.Marcador(c, livro.Id.ToString(), 55);
        }

        var resultado = await _ambiente.Criar(banco: banco).ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, resultado.Valor.Contagens.Marcadores);
        using var pacote = new PacoteLidoDeFormaIndependente(resultado.Valor.CaminhoDoArquivo);
        using var copia = PacoteLidoDeFormaIndependente.AbrirPuro(pacote.ExtrairBanco(Path.Combine(_ambiente.Raiz, "trabalho")));
        Assert.Equal(["55"], Colunas(copia, "SELECT page FROM bookmark ORDER BY page"));
        Assert.Equal(["55", "77"], Colunas(_ambiente.Biblioteca.AbrirBanco(), "SELECT page FROM bookmark ORDER BY page"));
    }
}
