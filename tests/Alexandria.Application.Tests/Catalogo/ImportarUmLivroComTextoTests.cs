using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Catalogo;

/// <summary>
/// E5-2, passo 6 do fluxo 4.1: a importacao agora extrai o texto antes de gravar e grava livro + indice + estado numa unidade de trabalho so.
/// O comportamento SEM extracao do texto (E2/E3) continua coberto, sem alteracao, por <see cref="ImportarUmLivroTests"/>.
/// </summary>
public class ImportarUmLivroComTextoTests
{
    private const string Origem = @"C:\origem\Meditações - Marco Aurélio.pdf";

    private readonly Trilha _trilha = new();
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly ExtratorDeMentira _extrator;
    private readonly BancoFalso _banco;
    private readonly ExtracaoDeTextoFalsa _texto = new();
    private readonly ImportarUmLivro _importar;

    public ImportarUmLivroComTextoTests()
    {
        _armazenamento = new ArmazenamentoFalso(_trilha);
        _extrator = new ExtratorDeMentira(_trilha);
        _banco = new BancoFalso(_trilha);
        _armazenamento.Origens[Origem] = System.Text.Encoding.UTF8.GetBytes("%PDF-1.7 livro");
        _importar = new ImportarUmLivro(_armazenamento, _extrator, _banco, _banco, TimeProvider.System, new LogEmLista<ImportarUmLivro>(), _texto);
    }

    private void AssertNadaSobrou()
    {
        Assert.Empty(_banco.Livros);
        Assert.Empty(_banco.Indices);
        Assert.Empty(_armazenamento.Biblioteca);
        Assert.Empty(_armazenamento.Staging);
    }

    [Fact]
    public async Task O_livro_entra_com_a_situacao_do_texto_o_indice_e_a_versao_do_normalizador_numa_unica_confirmacao()
    {
        _texto.Resposta = ExtracaoDeTextoFalsa.Boa(12);

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        var livro = resultado.Valor.Livro;
        Assert.Equal(SituacaoTexto.Ok, livro.SituacaoTexto);
        Assert.Equal(NormalizadorDeTexto_Versao, livro.VersaoIndice);
        Assert.Equal(12, _banco.Indices[livro.Id].Paginas.Count);
        // Ordem do fluxo: inspecao, extracao (nao e passo de banco), confirmar arquivo, abrir banco, adicionar, indexar, confirmar.
        Assert.Equal(
            [Passo.Validar, Passo.Copiar, Passo.Duplicata, Passo.ResolverStaging, Passo.Inspecionar, Passo.ResolverStaging, Passo.ConfirmarArquivo,
             Passo.AbrirBanco, Passo.Adicionar, Passo.Indexar, Passo.ConfirmarBanco],
            _trilha.Passados);
        Assert.Equal(12, Assert.Single(_texto.Chamadas).Total);
    }

    private static int NormalizadorDeTexto_Versao => NormalizadorDeTexto.Versao;

    [Fact]
    public async Task A_extracao_roda_sobre_a_copia_em_staging_nunca_sobre_a_origem()
    {
        await _importar.ExecutarAsync(Origem, CancellationToken.None);

        var caminho = Assert.Single(_texto.Chamadas).Caminho;
        Assert.Contains(@"\staging\", caminho, StringComparison.Ordinal);
        Assert.NotEqual(Origem, caminho);
    }

    [Fact]
    public async Task Extracao_que_falha_NAO_derruba_a_importacao_o_livro_entra_com_extracao_falhou_para_reindexar_depois()
    {
        _texto.Resposta = ExtracaoDeTextoFalsa.Falhou();

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(DesfechoDaImportacao.Importado, resultado.Valor.Desfecho);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, resultado.Valor.Livro.SituacaoTexto);
        Assert.Equal(0, resultado.Valor.Livro.VersaoIndice); // nada foi indexado com versao nenhuma
        Assert.Single(_banco.Livros);
        Assert.Single(_armazenamento.Biblioteca);
        var (paginas, resumo) = _banco.Indices[resultado.Valor.Livro.Id];
        Assert.Empty(paginas);
        Assert.Equal(CausaDoIndice.ExtratorCaiu, resumo.Causa);
    }

