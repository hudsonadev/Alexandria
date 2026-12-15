using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Application.Backup.Guardas;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Configuracao;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Composicao;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Instancia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Alexandria.Desktop.Tests.Composicao;

/// <summary>
/// Backup e restauracao ligados a partida e ao DI (E6-5, parte 1 de logica; sem janela, sem UI). Cada teste usa uma raiz temporaria
/// (nunca %LocalAppData%); os livros sao sinteticos; nenhum processo e iniciado (o reiniciador so e resolvido, nunca chamado).
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class BackupNaPartidaTests
{
    private static async Task SemearLivroAsync(Partida partida, string titulo, int semente)
    {
        var armazenamento = partida.Servicos.GetRequiredService<IArmazenamentoArquivos>();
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
            await using var trabalho = await partida.Servicos.GetRequiredService<Alexandria.Application.Persistencia.IFabricaDeUnidadeDeTrabalho>().CriarAsync(CancellationToken.None);
            await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
            await trabalho.ConfirmarAsync(CancellationToken.None);
        }
        finally
        {
            File.Delete(origem);
        }
    }

    private static Partida Abrir(RaizTemporaria raiz, OpcoesDePartida? opcoes = null, AvisoGravador? aviso = null)
    {
        var partida = SequenciaDePartida.Executar(opcoes ?? raiz.Opcoes(), aviso ?? new AvisoGravador(), new WebView2Falso("1"));
        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        return partida;
    }

    private static int LivrosNoBanco(string banco)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        c.Open();
        using var comando = c.CreateCommand();
        comando.CommandText = "SELECT count(*) FROM book";
        return Convert.ToInt32(comando.ExecuteScalar());
    }

    private static string ArquivoDoAviso(RaizTemporaria raiz) => Path.Combine(raiz.Caminho, "avisos", "restauracao.json");

    // ---------------------------------------------------------------- DI

    [Fact]
    public void Os_servicos_de_backup_estao_registrados_e_os_casos_de_uso_que_gravam_passam_pela_guarda()
    {
        using var raiz = new RaizTemporaria();
        using var partida = Abrir(raiz);
        var s = partida.Servicos;

        Assert.IsType<CoordenadorDeBackup>(s.GetRequiredService<ICoordenadorDeBackup>());
        Assert.Same(s.GetRequiredService<ICoordenadorDeBackup>(), s.GetRequiredService<ICoordenadorDeBackup>());
        Assert.IsType<ServicoDeBackup>(s.GetRequiredService<IServicoDeBackup>());
        Assert.Same(s.GetRequiredService<IServicoDeBackup>(), s.GetRequiredService<IServicoDeBackup>());
        Assert.NotNull(s.GetRequiredService<ICriarBackup>());
        Assert.NotNull(s.GetRequiredService<IInspecionarBackup>());
        Assert.NotNull(s.GetRequiredService<IPrepararRestauracao>());
        Assert.NotNull(s.GetRequiredService<IRestaurarBackup>());
        Assert.NotNull(s.GetRequiredService<IVerificarBackup>());
        Assert.NotNull(s.GetRequiredService<IBancoDeDados>());
        Assert.IsType<ReiniciadorDoApp>(s.GetRequiredService<IReiniciadorDoApp>()); // so resolvido: Reiniciar() nunca e chamado aqui
        Assert.NotNull(s.GetRequiredService<IConfiguracaoLocal>());
        Assert.NotNull(s.GetRequiredService<IAvisosDoApp>());

        Assert.IsType<ImportarUmLivroGuardado>(s.GetRequiredService<IImportarUmLivro>());
        Assert.IsType<ImportarLivrosGuardado>(s.GetRequiredService<IImportarLivros>());
        Assert.IsType<RemoverLivroGuardado>(s.GetRequiredService<IRemoverLivro>());
        Assert.IsType<EditarMetadadosGuardado>(s.GetRequiredService<IEditarMetadados>());
        Assert.IsType<SalvarPosicaoGuardado>(s.GetRequiredService<ISalvarPosicao>());
        Assert.IsType<AlternarMarcadorGuardado>(s.GetRequiredService<IAlternarMarcador>());
        Assert.IsType<ExcluirMarcadorGuardado>(s.GetRequiredService<IExcluirMarcador>());
        Assert.IsType<ReinserirMarcadorGuardado>(s.GetRequiredService<IReinserirMarcador>());
        Assert.IsType<CriarDestaqueGuardado>(s.GetRequiredService<ICriarDestaque>());
        Assert.IsType<ExcluirDestaqueGuardado>(s.GetRequiredService<IExcluirDestaque>());
        // E7-5: excluir com o instantaneo e desfazer a exclusao gravam conteudo (guardados); conferir e dispensar o arquivo alterado nao gravam em dados\ (sem guarda)
        Assert.IsType<ExcluirDestaqueComDesfazerGuardado>(s.GetRequiredService<IExcluirDestaqueComDesfazer>());
        Assert.IsType<DesfazerExclusaoDeDestaqueGuardado>(s.GetRequiredService<IDesfazerExclusaoDeDestaque>());
        Assert.IsType<ConferirArquivoDoLivro>(s.GetRequiredService<IConferirArquivoDoLivro>());
        Assert.IsType<DispensarAvisoDeArquivoAlterado>(s.GetRequiredService<IDispensarAvisoDeArquivoAlterado>());
        Assert.NotNull(s.GetRequiredService<IVerificadorDeArquivosAlterados>());
        Assert.Same(s.GetRequiredService<IRegistroDeArquivosConferidos>(), s.GetRequiredService<IRegistroDeArquivosConferidos>());
        Assert.IsType<CriarNotaGuardado>(s.GetRequiredService<ICriarNota>());
        Assert.IsType<AtualizarNotaGuardado>(s.GetRequiredService<IAtualizarNota>());
        Assert.IsType<ExcluirNotaGuardado>(s.GetRequiredService<IExcluirNota>());
        // E5-5: a reindexacao de um livro (e a fila automatica, que usa essa mesma instancia guardada) e escrita estrutural
        Assert.IsType<ExtrairEIndexarLivroGuardado>(s.GetRequiredService<IExtrairEIndexarLivro>());
        Assert.NotNull(s.GetRequiredService<IReindexarBiblioteca>());
        Assert.Same(s.GetRequiredService<ReindexacaoEmSegundoPlano>(), s.GetRequiredService<ReindexacaoEmSegundoPlano>());
        // leituras nao sao guardadas
        Assert.IsNotType<ImportarUmLivroGuardado>(s.GetRequiredService<IListarMarcadores>());
        Assert.False(s.GetRequiredService<IListarNotasDoLivro>() is ICriarNota);
    }

    [Fact]
    public void Sem_nada_a_fazer_o_estado_e_ocioso_e_nao_ha_aviso_nem_arquivo_de_aviso()
    {
        using var raiz = new RaizTemporaria();
        using var partida = Abrir(raiz);
        var servico = partida.Servicos.GetRequiredService<IServicoDeBackup>();

        Assert.Equal(EstadoDoBackup.Ocioso, servico.Estado);
        Assert.Null(servico.ObterAvisoDaRestauracao());
        Assert.Null(servico.UltimoBackup);
        Assert.Null(servico.PastaLembrada);
        Assert.False(Directory.Exists(Path.Combine(raiz.Caminho, "avisos")));
        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, partida.Recuperacao.Desfecho);
    }

    // ---------------------------------------------------------------- ponta a ponta com a partida de verdade

    [Fact]
    public async Task Backup_restauracao_reinicio_simulado_por_nova_partida_aviso_que_sobrevive_e_dispensar()
    {
        using var raiz = new RaizTemporaria();
        var destino = raiz.Caminho + "-destino"; // fora da raiz do aplicativo (o backup recusa destino dentro dela)
        Directory.CreateDirectory(destino);
        try
        {
            Guid idDaRestauracao;
            string nomeDoBackup;
            // ---- 1a execucao: biblioteca de 2 livros, backup, mais 1 livro, restauracao do backup agendada
            using (var p1 = Abrir(raiz))
            {
                var servico = p1.Servicos.GetRequiredService<IServicoDeBackup>();
                await SemearLivroAsync(p1, "Livro A", 1);
                await SemearLivroAsync(p1, "Livro B", 2);

                var backup = await servico.FazerBackupAsync(destino, null, CancellationToken.None);
                Assert.True(backup.Sucesso, backup.Sucesso ? "" : backup.Erro.Mensagem);
                nomeDoBackup = backup.Valor.NomeDoArquivo;
                Assert.Equal(2, servico.UltimoBackup!.Livros);
                Assert.Equal(destino, servico.PastaLembrada);
                await SemearLivroAsync(p1, "Livro C (depois do backup)", 3);

                var agendada = await servico.RestaurarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None);
                Assert.True(agendada.Sucesso, agendada.Sucesso ? "" : agendada.Erro.Mensagem);
                idDaRestauracao = agendada.Valor.Id;
                Assert.Equal(EstadoDoBackup.AguardandoReinicio, servico.Estado);
                Assert.Equal(3, LivrosNoBanco(p1.Servicos.GetRequiredService<PastasDoAplicativo>().ArquivoDoBanco)); // dados\ ainda e o de antes

                // tudo o que grava e recusado enquanto aguarda o reinicio (aqui, pelo DI de verdade)
                var posicao = await p1.Servicos.GetRequiredService<ISalvarPosicao>().ExecutarAsync(default, default, CancellationToken.None);
                Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, posicao.Erro.Codigo);
                var importacao = await p1.Servicos.GetRequiredService<IImportarUmLivro>().ExecutarAsync("qualquer.pdf", CancellationToken.None);
                Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, importacao.Erro.Codigo);
            }

            SqliteConnection.ClearAllPools();
            Assert.False(File.Exists(ArquivoDoAviso(raiz)));

            // ---- 2a execucao (o "reinicio"): a recuperacao troca dados\ ANTES de abrir o banco e a partida guarda o aviso
            using (var p2 = Abrir(raiz))
            {
                Assert.Equal(DesfechoDaRecuperacao.Restaurado, p2.Recuperacao.Desfecho);
                Assert.Equal(idDaRestauracao, p2.Recuperacao.Id);
                Assert.Equal(2, LivrosNoBanco(p2.Servicos.GetRequiredService<PastasDoAplicativo>().ArquivoDoBanco));
                Assert.True(File.Exists(ArquivoDoAviso(raiz)));
                var servico = p2.Servicos.GetRequiredService<IServicoDeBackup>();
                Assert.Equal(EstadoDoBackup.Ocioso, servico.Estado);
                Assert.Equal(2, servico.UltimoBackup!.Livros); // config.json fica fora de dados\: a restauracao nao o desfaz
                var aviso = servico.ObterAvisoDaRestauracao();
                Assert.NotNull(aviso);
                Assert.Equal(DesfechoDoAviso.Restaurado, aviso.Desfecho);
                Assert.Equal(2, aviso.LivrosRestaurados);
                Assert.Equal(nomeDoBackup, aviso.NomeDoBackup);
                Assert.Equal(idDaRestauracao, aviso.Id);
                // a gravacao volta a ser permitida
                var importacao = await p2.Servicos.GetRequiredService<IImportarUmLivro>().ExecutarAsync(Path.Combine(raiz.Caminho, "nao-existe.pdf"), CancellationToken.None);
                Assert.NotEqual(CodigosDeErro.Backup.OperacaoBloqueada, importacao.Erro.Codigo);
                // fecha SEM a interface ter dispensado o aviso (a pessoa nao viu)
            }

            SqliteConnection.ClearAllPools();

            // ---- 3a execucao: nada a recuperar, e o aviso que ninguem viu continua la
            using (var p3 = Abrir(raiz))
            {
                Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, p3.Recuperacao.Desfecho);
                var servico = p3.Servicos.GetRequiredService<IServicoDeBackup>();
                Assert.Equal(DesfechoDoAviso.Restaurado, servico.ObterAvisoDaRestauracao()!.Desfecho);
                Assert.Equal(2, servico.ObterAvisoDaRestauracao()!.LivrosRestaurados);
                servico.DispensarAvisoDaRestauracao();
                Assert.Null(servico.ObterAvisoDaRestauracao());
                Assert.False(File.Exists(ArquivoDoAviso(raiz)));
            }

            SqliteConnection.ClearAllPools();

            // ---- 4a execucao: dispensado, nao volta
            using var p4 = Abrir(raiz);
            Assert.Null(p4.Servicos.GetRequiredService<IServicoDeBackup>().ObterAvisoDaRestauracao());
            Assert.DoesNotContain(raiz.Caminho, string.Join("\n", Directory.GetFiles(Path.Combine(raiz.Caminho, "logs")).Select(LerSemTravar)), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(destino))
            {
                Directory.Delete(destino, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Restauracao_que_nao_acontece_deixa_aviso_de_nao_restaurado_com_o_erro_tipado_e_dados_intactos()
    {
        using var raiz = new RaizTemporaria();
        var destino = raiz.Caminho + "-destino";
        Directory.CreateDirectory(destino);
        try
        {
            using (var p1 = Abrir(raiz))
            {
                var servico = p1.Servicos.GetRequiredService<IServicoDeBackup>();
                await SemearLivroAsync(p1, "Livro A", 1);
                var backup = await servico.FazerBackupAsync(destino, null, CancellationToken.None);
                await SemearLivroAsync(p1, "Livro B", 2);
                Assert.True((await servico.RestaurarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None)).Sucesso);
            }

            SqliteConnection.ClearAllPools();
            var area = Directory.GetDirectories(Path.Combine(raiz.Caminho, "temp"), "restauracao-*").Single();
            File.WriteAllText(Path.Combine(area, "diario.json"), "{ \"versao\": 1, \"area\": \"C:\\\\Windows\" }"); // diario forjado

            using (var p2 = Abrir(raiz))
            {
                Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, p2.Recuperacao.Desfecho);
                Assert.Equal(2, LivrosNoBanco(p2.Servicos.GetRequiredService<PastasDoAplicativo>().ArquivoDoBanco));
                var aviso = p2.Servicos.GetRequiredService<IServicoDeBackup>().ObterAvisoDaRestauracao();
                Assert.NotNull(aviso);
                Assert.Equal(DesfechoDoAviso.NaoRestaurado, aviso.Desfecho);
                Assert.Equal(p2.Recuperacao.Erro!.Value.Codigo, aviso.Erro!.Value.Codigo);
                Assert.DoesNotContain(@":\", File.ReadAllText(ArquivoDoAviso(raiz)));
            }

            SqliteConnection.ClearAllPools();
            using var p3 = Abrir(raiz);
            Assert.Equal(DesfechoDoAviso.NaoRestaurado, p3.Servicos.GetRequiredService<IServicoDeBackup>().ObterAvisoDaRestauracao()!.Desfecho); // sobreviveu
        }
        finally
        {
            if (Directory.Exists(destino))
            {
                Directory.Delete(destino, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Dados_irrecuperaveis_nao_grava_aviso_e_a_falha_de_partida_continua_sendo_a_via()
    {
        using var raiz = new RaizTemporaria();
        var destino = raiz.Caminho + "-destino";
        Directory.CreateDirectory(destino);
        try
        {
            using (var p1 = Abrir(raiz))
            {
                var servico = p1.Servicos.GetRequiredService<IServicoDeBackup>();
                await SemearLivroAsync(p1, "Livro A", 1);
                var backup = await servico.FazerBackupAsync(destino, null, CancellationToken.None);
                Assert.True((await servico.RestaurarAsync(backup.Valor.CaminhoDoArquivo, null, CancellationToken.None)).Sucesso);
            }

            SqliteConnection.ClearAllPools();
            Directory.Delete(Path.Combine(raiz.Caminho, "dados"), recursive: true);
            File.WriteAllText(Path.Combine(Directory.GetDirectories(Path.Combine(raiz.Caminho, "temp"), "restauracao-*").Single(), "diario.json"), "lixo");
            var aviso = new AvisoGravador();

            using var p2 = SequenciaDePartida.Executar(raiz.Opcoes(), aviso, new WebView2Falso("1"));

            Assert.Equal(DesfechoDaPartida.Falha, p2.Desfecho);
            Assert.Equal(MotivoDaFalhaDePartida.RestauracaoIrrecuperavel, Assert.Single(aviso.Falhas).Motivo);
            Assert.False(File.Exists(ArquivoDoAviso(raiz)));
            Assert.False(Directory.Exists(Path.Combine(raiz.Caminho, "dados")));
        }
        finally
        {
            if (Directory.Exists(destino))
            {
                Directory.Delete(destino, recursive: true);
            }
        }
    }

    [Fact]
    public void Aviso_corrompido_no_disco_nao_impede_a_partida_e_e_ignorado()
    {
        using var raiz = new RaizTemporaria();
        Directory.CreateDirectory(Path.Combine(raiz.Caminho, "avisos"));
        File.WriteAllText(ArquivoDoAviso(raiz), "{ isto nao e json");

        using var partida = Abrir(raiz);

        Assert.Null(partida.Servicos.GetRequiredService<IServicoDeBackup>().ObterAvisoDaRestauracao());
        Assert.Single(Directory.GetFiles(Path.Combine(raiz.Caminho, "avisos"), "*.corrompido-*"));
    }

    [Fact]
    public void Falha_ao_guardar_o_aviso_nao_impede_a_partida()
    {
        using var raiz = new RaizTemporaria();
        Directory.CreateDirectory(raiz.Caminho);
        File.WriteAllText(Path.Combine(raiz.Caminho, "avisos"), "um ARQUIVO no lugar da pasta de avisos");

        // Sem restauracao a recuperar nem aviso a gravar: a partida abre normalmente (o arquivo no lugar da pasta so atrapalha quem tenta gravar).
        using var partida = Abrir(raiz);

        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
        Assert.Null(partida.Servicos.GetRequiredService<IServicoDeBackup>().ObterAvisoDaRestauracao());
    }

    // ---------------------------------------------------------------- reinicio: lado do novo processo

    [Fact]
    public void O_ambiente_leva_o_id_do_processo_anterior_e_so_valores_validos_valem()
    {
        var com = OpcoesDePartida.DoAmbiente(nome => nome == EsperaDoReinicio.VariavelDoProcessoAnterior ? "4321" : null);
        var invalido = OpcoesDePartida.DoAmbiente(nome => nome == EsperaDoReinicio.VariavelDoProcessoAnterior ? "abc" : null);
        var proprio = OpcoesDePartida.DoAmbiente(nome => nome == EsperaDoReinicio.VariavelDoProcessoAnterior ? Environment.ProcessId.ToString() : null);

        Assert.Equal(4321, com.AguardarProcessoAnterior);
        Assert.Null(invalido.AguardarProcessoAnterior);
        Assert.Null(proprio.AguardarProcessoAnterior);
        Assert.Null(OpcoesDePartida.DoAmbiente(_ => null).AguardarProcessoAnterior);
    }

    [Fact]
    public void Processo_anterior_que_ja_nao_existe_nao_atrasa_a_partida()
    {
        using var raiz = new RaizTemporaria();
        var opcoes = raiz.Opcoes() with { AguardarProcessoAnterior = 2_000_000_000 };
        var relogio = System.Diagnostics.Stopwatch.StartNew();

        using var partida = Abrir(raiz, opcoes);

        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(15));
        Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
    }

    private static string LerSemTravar(string arquivo)
    {
        using var fluxo = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var leitor = new StreamReader(fluxo);
        return leitor.ReadToEnd();
    }
}
