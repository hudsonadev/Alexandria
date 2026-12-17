using System.Text.Json.Nodes;
using Alexandria.Application.Capas;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Capas;
using Alexandria.Infrastructure.Tests.Backup;
using Microsoft.Data.Sqlite;
using static Alexandria.Infrastructure.Tests.SqlAuxiliar;

namespace Alexandria.Infrastructure.Tests.Capas;

/// <summary>
/// Backup e restauracao na 1.1.0 (DEC-055): o formato do pacote nao muda (formato 1), o esquema sobe para o das colunas da capa; backup 1.0.0 restaura no 1.1.0 (migra so a copia de
/// preparo) e backup 1.1.0 e recusado pelo 1.0.0; a escolha da capa viaja no backup; o cache de miniaturas nunca entra.
/// </summary>
public sealed class BackupDaCapaTests : IDisposable
{
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly string _trabalho;

    public BackupDaCapaTests()
    {
        _trabalho = Path.Combine(_ambiente.Raiz, "forjados");
        Directory.CreateDirectory(_trabalho);
    }

    public void Dispose() => _ambiente.Dispose();

    private static JsonNode Manifesto(string pacote) => JsonNode.Parse(ZipDeTeste.Ler(pacote).Single(e => e.Nome == "manifesto.json").Conteudo)!;

    /// <summary>Reescreve o pacote como se fosse de um 1.0.0: banco no esquema 1 (sem as colunas e os gatilhos da capa) e manifesto com versaoEsquema 1, tudo consistente.</summary>
    private string ComoDaVersao1_0_0(string bom)
    {
        var banco = ZipDeTeste.Ler(bom).Single(e => e.Nome == "alexandria.db").Conteudo;
        var arquivo = Path.Combine(_trabalho, $"banco-{Guid.NewGuid():N}.db");
        File.WriteAllBytes(arquivo, banco);
        using (var c = new SqliteConnection($"Data Source={arquivo};Pooling=False"))
        {
            c.Open();
            c.Executar("DROP TRIGGER trg_book_cover_ins");
            c.Executar("DROP TRIGGER trg_book_cover_upd");
            c.Executar("ALTER TABLE book DROP COLUMN cover_mode");
            c.Executar("ALTER TABLE book DROP COLUMN cover_page");
            c.Executar("DELETE FROM schema_migration WHERE version > 1");
            c.Executar("PRAGMA user_version = 1");
            c.Executar("VACUUM");
            Assert.DoesNotContain("cover_mode", c.Colunas("SELECT name FROM pragma_table_info('book')"));
        }

        SqliteConnection.ClearAllPools();
        var antigo = File.ReadAllBytes(arquivo);
        return RestauracaoDeTeste.Reescrever(
            bom, Path.Combine(_trabalho, $"v1-{Guid.NewGuid():N}.alexandria-backup"),
            manifesto: j =>
            {
                j["versaoEsquema"] = 1;
                RestauracaoDeTeste.AtualizarNoManifesto(j, "alexandria.db", antigo);
            },
            entradas: e => [.. e.Select(x => x.Nome == "alexandria.db" ? x with { Conteudo = antigo } : x)]);
    }

