using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Backup;

/// <summary>
/// E6-5, decisoes do gestor: UM estado observavel de "operacao em andamento" com o texto do motivo; durante o backup so as escritas estruturais
/// (importar, remover, editar, restaurar) ficam bloqueadas; a fachada nunca anuncia "restaurado" antes do reinicio (so a restauracao AGENDADA).
/// </summary>
public class OperacaoEmAndamentoNaFachadaTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N"));
    private readonly CoordenadorDeBackup _coordenador = new();
    private readonly CriarBackupFalso _criar = new();
    private readonly RestaurarFalso _restaurar = new();
    private readonly AvisosEmMemoria _avisos = new();
    private readonly ServicoDeBackup _servico;
    private readonly string _destino;

    public OperacaoEmAndamentoNaFachadaTests()
    {
        _destino = Path.Combine(_raiz, "destino");
        Directory.CreateDirectory(_destino);
        _servico = new ServicoDeBackup(_criar, new InspecionarFalso(), _restaurar, _coordenador, new ConfiguracaoEmMemoria(), _avisos);
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    [Fact]
    public void Ocioso_nao_ha_operacao_nem_motivo()
    {
        Assert.False(_servico.OperacaoEmAndamento);
        Assert.Null(_servico.MotivoDoBloqueio);
    }

    [Fact]
    public async Task Durante_o_backup_ha_operacao_motivo_em_portugues_e_so_o_estrutural_e_recusado()
    {
        var liberar = new TaskCompletionSource<Resultado<InfoBackup>>();
        var iniciou = new TaskCompletionSource();
        _criar.Comportamento = (_, _, _) =>
        {
            iniciou.SetResult();
            return liberar.Task;
        };

        var backup = _servico.FazerBackupAsync(_destino, null, CancellationToken.None);
        await iniciou.Task;

        Assert.Equal(EstadoDoBackup.FazendoBackup, _servico.Estado);
        Assert.True(_servico.OperacaoEmAndamento);
        Assert.NotNull(_servico.MotivoDoBloqueio);
        Assert.Contains("backup", _servico.MotivoDoBloqueio, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".", _servico.MotivoDoBloqueio);
        Assert.DoesNotContain(@":\", _servico.MotivoDoBloqueio);
        // ler/anotar/marcar/destacar continuam livres; importar, remover, editar e restaurar nao
        Assert.Null(_coordenador.RecusarEscrita(TipoDeEscrita.Conteudo));
        Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, _coordenador.RecusarEscrita(TipoDeEscrita.Estrutural)!.Value.Codigo);
        var restauracao = await _servico.RestaurarAsync(Path.Combine(_raiz, "x.alexandria-backup"), null, CancellationToken.None);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, restauracao.Erro.Codigo);

        liberar.SetResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(_destino)));
        Assert.True((await backup).Sucesso);
        Assert.False(_servico.OperacaoEmAndamento);
        Assert.Null(_servico.MotivoDoBloqueio);
    }

    [Fact]
    public async Task Restauracao_agendada_continua_em_andamento_e_nao_e_anunciada_como_restaurada()
    {
        var agendada = await _servico.RestaurarAsync(Path.Combine(_raiz, "x.alexandria-backup"), null, CancellationToken.None);

        Assert.True(agendada.Sucesso);
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, _servico.Estado);
        Assert.True(_servico.OperacaoEmAndamento);
        Assert.Contains("agendada", _servico.MotivoDoBloqueio, StringComparison.OrdinalIgnoreCase);
        Assert.Null(_servico.ObterAvisoDaRestauracao()); // o "Restaurado: N livros" so existe depois da troca, na partida seguinte
        Assert.Null(_servico.UltimoBackup);
    }

    [Fact]
    public async Task Pasta_lembrada_so_depois_de_um_backup_que_deu_certo()
    {
        _criar.Comportamento = (_, _, _) => Task.FromResult(Resultado<InfoBackup>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.DestinoInvalido)));
        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);
        Assert.Null(_servico.PastaLembrada);

        _criar.Comportamento = (pasta, _, _) => Task.FromResult(Resultado<InfoBackup>.Ok(CriarBackupFalso.Info(pasta)));
        await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal(_destino, _servico.PastaLembrada);
    }

    [Fact]
    public async Task O_detalhe_tipado_do_erro_do_backup_chega_inteiro_a_interface()
    {
        var detalhe = new DetalheDoErro(SubcausaDoErro.EspacoInsuficienteNoDestino, 5_000, 1_000);
        _criar.Comportamento = (_, _, _) => Task.FromResult(Resultado<InfoBackup>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Backup.SemEspaco, detalhe)));

        var r = await _servico.FazerBackupAsync(_destino, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Backup.SemEspaco, r.Erro.Codigo);
        Assert.Equal(detalhe, r.Erro.ObterDetalhe());
        Assert.Null(_servico.UltimoBackup);
    }
}
