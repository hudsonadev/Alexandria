using Alexandria.Application.Catalogo;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Estante.Dialogos;

/// <summary>
/// Dialogo "Remover “x”?" (RF-026, FLUXO estante-remover): a perda das anotacoes vem antes das opcoes e vale para as duas;
/// "So da biblioteca" vem marcada; o botao nomeia a acao e muda de perigo-contorno para perigo quando o PDF tambem sai.
/// O padrao (Enter) e Cancelar.
/// </summary>
public sealed partial class RemocaoViewModel : DialogoViewModel
{
    public const string TextoDoBotaoSoDaBiblioteca = "Remover";
    public const string TextoDoBotaoApagarOPdf = "Remover e apagar o PDF";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SoDaBiblioteca), nameof(ApagarOPdf), nameof(TextoDoBotao), nameof(BotaoEhPerigoCheio))]
    private ModoRemocao _modo = ModoRemocao.SoDaBiblioteca;

    /// <summary>"O PDF já não estava na pasta da biblioteca." (variante sem PDF, no lugar das duas opções).</summary>
    public const string TextoDoPdfAusente = "O PDF já não estava na pasta da biblioteca.";

    /// <param name="tituloDoLivro">Titulo do livro.</param>
    /// <param name="contagem">O que sai junto (marcadores, destaques e notas).</param>
    /// <param name="pdfPresente">O PDF esta na pasta. Falso (A-01, apagado por fora): sem as duas opcoes, com <see cref="TextoDoPdfAusente"/>.</param>
    public RemocaoViewModel(string tituloDoLivro, ContagemRemocao contagem, bool pdfPresente = true)
    {
        Titulo = $"Remover “{tituloDoLivro}”?";
        Contagem = contagem;
        PdfPresente = pdfPresente;
        TextoDaPerda = FormatadorDeTextos.PerdaDasAnotacoes(contagem.Marcadores, contagem.Destaques, contagem.Notas, nasDuasOpcoes: pdfPresente);
    }

    /// <summary>O PDF esta na pasta: o dialogo oferece "so da biblioteca" e "apagar tambem o PDF".</summary>
    public bool PdfPresente { get; }

    /// <summary>A tela mostra os dois radios (Lixeira / biblioteca) so quando ha PDF; sem ele so existe "so da biblioteca".</summary>
    public bool TemOpcoesDePdf => PdfPresente;

    /// <summary>Linha de apoio (tinta2) da variante sem PDF; nula quando ha PDF.</summary>
    public string? TextoDoPdf => PdfPresente ? null : TextoDoPdfAusente;

    public string Titulo { get; }

    public ContagemRemocao Contagem { get; }

    /// <summary>Nulo quando o livro nao tem marcador, destaque nem nota.</summary>
    public string? TextoDaPerda { get; }

    public bool TemTextoDaPerda => TextoDaPerda is not null;

    public bool Confirmado { get; private set; }

    public bool SoDaBiblioteca
    {
        get => Modo == ModoRemocao.SoDaBiblioteca;
        set
        {
            if (value)
            {
                Modo = ModoRemocao.SoDaBiblioteca;
            }
        }
    }

    public bool ApagarOPdf
    {
        get => Modo == ModoRemocao.ApagarTambemOPdf;
        set
        {
            if (value && PdfPresente)
            {
                Modo = ModoRemocao.ApagarTambemOPdf;
            }
        }
    }

    public string TextoDoBotao => ApagarOPdf ? TextoDoBotaoApagarOPdf : TextoDoBotaoSoDaBiblioteca;

    public bool BotaoEhPerigoCheio => ApagarOPdf;

    public override string NomeAcessivel => Titulo;

    [RelayCommand]
    private void Confirmar()
    {
        Confirmado = true;
        Fechar();
    }

    [RelayCommand]
    private void CancelarRemocao() => Fechar();

    public override void Cancelar() => Fechar();
}
