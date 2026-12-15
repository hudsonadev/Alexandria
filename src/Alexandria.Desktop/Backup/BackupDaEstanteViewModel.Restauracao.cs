using Alexandria.Application.Backup;
using Alexandria.Desktop.Estante;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Backup;

// Restaurar (E6-5, BACKUP-RESTAURACAO.md 6 a 8): seletor, inspecao, pergunta (com "Fazer backup antes"), preparo, reinicio e avisos da volta.
public sealed partial class BackupDaEstanteViewModel
{
    private enum DesfechoDoPreparo
    {
        Agendada,
        Cancelado,
        Desistiu,
        EscolherOutroArquivo,
    }

    /// <summary>"Restaurar backup…": escolhe o arquivo e segue o fluxo. Cancelar o seletor nao muda nada.</summary>
    [RelayCommand(CanExecute = nameof(PodeIniciarBackupOuRestauracao))]
    private async Task RestaurarAsync()
    {
        var arquivo = _escolhedor.EscolherArquivoDeBackup(_servico.PastaLembrada);
        if (arquivo is null)
        {
            return;
        }

        await ComSegurancaAsync(() => FluxoDeRestauracaoAsync(arquivo)).ConfigureAwait(true);
    }

    /// <summary>
    /// A faixa de arquivo alterado do Leitor (E7-5) pede o mesmo seletor do "Restaurar backup…". Nulo se a pessoa cancelou ou se backup/restauração não pode começar agora
    /// (o seletor nem abre). Não inicia o fluxo: o Leitor primeiro volta à Estante e só então chama <see cref="RestaurarDeArquivoAsync"/>.
    /// </summary>
    public string? EscolherArquivoParaRestaurarDoLeitor() =>
        PodeIniciarBackupOuRestauracao() ? _escolhedor.EscolherArquivoDeBackup(_servico.PastaLembrada) : null;

    /// <summary>Segue o fluxo de restauração (inspeção, pergunta, preparo, reinício) com o arquivo que o Leitor escolheu. Sem o seletor, o resto é idêntico a <c>RestaurarAsync</c>.</summary>
    public Task RestaurarDeArquivoAsync(string arquivo)
    {
        ArgumentException.ThrowIfNullOrEmpty(arquivo);
        return ComSegurancaAsync(() => FluxoDeRestauracaoAsync(arquivo));
    }

    private async Task FluxoDeRestauracaoAsync(string arquivo)
    {
        while (true)
        {
            var inspecao = await InspecionarComConferindoAsync(arquivo).ConfigureAwait(true);
            if (inspecao.Cancelado || inspecao.Resultado is null)
            {
                return;
            }

            if (inspecao.Resultado.Falhou)
            {
                var novo = await MostrarRecusaAsync(inspecao.Resultado.Erro, arquivo).ConfigureAwait(true);
                if (novo is null)
                {
                    return;
                }

                arquivo = novo;
                continue;
            }

            var info = inspecao.Resultado.Valor;
            var pergunta = CriarPergunta(info, arquivo);
            await _estante.Dialogos.MostrarAsync(pergunta).ConfigureAwait(true);
            if (pergunta.Decisao != DecisaoDaPergunta.Restaurar)
            {
                return;
            }

            RestauracaoAgendada? agendada = null;
            var outro = false;
            while (agendada is null)
            {
                var (desfecho, valor, novoArquivo) = await PrepararComDialogoAsync(arquivo, info).ConfigureAwait(true);
                switch (desfecho)
                {
                    case DesfechoDoPreparo.Agendada:
                        agendada = valor;
                        break;
                    case DesfechoDoPreparo.EscolherOutroArquivo:
                        arquivo = novoArquivo!;
                        outro = true;
                        break;
                    case DesfechoDoPreparo.Cancelado:
                    case DesfechoDoPreparo.Desistiu:
                        return;
                }

                if (outro)
                {
                    break;
                }
            }

            if (outro)
            {
                continue;
            }

            await ReiniciarAsync(agendada!, info).ConfigureAwait(true);
            return;
        }
    }

    // Conferindo e recusas -------------------------------------------------------------------------------------------------

    private sealed record ResultadoDaInspecao(Resultado<InfoBackup>? Resultado, bool Cancelado);

