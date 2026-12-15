using System.Security.Cryptography;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Desktop.Composicao;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Alexandria.Desktop.Tests.Composicao;

/// <summary>
/// A recuperacao da restauracao como PRIMEIRA etapa depois da instancia unica (E6-4): antes de qualquer banco ser aberto, sem janela.
/// Tudo numa raiz temporaria (nunca em %LocalAppData%); os livros sao sinteticos.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class RestauracaoNaPartidaTests
{
    private const string Versao = "teste-e6-4";

    private static async Task SemearLivroAsync(Partida partida, string titulo, int semente)
    {
        var servicos = partida.Servicos;
        var armazenamento = servicos.GetRequiredService<IArmazenamentoArquivos>();
        var origem = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N") + ".pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(origem)!);
        var bytes = new byte[8_000];
        new Random(semente).NextBytes(bytes);
        "%PDF-1.4\n"u8.CopyTo(bytes);
        await File.WriteAllBytesAsync(origem, bytes);
        try
        {
            var instante = DateTimeOffset.UtcNow;
            var staging = (await armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None)).Valor;
            var id = LivroId.Novo(instante);
            var relativo = (await armazenamento.ConfirmarAsync(staging, id, titulo + ".pdf", CancellationToken.None)).Valor;
            var livro = new Livro(
                id, titulo, null, null, null, null, FonteDosMetadados.Pdf, relativo, titulo + ".pdf", staging.TamanhoBytes, staging.Hash, 10,
                SituacaoTexto.NaoIndexado, 0, instante, null);
            await using var trabalho = await servicos.GetRequiredService<Alexandria.Application.Persistencia.IFabricaDeUnidadeDeTrabalho>().CriarAsync(CancellationToken.None);
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }
        finally
        {
            File.Delete(origem);
        }
    }

    /// <summary>Primeira "sessao": cria a biblioteca, faz o backup de N livros, acrescenta mais M e AGENDA a restauracao do backup. Devolve o id.</summary>
    private static async Task<Guid> AgendarAsync(RaizTemporaria raiz, int livrosNoBackup, int livrosDepois)
    {
        using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));
        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        var pastas = partida.Servicos.GetRequiredService<PastasDoAplicativo>();
        var armazenamento = partida.Servicos.GetRequiredService<IArmazenamentoArquivos>();
        var banco = new BancoDeDadosSqlite(partida.Servicos.GetRequiredService<FabricaDeConexaoSqlite>(), TimeSpan.FromMilliseconds(10));
        for (var i = 0; i < livrosNoBackup; i++)
        {
            await SemearLivroAsync(partida, $"Livro {i}", i + 1);
        }

        var destino = raiz.Caminho + "-destino"; // fora da raiz do aplicativo (o backup recusa destino dentro dela), mas ainda em temp
        Directory.CreateDirectory(destino);
        var backup = await new CriarBackup(pastas, banco, armazenamento, TimeProvider.System, Versao).ExecutarAsync(destino, null, CancellationToken.None);
        Assert.True(backup.Sucesso, backup.Sucesso ? "" : backup.Erro.Mensagem);
        for (var i = 0; i < livrosDepois; i++)
        {
            await SemearLivroAsync(partida, $"Depois {i}", 100 + i);
        }

        var preparar = new PrepararRestauracao(pastas, banco, ScriptsEmbutidos.Carregar(), TimeProvider.System, Versao);
        var agendada = await new RestaurarBackup(pastas, preparar, TimeProvider.System).ExecutarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None);
        Directory.Delete(destino, recursive: true); // o pacote ja foi extraido para a area; nada fica fora da raiz de teste
        Assert.True(agendada.Sucesso, agendada.Sucesso ? "" : agendada.Erro.Mensagem);
        return agendada.Valor.Id;
    }

    private static int LivrosNoBanco(string banco)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        c.Open();
        using var comando = c.CreateCommand();
        comando.CommandText = "SELECT count(*) FROM book";
        return Convert.ToInt32(comando.ExecuteScalar());
    }

    private static Dictionary<string, string> Arvore(string pasta) =>
        Directory.Exists(pasta)
            ? Directory.EnumerateFileSystemEntries(pasta, "*", SearchOption.AllDirectories).ToDictionary(
                c => Path.GetRelativePath(pasta, c),
                c => Directory.Exists(c) ? "<pasta>" : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(c))))
            : [];

    private static string AreaDe(RaizTemporaria raiz) => Directory.GetDirectories(Path.Combine(raiz.Caminho, "temp"), "restauracao-*").Single();

    private static string TextoDoLog(RaizTemporaria raiz) =>
        string.Join("\n", Directory.GetFiles(Path.Combine(raiz.Caminho, "logs"), "alexandria-*.log").Select(LerSemTravar));

    private static string LerSemTravar(string arquivo)
    {
        using var fluxo = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var leitor = new StreamReader(fluxo);
        return leitor.ReadToEnd();
    }

    [Fact]
    public async Task Restauracao_agendada_e_concluida_na_partida_antes_de_abrir_o_banco()
    {
        using var raiz = new RaizTemporaria();
        Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), raiz.Caminho, StringComparison.OrdinalIgnoreCase);
        var id = await AgendarAsync(raiz, livrosNoBackup: 2, livrosDepois: 1);
        SqliteConnection.ClearAllPools();
        Assert.Equal(3, LivrosNoBanco(Path.Combine(raiz.Caminho, "dados", "alexandria.db")));
        var etapas = new List<EtapaDePartida>();

        using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"), etapas.Add);

        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        Assert.Equal(EtapaDePartida.RecuperacaoDaRestauracao, etapas[1]);
        Assert.Equal(DesfechoDaRecuperacao.Restaurado, partida.Recuperacao.Desfecho);
        Assert.Equal(id, partida.Recuperacao.Id);
        Assert.Equal(2, partida.Recuperacao.LivrosRestaurados);
        Assert.Same(partida.Recuperacao, partida.Servicos.GetRequiredService<ResultadoDaRecuperacao>());
        Assert.Equal(2, LivrosNoBanco(Path.Combine(raiz.Caminho, "dados", "alexandria.db")));
        Assert.False(Directory.Exists(Path.Combine(raiz.Caminho, "dados.anterior")));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(raiz.Caminho, "temp")));
        Assert.Equal(2, Directory.GetFiles(Path.Combine(raiz.Caminho, "dados", "livros"), "*.pdf", SearchOption.AllDirectories).Length);
        var log = TextoDoLog(raiz);
        Assert.DoesNotContain(raiz.Caminho, log, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Restauracao", log);
    }

    [Fact]
    public async Task Diario_forjado_com_dados_intactos_nao_impede_de_abrir_e_nao_troca_nada()
    {
        using var raiz = new RaizTemporaria();
        await AgendarAsync(raiz, 1, 1);
        SqliteConnection.ClearAllPools();
        File.WriteAllText(Path.Combine(AreaDe(raiz), "diario.json"), "{ \"versao\": 1, \"area\": \"C:\\\\Windows\" }");
        var dadosAntes = Arvore(Path.Combine(raiz.Caminho, "dados"));

        using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, partida.Recuperacao.Desfecho);
        Assert.NotNull(partida.Recuperacao.Erro);
        Assert.Equal(dadosAntes.Count, Arvore(Path.Combine(raiz.Caminho, "dados")).Count);
        Assert.Equal(2, LivrosNoBanco(Path.Combine(raiz.Caminho, "dados", "alexandria.db")));
    }

    [Fact]
    public async Task Dados_irrecuperavel_avisa_nao_cria_banco_vazio_e_libera_o_mutex()
    {
        using var raiz = new RaizTemporaria();
        await AgendarAsync(raiz, 1, 0);
        SqliteConnection.ClearAllPools();
        Directory.Delete(Path.Combine(raiz.Caminho, "dados"), recursive: true); // dados ausente e sem dados.anterior
        File.WriteAllText(Path.Combine(AreaDe(raiz), "diario.json"), "lixo");   // e o diario nao diz o que fazer
        var opcoes = raiz.Opcoes();
        var aviso = new AvisoGravador();
        var etapas = new List<EtapaDePartida>();

        using var partida = SequenciaDePartida.Executar(opcoes, aviso, new WebView2Falso("1"), etapas.Add);

        Assert.Equal(DesfechoDaPartida.Falha, partida.Desfecho);
        Assert.Equal(EtapaDePartida.RecuperacaoDaRestauracao, partida.EtapaQueFalhou);
        var falha = Assert.Single(aviso.Falhas);
        Assert.Equal(MotivoDaFalhaDePartida.RestauracaoIrrecuperavel, falha.Motivo);
        Assert.Equal(Alexandria.Application.Backup.PastaDeResgate.AreaDaRestauracao, falha.PastaDeResgate); // T-8: so a area tem a biblioteca
        Assert.Equal(DesfechoDaRecuperacao.DadosIrrecuperaveis, partida.Recuperacao.Desfecho);
        Assert.DoesNotContain(EtapaDePartida.Pastas, etapas);
        Assert.False(Directory.Exists(Path.Combine(raiz.Caminho, "dados")), "nao pode criar uma biblioteca vazia no lugar");
        Assert.False(File.Exists(Path.Combine(raiz.Caminho, "dados", "alexandria.db")));
        Assert.True(Directory.Exists(AreaDe(raiz)), "a area (unica copia que sobrou) nao pode ser apagada");
        using var nova = Alexandria.Infrastructure.Instancia.InstanciaUnica.Adquirir(opcoes.IdentificadorDaInstancia);
        Assert.True(nova.EhPrimeira);
        Assert.DoesNotContain(raiz.Caminho, TextoDoLog(raiz), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Dados_ausente_com_dados_anterior_e_devolvido_e_a_partida_abre()
    {
        using var raiz = new RaizTemporaria();
        await AgendarAsync(raiz, 1, 1);
        SqliteConnection.ClearAllPools();
        Directory.Move(Path.Combine(raiz.Caminho, "dados"), Path.Combine(raiz.Caminho, "dados.anterior"));
        Directory.Delete(AreaDe(raiz), recursive: true); // morreu depois de tudo menos de devolver: sem diario, o disco manda

        using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        Assert.Equal(2, LivrosNoBanco(Path.Combine(raiz.Caminho, "dados", "alexandria.db")));
        Assert.False(Directory.Exists(Path.Combine(raiz.Caminho, "dados.anterior")));
    }

    [Fact]
    public async Task Outra_instancia_viva_impede_a_troca()
    {
        using var raiz = new RaizTemporaria();
        using var outraRaiz = new RaizTemporaria();
        await AgendarAsync(raiz, 1, 1);
        SqliteConnection.ClearAllPools();
        var antes = Arvore(raiz.Caminho);
        var id = RaizTemporaria.NovoIdentificador();
        using var viva = SequenciaDePartida.Executar(outraRaiz.Opcoes(id), new AvisoGravador(), new WebView2Falso("1"));

        using var segunda = SequenciaDePartida.Executar(raiz.Opcoes(id), new AvisoGravador(), new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.SegundaInstancia, segunda.Desfecho);
        Assert.Equal(antes, Arvore(raiz.Caminho));
    }

    [Fact]
    public async Task Duas_partidas_seguidas_a_segunda_nao_tem_nada_a_fazer()
    {
        using var raiz = new RaizTemporaria();
        await AgendarAsync(raiz, 2, 1);
        SqliteConnection.ClearAllPools();
        using (var primeira = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1")))
        {
            Assert.Equal(DesfechoDaRecuperacao.Restaurado, primeira.Recuperacao.Desfecho);
        }

        SqliteConnection.ClearAllPools();
        using var segunda = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));

        Assert.Equal(DesfechoDaPartida.Aberto, segunda.Desfecho);
        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, segunda.Recuperacao.Desfecho);
        Assert.Equal(2, LivrosNoBanco(Path.Combine(raiz.Caminho, "dados", "alexandria.db")));
    }

    [Fact]
    public void Sem_restauracao_a_recuperacao_e_NadaAFazer_e_o_servico_esta_registrado()
    {
        using var raiz = new RaizTemporaria();

        using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));

        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, partida.Recuperacao.Desfecho);
        Assert.True(partida.Recuperacao.PodeAbrir);
        Assert.Same(partida.Recuperacao, partida.Servicos.GetRequiredService<ResultadoDaRecuperacao>());
    }
}
