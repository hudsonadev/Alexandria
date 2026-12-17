using System.Windows.Input;
using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Estante;

/// <summary>Onde o item esta na grade: ja e livro da biblioteca, esta sendo importado agora ou espera na fila da importacao.</summary>
public enum SituacaoNaGrade
{
    Normal,
    Importando,
    NaFila,
}

/// <summary>As tres acoes de um livro (menu, teclado e clique). A grade as executa sem conhecer o ViewModel.</summary>
public interface IAcoesDoLivro
{
    bool EhLivro { get; }

    ICommand AbrirCommand { get; }

    ICommand EditarCommand { get; }

    ICommand RemoverCommand { get; }

    /// <summary>Por que Editar e Remover estao indisponiveis agora (backup em andamento): "Indisponivel ate o backup terminar"; nulo = livres.</summary>
    string? MotivoDoBloqueio => null;
}

/// <summary>
/// Um livro na grade da Estante: capa gerada, legenda e acoes. Tambem representa o arquivo que esta sendo importado
/// ("Importando · 62%") e o que espera na fila ("Na fila"), que ainda nao tem <see cref="Id"/>.
/// </summary>
public sealed partial class LivroItemViewModel : ObservableObject, IAcoesDoLivro
{
    /// <summary>So o texto de dica do campo "Autor" em Editar informacoes; na legenda da capa a ausencia de autor nao escreve nada.</summary>
    public const string TextoSemAutor = "Sem autor";

    public const string TextoDigitalizado = "Digitalizado · sem busca";

    /// <summary>Legenda do livro cujo PDF sumiu da pasta (icone de pagina cortada). Abrir leva ao erro A-01 ja aprovado.</summary>
    public const string TextoSemOPdf = "Sem o PDF";

    /// <summary>Selo e dica do PDF alterado (E7-5): os textos moram em <see cref="Leitor.TextosDeArquivoAlterado"/>.</summary>
    public const string TextoSeloAlterado = Leitor.TextosDeArquivoAlterado.SeloNaEstante;

