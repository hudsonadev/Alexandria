using System.Text;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Backup;
using Microsoft.Extensions.Logging;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>O aviso da restauracao guardado fora de dados\ (E6-5): ida e volta, "fechou antes de ver", dispensar e arquivo corrompido.</summary>
public sealed class AvisoDaRestauracaoEmArquivoTests : IDisposable
{
    private readonly RaizTemporaria _raiz = new();
    private readonly PastasDoAplicativo _pastas;
    private readonly RelogioDeBackup _relogio = new();

    public AvisoDaRestauracaoEmArquivoTests()
    {
        Directory.CreateDirectory(_raiz.Caminho);
        _pastas = new PastasDoAplicativo(_raiz.Caminho);
    }

    public void Dispose() => _raiz.Dispose();

    private AvisoDaRestauracaoEmArquivo Novo(ILogger<AvisoDaRestauracaoEmArquivo>? log = null) =>
        new(_pastas.ArquivoDoAvisoDaRestauracao, _relogio, log);

    private string Arquivo => _pastas.ArquivoDoAvisoDaRestauracao;

    private static readonly Guid Id = Guid.Parse("0123456789abcdef0123456789abcdef");

    private static ResultadoDaRecuperacao Restaurado() =>
        new(DesfechoDaRecuperacao.Restaurado, Id, "ALEXANDRIA-2026-12-12-1530.alexandria-backup", new ContagensDoBackup(16, 4, 5, 6));

    private static ResultadoDaRecuperacao NaoRestaurado(Alexandria.Domain.CodigoErro codigo) =>
        new(DesfechoDaRecuperacao.NaoRestaurado, Id, "backup.alexandria-backup", null, CodigosDeErro.ErroPadrao(codigo));

    [Fact]
    public void Restaurado_ida_e_volta_com_nome_contagens_e_hora_sem_caminho()
    {
        var gravou = Novo().Gravar(Restaurado());

        Assert.True(gravou);
        var aviso = Novo().ObterAvisoDaRestauracao();
        Assert.NotNull(aviso);
        Assert.Equal(DesfechoDoAviso.Restaurado, aviso.Desfecho);
        Assert.Equal(Id, aviso.Id);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup", aviso.NomeDoBackup);
        Assert.Equal(new ContagensDoBackup(16, 4, 5, 6), aviso.Contagens);
        Assert.Equal(16, aviso.LivrosRestaurados);
        Assert.Null(aviso.Erro);
        Assert.Equal(_relogio.Agora, aviso.RegistradoEm);
        Assert.False(aviso.AnteriorPendente);
    }

    [Fact]
    public void Nao_restaurado_guarda_o_codigo_e_a_mensagem_volta_do_catalogo()
    {
        Novo().Gravar(NaoRestaurado(CodigosDeErro.Restauracao.TrocaFalhou));

        var aviso = Novo().ObterAvisoDaRestauracao()!;

        Assert.Equal(DesfechoDoAviso.NaoRestaurado, aviso.Desfecho);
        Assert.Equal(CodigosDeErro.Restauracao.TrocaFalhou, aviso.Erro!.Value.Codigo);
        Assert.Equal(CodigosDeErro.MensagemPadrao(CodigosDeErro.Restauracao.TrocaFalhou), aviso.Erro.Value.Mensagem);
        Assert.Equal(0, aviso.LivrosRestaurados);
        Assert.Null(aviso.Contagens);
    }

    [Fact]
    public void Dados_anterior_pendente_e_reconhecido_pelo_aviso()
    {
        Novo().Gravar(NaoRestaurado(CodigosDeErro.Restauracao.AnteriorPendente));

        var aviso = Novo().ObterAvisoDaRestauracao()!;

        Assert.True(aviso.AnteriorPendente);
        Assert.Equal(DesfechoDoAviso.NaoRestaurado, aviso.Desfecho);
    }

    [Fact]
    public void Fechar_o_app_sem_ver_o_aviso_continua_la_em_qualquer_numero_de_leituras_e_de_aberturas()
    {
        Novo().Gravar(Restaurado()); // a partida grava e o app e fechado sem a interface mostrar nada

        for (var abertura = 0; abertura < 3; abertura++)
        {
            var servico = Novo(); // outra "partida", outro objeto
            Assert.NotNull(servico.ObterAvisoDaRestauracao());
            Assert.NotNull(servico.ObterAvisoDaRestauracao()); // ler nao consome
        }

        Assert.True(File.Exists(Arquivo));
    }

    [Fact]
    public void Dispensar_remove_e_e_idempotente_e_sobrevive_a_nova_partida()
    {
        Novo().Gravar(Restaurado());

        Novo().DispensarAvisoDaRestauracao();
        Novo().DispensarAvisoDaRestauracao();

        Assert.Null(Novo().ObterAvisoDaRestauracao());
        Assert.False(File.Exists(Arquivo));
    }

