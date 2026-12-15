using Alexandria.Application.Armazenamento;
using Alexandria.Application.Catalogo.Metadados;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Fluxo 4.1 para um livro: validar origem, copiar para staging com hash, checar duplicata, inspecionar, EXTRAIR O TEXTO (passo 6, E5-2),
/// confirmar o arquivo e gravar no banco (livro + indice + estado do texto, numa so transacao).
/// Garantia: em qualquer falha ou cancelamento o staging e apagado, o arquivo movido e desfeito se o banco nao gravou, e
/// nada fica no banco. Titulo e autor vem da heuristica de metadados (<see cref="HeuristicaDeMetadados"/>: PDF quando
/// confiavel, senao o nome do arquivo).
/// <para>
/// Extracao de texto: com <see cref="IExtrairTextoDoPdf"/> a situacao do texto do livro novo e a do indice recem gravado (Ok, Parcial, SemCamadaDeTexto,
/// ExtracaoFalhou). Falha do extrator (caiu, travou, PDF que o PDFium nao le) NUNCA derruba a importacao: o livro entra com ExtracaoFalhou e pode ser
/// reindexado depois. Sem o extrator de texto (so o E2/E3 e os testes antigos), o livro entra como NaoIndexado, exatamente como antes.
/// </para>
/// </summary>
public sealed class ImportarUmLivro : IImportarUmLivro
{
    private readonly IArmazenamentoArquivos _armazenamento;
    private readonly IExtratorTexto _extrator;
    private readonly IConsultasDeLivros _consultas;
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly TimeProvider _relogio;
    private readonly ILogger<ImportarUmLivro> _log;
    private readonly IExtrairTextoDoPdf? _texto;

    /// <param name="texto">Extracao de texto do passo 6 (E5-2). Nulo = o livro entra como NaoIndexado, sem extrair (o comportamento do E2/E3).</param>
    public ImportarUmLivro(
        IArmazenamentoArquivos armazenamento,
        IExtratorTexto extrator,
        IConsultasDeLivros consultas,
        IFabricaDeUnidadeDeTrabalho fabrica,
        TimeProvider relogio,
        ILogger<ImportarUmLivro> log,
        IExtrairTextoDoPdf? texto = null)
    {
        _texto = texto;
        _armazenamento = armazenamento ?? throw new ArgumentNullException(nameof(armazenamento));
        _extrator = extrator ?? throw new ArgumentNullException(nameof(extrator));
        _consultas = consultas ?? throw new ArgumentNullException(nameof(consultas));
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _relogio = relogio ?? throw new ArgumentNullException(nameof(relogio));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public Task<Resultado<ResultadoDaImportacao>> ExecutarAsync(string caminhoOrigem, CancellationToken ct) =>
        ExecutarAsync(caminhoOrigem, aceitarDuplicata: false, andamento: null, ct);

    public async Task<Resultado<ResultadoDaImportacao>> ExecutarAsync(
        string caminhoOrigem, bool aceitarDuplicata, IProgress<AndamentoDoLivro>? andamento, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoOrigem);
        ct.ThrowIfCancellationRequested();

        // Passo 1.
        var origem = await _armazenamento.ValidarOrigemPdfAsync(caminhoOrigem, ct).ConfigureAwait(false);
        if (origem.Falhou)
        {
            return Falha(origem.Erro);
        }

        // Passos 2 e 3: espaco livre e copia com SHA-256 na mesma passada (o armazenamento faz os dois).
        andamento?.Report(new AndamentoDoLivro(FaseDaImportacao.Copiando, 0));
        var copia = await _armazenamento.CopiarParaStagingAsync(caminhoOrigem, RelatorDeBytes.De(andamento), ct).ConfigureAwait(false);
        if (copia.Falhou)
        {
            return Falha(copia.Erro);
        }

        var staging = copia.Valor;
        try
        {
            return await ImportarDoStagingAsync(caminhoOrigem, staging, aceitarDuplicata, andamento, ct).ConfigureAwait(false);
        }
        finally
        {
            // Idempotente: depois do sucesso o staging ja foi movido e nao ha o que apagar.
            await _armazenamento.DescartarStagingAsync(staging).ConfigureAwait(false);
        }
    }

