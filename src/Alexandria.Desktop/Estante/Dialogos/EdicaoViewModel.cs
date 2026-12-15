using Alexandria.Application.Catalogo;
using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Estante.Dialogos;

/// <summary>
/// "Editar informacoes" (RF-003): titulo e autor. O titulo vazio e recusado com mensagem; o autor vazio fica sem autor (a legenda da capa nao escreve nada).
/// Editora, ano e descricao do desenho G3 ainda nao existem no contrato (IEditarMetadados so aceita titulo e autor).
/// </summary>
public sealed partial class EdicaoViewModel : DialogoViewModel
{
    /// <summary>"Use até 500 caracteres." (o N vem do limite do dominio, nao de um numero solto).</summary>
    public static string MensagemDeLimite => $"Use até {HeuristicaDeMetadados.TamanhoMaximo} caracteres.";

    public const string MensagemDeTituloVazio = "Escreva um título.";

    private readonly Func<MetadadosEditaveis, Task<Resultado<Livro>>> _salvar;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMensagemDoTitulo))]
    private string? _mensagemDoTitulo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMensagemDoAutor))]
    private string? _mensagemDoAutor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMensagemGeral))]
    private string? _mensagemGeral;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SalvarCommand))]
    private bool _salvando;

    [ObservableProperty]
    private string _titulo;

    [ObservableProperty]
    private string _autor;

    public EdicaoViewModel(string titulo, string? autor, Func<MetadadosEditaveis, Task<Resultado<Livro>>> salvar)
    {
        _titulo = titulo;
        _autor = autor ?? string.Empty;
        _salvar = salvar ?? throw new ArgumentNullException(nameof(salvar));
    }

    public bool Salvou { get; private set; }

    /// <summary>O livro sumiu da biblioteca enquanto o dialogo estava aberto: a Estante recarrega a lista.</summary>
    public bool LivroNaoEncontrado { get; private set; }

    public bool TemMensagemDoTitulo => !string.IsNullOrEmpty(MensagemDoTitulo);

    public bool TemMensagemDoAutor => !string.IsNullOrEmpty(MensagemDoAutor);

    public bool TemMensagemGeral => !string.IsNullOrEmpty(MensagemGeral);

    public override string NomeAcessivel => "Editar informações";

    partial void OnTituloChanged(string value) => MensagemDoTitulo = null;

    partial void OnAutorChanged(string value) => MensagemDoAutor = null;

    [RelayCommand(CanExecute = nameof(PodeSalvar))]
    private async Task SalvarAsync()
    {
        MensagemDoTitulo = null;
        MensagemDoAutor = null;
        MensagemGeral = null;
        if (string.IsNullOrWhiteSpace(Titulo))
        {
            MensagemDoTitulo = MensagemDeTituloVazio;
            return;
        }

        Salvando = true;
        try
        {
            var resultado = await _salvar(new MetadadosEditaveis(Titulo, Autor)).ConfigureAwait(true);
            if (resultado.Sucesso)
            {
                Salvou = true;
                Fechar();
                return;
            }

            Mostrar(resultado.Erro.Codigo);
        }
        finally
        {
            Salvando = false;
        }
    }

    private bool PodeSalvar() => !Salvando;

    private void Mostrar(CodigoErro codigo)
    {
        if (codigo == CodigosDeErro.Metadados.TituloVazio)
        {
            MensagemDoTitulo = MensagemDeTituloVazio;
        }
        else if (codigo == CodigosDeErro.Metadados.TituloLongoDemais)
        {
            MensagemDoTitulo = MensagemDeLimite;
        }
        else if (codigo == CodigosDeErro.Metadados.AutorLongoDemais)
        {
            MensagemDoAutor = MensagemDeLimite;
        }
        else if (codigo == CodigosDeErro.Catalogo.LivroNaoEncontrado)
        {
            LivroNaoEncontrado = true;
            Fechar();
        }
        else
        {
            MensagemGeral = "Não deu para salvar. Nada foi alterado. Tente de novo.";
        }
    }

    public override void Cancelar() => Fechar();

    [RelayCommand]
    private void CancelarEdicao() => Fechar();
}
