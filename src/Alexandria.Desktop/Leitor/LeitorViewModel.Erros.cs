using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Erros de tela cheia do Leitor (E3-5, LEITOR-ERROS.md seção 3). Quando <see cref="LeitorViewModel.Estado"/> é
/// <see cref="EstadoDoLeitor.Erro"/>, a tela lê <see cref="LeitorViewModel.ApresentacaoDoErro"/> (estado, título, corpo, botões, Detalhes) e
/// nunca <see cref="LeitorViewModel.MensagemDoErro"/>. A barra mostra <see cref="LeitorViewModel.Titulo"/> e <see cref="LeitorViewModel.Autor"/>
/// (o livro existe no banco: T-1), exceto em <c>falha_ao_ler</c> e <c>livro_nao_encontrado</c>, onde são nulos.
/// <para>
/// Botões (cada <see cref="AcaoDoErro"/> tem um comando): TentarDeNovo e Reabrir = <see cref="LeitorViewModel.TentarDeNovoCommand"/>;
/// AbrirPastaDoLivro = <see cref="AbrirPastaDoLivroCommand"/> (some se <see cref="PodeAbrirPastaDoLivro"/> ficar falso); Remover =
/// <see cref="RemoverLivroCommand"/>; VoltarABiblioteca = <see cref="LeitorViewModel.VoltarCommand"/>; Copiar = <see cref="CopiarDetalhesCommand"/>
/// (rótulo <see cref="RotuloDoCopiar"/>); AbrirPastaDeLogs = <see cref="AbrirPastaDeLogsCommand"/> (some se <see cref="PodeAbrirPastaDeLogs"/>
/// ficar falso). Detalhes é só estado da tela. Esc e Alt+← continuam voltando em todos os erros.
/// </para>
/// </summary>
public sealed partial class LeitorViewModel
{
    /// <summary>Quanto tempo "✓ Copiado" fica no botão.</summary>
    public static readonly TimeSpan DuracaoDoCopiado = TimeSpan.FromSeconds(2);

    private readonly Dictionary<LivroId, int> _quedasPorLivro = [];
    private string? _nomeDoArquivo;
    private string? _caminhoRelativoDoLivro;
    private int? _paginaGravadaNoBanco;
    private ITimer? _temporizadorDoCopiado;
    private bool _removendo;

    /// <summary>"Abrir a pasta do livro" ainda é possível (falso depois que o Explorer falhou: o botão some).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AbrirPastaDoLivroCommand))]
    private bool _podeAbrirPastaDoLivro = true;

    /// <summary>"Abrir pasta de logs" ainda é possível (falso depois que o Explorer falhou: o botão some).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AbrirPastaDeLogsCommand))]
    private bool _podeAbrirPastaDeLogs = true;

    /// <summary>"✓ Copiado" por 2 s depois de copiar os Detalhes.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RotuloDoCopiar))]
    private bool _copiado;

    /// <summary>"Copiar" ou "✓ Copiado" (a tela anuncia o "Copiado" com <c>LiveSetting=Polite</c>).</summary>
    public string RotuloDoCopiar => Copiado ? TextosDoErroDoLeitor.RotuloCopiado : TextosDoErroDoLeitor.RotuloCopiar;

    // ---------- montagem ----------

    private bool EmErro => Estado == EstadoDoLeitor.Erro;

    /// <summary>
    /// T-1: a abertura falhou antes de entregar a sessão. Se o livro existe (hoje: <c>arquivo_ausente</c>), busca título, autor e nome do PDF
    /// para a barra e o texto. Falha ao identificar (banco) deixa a barra sem título; nunca esconde o erro original.
    /// </summary>
    private async Task FalharComIdentificacaoAsync(LivroId id, Erro erro, CancellationToken ct)
    {
        if (erro.Codigo.Equals(CodigosDeErro.Armazenamento.ArquivoAusente) && _colaboradores.Identificar is { } identificar)
        {
            var identificacao = await identificar.ExecutarAsync(id, ct).ConfigureAwait(true);
            if (identificacao.Sucesso)
            {
                var livro = identificacao.Valor;
                Titulo = livro.Titulo;
                Autor = livro.Autor;
                _nomeDoArquivo = livro.NomeDoArquivo;
                _caminhoRelativoDoLivro = livro.CaminhoRelativo;
                _paginaGravadaNoBanco = livro.PaginaGravada;
            }
            else
            {
                _log.LogWarning("Leitor: nao foi possivel identificar o livro {LivroId} para a tela de erro ({Codigo}).", id, identificacao.Erro.Codigo);
            }
        }

        Falhar(erro);
    }

    private void PublicarApresentacaoDoErro()
    {
        if (Erro is not { } erro)
        {
            ApresentacaoDoErro = null;
            return;
        }

        var quedas = LivroAtual is { } livro ? _quedasPorLivro.GetValueOrDefault(livro) : 0;
        var gravador = Volatile.Read(ref _gravador);
        var pagina = gravador?.UltimoGravado?.Pagina.Valor ?? _paginaGravadaNoBanco;
        ApresentacaoDoErro = TextosDoErroDoLeitor.Montar(new DadosDoErroDoLeitor(erro.Codigo, _nomeDoArquivo, pagina, quedas, _colaboradores.VersaoDoAplicativo));
        NotificarComandosDoErro();
    }

    private void LimparDadosDoErro()
    {
        _nomeDoArquivo = null;
        _caminhoRelativoDoLivro = null;
        _paginaGravadaNoBanco = null;
        PodeAbrirPastaDoLivro = true;
        PodeAbrirPastaDeLogs = true;
        _temporizadorDoCopiado?.Dispose();
        _temporizadorDoCopiado = null;
        Copiado = false;
    }