    /// <summary>A inspecao so le o indice e o manifesto (quase instantanea): "Conferindo o backup…" so aparece depois de 300 ms.</summary>
    private async Task<ResultadoDaInspecao> InspecionarComConferindoAsync(string arquivo)
    {
        using var cts = new CancellationTokenSource();
        var inspecao = Task.Run(() => _servico.InspecionarAsync(arquivo, cts.Token));
        using var atrasoCts = new CancellationTokenSource();
        var atraso = Task.Delay(TextosDeBackup.AtrasoDoConferindo, _relogio, atrasoCts.Token);
        if (await Task.WhenAny(inspecao, atraso).ConfigureAwait(true) == inspecao)
        {
            await atrasoCts.CancelAsync().ConfigureAwait(true);
            return new ResultadoDaInspecao(await inspecao.ConfigureAwait(true), false);
        }

        var dialogo = new ConferindoViewModel(arquivo);
        var mostrando = _estante.Dialogos.MostrarAsync(dialogo);
        if (await Task.WhenAny(inspecao, mostrando).ConfigureAwait(true) == inspecao)
        {
            dialogo.Encerrar();
            await mostrando.ConfigureAwait(true);
            return new ResultadoDaInspecao(await inspecao.ConfigureAwait(true), false);
        }

        // A pessoa cancelou a conferencia: nada muda.
        await cts.CancelAsync().ConfigureAwait(true);
        try
        {
            await inspecao.ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // esperado
        }

        return new ResultadoDaInspecao(null, true);
    }

    /// <summary>Mostra a recusa. Devolve o novo arquivo se a pessoa pediu "Escolher outro arquivo…" e escolheu; nulo se desistiu.</summary>
    private async Task<string?> MostrarRecusaAsync(Erro erro, string arquivo)
    {
        _log.LogInformation("Restauracao: o arquivo foi recusado ({Codigo}).", erro.Codigo.Valor);
        var texto = TextosDeBackup.Recusa(erro, Path.GetFileName(arquivo), _versaoDoApp);
        var dialogo = new RecusaDaInspecaoViewModel(texto, oferecerEscolherOutro: true, mostrarNaPasta: () => _explorador.MostrarNaPasta(_locais.PastaDadosAnterior));
        await _estante.Dialogos.MostrarAsync(dialogo).ConfigureAwait(true);
        return dialogo.EscolherOutro
            ? _escolhedor.EscolherArquivoDeBackup(Path.GetDirectoryName(arquivo) ?? _servico.PastaLembrada)
            : null;
    }

    // Pergunta -----------------------------------------------------------------------------------------------------------------

    private RestaurarViewModel CriarPergunta(InfoBackup info, string arquivo)
    {
        var agora = _relogio.GetUtcNow();
        var fuso = _relogio.LocalTimeZone;
        var atuais = info.ContagensAtuais;
        static string N(int? valor) => valor?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "—";
        var tabela = new List<LinhaDaTabela>
        {
            new("Livros", N(atuais?.Livros), N(info.Contagens.Livros)),
            new("Marcadores", N(atuais?.Marcadores), N(info.Contagens.Marcadores)),
            new("Destaques", N(atuais?.Destaques), N(info.Contagens.Destaques)),
            new("Notas", N(atuais?.Notas), N(info.Contagens.Notas)),
        };

        return new RestaurarViewModel(
            TextosDeBackup.TituloDaPergunta(info.CriadoEm, agora, fuso),
            info.CaminhoDoArquivo.Length > 0 ? info.CaminhoDoArquivo : arquivo,
            tabela,
            info.ExigeMigracao ? TextosDeBackup.AvisoDeVersaoAnterior(info.VersaoDoApp) : null,
            info.Ausentes.Count > 0 ? TextosDeBackup.AvisoDeAusentesNoBackup(info.Ausentes.Count) : null,
            FazerBackupAntesAsync);
    }

