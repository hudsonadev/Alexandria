using Alexandria.Application.Capas;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>Pedido para a tela abrir o menu da pagina no ponto indicado (pixels da pagina web do viewer = DIPs, relativos ao canto da area do viewer).</summary>
public sealed record PedidoDeMenuDaPagina(int Pagina, double X, double Y, bool PaginaJaEhACapa);

/// <summary>
/// "Usar esta pagina como capa" no Leitor (1.1.0, CAPA-DO-LIVRO 5): o menu da pagina, o aviso depois da escolha e a ligacao com a Estante. O viewer so avisa (<c>menuDaPagina</c>);
/// quem decide, grava e mostra e este ViewModel e a tela. Sem acao no aviso: voltar a pagina 1 e em Editar informacoes.
/// </summary>
public sealed partial class LeitorViewModel
{
    /// <summary>Texto exato do item do menu (CAPA-DO-LIVRO 5.1).</summary>
    public const string TextoDoItemUsarComoCapa = "Usar esta página como capa";

    /// <summary>Texto exato do item quando a pagina ja e a capa: desabilitado, tinta3 (CAPA-DO-LIVRO 5.1).</summary>
    public const string TextoDoItemJaEhACapa = "Esta página é a capa";

    /// <summary>Segunda linha do aviso, sem acao (CAPA-DO-LIVRO 5.2).</summary>
    public const string TextoDaOrientacaoDoAvisoDaCapa = "Para voltar à página 1: Editar informações, na Estante.";

    /// <summary>Falha ao gravar a capa: a frase do app inteiro para falhas que nada alteram (o desenho nao traz texto proprio; ver relatorio).</summary>
    public const string TextoDaFalhaDaCapa = "Não deu para salvar. Nada foi alterado. Tente de novo.";

    /// <summary>Tempo que o aviso fica na tela (CAPA-DO-LIVRO 5.2).</summary>
    public static readonly TimeSpan TempoDoAvisoDaCapa = TimeSpan.FromSeconds(6);

