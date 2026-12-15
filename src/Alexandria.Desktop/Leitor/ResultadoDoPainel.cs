using Alexandria.Application.Busca;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Uma linha da aba "Resultados" do painel (E5-4): "P. 112" + o trecho com as marcas. Duas ocorrencias na mesma pagina sao duas linhas, cada uma com o
/// seu rotulo (cada linha se basta para o leitor de tela). Sem tipos WPF; a tela desenha <see cref="Trecho"/> com a marca principal em 600 marmore e as outras em 600 tinta2.
/// </summary>
public sealed partial class ResultadoDoPainel : ObservableObject
{
    private readonly int _totalDoLivro;

    public ResultadoDoPainel(OcorrenciaDeBusca ocorrencia, int totalDoLivro)
    {
        Ocorrencia = ocorrencia ?? throw new ArgumentNullException(nameof(ocorrencia));
        _totalDoLivro = totalDoLivro;
    }

    public OcorrenciaDeBusca Ocorrencia { get; }

    public int Pagina => Ocorrencia.Pagina;

    /// <summary>O "3" de "3 de 7".</summary>
    public int Ordem => Ocorrencia.Ordem;

    public TrechoMarcado Trecho => Ocorrencia.Trecho;

    /// <summary>"P. 112".</summary>
    public string RotuloDaPagina => TextosDeBusca.RotuloDaPagina(Pagina);

    /// <summary>A ocorrencia atual da busca (filete marmore a esquerda).</summary>
    [ObservableProperty]
    private bool _ehAtual;

    /// <summary>So na atual: o viewer nao achou a ocorrencia na pagina (R-11); a linha 12 tinta3 sob o trecho.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoNaoMostrada))]
    private bool _naoMostradaNaPagina;

    public string? TextoNaoMostrada => NaoMostradaNaPagina ? TextosDeBusca.OcorrenciaNaoMostrada : null;

    /// <summary>"Página 112, ocorrência 3 de 7: A virtude não pede plateia..." (nome acessivel da linha).</summary>
    public string NomeParaLeitorDeTela => TextosDeBusca.AnuncioDoItem(Pagina, Ordem, _totalDoLivro, Trecho.Texto);
}
