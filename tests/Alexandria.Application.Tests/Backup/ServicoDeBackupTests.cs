using Alexandria.Application.Backup;
using Alexandria.Application.Backup.Guardas;
using Alexandria.Application.Configuracao;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Backup;

internal sealed class ConfiguracaoEmMemoria : IConfiguracaoLocal
{
    public ConfiguracaoLocal Atual { get; set; } = ConfiguracaoLocal.Padrao;

    public bool FalharAoGravar { get; set; }

    public bool FalharAoLer { get; set; }

    public int Gravacoes { get; private set; }

    public ConfiguracaoLocal Ler() => FalharAoLer ? throw new IOException("nao leu") : Atual;

    public void Gravar(ConfiguracaoLocal configuracao)
    {
        if (FalharAoGravar)
        {
            throw new IOException("disco cheio");
        }

        Gravacoes++;
        Atual = configuracao;
    }

    public ConfiguracaoLocal Atualizar(Func<ConfiguracaoLocal, ConfiguracaoLocal> alteracao)
    {
        var nova = alteracao(Ler());
        Gravar(nova);
        return nova;
    }
}

internal sealed class AvisosEmMemoria : IAvisosDoApp
{
    public AvisoDaRestauracao? Aviso { get; set; }

    public int Dispensados { get; private set; }

    public AvisoDaRestauracao? ObterAvisoDaRestauracao() => Aviso;

    public void DispensarAvisoDaRestauracao()
    {
        Dispensados++;
        Aviso = null;
    }
}

internal sealed class CriarBackupFalso : ICriarBackup
{
    public Func<string, IProgress<ProgressoBackup>?, CancellationToken, Task<Resultado<InfoBackup>>> Comportamento { get; set; } =
        (pasta, _, _) => Task.FromResult(Resultado<InfoBackup>.Ok(Info(pasta)));

    public int Chamadas { get; private set; }

    public Task<Resultado<InfoBackup>> ExecutarAsync(string pastaDestino, IProgress<ProgressoBackup>? progresso, CancellationToken ct)
    {
        Chamadas++;
        return Comportamento(pastaDestino, progresso, ct);
    }

    public static InfoBackup Info(string pasta, int livros = 16, bool aviso = false) =>
        new(
            Path.Combine(pasta, "ALEXANDRIA-2026-12-12-1530.alexandria-backup"), 1234, new DateTimeOffset(2026, 12, 12, 12, 30, 0, TimeSpan.FromHours(-3)), 1, "1.0.0", 1,
            new ContagensDoBackup(livros, 4, 5, 6), livros, aviso ? ["livros/ab/x.pdf"] : [], []);
}

internal sealed class InspecionarFalso : IInspecionarBackup
{
    public int Chamadas { get; private set; }

    public Task<Resultado<InfoBackup>> ExecutarAsync(string arquivoBackup, CancellationToken ct)
    {
        Chamadas++;
        return Task.FromResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(Path.GetDirectoryName(arquivoBackup)!) with { ContagensAtuais = new ContagensDoBackup(2, 0, 0, 0) }));
    }
}

internal sealed class RestaurarFalso : IRestaurarBackup
{
    public Func<string, IProgress<ProgressoDaRestauracao>?, CancellationToken, Task<Resultado<RestauracaoAgendada>>> Comportamento { get; set; } =
        (_, _, _) => Task.FromResult(Resultado<RestauracaoAgendada>.Ok(Agendada(Guid.NewGuid())));

    public Func<Guid, Task<Resultado>> AoCancelar { get; set; } = _ => Task.FromResult(Resultado.Ok());

    public List<Guid> Cancelamentos { get; } = [];

    public Task<Resultado<RestauracaoAgendada>> ExecutarAsync(string arquivoBackup, IProgress<ProgressoDaRestauracao>? progresso, CancellationToken ct) =>
        Comportamento(arquivoBackup, progresso, ct);

    public Task<Resultado> CancelarAgendadaAsync(Guid id, CancellationToken ct)
    {
        Cancelamentos.Add(id);
        return AoCancelar(id);
    }

    public static RestauracaoAgendada Agendada(Guid id) =>
        new(id, "ALEXANDRIA-2026-12-12-1530.alexandria-backup", new ContagensDoBackup(16, 4, 5, 6), new ContagensDoBackup(2, 0, 0, 0), false, [], DateTimeOffset.UtcNow);
}