    /// <summary>"Fazer backup antes": roda dentro do dialogo (a barra nao mostra o progresso). Sem pasta lembrada, abre antes o seletor.</summary>
    private async Task FazerBackupAntesAsync(RestaurarViewModel pergunta)
    {
        var pasta = _servico.PastaLembrada ?? _escolhedor.EscolherPasta(null);
        if (pasta is null || _servico.MotivoDeBackupIndisponivel is not null)
        {
            return;
        }

        var cts = _backupCts = new CancellationTokenSource();
        pergunta.EntrarNoBackupAntes(TextosDeBackup.CortarNoMeio(pasta, 40), cts);
        pergunta.AtualizarBackupAntes(TextosDeBackup.EtapaDoBackup(EtapaDaOperacao.Snapshot, 0, 0, curto: false), 0);

        var progresso = new ProgressoNaUi(_ui, p =>
        {
            if (p.Tipo == TipoDeOperacaoDeBackup.Backup)
            {
                pergunta.AtualizarBackupAntes(
                    TextosDeBackup.EtapaDoBackup(p.Etapa, p.Atual, p.Total, curto: false), TextosDeBackup.FracaoDoBackup(p.Etapa, p.FracaoDaEtapa));
            }
        });

        var tarefa = Task.Run(() => _servico.FazerBackupAsync(pasta, progresso, cts.Token));
        _operacaoEmCurso = tarefa;
        try
        {
            var resultado = await tarefa.ConfigureAwait(true);
            if (resultado.Sucesso)
            {
                pergunta.BackupAntesConcluido(resultado.Valor.CaminhoDoArquivo);
            }
            else
            {
                _log.LogWarning("Restauracao: o backup feito antes nao deu certo ({Codigo}).", resultado.Erro.Codigo.Valor);
                pergunta.BackupAntesFalhou(TextosDeBackup.ErroDeBackup(resultado.Erro, pasta).Titulo);
            }
        }
        catch (OperationCanceledException)
        {
            pergunta.BackupAntesCancelado();
        }
        finally
        {
            _backupCts = null;
            cts.Dispose();
            AtualizarEstado();
        }
    }

    // Preparo ------------------------------------------------------------------------------------------------------------------

    private async Task<(DesfechoDoPreparo Desfecho, RestauracaoAgendada? Agendada, string? NovoArquivo)> PrepararComDialogoAsync(string arquivo, InfoBackup info)
    {
        var agora = _relogio.GetUtcNow();
        var fuso = _relogio.LocalTimeZone;
        var cts = _preparoCts = new CancellationTokenSource();
        var dialogo = new PreparandoViewModel(
            TextosDeBackup.MetaDoPreparo(info.CriadoEm, info.Contagens.Livros, info.TamanhoEmBytes, agora, fuso), () => cts.Cancel());
        var mostrando = _estante.Dialogos.MostrarAsync(dialogo);

        var progresso = new ProgressoNaUi(_ui, p =>
        {
            if (p.Tipo == TipoDeOperacaoDeBackup.Restauracao)
            {
                dialogo.Atualizar(TextosDeBackup.EtapaDoPreparo(p.Etapa, p.Atual, p.Total), TextosDeBackup.FracaoDoPreparo(p.Etapa, p.FracaoDaEtapa));
            }
        });

        Resultado<RestauracaoAgendada>? resultado = null;
        var cancelado = false;
        var tarefa = Task.Run(() => _servico.RestaurarAsync(arquivo, progresso, cts.Token));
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
            var pediuCancelar = cts.IsCancellationRequested;
            _preparoCts = null;
            cts.Dispose();
            dialogo.Encerrar();
            await mostrando.ConfigureAwait(true);
            AtualizarEstado();
            cancelado |= false;
            if (pediuCancelar && resultado is { Sucesso: true } agendadaTarde)
            {
                // O cancelamento chegou tarde (o diario ja estava gravado): honra o clique desfazendo a restauracao agendada.
                await DesfazerAgendamentoAsync(agendadaTarde.Valor).ConfigureAwait(true);
                resultado = null;
                cancelado = true;
            }
        }

        if (cancelado || resultado is null)
        {
            return (DesfechoDoPreparo.Cancelado, null, null);
        }

        if (resultado.Sucesso)
        {
            return (DesfechoDoPreparo.Agendada, resultado.Valor, null);
        }

        var erro = resultado.Erro;
        _log.LogWarning("Restauracao: o preparo falhou ({Codigo}).", erro.Codigo.Valor);
        if (TextosDeBackup.EhRecusaDaInspecao(erro.Codigo))
        {
            var novo = await MostrarRecusaAsync(erro, arquivo).ConfigureAwait(true);
            return novo is null ? (DesfechoDoPreparo.Desistiu, null, null) : (DesfechoDoPreparo.EscolherOutroArquivo, null, novo);
        }

