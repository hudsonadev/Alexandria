using System.Collections.ObjectModel;
using Alexandria.Desktop.Estante.Dialogos;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Backup;

/// <summary>"Conferindo o backup…" (6.2): so aparece depois de 300 ms. O caminho em tinta3 e Cancelar com foco.</summary>
public sealed partial class ConferindoViewModel : DialogoViewModel
{
    public ConferindoViewModel(string caminho) => Caminho = caminho;

    public string Titulo => TextosDeBackup.TituloDoConferindo;

    public string Caminho { get; }

    public bool Cancelado { get; private set; }

    public override string NomeAcessivel => "Conferindo o backup";

    /// <summary>A inspecao terminou: fecha o dialogo sem contar como cancelamento.</summary>
    public void Encerrar() => Fechar();

    [RelayCommand]
    private void CancelarConferencia() => Cancelar();

    public override void Cancelar()
    {
        Cancelado = true;
        Fechar();
    }
}

/// <summary>O que a pessoa decidiu na pergunta "Restaurar o backup de ...?".</summary>
public enum DecisaoDaPergunta
{
    Cancelar,
    Restaurar,
}

/// <summary>Em que parte esta a pergunta de restaurar: a pergunta em si ou o "Fazer backup antes" rodando dentro dela.</summary>
public enum FaseDaPergunta
{
    Pergunta,
    BackupAntes,
}

/// <summary>Uma linha da tabela "Agora × No backup".</summary>
public sealed record LinhaDaTabela(string Rotulo, string Agora, string NoBackup)
{
    /// <summary>Lida linha a linha pelo leitor de tela: "Livros: agora 12, no backup 11".</summary>
    public string NomeAcessivel => $"{Rotulo}: agora {Agora}, no backup {NoBackup}";
}