public class ServicoDeBackupTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N"));
    private readonly CoordenadorDeBackup _coordenador = new();
    private readonly CriarBackupFalso _criar = new();
    private readonly InspecionarFalso _inspecionar = new();
    private readonly RestaurarFalso _restaurar = new();
    private readonly ConfiguracaoEmMemoria _config = new();
    private readonly AvisosEmMemoria _avisos = new();
    private readonly ServicoDeBackup _servico;
    private readonly string _destino;

    public ServicoDeBackupTests()
    {
        _destino = Path.Combine(_raiz, "destino");
        Directory.CreateDirectory(_destino);
        _servico = new ServicoDeBackup(_criar, _inspecionar, _restaurar, _coordenador, _config, _avisos);
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    // ---------------------------------------------------------------- backup

    [Fact]
    public async Task Backup_com_sucesso_grava_o_ultimo_backup_em_UTC_e_a_pasta_lembrada_e_volta_a_Ocioso()
    {
        var resultado = await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
        var ultimo = _servico.UltimoBackup;
        Assert.NotNull(ultimo);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 15, 30, 0, TimeSpan.Zero), ultimo.Em);
        Assert.Equal(TimeSpan.Zero, ultimo.Em.Offset);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup", ultimo.NomeDoArquivo);
        Assert.Equal(16, ultimo.Livros);
        Assert.False(ultimo.TemAviso);
        Assert.Equal(_destino, _servico.PastaLembrada);
    }

    [Fact]
    public async Task O_config_guarda_so_o_nome_do_arquivo_nunca_o_caminho_do_backup()
    {
        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup", _config.Atual.UltimoBackupNome);
        Assert.DoesNotContain(Path.DirectorySeparatorChar, _config.Atual.UltimoBackupNome!);
    }

    [Fact]
    public async Task Backup_com_aviso_marca_o_ultimo_backup_com_aviso()
    {
        _criar.Comportamento = (pasta, _, _) => Task.FromResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta, livros: 3, aviso: true)));

        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.True(_servico.UltimoBackup!.TemAviso);
        Assert.Equal(3, _servico.UltimoBackup.Livros);
    }

    [Fact]
    public async Task O_backup_nao_apaga_outros_campos_do_config()
    {
        _config.Atual = new ConfiguracaoLocal { LarguraDaJanela = 1200, AlturaDaJanela = 800, OrdenacaoDaEstante = "title", LogDeDepuracao = true };

        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal(1200, _config.Atual.LarguraDaJanela);
        Assert.Equal(800, _config.Atual.AlturaDaJanela);
        Assert.Equal("title", _config.Atual.OrdenacaoDaEstante);
        Assert.True(_config.Atual.LogDeDepuracao);
    }

    [Fact]
    public async Task Falha_do_backup_nao_grava_nada_e_libera_o_coordenador()
    {
        _criar.Comportamento = (_, _, _) => Task.FromResult(Resultado<InfoBackup>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.SemEspaco)));

        var resultado = await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.SemEspaco, resultado.Erro.Codigo);
        Assert.Equal(0, _config.Gravacoes);
        Assert.Null(_servico.UltimoBackup);
        Assert.Null(_servico.PastaLembrada);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
    }

    [Fact]
    public async Task Cancelamento_nao_grava_nada_libera_o_coordenador_e_propaga()
    {
        using var cts = new CancellationTokenSource();
        _criar.Comportamento = (_, _, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(_destino)));
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _servico.FazerBackupAsync(_destino, null, cts.Token));

        Assert.Equal(0, _config.Gravacoes);
        Assert.Null(_servico.UltimoBackup);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
    }

    [Fact]
    public async Task Excecao_no_backup_libera_o_coordenador_e_nao_grava_nada_nunca_fica_preso_bloqueado()
    {
        _criar.Comportamento = (_, _, _) => throw new InvalidOperationException("defeito");

        await Assert.ThrowsAsync<InvalidOperationException>(() => _servico.FazerBackupAsync(_destino, null, CancellationToken.None));

        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
        Assert.Null(_coordenador.RecusarEscrita(TipoDeEscrita.Estrutural));
        Assert.Equal(0, _config.Gravacoes);
        // e o proximo backup roda normalmente
        _criar.Comportamento = (pasta, _, _) => Task.FromResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta)));
        Assert.True((await _servico.FazerBackupAsync(_destino, null, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Excecao_ao_gravar_o_config_nao_transforma_o_backup_em_falha()
    {
        _config.FalharAoGravar = true;

        var resultado = await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
        Assert.Null(_servico.UltimoBackup);
    }

    [Fact]
    public async Task Durante_o_backup_o_estado_e_FazendoBackup_importar_e_recusado_e_gravar_nota_continua_permitido()
    {
        var falso = new UsosFalsos();
        var importar = new ImportarUmLivroGuardado(falso, _coordenador);
        var nota = new AtualizarNotaGuardado(falso, _coordenador);
        CodigoErro? importacao = null;
        CodigoErro? anotacao = null;
        EstadoDoBackup? estado = null;
        _criar.Comportamento = async (pasta, _, ct) =>
        {
            estado = _servico.Estado;
            importacao = (await importar.ExecutarAsync("a.pdf", ct)).Erro.Codigo;
            anotacao = (await nota.ExecutarAsync(default, Guid.NewGuid(), "texto", ct)).Erro.Codigo;
            return Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta));
        };

        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal(EstadoDoBackup.FazendoBackup, estado);
        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, importacao);
        Assert.Equal(UsosFalsos.Passou, anotacao);
        Assert.Equal(UsosFalsos.Passou, (await importar.ExecutarAsync("a.pdf", CancellationToken.None)).Erro.Codigo); // liberou ao fim
    }

    [Fact]
    public async Task Segundo_backup_ou_restauracao_durante_um_backup_recebe_ocupado_sem_chamar_nada()
    {
        Resultado<InfoBackup>? segundoBackup = null;
        Resultado<RestauracaoAgendada>? restauracao = null;
        _criar.Comportamento = async (pasta, _, ct) =>
        {
            segundoBackup = await _servico.FazerBackupAsync(_destino, null, ct);
            restauracao = await _servico.RestaurarAsync(Path.Combine(pasta, "x.alexandria-backup"), null, ct);
            return Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta));
        };

        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.Ocupado, segundoBackup!.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, restauracao!.Erro.Codigo);
        Assert.Equal(1, _criar.Chamadas);
    }

    [Fact]
    public async Task O_progresso_do_backup_chega_unificado_na_ordem_e_na_mesma_thread()
    {
        var recebidos = new List<ProgressoDaOperacao>();
        _criar.Comportamento = (pasta, progresso, _) =>
        {
            progresso!.Report(new ProgressoBackup(EtapaDoBackup.Snapshot, 0, 1, 0, 0));
            progresso.Report(new ProgressoBackup(EtapaDoBackup.Empacotando, 3, 16, 500, 1000));
            progresso.Report(new ProgressoBackup(EtapaDoBackup.Verificando, 16, 17, 1000, 1000));
            progresso.Report(new ProgressoBackup(EtapaDoBackup.Concluindo, 1, 1, 0, 0));
            return Task.FromResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta)));
        };

        await _servico.FazerBackupAsync(_destino, new ProgressoSincrono(recebidos.Add), CancellationToken.None);

        Assert.Equal(4, recebidos.Count);
        Assert.All(recebidos, p => Assert.Equal(TipoDeOperacaoDeBackup.Backup, p.Tipo));
        Assert.Equal([EtapaDaOperacao.Snapshot, EtapaDaOperacao.Empacotando, EtapaDaOperacao.Verificando, EtapaDaOperacao.Concluindo], recebidos.Select(p => p.Etapa));
        Assert.Equal([1, 2, 3, 4], recebidos.Select(p => p.NumeroDaEtapa));
        Assert.Equal(0.5, recebidos[1].FracaoDaEtapa);
        Assert.Equal(3, recebidos[1].Atual);
        Assert.Equal(16, recebidos[1].Total);
        Assert.Equal(500, recebidos[1].BytesProcessados);
        Assert.Equal(1000, recebidos[1].BytesTotais);
    }

    // ---------------------------------------------------------------- restauracao

    [Fact]
    public async Task Restauracao_agendada_leva_a_AguardandoReinicio_guarda_o_que_a_tela_precisa_e_bloqueia_tudo_o_que_grava()
    {
        var id = Guid.NewGuid();
        _restaurar.Comportamento = (_, _, _) => Task.FromResult(Resultado<RestauracaoAgendada>.Ok(RestaurarFalso.Agendada(id)));

        var resultado = await _servico.RestaurarAsync(Path.Combine(_destino, "x.alexandria-backup"), null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, _servico.Estado);
        Assert.Equal(id, _coordenador.RestauracaoAgendada);
        Assert.Equal(id, _servico.RestauracaoAgendadaAtual!.Id);
        var falso = new UsosFalsos();
        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, (await new SalvarPosicaoGuardado(falso, _coordenador).ExecutarAsync(default, default, CancellationToken.None)).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, (await _servico.FazerBackupAsync(_destino, null, CancellationToken.None)).Erro.Codigo);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, (await _servico.RestaurarAsync("outro.alexandria-backup", null, CancellationToken.None)).Erro.Codigo);
        Assert.Equal(0, _config.Gravacoes); // restaurar nao toca no "ultimo backup"
    }

    [Fact]
    public async Task Cancelar_a_restauracao_agendada_volta_ao_normal_e_chama_o_cancelamento_com_o_id()
    {
        var id = Guid.NewGuid();
        _restaurar.Comportamento = (_, _, _) => Task.FromResult(Resultado<RestauracaoAgendada>.Ok(RestaurarFalso.Agendada(id)));
        await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);

        var cancelada = await _servico.CancelarRestauracaoAgendadaAsync(id, CancellationToken.None);

        Assert.True(cancelada.Sucesso);
        Assert.Equal([id], _restaurar.Cancelamentos);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
        Assert.Null(_servico.RestauracaoAgendadaAtual);
        Assert.Null(_coordenador.RecusarEscrita(TipoDeEscrita.Conteudo));
        Assert.True((await _servico.FazerBackupAsync(_destino, null, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Falha_ao_cancelar_a_agendada_mantem_o_estado_para_a_pessoa_tentar_de_novo()
    {
        var id = Guid.NewGuid();
        _restaurar.Comportamento = (_, _, _) => Task.FromResult(Resultado<RestauracaoAgendada>.Ok(RestaurarFalso.Agendada(id)));
        _restaurar.AoCancelar = _ => Task.FromResult(Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.FalhaNaArea)));
        await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);

        var cancelada = await _servico.CancelarRestauracaoAgendadaAsync(id, CancellationToken.None);

        Assert.True(cancelada.Falhou);
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, _servico.Estado);
        Assert.Equal(id, _servico.RestauracaoAgendadaAtual!.Id);
    }

    [Fact]
    public async Task Cancelar_agendada_com_id_diferente_nao_solta_a_restauracao_de_verdade()
    {
        var id = Guid.NewGuid();
        _restaurar.Comportamento = (_, _, _) => Task.FromResult(Resultado<RestauracaoAgendada>.Ok(RestaurarFalso.Agendada(id)));
        await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);

        var resultado = await _servico.CancelarRestauracaoAgendadaAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.True(resultado.Sucesso); // idempotente: nao havia o que desistir com aquele id
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, _servico.Estado);
    }

    [Fact]
    public async Task Cancelar_agendada_sem_nada_agendado_e_idempotente()
    {
        var resultado = await _servico.CancelarRestauracaoAgendadaAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
    }

    [Fact]
    public async Task Cancelar_agendada_durante_um_backup_e_recusado_sem_chamar_o_cancelamento()
    {
        Resultado? durante = null;
        _criar.Comportamento = async (pasta, _, ct) =>
        {
            durante = await _servico.CancelarRestauracaoAgendadaAsync(Guid.NewGuid(), ct);
            return Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta));
        };

        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.Ocupado, durante!.Erro.Codigo);
        Assert.Empty(_restaurar.Cancelamentos);
    }

    [Fact]
    public async Task Falha_cancelamento_e_excecao_na_restauracao_voltam_a_Ocioso()
    {
        _restaurar.Comportamento = (_, _, _) => Task.FromResult(Resultado<RestauracaoAgendada>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.PacoteCorrompido)));
        var falha = await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);
        Assert.Equal(CodigosDeErro.Restauracao.PacoteCorrompido, falha.Erro.Codigo);
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);

        using var cts = new CancellationTokenSource();
        _restaurar.Comportamento = (_, _, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Resultado<RestauracaoAgendada>.Ok(RestaurarFalso.Agendada(Guid.NewGuid())));
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _servico.RestaurarAsync("x.alexandria-backup", null, cts.Token));
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);

        _restaurar.Comportamento = (_, _, _) => throw new InvalidOperationException("defeito");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None));
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
        Assert.Null(_servico.RestauracaoAgendadaAtual);
        Assert.Null(_coordenador.RecusarEscrita(TipoDeEscrita.Estrutural));
    }

    [Fact]
    public async Task Durante_o_preparo_importar_e_recusado_e_o_progresso_chega_com_o_tipo_de_restauracao()
    {
        var recebidos = new List<ProgressoDaOperacao>();
        CodigoErro? importacao = null;
        _restaurar.Comportamento = async (_, progresso, ct) =>
        {
            progresso!.Report(new ProgressoDaRestauracao(EtapaDaRestauracao.Inspecionando, 0, 1, 0, 0));
            progresso.Report(new ProgressoDaRestauracao(EtapaDaRestauracao.Extraindo, 2, 4, 50, 100));
            progresso.Report(new ProgressoDaRestauracao(EtapaDaRestauracao.Conferindo, 1, 1, 0, 0));
            importacao = (await new ImportarUmLivroGuardado(new UsosFalsos(), _coordenador).ExecutarAsync("a.pdf", ct)).Erro.Codigo;
            return Resultado<RestauracaoAgendada>.Ok(RestaurarFalso.Agendada(Guid.NewGuid()));
        };

        await _servico.RestaurarAsync("x.alexandria-backup", new ProgressoSincrono(recebidos.Add), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, importacao);
        Assert.All(recebidos, p => Assert.Equal(TipoDeOperacaoDeBackup.Restauracao, p.Tipo));
        Assert.Equal([EtapaDaOperacao.Inspecionando, EtapaDaOperacao.Extraindo, EtapaDaOperacao.Conferindo], recebidos.Select(p => p.Etapa));
        Assert.Equal([1, 3, 4], recebidos.Select(p => p.NumeroDaEtapa));
        Assert.Equal(0.5, recebidos[1].FracaoDaEtapa);
    }

    [Fact]
    public async Task Gravar_posicao_continua_permitido_durante_o_preparo_mas_nao_depois_de_agendada()
    {
        var falso = new UsosFalsos();
        var salvar = new SalvarPosicaoGuardado(falso, _coordenador);
        CodigoErro? durante = null;
        _restaurar.Comportamento = async (_, _, ct) =>
        {
            durante = (await salvar.ExecutarAsync(default, default, ct)).Erro.Codigo;
            return Resultado<RestauracaoAgendada>.Ok(RestaurarFalso.Agendada(Guid.NewGuid()));
        };

        await _servico.RestaurarAsync("x.alexandria-backup", null, CancellationToken.None);

        Assert.Equal(UsosFalsos.Passou, durante);
        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, (await salvar.ExecutarAsync(default, default, CancellationToken.None)).Erro.Codigo);
    }

    // ---------------------------------------------------------------- inspecao, pasta lembrada, aviso

    [Fact]
    public async Task Inspecionar_delega_e_vale_em_qualquer_estado_inclusive_durante_um_backup()
    {
        Resultado<InfoBackup>? durante = null;
        _criar.Comportamento = async (pasta, _, ct) =>
        {
            durante = await _servico.InspecionarAsync(Path.Combine(pasta, "x.alexandria-backup"), ct);
            return Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta));
        };

        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.True(durante!.Sucesso);
        Assert.Equal(new ContagensDoBackup(2, 0, 0, 0), durante.Valor.ContagensAtuais);
        Assert.Equal(1, _inspecionar.Chamadas);
    }

    [Fact]
    public void Sem_backup_antes_nao_ha_ultimo_backup_nem_pasta_lembrada()
    {
        Assert.Null(_servico.UltimoBackup);
        Assert.Null(_servico.PastaLembrada);
    }

    [Fact]
    public void Pasta_lembrada_que_existe_e_devolvida()
    {
        _config.Atual = new ConfiguracaoLocal { PastaDeBackup = _destino };

        Assert.Equal(_destino, _servico.PastaLembrada);
    }

    [Fact]
    public void Pasta_lembrada_que_sumiu_nao_e_erro_devolve_null_e_nao_altera_o_config()
    {
        var sumida = Path.Combine(_raiz, "pasta-que-sumiu");
        _config.Atual = new ConfiguracaoLocal { PastaDeBackup = sumida };

        Assert.Null(_servico.PastaLembrada);
        Assert.Equal(sumida, _config.Atual.PastaDeBackup);
        Assert.Equal(0, _config.Gravacoes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("relativo\\sem\\raiz")]
    [InlineData("Z:\\unidade\\que\\nao\\existe\\nunca")]
    [InlineData("C:\\pasta\0invalida")]
    public void Pasta_lembrada_invalida_ou_inalcancavel_vira_null_sem_excecao(string pasta)
    {
        _config.Atual = new ConfiguracaoLocal { PastaDeBackup = pasta };

        Assert.Null(_servico.PastaLembrada);
    }

    [Fact]
    public void Pasta_lembrada_que_virou_arquivo_nao_serve()
    {
        var arquivo = Path.Combine(_raiz, "arquivo.txt");
        File.WriteAllText(arquivo, "x");
        _config.Atual = new ConfiguracaoLocal { PastaDeBackup = arquivo };

        Assert.Null(_servico.PastaLembrada);
    }

    [Fact]
    public void Config_ilegivel_nao_derruba_as_propriedades()
    {
        _config.FalharAoLer = true;

        Assert.Null(_servico.UltimoBackup);
        Assert.Null(_servico.PastaLembrada);
    }

    [Fact]
    public void Ultimo_backup_sem_nome_ou_sem_data_nao_conta()
    {
        _config.Atual = new ConfiguracaoLocal { UltimoBackupEm = DateTimeOffset.UtcNow, UltimoBackupLivros = 3 };
        Assert.Null(_servico.UltimoBackup);

        _config.Atual = new ConfiguracaoLocal { UltimoBackupNome = "x.alexandria-backup" };
        Assert.Null(_servico.UltimoBackup);
    }

    [Fact]
    public void O_aviso_da_restauracao_vem_do_servico_de_avisos_e_so_some_quando_dispensado()
    {
        var aviso = new AvisoDaRestauracao(DesfechoDoAviso.Restaurado, Guid.NewGuid(), "x.alexandria-backup", new ContagensDoBackup(16, 1, 2, 3), null, DateTimeOffset.UtcNow);
        _avisos.Aviso = aviso;

        Assert.Same(aviso, _servico.ObterAvisoDaRestauracao());
        Assert.Same(aviso, _servico.ObterAvisoDaRestauracao()); // ler nao consome
        Assert.Equal(16, aviso.LivrosRestaurados);

        _servico.DispensarAvisoDaRestauracao();

        Assert.Null(_servico.ObterAvisoDaRestauracao());
        Assert.Equal(1, _avisos.Dispensados);
    }

    [Fact]
    public void O_evento_de_estado_do_servico_e_o_do_coordenador()
    {
        var recebidos = new List<EstadoDoBackup>();
        _servico.EstadoMudou += (_, m) => recebidos.Add(m.Atual);

        _coordenador.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor.Concluir();

        Assert.Equal([EstadoDoBackup.FazendoBackup, EstadoDoBackup.Ocioso], recebidos);
    }

    [Fact]
    public async Task Argumentos_invalidos_sao_defeito()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _servico.FazerBackupAsync(" ", null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => _servico.RestaurarAsync("", null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => _servico.InspecionarAsync(" ", CancellationToken.None));
        Assert.Throws<ArgumentNullException>(() => new ServicoDeBackup(null!, _inspecionar, _restaurar, _coordenador, _config, _avisos));
        Assert.Equal(EstadoDoBackup.Ocioso, _servico.Estado);
    }

    private sealed class ProgressoSincrono(Action<ProgressoDaOperacao> acao) : IProgress<ProgressoDaOperacao>
    {
        public void Report(ProgressoDaOperacao valor) => acao(valor);
    }
}
