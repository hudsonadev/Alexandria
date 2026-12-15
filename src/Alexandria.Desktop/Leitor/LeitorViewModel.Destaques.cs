using System.Collections.ObjectModel;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Destaques do Leitor (E4-2). Contrato para a tela e para o E4-3 (painel e notas):
/// <list type="bullet">
/// <item><see cref="Destaques"/> (somente leitura, ordem pagina, criacao, id) e <see cref="ContagemDeDestaques"/> do livro aberto;
/// cada <see cref="Destaque"/> traz pagina e citacao. Carregados depois da abertura e enviados ao viewer (<c>definirDestaques</c>).</item>
/// <item><see cref="DestacarSelecaoCommand"/>: destaca a selecao atual (Ctrl+H, ou o botao da barra do viewer). Uma gravacao por vez; falha
/// grava nada, mantem a selecao e mostra o aviso compartilhado <see cref="AvisoDeMarcador"/>/<see cref="ErroDeMarcador"/> (faixa unica de
/// erro de gravacao do Leitor). Sucesso (inclusive "ja estava destacado") limpa a selecao.</item>
/// <item><see cref="DestaqueClicado"/> avisa que a pessoa clicou num destaque desenhado (so ids conhecidos). Sem painel ainda.</item>
/// <item><see cref="ExcluirDestaqueAsync"/> existe e fala com o viewer (<c>removerDestaque</c>); a UI de excluir e do E4-3.</item>
/// </list>
/// </summary>
public sealed partial class LeitorViewModel
{
    /// <summary>Quantos destaques de uma vez o <c>definirDestaques</c> leva; o resto vai com <c>adicionarDestaque</c>.</summary>
    private const int DestaquesPorLote = LimitesDoProtocolo.DestaquesPorDefinicao;

    private readonly ObservableCollection<Destaque> _destaques = [];
    private readonly SemaphoreSlim _filaDeDestaque = new(1, 1);

    /// <summary>Destaques do livro aberto, em ordem estavel.</summary>
    public IReadOnlyList<Destaque> Destaques => _destaques;

    /// <summary>O usuario clicou num destaque desenhado (id conhecido). O painel do E4-3 reage a isto.</summary>
    public event EventHandler<Guid>? DestaqueClicado;

    private void LimparDestaques()
    {
        _destaques.Clear();
        ContagemDeDestaques = 0;
    }

    private void SubstituirDestaques(IReadOnlyList<Destaque> itens)
    {
        _destaques.Clear();
        foreach (var d in itens)
        {
            _destaques.Add(d);
        }

        ContagemDeDestaques = _destaques.Count;
        OnPropertyChanged(nameof(Destaques));
    }

