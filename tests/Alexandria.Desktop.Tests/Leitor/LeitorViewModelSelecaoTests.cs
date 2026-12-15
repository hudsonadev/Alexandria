using System.ComponentModel;
using Alexandria.Desktop.Leitor;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Leitor;

/// <summary>Selecao no LeitorViewModel (E4-1): estado observavel, zerar ao sair, LimparSelecaoCommand. Sem persistencia.</summary>
public sealed class LeitorViewModelSelecaoTests
{
    private readonly Registro _registro = new();
    private readonly RelogioManual _relogio = new();
    private readonly SalvarEmMemoria _salvar;
    private readonly MarcadoresEmMemoria _marcadores;
    private readonly AbrirEmMemoria _abrir;
    private readonly ShellFalso _shell;
    private readonly ViewerFalso _viewer;
    private readonly LeitorViewModel _vm;

    public LeitorViewModelSelecaoTests()
    {
        _salvar = new SalvarEmMemoria(_registro);
        _marcadores = new MarcadoresEmMemoria(_registro);
        _abrir = new AbrirEmMemoria(_salvar, _marcadores);
        _shell = new ShellFalso(_registro);
        _viewer = new ViewerFalso(_registro);
        _vm = new LeitorViewModel(_abrir, _salvar, _marcadores, _marcadores, new JanelaFalsa(_registro, _viewer), _shell, _relogio, NullLoggerFactory.Instance);
    }

    private static PaginaSelecionada Pagina(int n, string citacao = "texto") =>
        new(n, [new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25)], citacao);

    private static SelecaoDoLeitor Com(params PaginaSelecionada[] paginas) => new(true, paginas, false);

    private async Task AbrirAsync()
    {
        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public void Comeca_sem_selecao_e_o_comando_de_limpar_nao_vale()
    {
        Assert.Equal(SelecaoDoLeitor.Vazia, _vm.SelecaoAtual);
        Assert.False(_vm.TemSelecao);
        Assert.False(_vm.Incompleta);
        Assert.False(_vm.PodeGravarSelecao);
        Assert.Equal(string.Empty, _vm.Citacao);
        Assert.Empty(_vm.Paginas);
        Assert.False(_vm.LimparSelecaoCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_selecao_do_viewer_vira_propriedades_observaveis_e_notifica_cada_uma()
    {
        await AbrirAsync();
        var mudou = new List<string?>();
        ((INotifyPropertyChanged)_vm).PropertyChanged += (_, e) => mudou.Add(e.PropertyName);
        var podeLimpar = 0;
        _vm.LimparSelecaoCommand.CanExecuteChanged += (_, _) => podeLimpar++;

        _viewer.Selecionou(Com(Pagina(3, "fim"), Pagina(4, "comeco")));

        Assert.True(_vm.TemSelecao);
        Assert.False(_vm.Incompleta);
        Assert.True(_vm.PodeGravarSelecao);
        Assert.Equal("fim comeco", _vm.Citacao);
        Assert.Equal([3, 4], _vm.Paginas.Select(p => p.Pagina));
        Assert.Contains(nameof(LeitorViewModel.SelecaoAtual), mudou);
        Assert.Contains(nameof(LeitorViewModel.TemSelecao), mudou);
        Assert.Contains(nameof(LeitorViewModel.Incompleta), mudou);
        Assert.Contains(nameof(LeitorViewModel.Citacao), mudou);
        Assert.Contains(nameof(LeitorViewModel.Paginas), mudou);
        Assert.Contains(nameof(LeitorViewModel.PodeGravarSelecao), mudou);
        Assert.True(podeLimpar > 0);
        Assert.True(_vm.LimparSelecaoCommand.CanExecute(null));
    }

    [Fact]
    public async Task Selecao_incompleta_e_exposta_mas_nao_pode_ser_gravada()
    {
        await AbrirAsync();

        _viewer.Selecionou(new SelecaoDoLeitor(true, [Pagina(3), Pagina(11)], Incompleta: true));

        Assert.True(_vm.TemSelecao);
        Assert.True(_vm.Incompleta);
        Assert.False(_vm.PodeGravarSelecao);
    }

    [Fact]
    public async Task Selecao_vazia_do_viewer_zera_o_estado()
    {
        await AbrirAsync();
        _viewer.Selecionou(Com(Pagina(1)));

        _viewer.Selecionou(SelecaoDoLeitor.Vazia);

        Assert.False(_vm.TemSelecao);
        Assert.Equal(string.Empty, _vm.Citacao);
        Assert.False(_vm.LimparSelecaoCommand.CanExecute(null));
    }

    [Fact]
    public async Task Limpar_zera_na_hora_e_manda_o_comando_ao_viewer()
    {
        await AbrirAsync();
        _viewer.Selecionou(Com(Pagina(1)));

        await _vm.LimparSelecaoCommand.ExecuteAsync(null);

        Assert.False(_vm.TemSelecao);
        Assert.Equal(1, _viewer.SelecoesLimpas);
    }

    [Fact]
    public async Task Voltar_zera_a_selecao_e_descarta_o_que_o_viewer_ainda_mandar()
    {
        await AbrirAsync();
        _viewer.Selecionou(Com(Pagina(1)));

        await _vm.VoltarAsync();
        _viewer.Selecionou(Com(Pagina(2)));

        Assert.False(_vm.TemSelecao);
        Assert.Equal(EstadoDoLeitor.Ocioso, _vm.Estado);
    }

    [Fact]
    public async Task Abrir_outro_livro_zera_a_selecao_do_anterior()
    {
        await AbrirAsync();
        _viewer.Selecionou(Com(Pagina(1)));
        var outro = _abrir.Semear();

        await _vm.AbrirAsync(outro.Id);

        Assert.False(_vm.TemSelecao);
        Assert.Equal(EstadoDoLeitor.Lendo, _vm.Estado);
    }

    [Fact]
    public async Task Encerrar_e_a_queda_do_viewer_zeram_a_selecao()
    {
        await AbrirAsync();
        _viewer.Selecionou(Com(Pagina(1)));
        _viewer.Cair();
        Assert.False(_vm.TemSelecao);
        Assert.Equal(EstadoDoLeitor.Erro, _vm.Estado);

        var livro = _abrir.Semear();
        await _vm.AbrirAsync(livro.Id);
        _viewer.Selecionou(Com(Pagina(2)));
        await _vm.EncerrarAsync();
        Assert.False(_vm.TemSelecao);
    }

    [Fact]
    public async Task Selecao_que_chega_antes_de_abrir_ou_com_o_leitor_ocioso_e_descartada()
    {
        _viewer.Selecionou(Com(Pagina(1)));
        Assert.False(_vm.TemSelecao);

        await AbrirAsync();
        await _vm.EncerrarAsync();
        _viewer.Selecionou(Com(Pagina(1)));
        Assert.False(_vm.TemSelecao);
    }

    [Fact]
    public async Task O_viewer_e_solto_ao_fim_sem_assinatura_de_selecao_pendurada()
    {
        await AbrirAsync();
        Assert.True(_viewer.AssinantesDeEventos > 0);

        await _vm.DisposeAsync();

        Assert.Equal(0, _viewer.AssinantesDeEventos);
    }

    [Fact]
    public async Task Nada_e_gravado_pela_selecao_so_a_posicao_de_leitura()
    {
        await AbrirAsync();
        var antes = _salvar.Chamadas.Count;

        _viewer.Selecionou(Com(Pagina(1)));
        await _vm.LimparSelecaoCommand.ExecuteAsync(null);

        Assert.Equal(antes, _salvar.Chamadas.Count);
    }
}
