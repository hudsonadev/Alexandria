using System.Security.Cryptography;
using Alexandria.Desktop.Composicao;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Alexandria.Desktop.Tests.Composicao;

[Collection(ColecaoWpf.Nome)] // mutex, variavel de ambiente e arquivos travados: sem concorrencia com os demais
public sealed class SequenciaDePartidaTests
{
    private static readonly EtapaDePartida[] OrdemEsperada =
    [
        EtapaDePartida.InstanciaUnica,
        EtapaDePartida.RecuperacaoDaRestauracao,
        EtapaDePartida.Pastas,
        EtapaDePartida.Log,
        EtapaDePartida.Configuracao,
        EtapaDePartida.VerificacaoDoWebView2,
        EtapaDePartida.MigracaoDoBanco,
    ];

    [Fact]
    public void Partida_completa_segue_a_ordem_e_cria_o_banco()
    {
        using var raiz = new RaizTemporaria();
        var etapas = new List<EtapaDePartida>();

        using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("158.0.0.0"), etapas.Add);

        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        Assert.Equal(0, partida.CodigoDeSaida);
        Assert.Equal(OrdemEsperada, etapas);
        var banco = partida.Servicos.GetRequiredService<Alexandria.Infrastructure.Armazenamento.PastasDoAplicativo>().ArquivoDoBanco;
        Assert.True(File.Exists(banco));
        Assert.Equal(MigradorDeBanco.ApplicationIdAlexandria, LerPragma(banco, "application_id"));
    }

    [Fact]
    public void Na_partida_o_livro_com_indexacao_interrompida_volta_a_nao_indexado_sem_apagar_anotacoes()
    {
        using var raiz = new RaizTemporaria();
        string banco;
        using (var primeira = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("158.0.0.0")))
        {
            banco = primeira.Servicos.GetRequiredService<Alexandria.Infrastructure.Armazenamento.PastasDoAplicativo>().ArquivoDoBanco;
        }

        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Pooling = false }.ToString()))
        {
            c.Open();
            Executar(c, "INSERT INTO book (id, title, title_sort, search_key) VALUES ('00000000-0000-4000-8000-0000000000b1', 'T', 't', 't')");
            Executar(c, "INSERT INTO book_file (id, book_id, rel_path, original_filename, size_bytes, sha256, page_count, file_mtime_utc, index_state) " +
                "VALUES ('00000000-0000-4000-8000-0000000000f1', '00000000-0000-4000-8000-0000000000b1', 'livros/00000000-0000-4000-8000-0000000000b1/x.pdf', 'x.pdf', 1000, '" + new string('a', 64) + "', 10, '2026-01-01T00:00:00.000Z', 'running')");
            Executar(c, "INSERT INTO document_page (book_file_id, page, status, text_index, char_count) VALUES ('00000000-0000-4000-8000-0000000000f1', 1, 'ok', 'meio do lote', 12)");
            Executar(c, "INSERT INTO bookmark (id, book_id, page) VALUES ('00000000-0000-4000-8000-0000000000m1', '00000000-0000-4000-8000-0000000000b1', 3)");
        }

        using (var segunda = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("158.0.0.0")))
        {
            Assert.Equal(DesfechoDaPartida.Aberto, segunda.Desfecho);
        }

        using var leitura = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Pooling = false }.ToString());
        leitura.Open();
        Assert.Equal("not_started", Escalar(leitura, "SELECT index_state FROM book_file WHERE id = '00000000-0000-4000-8000-0000000000f1'"));
        Assert.Equal("0", Escalar(leitura, "SELECT count(*) FROM document_page"));
        Assert.Equal("1", Escalar(leitura, "SELECT count(*) FROM bookmark"));
    }

    private static void Executar(SqliteConnection c, string sql)
    {
        using var comando = c.CreateCommand();
        comando.CommandText = sql;
        comando.ExecuteNonQuery();
    }

    private static string Escalar(SqliteConnection c, string sql)
    {
        using var comando = c.CreateCommand();
        comando.CommandText = sql;
        return Convert.ToString(comando.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    [Fact]
    public void Dispose_libera_o_mutex_e_fecha_o_log_sem_caminho_absoluto()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes();
        var partida = SequenciaDePartida.Executar(opcoes, new AvisoGravador(), new WebView2Falso("158.0.0.0"));

        partida.Dispose();

        using var outra = InstanciaUnica.Adquirir(opcoes.IdentificadorDaInstancia);
        Assert.True(outra.EhPrimeira);
        var arquivos = Directory.GetFiles(Path.Combine(raiz.Caminho, "logs"), "alexandria-*.log");
        var arquivo = Assert.Single(arquivos);
        var texto = File.ReadAllText(arquivo);
        Assert.Contains("Aplicativo iniciado", texto);
        Assert.Contains("Aplicativo encerrando", texto);
        Assert.DoesNotContain(raiz.Caminho, texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath(), texto, StringComparison.OrdinalIgnoreCase);
        File.Delete(arquivo); // falharia se o log continuasse aberto
    }

    [Fact]
    public void Segunda_instancia_ativa_a_primeira_e_sai_sem_tocar_em_pastas_nem_aviso()
    {
        using var primeiraRaiz = new RaizTemporaria();
        using var segundaRaiz = new RaizTemporaria();
        var id = RaizTemporaria.NovoIdentificador();
        using var primeira = SequenciaDePartida.Executar(primeiraRaiz.Opcoes(id), new AvisoGravador(), new WebView2Falso("1"));
        using var ativada = new ManualResetEventSlim();
        primeira.AtivacaoSolicitada += (_, _) => ativada.Set();
        var aviso = new AvisoGravador();

        using var segunda = SequenciaDePartida.Executar(segundaRaiz.Opcoes(id), aviso, new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.SegundaInstancia, segunda.Desfecho);
        Assert.Equal(0, segunda.CodigoDeSaida);
        Assert.True(ativada.Wait(TimeSpan.FromSeconds(30)));
        Assert.Empty(aviso.Falhas);
        Assert.False(Directory.Exists(segundaRaiz.Caminho));
    }

    [Fact]
    public void WebView2_ausente_avisa_com_o_link_e_nao_toca_no_banco()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes();
        var aviso = new AvisoGravador();
        var etapas = new List<EtapaDePartida>();

        using var partida = SequenciaDePartida.Executar(opcoes, aviso, new WebView2Falso(null), etapas.Add);

        Assert.Equal(DesfechoDaPartida.Falha, partida.Desfecho);
        Assert.Equal(1, partida.CodigoDeSaida);
        Assert.Equal(EtapaDePartida.VerificacaoDoWebView2, partida.EtapaQueFalhou);
        Assert.Equal(OrdemEsperada.Take(5), etapas);
        var falha = Assert.Single(aviso.Falhas);
        Assert.Equal(MotivoDaFalhaDePartida.WebView2Ausente, falha.Motivo);
        Assert.Equal(Path.Combine(raiz.Caminho, "logs"), falha.PastaDeLogs);
        Assert.False(File.Exists(Path.Combine(raiz.Caminho, "dados", "alexandria.db")));
        AssertMutexLivre(opcoes);
        Assert.Throws<InvalidOperationException>(() => partida.Servicos);
    }

    [Fact]
    public void Banco_de_outro_aplicativo_avisa_encerra_e_nao_altera_o_arquivo()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes();
        var banco = Path.Combine(raiz.Caminho, "dados", "alexandria.db");
        CriarBanco(banco, applicationId: 12345, userVersion: 0);
        var antes = Sha256(banco);
        var aviso = new AvisoGravador();

        using var partida = SequenciaDePartida.Executar(opcoes, aviso, new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Falha, partida.Desfecho);
        Assert.Equal(EtapaDePartida.MigracaoDoBanco, partida.EtapaQueFalhou);
        Assert.Equal(MotivoDaFalhaDePartida.BancoAlheio, Assert.Single(aviso.Falhas).Motivo);
        Assert.Equal(antes, Sha256(banco));
        AssertMutexLivre(opcoes);
        AssertLogFechadoComErro(raiz);
    }

    [Fact]
    public void Banco_mais_novo_que_o_aplicativo_avisa_e_encerra_sem_alterar()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes();
        var banco = Path.Combine(raiz.Caminho, "dados", "alexandria.db");
        CriarBanco(banco, MigradorDeBanco.ApplicationIdAlexandria, userVersion: 99);
        var antes = Sha256(banco);
        var aviso = new AvisoGravador();

        using var partida = SequenciaDePartida.Executar(opcoes, aviso, new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Falha, partida.Desfecho);
        Assert.Equal(MotivoDaFalhaDePartida.BancoMaisNovo, Assert.Single(aviso.Falhas).Motivo);
        Assert.Equal(antes, Sha256(banco));
        AssertMutexLivre(opcoes);
        AssertLogFechadoComErro(raiz);
    }

    [Fact]
    public void Banco_danificado_avisa_com_motivo_proprio_e_nao_altera_o_arquivo()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes();
        var banco = Path.Combine(raiz.Caminho, "dados", "alexandria.db");
        using (var primeira = SequenciaDePartida.Executar(opcoes, new AvisoGravador(), new WebView2Falso("1")))
        {
            Assert.Equal(DesfechoDaPartida.Aberto, primeira.Desfecho);
        }

        // Paginas inteiras de lixo depois do cabecalho: o arquivo ainda comeca como SQLite do ALEXANDRIA.
        using (var arquivo = new FileStream(banco, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var lixo = new byte[4096];
            Array.Fill(lixo, (byte)0xFF);
            for (var pagina = 1; pagina <= 6 && (pagina + 1) * 4096L <= arquivo.Length; pagina++)
            {
                arquivo.Position = pagina * 4096L;
                arquivo.Write(lixo);
            }
        }

        var antes = Sha256(banco);
        var aviso = new AvisoGravador();

        using var partida = SequenciaDePartida.Executar(opcoes, aviso, new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Falha, partida.Desfecho);
        Assert.Equal(MotivoDaFalhaDePartida.BancoDanificado, Assert.Single(aviso.Falhas).Motivo);
        Assert.Equal(antes, Sha256(banco));
        AssertMutexLivre(opcoes);
    }

    [Fact]
    public void Banco_aberto_com_exclusividade_por_outro_programa_avisa_BancoEmUso()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes();
        var banco = Path.Combine(raiz.Caminho, "dados", "alexandria.db");
        using (var primeira = SequenciaDePartida.Executar(opcoes, new AvisoGravador(), new WebView2Falso("1")))
        {
            Assert.Equal(DesfechoDaPartida.Aberto, primeira.Desfecho);
        }

        using var preso = new FileStream(banco, FileMode.Open, FileAccess.Read, FileShare.None);
        var aviso = new AvisoGravador();

        using var partida = SequenciaDePartida.Executar(opcoes, aviso, new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Falha, partida.Desfecho);
        Assert.Equal(MotivoDaFalhaDePartida.BancoEmUso, Assert.Single(aviso.Falhas).Motivo);
        AssertMutexLivre(opcoes);
    }

    [Fact]
    public void Partida_sem_migracao_pendente_nao_cria_copia_pre_migracao_nem_a_pasta()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes();
        using (var primeira = SequenciaDePartida.Executar(opcoes, new AvisoGravador(), new WebView2Falso("1")))
        {
            Assert.Equal(DesfechoDaPartida.Aberto, primeira.Desfecho);
        }

        using (var segunda = SequenciaDePartida.Executar(opcoes, new AvisoGravador(), new WebView2Falso("1")))
        {
            Assert.Equal(DesfechoDaPartida.Aberto, segunda.Desfecho);
        }

        // Banco novo e banco ja atualizado: nada a migrar, nada a copiar.
        Assert.False(Directory.Exists(Path.Combine(raiz.Caminho, "dados", "migracoes")));
    }

    [Theory]
    [InlineData(MotivoFalhaMigracao.BancoAlheio, MotivoDaFalhaDePartida.BancoAlheio)]
    [InlineData(MotivoFalhaMigracao.BancoMaisNovo, MotivoDaFalhaDePartida.BancoMaisNovo)]
    [InlineData(MotivoFalhaMigracao.BancoDanificado, MotivoDaFalhaDePartida.BancoDanificado)]
    [InlineData(MotivoFalhaMigracao.BancoEmUso, MotivoDaFalhaDePartida.BancoEmUso)]
    [InlineData(MotivoFalhaMigracao.EstadoInconsistente, MotivoDaFalhaDePartida.AtualizacaoFalhou)]
    [InlineData(MotivoFalhaMigracao.ScriptAdulterado, MotivoDaFalhaDePartida.AtualizacaoFalhou)]
    [InlineData(MotivoFalhaMigracao.ScriptFalhou, MotivoDaFalhaDePartida.AtualizacaoFalhou)]
    [InlineData(MotivoFalhaMigracao.CopiaPreMigracaoFalhou, MotivoDaFalhaDePartida.CopiaDeSegurancaFalhou)]
    public void Cada_motivo_da_migracao_escolhe_a_janela_certa(MotivoFalhaMigracao motivo, MotivoDaFalhaDePartida esperado)
    {
        var escolhido = SequenciaDePartida.MotivoDaFalha(EtapaDePartida.MigracaoDoBanco, new FalhaDeMigracaoException(motivo, "x"));

        Assert.Equal(esperado, escolhido);
    }

    [Fact]
    public void Falhas_fora_da_migracao_escolhem_a_janela_certa()
    {
        Assert.Equal(MotivoDaFalhaDePartida.BancoNaoAbriu, SequenciaDePartida.MotivoDaFalha(EtapaDePartida.MigracaoDoBanco, new IOException()));
        Assert.Equal(MotivoDaFalhaDePartida.RaizInvalida, SequenciaDePartida.MotivoDaFalha(EtapaDePartida.Pastas, new ArgumentException()));
        Assert.Equal(MotivoDaFalhaDePartida.Pastas, SequenciaDePartida.MotivoDaFalha(EtapaDePartida.Pastas, new IOException()));
        Assert.Equal(MotivoDaFalhaDePartida.Log, SequenciaDePartida.MotivoDaFalha(EtapaDePartida.Log, new IOException()));
        Assert.Equal(MotivoDaFalhaDePartida.Inesperada, SequenciaDePartida.MotivoDaFalha(EtapaDePartida.Configuracao, new IOException()));
    }

    [Fact]
    public void A_versao_nos_textos_tem_tres_numeros()
    {
        Assert.Equal("1.0.0", SequenciaDePartida.VersaoParaExibir(new Version(1, 0, 0, 0)));
        Assert.Equal("2.3.4", SequenciaDePartida.VersaoParaExibir(new Version(2, 3, 4, 9)));
        Assert.Equal("1.2.0", SequenciaDePartida.VersaoParaExibir(new Version(1, 2)));
        Assert.Equal("0.0.0", SequenciaDePartida.VersaoParaExibir(null));
    }

    [Fact]
    public void Raiz_de_dados_invalida_avisa_na_etapa_de_pastas()
    {
        var aviso = new AvisoGravador();
        var opcoes = new OpcoesDePartida("pasta\\relativa", RaizTemporaria.NovoIdentificador());

        using var partida = SequenciaDePartida.Executar(opcoes, aviso, new WebView2Falso("1"));

        Assert.Equal(EtapaDePartida.Pastas, partida.EtapaQueFalhou);
        var falha = Assert.Single(aviso.Falhas);
        Assert.Equal(MotivoDaFalhaDePartida.RaizInvalida, falha.Motivo);
        Assert.Null(falha.PastaDeLogs);
        AssertMutexLivre(opcoes);
    }

    [Fact]
    public void Config_pedindo_depuracao_nao_impede_a_partida()
    {
        using var raiz = new RaizTemporaria();
        Directory.CreateDirectory(raiz.Caminho);
        File.WriteAllText(Path.Combine(raiz.Caminho, "config.json"), "{\"logDeDepuracao\": true}");

        using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
    }

    [Fact]
    public void Variavel_de_ambiente_define_a_raiz_dos_dados()
    {
        var comRaiz = OpcoesDePartida.DoAmbiente(nome => nome == OpcoesDePartida.VariavelDaRaizDosDados ? @"C:\x\y" : null);
        var semRaiz = OpcoesDePartida.DoAmbiente(_ => " ");

        Assert.Equal(@"C:\x\y", comRaiz.RaizDosDados);
        Assert.Null(semRaiz.RaizDosDados);
        Assert.StartsWith("ALEXANDRIA-", semRaiz.IdentificadorDaInstancia);
    }

    private static void AssertMutexLivre(OpcoesDePartida opcoes)
    {
        using var nova = InstanciaUnica.Adquirir(opcoes.IdentificadorDaInstancia);
        Assert.True(nova.EhPrimeira, "o mutex deveria ter sido liberado");
    }

    private static void AssertLogFechadoComErro(RaizTemporaria raiz)
    {
        var arquivo = Assert.Single(Directory.GetFiles(Path.Combine(raiz.Caminho, "logs"), "alexandria-*.log"));
        var texto = File.ReadAllText(arquivo);
        Assert.Contains("Partida interrompida na etapa MigracaoDoBanco", texto);
        Assert.DoesNotContain(raiz.Caminho, texto, StringComparison.OrdinalIgnoreCase);
        File.Delete(arquivo); // falharia se o log continuasse aberto
    }

    private static void CriarBanco(string caminho, int applicationId, int userVersion)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        using (var conexao = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = caminho, Pooling = false }.ToString()))
        {
            conexao.Open();
            using var comando = conexao.CreateCommand();
            comando.CommandText = $"CREATE TABLE alheia (x INTEGER); PRAGMA application_id = {applicationId}; PRAGMA user_version = {userVersion};";
            comando.ExecuteNonQuery();
        }
    }

    private static long LerPragma(string caminho, string pragma)
    {
        using var conexao = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = caminho, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        conexao.Open();
        using var comando = conexao.CreateCommand();
        comando.CommandText = $"PRAGMA {pragma}";
        return Convert.ToInt64(comando.ExecuteScalar());
    }

    private static string Sha256(string caminho) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(caminho)));
}
