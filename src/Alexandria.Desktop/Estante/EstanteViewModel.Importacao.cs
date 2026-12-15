using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Servicos;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Alexandria.Desktop.Estante;

// Importacao (E2-4 na tela): botao, Ctrl+O, soltar arquivos ou pasta; progresso na barra; capas "Importando" e "Na fila" na grade;
// dialogo de duplicata; erro por item; aviso de fim so se houve pulados ou falhas (DEC-014).
public sealed partial class EstanteViewModel
{
    public const string TextoDoAvisoDeDigitalizado = "Dá para ler, marcar e anotar a página; só não dá para buscar nem destacar trechos.";
    private const int MaximoDeNomesNoResumo = 5;

    private readonly List<LivroItemViewModel> _pendentes = [];
    private readonly Dictionary<string, string> _caminhosPorNome = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _pastasDaFila = [];
    private CancellationTokenSource? _importacaoCts;
    private LivroItemViewModel? _pendenteAtual;
    private int _indiceDoPendente;
    private long? _tamanhoDoPendente;
    private int _importadosVistos;
    private int _falhasVistas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoProgresso), nameof(FracaoDoProgresso))]
    [NotifyCanExecuteChangedFor(nameof(PararImportacaoCommand), nameof(ImportarCommand))]
    private bool _importacaoEmAndamento;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoProgresso))]
    [NotifyCanExecuteChangedFor(nameof(PararImportacaoCommand))]
    private bool _importacaoCancelando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoProgresso), nameof(FracaoDoProgresso))]
    private int _importandoIndice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoDoProgresso), nameof(FracaoDoProgresso))]
    private int _importandoTotal;

    /// <summary>"Importando 2 de 5" (receitas.md, "Progresso de importacao"); "Parando…" depois de Parar importacao.</summary>
    public string TextoDoProgresso =>
        ImportacaoCancelando ? "Parando…"
        : ImportandoTotal > 0 ? $"Importando {ImportandoIndice} de {ImportandoTotal}"
        : "Importando…";

    /// <summary>De 0 a 1, para o trilho de 96 px.</summary>
    public double FracaoDoProgresso => ImportandoTotal > 0 ? Math.Clamp((double)ImportandoIndice / ImportandoTotal, 0, 1) : 0;

    /// <summary>Importar PDF e Ctrl+O: escolhe os arquivos e importa. Desligado durante uma importacao ou um dialogo.</summary>
    [RelayCommand(CanExecute = nameof(PodeImportar))]
    private async Task ImportarAsync()
    {
        var escolhidos = _seletor.EscolherPdfs();
        if (escolhidos is { Count: > 0 })
        {
            await ComSegurancaAsync(() => ImportarCaminhosAsync(escolhidos)).ConfigureAwait(true);
        }
    }

    private bool PodeImportar() => !ImportacaoBloqueada && !Dialogos.TemDialogo;

    /// <summary>
    /// Importa estes arquivos (ou pastas) agora, sem abrir o seletor: o Ctrl+O do Leitor escolheu os caminhos, voltou para a Estante e chama
    /// isto. Termina quando a importacao termina. Ignorado se ja ha uma importacao.
    /// </summary>
    public Task ImportarArquivosAsync(IReadOnlyList<string> caminhos) => ImportarCaminhosAsync(caminhos);

    /// <summary>Soltar arquivos ou pasta na janela. Ignorado se ja ha importacao.</summary>
    [RelayCommand]
    private async Task ImportarCaminhosAsync(IReadOnlyList<string>? caminhos)
    {
        if (caminhos is null || caminhos.Count == 0 || ImportacaoBloqueada)
        {
            return;
        }

        await ComSegurancaAsync(() => ExecutarImportacaoAsync(caminhos)).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(PodePararImportacao))]
    private void PararImportacao()
    {
        ImportacaoCancelando = true;
        _importacaoCts?.Cancel();
    }

    private bool PodePararImportacao() => ImportacaoEmAndamento && !ImportacaoCancelando;

    private async Task ExecutarImportacaoAsync(IReadOnlyList<string> caminhos)
    {
        ImportacaoEmAndamento = true;
        ImportacaoCancelando = false;
        ImportandoIndice = 0;
        ImportandoTotal = 0;
        _importadosVistos = 0;
        _falhasVistas = 0;
        var cts = _importacaoCts = new CancellationTokenSource();
        PrepararPendentes(caminhos);

        ResumoDoLote? resumo = null;
        try
        {
            var progresso = new ProgressoNaUi(_ui, AoProgredir);
            var resolvedor = new ResolvedorDaTela(this);
            var resultado = await Task.Run(() => _importar.ExecutarAsync(caminhos, resolvedor, progresso, cts.Token)).ConfigureAwait(true);
            if (resultado.Sucesso)
            {
                resumo = resultado.Valor;
            }
            else
            {
                PublicarQuandoVisivel(AvisoDeFalhaDoLote(resultado.Erro.Codigo));
            }
        }
        catch (OperationCanceledException)
        {
            // O lote devolve o resumo parcial em vez de lancar; se lancar, ja foi desfeito.
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Estante: a importacao terminou com erro inesperado.");
            PublicarQuandoVisivel(new AvisoViewModel("Algo deu errado na importação", MensagemInesperada, IconeDoAviso.Nenhum, ehErro: true, ficaAteFechar: true));
        }
        finally
        {
            LimparPendentes();
        }

        try
        {
            await RecarregarAsync().ConfigureAwait(true);
            if (resumo is not null)
            {
                ExecutarQuandoVisivel(() => PublicarAvisosDoFim(resumo));
            }
        }
        finally
        {
            ImportacaoEmAndamento = false;
            ImportacaoCancelando = false;
            _importacaoCts = null;
            cts.Dispose();
        }
    }

    private static AvisoViewModel AvisoDeFalhaDoLote(CodigoErro codigo) =>
        codigo == CodigosDeErro.Lote.LoteEmAndamento
            ? new AvisoViewModel("Já há uma importação em andamento", "Espere ela terminar para importar mais arquivos.", IconeDoAviso.Nenhum, ehErro: true, podeFechar: true)
            : new AvisoViewModel("Não deu para importar", "Nada foi alterado. Tente de novo.", IconeDoAviso.Nenhum, ehErro: true, podeFechar: true);

    // Pendentes: as capas "Importando · 62%" e "Na fila" ---------------------------------------------------------------------

    private void PrepararPendentes(IReadOnlyList<string> caminhos)
    {
        _pendentes.Clear();
        _caminhosPorNome.Clear();
        _pastasDaFila.Clear();
        _pendenteAtual = null;
        _indiceDoPendente = 0;
        foreach (var caminho in caminhos)
        {
            if (string.IsNullOrWhiteSpace(caminho))
            {
                continue;
            }

            if (string.Equals(Path.GetExtension(caminho), ".pdf", StringComparison.OrdinalIgnoreCase))
            {
                var nome = Path.GetFileName(caminho);
                _caminhosPorNome.TryAdd(nome, caminho);
                _pendentes.Add(LivroItemViewModel.Pendente(nome, SituacaoNaGrade.NaFila));
            }
            else
            {
                // Conteudo de pasta so se conhece quando o lote chega a cada arquivo (entao entra como o "atual").
                _pastasDaFila.Add(caminho);
            }
        }

        ReaplicarPendentes();
        RecalcularModo();
    }

    private void LimparPendentes()
    {
        _pendentes.Clear();
        _pendenteAtual = null;
        _tamanhoDoPendente = null;
        ReaplicarPendentes();
        RecalcularModo();
    }

    /// <summary>Garante que a grade termina com os pendentes (e so durante a importacao e fora da busca).</summary>
    private void ReaplicarPendentes()
    {
        var desejados = EmBusca ? [] : _pendentes;
        var primeiroPendente = Livros.Count;
        while (primeiroPendente > 0 && Livros[primeiroPendente - 1].Id is null)
        {
            primeiroPendente--;
        }

        var atuais = Livros.Skip(primeiroPendente).ToList();
        if (atuais.SequenceEqual(desejados))
        {
            return;
        }

        for (var i = Livros.Count - 1; i >= primeiroPendente; i--)
        {
            Livros.RemoveAt(i);
        }

        foreach (var pendente in desejados)
        {
            Livros.Add(pendente);
        }
    }

    private void AoProgredir(ProgressoDoLote p)
    {
        if (!ImportacaoEmAndamento)
        {
            return;
        }

        ImportandoTotal = p.Total;
        ImportandoIndice = Math.Max(ImportandoIndice, p.Indice);
        AcompanharPendenteAtual(p);

        if (p.Falhas > _falhasVistas && p.UltimaFalha is { } falha)
        {
            _falhasVistas = p.Falhas;
            MostrarErroDoItem(falha);
        }

        if (p.Importados > _importadosVistos)
        {
            _importadosVistos = p.Importados;
            _ = ComSegurancaAsync(RecarregarAsync);
        }

        if (p.Fase == FaseDoItem.Concluido)
        {
            RemoverPendenteAtual();
        }
    }

    private void AcompanharPendenteAtual(ProgressoDoLote p)
    {
        if (p.Fase == FaseDoItem.Concluido)
        {
            return;
        }

        if (_pendenteAtual is null || p.Indice != _indiceDoPendente)
        {
            RemoverPendenteAtual();
            // O titulo do pendente e o nome do arquivo com a extensao: e a mesma chave que o lote usa.
            var promovido = _pendentes.FirstOrDefault(i => i.Situacao == SituacaoNaGrade.NaFila
                && string.Equals(p.NomeArquivo, i.Titulo, StringComparison.Ordinal));
            if (promovido is null)
            {
                promovido = LivroItemViewModel.Pendente(p.NomeArquivo, SituacaoNaGrade.Importando);
                _pendentes.Add(promovido);
                ReaplicarPendentes();
            }

            promovido.Situacao = SituacaoNaGrade.Importando;
            _pendenteAtual = promovido;
            _indiceDoPendente = p.Indice;
            _tamanhoDoPendente = _caminhosPorNome.TryGetValue(p.NomeArquivo, out var caminho) ? _explorador.TamanhoDoArquivo(caminho) : null;
            RecalcularModo();
        }

        _pendenteAtual.PercentualImportando = p.Fase == FaseDoItem.Copiando && _tamanhoDoPendente is > 0 and var tamanho
            ? (int)Math.Clamp(p.BytesCopiados * 100 / tamanho, 0, 99)
            : null;
    }

    private void RemoverPendenteAtual()
    {
        if (_pendenteAtual is null)
        {
            return;
        }

        _pendentes.Remove(_pendenteAtual);
        _pendenteAtual = null;
        _tamanhoDoPendente = null;
        ReaplicarPendentes();
        RecalcularModo();
    }

    // Erro por item, duplicata e aviso de fim ---------------------------------------------------------------------------------

    private void MostrarErroDoItem(FalhaDoItem falha)
    {
        // O caminho de origem e conferido agora (as pastas da fila mudam); o dialogo so aparece quando a Estante esta a vista.
        var dialogo = new ErroDeImportacaoViewModel(falha.NomeArquivo, falha.Codigo, CaminhoDeOrigem(falha.NomeArquivo), _explorador.MostrarNaPasta);
        ExecutarQuandoVisivel(() => _ = Dialogos.MostrarAsync(dialogo));
    }

    /// <summary>Onde o arquivo estava: o caminho escolhido ou solto, ou o arquivo dentro de uma das pastas soltas.</summary>
    private string? CaminhoDeOrigem(string nome)
    {
        if (_caminhosPorNome.TryGetValue(nome, out var caminho))
        {
            return caminho;
        }

        foreach (var pasta in _pastasDaFila)
        {
            var candidato = Path.Combine(pasta, nome);
            if (_explorador.TamanhoDoArquivo(candidato) is not null)
            {
                return candidato;
            }
        }

        return null;
    }

    private void PublicarAvisosDoFim(ResumoDoLote resumo)
    {
        LivroId? primeiroDigitalizado = null;
        foreach (var item in resumo.Importados.Where(i => i.Livro.SituacaoTexto == SituacaoTexto.SemCamadaDeTexto))
        {
            primeiroDigitalizado ??= item.Livro.Id;
            Avisos.Publicar(new AvisoViewModel(
                $"“{item.Livro.Titulo}” entrou como PDF digitalizado", TextoDoAvisoDeDigitalizado, IconeDoAviso.SemBusca, podeFechar: true, livroCitado: item.Livro.Id));
        }

        // DEC-014: o resumo so aparece quando houve pulados ou falhas.
        if (resumo.PrecisaAviso)
        {
            Avisos.Publicar(AvisoDeResumo(resumo));
        }

        if (primeiroDigitalizado is { } id)
        {
            FocoNoLivroSolicitado?.Invoke(this, id);
        }
    }

    internal static AvisoViewModel AvisoDeResumo(ResumoDoLote resumo)
    {
        var entraram = resumo.Importados.Count == 1 ? "1 entrou" : $"{resumo.Importados.Count} entraram";
        var partes = new List<string> { entraram };
        if (resumo.PuladosPorDuplicata.Count > 0)
        {
            partes.Add(FormatadorDeTextos.Plural(resumo.PuladosPorDuplicata.Count, "pulado", "pulados"));
        }

        if (resumo.Falhas.Count > 0)
        {
            partes.Add(resumo.Falhas.Count == 1 ? "1 falhou" : $"{resumo.Falhas.Count} falharam");
        }

        var abertura = resumo.Cancelado ? "Importação parada" : "Importação concluída";
        var linhas = new List<string>();
        if (resumo.PuladosPorDuplicata.Count > 0)
        {
            linhas.Add("Pulados (já estavam na biblioteca): " + ListarNomes(resumo.PuladosPorDuplicata.Select(p => p.NomeArquivo)));
        }

        if (resumo.Falhas.Count > 0)
        {
            linhas.Add("Falharam: " + ListarNomes(resumo.Falhas.Select(f => f.NomeArquivo)));
        }

        return new AvisoViewModel(
            $"{abertura}: {string.Join(", ", partes)}", string.Join(Environment.NewLine, linhas), IconeDoAviso.Importar, ficaAteFechar: true);
    }

    private static string ListarNomes(IEnumerable<string> nomes)
    {
        var lista = nomes.ToList();
        var mostrados = string.Join(", ", lista.Take(MaximoDeNomesNoResumo));
        return lista.Count > MaximoDeNomesNoResumo ? $"{mostrados} e mais {lista.Count - MaximoDeNomesNoResumo}" : mostrados;
    }

    /// <summary>Progresso do lote: chamado em qualquer thread, entregue na ordem na thread da interface.</summary>
    private sealed class ProgressoNaUi(IDespachanteDaUi ui, Action<ProgressoDoLote> aoProgredir) : IProgress<ProgressoDoLote>
    {
        public void Report(ProgressoDoLote value) => ui.Postar(() => aoProgredir(value));
    }

    /// <summary>A pergunta de duplicata do lote vira o dialogo da Estante (na thread da interface).</summary>
    private sealed class ResolvedorDaTela(EstanteViewModel tela) : IResolvedorDeDuplicata
    {
        public Task<DecisaoDeDuplicata> ResolverAsync(Livro existente, string novoCaminho, int restantesNoLote, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return tela._ui.ExecutarAsync(async () =>
            {
                // Com o Leitor aberto o lote PARA neste arquivo e espera: o dialogo aparece quando a pessoa voltar a Estante.
                try
                {
                    await tela.AguardarEstanteVisivelAsync(ct).ConfigureAwait(true);
                }
                catch (OperationCanceledException)
                {
                    return new DecisaoDeDuplicata(AcaoDeDuplicata.Pular); // parar a importacao enquanto espera: pula e o lote encerra
                }

                var quando = FormatadorDeTextos.DataCurta(existente.ImportadoEm, tela._relogio.GetUtcNow(), tela._relogio.LocalTimeZone);
                var dialogo = new DuplicataViewModel(existente.Titulo, Path.GetFileName(novoCaminho), quando, restantesNoLote);
                // Parar a importacao (ou fechar a janela) com a pergunta aberta responde "Pular" e deixa o lote encerrar.
                using var registro = ct.Register(() => tela._ui.Postar(dialogo.Cancelar));
                await tela.Dialogos.MostrarAsync(dialogo).ConfigureAwait(true);
                return dialogo.Decisao;
            });
        }
    }
}
