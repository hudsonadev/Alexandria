using Alexandria.Application.Capas;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Alexandria.Desktop.Estante.Dialogos;

/// <summary>As tres opcoes da secao "Capa" de Editar informacoes (CAPA-DO-LIVRO 4.3).</summary>
public enum OpcaoDeCapaNaEdicao
{
    Primeira,
    Pagina,
    Desenhada,
}

/// <summary>O que a capa desenhada precisa para aparecer (a miniatura da opcao "Capa desenhada" usa o mesmo modelo da grade): paleta, titulo e autor, sem progresso.</summary>
public sealed record DadosDaCapaDesenhada(PaletaDeCapa Paleta, string TituloDaCapa, string AutorDaCapa)
{
    public int PercentualLido => 0;
}

/// <summary>
/// A secao "Capa" de Editar informacoes: tres opcoes (Pagina 1, Pagina N so quando a capa salva e outra pagina, Capa desenhada) e a miniatura que acompanha a opcao marcada
/// na hora. Salvar aplica (<see cref="SalvarAsync"/>); Cancelar nao muda nada (nada e gravado antes do Salvar).
/// </summary>
public sealed partial class CapaNaEdicaoViewModel : ObservableObject, IDisposable
{
    public const string Rotulo = "Capa";

    public const string TextoDaPagina1 = "Página 1";

    public const string DicaDaPaginaEscolhida = "escolhida no Leitor";

    public const string TextoDaCapaDesenhada = "Capa desenhada";

    public const string DicaDaCapaDesenhada = "título e autor";

    public const string TextoDeAjuda = "Outra página: abra o livro, clique com o botão direito na página e escolha “Usar esta página como capa”.";

    private readonly LivroId _id;
    private readonly IDefinirCapaDoLivro _definir;
    private readonly IMiniaturasDaEdicao? _miniaturas;
    private readonly CancellationTokenSource _encerramento = new();
    private OpcaoDeCapaNaEdicao _inicial;
    private int _versaoDaMiniatura;

    [ObservableProperty]
    private OpcaoDeCapaNaEdicao _opcao;

    public CapaNaEdicaoViewModel(LivroId id, CapaDoLivro salva, DadosDaCapaDesenhada desenhada, IDefinirCapaDoLivro definir, IMiniaturasDaEdicao? miniaturas)
    {
        _id = id;
        Desenhada = desenhada ?? throw new ArgumentNullException(nameof(desenhada));
        _definir = definir ?? throw new ArgumentNullException(nameof(definir));
        _miniaturas = miniaturas;

        // "Pagina N" so existe quando a capa salva e uma pagina diferente da 1 e ela ainda existe no PDF (senao a Estante mostra a pagina 1 e a escolha segue guardada).
        if (salva.Escolha is { Modo: ModoDaCapa.Pagina, Pagina: { } pagina } && pagina > 1 && !salva.PaginaEscolhidaAusente)
        {
            PaginaEscolhida = pagina;
            _inicial = OpcaoDeCapaNaEdicao.Pagina;
        }
        else
        {
            _inicial = salva.Escolha.Modo == ModoDaCapa.Desenhada ? OpcaoDeCapaNaEdicao.Desenhada : OpcaoDeCapaNaEdicao.Primeira;
        }

        _opcao = _inicial;
        _ = CarregarMiniaturaAsync();
    }

    /// <summary>A miniatura (101 de altura, largura 60 a 79; 72 sem imagem).</summary>
    public CapaVisivel Miniatura { get; } = new(LugarDaCapa.Edicao);

    public DadosDaCapaDesenhada Desenhada { get; }

    public int? PaginaEscolhida { get; }

    public bool TemPaginaEscolhida => PaginaEscolhida is not null;

    public string? TextoDaPaginaEscolhida => PaginaEscolhida is { } n ? $"Página {n}" : null;

    public bool EhPrimeira
    {
        get => Opcao == OpcaoDeCapaNaEdicao.Primeira;
        set
        {
            if (value)
            {
                Opcao = OpcaoDeCapaNaEdicao.Primeira;
            }
        }
    }

