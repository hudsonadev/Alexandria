namespace Alexandria.Desktop.Estante;

// A Estante pode estar fora da tela (o Leitor aberto) com uma importacao correndo (LEITOR-ERROS 13.1, "livro aberto durante a
// importacao"). Nada de dialogo nem aviso pode aparecer sobre o WebView2: o lote espera na duplicata, e erros por arquivo, resumo e
// avisos ficam guardados ate a Estante voltar. A janela (ShellDaJanela) avisa aqui qual tela esta a vista.
public sealed partial class EstanteViewModel
{
    private readonly List<Action> _retidos = [];
    private TaskCompletionSource? _esperandoVoltar;
    private bool _visivel = true;

    /// <summary>A Estante esta a vista (nao esta debaixo do Leitor). Comeca verdadeiro.</summary>
    public bool Visivel => _visivel;

    /// <summary>Quantos avisos e dialogos de importacao estao guardados esperando a Estante voltar (para testes).</summary>
    public int AvisosRetidos => _retidos.Count;

    /// <summary>
    /// A janela mostrou o Leitor (<c>false</c>) ou voltou para a Estante (<c>true</c>). Ao voltar, libera na ordem o que ficou guardado e
    /// destrava a pergunta de duplicata que o lote esperava. Chamado na thread da interface.
    /// </summary>
    public void DefinirVisivel(bool visivel)
    {
        if (_visivel == visivel)
        {
            return;
        }

        _visivel = visivel;
        if (!visivel)
        {
            return;
        }

        var espera = _esperandoVoltar;
        _esperandoVoltar = null;
        var guardados = _retidos.ToArray();
        _retidos.Clear();
        foreach (var acao in guardados)
        {
            acao();
        }

        espera?.TrySetResult();
    }

    /// <summary>Executa agora se a Estante esta a vista; senao guarda para quando ela voltar.</summary>
    private void ExecutarQuandoVisivel(Action acao)
    {
        if (_visivel)
        {
            acao();
        }
        else
        {
            _retidos.Add(acao);
        }
    }

    private void PublicarQuandoVisivel(AvisoViewModel aviso) => ExecutarQuandoVisivel(() => Avisos.Publicar(aviso));

    /// <summary>Termina quando a Estante esta a vista; cancelar o token (parar a importacao) lanca <see cref="OperationCanceledException"/>.</summary>
    private Task AguardarEstanteVisivelAsync(CancellationToken ct)
    {
        if (_visivel)
        {
            return Task.CompletedTask;
        }

        _esperandoVoltar ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return _esperandoVoltar.Task.WaitAsync(ct);
    }
}
