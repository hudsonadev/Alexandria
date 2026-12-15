using Alexandria.Application.Persistencia;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Backup;

public sealed class BancoDeDadosSqliteTests : IDisposable
{
    private readonly BancoTemporario _banco = BancoTemporario.Migrado();
    private readonly List<string> _arquivos = [];

    public void Dispose() => _banco.Dispose();

    private string Novo(string nome = "snapshot.db")
    {
        var pasta = Path.Combine(Path.GetDirectoryName(_banco.Caminho)!, "saida-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var caminho = Path.Combine(pasta, nome);
        _arquivos.Add(caminho);
        return caminho;
    }

    private static long Contar(string arquivo, string tabela)
    {
        using var c = PacoteLidoDeFormaIndependente.AbrirPuro(arquivo, somenteLeitura: true);
        return PacoteLidoDeFormaIndependente.Escalar(c, $"SELECT count(*) FROM {tabela}");
    }

    private void Semear(int livros)
    {
        using var c = _banco.Abrir();
        for (var i = 0; i < livros; i++)
        {
            var id = Semente.Livro(c, $"Livro {i}");
            var arquivo = Semente.Arquivo(c, id, sha: Semente.Hash((char)('a' + (i % 6))));
            Semente.Pagina(c, arquivo, 1, "capitu bentinho");
            Semente.Marcador(c, id);
        }
    }

    [Fact]
    public async Task Snapshot_de_banco_em_WAL_com_dados_ainda_no_wal_traz_tudo_e_copiar_so_o_db_perderia()
    {
        Semear(1);
        // Um leitor aberto impede o checkpoint: as proximas gravacoes ficam so no -wal (o cenario do app em uso).
        using var leitorAberto = _banco.Abrir();
        using (var cmd = leitorAberto.CreateCommand())
        {
            cmd.CommandText = "BEGIN; SELECT count(*) FROM book;";
            cmd.ExecuteScalar();
        }

        Semear(50);
        Assert.True(File.Exists(_banco.Caminho + "-wal"), "o cenario exige um -wal em uso");
        Assert.True(new FileInfo(_banco.Caminho + "-wal").Length > 0);

        // Regressao do DATA-MODEL 6.1: copiar o .db solto de um banco aberto perde dados.
        var copiaIngenua = Novo("ingenua.db");
        File.Copy(_banco.Caminho, copiaIngenua);
        long naIngenua;
        try
        {
            naIngenua = Contar(copiaIngenua, "book");
        }
        catch (SqliteException)
        {
            naIngenua = -1;
        }

        Assert.True(naIngenua < 51, $"a copia ingenua trouxe {naIngenua} livros; o teste so vale se ela perder dados");

        var destino = Novo();
        await new BancoDeDadosSqlite(_banco.Fabrica).CriarSnapshotAsync(destino, CancellationToken.None);

        Assert.Equal(51, Contar(destino, "book"));
        Assert.Equal(51, Contar(destino, "bookmark"));
        Assert.False(File.Exists(destino + "-wal"));
        Assert.False(File.Exists(destino + "-shm"));
        Assert.False(File.Exists(destino + "-journal"));
        Assert.Equal([destino], Directory.GetFiles(Path.GetDirectoryName(destino)!));
    }

    [Fact]
    public async Task Snapshot_preserva_application_id_user_version_e_passa_na_verificacao()
    {
        Semear(3);
        var banco = new BancoDeDadosSqlite(_banco.Fabrica);
        var destino = Novo();

        await banco.CriarSnapshotAsync(destino, CancellationToken.None);
        var integridade = await banco.VerificarIntegridadeAsync(destino, CancellationToken.None);
        var inventario = await banco.LerInventarioAsync(destino, CancellationToken.None);

        Assert.True(integridade.Integro, string.Join("; ", integridade.Problemas));
        Assert.Equal(ScriptsEmbutidos.Carregar().Count, inventario.VersaoDoEsquema);
        Assert.Equal(3, inventario.Contagens.Livros);
        Assert.Equal(3, inventario.Contagens.Marcadores);
        Assert.Equal(3, inventario.Arquivos.Count);
        Assert.All(inventario.Arquivos, a => Assert.StartsWith("livros/", a.CaminhoRelativo));
        Assert.Equal(inventario.Arquivos.OrderBy(a => a.CaminhoRelativo, StringComparer.Ordinal).ToList(), inventario.Arquivos);
    }

    [Fact]
    public async Task Caminho_do_snapshot_com_apostrofo_acento_ideograma_e_espaco()
    {
        Semear(1);
        var destino = Novo("o'brien ção 日本 [x] ''.db");

        await new BancoDeDadosSqlite(_banco.Fabrica).CriarSnapshotAsync(destino, CancellationToken.None);

        Assert.Equal(1, Contar(destino, "book"));
    }

    [Fact]
    public async Task Snapshot_para_arquivo_que_ja_existe_falha_e_nao_toca_o_arquivo()
    {
        var destino = Novo();
        await File.WriteAllTextAsync(destino, "conteudo alheio");

        await Assert.ThrowsAsync<FalhaDePersistenciaException>(() => new BancoDeDadosSqlite(_banco.Fabrica).CriarSnapshotAsync(destino, CancellationToken.None));

        Assert.Equal("conteudo alheio", await File.ReadAllTextAsync(destino));
    }

    [Fact]
    public async Task Cancelamento_antes_de_comecar_lanca_e_nao_cria_arquivo()
    {
        using var origem = new CancellationTokenSource();
        await origem.CancelAsync();
        var destino = Novo();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new BancoDeDadosSqlite(_banco.Fabrica).CriarSnapshotAsync(destino, origem.Token));

        Assert.False(File.Exists(destino));
    }

