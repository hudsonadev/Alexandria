using System.Collections.ObjectModel;
using System.Windows.Input;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Estante;

public enum IconeDoAviso
{
    Nenhum,
    Importar,
    Lixeira,
    SemBusca,
    Restaurar,
}

/// <summary>Estilo de uma acao dentro do aviso: a principal (borda ouro, como "Tentar de novo") ou a de texto (fantasma, como "Mostrar na pasta").</summary>
public enum EstiloDaAcaoDoAviso
{
    Fantasma,
    Secundario,
}

/// <summary>Uma acao do aviso (backup e restauracao, E6-5): rotulo, comando e estilo. Fica abaixo do texto, da esquerda para a direita.</summary>
public sealed record AcaoDoAviso(string Rotulo, ICommand Comando, EstiloDaAcaoDoAviso Estilo = EstiloDaAcaoDoAviso.Fantasma);

/// <summary>
/// Aviso no canto inferior direito (receitas.md, "Aviso"): o que aconteceu na primeira linha, a consequencia na segunda.
/// Some em 6 s, a menos que <see cref="FicaAteFechar"/>.
/// </summary>
public sealed class AvisoViewModel : ObservableObject
{
    public AvisoViewModel(
        string titulo,
        string? detalhe,
        IconeDoAviso icone,
        bool ehErro = false,
        bool ficaAteFechar = false,
        bool podeFechar = false,
        LivroId? livroCitado = null,
        IReadOnlyList<AcaoDoAviso>? acoes = null,
        IReadOnlyList<string>? rodape = null)
    {
        Acoes = acoes ?? [];
        Rodape = rodape ?? [];
        Titulo = titulo;
        Detalhe = detalhe;
        Icone = icone;
        EhErro = ehErro;
        FicaAteFechar = ficaAteFechar;
        PodeFechar = podeFechar || ficaAteFechar;
        LivroCitado = livroCitado;
        FecharCommand = new RelayCommand(() =>
        {
            AoDispensar?.Invoke(this);
            AoFechar?.Invoke(this);
        });
    }

    public string Titulo { get; }

    public string? Detalhe { get; }

    public IconeDoAviso Icone { get; }

    /// <summary>Filete terracota no lugar do ouro.</summary>
    public bool EhErro { get; }

    public bool FicaAteFechar { get; }

    public bool PodeFechar { get; }

    /// <summary>Livro que o aviso cita: a Estante o poe a vista (rola e foca).</summary>
    public LivroId? LivroCitado { get; }

    public bool TemDetalhe => !string.IsNullOrEmpty(Detalhe);

    /// <summary>Acoes abaixo do texto (Ver quais, Mostrar na pasta, Tentar de novo...). Vazio nos avisos comuns.</summary>
    public IReadOnlyList<AcaoDoAviso> Acoes { get; }

    public bool TemAcoes => Acoes.Count > 0;

    /// <summary>Linhas de apoio em tinta3, 12 px (caminho do backup, resumo): depois do detalhe e antes das acoes.</summary>
    public IReadOnlyList<string> Rodape { get; }

    public bool TemRodape => Rodape.Count > 0;

    /// <summary>Chamado quando a pessoa fecha o aviso (X) ou ele sai por outro meio que nao o tempo; o backup usa para dispensar o aviso persistente.</summary>
    public Action<AvisoViewModel>? AoDispensar { get; set; }

    public string NomeAcessivel
    {
        get
        {
            var partes = new List<string> { Titulo };
            if (TemDetalhe)
            {
                partes.Add(Detalhe!);
            }

            partes.AddRange(Rodape);
            return string.Join(". ", partes);
        }
    }

    public IRelayCommand FecharCommand { get; }

    internal Action<AvisoViewModel>? AoFechar { get; set; }
}

/// <summary>Os avisos na tela, do mais antigo ao mais novo. Todo acesso na thread da interface.</summary>
public sealed class AvisosViewModel : ObservableObject
{
    public static readonly TimeSpan Duracao = TimeSpan.FromSeconds(6);
    public const int MaximoNaTela = 4;

    private readonly TimeProvider _relogio;
    private readonly Servicos.IDespachanteDaUi _ui;
    private readonly Dictionary<AvisoViewModel, ITimer> _temporizadores = [];

    public AvisosViewModel(TimeProvider relogio, Servicos.IDespachanteDaUi ui)
    {
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
    }

    public ObservableCollection<AvisoViewModel> Ativos { get; } = [];

    public void Publicar(AvisoViewModel aviso)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        aviso.AoFechar = Remover;
        Ativos.Add(aviso);

        if (!aviso.FicaAteFechar)
        {
            _temporizadores[aviso] = _relogio.CreateTimer(_ => _ui.Postar(() => Remover(aviso)), null, Duracao, Timeout.InfiniteTimeSpan);
        }

        // Os que ficam ate fechar nao saem sozinhos; so o excesso dos que somem logo cede lugar.
        while (Ativos.Count > MaximoNaTela && Ativos.FirstOrDefault(a => !a.FicaAteFechar) is { } maisAntigo)
        {
            Remover(maisAntigo);
        }
    }

    public void Remover(AvisoViewModel aviso)
    {
        if (_temporizadores.Remove(aviso, out var temporizador))
        {
            temporizador.Dispose();
        }

        Ativos.Remove(aviso);
    }

    public void Limpar()
    {
        foreach (var aviso in Ativos.ToArray())
        {
            Remover(aviso);
        }
    }
}