    /// <summary>Le os destaques do livro e manda ao viewer. Falha aqui nao derruba a leitura: o livro abre sem destaques desenhados.</summary>
    private async Task CarregarDestaquesAsync(LivroId id, IViewerDoLeitor viewer, CancellationToken ct)
    {
        if (_colaboradores.ListarDestaques is not { } listar)
        {
            return;
        }

        try
        {
            var lista = await listar.ExecutarAsync(id, ct).ConfigureAwait(true);
            if (lista.Falhou)
            {
                _log.LogWarning("Leitor: os destaques do livro {LivroId} nao foram lidos ({Codigo}).", id, lista.Erro.Codigo);
                return;
            }

            SubstituirDestaques(lista.Valor.Itens);
            var itens = lista.Valor.Itens.Select(d => DestaqueNoViewer.De(d, TemNotaOsDestaque(d.Id))).OfType<DestaqueNoViewer>().ToList();
            AtualizarDestaquesDoPainel();
            var primeiro = await viewer.DefinirDestaquesAsync(itens.Take(DestaquesPorLote).ToList()).ConfigureAwait(true);
            if (primeiro.Falhou)
            {
                _log.LogWarning("Leitor: o viewer nao recebeu os destaques ({Codigo}).", primeiro.Erro.Codigo);
                return;
            }

            foreach (var resto in itens.Skip(DestaquesPorLote))
            {
                await viewer.AdicionarDestaqueAsync(resto).ConfigureAwait(true);
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException)
        {
            _log.LogWarning(e, "Leitor: erro ao enviar os destaques ao viewer.");
        }
    }

    /// <summary>Destaca a selecao atual (Ctrl+H, ou o botao da barra quando a selecao do clique nao esta no estado).</summary>
    [RelayCommand]
    public Task DestacarSelecaoAsync() => DestacarAsync(SelecaoAtual, exigirVigente: true);

    private void AoAcionarSelecao(AcaoDaSelecao acao)
    {
        if (Estado != EstadoDoLeitor.Lendo)
        {
            return;
        }

        _ = acao.Acao == AcaoDeSelecao.Anotar ? AnotarComSegurancaAsync(acao.Selecao) : DestacarComSegurancaAsync(acao.Selecao);
    }

    private async Task DestacarComSegurancaAsync(SelecaoDoLeitor selecao)
    {
        try
        {
            await DestacarAsync(selecao).ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Leitor: erro inesperado ao destacar.");
        }
    }

    /// <param name="selecao">O que gravar.</param>
    /// <param name="exigirVigente">
    /// Comando do host (Ctrl+H): a selecao foi pega do estado e ESPERA na fila; se, enquanto esperava, o viewer informou outra (cresceu para
    /// 3 paginas, foi limpa), o comando nao grava. A acao da barra do viewer traz a propria selecao, calculada no clique: nao se compara.
    /// </param>
    internal async Task DestacarAsync(SelecaoDoLeitor selecao, bool exigirVigente = false)
    {
        if (Estado != EstadoDoLeitor.Lendo || !selecao.PodeGravar || LivroAtual is not { } livro || _colaboradores.CriarDestaque is not { } criar)
        {
            return; // sem selecao inteira nada e gravado (selecao incompleta nunca vira destaque)
        }

        await _filaDeDestaque.WaitAsync().ConfigureAwait(true);
        try
        {
            if (Estado != EstadoDoLeitor.Lendo || LivroAtual != livro || (exigirVigente && !SelecaoAindaVale(selecao)))
            {
                return;
            }

            var trechos = selecao.Paginas
                .Select(p => new TrechoParaDestacar(new NumeroPagina(p.Pagina), p.Retangulos, p.Citacao))
                .ToList();
            var resultado = await criar.ExecutarAsync(livro, trechos, CancellationToken.None).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                // A selecao continua: a pessoa tenta de novo sem refazer o gesto.
                RegistrarErroDeAnotacao(resultado.Erro, OperacaoDeAnotacao.Destacar);
                return;
            }

            ErroDeAnotacao = null;
            var criados = resultado.Valor.Criados;
            FecharDesfazeresDeDestaqueDasPaginas(criados.Select(d => d.Pagina.Valor));
            foreach (var destaque in criados)
            {
                _destaques.Add(destaque);
            }

            ContagemDeDestaques = resultado.Valor.TotalNoLivro;
            OnPropertyChanged(nameof(Destaques));
            AtualizarDestaquesDoPainel();
            if (_viewer is { } viewer && _documentoNoViewer)
            {
                foreach (var destaque in criados)
                {
                    if (DestaqueNoViewer.De(destaque) is { } paraDesenhar)
                    {
                        var enviou = await viewer.AdicionarDestaqueAsync(paraDesenhar).ConfigureAwait(true);
                        if (enviou.Falhou)
                        {
                            _log.LogWarning("Leitor: o viewer nao desenhou o destaque ({Codigo}).", enviou.Erro.Codigo);
                        }
                    }
                }
            }

            await LimparSelecaoAsync().ConfigureAwait(true); // gravado (ou ja existia): a barra some
        }
        finally
        {
            _filaDeDestaque.Release();
        }
    }

    /// <summary>
    /// Exclui o destaque. Com <see cref="ColaboradoresDoLeitor.ExcluirDestaqueComDesfazer"/> (o app), um destaque SEM nota vira a linha "Destaque excluido · Desfazer" por 5 s
    /// (E7-5, A-05: o desenho sai da pagina na hora; <see cref="DesfazerExclusaoDeDestaqueCommand"/> o devolve); com nota vale a confirmacao da tela, sem desfazer. Sem esse colaborador
    /// (testes antigos) cai no <see cref="ColaboradoresDoLeitor.ExcluirDestaque"/>, sem desfazer. Falha: aviso compartilhado, nada muda.
    /// </summary>
    public async Task<bool> ExcluirDestaqueAsync(Guid destaqueId)
    {
        if (Estado != EstadoDoLeitor.Lendo || LivroAtual is not { } livro)
        {
            return false;
        }

        DestaquesDoLivro restantes;
        InstantaneoDeDestaque? instantaneo = null;
        var oferecerDesfazer = false;
        if (_colaboradores.ExcluirDestaqueComDesfazer is { } comDesfazer)
        {
            var feita = await comDesfazer.ExecutarAsync(livro, destaqueId, CancellationToken.None).ConfigureAwait(true);
            if (feita.Falhou)
            {
                RegistrarErroDeAnotacao(feita.Erro, OperacaoDeAnotacao.ExcluirDestaque);
                return false;
            }

            restantes = feita.Valor.Restantes;
            instantaneo = feita.Valor.Instantaneo;
            oferecerDesfazer = feita.Valor.PodeDesfazer;
        }
        else if (_colaboradores.ExcluirDestaque is { } excluir)
        {
            var resultado = await excluir.ExecutarAsync(livro, destaqueId, CancellationToken.None).ConfigureAwait(true);
            if (resultado.Falhou)
            {
                RegistrarErroDeAnotacao(resultado.Erro, OperacaoDeAnotacao.ExcluirDestaque);
                return false;
            }

            restantes = resultado.Valor;
        }
        else
        {
            return false;
        }

        ErroDeAnotacao = null;
        var tinhaNota = _notas.FirstOrDefault(n => n.DestaqueId == destaqueId);
        var itemDoPainel = _destaquesNoPainel.FirstOrDefault(d => d.Id == destaqueId);
        SubstituirDestaques(restantes.Itens);
        if (tinhaNota is not null)
        {
            // O banco poe highlight_id = NULL (SET NULL): a nota continua, agora de pagina.
            tinhaNota.DestaqueId = null;
            tinhaNota.Citacao = null;
            AvisoInformativoDoPainel = TextosDeNotas.AvisoDaNotaQueVirouDePagina(tinhaNota.Pagina);
        }

        if (oferecerDesfazer && instantaneo is not null && itemDoPainel is not null && tinhaNota is null)
        {
            IniciarJanelaDeDesfazerDeDestaque(itemDoPainel, instantaneo); // antes de atualizar a lista: a linha de desfazer fica no lugar do destaque
            AnuncioDoPainel = TextosDeNotas.AnuncioDeDestaqueExcluido(itemDoPainel.Pagina);
        }

        AtualizarDestaquesDoPainel();
        if (_viewer is { } viewer && _documentoNoViewer)
        {
            await RemoverDoViewerSemFalharAsync(viewer, destaqueId).ConfigureAwait(true);
        }

        return true;
    }