    private async Task<Resultado<ResultadoDaImportacao>> ImportarDoStagingAsync(
        string caminhoOrigem, ArquivoEmStaging staging, bool aceitarDuplicata, IProgress<AndamentoDoLivro>? andamento, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // Passo 4: duplicata por hash (DEC-003). Aqui so detecta; o staging e descartado pelo chamador.
        // Com "importar outra copia" (aceitarDuplicata) a consulta nem e feita: o hash nao e unico no banco.
        var existente = aceitarDuplicata ? null : await _consultas.ObterPorHashAsync(staging.Hash, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            return Resultado<ResultadoDaImportacao>.Ok(new ResultadoDaImportacao(DesfechoDaImportacao.Duplicata, existente));
        }

        // Passo 5: inspecionar a copia (nunca a origem).
        andamento?.Report(new AndamentoDoLivro(FaseDaImportacao.Inspecionando, staging.TamanhoBytes));
        var inspecao = await InspecionarAsync(staging, ct).ConfigureAwait(false);
        if (inspecao.Falhou)
        {
            return Falha(inspecao.Erro);
        }

        // Passo 6: extrair, normalizar e classificar o texto, ainda sobre a copia em staging. Nada vai ao banco aqui.
        var texto = await ExtrairTextoAsync(staging, inspecao.Valor.TotalPaginas, andamento, ct).ConfigureAwait(false);

        // Passo 7: confirmar o arquivo e gravar no banco.
        ct.ThrowIfCancellationRequested();
        andamento?.Report(new AndamentoDoLivro(FaseDaImportacao.Gravando, staging.TamanhoBytes));
        var agora = TruncarAoMilissegundo(_relogio.GetUtcNow());
        var id = LivroId.Novo(agora);
        var nomeOriginal = Path.GetFileName(caminhoOrigem);
        var confirmado = await _armazenamento.ConfirmarAsync(staging, id, nomeOriginal, ct).ConfigureAwait(false);
        if (confirmado.Falhou)
        {
            return Falha(confirmado.Erro);
        }

        // Daqui em diante o arquivo ja esta em livros\: qualquer saida que nao seja o commit o desfaz.
        Livro livro;
        try
        {
            livro = Montar(
                id, confirmado.Valor, HeuristicaDeMetadados.Resolver(inspecao.Valor.Metadados, caminhoOrigem), nomeOriginal, staging,
                inspecao.Valor.TotalPaginas, agora, texto?.Resumo ?? ResumoDoIndice.SemIndice);
        }
        catch
        {
            await DesfazerArquivoAsync(id, confirmado.Valor).ConfigureAwait(false);
            throw;
        }

        return await GravarOuDesfazerAsync(livro, texto, ct).ConfigureAwait(false);
    }

    /// <summary>Passo 6. O extrator nunca lanca por conteudo nem por falha propria; so o cancelamento sai daqui (e o staging e limpo pelo chamador).</summary>
    private async Task<TextoPreparado?> ExtrairTextoAsync(ArquivoEmStaging staging, int totalDePaginas, IProgress<AndamentoDoLivro>? andamento, CancellationToken ct)
    {
        if (_texto is null)
        {
            return null;
        }

        var caminho = _armazenamento.ResolverCaminhoDoStaging(staging);
        if (caminho.Falhou)
        {
            // O staging acabou de ser inspecionado: sumir agora e falha do disco, nao do extrator. O livro entra sem texto e pode ser reindexado.
            _log.LogWarning("Importacao: a copia em staging nao pode ser resolvida para extrair o texto ({Codigo}).", caminho.Erro.Codigo.Valor);
            return new TextoPreparado([], ResumoDoIndice.Falhou(CausaDoIndice.Inesperada, caminho.Erro.Codigo.Valor), 0);
        }

        andamento?.Report(new AndamentoDoLivro(FaseDaImportacao.Extraindo, staging.TamanhoBytes, 0, totalDePaginas));
        return await _texto.ExecutarAsync(caminho.Valor, totalDePaginas, RelatorDeTexto.De(andamento, staging.TamanhoBytes), ct).ConfigureAwait(false);
    }

    private async Task<Resultado<InspecaoPdf>> InspecionarAsync(ArquivoEmStaging staging, CancellationToken ct)
    {
        var caminho = _armazenamento.ResolverCaminhoDoStaging(staging);
        if (caminho.Falhou)
        {
            return Resultado<InspecaoPdf>.Falha(caminho.Erro);
        }

        var inspecao = await _extrator.InspecionarAsync(caminho.Valor, ct).ConfigureAwait(false);
        if (inspecao.Falhou)
        {
            return inspecao; // falha do extrator (caiu, travou, indisponivel): codigo de CodigosDeErro.Extracao
        }

        var codigo = CodigoDaClasse(inspecao.Valor);
        return codigo is { } recusa
            ? Resultado<InspecaoPdf>.Falha(CodigosDeErro.ErroPadrao(recusa))
            : inspecao;
    }

    /// <summary>Quais classes de PDF nao viram livro (ARCHITECTURE 4.5). So <see cref="ClasseDoPdf.Ok"/> com paginas passa.</summary>
    private static CodigoErro? CodigoDaClasse(InspecaoPdf inspecao) => inspecao.Classe switch
    {
        ClasseDoPdf.Ok when inspecao.TotalPaginas >= 1 => null,
        ClasseDoPdf.Ok => CodigosDeErro.Importacao.PdfDanificado,
        ClasseDoPdf.ProtegidoPorSenha => CodigosDeErro.Importacao.PdfProtegidoPorSenha,
        ClasseDoPdf.Danificado => CodigosDeErro.Importacao.PdfDanificado,
        ClasseDoPdf.NaoEPdf => CodigosDeErro.Importacao.NaoEPdf,
        ClasseDoPdf.Vazio => CodigosDeErro.Importacao.ArquivoVazio,
        _ => CodigosDeErro.Importacao.PdfNaoInspecionavel,
    };

