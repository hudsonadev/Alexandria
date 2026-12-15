using Alexandria.Domain;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Estante.Dialogos;

/// <summary>"Nao deu para importar “x”": causa, "Ele nao entrou na biblioteca." e o que fazer. Mostrar na pasta · OK.</summary>
public sealed partial class ErroDeImportacaoViewModel : DialogoViewModel
{
    private readonly Action<string>? _mostrarNaPasta;
    private readonly string? _caminho;

    public ErroDeImportacaoViewModel(string nomeDoArquivo, CodigoErro codigo, string? caminho, Action<string>? mostrarNaPasta)
    {
        var (causa, passo) = MensagensDeImportacao.Para(codigo);
        Titulo = $"Não deu para importar “{nomeDoArquivo}”";
        Texto = $"{causa} {MensagensDeImportacao.EleNaoEntrou} {passo}";
        _caminho = caminho;
        _mostrarNaPasta = mostrarNaPasta;
    }

    public string Titulo { get; }

    public string Texto { get; }

    /// <summary>So quando se sabe onde o arquivo esta (arquivo escolhido ou solto; nao para o conteudo de uma pasta ilegivel).</summary>
    public bool PodeMostrarNaPasta => _caminho is not null && _mostrarNaPasta is not null;

    public override string NomeAcessivel => Titulo;

    [RelayCommand(CanExecute = nameof(PodeMostrarNaPasta))]
    private void MostrarNaPasta()
    {
        if (_caminho is not null)
        {
            _mostrarNaPasta?.Invoke(_caminho);
        }
    }

    [RelayCommand]
    private void Ok() => Fechar();

    public override void Cancelar() => Fechar();
}