    private void NotificarComandosDoErro()
    {
        AbrirPastaDoLivroCommand.NotifyCanExecuteChanged();
        RemoverLivroCommand.NotifyCanExecuteChanged();
        CopiarDetalhesCommand.NotifyCanExecuteChanged();
        AbrirPastaDeLogsCommand.NotifyCanExecuteChanged();
    }

    private bool TemAcao(AcaoDoErro acao) => EmErro && ApresentacaoDoErro is { } a && (a.Acoes.Any(b => b.Acao == acao) || a.AcoesDosDetalhes.Any(b => b.Acao == acao));

    // ---------- comandos dos botões ----------

    /// <summary>
    /// "Abrir a pasta do livro": o Explorer abre <c>dados\livros\&lt;id&gt;\</c> (ou <c>dados\livros\</c> se a pasta sumiu). Nenhum caminho vai para a tela;
    /// se o Explorer falhar, <see cref="PodeAbrirPastaDoLivro"/> fica falso (o botão some).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeAbrirAPastaDoLivro))]
    public void AbrirPastaDoLivro()
    {
        if (!PodeAbrirAPastaDoLivro())
        {
            return;
        }

        var pasta = _colaboradores.Pastas!.PastaParaAbrirDoLivro(_caminhoRelativoDoLivro!);
        if (pasta is null || !_colaboradores.Explorador!.AbrirPasta(pasta))
        {
            PodeAbrirPastaDoLivro = false;
        }
    }

    private bool PodeAbrirAPastaDoLivro() =>
        PodeAbrirPastaDoLivro && (TemAcao(AcaoDoErro.AbrirPastaDoLivro) || (Estado == EstadoDoLeitor.Lendo && AvisoDeArquivoAlterado is not null)) // E7-5: a faixa de arquivo alterado reusa a acao do A-01
        && _caminhoRelativoDoLivro is not null
        && _colaboradores.Pastas is not null && _colaboradores.Explorador is not null;

    /// <summary>"Abrir pasta de logs" (dentro de Detalhes). Se o Explorer falhar, <see cref="PodeAbrirPastaDeLogs"/> fica falso.</summary>
    [RelayCommand(CanExecute = nameof(PodeAbrirAPastaDeLogs))]
    public void AbrirPastaDeLogs()
    {
        if (!PodeAbrirAPastaDeLogs())
        {
            return;
        }

        if (!_colaboradores.Explorador!.AbrirPasta(_colaboradores.Pastas!.PastaDeLogs))
        {
            PodeAbrirPastaDeLogs = false;
        }
    }

    private bool PodeAbrirAPastaDeLogs() =>
        PodeAbrirPastaDeLogs && TemAcao(AcaoDoErro.AbrirPastaDeLogs) && _colaboradores.Pastas is not null && _colaboradores.Explorador is not null;

    /// <summary>
    /// "Copiar" dos Detalhes: <c>ALEXANDRIA 1.0.0 · Leitor · viewer_caiu · 2026-12-10 14:32</c> (sem título, sem caminho). Vira
    /// "✓ Copiado" por 2 s. Se a área de transferência recusar (outro programa a segura), nada muda e o motivo vai ao log (T-5).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeCopiarOsDetalhes))]
    public void CopiarDetalhes()
    {
        if (!PodeCopiarOsDetalhes() || Erro is not { } erro)
        {
            return;
        }

        var texto = TextosDoErroDoLeitor.TextoParaCopiar(_colaboradores.VersaoDoAplicativo, erro.Codigo, _tempo.GetLocalNow());
        if (!_colaboradores.Area!.CopiarTexto(texto))
        {
            _log.LogInformation("Leitor: a area de transferencia recusou os detalhes do erro.");
            return;
        }

        Copiado = true;
        _temporizadorDoCopiado?.Dispose();
        _temporizadorDoCopiado = _tempo.CreateTimer(_ => NaUi(() => Copiado = false), null, DuracaoDoCopiado, Timeout.InfiniteTimeSpan);
    }

    private bool PodeCopiarOsDetalhes() => TemAcao(AcaoDoErro.Copiar) && _colaboradores.Area is not null;

    /// <summary>
    /// "Remover…" (só em <c>arquivo_ausente</c>): abre o diálogo de remoção da Estante na variante sem PDF; se o livro sair da biblioteca,
    /// o Leitor volta para a Estante (que mostra o aviso de remoção). Cancelar deixa tudo como está.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeRemoverOLivro))]
    public async Task RemoverLivroAsync()
    {
        if (!PodeRemoverOLivro() || LivroAtual is not { } livro || _colaboradores.Estante is not { } estante)
        {
            return;
        }

        _removendo = true;
        RemoverLivroCommand.NotifyCanExecuteChanged();
        try
        {
            if (await estante.RemoverLivroAsync(livro, Titulo).ConfigureAwait(true))
            {
                await VoltarAsync().ConfigureAwait(true);
            }
        }
        finally
        {
            _removendo = false;
            RemoverLivroCommand.NotifyCanExecuteChanged();
        }
    }

    private bool PodeRemoverOLivro() => !_removendo && TemAcao(AcaoDoErro.Remover) && LivroAtual is not null && _colaboradores.Estante is not null && MotivoDoBloqueio is null;

    /// <summary>Roda na thread da interface (a do despachante; sem despachante, na hora: testes).</summary>
    private void NaUi(Action acao)
    {
        if (_colaboradores.Ui is { } ui)
        {
            ui.Postar(acao);
        }
        else
        {
            acao();
        }
    }
}
