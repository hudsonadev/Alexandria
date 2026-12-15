using System.Windows.Input;
using Alexandria.Application.Backup;
using Alexandria.Desktop.Estante;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Backup;

/// <summary>Um item do menu "..." (backup, restaurar, pasta). A tela monta o <c>MenuItem</c> a partir dele.</summary>
public sealed record ItemDoMenuDeBackup(string Rotulo, string? Subtitulo, bool Habilitado, string? Dica, string NomeAcessivel, ICommand Comando);

/// <summary>O menu "..." inteiro: itens na ordem do desenho e a linha meta abaixo do filete.</summary>
public sealed record ModeloDoMenuDeBackup(IReadOnlyList<ItemDoMenuDeBackup> Itens, string LinhaMeta);

/// <summary>
/// Backup e restauracao na Estante (E6-5): menu "...", progresso na barra (no lugar de Importar PDF), avisos de fim e de erro, restaurar (seletor,
/// inspecao, "Fazer backup antes", preparo, reinicio) e avisos persistentes da volta. A LOGICA e do <see cref="IServicoDeBackup"/> (unica fonte de
/// estado); aqui so se mapeia estado e erro para os textos e componentes do desenho. Todo o estado e alterado na thread da interface (o evento
/// <see cref="IServicoDeBackup.EstadoMudou"/> vem de outra thread e volta pelo <see cref="IDespachanteDaUi"/>).
/// </summary>
public sealed partial class BackupDaEstanteViewModel : ObservableObject, IDisposable
{
    private const int MaximoDoCaminhoNoMenu = 34;

    private readonly IServicoDeBackup _servico;
    private readonly EstanteViewModel _estante;
    private readonly IEscolhedorDeBackup _escolhedor;
    private readonly IExploradorDeArquivos _explorador;
    private readonly IReiniciadorDoApp _reiniciador;
    private readonly IFechadorDoLeitor _fechador;
    private readonly IEncerradorDoApp _encerrador;
    private readonly ILocaisDoAplicativo _locais;
    private readonly IDespachanteDaUi _ui;
    private readonly TimeProvider _relogio;
    private readonly ILogger<BackupDaEstanteViewModel> _log;
    private readonly string _versaoDoApp;