    /// <summary>
    /// O banco ja excluiu e o painel ja mostra a lista nova: o viewer ficar sem apagar o desenho nao desfaz a exclusao nem avisa a pessoa (o desenho aprovado nao tem texto para isso).
    /// Vai para o log, sem excecao para quem chamou; o destaque some da pagina ao reabrir o livro (a carga ao abrir le o banco, que e a verdade).
    /// </summary>
    private async Task RemoverDoViewerSemFalharAsync(IViewerDoLeitor viewer, Guid destaqueId)
    {
        try
        {
            var removido = await viewer.RemoverDestaqueAsync(destaqueId).ConfigureAwait(true);
            if (removido.Falhou)
            {
                _log.LogWarning("Leitor: o destaque {DestaqueId} foi excluido do banco, mas o viewer nao o apagou da pagina ({Codigo}); os destaques do livro serao redesenhados.", destaqueId, removido.Erro.Codigo);
                await RedesenharOsDestaquesAsync(viewer).ConfigureAwait(true);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            _log.LogWarning(e, "Leitor: o destaque {DestaqueId} foi excluido do banco, mas o viewer falhou ao apagar o desenho; some ao reabrir o livro.", destaqueId);
        }
    }

    /// <summary>
    /// E7-5 (A-05, risco R-L7): o viewer nao apagou o desenho do destaque excluido; a pagina mentiria. Manda de novo a lista de destaques que o banco tem
    /// (<c>definirDestaques</c> substitui tudo no viewer). Melhor esforco: falha so vai para o log.
    /// </summary>
    private async Task RedesenharOsDestaquesAsync(IViewerDoLeitor viewer)
    {
        try
        {
            var itens = _destaques.Select(d => DestaqueNoViewer.De(d, TemNotaOsDestaque(d.Id))).OfType<DestaqueNoViewer>().ToList();
            var primeiro = await viewer.DefinirDestaquesAsync(itens.Take(DestaquesPorLote).ToList()).ConfigureAwait(true);
            if (primeiro.Falhou)
            {
                _log.LogWarning("Leitor: o viewer nao aceitou o redesenho dos destaques ({Codigo}).", primeiro.Erro.Codigo);
                return;
            }

            foreach (var resto in itens.Skip(DestaquesPorLote))
            {
                await viewer.AdicionarDestaqueAsync(resto).ConfigureAwait(true);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or InvalidOperationException)
        {
            _log.LogWarning(e, "Leitor: erro ao redesenhar os destaques depois de uma exclusao.");
        }
    }

    private void AoClicarDestaque(Guid id)
    {
        if (Estado != EstadoDoLeitor.Lendo || !_destaques.Any(d => d.Id == id))
        {
            return;
        }

        _log.LogInformation("Leitor: destaque {DestaqueId} clicado.", id);
        DestaqueClicado?.Invoke(this, id);

        // E4-3 (ligacao minima feita pela tela): o contrato de Notas.cs diz que o clique no destaque o seleciona no painel e pede ao painel que o
        // mostre; so o pino fazia isso. A nota ligada vai junto no pedido; o destaque nao abre edicao (so o pino abre).
        SelecionarDestaque(id);
        PainelDeveAbrirItem?.Invoke(this, new ItemSolicitadoNoPainel(OrigemDoItemSolicitado.Destaque, id, _notas.FirstOrDefault(n => n.DestaqueId == id)?.Id));
    }
}
