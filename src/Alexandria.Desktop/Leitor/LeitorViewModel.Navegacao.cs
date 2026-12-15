using System.Globalization;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Zoom e "ir para a página" do Leitor (E3-4). São os comandos do leitor (<c>ComandoDoLeitor</c>, ARCHITECTURE 3.10): o mesmo comando
/// serve ao botão, ao <c>KeyBinding</c> do WPF (foco fora do WebView2) e ao atalho que o viewer manda (foco no WebView2), um dono por tecla.
/// <para>
/// Contrato para a tela (Demeter): <see cref="ZoomMaisCommand"/> (Ctrl++), <see cref="ZoomMenosCommand"/> (Ctrl+-),
/// <see cref="AjustarALarguraCommand"/> (Ctrl+0) e <see cref="AjustarAPaginaCommand"/> (sem tecla). Ctrl+G: ligue o <c>KeyBinding</c> a
/// <see cref="PedirIrParaPaginaCommand"/> e abra o campo/diálogo em <see cref="IrParaPaginaSolicitada"/>; ao confirmar chame
/// <see cref="IrParaPaginaDigitadaAsync"/> e mostre <see cref="ErroDaPaginaDigitada"/> se falhar (o texto final é da tela). O zoom e a
/// página que a barra mostra continuam vindo de <see cref="ZoomAtual"/> e <see cref="PaginaAtual"/> (o viewer confirma por <c>posicaoMudou</c>).
/// </para>
/// <para>
/// Passos: ver <see cref="PassosDeZoom"/> (50% a 400%). Quem está em "ajustar" sobe ou desce a partir da escala efetiva que o viewer
/// informou. Vários passos seguidos antes de o viewer responder somam: o ViewModel parte do último fator pedido, não do último informado.
/// </para>
/// </summary>
public sealed partial class LeitorViewModel
{
    private const int TamanhoMaximoDoTextoDaPagina = 32;

    // Ultimo fator pedido ao viewer (nulo = ajustar ou nada pedido ainda). Evita que teclas repetidas partam de um zoom ja velho.
    private double? _fatorPretendido;

    /// <summary>Ctrl+G: a tela deve abrir o campo para digitar a página. Só dispara no estado Lendo.</summary>
    public event EventHandler? IrParaPaginaSolicitada;

    /// <summary>Último erro de <see cref="IrParaPaginaDigitadaAsync"/> (texto que não é número, ou página fora do livro); nulo quando deu certo ou ao abrir outro livro.</summary>
    [ObservableProperty]
    private Erro? _erroDaPaginaDigitada;

    private bool PodeNavegar => Estado == EstadoDoLeitor.Lendo;

    // ---------- zoom ----------

    /// <summary>Sobe um passo (Ctrl++, Ctrl+roda para cima). No máximo (400%) não faz nada.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegar))]
    public Task ZoomMaisAsync() => MudarPorPassoAsync(PassosDeZoom.Proximo);

    /// <summary>Desce um passo (Ctrl+-, Ctrl+roda para baixo). No mínimo (50%) não faz nada.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegar))]
    public Task ZoomMenosAsync() => MudarPorPassoAsync(PassosDeZoom.Anterior);

    /// <summary>Ctrl+0: volta ao "ajustar à largura" (escala máxima de 125%). Já estando nele, não faz nada.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegar))]
    public async Task AjustarALarguraAsync()
    {
        if (_fatorPretendido is null && ZoomAtual.Modo == ModoDeZoomDoViewer.Ajustar)
        {
            return;
        }

        await DefinirZoomAsync(ZoomDoViewer.AjustarALargura).ConfigureAwait(true);
    }

    /// <summary>Ajusta a página inteira à altura e à largura. Sem tecla na UI do G3; nesse modo ←/→ do viewer viram página.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegar))]
    public async Task AjustarAPaginaAsync()
    {
        if (_fatorPretendido is null && ZoomAtual.Modo == ModoDeZoomDoViewer.Pagina)
        {
            return;
        }

        await DefinirZoomAsync(ZoomDoViewer.AjustarAPagina).ConfigureAwait(true);
    }

    private async Task MudarPorPassoAsync(Func<double, double?> passo)
    {
        if (!PodeNavegar)
        {
            return;
        }

        var alvo = passo(_fatorPretendido ?? EscalaEfetiva());
        if (alvo is { } fator)
        {
            await DefinirZoomAsync(ZoomDoViewer.ComFator(fator)).ConfigureAwait(true);
        }
    }