    private static Livro Montar(
        LivroId id, string arquivoRelativo, MetadadosResolvidos metadados, string nomeOriginal,
        ArquivoEmStaging staging, int totalPaginas, DateTimeOffset agora, ResumoDoIndice indice) =>
        new(
            id, metadados.Titulo, metadados.Autor, editora: null, ano: null, descricao: null, metadados.Fonte,
            arquivoRelativo, nomeOriginal, staging.TamanhoBytes, staging.Hash, totalPaginas,
            indice.Situacao, versaoIndice: indice.VersaoDoNormalizador ?? 0, importadoEm: agora, ultimaLeituraEm: null);

    /// <summary>
    /// O arquivo ja esta em livros\. Se o livro nao chegar ao banco, por falha, defeito ou cancelamento, o arquivo e
    /// apagado (sem token: a limpeza precisa rodar mesmo cancelada). Depois do commit nao ha mais o que cancelar.
    /// </summary>
    private async Task<Resultado<ResultadoDaImportacao>> GravarOuDesfazerAsync(Livro livro, TextoPreparado? texto, CancellationToken ct)
    {
        try
        {
            // Livro + indice + estado do texto: tudo na mesma transacao (ARCHITECTURE 4.1, passo 7). Sem Confirmar, nada fica.
            await using (var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false))
            {
                await trabalho.Livros.AdicionarAsync(livro, ct).ConfigureAwait(false);
                if (texto is not null
                    && !await trabalho.Indice.SubstituirLivroAsync(livro.Id, texto.Paginas, texto.Resumo, ct).ConfigureAwait(false))
                {
                    throw new InvalidOperationException("O livro recem-gravado nao foi encontrado para receber o indice.");
                }

                await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            }

            return Resultado<ResultadoDaImportacao>.Ok(new ResultadoDaImportacao(DesfechoDaImportacao.Importado, livro));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Importacao: o banco recusou o livro {LivroId}; o PDF gerenciado sera desfeito.", livro.Id);
            await DesfazerArquivoAsync(livro.Id, livro.ArquivoRelativo).ConfigureAwait(false);
            return Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Persistencia.FalhaAoGravar));
        }
        catch
        {
            await DesfazerArquivoAsync(livro.Id, livro.ArquivoRelativo).ConfigureAwait(false); // cancelamento ou defeito: limpa e propaga
            throw;
        }
    }

    private async Task DesfazerArquivoAsync(LivroId id, string arquivoRelativo)
    {
        try
        {
            var apagado = await _armazenamento.ApagarDefinitivamenteAsync(arquivoRelativo, CancellationToken.None).ConfigureAwait(false);
            if (apagado.Falhou)
            {
                _log.LogError(
                    "Importacao: nao foi possivel desfazer o PDF do livro {LivroId} ({Codigo}); sobrou um PDF sem livro em livros.",
                    id, apagado.Erro.Codigo.Valor);
            }
        }
        catch (Exception e)
        {
            // Nunca mascara a falha original: so registra.
            _log.LogError(e, "Importacao: excecao ao desfazer o PDF do livro {LivroId}; sobrou um PDF sem livro em livros.", id);
        }
    }

    /// <summary>O banco guarda milissegundos; truncar aqui faz o livro devolvido ser igual ao que a listagem le.</summary>
    private static DateTimeOffset TruncarAoMilissegundo(DateTimeOffset instante) =>
        new(instante.UtcTicks - (instante.UtcTicks % TimeSpan.TicksPerMillisecond), TimeSpan.Zero);

    /// <summary>Converte as paginas ja resolvidas da extracao em andamento do livro, de forma sincrona.</summary>
    private sealed class RelatorDeTexto : IProgress<ProgressoExtracao>
    {
        private readonly IProgress<AndamentoDoLivro> _destino;
        private readonly long _bytes;

        private RelatorDeTexto(IProgress<AndamentoDoLivro> destino, long bytes)
        {
            _destino = destino;
            _bytes = bytes;
        }

        public static IProgress<ProgressoExtracao>? De(IProgress<AndamentoDoLivro>? destino, long bytes) =>
            destino is null ? null : new RelatorDeTexto(destino, bytes);

        public void Report(ProgressoExtracao progresso) =>
            _destino.Report(new AndamentoDoLivro(FaseDaImportacao.Extraindo, _bytes, progresso.PaginasProcessadas, progresso.TotalDePaginas));
    }

    /// <summary>Converte os bytes copiados (acumulados) em andamento do livro, de forma sincrona.</summary>
    private sealed class RelatorDeBytes : IProgress<long>
    {
        private readonly IProgress<AndamentoDoLivro> _destino;

        private RelatorDeBytes(IProgress<AndamentoDoLivro> destino) => _destino = destino;

        public static IProgress<long>? De(IProgress<AndamentoDoLivro>? destino) => destino is null ? null : new RelatorDeBytes(destino);

        public void Report(long copiados) => _destino.Report(new AndamentoDoLivro(FaseDaImportacao.Copiando, copiados));
    }

    private static Resultado<ResultadoDaImportacao> Falha(Erro erro) => Resultado<ResultadoDaImportacao>.Falha(erro);
}