    // ---------------------------------------------------------------- ocupado

    private static SqliteConnection TravarTudo(string caminho)
    {
        var c = PacoteLidoDeFormaIndependente.AbrirPuro(caminho);
        using var cmd = c.CreateCommand();
        cmd.CommandText = "BEGIN EXCLUSIVE";
        cmd.ExecuteNonQuery();
        return c;
    }

    private BancoDeDadosSqlite ComEsperaCurta(out FabricaDeConexaoSqlite fabrica)
    {
        fabrica = new FabricaDeConexaoSqlite(_banco.Caminho, tempoDeEsperaEmMilissegundos: 1000);
        return new BancoDeDadosSqlite(fabrica, TimeSpan.FromMilliseconds(50));
    }

    private void ModoClassicoSemWal()
    {
        using var c = _banco.Abrir();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode = DELETE";
        cmd.ExecuteNonQuery();
    }

    [Fact]
    public async Task Banco_ocupado_para_sempre_esgota_as_tentativas_e_falha_sem_deixar_arquivo()
    {
        Semear(1);
        ModoClassicoSemWal();
        var banco = ComEsperaCurta(out _);
        using var trava = TravarTudo(_banco.Caminho);
        var destino = Novo();

        var cronometro = System.Diagnostics.Stopwatch.StartNew();
        var erro = await Assert.ThrowsAsync<FalhaDePersistenciaException>(() => banco.CriarSnapshotAsync(destino, CancellationToken.None));
        cronometro.Stop();

        var sqlite = Assert.IsType<SqliteException>(erro.InnerException);
        Assert.Contains(sqlite.SqliteErrorCode, new[] { 5, 6 });
        Assert.False(File.Exists(destino));
        // 3 tentativas de ~1 s cada (a espera do bloqueio) e nada alem disso: o tratamento de ocupado e limitado.
        Assert.InRange(cronometro.Elapsed.TotalSeconds, 2.5, 20);
    }

    [Fact]
    public async Task Banco_ocupado_por_pouco_tempo_o_snapshot_tem_sucesso_numa_nova_tentativa()
    {
        Semear(2);
        ModoClassicoSemWal();
        var banco = ComEsperaCurta(out _);
        var trava = TravarTudo(_banco.Caminho);
        var destino = Novo();
        var liberar = Task.Run(async () =>
        {
            await Task.Delay(1500);
            using var cmd = trava.CreateCommand();
            cmd.CommandText = "ROLLBACK";
            cmd.ExecuteNonQuery();
            trava.Dispose();
        });

        await banco.CriarSnapshotAsync(destino, CancellationToken.None);
        await liberar;

        Assert.Equal(2, Contar(destino, "book"));
    }

    // ---------------------------------------------------------------- verificacao

    [Fact]
    public async Task Verificacao_reprova_banco_de_outro_programa()
    {
        var alheio = Novo("alheio.db");
        using (var c = new SqliteConnection($"Data Source={alheio};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE x (a)";
            cmd.ExecuteNonQuery();
        }

        var resultado = await new BancoDeDadosSqlite(_banco.Fabrica).VerificarIntegridadeAsync(alheio, CancellationToken.None);

        Assert.False(resultado.Integro);
        Assert.Contains(resultado.Problemas, p => p.Contains("application_id", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Verificacao_reprova_chave_estrangeira_quebrada_e_indice_fts_divergente()
    {
        Semear(2);
        var banco = new BancoDeDadosSqlite(_banco.Fabrica);
        var destino = Novo();
        await banco.CriarSnapshotAsync(destino, CancellationToken.None);
        using (var c = PacoteLidoDeFormaIndependente.AbrirPuro(destino))
        {
            using var cmd = c.CreateCommand();
            // Linha orfa (FK desligada na conexao crua) e uma pagina que o indice FTS nao conhece (gatilho contornado).
            cmd.CommandText =
                "PRAGMA foreign_keys = OFF; " +
                "INSERT INTO bookmark (id, book_id, page) VALUES ('00000000-0000-7000-8000-000000000001', '00000000-0000-7000-8000-0000000000ff', 5); " +
                "DROP TRIGGER trg_document_page_au; DROP TRIGGER trg_document_page_ai; " +
                "INSERT INTO document_page (book_file_id, page, text_index, char_count) SELECT book_file_id, 99, 'texto fantasma', 14 FROM document_page LIMIT 1;";
            cmd.ExecuteNonQuery();
        }

        var resultado = await banco.VerificarIntegridadeAsync(destino, CancellationToken.None);

        Assert.False(resultado.Integro);
        Assert.Contains(resultado.Problemas, p => p.StartsWith("foreign_key_check", StringComparison.Ordinal));
        Assert.Contains(resultado.Problemas, p => p.StartsWith("fts5", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Verificacao_reprova_arquivo_corrompido_sem_lancar()
    {
        Semear(40);
        var banco = new BancoDeDadosSqlite(_banco.Fabrica);
        var destino = Novo();
        await banco.CriarSnapshotAsync(destino, CancellationToken.None);
        var bytes = await File.ReadAllBytesAsync(destino);
        for (var i = 8192; i < Math.Min(bytes.Length, 8192 + 2048); i++)
        {
            bytes[i] = 0xAB; // estraga paginas do meio, deixando o cabecalho valido
        }

        await File.WriteAllBytesAsync(destino, bytes);

        var resultado = await banco.VerificarIntegridadeAsync(destino, CancellationToken.None);

        Assert.False(resultado.Integro);
    }
}
