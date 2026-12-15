using Alexandria.Desktop.Leitor;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Alexandria.Desktop.Janelas;

/// <summary>O que a pessoa escolheu na janela de fechar o app com a nota não salva (E7-5, A-06). O padrão (Esc, X) é <see cref="VoltarANota"/>.</summary>
public enum DecisaoDaNotaNaoSalva
{
    VoltarANota,
    CopiarEFechar,
    FecharSemANota,
}

/// <summary>
/// Janela própria de "A nota da p. N não foi salva" ao fechar o app (E7-5, A-06; desenho em DEC-049). Sem I/O: a cópia é uma função recebida (a área de transferência
/// é da tela), então o ViewModel testa sem janela. "Copiar e fechar" só decide fechar se a cópia deu certo; senão mostra "Não deu para copiar. Tente de novo." e continua aberta.
/// </summary>
public sealed partial class JanelaDeNotaNaoSalvaViewModel : ObservableObject
{
    private readonly Func<bool> _copiar;

    public JanelaDeNotaNaoSalvaViewModel(int pagina, string tituloDoLivro, Func<bool> copiar)
    {
        ArgumentNullException.ThrowIfNull(copiar);
        _copiar = copiar;
        Titulo = TextosDeNotas.TituloDaJanelaDeNotaNaoSalva(pagina);
        Corpo = TextosDeNotas.CorpoDaJanelaDeNotaNaoSalva(tituloDoLivro);
        Aviso = TextosDeNotas.AvisoDaJanelaDeNotaNaoSalva;
    }

    public string Titulo { get; }

    public string Corpo { get; }

    public string Aviso { get; }

    /// <summary>Titulo e texto para o leitor de tela ler ao abrir.</summary>
    public string DescricaoAcessivel => $"{Corpo} {Aviso}";

    public string RotuloDeFecharSemANota => TextosDeNotas.FecharSemANota;

    public string RotuloDeCopiarEFechar => TextosDeNotas.CopiarEFechar;

    public string RotuloDeVoltarANota => TextosDeNotas.VoltarANota;

    public string TextoDaFalhaAoCopiar => TextosDeNotas.FalhaAoCopiar;

    /// <summary>A decisão. Só vale depois que a janela fechou; antes (e se fechar pelo X ou Esc) é <see cref="DecisaoDaNotaNaoSalva.VoltarANota"/>.</summary>
    public DecisaoDaNotaNaoSalva Decisao { get; private set; } = DecisaoDaNotaNaoSalva.VoltarANota;

    [ObservableProperty]
    private bool _falhouAoCopiar;

    /// <summary>Disparado quando a janela deve fechar (a decisão já está em <see cref="Decisao"/>).</summary>
    public event EventHandler? PedirParaFechar;

    public void VoltarANota()
    {
        Decisao = DecisaoDaNotaNaoSalva.VoltarANota;
        PedirParaFechar?.Invoke(this, EventArgs.Empty);
    }

    public void FecharSemANota()
    {
        Decisao = DecisaoDaNotaNaoSalva.FecharSemANota;
        PedirParaFechar?.Invoke(this, EventArgs.Empty);
    }

    public void CopiarEFechar()
    {
        bool copiou;
        try
        {
            copiou = _copiar();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            copiou = false;
        }

        if (!copiou)
        {
            FalhouAoCopiar = true; // não fecha: o app continua aberto e a pessoa decide de novo
            return;
        }

        FalhouAoCopiar = false;
        Decisao = DecisaoDaNotaNaoSalva.CopiarEFechar;
        PedirParaFechar?.Invoke(this, EventArgs.Empty);
    }
}
