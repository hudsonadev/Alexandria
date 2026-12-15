using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Ctrl+O no Leitor (LEITOR-ERROS.md 13.1). Contrato para a tela: ligue um <c>KeyBinding</c> Ctrl+O a
/// <see cref="AbrirSeletorDeImportacaoCommand"/> (vale em Lendo, Esqueleto e Erro; o Chromium não o consome: ver relatório do E3-5).
/// <list type="bullet">
/// <item>Importação já em andamento: não abre o seletor (igual à Estante), sem aviso.</item>
/// <item>Cancelou o seletor: nada muda (mesmo livro, mesma posição).</item>
/// <item>Escolheu arquivos: faz o Voltar normal (grava a posição, fecha o documento, <see cref="IShell.MostrarEstante"/>) e só então inicia a
/// importação pela Estante com os caminhos escolhidos. Duplicata, erros por arquivo e resumo ficam por conta da Estante (que os segura enquanto
/// não está à vista). <see cref="ImportacaoDoLeitor"/> é a tarefa da importação, para os testes esperarem o fim.</item>
/// </list>
/// </summary>
public sealed partial class LeitorViewModel
{
    private bool _seletorAberto;

    /// <summary>A importação que o último Ctrl+O iniciou (completa quando ela termina); <c>Task.CompletedTask</c> se nenhuma.</summary>
    public Task ImportacaoDoLeitor { get; private set; } = Task.CompletedTask;

    private bool PodeAbrirOSeletor => Estado is EstadoDoLeitor.Abrindo or EstadoDoLeitor.Lendo or EstadoDoLeitor.Erro && MotivoDoBloqueio is null;

    /// <summary>"Indisponivel ate o backup terminar" durante um backup ou uma restauracao (Ctrl+O e "Remover…" do erro ficam desligados); nulo sem bloqueio.</summary>
    public string? MotivoDoBloqueio => _colaboradores.Estante?.MotivoDoBloqueio;

    /// <summary>"Remover…" do erro "arquivo ausente" livre (sem backup em andamento).</summary>
    public bool RemoverLivroLiberado => MotivoDoBloqueio is null;

    private void AoMudarOBloqueio(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(MotivoDoBloqueio));
        OnPropertyChanged(nameof(RemoverLivroLiberado));
        AbrirSeletorDeImportacaoCommand.NotifyCanExecuteChanged();
        RemoverLivroCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Abre o seletor de PDFs do Windows (sobre o Leitor). A página continua à vista; nada é gravado até a pessoa escolher arquivos.
    /// Sem seletor ou sem Estante configurados, não faz nada.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeAbrirOSeletor))]
    public async Task AbrirSeletorDeImportacaoAsync()
    {
        if (!PodeAbrirOSeletor || _seletorAberto || _colaboradores.Seletor is not { } seletor || _colaboradores.Estante is not { } estante)
        {
            return;
        }

        if (estante.ImportacaoEmAndamento)
        {
            return; // sem aviso (o design): na Estante o botão Importar também dá lugar ao progresso
        }

        IReadOnlyList<string>? escolhidos;
        _seletorAberto = true;
        try
        {
            escolhidos = seletor.EscolherPdfs();
        }
        finally
        {
            _seletorAberto = false;
        }

        if (escolhidos is not { Count: > 0 } || !PodeAbrirOSeletor)
        {
            return; // cancelou (ou o Leitor encerrou enquanto o seletor estava aberto): nada muda
        }

        if (!await VoltarSeguroAsync().ConfigureAwait(true))
        {
            return; // uma nota com texto sem gravar, copiar ou descartar nao deixa o Leitor (E7-5, A-06): nada e importado agora
        }

        ImportacaoDoLeitor = IniciarImportacaoComSegurancaAsync(estante, escolhidos);
    }

    private async Task IniciarImportacaoComSegurancaAsync(IPonteDaEstante estante, IReadOnlyList<string> caminhos)
    {
        try
        {
            await estante.ImportarAsync(caminhos).ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao iniciar a importacao escolhida pelo Ctrl+O.");
        }
    }
}