    public bool EhPagina
    {
        get => Opcao == OpcaoDeCapaNaEdicao.Pagina;
        set
        {
            if (value && TemPaginaEscolhida)
            {
                Opcao = OpcaoDeCapaNaEdicao.Pagina;
            }
        }
    }

    public bool EhDesenhada
    {
        get => Opcao == OpcaoDeCapaNaEdicao.Desenhada;
        set
        {
            if (value)
            {
                Opcao = OpcaoDeCapaNaEdicao.Desenhada;
            }
        }
    }

    /// <summary>Mostrar a capa desenhada na miniatura: opcao "Capa desenhada", ou ainda sem imagem (carregando, sem PDF, falha).</summary>
    public bool MostrarDesenhada => Opcao == OpcaoDeCapaNaEdicao.Desenhada || !Miniatura.TemImagem;

    /// <summary>A pessoa mudou a opcao em relacao ao que estava salvo.</summary>
    public bool Mudou => Opcao != _inicial;

    /// <summary>O nome do grupo de opcoes para leitor de tela: "Capa".</summary>
    public string NomeAcessivel => Rotulo;

    /// <summary>Termina quando a ultima miniatura pedida foi aplicada (para os testes).</summary>
    internal Task MiniaturaPronta { get; private set; } = Task.CompletedTask;

    public void Dispose() => _encerramento.Cancel();

    /// <summary>Grava a escolha se mudou. Sucesso grava e passa a valer como "salvo" (uma nova tentativa depois de falha em outro campo nao regrava).</summary>
    public async Task<Resultado> SalvarAsync()
    {
        if (!Mudou)
        {
            return Resultado.Ok();
        }

        var escolha = Opcao switch
        {
            OpcaoDeCapaNaEdicao.Pagina => EscolhaDaCapa.DaPagina(PaginaEscolhida!.Value),
            OpcaoDeCapaNaEdicao.Desenhada => EscolhaDaCapa.Desenhada,
            _ => EscolhaDaCapa.Primeira,
        };
        var resultado = await Task.Run(() => _definir.ExecutarAsync(_id, escolha, CancellationToken.None)).ConfigureAwait(true);
        if (resultado.Falhou)
        {
            return Resultado.Falha(resultado.Erro);
        }

        _inicial = Opcao;
        return Resultado.Ok();
    }

    partial void OnOpcaoChanged(OpcaoDeCapaNaEdicao value)
    {
        OnPropertyChanged(nameof(EhPrimeira));
        OnPropertyChanged(nameof(EhPagina));
        OnPropertyChanged(nameof(EhDesenhada));
        OnPropertyChanged(nameof(MostrarDesenhada));
        OnPropertyChanged(nameof(Mudou));
        _ = CarregarMiniaturaAsync();
    }

    private Task CarregarMiniaturaAsync()
    {
        var tarefa = AplicarMiniaturaAsync(Opcao, ++_versaoDaMiniatura);
        MiniaturaPronta = tarefa;
        return tarefa;
    }

    private async Task AplicarMiniaturaAsync(OpcaoDeCapaNaEdicao opcao, int versao)
    {
        MiniaturaDaCapa? miniatura = null;
        if (opcao != OpcaoDeCapaNaEdicao.Desenhada && _miniaturas is not null)
        {
            var pagina = opcao == OpcaoDeCapaNaEdicao.Pagina ? PaginaEscolhida!.Value : 1;
            try
            {
                miniatura = await _miniaturas.ObterAsync(_id, pagina, _encerramento.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }

        if (versao != _versaoDaMiniatura)
        {
            return;
        }

        if (miniatura is null)
        {
            Miniatura.Limpar();
        }
        else
        {
            Miniatura.Definir(miniatura.Imagem, miniatura.Largura, miniatura.Altura, animar: false);
        }

        OnPropertyChanged(nameof(MostrarDesenhada));
    }
}
