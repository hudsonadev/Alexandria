using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>E5-2: reindexar um livro que ja esta na biblioteca (base do E5-5). Banco, armazenamento e extracao falsos.</summary>
public class ExtrairEIndexarLivroTests
{
    private readonly Trilha _trilha = new();
    private readonly BancoFalso _banco;
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly ExtracaoDeTextoFalsa _extracao = new();
    private readonly LogEmLista<ExtrairEIndexarLivro> _log = new();

    public ExtrairEIndexarLivroTests()
    {
        _banco = new BancoFalso(_trilha);
        _armazenamento = new ArmazenamentoFalso(_trilha);
    }

    private ExtrairEIndexarLivro Criar() => new(_banco, _armazenamento, _extracao, _banco, _log);

    private Livro Semear(SituacaoTexto situacao = SituacaoTexto.NaoIndexado, int paginas = 3, bool comArquivo = true)
    {
        var instante = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var id = LivroId.Novo(instante);
        var livro = new Livro(
            id, "Livro", null, null, null, null, FonteDosMetadados.NomeDoArquivo, $"livros/{id}/livro.pdf", "livro.pdf", 100,
            new HashSha256(new string('a', 64)), paginas, situacao, situacao == SituacaoTexto.NaoIndexado ? 0 : 1, instante, null);
        _banco.Livros.Add(livro);
        if (comArquivo)
        {
            _armazenamento.Biblioteca[livro.ArquivoRelativo] = [1];
        }

        return livro;
    }

    [Fact]
    public async Task Livro_sem_indice_e_indexado_na_unidade_de_trabalho_e_o_resultado_traz_as_contagens()
    {
        var livro = Semear(paginas: 3);

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(new ResultadoDaIndexacao(SituacaoTexto.Ok, 3, 0, 3, 0, false), resultado.Valor);
        var (paginas, resumo) = _banco.Indices[livro.Id];
        Assert.Equal(3, paginas.Count);
        Assert.Equal(SituacaoTexto.Ok, resumo.Situacao);
        Assert.Equal($@"C:\fake\dados\livros\{livro.Id}\livro.pdf", Assert.Single(_extracao.Chamadas).Caminho);
        Assert.Equal(3, _extracao.Chamadas[0].Total);
    }

    [Fact]
    public async Task Livro_inexistente_e_falha_tipada_sem_tocar_na_extracao()
    {
        var resultado = await Criar().ExecutarAsync(LivroId.Novo(DateTimeOffset.UtcNow), null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, resultado.Erro.Codigo);
        Assert.Empty(_extracao.Chamadas);
        Assert.Empty(_banco.Indices);
    }