        var texto = TextosDeBackup.ErroDePreparo(erro, _locais.DiscoDosDados, info.TamanhoEmBytes, info.VersaoDoApp);
        var erroDialogo = new ErroDePreparoViewModel(texto, () => _explorador.AbrirPasta(_locais.PastaDeLogs));
        await _estante.Dialogos.MostrarAsync(erroDialogo).ConfigureAwait(true);
        return erroDialogo.TentarDeNovo ? await PrepararComDialogoAsync(arquivo, info).ConfigureAwait(true) : (DesfechoDoPreparo.Desistiu, null, null);
    }

    private async Task DesfazerAgendamentoAsync(RestauracaoAgendada agendada)
    {
        var cancelada = await Task.Run(() => _servico.CancelarRestauracaoAgendadaAsync(agendada.Id, CancellationToken.None)).ConfigureAwait(true);
        if (cancelada.Sucesso)
        {
            PublicarRestauracaoCancelada();
        }
        else
        {
            _log.LogWarning("Restauracao: nao deu para cancelar a restauracao agendada ({Codigo}).", cancelada.Erro.Codigo.Valor);
            PublicarFalhaAoCancelarAgendada();
        }
    }

    private void PublicarRestauracaoCancelada() =>
        _estante.PublicarAviso(new AvisoViewModel(TextosDeBackup.RestauracaoCancelada, TextosDeBackup.BibliotecaContinuaComoEstava, IconeDoAviso.Restaurar));

    private void PublicarFalhaAoCancelarAgendada() =>
        _estante.PublicarAviso(new AvisoViewModel(
            "Não deu para cancelar a restauração", "Ela acontece na próxima vez que o ALEXANDRIA abrir. Os detalhes estão no log.", IconeDoAviso.Nenhum,
            ehErro: true, ficaAteFechar: true));

    // Reinicio -------------------------------------------------------------------------------------------------------------------

    /// <summary>Ordem fixa: fecha o Leitor (grava a posicao), reinicia, e SO depois de sucesso encerra o aplicativo. Falha vira "Nao deu para reiniciar".</summary>
    private async Task ReiniciarAsync(RestauracaoAgendada agendada, InfoBackup info)
    {
        var agora = _relogio.GetUtcNow();
        var dialogo = new ReiniciandoViewModel(TextosDeBackup.ConferidoDoReiniciando(info.CriadoEm, agendada.Contagens, agora, _relogio.LocalTimeZone));
        var mostrando = _estante.Dialogos.MostrarAsync(dialogo);
        var minimo = Task.Delay(TextosDeBackup.TempoMinimoDoReiniciando, _relogio);

        try
        {
            await _fechador.FecharAsync().ConfigureAwait(true);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogWarning(e, "Restauracao: o Leitor nao fechou limpo antes do reinicio; seguindo mesmo assim.");
        }

        await minimo.ConfigureAwait(true);
        Resultado reinicio;
        try
        {
            reinicio = _reiniciador.Reiniciar();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log.LogError(e, "Restauracao: o reinicio lancou excecao.");
            reinicio = Resultado.Falha(new Erro(Application.Erros.CodigosDeErro.Restauracao.ReinicioFalhou, "O reinicio falhou."));
        }

        if (reinicio.Sucesso)
        {
            _encerrador.Encerrar(); // o dialogo "Reiniciando" fica ate o processo terminar
            return;
        }

        _log.LogWarning("Restauracao: o reinicio falhou ({Codigo}).", reinicio.Erro.Codigo.Valor);
        dialogo.Encerrar();
        await mostrando.ConfigureAwait(true);

        var falhou = new ReinicioFalhouViewModel();
        await _estante.Dialogos.MostrarAsync(falhou).ConfigureAwait(true);
        if (falhou.Decisao == DecisaoDoReinicio.FecharOAplicativo)
        {
            _encerrador.Encerrar(); // a restauracao acontece na proxima abertura
            return;
        }

        await DesfazerAgendamentoAsync(agendada).ConfigureAwait(true);
    }

    // Aviso persistente da volta (9) --------------------------------------------------------------------------------------------

    /// <summary>
    /// Mostra o resultado da restauracao que a partida guardou ("Restaurado: 11 livros...", falhou, nao feita, ambiguo, anterior pendente). Fica
    /// ate a pessoa dispensar (X): so entao o servico apaga o registro. Chamado uma vez, quando a Estante aparece.
    /// </summary>
    public async Task MostrarAvisoDaVoltaAsync()
    {
        if (_avisoDaVoltaMostrado)
        {
            return;
        }

        _avisoDaVoltaMostrado = true;
        await ComSegurancaAsync(async () =>
        {
            var registro = _servico.ObterAvisoDaRestauracao();
            if (registro is null)
            {
                return;
            }

            var aviso = await CriarAvisoDaVoltaAsync(registro).ConfigureAwait(true);
            aviso.AoDispensar = _ => _servico.DispensarAvisoDaRestauracao();
            _estante.PublicarAviso(aviso);
        }).ConfigureAwait(true);
    }

    private async Task<AvisoViewModel> CriarAvisoDaVoltaAsync(AvisoDaRestauracao registro)
    {
        var agora = _relogio.GetUtcNow();
        var fuso = _relogio.LocalTimeZone;
        var logs = new AcaoDoAviso("Abrir pasta de logs", new RelayCommand(() => _explorador.AbrirPasta(_locais.PastaDeLogs)));

        switch (registro.Desfecho)
        {
            case DesfechoDoAviso.Restaurado:
            {
                var semPdf = await Task.Run(() => _servico.ConsultarLivrosSemPdfAsync(CancellationToken.None)).ConfigureAwait(true);
                var titulos = semPdf.Sucesso ? semPdf.Valor.Livros.Select(l => l.Titulo).ToList() : [];
                var total = semPdf.Sucesso ? semPdf.Valor.Total : 0;
                var titulo = TextosDeBackup.TituloDaVoltaRestaurada(registro.LivrosRestaurados, TextosDeBackup.DataDoNomeDoBackup(registro.NomeDoBackup, fuso), agora, fuso);
                var detalhe = TextosDeBackup.DetalheDaVoltaRestaurada(registro.Contagens, titulos, total);
                var acoes = new List<AcaoDoAviso>(1);
                if (total > 0)
                {
                    var linhas = semPdf.Valor.Livros.Select(l => new LinhaDeLivro(l.Titulo, l.Titulo)).ToList();
                    acoes.Add(new AcaoDoAviso("Ver quais", new RelayCommand(() => _ = MostrarSemPdfDaVoltaAsync(linhas))));
                }

                return new AvisoViewModel(titulo, detalhe, IconeDoAviso.Restaurar, ficaAteFechar: true, acoes: acoes);
            }

            case DesfechoDoAviso.Ambiguo:
                return new AvisoViewModel(
                    TextosDeBackup.TituloDaVoltaAmbigua, TextosDeBackup.DetalheDaVoltaAmbigua, IconeDoAviso.Nenhum,
                    ehErro: true, ficaAteFechar: true, acoes: [logs]);

            default:
            {
                var codigo = registro.Erro?.Codigo;
                if (codigo == Application.Erros.CodigosDeErro.Restauracao.TrocaFalhou)
                {
                    return new AvisoViewModel(
                        TextosDeBackup.TituloDaVoltaFalhou, TextosDeBackup.DetalheDaVoltaFalhou, IconeDoAviso.Nenhum,
                        ehErro: true, ficaAteFechar: true, acoes: [logs]);
                }

                if (codigo == Application.Erros.CodigosDeErro.Restauracao.AnteriorPendente)
                {
                    var mostrar = new AcaoDoAviso("Mostrar na pasta", new RelayCommand(() => _explorador.MostrarNaPasta(_locais.PastaDadosAnterior)));
                    return new AvisoViewModel(
                        TextosDeBackup.TituloDaVoltaNaoFeita, TextosDeBackup.DetalheDaVoltaAnteriorPendente, IconeDoAviso.Nenhum,
                        ehErro: true, ficaAteFechar: true, acoes: [mostrar]);
                }

                var detalhe = codigo == Application.Erros.CodigosDeErro.Restauracao.AreaAlterada ? TextosDeBackup.DetalheDaVoltaAreaAlterada
                    : codigo == Application.Erros.CodigosDeErro.Restauracao.DiarioInvalido ? TextosDeBackup.DetalheDaVoltaDiarioInvalido
                    : TextosDeBackup.DetalheDaVoltaGenerica;
                return new AvisoViewModel(TextosDeBackup.TituloDaVoltaNaoFeita, detalhe, IconeDoAviso.Nenhum, ehErro: true, ficaAteFechar: true);
            }
        }
    }

    private async Task MostrarSemPdfDaVoltaAsync(IReadOnlyList<LinhaDeLivro> linhas)
    {
        var dialogo = new AusentesViewModel(TextosDeBackup.TituloDosAusentesDaVolta, TextosDeBackup.IntroDosAusentesDaVolta, linhas, []);
        await ComSegurancaAsync(() => _estante.Dialogos.MostrarAsync(dialogo)).ConfigureAwait(true);
    }
}
