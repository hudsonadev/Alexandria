using Alexandria.Application.Leitura;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>A faixa "Este PDF mudou desde que entrou na biblioteca." (E7-5, Q-10 a): as duas linhas e a versão do arquivo que a dispensa grava.</summary>
public sealed record AvisoDeArquivoAlterado(string Linha1, string Linha2, HashSha256? HashAtual)
{
    public string Completo => $"{Linha1} {Linha2}";
}

/// <summary>
/// Arquivo alterado no Leitor (E7-5, Q-10 a; desenho aprovado em DEC-049). Contrato para a tela:
/// <list type="bullet">
/// <item>Depois que o viewer abre o documento, <see cref="IConferirArquivoDoLivro"/> roda em SEGUNDO PLANO (nunca atrasa a abertura nem a leitura) com um token que é
/// cancelado ao voltar, ao abrir outro livro ou ao cair no erro de tela cheia. Só se <see cref="ResultadoDaConferencia.MostrarFaixa"/> aparece
/// <see cref="AvisoDeArquivoAlterado"/>; sem a conferência, com falha dela, arquivo igual ou aviso dispensado para esta versão, nada aparece (nem erro).</item>
/// <item>"Restaurar de um backup…" (<see cref="RestaurarDeUmBackupCommand"/>): o mesmo padrão do Ctrl+O: abre o seletor do backup SEM sair do livro e, com arquivo escolhido,
/// grava a posição, volta à Estante e segue no fluxo de restauração existente. "Abrir a pasta do livro" é o <see cref="AbrirPastaDoLivroCommand"/> do A-01.
/// O X (<see cref="DispensarAvisoDeArquivoAlteradoCommand"/>) grava a dispensa para a versão atual do arquivo e some com a faixa na hora.</item>
/// </list>
/// </summary>
public sealed partial class LeitorViewModel
{
    private CancellationTokenSource? _conferenciaDoArquivo;

    /// <summary>A faixa de arquivo alterado, ou nulo (sem faixa). Só existe no estado Lendo.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestaurarDeUmBackupCommand), nameof(DispensarAvisoDeArquivoAlteradoCommand), nameof(AbrirPastaDoLivroCommand))]
    private AvisoDeArquivoAlterado? _avisoDeArquivoAlterado;

    /// <summary>A conferência em segundo plano mais recente (completa quando ela termina); <c>Task.CompletedTask</c> se nenhuma. Para os testes esperarem o fim.</summary>
    public Task ConferenciaDoArquivo { get; private set; } = Task.CompletedTask;

    /// <summary>O restaurar iniciado pela faixa (completa quando o fluxo termina); <c>Task.CompletedTask</c> se nenhum. Para os testes.</summary>
    public Task RestauracaoDoLeitor { get; private set; } = Task.CompletedTask;

    private void IniciarAConferenciaDoArquivo(LivroId id)
    {
        CancelarAConferenciaDoArquivo();
        if (_colaboradores.ConferirArquivo is not { } conferir)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _conferenciaDoArquivo = cts;
        ConferenciaDoArquivo = ConferirEmSegundoPlanoAsync(conferir, id, cts);
    }

    private void CancelarAConferenciaDoArquivo()
    {
        if (Interlocked.Exchange(ref _conferenciaDoArquivo, null) is { } cts)
        {
            cts.Cancel(); // o cancelamento chega ao calculo do hash; o CTS e descartado quando a tarefa termina
        }

        if (AvisoDeArquivoAlterado is not null)
        {
            AvisoDeArquivoAlterado = null;
        }
    }

