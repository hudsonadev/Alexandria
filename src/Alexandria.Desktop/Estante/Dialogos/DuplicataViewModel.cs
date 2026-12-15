using Alexandria.Application.Catalogo;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Estante.Dialogos;

/// <summary>
/// "“Titulo” ja esta na biblioteca" (DEC-003, DEC-023). Regra de exibicao (FLUXO): com 0 arquivos faltando, sem frase e sem caixa;
/// com 1, so a frase; com 2 ou mais, frase e caixa. A caixa nao traz contagem nem nomes. O padrao (Enter) e Pular.
/// </summary>
public sealed partial class DuplicataViewModel : DialogoViewModel
{
    public const string TextoDaCaixa = "Fazer o mesmo com os próximos repetidos desta importação";
    public const string TextoDosOutros = "Os outros arquivos esperam sua resposta.";

    [ObservableProperty]
    private bool _aplicarAosDemais;

    public DuplicataViewModel(string tituloDoExistente, string nomeDoArquivo, string importadoEm, int restantesNoLote)
    {
        Titulo = $"“{tituloDoExistente}” já está na biblioteca";
        NomeDoArquivo = nomeDoArquivo;
        var frase = restantesNoLote >= 1 ? " " + TextoDosOutros : string.Empty;
        Explicacao = $"tem o mesmo conteúdo de um livro importado em {importadoEm}.{frase}";
        MostrarCaixa = restantesNoLote >= 2;
    }

    public string Titulo { get; }

    /// <summary>Nome do arquivo repetido (em fonte de caminho), seguido de <see cref="Explicacao"/>.</summary>
    public string NomeDoArquivo { get; }

    public string Explicacao { get; }

    /// <summary>O paragrafo inteiro: nome do arquivo e explicacao.</summary>
    public string Texto => $"{NomeDoArquivo} {Explicacao}";

    public bool MostrarCaixa { get; }

    public DecisaoDeDuplicata Decisao { get; private set; } = new(AcaoDeDuplicata.Pular);

    public override string NomeAcessivel => Titulo;

    [RelayCommand]
    private void Pular() => Decidir(AcaoDeDuplicata.Pular);

    [RelayCommand]
    private void ImportarOutraCopia() => Decidir(AcaoDeDuplicata.ImportarOutraCopia);

    public override void Cancelar() => Decidir(AcaoDeDuplicata.Pular);

    private void Decidir(AcaoDeDuplicata acao)
    {
        Decisao = new DecisaoDeDuplicata(acao, MostrarCaixa && AplicarAosDemais);
        Fechar();
    }
}