/// <summary>
/// "Restaurar o backup de 5 dez, 09:30?" (6.3): tabela Agora x No backup, o que e substituido, avisos de versao antiga e de PDFs ausentes, "Isso
/// nao pode ser desfeito." Cancelar e o botao padrao (foco, Enter e Esc), como aprovado no G3. "Fazer backup antes" roda DENTRO do dialogo e o
/// corpo nao muda (so a faixa de botoes).
/// </summary>
public sealed partial class RestaurarViewModel : DialogoViewModel
{
    private readonly Func<RestaurarViewModel, Task> _fazerBackupAntes;
    private CancellationTokenSource? _cancelarBackup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmBackupAntes), nameof(MostrarBotoesDaPergunta), nameof(PodeFazerBackupAntes))]
    private FaseDaPergunta _fase = FaseDaPergunta.Pergunta;

    [ObservableProperty]
    private string _textoDoBackupAntes = string.Empty;

    [ObservableProperty]
    private string _pastaDoBackupAntes = string.Empty;

    [ObservableProperty]
    private double _fracaoDoBackupAntes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeFazerBackupAntes), nameof(MostrarLinhaDoBackupFeito))]
    private string? _caminhoDoBackupFeito;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarLinhaDoBackupFalhou))]
    private string? _textoDaFalhaDoBackup;

    public RestaurarViewModel(
        string titulo,
        string caminho,
        IReadOnlyList<LinhaDaTabela> tabela,
        string? avisoDeVersao,
        string? avisoDeAusentes,
        Func<RestaurarViewModel, Task> fazerBackupAntes)
    {
        Titulo = titulo;
        Caminho = caminho;
        Tabela = tabela;
        AvisoDeVersao = avisoDeVersao;
        AvisoDeAusentes = avisoDeAusentes;
        _fazerBackupAntes = fazerBackupAntes ?? throw new ArgumentNullException(nameof(fazerBackupAntes));
    }

    public string Titulo { get; }

    public string Caminho { get; }

    public IReadOnlyList<LinhaDaTabela> Tabela { get; }

    public string? AvisoDeVersao { get; }

    public string? AvisoDeAusentes { get; }

    public bool TemAvisoDeVersao => AvisoDeVersao is not null;

    public bool TemAvisoDeAusentes => AvisoDeAusentes is not null;

    public string BibliotecaSubstituida => TextosDeBackup.BibliotecaSubstituida;

    public string NaoPodeSerDesfeito => TextosDeBackup.NaoPodeSerDesfeito;

    public string PerguntaContinua => TextosDeBackup.PerguntaContinua;

    public string BackupFeitoAntes => TextosDeBackup.BackupFeitoAntes;

    public string DicaDoCancelarBackup => TextosDeBackup.DicaDoCancelar;

    public DecisaoDaPergunta Decisao { get; private set; } = DecisaoDaPergunta.Cancelar;

    public bool EmBackupAntes => Fase == FaseDaPergunta.BackupAntes;

    public bool MostrarBotoesDaPergunta => Fase == FaseDaPergunta.Pergunta;

    /// <summary>"Fazer backup antes" some depois de feito (a linha "✓ Backup feito antes" ocupa o lugar); volta se o backup falhou.</summary>
    public bool PodeFazerBackupAntes => Fase == FaseDaPergunta.Pergunta && CaminhoDoBackupFeito is null;

    public bool MostrarLinhaDoBackupFeito => CaminhoDoBackupFeito is not null;

    public bool MostrarLinhaDoBackupFalhou => TextoDaFalhaDoBackup is not null;

    public override string NomeAcessivel => Titulo;

    /// <summary>Entrou no "Fazer backup antes": os botoes dao lugar ao progresso. <paramref name="cancelar"/> para so o backup.</summary>
    public void EntrarNoBackupAntes(string pasta, CancellationTokenSource cancelar)
    {
        _cancelarBackup = cancelar;
        PastaDoBackupAntes = "em " + pasta;
        TextoDaFalhaDoBackup = null;
        Fase = FaseDaPergunta.BackupAntes;
    }

    public void AtualizarBackupAntes(string etapa, double fracao)
    {
        TextoDoBackupAntes = "Fazendo backup antes · " + etapa;
        FracaoDoBackupAntes = Math.Max(FracaoDoBackupAntes, fracao);
    }

    /// <summary>O backup feito antes terminou: volta a pergunta com a linha "✓ Backup feito antes de restaurar" e o caminho.</summary>
    public void BackupAntesConcluido(string caminho)
    {
        CaminhoDoBackupFeito = caminho;
        TextoDaFalhaDoBackup = null;
        VoltarParaAPergunta();
    }

    /// <summary>O backup falhou: a linha vira terracota e "Fazer backup antes" volta; Restaurar continua possivel.</summary>
    public void BackupAntesFalhou(string texto)
    {
        TextoDaFalhaDoBackup = texto;
        VoltarParaAPergunta();
    }

    /// <summary>A pessoa cancelou so o backup: volta a pergunta como estava.</summary>
    public void BackupAntesCancelado() => VoltarParaAPergunta();

    private void VoltarParaAPergunta()
    {
        _cancelarBackup = null;
        FracaoDoBackupAntes = 0;
        Fase = FaseDaPergunta.Pergunta;
    }

    [RelayCommand(CanExecute = nameof(PodeFazerBackupAntes))]
    private async Task FazerBackupAntesAsync() => await _fazerBackupAntes(this).ConfigureAwait(true);

    [RelayCommand]
    private void CancelarOBackup() => _cancelarBackup?.Cancel();

    [RelayCommand]
    private void CancelarARestauracao()
    {
        Decisao = DecisaoDaPergunta.Cancelar;
        Fechar();
    }

    [RelayCommand(CanExecute = nameof(MostrarBotoesDaPergunta))]
    private void Restaurar()
    {
        Decisao = DecisaoDaPergunta.Restaurar;
        Fechar();
    }

    /// <summary>Esc: durante o backup antes cancela so o backup; senao e "Cancelar" (a opcao que nao muda nada).</summary>
    public override void Cancelar()
    {
        if (EmBackupAntes)
        {
            _cancelarBackup?.Cancel();
            return;
        }

        CancelarARestauracao();
    }

    partial void OnFaseChanged(FaseDaPergunta value)
    {
        FazerBackupAntesCommand.NotifyCanExecuteChanged();
        RestaurarCommand.NotifyCanExecuteChanged();
    }

    partial void OnCaminhoDoBackupFeitoChanged(string? value) => FazerBackupAntesCommand.NotifyCanExecuteChanged();

    /// <summary>O fluxo terminou a pergunta por fora (a janela fechou): encerra como cancelada.</summary>
    internal void Encerrar() => Fechar();
}

/// <summary>Recusa da inspecao (6.4): titulo pela causa, causa, "Nada foi alterado." e o passo; Escolher outro arquivo… ou Mostrar na pasta, e OK.</summary>
public sealed partial class RecusaDaInspecaoViewModel : DialogoViewModel
{
    private readonly Action? _mostrarNaPasta;