    [Fact]
    public void Dispensar_sem_aviso_nem_pasta_nao_falha()
    {
        Novo().DispensarAvisoDaRestauracao();

        Assert.Null(Novo().ObterAvisoDaRestauracao());
        Assert.False(Directory.Exists(_pastas.Avisos));
    }

    [Theory]
    [InlineData(DesfechoDaRecuperacao.NadaAFazer)]
    [InlineData(DesfechoDaRecuperacao.OutraInstanciaViva)]
    [InlineData(DesfechoDaRecuperacao.DadosIrrecuperaveis)]
    public void Outros_desfechos_nao_gravam_e_nao_apagam_um_aviso_que_ja_estava_la(DesfechoDaRecuperacao desfecho)
    {
        Novo().Gravar(Restaurado());
        var antes = File.ReadAllBytes(Arquivo);

        var gravou = Novo().Gravar(new ResultadoDaRecuperacao(desfecho));

        Assert.False(gravou);
        Assert.Equal(antes, File.ReadAllBytes(Arquivo));
    }

    [Fact]
    public void Sem_aviso_antes_um_desfecho_sem_aviso_nao_cria_nem_a_pasta()
    {
        Assert.False(Novo().Gravar(ResultadoDaRecuperacao.NadaAFazer));

        Assert.False(Directory.Exists(_pastas.Avisos));
    }

    [Fact]
    public void Uma_nova_recuperacao_substitui_o_aviso_que_ninguem_viu()
    {
        Novo().Gravar(NaoRestaurado(CodigosDeErro.Restauracao.TrocaFalhou));

        Novo().Gravar(Restaurado());

        var aviso = Novo().ObterAvisoDaRestauracao()!;
        Assert.Equal(DesfechoDoAviso.Restaurado, aviso.Desfecho);
        Assert.Single(Directory.GetFiles(_pastas.Avisos)); // sem temporario sobrando
    }