    public const string DicaDoSeloAlterado = Leitor.TextosDeArquivoAlterado.DicaDoSelo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloDaCapa), nameof(NomeAcessivel))]
    private string _titulo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AutorDaCapa), nameof(Legenda), nameof(TemLegenda), nameof(NomeAcessivel))]
    private string? _autor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NomeAcessivel))]
    private int _percentualLido;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Paleta), nameof(NomeAcessivel))]
    private bool _digitalizado;

    /// <summary>O PDF nao esta na pasta da biblioteca (legenda "Sem o PDF" da Estante; abrir leva ao erro A-01). Calculada ao carregar a lista, sem I/O aqui.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NomeAcessivel), nameof(MostrarSemOPdf), nameof(MostrarAvisoDigitalizado), nameof(MostrarSeloAlterado), nameof(TemLegenda))]
    private bool _pdfAusente;

    /// <summary>
    /// O PDF mudou desde que entrou na biblioteca (E7-5, Q-10 a): selo "PDF alterado" no lugar do autor. So metadados (a Estante nao calcula hash). "Sem o PDF" tem
    /// prioridade (sem arquivo nao ha o que comparar).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NomeAcessivel), nameof(MostrarSeloAlterado), nameof(TemLegenda))]
    private bool _pdfAlterado;

    /// <summary>
    /// Backup ou restauracao em andamento: Editar e Remover ficam desligados e o menu do livro escreve este motivo (receitas: "Desabilitado = tinta3, com
    /// o motivo"). Abrir, marcar, destacar e anotar continuam livres.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemMotivoDoBloqueio))]
    private string? _motivoDoBloqueio;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Legenda), nameof(TemLegenda), nameof(EhPendente), nameof(EhLivro), nameof(NomeAcessivel), nameof(MostrarAvisoDigitalizado), nameof(MostrarSemOPdf), nameof(MostrarSeloAlterado))]
    private SituacaoNaGrade _situacao;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Legenda), nameof(NomeAcessivel))]
    private int? _percentualImportando;

    private readonly PaletaDeCapa _paletaColorida;
    private (EscolhaDaCapa Escolha, bool PdfAusente, bool PdfAlterado)? _chaveDaCapa;

    private LivroItemViewModel(LivroId? id, string titulo, string? autor, PaletaDeCapa paleta)
    {
        Id = id;
        _titulo = titulo;
        _autor = autor;
        _paletaColorida = paleta;
        AbrirCommand = new RelayCommand(() => AoAbrir?.Invoke(this), () => EhLivro);
        EditarCommand = new RelayCommand(() => AoEditar?.Invoke(this), () => EhLivro && MotivoDoBloqueio is null);
        RemoverCommand = new RelayCommand(() => AoRemover?.Invoke(this), () => EhLivro && MotivoDoBloqueio is null);
    }

    /// <summary>Nulo enquanto o livro esta sendo importado.</summary>
    public LivroId? Id { get; }

    /// <summary>
    /// A capa deste livro na grade: imagem da pagina e largura da caixa (100 a 132) quando ha, ou a capa desenhada (120). O nome acessivel NAO depende dela: a imagem e
    /// decorativa (CAPA-DO-LIVRO 6).
    /// </summary>
    public CapaVisivel Capa { get; } = new(LugarDaCapa.Grade);

    /// <summary>Escolha da capa (pagina 1, pagina N ou desenhada) como veio da consulta.</summary>
    public EscolhaDaCapa EscolhaDaCapa => _chaveDaCapa?.Escolha ?? default;

    /// <summary>
    /// Registra o que decide a capa (escolha, PDF ausente, PDF alterado). Verdadeiro na primeira vez e quando algum mudou: a Estante pede a capa de novo. Mudancas de titulo,
    /// autor e progresso nao refazem a imagem.
    /// </summary>
    internal bool AtualizarChaveDaCapa(LivroResumo resumo)
    {
        var chave = (resumo.Capa, resumo.PdfAusente, resumo.PdfAlterado);
        if (_chaveDaCapa == chave)
        {
            return false;
        }

        _chaveDaCapa = chave;
        return true;
    }

    internal Action<LivroItemViewModel>? AoAbrir { get; set; }

    internal Action<LivroItemViewModel>? AoEditar { get; set; }

    internal Action<LivroItemViewModel>? AoRemover { get; set; }

    public ICommand AbrirCommand { get; }

    public ICommand EditarCommand { get; }

    public ICommand RemoverCommand { get; }

    public bool EhLivro => Situacao == SituacaoNaGrade.Normal && Id is not null;

    /// <summary>
    /// Arquivo que ainda nao e livro (importando ou na fila): capa neutra tracejada, sem texto, nome do arquivo na legenda
    /// (ESTANTE-MADEIRA.md secao 7, item 7). O esmaecimento antigo saiu: a capa neutra ja diz "espaco reservado".
    /// </summary>
    public bool EhPendente => Situacao != SituacaoNaGrade.Normal;

    /// <summary>Verdadeiro se o livro acabou de entrar durante uma importacao: a capa aparece com 200 ms de fade sobre o espaco neutro.</summary>
    public bool EntrouAgora { get; init; }

    public PaletaDeCapa Paleta => Digitalizado ? PaletaDeCapa.DeDigitalizado : _paletaColorida;

    public string TituloDaCapa => Titulo.ToUpperInvariant();

    /// <summary>Na capa do PDF digitalizado nao aparece autor (prototipo).</summary>
    public string AutorDaCapa => Digitalizado ? string.Empty : Autor ?? string.Empty;

    /// <summary>Texto da legenda no lugar do autor: o estado da importacao, ou o autor.</summary>
    public string Legenda => Situacao switch
    {
        SituacaoNaGrade.Importando => PercentualImportando is { } p ? $"Importando · {p}%" : "Importando…",
        SituacaoNaGrade.NaFila => "Na fila",
        _ => string.IsNullOrWhiteSpace(Autor) ? string.Empty : Autor,
    };

    /// <summary>Sem autor, a linha da legenda fica vazia (a ausencia ja se ve; "Sem autor" era enchimento). Some quando uma linha propria (Digitalizado, Sem o PDF) a substitui.</summary>
    public bool TemLegenda => Legenda.Length > 0 && !MostrarSemOPdf && !MostrarSeloAlterado;

    /// <summary>"Digitalizado · sem busca" com o icone de lupa cortada, so em livro ja importado (e com o PDF na pasta: "Sem o PDF" tem prioridade).</summary>
    public bool MostrarAvisoDigitalizado => Digitalizado && Situacao == SituacaoNaGrade.Normal && !PdfAusente;

    /// <summary>"Sem o PDF" com o icone de pagina cortada, so em livro ja importado.</summary>
    public bool MostrarSemOPdf => PdfAusente && Situacao == SituacaoNaGrade.Normal;

    /// <summary>Selo "PDF alterado" (icone + texto, tinta2, 12) no lugar do autor, so em livro ja importado e com o PDF na pasta.</summary>
    public bool MostrarSeloAlterado => PdfAlterado && Situacao == SituacaoNaGrade.Normal && !PdfAusente;

    public bool TemMotivoDoBloqueio => MotivoDoBloqueio is not null;

    /// <summary>Nome para leitor de tela: "Meditações, Marco Aurélio, 33% lido" (FLUXO 5).</summary>
    public string NomeAcessivel
    {
        get
        {
            switch (Situacao)
            {
                case SituacaoNaGrade.Importando:
                    return PercentualImportando is { } p ? $"{Titulo}, importando, {p}%" : $"{Titulo}, importando";
                case SituacaoNaGrade.NaFila:
                    return $"{Titulo}, na fila";
            }

            var partes = new List<string> { Titulo };
            if (!string.IsNullOrWhiteSpace(Autor))
            {
                partes.Add(Autor);
            }

            if (PercentualLido > 0)
            {
                partes.Add($"{PercentualLido}% lido");
            }

            if (Digitalizado)
            {
                partes.Add("digitalizado, sem busca");
            }

            if (PdfAusente)
            {
                partes.Add("sem o PDF");
            }
            else if (PdfAlterado)
            {
                partes.Add(Leitor.TextosDeArquivoAlterado.ParteDoNomeDaCapa);
            }

            return string.Join(", ", partes);
        }
    }

    partial void OnMotivoDoBloqueioChanged(string? value)
    {
        ((RelayCommand)EditarCommand).NotifyCanExecuteChanged();
        ((RelayCommand)RemoverCommand).NotifyCanExecuteChanged();
    }

    partial void OnSituacaoChanged(SituacaoNaGrade value)
    {
        ((RelayCommand)AbrirCommand).NotifyCanExecuteChanged();
        ((RelayCommand)EditarCommand).NotifyCanExecuteChanged();
        ((RelayCommand)RemoverCommand).NotifyCanExecuteChanged();
    }

    public static LivroItemViewModel DoLivro(LivroResumo resumo, bool entrouAgora = false)
    {
        ArgumentNullException.ThrowIfNull(resumo);
        var item = new LivroItemViewModel(resumo.Id, resumo.Titulo, resumo.Autor, PaletaDeCapa.Para(resumo.Id)) { EntrouAgora = entrouAgora };
        item.Atualizar(resumo);
        return item;
    }

    /// <summary>
    /// O arquivo que esta entrando ou esperando na importacao: so o nome, com a extensao ("origem.pdf"), sem id. Dois "origem" iguais
    /// nao parecem livros porque a capa e neutra.
    /// </summary>
    public static LivroItemViewModel Pendente(string nomeDoArquivo, SituacaoNaGrade situacao) =>
        new(null, nomeDoArquivo, null, PaletaDeCapa.DeDigitalizado) { Situacao = situacao };

    /// <summary>Atualiza no lugar (a grade nao perde foco nem rolagem quando a lista e recarregada).</summary>
    public void Atualizar(LivroResumo resumo)
    {
        ArgumentNullException.ThrowIfNull(resumo);
        Titulo = resumo.Titulo;
        Autor = resumo.Autor;
        PercentualLido = resumo.PercentualLido;
        Digitalizado = resumo.SituacaoTexto == SituacaoTexto.SemCamadaDeTexto;
        PdfAusente = resumo.PdfAusente;
        PdfAlterado = resumo.PdfAlterado;
    }
}