    [Fact]
    public async Task Livro_todo_escaneado_entra_como_sem_camada_de_texto_e_nao_e_erro()
    {
        _texto.Resposta = new TextoPreparado(
            [], ResumoDoIndice.Lido(SituacaoTexto.SemCamadaDeTexto, 0, 0, "pdfium", "157.0.8100", 1, DateTimeOffset.UtcNow), 0);

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, resultado.Valor.Livro.SituacaoTexto);
    }

    [Fact]
    public async Task Cancelar_durante_a_extracao_nao_deixa_livro_nem_indice_nem_arquivo_nem_staging()
    {
        using var cts = new CancellationTokenSource();
        _texto.Comportamento = async (_, _, _, ct) =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return ExtracaoDeTextoFalsa.Boa(3);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _importar.ExecutarAsync(Origem, cts.Token));

        AssertNadaSobrou();
        Assert.DoesNotContain(Passo.ConfirmarArquivo, _trilha.Passados); // nem moveu o PDF
    }

    [Fact]
    public async Task Cancelar_ao_indexar_desfaz_o_arquivo_movido_e_nada_e_confirmado()
    {
        using var cts = new CancellationTokenSource();
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.Indexar)
            {
                cts.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _importar.ExecutarAsync(Origem, cts.Token));

        AssertNadaSobrou();
        Assert.DoesNotContain(Passo.ConfirmarBanco, _trilha.Passados);
    }

    [Fact]
    public async Task Banco_que_recusa_o_indice_vira_falha_ao_gravar_e_o_pdf_gerenciado_e_desfeito()
    {
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.Indexar)
            {
                throw new FalhaDePersistenciaException("disco cheio");
            }
        };

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, resultado.Erro.Codigo);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task Duplicata_nao_extrai_texto()
    {
        await _importar.ExecutarAsync(Origem, CancellationToken.None);
        _texto.Chamadas.Clear();

        var segunda = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.Equal(DesfechoDaImportacao.Duplicata, segunda.Valor.Desfecho);
        Assert.Empty(_texto.Chamadas);
    }

    [Fact]
    public async Task Pdf_recusado_na_inspecao_nao_chega_a_extrair_texto()
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Ok(new InspecaoPdf(ClasseDoPdf.Danificado, 0, null, false, "pdfium_x"));

        var resultado = await _importar.ExecutarAsync(Origem, CancellationToken.None);

        Assert.True(resultado.Falhou);
        Assert.Empty(_texto.Chamadas);
        AssertNadaSobrou();
    }

    [Fact]
    public async Task O_andamento_passa_por_extraindo_entre_inspecionando_e_gravando_com_as_paginas()
    {
        var relatos = new ProgressoSincrono<AndamentoDoLivro>();
        _texto.Comportamento = (_, total, progresso, _) =>
        {
            progresso!.Report(new ProgressoExtracao(6, total));
            return Task.FromResult(ExtracaoDeTextoFalsa.Boa(12));
        };

        await _importar.ExecutarAsync(Origem, aceitarDuplicata: false, relatos, CancellationToken.None);

        var fases = relatos.Relatos.Select(r => r.Fase).Distinct().ToList();
        Assert.Equal([FaseDaImportacao.Copiando, FaseDaImportacao.Inspecionando, FaseDaImportacao.Extraindo, FaseDaImportacao.Gravando], fases);
        Assert.Contains(relatos.Relatos, r => r is { Fase: FaseDaImportacao.Extraindo, PaginasExtraidas: 6, TotalDePaginas: 12 });
        // As fases nunca voltam atras.
        Assert.Equal(relatos.Relatos.Select(r => (int)r.Fase).Order(), relatos.Relatos.Select(r => (int)r.Fase));
    }

    [Fact]
    public async Task Sem_a_extracao_de_texto_o_fluxo_e_o_de_antes_nao_indexado_e_sem_fase_extraindo()
    {
        var relatos = new ProgressoSincrono<AndamentoDoLivro>();
        var semTexto = new ImportarUmLivro(_armazenamento, _extrator, _banco, _banco, TimeProvider.System, new LogEmLista<ImportarUmLivro>());

        var resultado = await semTexto.ExecutarAsync(Origem, aceitarDuplicata: false, relatos, CancellationToken.None);

        Assert.Equal(SituacaoTexto.NaoIndexado, resultado.Valor.Livro.SituacaoTexto);
        Assert.Empty(_banco.Indices);
        Assert.DoesNotContain(relatos.Relatos, r => r.Fase == FaseDaImportacao.Extraindo);
        Assert.DoesNotContain(Passo.Indexar, _trilha.Passados);
    }
}