    public RecusaDaInspecaoViewModel(TextoDaRecusa texto, bool oferecerEscolherOutro, Action? mostrarNaPasta)
    {
        Titulo = texto.Titulo;
        Causa = texto.Causa;
        Passo = texto.Passo;
        OferecerEscolherOutro = oferecerEscolherOutro && !texto.OferecerMostrarNaPasta;
        OferecerMostrarNaPasta = texto.OferecerMostrarNaPasta && mostrarNaPasta is not null;
        _mostrarNaPasta = mostrarNaPasta;
    }

    public string Titulo { get; }

    public string Causa { get; }

    public string NadaFoiAlterado => TextosDeBackup.NadaFoiAlterado;

    public string? Passo { get; }

    public bool TemPasso => Passo is not null;

    public bool OferecerEscolherOutro { get; }

    public bool OferecerMostrarNaPasta { get; }

    /// <summary>A pessoa pediu "Escolher outro arquivo…": o fluxo reabre o seletor.</summary>
    public bool EscolherOutro { get; private set; }

    public override string NomeAcessivel => Titulo;

    [RelayCommand]
    private void Ok() => Fechar();

    [RelayCommand]
    private void EscolherOutroArquivo()
    {
        EscolherOutro = true;
        Fechar();
    }

    [RelayCommand]
    private void MostrarNaPasta() => _mostrarNaPasta?.Invoke();

    public override void Cancelar() => Fechar();
}

/// <summary>"Preparando a restauracao" (7): etapa, percentual, trilho de 4 px, garantia e Cancelar com foco.</summary>
public sealed partial class PreparandoViewModel : DialogoViewModel
{
    private readonly Action _aoCancelar;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Percentual), nameof(NomeAcessivelDoProgresso))]
    private double _fracao;

    [ObservableProperty]
    private string _etapa = "Verificando o arquivo";

    public PreparandoViewModel(string meta, Action aoCancelar)
    {
        Meta = meta;
        _aoCancelar = aoCancelar ?? throw new ArgumentNullException(nameof(aoCancelar));
    }

    public string Titulo => TextosDeBackup.TituloDoPreparo;

    public string Meta { get; }

    public string Garantia => TextosDeBackup.PreparoGarantia;

    /// <summary>"44%" (inteiro, tinta2, tabular).</summary>
    public string Percentual => $"{(int)Math.Round(Fracao * 100)}%";

    /// <summary>0 a 100 para o <c>RangeValue</c> do trilho.</summary>
    public double Valor => Math.Round(Fracao * 100);

    public string NomeAcessivelDoProgresso => TextosDeBackup.TituloDoPreparo;

    public override string NomeAcessivel => Titulo;

    public void Atualizar(string etapa, double fracao)
    {
        Etapa = etapa;
        Fracao = Math.Max(Fracao, Math.Clamp(fracao, 0, 1)); // nunca volta
        OnPropertyChanged(nameof(Valor));
    }

    /// <summary>O preparo terminou (por qualquer caminho): fecha o dialogo.</summary>
    public void Encerrar() => Fechar();

    [RelayCommand]
    private void CancelarPreparo() => Cancelar();

    public override void Cancelar() => _aoCancelar();
}

/// <summary>Erro do preparo (7), no lugar do dialogo de preparo: titulo pela causa, corpo, "Nada foi alterado." e o passo.</summary>
public sealed partial class ErroDePreparoViewModel : DialogoViewModel
{
    private readonly Action? _abrirLogs;

    public ErroDePreparoViewModel(TextoDoErroDePreparo texto, Action? abrirLogs)
    {
        Titulo = texto.Titulo;
        Corpo = texto.Corpo;
        Passo = texto.Passo;
        OferecerLogs = texto.OferecerLogs && abrirLogs is not null;
        OferecerTentarDeNovo = texto.OferecerTentarDeNovo;
        _abrirLogs = abrirLogs;
    }

    public string Titulo { get; }

    public string Corpo { get; }

    public string NadaFoiAlterado => TextosDeBackup.NadaFoiAlterado;

    public string Passo { get; }

    public bool OferecerLogs { get; }

    public bool OferecerTentarDeNovo { get; }