    [Fact]
    public async Task Pdf_ausente_e_arquivo_ausente_sem_chamar_o_extrator_e_sem_mexer_no_indice()
    {
        var livro = Semear(SituacaoTexto.Ok, comArquivo: false);

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, resultado.Erro.Codigo);
        Assert.Empty(_extracao.Chamadas);
        Assert.Empty(_banco.Indices);
    }

    [Fact]
    public async Task Extrator_que_falha_num_livro_sem_indice_grava_extracao_falhou_e_a_operacao_e_de_sucesso()
    {
        var livro = Semear(SituacaoTexto.NaoIndexado);
        _extracao.Resposta = ExtracaoDeTextoFalsa.Falhou();

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, resultado.Valor.Situacao);
        Assert.Equal(3, resultado.Valor.Reinicios);
        Assert.False(resultado.Valor.IndiceAnteriorMantido);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, _banco.Indices[livro.Id].Resumo.Situacao);
        Assert.Empty(_banco.Indices[livro.Id].Paginas);
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok)]
    [InlineData(SituacaoTexto.Parcial)]
    public async Task Extrator_que_falha_num_livro_que_ja_tem_indice_nao_apaga_o_indice_que_funciona(SituacaoTexto antes)
    {
        var livro = Semear(antes);
        _extracao.Resposta = ExtracaoDeTextoFalsa.Falhou();

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.True(resultado.Valor.IndiceAnteriorMantido);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, resultado.Valor.Situacao); // o que o extrator disse agora; o livro continua como estava
        Assert.Empty(_banco.Indices); // nada foi gravado
        Assert.DoesNotContain(Passo.AbrirBanco, _trilha.Passados);
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok)]
    [InlineData(SituacaoTexto.Parcial)]
    public async Task Todas_as_paginas_falhando_no_extrator_novo_tambem_nao_apaga_o_indice_que_funciona(SituacaoTexto antes)
    {
        // E5-3 (R1 do Newt): ResumoDoIndice.Lido(ExtracaoFalhou, 0, n) tem PaginasComTexto = 0 (nao nulo); a guarda antiga so olhava para nulo.
        var livro = Semear(antes, paginas: 3);
        _extracao.Resposta = new TextoPreparado([], ResumoDoIndice.Lido(SituacaoTexto.ExtracaoFalhou, 0, 3, "pdfium", "157", 1, DateTimeOffset.UtcNow), 0);

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.True(resultado.Valor.IndiceAnteriorMantido);
        Assert.Empty(_banco.Indices); // nada foi gravado: o indice e o estado antigos continuam
        Assert.DoesNotContain(Passo.AbrirBanco, _trilha.Passados);
    }

    [Theory]
    [InlineData(SituacaoTexto.SemCamadaDeTexto)]
    [InlineData(SituacaoTexto.ExtracaoFalhou)]
    public async Task Livro_escaneado_ou_que_ja_falhou_recebe_o_novo_resultado_mesmo_se_o_extrator_falhar_de_novo(SituacaoTexto antes)
    {
        var livro = Semear(antes);
        _extracao.Resposta = ExtracaoDeTextoFalsa.Falhou();

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.False(resultado.Valor.IndiceAnteriorMantido);
        Assert.Contains(livro.Id, _banco.Indices.Keys);
    }

    [Fact]
    public async Task Reindexar_um_livro_ok_com_sucesso_troca_o_indice()
    {
        var livro = Semear(SituacaoTexto.Ok);
        _extracao.Resposta = ExtracaoDeTextoFalsa.Boa(3);

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.Equal(SituacaoTexto.Ok, resultado.Valor.Situacao);
        Assert.False(resultado.Valor.IndiceAnteriorMantido);
        Assert.Equal(3, _banco.Indices[livro.Id].Paginas.Count);
    }

    [Theory]
    [InlineData(SituacaoTexto.Ok)]
    [InlineData(SituacaoTexto.Parcial)]
    public async Task Nova_leitura_que_nao_acha_texto_nenhum_substitui_o_indice_por_vazio_e_nao_e_falha_do_extrator(SituacaoTexto antes)
    {
        // Regra ja existente (E5-3, decisao 1; documentada no E5-5): so a FALHA do extrator preserva o indice anterior. Uma leitura que termina bem e conclui
        // "escaneado" (SemCamadaDeTexto) e a verdade atual do PDF, e troca o indice antigo por vazio.
        var livro = Semear(antes, paginas: 3);
        _extracao.Resposta = new TextoPreparado([], ResumoDoIndice.Lido(SituacaoTexto.SemCamadaDeTexto, 0, 0, "pdfium", "157.0.8100", 1, DateTimeOffset.UtcNow), 0);

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.False(resultado.Valor.IndiceAnteriorMantido);
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, resultado.Valor.Situacao);
        var (paginas, resumo) = _banco.Indices[livro.Id];
        Assert.Empty(paginas);
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, resumo.Situacao);
    }

    [Fact]
    public async Task Cancelar_durante_a_extracao_lanca_e_nada_e_gravado()
    {
        var livro = Semear();
        using var cts = new CancellationTokenSource();
        _extracao.Comportamento = async (_, _, _, ct) =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return ExtracaoDeTextoFalsa.Boa(3);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().ExecutarAsync(livro.Id, null, cts.Token));

        Assert.Empty(_banco.Indices);
    }

    [Fact]
    public async Task Cancelar_na_gravacao_nao_confirma_a_unidade_e_o_indice_antigo_fica()
    {
        var livro = Semear(SituacaoTexto.Ok);
        using var cts = new CancellationTokenSource();
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.Indexar)
            {
                cts.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().ExecutarAsync(livro.Id, null, cts.Token));

        Assert.Empty(_banco.Indices);
        Assert.DoesNotContain(Passo.ConfirmarBanco, _trilha.Passados);
    }

    [Fact]
    public async Task Banco_que_recusa_gravar_vira_falha_ao_gravar_e_nada_muda()
    {
        var livro = Semear();
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.Indexar)
            {
                throw new FalhaDePersistenciaException("disco cheio");
            }
        };

        var resultado = await Criar().ExecutarAsync(livro.Id, null, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, resultado.Erro.Codigo);
        Assert.Empty(_banco.Indices);
    }

    [Fact]
    public async Task Progresso_e_repassado_a_extracao()
    {
        var livro = Semear();
        var progresso = new ProgressoSincrono<ProgressoExtracao>();
        _extracao.Comportamento = (_, total, p, _) =>
        {
            p!.Report(new ProgressoExtracao(1, total));
            return Task.FromResult(ExtracaoDeTextoFalsa.Boa(3));
        };

        await Criar().ExecutarAsync(livro.Id, progresso, CancellationToken.None);

        Assert.Equal([new ProgressoExtracao(1, 3)], progresso.Relatos);
    }

    [Fact]
    public async Task Token_ja_cancelado_nao_toca_em_nada()
    {
        var livro = Semear();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().ExecutarAsync(livro.Id, null, cts.Token));

        Assert.Empty(_extracao.Chamadas);
        Assert.Empty(_trilha.Passados);
    }
}