    /// <summary>A escala em uso segundo o último evento do viewer; 1,0 se ainda não houver número utilizável.</summary>
    private double EscalaEfetiva() => ZoomAtual.Valor is { } v && double.IsFinite(v) && v > 0 ? v : 1.0;

    // ---------- ir para a pagina ----------

    /// <summary>Ctrl+G (do viewer ou do <c>KeyBinding</c>): pede à tela o campo de página. Fora do estado Lendo não faz nada.</summary>
    [RelayCommand(CanExecute = nameof(PodeNavegar))]
    public void PedirIrParaPagina()
    {
        if (PodeNavegar)
        {
            IrParaPaginaSolicitada?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Vai à página que a pessoa digitou. Aceita só número inteiro (espaços nas pontas são ignorados) entre 1 e <see cref="TotalPaginas"/>.
    /// Falhas, todas sem tocar no viewer: <c>leitor_pagina_digitada_invalida</c> (vazio, letras, decimal, NaN), <c>leitor_pagina_fora_do_livro</c>
    /// (0, negativo, maior que o total) e <c>viewer_indisponivel</c> (nenhum livro aberto). O erro também fica em <see cref="ErroDaPaginaDigitada"/>.
    /// </summary>
    public async Task<Resultado> IrParaPaginaDigitadaAsync(string? texto)
    {
        if (!PodeNavegar || _viewer is not { } viewer)
        {
            return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.ViewerIndisponivel));
        }

        var pagina = ValidarPaginaDigitada(texto, TotalPaginas);
        if (pagina.Falhou)
        {
            ErroDaPaginaDigitada = pagina.Erro;
            return pagina;
        }

        var resultado = await viewer.IrParaPaginaAsync(pagina.Valor).ConfigureAwait(true);
        if (resultado.Falhou)
        {
            _log.LogWarning("Leitor: o viewer recusou ir para a pagina digitada ({Codigo}).", resultado.Erro.Codigo);
        }

        ErroDaPaginaDigitada = resultado.Falhou ? resultado.Erro : null;
        return resultado;
    }

    /// <summary>Regra pura do texto digitado (testável sem viewer): inteiro de 1 a <paramref name="totalPaginas"/>.</summary>
    internal static Resultado<int> ValidarPaginaDigitada(string? texto, int totalPaginas)
    {
        var limpo = texto?.Trim();
        if (string.IsNullOrEmpty(limpo) || limpo.Length > TamanhoMaximoDoTextoDaPagina || !SoDigitosComSinal(limpo))
        {
            return Resultado<int>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.PaginaDigitadaInvalida));
        }

        // Muitos digitos (estouro) ainda e "um numero": so que fora do livro.
        if (!long.TryParse(limpo, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var valor) || valor < 1 || valor > totalPaginas)
        {
            return Resultado<int>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Leitor.PaginaForaDoLivro));
        }

        return Resultado<int>.Ok((int)valor);
    }

    private static bool SoDigitosComSinal(string texto)
    {
        var inicio = texto[0] is '+' or '-' ? 1 : 0;
        if (inicio == texto.Length)
        {
            return false;
        }

        for (var i = inicio; i < texto.Length; i++)
        {
            if (texto[i] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    private void NotificarComandosDeNavegacao()
    {
        ZoomMaisCommand.NotifyCanExecuteChanged();
        ZoomMenosCommand.NotifyCanExecuteChanged();
        AjustarALarguraCommand.NotifyCanExecuteChanged();
        AjustarAPaginaCommand.NotifyCanExecuteChanged();
        PedirIrParaPaginaCommand.NotifyCanExecuteChanged();
        PedirBuscaCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Atalho que chegou do viewer e e comando de navegacao. Devolve <c>false</c> se a combinacao nao e deste grupo.</summary>
    private bool TentarAtalhoDeNavegacao(string combinacao)
    {
        switch (combinacao)
        {
            case "Ctrl++":
                _ = ExecutarComSegurancaAsync(ZoomMaisAsync, "zoom +");
                return true;
            case "Ctrl+-":
                _ = ExecutarComSegurancaAsync(ZoomMenosAsync, "zoom -");
                return true;
            case "Ctrl+0":
                _ = ExecutarComSegurancaAsync(AjustarALarguraAsync, "ajustar");
                return true;
            case "Ctrl+G":
                PedirIrParaPagina();
                return true;
            case "Ctrl+F":
                PedirBusca(); // E5-4: foco no campo "Buscar neste livro" (a tela)
                return true;
            default:
                return false;
        }
    }

    private async Task ExecutarComSegurancaAsync(Func<Task> operacao, string nome)
    {
        try
        {
            await operacao().ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado no atalho {Atalho}.", nome);
        }
    }
}