    /// <summary>"Fechar" quando ha "Tentar de novo"; senao "OK".</summary>
    public string RotuloDaSaida => OferecerTentarDeNovo ? "Fechar" : "OK";

    public bool TentarDeNovo { get; private set; }

    public override string NomeAcessivel => Titulo;

    [RelayCommand]
    private void TentarOutraVez()
    {
        TentarDeNovo = true;
        Fechar();
    }

    [RelayCommand]
    private void AbrirPastaDeLogs() => _abrirLogs?.Invoke();

    [RelayCommand]
    private void Sair() => Fechar();

    public override void Cancelar() => Fechar();
}

/// <summary>"Reiniciando para concluir a restauracao" (8): sem botoes, fica no minimo 1,5 s para ser lido (leitor de tela: titulo Assertive).</summary>
public sealed class ReiniciandoViewModel : DialogoViewModel
{
    public ReiniciandoViewModel(string conferido) => Conferido = conferido;

    public string Titulo => TextosDeBackup.TituloDoReiniciando;

    /// <summary>"O backup de 5 dez, 09:30 foi conferido: 11 livros, 4 marcadores, 6 destaques e 7 notas." (marmore).</summary>
    public string Conferido { get; }

    public string Texto => TextosDeBackup.TextoDoReiniciando;

    public override string NomeAcessivel => Titulo;

    public void Encerrar() => Fechar();

    /// <summary>Sem saida pelo teclado: o aplicativo esta prestes a reiniciar.</summary>
    public override void Cancelar()
    {
    }
}

/// <summary>O que a pessoa escolheu quando o reinicio falhou.</summary>
public enum DecisaoDoReinicio
{
    CancelarARestauracao,
    FecharOAplicativo,
}

/// <summary>
/// "Nao deu para reiniciar o ALEXANDRIA" (8): "Cancelar a restauracao" (Esc) ou "Fechar o ALEXANDRIA" (principal, foco, Enter). O dialogo nao se
/// fecha de outro jeito.
/// </summary>
public sealed partial class ReinicioFalhouViewModel : DialogoViewModel
{
    public string Titulo => TextosDeBackup.TituloDoReinicioFalhou;

    public string Corpo => TextosDeBackup.CorpoDoReinicioFalhou;

    public string Firme => TextosDeBackup.FirmeDoReinicioFalhou;

    public DecisaoDoReinicio Decisao { get; private set; } = DecisaoDoReinicio.CancelarARestauracao;

    public override string NomeAcessivel => Titulo;

    [RelayCommand]
    private void CancelarARestauracao()
    {
        Decisao = DecisaoDoReinicio.CancelarARestauracao;
        Fechar();
    }

    [RelayCommand]
    private void FecharOAplicativo()
    {
        Decisao = DecisaoDoReinicio.FecharOAplicativo;
        Fechar();
    }

    /// <summary>Esc = Cancelar a restauracao (a opcao que nao muda nada).</summary>
    public override void Cancelar() => CancelarARestauracao();
}

/// <summary>Uma linha da lista de livros sem o PDF: titulo e nome do arquivo (12 tinta3).</summary>
public sealed record LinhaDeLivro(string Titulo, string Arquivo);

/// <summary>"PDFs que ficaram fora do backup" (Ver quais): ausentes, e abaixo "Mudou desde a importacao..." com os divergentes. Fechar com foco.</summary>
public sealed partial class AusentesViewModel : DialogoViewModel
{
    public AusentesViewModel(string titulo, string introducao, IReadOnlyList<LinhaDeLivro> ausentes, IReadOnlyList<LinhaDeLivro> divergentes)
    {
        Titulo = titulo;
        Introducao = introducao;
        Ausentes = new ReadOnlyCollection<LinhaDeLivro>([.. ausentes]);
        Divergentes = new ReadOnlyCollection<LinhaDeLivro>([.. divergentes]);
    }

    public string Titulo { get; }

    public string Introducao { get; }

    public IReadOnlyList<LinhaDeLivro> Ausentes { get; }

    public IReadOnlyList<LinhaDeLivro> Divergentes { get; }

    public bool TemAusentes => Ausentes.Count > 0;

    public bool TemDivergentes => Divergentes.Count > 0;

    public string IntroducaoDosDivergentes => TextosDeBackup.IntroDosDivergentes;

    public override string NomeAcessivel => Titulo;

    [RelayCommand]
    private void FecharLista() => Fechar();

    public override void Cancelar() => Fechar();
}