    [Fact]
    public async Task Backup_novo_tem_formato_1_e_esquema_igual_ao_do_aplicativo()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);

        var manifesto = Manifesto(bom);

        Assert.Equal(1, manifesto["formato"]!.GetValue<int>()); // o formato do pacote nao mudou
        Assert.Equal(RestauracaoDeTeste.Versao, manifesto["versaoEsquema"]!.GetValue<int>());
        Assert.True(RestauracaoDeTeste.Versao >= 2);
    }

    [Fact]
    public async Task Backup_1_1_0_e_recusado_pelo_aplicativo_1_0_0_como_mais_novo()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);

        var r = await RestauracaoDeTeste.Inspetor(_ambiente, versaoDoApp: 1).ExecutarAsync(bom, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.BackupMaisNovo, r.Erro.Codigo);
        Assert.Contains("versao mais nova do ALEXANDRIA", r.Erro.Mensagem, StringComparison.Ordinal);
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
    }

    [Fact]
    public async Task Preparo_de_um_backup_1_1_0_tambem_e_recusado_pelo_1_0_0_e_nada_sobra()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var scriptsDe1_0_0 = RestauracaoDeTeste.Scripts.Take(1).ToList();

        var r = await RestauracaoDeTeste.Preparar(_ambiente, scripts: scriptsDe1_0_0).ExecutarAsync(bom, null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.BackupMaisNovo, r.Erro.Codigo);
        Assert.Empty(RestauracaoDeTeste.AreasDeRestauracao(_ambiente));
    }

    [Fact]
    public async Task Backup_1_0_0_e_aceito_pela_inspecao_do_1_1_0_com_o_esquema_antigo_informado()
    {
        var antigo = ComoDaVersao1_0_0(await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente));

        var r = await RestauracaoDeTeste.Inspetor(_ambiente).ExecutarAsync(antigo, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(1, r.Valor.VersaoDoEsquema);
        Assert.Equal(RestauracaoDeTeste.Versao, r.Valor.VersaoDoEsquemaDoApp);
    }

    [Fact]
    public async Task Backup_1_0_0_restaura_no_1_1_0_migrando_so_a_copia_de_preparo_e_os_livros_ficam_com_a_primeira_pagina()
    {
        var antigo = ComoDaVersao1_0_0(await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 3));
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var pacoteAntes = AmbienteDeBackup.Sha256DoArquivo(antigo);

        var r = await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(antigo, null, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        var p = r.Valor;
        Assert.True(p.Migrado);
        Assert.Equal(1, p.VersaoDoEsquemaDoBackup);
        Assert.Equal(RestauracaoDeTeste.Versao, p.VersaoDoEsquemaPreparada);
        using (var copia = PacoteLidoDeFormaIndependente.AbrirPuro(Path.Combine(p.PastaDeDados, "alexandria.db"), somenteLeitura: true))
        {
            Assert.Equal(RestauracaoDeTeste.Versao, PacoteLidoDeFormaIndependente.Escalar(copia, "PRAGMA user_version"));
            Assert.Equal(3, PacoteLidoDeFormaIndependente.Escalar(copia, "SELECT count(*) FROM book"));
            Assert.Equal(3, PacoteLidoDeFormaIndependente.Escalar(copia, "SELECT count(*) FROM book WHERE cover_mode = 'first' AND cover_page IS NULL"));
        }

        // O banco em uso, os PDFs e o pacote ficaram exatamente como estavam; o pacote nunca e alterado.
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
        Assert.Equal(pacoteAntes, AmbienteDeBackup.Sha256DoArquivo(antigo));
        using (var vivo = PacoteLidoDeFormaIndependente.AbrirPuro(_ambiente.Pastas.ArquivoDoBanco, somenteLeitura: true))
        {
            Assert.Equal(RestauracaoDeTeste.Versao, PacoteLidoDeFormaIndependente.Escalar(vivo, "PRAGMA user_version"));
        }

        Directory.Delete(p.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Backup_1_0_0_sem_nenhum_livro_tambem_migra()
    {
        var antigo = ComoDaVersao1_0_0(await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 0));

        var r = await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(antigo, null, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.True(r.Valor.Migrado);
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task A_escolha_da_capa_viaja_no_backup_e_aparece_na_copia_de_preparo()
    {
        var livros = new List<Livro>();
        for (var i = 0; i < 3; i++)
        {
            livros.Add(await _ambiente.SemearLivroAsync($"Livro {i}", 30_000, semente: i + 1));
        }

        using (var c = _ambiente.Biblioteca.Fabrica.Abrir())
        {
            c.Executar("UPDATE book SET cover_mode = 'page', cover_page = 42 WHERE id = @i", ("@i", livros[0].Id.ToString()));
            c.Executar("UPDATE book SET cover_mode = 'drawn' WHERE id = @i", ("@i", livros[1].Id.ToString()));
        }

        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(backup.Sucesso);
        var r = await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.False(r.Valor.Migrado);
        using (var copia = PacoteLidoDeFormaIndependente.AbrirPuro(Path.Combine(r.Valor.PastaDeDados, "alexandria.db"), somenteLeitura: true))
        {
            Assert.Equal(1, PacoteLidoDeFormaIndependente.Escalar(copia, $"SELECT count(*) FROM book WHERE id = '{livros[0].Id}' AND cover_mode = 'page' AND cover_page = 42"));
            Assert.Equal(1, PacoteLidoDeFormaIndependente.Escalar(copia, $"SELECT count(*) FROM book WHERE id = '{livros[1].Id}' AND cover_mode = 'drawn' AND cover_page IS NULL"));
            Assert.Equal(1, PacoteLidoDeFormaIndependente.Escalar(copia, $"SELECT count(*) FROM book WHERE id = '{livros[2].Id}' AND cover_mode = 'first'"));
        }

        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task O_cache_de_miniaturas_nunca_entra_no_pacote_e_o_backup_nao_o_toca()
    {
        await _ambiente.SemearLivroAsync("Livro", 30_000);
        var cache = new CacheDeCapasEmDisco(_ambiente.Pastas.CacheDeCapas);
        Assert.True(cache.Gravar(new ChaveDaCapa(new HashSha256(new string('a', 64)), 1), JpegsDeTeste.Minimo()));
        var antes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.CacheDeCapas);

        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        Assert.True(backup.Sucesso);
        var nomes = ZipDeTeste.Ler(backup.Valor.CaminhoDoArquivo).Select(e => e.Nome).ToList();
        Assert.DoesNotContain(nomes, n => n.Contains("cache", StringComparison.OrdinalIgnoreCase) || n.Contains("covers", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));
        RestauracaoDeTeste.AssertIgual(antes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.CacheDeCapas), "cache\\covers\\");
        Assert.Equal(Path.Combine(_ambiente.Pastas.Raiz, "cache", "covers"), _ambiente.Pastas.CacheDeCapas);
        Assert.DoesNotContain(_ambiente.Pastas.Dados, _ambiente.Pastas.CacheDeCapas, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Preparar_a_restauracao_nao_cria_nem_apaga_nada_no_cache_de_miniaturas()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente);
        var cache = new CacheDeCapasEmDisco(_ambiente.Pastas.CacheDeCapas);
        cache.Gravar(new ChaveDaCapa(new HashSha256(new string('b', 64)), 3), JpegsDeTeste.Minimo());
        var antes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.CacheDeCapas);

        var r = await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(bom, null, CancellationToken.None);

        Assert.True(r.Sucesso);
        RestauracaoDeTeste.AssertIgual(antes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.CacheDeCapas), "cache\\covers\\");
        Directory.Delete(r.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Cache_com_hash_que_nenhum_livro_tem_e_varrido_e_o_do_livro_fica()
    {
        // A restauracao troca dados\ e a pasta cache\ e apagada pela troca; o que sobrar de hash sem livro e varrido pelo cache (mesmo caminho da partida).
        var livro = await _ambiente.SemearLivroAsync("Livro", 30_000);
        var cache = new CacheDeCapasEmDisco(_ambiente.Pastas.CacheDeCapas);
        cache.Gravar(new ChaveDaCapa(livro.Hash, 1), JpegsDeTeste.Minimo());
        cache.Gravar(new ChaveDaCapa(new HashSha256(new string('9', 64)), 1), JpegsDeTeste.Minimo());

        var apagados = cache.RemoverOrfaos(new HashSet<HashSha256> { livro.Hash });

        Assert.Equal(1, apagados);
        Assert.NotNull(cache.Ler(new ChaveDaCapa(livro.Hash, 1)));
    }
}