    [Fact]
    public void O_arquivo_fica_fora_de_dados_e_o_conteudo_nao_tem_caminho_absoluto_nem_nome_de_pasta_do_usuario()
    {
        var recuperacao = new ResultadoDaRecuperacao(
            DesfechoDaRecuperacao.Restaurado, Id, "backup.alexandria-backup", new ContagensDoBackup(1, 0, 0, 0),
            Eventos: [new EventoDaRecuperacao(false, @"C:\Users\fulano\AppData\Local\ALEXANDRIA\dados")]);

        Novo().Gravar(recuperacao);

        Assert.Equal(Path.Combine(_pastas.Raiz, "avisos", "restauracao.json"), Arquivo);
        Assert.False(Arquivo.StartsWith(_pastas.Dados, StringComparison.OrdinalIgnoreCase));
        var json = File.ReadAllText(Arquivo);
        Assert.DoesNotContain(@":\", json);
        Assert.DoesNotContain("\\\\", json);
        Assert.DoesNotContain(_raiz.Caminho.Replace("\\", "\\\\"), json);
        Assert.DoesNotContain("fulano", json);
        Assert.True(json.Length < AvisoDaRestauracaoEmArquivo.LimiteDeBytes);
    }

    [Theory]
    [InlineData(@"C:\Users\fulano\Backups\x.alexandria-backup")]
    [InlineData("../x.alexandria-backup")]
    [InlineData("pasta/x.alexandria-backup")]
    public void Nome_de_backup_que_e_um_caminho_nao_e_guardado(string nome)
    {
        Novo().Gravar(new ResultadoDaRecuperacao(DesfechoDaRecuperacao.Restaurado, Id, nome, new ContagensDoBackup(1, 0, 0, 0)));

        var aviso = Novo().ObterAvisoDaRestauracao()!;

        Assert.Null(aviso.NomeDoBackup);
        Assert.DoesNotContain("fulano", File.ReadAllText(Arquivo));
    }

    [Fact]
    public void Erro_com_codigo_fora_do_padrao_vira_troca_falhou_em_vez_de_texto_livre()
    {
        var recuperacao = new ResultadoDaRecuperacao(
            DesfechoDaRecuperacao.NaoRestaurado, Id, "x.alexandria-backup",
            Erro: new Alexandria.Domain.Erro(new Alexandria.Domain.CodigoErro("erro_inventado_com_C:\\caminho"), "mensagem com C:\\Users\\fulano"));

        Novo().Gravar(recuperacao);

        var aviso = Novo().ObterAvisoDaRestauracao()!;
        Assert.Equal(CodigosDeErro.Restauracao.TrocaFalhou, aviso.Erro!.Value.Codigo);
        Assert.DoesNotContain("fulano", File.ReadAllText(Arquivo));
    }

    [Fact]
    public void Nao_restaurado_sem_erro_no_resultado_guarda_troca_falhou()
    {
        Novo().Gravar(new ResultadoDaRecuperacao(DesfechoDaRecuperacao.NaoRestaurado, Id, "x.alexandria-backup"));

        Assert.Equal(CodigosDeErro.Restauracao.TrocaFalhou, Novo().ObterAvisoDaRestauracao()!.Erro!.Value.Codigo);
    }

    // ---------------------------------------------------------------- corrompido

    public static IEnumerable<object[]> ArquivosRuins()
    {
        yield return ["{ nao e json"];
        yield return [""];
        yield return ["[1,2]"];
        yield return ["null"];
        yield return ["{}"];
        yield return ["{\"formato\":2,\"desfecho\":\"restaurado\"}"];
        yield return ["{\"formato\":1,\"desfecho\":\"talvez\",\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"];
        yield return ["{\"formato\":1,\"desfecho\":\"restaurado\",\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"]; // sem contagens
        yield return ["{\"formato\":1,\"desfecho\":\"nao-restaurado\",\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"]; // sem erro
        yield return ["{\"formato\":1,\"desfecho\":\"restaurado\",\"contagens\":{\"livros\":-1,\"marcadores\":0,\"destaques\":0,\"notas\":0},\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"];
        yield return ["{\"formato\":1,\"desfecho\":\"restaurado\",\"contagens\":{\"livros\":1,\"marcadores\":0,\"destaques\":0,\"notas\":0},\"extra\":true,\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"]; // campo desconhecido
        yield return ["{\"formato\":1,\"desfecho\":\"restaurado\",\"contagens\":{\"livros\":\"1\",\"marcadores\":0,\"destaques\":0,\"notas\":0},\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"]; // tipo errado
        yield return ["{\"formato\":1,\"desfecho\":\"nao-restaurado\",\"erro\":\"C:\\\\Windows\",\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"]; // erro nao e codigo
        yield return ["{\"formato\":1,\"desfecho\":\"nao-restaurado\",\"id\":\"nao-e-guid\",\"erro\":\"restauracao_troca_falhou\",\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"];
        yield return ["{\"formato\":1,\"desfecho\":\"nao-restaurado\",\"erro\":\"restauracao_troca_falhou\",\"registradoEm\":\"ontem\"}"];
        yield return ["{\"formato\":1,\"formato\":1,\"desfecho\":\"nao-restaurado\",\"erro\":\"restauracao_troca_falhou\",\"registradoEm\":\"2026-12-12T15:30:45.0000000Z\"}"]; // duplicado
    }

    [Theory]
    [MemberData(nameof(ArquivosRuins))]
    public void Arquivo_corrompido_e_ignorado_registrado_e_guardado_ao_lado_sem_derrubar(string conteudo)
    {
        Directory.CreateDirectory(_pastas.Avisos);
        File.WriteAllText(Arquivo, conteudo);
        var log = new LogDeTeste<AvisoDaRestauracaoEmArquivo>();

        var aviso = Novo(log).ObterAvisoDaRestauracao();

        Assert.Null(aviso);
        Assert.Contains(log.Linhas, l => l.Contains("corrompido", StringComparison.OrdinalIgnoreCase));
        Assert.False(File.Exists(Arquivo));
        Assert.Single(Directory.GetFiles(_pastas.Avisos, "restauracao.json.corrompido-*"));
        Assert.DoesNotContain(log.Linhas, l => l.Contains(_raiz.Caminho, StringComparison.OrdinalIgnoreCase));
        // e a proxima recuperacao grava normalmente
        Novo().Gravar(Restaurado());
        Assert.NotNull(Novo().ObterAvisoDaRestauracao());
    }

    [Fact]
    public void Bytes_invalidos_em_UTF8_sao_corrompido()
    {
        Directory.CreateDirectory(_pastas.Avisos);
        File.WriteAllBytes(Arquivo, [0x7B, 0xFF, 0xFE, 0x7D]);

        Assert.Null(Novo().ObterAvisoDaRestauracao());
        Assert.Single(Directory.GetFiles(_pastas.Avisos, "*.corrompido-*"));
    }

    [Fact]
    public void Arquivo_maior_que_o_limite_e_corrompido_sem_ser_lido_inteiro()
    {
        Directory.CreateDirectory(_pastas.Avisos);
        File.WriteAllText(Arquivo, "{\"formato\":1,\"lixo\":\"" + new string('x', AvisoDaRestauracaoEmArquivo.LimiteDeBytes) + "\"}");

        Assert.Null(Novo().ObterAvisoDaRestauracao());
        Assert.Single(Directory.GetFiles(_pastas.Avisos, "*.corrompido-*"));
    }

    [Fact]
    public void BOM_no_inicio_do_arquivo_e_tolerado()
    {
        Novo().Gravar(Restaurado());
        var bytes = File.ReadAllBytes(Arquivo);
        File.WriteAllBytes(Arquivo, [.. Encoding.UTF8.GetPreamble(), .. bytes]);

        Assert.NotNull(Novo().ObterAvisoDaRestauracao());
    }

    [Fact]
    public void Arquivo_preso_por_outro_processo_nao_e_tratado_como_corrompido_nem_apagado()
    {
        Novo().Gravar(Restaurado());

        using (new FileStream(Arquivo, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(Novo().ObterAvisoDaRestauracao()); // melhor esforco: passageiro
        }

        Assert.NotNull(Novo().ObterAvisoDaRestauracao()); // soltou: o aviso continua inteiro
        Assert.Empty(Directory.GetFiles(_pastas.Avisos, "*.corrompido-*"));
    }

    [Fact]
    public void Gravar_com_falha_de_disco_lanca_e_nao_deixa_temporario()
    {
        Directory.CreateDirectory(_pastas.Avisos);
        File.WriteAllText(Arquivo, "{}");
        using var preso = new FileStream(Arquivo, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.ThrowsAny<Exception>(() => Novo().Gravar(Restaurado()));

        Assert.Equal([Arquivo], Directory.GetFiles(_pastas.Avisos));
    }

    [Fact]
    public async Task Leituras_e_gravacoes_concorrentes_nunca_veem_arquivo_pela_metade()
    {
        var servico = Novo();
        servico.Gravar(Restaurado());
        using var parar = new CancellationTokenSource();
        var invalidos = 0;

        var leitor = Task.Run(() =>
        {
            while (!parar.IsCancellationRequested)
            {
                var aviso = new AvisoDaRestauracaoEmArquivo(Arquivo, _relogio).ObterAvisoDaRestauracao();
                if (aviso is null && Directory.GetFiles(_pastas.Avisos, "*.corrompido-*").Length > 0)
                {
                    Interlocked.Increment(ref invalidos);
                }
            }
        });
        for (var i = 0; i < 60; i++)
        {
            servico.Gravar(i % 2 == 0 ? Restaurado() : NaoRestaurado(CodigosDeErro.Restauracao.TrocaFalhou));
        }

        await parar.CancelAsync();
        await leitor;
        Assert.Equal(0, invalidos);
        Assert.NotNull(Novo().ObterAvisoDaRestauracao());
    }

    [Fact]
    public void Estado_ambiguo_tem_desfecho_proprio_ida_e_volta()
    {
        Novo().Gravar(NaoRestaurado(CodigosDeErro.Restauracao.EstadoAmbiguo));

        var aviso = Novo().ObterAvisoDaRestauracao()!;

        Assert.Equal(DesfechoDoAviso.Ambiguo, aviso.Desfecho);
        Assert.True(aviso.EhAmbiguo);
        Assert.Equal(CodigosDeErro.Restauracao.EstadoAmbiguo, aviso.Erro!.Value.Codigo);
        Assert.Equal(0, aviso.LivrosRestaurados);
        Assert.Null(aviso.Contagens);
    }

    [Theory]
    [InlineData("restauracao_diario_invalido")]
    [InlineData("restauracao_troca_falhou")]
    [InlineData("restauracao_area_alterada")]
    public void Outros_erros_continuam_nao_restaurado_e_nao_ambiguo(string codigo)
    {
        Novo().Gravar(NaoRestaurado(new Alexandria.Domain.CodigoErro(codigo)));

        var aviso = Novo().ObterAvisoDaRestauracao()!;

        Assert.Equal(DesfechoDoAviso.NaoRestaurado, aviso.Desfecho);
        Assert.False(aviso.EhAmbiguo);
    }

    [Fact]
    public void Desfecho_ambiguo_com_outro_erro_e_arquivo_corrompido_e_ignorado()
    {
        Novo().Gravar(NaoRestaurado(CodigosDeErro.Restauracao.TrocaFalhou));
        File.WriteAllText(Arquivo, File.ReadAllText(Arquivo).Replace("nao-restaurado", "ambiguo"));

        Assert.Null(Novo().ObterAvisoDaRestauracao());
    }
}

/// <summary>Logger de teste que guarda as linhas ja formatadas.</summary>
internal sealed class LogDeTeste<T> : ILogger<T>
{
    public List<string> Linhas { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Linhas.Add(formatter(state, exception) + (exception is null ? "" : " | " + exception.GetType().Name));
}
