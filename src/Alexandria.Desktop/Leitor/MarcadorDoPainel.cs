using System.Globalization;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Um item "Marcador" do painel (FLUXO <c>leitor</c>: "P. 97" e a linha "Marcador"). Imutável, exceto os três estados que o
/// <see cref="LeitorViewModel"/> mantém: <see cref="EhPaginaAtual"/> ("ESTA PÁGINA" em ouro), <see cref="EhForaDoLivro"/> (página maior que o
/// total do PDF: vai para a lista "Fora do livro", sem ir à página) e <see cref="ExclusaoRecente"/> (a linha mostra "Marcador excluído ·
/// Desfazer" durante a janela de 5 s). A tela usa <see cref="LeitorViewModel.IrParaMarcadorCommand"/>, <see cref="LeitorViewModel.ExcluirMarcadorCommand"/>
/// e <see cref="LeitorViewModel.DesfazerExclusaoCommand"/> passando este item.
/// </summary>
public sealed partial class MarcadorDoPainel : ObservableObject
{
    public MarcadorDoPainel(Marcador marcador)
    {
        ArgumentNullException.ThrowIfNull(marcador);
        Id = marcador.Id;
        Pagina = marcador.Pagina.Valor;
        CriadoEm = marcador.CriadoEm;
    }

    public Guid Id { get; }

    /// <summary>Página física (a partir de 1).</summary>
    public int Pagina { get; }

    public DateTimeOffset CriadoEm { get; }

    /// <summary>O título do grupo no painel, "P. 97" (a tela aplica a caixa alta do estilo).</summary>
    public string RotuloDaPagina => string.Create(CultureInfo.InvariantCulture, $"p. {Pagina}");

    /// <summary>O texto da linha: "Marcador".</summary>
    public string Texto => "Marcador";

    /// <summary>Nome para leitor de tela: "Marcador na página 97" ou "Marcador na página 412, fora do livro".</summary>
    public string NomeParaLeitorDeTela => string.Create(CultureInfo.InvariantCulture, $"Marcador na página {Pagina}") + (EhForaDoLivro ? ", fora do livro" : string.Empty);

    /// <summary>Nome para leitor de tela do botão de excluir: "Excluir marcador da página 97".</summary>
    public string NomeParaExcluir => string.Create(CultureInfo.InvariantCulture, $"Excluir marcador da página {Pagina}");

    /// <summary>"Marcador excluído" (a linha de desfazer).</summary>
    public string TextoDaExclusao => TextosDoPainel.MarcadorExcluido;

    /// <summary>"Desfazer" (o botão da linha de desfazer).</summary>
    public string RotuloDoDesfazer => TextosDoPainel.Desfazer;

    /// <summary>Nome para leitor de tela do botão: "Desfazer a exclusão do marcador da página 97".</summary>
    public string NomeParaDesfazer => TextosDoPainel.NomeDoDesfazer(Pagina);

    /// <summary>É a página que está sendo lida ("ESTA PÁGINA"). Nunca verdadeiro numa linha de desfazer.</summary>
    [ObservableProperty]
    private bool _ehPaginaAtual;

    /// <summary>A página do marcador não existe no PDF atual (DATA-MODEL 7.5): item em texto, sem ir à página, só com excluir.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NomeParaLeitorDeTela), nameof(PodeIrParaAPagina))]
    private bool _ehForaDoLivro;

    /// <summary>Foi excluído há menos de 5 s e ainda dá para desfazer: a linha vira "Marcador excluído · Desfazer".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeIrParaAPagina))]
    private bool _exclusaoRecente;

    /// <summary>O item leva o viewer à página (falso em "fora do livro" e na linha de desfazer).</summary>
    public bool PodeIrParaAPagina => !EhForaDoLivro && !ExclusaoRecente;
}