    private async Task ConferirEmSegundoPlanoAsync(IConferirArquivoDoLivro conferir, LivroId id, CancellationTokenSource cts)
    {
        try
        {
            // Fora da thread da interface: o hash de um PDF grande leva segundos num disco lento e a pessoa ja esta lendo.
            var resultado = await Task.Run(() => conferir.ExecutarAsync(id, cts.Token), CancellationToken.None).ConfigureAwait(true);
            if (cts.IsCancellationRequested || Estado != EstadoDoLeitor.Lendo || LivroAtual != id)
            {
                return; // o livro fechou ou trocou enquanto o hash corria: o resultado e de outra leitura
            }

            if (resultado.Falhou)
            {
                _log.LogInformation("Leitor: o arquivo do livro {LivroId} nao foi conferido ({Codigo}).", id, resultado.Erro.Codigo);
                return;
            }

            if (resultado.Valor.MostrarFaixa)
            {
                AvisoDeArquivoAlterado = new AvisoDeArquivoAlterado(TextosDeArquivoAlterado.Linha1, TextosDeArquivoAlterado.Linha2, resultado.Valor.HashAtual);
            }
        }
        catch (OperationCanceledException)
        {
            // Voltar ou outro livro cancelou: nada a mostrar.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Leitor: erro inesperado ao conferir o arquivo do livro.");
        }
        finally
        {
            Interlocked.CompareExchange(ref _conferenciaDoArquivo, null, cts);
            cts.Dispose();
        }
    }

    private bool PodeRestaurarDeUmBackup() =>
        Estado == EstadoDoLeitor.Lendo && AvisoDeArquivoAlterado is not null && MotivoDoBloqueio is null && _colaboradores.Estante is not null;

    /// <summary>
    /// "Restaurar de um backup…" da faixa: abre o seletor do backup SEM sair do livro. Cancelou: nada muda. Escolheu: grava a posição, volta à Estante (se uma nota com texto
    /// sem gravar impedir, fica no livro e nada é restaurado) e segue no fluxo de restauração existente (a pergunta Agora × No backup é dele).
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeRestaurarDeUmBackup))]
    public async Task RestaurarDeUmBackupAsync()
    {
        if (!PodeRestaurarDeUmBackup() || _seletorAberto || _colaboradores.Estante is not { } estante)
        {
            return;
        }

        string? arquivo;
        _seletorAberto = true;
        try
        {
            arquivo = estante.EscolherArquivoDeBackup();
        }
        finally
        {
            _seletorAberto = false;
        }

        if (string.IsNullOrEmpty(arquivo) || !PodeRestaurarDeUmBackup())
        {
            return; // cancelou (ou o Leitor encerrou enquanto o seletor estava aberto): nada muda
        }

        if (!await VoltarSeguroAsync().ConfigureAwait(true))
        {
            return;
        }

        RestauracaoDoLeitor = IniciarRestauracaoComSegurancaAsync(estante, arquivo);
    }

    private async Task IniciarRestauracaoComSegurancaAsync(IPonteDaEstante estante, string arquivo)
    {
        try
        {
            await estante.RestaurarDeArquivoAsync(arquivo).ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao iniciar a restauracao escolhida pela faixa de arquivo alterado.");
        }
    }

    /// <summary>
    /// O X da faixa: some na hora e grava a dispensa para a versão atual do arquivo (o hash que a conferência devolveu); se o arquivo mudar de novo a faixa volta. Falhar ao
    /// gravar só vai para o log: a faixa já saiu desta leitura e volta na próxima abertura.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeDispensarOAvisoDeArquivoAlterado))]
    public async Task DispensarAvisoDeArquivoAlteradoAsync()
    {
        if (AvisoDeArquivoAlterado is not { } aviso || LivroAtual is not { } livro)
        {
            return;
        }

        AvisoDeArquivoAlterado = null;
        if (aviso.HashAtual is not { } versao || _colaboradores.DispensarAvisoDeArquivoAlterado is not { } dispensar)
        {
            return;
        }

        try
        {
            var gravou = await dispensar.ExecutarAsync(livro, versao, CancellationToken.None).ConfigureAwait(true);
            if (gravou.Falhou)
            {
                _log.LogWarning("Leitor: a dispensa do aviso de arquivo alterado nao foi gravada ({Codigo}).", gravou.Erro.Codigo);
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Leitor: erro ao gravar a dispensa do aviso de arquivo alterado.");
        }
    }

    private bool PodeDispensarOAvisoDeArquivoAlterado() => AvisoDeArquivoAlterado is not null;
}