    private ITimer? _temporizadorDoAvisoDaCapa;
    private int _geracaoDoAvisoDaCapa;
    private int _geracaoDoMenuDaCapa;
    private int _paginaDoMenu;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AvisoDaCapaVisivel))]
    private string? _textoDoAvisoDaCapa;

    [ObservableProperty]
    private string? _orientacaoDoAvisoDaCapa;

    [ObservableProperty]
    private bool _avisoDaCapaEhErro;

    [ObservableProperty]
    private bool _paginaDoMenuJaEhACapa;

    /// <summary>O aviso depois de escolher a capa esta na tela (role=status; a tela anuncia como leitura educada).</summary>
    public bool AvisoDaCapaVisivel => TextoDoAvisoDaCapa is not null;

    /// <summary>Texto do item do menu da pagina conforme a pagina do menu ja ser ou nao a capa.</summary>
    public string TextoDoItemDoMenuDaCapa => PaginaDoMenuJaEhACapa ? TextoDoItemJaEhACapa : TextoDoItemUsarComoCapa;

    /// <summary>A tela deve abrir o menu da pagina neste ponto. Chega na thread da interface.</summary>
    public event EventHandler<PedidoDeMenuDaPagina>? MenuDaPaginaSolicitado;

    /// <summary>Escolhe a pagina do menu como capa do livro aberto. Sem efeito se a pagina ja e a capa.</summary>
    [RelayCommand]
    public async Task UsarPaginaComoCapaAsync()
    {
        var pagina = _paginaDoMenu;
        if (pagina < 1 || PaginaDoMenuJaEhACapa || LivroAtual is not { } id || _colaboradores.DefinirCapa is not { } definir)
        {
            return;
        }

        FecharOAvisoDaCapa();
        try
        {
            var resultado = await definir.EscolherPaginaAsync(id, pagina, CancellationToken.None).ConfigureAwait(true);
            if (LivroAtual != id)
            {
                return; // a pessoa ja saiu deste livro
            }

            if (resultado.Falhou)
            {
                _log.LogWarning("Leitor: nao deu para gravar a capa ({Codigo}).", resultado.Erro.Codigo);
                MostrarOAvisoDaCapa(TextoDaFalhaDaCapa, null, ehErro: true);
                return;
            }

            // A pagina 1 volta como "Primeira": o aviso diz a pagina que a pessoa escolheu.
            MostrarOAvisoDaCapa($"A página {pagina} agora é a capa deste livro.", TextoDaOrientacaoDoAvisoDaCapa, ehErro: false);
            _colaboradores.Estante?.AoMudarACapa(id);
        }
        catch (OperationCanceledException)
        {
            // nada a fazer
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Leitor: falha inesperada ao gravar a capa.");
            MostrarOAvisoDaCapa(TextoDaFalhaDaCapa, null, ehErro: true);
        }
    }

    /// <summary>Fecha o aviso agora (Esc com o aviso na tela, ou o livro mudou).</summary>
    [RelayCommand]
    public void FecharOAvisoDaCapa()
    {
        _geracaoDoAvisoDaCapa++;
        _temporizadorDoAvisoDaCapa?.Dispose();
        _temporizadorDoAvisoDaCapa = null;
        TextoDoAvisoDaCapa = null;
        OrientacaoDoAvisoDaCapa = null;
        AvisoDaCapaEhErro = false;
    }

    partial void OnPaginaDoMenuJaEhACapaChanged(bool value) => OnPropertyChanged(nameof(TextoDoItemDoMenuDaCapa));

    private void AoPedirMenuDaPagina(MenuDaPaginaPedido pedido)
    {
        if (Estado != EstadoDoLeitor.Lendo || LivroAtual is not { } id)
        {
            return;
        }

        _ = AbrirOMenuDaPaginaAsync(id, pedido);
    }

    private async Task AbrirOMenuDaPaginaAsync(LivroId id, MenuDaPaginaPedido pedido)
    {
        var geracao = ++_geracaoDoMenuDaCapa;
        var jaEhACapa = false;
        if (_colaboradores.ObterCapa is { } obter)
        {
            try
            {
                var capa = await obter.ExecutarAsync(id, CancellationToken.None).ConfigureAwait(true);
                jaEhACapa = capa is { Falhou: false } && capa.Valor.PaginaDaCapa == pedido.Pagina && !capa.Valor.PaginaEscolhidaAusente;
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Leitor: nao deu para ler a capa antes de abrir o menu da pagina.");
            }
        }

        if (geracao != _geracaoDoMenuDaCapa || Estado != EstadoDoLeitor.Lendo || LivroAtual != id)
        {
            return; // outro pedido mais novo, ou a pessoa saiu do livro
        }

        _paginaDoMenu = pedido.Pagina;
        PaginaDoMenuJaEhACapa = jaEhACapa;
        MenuDaPaginaSolicitado?.Invoke(this, new PedidoDeMenuDaPagina(pedido.Pagina, pedido.X, pedido.Y, jaEhACapa));
    }

    private void MostrarOAvisoDaCapa(string texto, string? orientacao, bool ehErro)
    {
        FecharOAvisoDaCapa();
        AvisoDaCapaEhErro = ehErro;
        OrientacaoDoAvisoDaCapa = orientacao;
        TextoDoAvisoDaCapa = texto;
        var geracao = _geracaoDoAvisoDaCapa;
        _temporizadorDoAvisoDaCapa = _tempo.CreateTimer(
            _ => NaUi(() =>
            {
                if (geracao == _geracaoDoAvisoDaCapa)
                {
                    FecharOAvisoDaCapa();
                }
            }),
            null,
            TempoDoAvisoDaCapa,
            Timeout.InfiniteTimeSpan);
    }

    private void LimparACapa()
    {
        _geracaoDoMenuDaCapa++;
        _paginaDoMenu = 0;
        PaginaDoMenuJaEhACapa = false;
        FecharOAvisoDaCapa();
    }
}