    private CancellationTokenSource? _backupCts;
    private CancellationTokenSource? _preparoCts;
    private Task _operacaoEmCurso = Task.CompletedTask;
    private bool _liberado;
    private bool _avisoDaVoltaMostrado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarBackupNaBarra))]
    [NotifyCanExecuteChangedFor(nameof(CancelarBackupCommand))]
    private bool _backupNaBarra;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoBackup), nameof(TextoCurtoDoBackup), nameof(NomeAcessivelDoBackup), nameof(AnuncioDoBackup), nameof(PodeCancelarOBackup))]
    [NotifyCanExecuteChangedFor(nameof(CancelarBackupCommand))]
    private EtapaDaOperacao _etapaDoBackup = EtapaDaOperacao.Snapshot;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoBackup), nameof(TextoCurtoDoBackup), nameof(NomeAcessivelDoBackup))]
    private int _arquivoAtual;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoBackup), nameof(TextoCurtoDoBackup), nameof(NomeAcessivelDoBackup))]
    private int _totalDeArquivos;

    [ObservableProperty]
    private double _fracaoDoBackup;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PodeCancelarOBackup))]
    [NotifyCanExecuteChangedFor(nameof(CancelarBackupCommand))]
    private bool _backupCancelando;

    public BackupDaEstanteViewModel(
        IServicoDeBackup servico,
        EstanteViewModel estante,
        IEscolhedorDeBackup escolhedor,
        IExploradorDeArquivos explorador,
        IReiniciadorDoApp reiniciador,
        IFechadorDoLeitor fechador,
        IEncerradorDoApp encerrador,
        ILocaisDoAplicativo locais,
        IDespachanteDaUi ui,
        TimeProvider relogio,
        ILogger<BackupDaEstanteViewModel> log,
        string versaoDoApp)
    {
        _servico = servico ?? throw new ArgumentNullException(nameof(servico));
        _estante = estante ?? throw new ArgumentNullException(nameof(estante));
        _escolhedor = escolhedor ?? throw new ArgumentNullException(nameof(escolhedor));
        _explorador = explorador ?? throw new ArgumentNullException(nameof(explorador));
        _reiniciador = reiniciador ?? throw new ArgumentNullException(nameof(reiniciador));
        _fechador = fechador ?? throw new ArgumentNullException(nameof(fechador));
        _encerrador = encerrador ?? throw new ArgumentNullException(nameof(encerrador));
        _locais = locais ?? throw new ArgumentNullException(nameof(locais));
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _versaoDoApp = versaoDoApp ?? string.Empty;

        _estante.Backup = this;
        _servico.EstadoMudou += AoMudarOEstado;
        AtualizarEstado();
    }

    // Estado ---------------------------------------------------------------------------------------------------------------

    /// <summary>O progresso mostra-se na barra (no lugar de Importar PDF) quando o backup comecou pelo menu; o do "Fazer backup antes" e do dialogo.</summary>
    public bool MostrarBackupNaBarra => BackupNaBarra;

    /// <summary>"BACKUP" (display 12, caixa-alta, tinta3).</summary>
    public string RotuloDaBarra => TextosDeBackup.Backup;

    public string TextoDoBackup => TextosDeBackup.EtapaDoBackup(EtapaDoBackup, ArquivoAtual, TotalDeArquivos, curto: false);

    /// <summary>Abaixo de 1200 px a palavra "arquivos" sai ("Copiando 5 de 13").</summary>
    public string TextoCurtoDoBackup => TextosDeBackup.EtapaDoBackup(EtapaDoBackup, ArquivoAtual, TotalDeArquivos, curto: true);

    /// <summary>"Backup: copiando 5 de 13 arquivos" (nome acessivel completo).</summary>
    public string NomeAcessivelDoBackup => TextosDeBackup.NomeAcessivelDoBackup(EtapaDoBackup, ArquivoAtual, TotalDeArquivos);

    /// <summary>O que a regiao viva anuncia: so muda na TROCA de etapa (nunca a cada arquivo).</summary>
    public string AnuncioDoBackup => TextosDeBackup.AnuncioDaEtapaDoBackup(EtapaDoBackup);

    public string DicaDoCancelar => TextosDeBackup.DicaDoCancelar;

    /// <summary>Concluindo nao cancela: depois do Move o backup ja existe (E6-2).</summary>
    public bool PodeCancelarOBackup => BackupNaBarra && EtapaDoBackup != EtapaDaOperacao.Concluindo && !BackupCancelando;

    /// <summary>Ha backup ou preparo de restauracao que a janela cancela ao fechar (sem perguntar: nada da biblioteca se perde).</summary>
    public bool TemOperacaoCancelavel => _backupCts is not null || _preparoCts is not null;

    private void AoMudarOEstado(object? remetente, MudancaDeEstadoDoBackup mudanca) => _ui.Postar(AtualizarEstado);

    private void AtualizarEstado()
    {
        if (_liberado)
        {
            return;
        }

        _estante.AplicarEstadoDoBackup(_servico.Estado);
        CancelarBackupCommand.NotifyCanExecuteChanged();
    }

    // Menu "..." -------------------------------------------------------------------------------------------------------------

    /// <summary>O menu na situacao de AGORA (montado a cada abertura: pasta lembrada, ultimo backup e bloqueios mudam).</summary>
    public ModeloDoMenuDeBackup CriarMenu()
    {
        var pasta = _servico.PastaLembrada;
        var indisponivel = _servico.MotivoDeBackupIndisponivel is not null || _estante.Dialogos.TemDialogo;
        var importando = _servico.ImportacaoEmAndamento || _estante.ImportacaoEmAndamento;
        var motivo = TextosDeBackup.MotivoDoMenu(_servico.Estado, importando);
        var dica = indisponivel ? motivo : null;
        var itens = new List<ItemDoMenuDeBackup>(4);

        var rotuloPrincipal = TextosDeBackup.RotuloDoFazerBackup(pasta is not null);
        itens.Add(new ItemDoMenuDeBackup(
            rotuloPrincipal,
            pasta is null ? null : "em " + TextosDeBackup.CortarNoMeio(pasta, MaximoDoCaminhoNoMenu),
            !indisponivel,
            indisponivel ? motivo : pasta,
            Nome(pasta is null ? "Fazer backup" : "Fazer backup em " + pasta, indisponivel),
            FazerBackupCommand));
        if (pasta is not null)
        {
            itens.Add(new ItemDoMenuDeBackup("Fazer backup em outra pasta…", null, !indisponivel, dica, Nome("Fazer backup em outra pasta", indisponivel), FazerBackupEmOutraPastaCommand));
        }

        itens.Add(new ItemDoMenuDeBackup("Restaurar backup…", null, !indisponivel, dica, Nome("Restaurar backup", indisponivel), RestaurarCommand));
        itens.Add(new ItemDoMenuDeBackup("Abrir pasta da biblioteca", null, true, null, "Abrir pasta da biblioteca", AbrirPastaDaBibliotecaCommand));

        var meta = indisponivel ? motivo : TextosDeBackup.LinhaDoUltimoBackup(_servico.UltimoBackup, _relogio.GetUtcNow(), _relogio.LocalTimeZone);
        return new ModeloDoMenuDeBackup(itens, meta);

        static string Nome(string baseDoNome, bool indisponivel) => indisponivel ? baseDoNome + ", indisponível" : baseDoNome;
    }

    [RelayCommand]
    private void AbrirPastaDaBiblioteca() => _explorador.AbrirPasta(_locais.PastaDosLivros);

    private bool PodeIniciarBackupOuRestauracao() => _servico.MotivoDeBackupIndisponivel is null && !_estante.Dialogos.TemDialogo;

    // Fazer backup ---------------------------------------------------------------------------------------------------------

    /// <summary>"Fazer backup": na pasta lembrada; sem ela, abre antes o seletor de pasta (cancelar o seletor nao faz nada, sem aviso).</summary>
    [RelayCommand(CanExecute = nameof(PodeIniciarBackupOuRestauracao))]
    private async Task FazerBackupAsync()
    {
        var pasta = _servico.PastaLembrada ?? _escolhedor.EscolherPasta(null);
        if (pasta is null)
        {
            return;
        }

        await ComSegurancaAsync(() => ExecutarBackupNaBarraAsync(pasta)).ConfigureAwait(true);
    }

    /// <summary>"Fazer backup em outra pasta…": sempre o seletor, na pasta lembrada. A pasta so passa a ser a lembrada depois de um backup que deu certo.</summary>
    [RelayCommand(CanExecute = nameof(PodeIniciarBackupOuRestauracao))]
    private async Task FazerBackupEmOutraPastaAsync()
    {
        var pasta = _escolhedor.EscolherPasta(_servico.PastaLembrada);
        if (pasta is null)
        {
            return;
        }

        await ComSegurancaAsync(() => ExecutarBackupNaBarraAsync(pasta)).ConfigureAwait(true);
    }

    /// <summary>Cancelar o backup da barra: para e apaga o arquivo incompleto; sem confirmacao e sem aviso.</summary>
    [RelayCommand(CanExecute = nameof(PodeCancelarOBackup))]
    private void CancelarBackup()
    {
        BackupCancelando = true;
        _backupCts?.Cancel();
    }

    private async Task ExecutarBackupNaBarraAsync(string pasta)
    {
        if (_servico.MotivoDeBackupIndisponivel is not null)
        {
            return;
        }

        var cts = _backupCts = new CancellationTokenSource();
        BackupCancelando = false;
        ArquivoAtual = 0;
        TotalDeArquivos = 0;
        FracaoDoBackup = 0;
        EtapaDoBackup = EtapaDaOperacao.Snapshot;
        BackupNaBarra = true;
        CancelarBackupCommand.NotifyCanExecuteChanged();

        Resultado<InfoBackup>? resultado = null;
        var cancelado = false;
        var tarefa = Task.Run(() => _servico.FazerBackupAsync(pasta, new ProgressoNaUi(_ui, AoProgredirOBackup), cts.Token));
        _operacaoEmCurso = tarefa;
        try
        {
            resultado = await tarefa.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            cancelado = true;
        }
        finally
        {
            BackupNaBarra = false;
            BackupCancelando = false;
            _backupCts = null;
            cts.Dispose();
            AtualizarEstado();
        }

        if (cancelado || resultado is null)
        {
            return; // cancelado pela pessoa: sem erro e sem aviso (o arquivo incompleto ja foi apagado pelo backup)
        }

        if (resultado.Sucesso)
        {
            await PublicarBackupConcluidoAsync(resultado.Valor).ConfigureAwait(true);
        }
        else
        {
            PublicarErroDeBackup(resultado.Erro, pasta);
        }
    }

    private void AoProgredirOBackup(ProgressoDaOperacao p)
    {
        if (_liberado || !BackupNaBarra || p.Tipo != TipoDeOperacaoDeBackup.Backup)
        {
            return;
        }

        ArquivoAtual = p.Atual;
        TotalDeArquivos = p.Total;
        EtapaDoBackup = p.Etapa;
        FracaoDoBackup = Math.Max(FracaoDoBackup, TextosDeBackup.FracaoDoBackup(p.Etapa, p.FracaoDaEtapa)); // uma barra so: nunca volta
        CancelarBackupCommand.NotifyCanExecuteChanged();
    }

    // Aviso de fim e de erro -----------------------------------------------------------------------------------------------

    private async Task PublicarBackupConcluidoAsync(InfoBackup info)
    {
        var titulos = await ResolverTitulosAsync(info).ConfigureAwait(true);
        var (titulo, detalhe, rodape) = TextosDeBackup.AvisoDoBackupConcluido(
            info, titulos.Ausentes, titulos.Divergentes, _relogio.GetUtcNow(), _relogio.LocalTimeZone);

        var acoes = new List<AcaoDoAviso>(2);
        if (info.TemAviso)
        {
            acoes.Add(new AcaoDoAviso("Ver quais", new RelayCommand(() => _ = MostrarAusentesDoBackupAsync(info, titulos)), EstiloDaAcaoDoAviso.Fantasma));
        }

        acoes.Add(new AcaoDoAviso("Mostrar na pasta", new RelayCommand(() => _explorador.MostrarNaPasta(info.CaminhoDoArquivo)), EstiloDaAcaoDoAviso.Fantasma));
        _estante.PublicarAviso(new AvisoViewModel(titulo, detalhe, IconeDoAviso.Importar, ficaAteFechar: true, acoes: acoes, rodape: rodape));
    }

    private void PublicarErroDeBackup(Erro erro, string pasta)
    {
        _log.LogWarning("Backup: nao foi feito ({Codigo}).", erro.Codigo.Valor);
        var texto = TextosDeBackup.ErroDeBackup(erro, pasta);
        AvisoViewModel? aviso = null;
        var acoes = new List<AcaoDoAviso>(2);
        var primeira = true;

        if (texto.Acoes is AcoesDoErroDeBackup.TentarDeNovo or AcoesDoErroDeBackup.TentarOuEscolher)
        {
            acoes.Add(new AcaoDoAviso(
                "Tentar de novo",
                new RelayCommand(() =>
                {
                    if (aviso is not null)
                    {
                        _estante.Avisos.Remover(aviso);
                    }

                    _ = ComSegurancaAsync(() => ExecutarBackupNaBarraAsync(pasta));
                }),
                EstiloDaAcaoDoAviso.Secundario));
            primeira = false;
        }

        if (texto.Acoes is AcoesDoErroDeBackup.TentarOuEscolher or AcoesDoErroDeBackup.EscolherOutraPasta)
        {
            acoes.Add(new AcaoDoAviso(
                "Escolher outra pasta…",
                new RelayCommand(() => _ = EscolherOutraPastaDoErroAsync(aviso, pasta)),
                primeira ? EstiloDaAcaoDoAviso.Secundario : EstiloDaAcaoDoAviso.Fantasma));
        }

        aviso = new AvisoViewModel(texto.Titulo, texto.Detalhe, IconeDoAviso.Nenhum, ehErro: true, ficaAteFechar: true, acoes: acoes);
        _estante.PublicarAviso(aviso);
    }

    private async Task EscolherOutraPastaDoErroAsync(AvisoViewModel? aviso, string pastaDoErro)
    {
        var nova = _escolhedor.EscolherPasta(_servico.PastaLembrada ?? pastaDoErro);
        if (nova is null)
        {
            return; // cancelou o seletor: o aviso continua para tentar de novo
        }

        if (aviso is not null)
        {
            _estante.Avisos.Remover(aviso);
        }

        await ComSegurancaAsync(() => ExecutarBackupNaBarraAsync(nova)).ConfigureAwait(true);
    }

    // Titulos dos PDFs ausentes e divergentes ---------------------------------------------------------------------------------

    private sealed record TitulosResolvidos(IReadOnlyList<string> Ausentes, IReadOnlyList<string> Divergentes, IReadOnlyList<LinhaDeLivro> LinhasDosAusentes, IReadOnlyList<LinhaDeLivro> LinhasDosDivergentes);

    private static LivroId? IdDoCaminho(string caminhoRelativo)
    {
        var partes = caminhoRelativo.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return partes.Length >= 2 && partes[0].Equals("livros", StringComparison.OrdinalIgnoreCase) && LivroId.TentarConverter(partes[1], out var id) ? id : null;
    }

    private static string NomeDoArquivo(string caminhoRelativo) => caminhoRelativo.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? caminhoRelativo;

    /// <summary>
    /// Os caminhos de <c>InfoBackup.Ausentes</c> sao <c>livros/&lt;id&gt;/&lt;nome&gt;.pdf</c>: o titulo vem da lista da Estante (e dos livros sem PDF
    /// consultados na logica) pelo id. O caminho relativo nunca aparece na tela; sem titulo, a linha usa o nome do arquivo.
    /// </summary>
    private async Task<TitulosResolvidos> ResolverTitulosAsync(InfoBackup info)
    {
        var porId = new Dictionary<LivroId, string>();
        foreach (var livro in _estante.Livros)
        {
            if (livro.Id is { } id)
            {
                porId[id] = livro.Titulo;
            }
        }

        if (info.Ausentes.Count > 0 && info.Ausentes.Any(c => IdDoCaminho(c) is not { } id || !porId.ContainsKey(id)))
        {
            try
            {
                var semPdf = await Task.Run(() => _servico.ConsultarLivrosSemPdfAsync(CancellationToken.None)).ConfigureAwait(true);
                if (semPdf.Sucesso)
                {
                    foreach (var livro in semPdf.Valor.Livros)
                    {
                        porId.TryAdd(livro.Id, livro.Titulo);
                    }
                }
            }
            catch (Exception e) when (e is not OutOfMemoryException and not OperationCanceledException)
            {
                _log.LogWarning(e, "Backup: nao deu para consultar os livros sem PDF para listar os titulos.");
            }
        }

        (List<string> Titulos, List<LinhaDeLivro> Linhas) Resolver(IReadOnlyList<string> caminhos)
        {
            var titulos = new List<string>();
            var linhas = new List<LinhaDeLivro>();
            foreach (var caminho in caminhos)
            {
                var arquivo = NomeDoArquivo(caminho);
                if (IdDoCaminho(caminho) is { } id && porId.TryGetValue(id, out var titulo))
                {
                    titulos.Add(titulo);
                    linhas.Add(new LinhaDeLivro(titulo, arquivo));
                }
                else
                {
                    linhas.Add(new LinhaDeLivro(Path.GetFileNameWithoutExtension(arquivo), arquivo));
                }
            }

            return (titulos, linhas);
        }

        var (ta, la) = Resolver(info.Ausentes);
        var (td, ld) = Resolver(info.Divergentes);
        return new TitulosResolvidos(ta, td, la, ld);
    }

    private async Task MostrarAusentesDoBackupAsync(InfoBackup info, TitulosResolvidos titulos)
    {
        var dialogo = new AusentesViewModel(TextosDeBackup.TituloDosAusentes, TextosDeBackup.IntroDosAusentes, titulos.LinhasDosAusentes, titulos.LinhasDosDivergentes);
        await ComSegurancaAsync(() => _estante.Dialogos.MostrarAsync(dialogo)).ConfigureAwait(true);
    }

    // Execucao com seguranca ---------------------------------------------------------------------------------------------------

    private async Task ComSegurancaAsync(Func<Task> fluxo)
    {
        try
        {
            await fluxo().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // Cancelado pela pessoa ou pelo fechamento da janela: nada a mostrar.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Backup: erro inesperado na tela de backup e restauracao.");
            _estante.PublicarAviso(new AvisoViewModel(
                TextosDeBackup.TituloDoErroInesperado, TextosDeBackup.DetalheDoErroInesperado, IconeDoAviso.Nenhum, ehErro: true, ficaAteFechar: true));
        }
    }

    /// <summary>
    /// A janela vai fechar: cancela o backup ou o preparo em andamento e espera (com prazo) o arquivo incompleto ser apagado. Sem pergunta: nada da
    /// biblioteca se perde.
    /// </summary>
    public async Task CancelarOperacaoEmAndamentoAsync(TimeSpan prazo)
    {
        _backupCts?.Cancel();
        _preparoCts?.Cancel();
        try
        {
            await _operacaoEmCurso.WaitAsync(prazo).ConfigureAwait(true);
        }
        catch (Exception e) when (e is OperationCanceledException or TimeoutException)
        {
            // O prazo acabou ou a operacao terminou cancelada: a janela fecha de qualquer jeito.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Backup: a operacao terminou com erro ao fechar a janela.");
        }
    }

    public void Dispose()
    {
        if (_liberado)
        {
            return;
        }

        _liberado = true;
        _servico.EstadoMudou -= AoMudarOEstado;
        _backupCts?.Cancel();
        _preparoCts?.Cancel();
    }

    /// <summary>Progresso do servico (qualquer thread), entregue na ordem na thread da interface.</summary>
    private sealed class ProgressoNaUi(IDespachanteDaUi ui, Action<ProgressoDaOperacao> aoProgredir) : IProgress<ProgressoDaOperacao>
    {
        public void Report(ProgressoDaOperacao value) => ui.Postar(() => aoProgredir(value));
    }
}
