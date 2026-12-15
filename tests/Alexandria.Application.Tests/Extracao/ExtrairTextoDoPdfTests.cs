using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>E5-2: da extracao ao texto pronto para o indice, com a recuperacao de queda do ARCHITECTURE 4.3. Sem banco e sem processo (extrator roteirizado).</summary>
public class ExtrairTextoDoPdfTests
{
    private const string Pdf = @"C:\fake\livro.pdf";

    private readonly ExtratorDePaginasRoteirizado _extrator = new();
    private readonly RelogioDoIndice _relogio = new();
    private readonly LogEmLista<ExtrairTextoDoPdf> _log = new();

    private ExtrairTextoDoPdf Criar(OpcoesDeIndexacao? opcoes = null)
    {
        var normalizador = new NormalizadorDeTexto();
        return new ExtrairTextoDoPdf(_extrator, new ClassificadorDeTexto(normalizador), normalizador, _relogio, _log, opcoes);
    }

    private Task<TextoPreparado> Executar(int total, IProgress<ProgressoExtracao>? progresso = null, OpcoesDeIndexacao? opcoes = null, CancellationToken ct = default) =>
        Criar(opcoes).ExecutarAsync(Pdf, total, progresso, ct);

    // ---------------------------------------------------------------- caminho feliz e classificacao

    [Fact]
    public async Task Livro_todo_com_texto_vira_ok_com_as_paginas_normalizadas_e_o_resumo_completo()
    {
        _extrator.Completo(4, n => Paginas.BoaComTexto(n, $"Capitulo {n}:\u00A0mami-\nfero\u00ADs\ufb01  e coisas."));

        var texto = await Executar(4);

        Assert.Equal(SituacaoTexto.Ok, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.Nenhuma, texto.Resumo.Causa);
        Assert.Equal(4, texto.Resumo.PaginasComTexto);
        Assert.Equal(0, texto.Resumo.PaginasFalhas);
        Assert.Equal("pdfium", texto.Resumo.Extrator);
        Assert.Equal("157.0.8100", texto.Resumo.VersaoDoExtrator);
        Assert.Equal(NormalizadorDeTexto.Versao, texto.Resumo.VersaoDoNormalizador);
        Assert.Equal(_relogio.Agora, texto.Resumo.IndexadoEm);
        Assert.Equal(0, texto.Reinicios);
        Assert.Equal([1, 2, 3, 4], texto.Paginas.Select(p => p.Pagina));
        Assert.Equal("Capitulo 1: mamiferosfi e coisas.", texto.Paginas[0].TextoNormalizado); // hifen de quebra, hifen mole, ligadura e espacos
        var unica = Assert.Single(_extrator.Chamadas.Take(1));
        Assert.Equal(1, unica.PrimeiraPagina);
        Assert.Null(unica.PaginasAIgnorar);
    }

    [Fact]
    public async Task Pagina_vazia_e_escaneada_nao_entram_no_indice_e_o_livro_com_ate_50_por_cento_sem_texto_continua_ok()
    {
        _extrator.Completo(4, n => n <= 2 ? Paginas.Boa(n) : n == 3 ? Paginas.Vazia(n) : Paginas.Escaneada(n));

        var texto = await Executar(4);

        Assert.Equal(SituacaoTexto.Ok, texto.Resumo.Situacao); // exatamente 50% sem texto = Ok (decisao do gestor)
        Assert.Equal([1, 2], texto.Paginas.Select(p => p.Pagina));
        Assert.Equal(2, texto.Resumo.PaginasComTexto);
        Assert.Equal(0, texto.Resumo.PaginasFalhas);
    }

    [Fact]
    public async Task Mais_de_50_por_cento_sem_texto_e_parcial_sem_erro()
    {
        _extrator.Completo(4, n => n == 1 ? Paginas.Boa(n) : Paginas.Escaneada(n));

        var texto = await Executar(4);

        Assert.Equal(SituacaoTexto.Parcial, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.Nenhuma, texto.Resumo.Causa); // escassez de texto nao e erro
        Assert.Equal([1], texto.Paginas.Select(p => p.Pagina));
    }

    [Fact]
    public async Task Livro_todo_escaneado_e_sem_camada_de_texto_nao_e_erro_e_nao_grava_paginas()
    {
        _extrator.Completo(5, Paginas.Escaneada);

        var texto = await Executar(5);

        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.Nenhuma, texto.Resumo.Causa);
        Assert.Null(texto.Resumo.DetalheDaCausa);
        Assert.Empty(texto.Paginas);
        Assert.Equal(0, texto.Resumo.PaginasComTexto);
        Assert.Single(_extrator.Chamadas);
    }

    [Fact]
    public async Task Pagina_que_o_extrator_nao_leu_deixa_o_livro_parcial_com_pagina_com_erro()
    {
        _extrator.Completo(3, n => n == 2 ? Paginas.Falhou(n) : Paginas.Boa(n));

        var texto = await Executar(3);

        Assert.Equal(SituacaoTexto.Parcial, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.PaginasComErro, texto.Resumo.Causa);
        Assert.Equal(1, texto.Resumo.PaginasFalhas);
        Assert.Equal([1, 3], texto.Paginas.Select(p => p.Pagina));
    }

    [Fact]
    public async Task Todas_as_paginas_falhando_e_extracao_falhou_com_a_causa_de_pagina_com_erro()
    {
        _extrator.Completo(2, Paginas.Falhou);

        var texto = await Executar(2);

        Assert.Equal(SituacaoTexto.ExtracaoFalhou, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.PaginasComErro, texto.Resumo.Causa);
        Assert.Empty(texto.Paginas);
    }

    [Theory]
    [InlineData(ClasseDoPdf.ProtegidoPorSenha, CausaDoIndice.PdfComSenha)]
    [InlineData(ClasseDoPdf.Danificado, CausaDoIndice.PdfDanificado)]
    [InlineData(ClasseDoPdf.NaoEPdf, CausaDoIndice.NaoEPdf)]
    [InlineData(ClasseDoPdf.Vazio, CausaDoIndice.PdfVazio)]
    [InlineData(ClasseDoPdf.ErroInesperado, CausaDoIndice.Inesperada)]
    public async Task Pdf_que_o_extrator_classifica_como_nao_aberto_vira_extracao_falhou_com_a_causa_certa(ClasseDoPdf classe, CausaDoIndice causa)
    {
        _extrator.Passo((_, _, _) => Task.FromResult(Resultado<ResumoDaExtracao>.Ok(new ResumoDaExtracao(Paginas.Inspecao(0, classe), 0, MotoresDeExtracao.Pdfium))));

        var texto = await Executar(3);

        Assert.Equal(SituacaoTexto.ExtracaoFalhou, texto.Resumo.Situacao);
        Assert.Equal(causa, texto.Resumo.Causa);
        Assert.Empty(texto.Paginas);
        Assert.Null(texto.Resumo.PaginasComTexto);
    }

    [Fact]
    public async Task Total_de_paginas_diferente_do_livro_e_falha_para_nao_gravar_indice_incoerente()
    {
        _extrator.Completo(5);

        var texto = await Executar(3);

        Assert.Equal(SituacaoTexto.ExtracaoFalhou, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.Inesperada, texto.Resumo.Causa);
        Assert.Equal("paginas_divergentes", texto.Resumo.DetalheDaCausa);
        Assert.Empty(texto.Paginas);
    }

    // ---------------------------------------------------------------- queda do extrator (ARCHITECTURE 4.3)

    [Fact]
    public async Task Queda_no_meio_reinicia_na_pagina_depois_da_suspeita_ignorando_a_suspeita_e_o_livro_fica_parcial_com_uma_falha()
    {
        _extrator.CaiDepoisDa(ultimaEntregue: 4, total: 10).Completo(10);

        var texto = await Executar(10);

        Assert.Equal(2, _extrator.Chamadas.Count);
        Assert.Equal(1, _extrator.Chamadas[0].PrimeiraPagina);
        Assert.Equal(6, _extrator.Chamadas[1].PrimeiraPagina); // n+2: a 5 e a suspeita
        Assert.Equal([5], _extrator.Chamadas[1].PaginasAIgnorar);
        Assert.Equal(1, texto.Reinicios);
        Assert.Equal(SituacaoTexto.Parcial, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.PaginasComErro, texto.Resumo.Causa);
        Assert.Equal(1, texto.Resumo.PaginasFalhas);
        Assert.Equal(9, texto.Resumo.PaginasComTexto);
        Assert.Equal([1, 2, 3, 4, 6, 7, 8, 9, 10], texto.Paginas.Select(p => p.Pagina));
        Assert.Contains(_log.Registros, r => r.Nivel == Microsoft.Extensions.Logging.LogLevel.Warning && r.Mensagem.Contains("pagina 5", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Queda_no_tempo_esgotado_e_na_resposta_invalida_tambem_reiniciam()
    {
        _extrator
            .CaiDepoisDa(2, 6, CodigosDeErro.Extracao.ExtratorTempoEsgotado)
            .CaiDepoisDa(4, 6, CodigosDeErro.Extracao.ExtratorRespostaInvalida)
            .Completo(6);

        var texto = await Executar(6);

        Assert.Equal(2, texto.Reinicios);
        Assert.Equal([3, 5], _extrator.Chamadas[2].PaginasAIgnorar!.Order());
        Assert.Equal(6, _extrator.Chamadas[2].PrimeiraPagina);
        Assert.Equal(SituacaoTexto.Parcial, texto.Resumo.Situacao); // 4 de 6 com texto, 2 falhas
        Assert.Equal(2, texto.Resumo.PaginasFalhas);
        Assert.Equal([1, 2, 4, 6], texto.Paginas.Select(p => p.Pagina));
    }

    [Fact]
    public async Task Queda_antes_de_inspecionar_repete_o_pedido_igual_sem_suspeita()
    {
        _extrator.CaiAntesDaInspecao().Completo(3);

        var texto = await Executar(3);

        Assert.Equal(2, _extrator.Chamadas.Count);
        Assert.Equal(_extrator.Chamadas[0], _extrator.Chamadas[1]);
        Assert.Equal(1, texto.Reinicios);
        Assert.Equal(SituacaoTexto.Ok, texto.Resumo.Situacao);
        Assert.Equal(0, texto.Resumo.PaginasFalhas);
    }

    [Fact]
    public async Task Queda_depois_da_ultima_pagina_e_antes_do_fim_nao_perde_nada_e_nao_reinicia()
    {
        _extrator.CaiDepoisDa(ultimaEntregue: 5, total: 5);

        var texto = await Executar(5);

        Assert.Single(_extrator.Chamadas);
        Assert.Equal(0, texto.Reinicios);
        Assert.Equal(SituacaoTexto.Ok, texto.Resumo.Situacao);
        Assert.Equal([1, 2, 3, 4, 5], texto.Paginas.Select(p => p.Pagina));
    }

    [Fact]
    public async Task Queda_na_ultima_pagina_marca_a_pagina_como_falha_e_conclui_sem_novo_reinicio()
    {
        _extrator.CaiDepoisDa(ultimaEntregue: 4, total: 5);

        var texto = await Executar(5);

        Assert.Single(_extrator.Chamadas); // nada depois da suspeita para pedir (de > total seria parametro invalido)
        Assert.Equal(1, texto.Reinicios);
        Assert.Equal(SituacaoTexto.Parcial, texto.Resumo.Situacao);
        Assert.Equal(1, texto.Resumo.PaginasFalhas);
        Assert.Equal([1, 2, 3, 4], texto.Paginas.Select(p => p.Pagina));
    }

    [Fact]
    public async Task Queda_em_toda_tentativa_esgota_os_tres_reinicios_e_o_livro_fica_extracao_falhou_sem_nenhuma_pagina()
    {
        _extrator.CaiDepoisDa(2, 10).CaiDepoisDa(5, 10).CaiDepoisDa(8, 10).CaiDepoisDa(9, 10);

        var texto = await Executar(10);

        Assert.Equal(4, _extrator.Chamadas.Count); // 1 + 3 reinicios
        Assert.Equal(3, texto.Reinicios);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.ExtratorCaiu, texto.Resumo.Causa);
        Assert.Equal("extrator_caiu", texto.Resumo.DetalheDaCausa);
        Assert.Empty(texto.Paginas); // nada de indice parcial: as paginas lidas antes das quedas NAO sao gravadas
        Assert.Null(texto.Resumo.PaginasComTexto);
        Assert.Null(texto.Resumo.VersaoDoNormalizador);
        Assert.Null(texto.Resumo.IndexadoEm);
    }

    [Fact]
    public async Task Com_zero_reinicios_permitidos_a_primeira_queda_ja_e_extracao_falhou()
    {
        _extrator.CaiDepoisDa(3, 10);

        var texto = await Executar(10, opcoes: new OpcoesDeIndexacao { MaximoDeReinicios = 0 });

        Assert.Single(_extrator.Chamadas);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, texto.Resumo.Situacao);
        Assert.Empty(texto.Paginas);
    }

    [Theory]
    [MemberData(nameof(FalhasQueNenhumReinicioResolve))]
    public async Task Falha_sistematica_do_extrator_nao_reinicia_e_vira_extracao_falhou_inesperada(string codigo)
    {
        _extrator.Falha(new CodigoErro(codigo));

        var texto = await Executar(3);

        Assert.Single(_extrator.Chamadas);
        Assert.Equal(SituacaoTexto.ExtracaoFalhou, texto.Resumo.Situacao);
        Assert.Equal(CausaDoIndice.Inesperada, texto.Resumo.Causa);
        Assert.Equal(codigo, texto.Resumo.DetalheDaCausa);
        Assert.Empty(texto.Paginas);
    }

    public static TheoryData<string> FalhasQueNenhumReinicioResolve() =>
        [
            CodigosDeErro.Extracao.ExtratorIndisponivel.Valor,
            CodigosDeErro.Extracao.ExtratorErroInterno.Valor,
            CodigosDeErro.Extracao.ExtratorRecusouEntrada.Valor,
            CodigosDeErro.Extracao.PdfInacessivel.Valor,
            CodigosDeErro.Extracao.LimiteDePaginasExcedido.Valor,
        ];

    [Fact]
    public async Task O_detalhe_da_falha_nunca_leva_o_caminho_do_pdf()
    {
        _extrator.CaiDepoisDa(1, 3).CaiDepoisDa(2, 3).CaiDepoisDa(2, 3).CaiDepoisDa(2, 3);

        var texto = await Executar(3);

        Assert.DoesNotContain("fake", texto.Resumo.DetalheDaCausa ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.All(_log.Registros, r => Assert.DoesNotContain("livro.pdf", r.Mensagem, StringComparison.OrdinalIgnoreCase));
        Assert.All(_log.Registros, r => Assert.DoesNotContain(@"C:\", r.Mensagem, StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- cancelamento e progresso

    [Fact]
    public async Task Cancelar_no_meio_lanca_e_nao_devolve_resultado()
    {
        using var cts = new CancellationTokenSource();
        _extrator.Passo(async (opcoes, aoReceber, ct) =>
        {
            await aoReceber(Paginas.Boa(1), ct);
            await cts.CancelAsync();
            await aoReceber(Paginas.Boa(2), ct); // o retorno de chamada observa o cancelamento
            return Resultado<ResumoDaExtracao>.Ok(new ResumoDaExtracao(Paginas.Inspecao(3), 2, MotoresDeExtracao.Pdfium));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Executar(3, ct: cts.Token));
    }

    [Fact]
    public async Task Cancelar_antes_de_comecar_nem_chama_o_extrator()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Executar(3, ct: cts.Token));

        Assert.Empty(_extrator.Chamadas);
    }

    [Fact]
    public async Task Cancelar_durante_a_espera_entre_reinicios_tambem_lanca()
    {
        using var cts = new CancellationTokenSource();
        _extrator.Passo((opcoes, aoReceber, ct) =>
        {
            cts.Cancel();
            return Task.FromResult(Resultado<ResumoDaExtracao>.Falha(new Erro(CodigosDeErro.Extracao.ExtratorCaiu, "caiu", new InterrupcaoDaExtracao(5, 0, 0))));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Executar(5, ct: cts.Token));

        Assert.Single(_extrator.Chamadas); // nao reiniciou: o cancelamento vale mais que a recuperacao
    }

    [Fact]
    public async Task Progresso_e_espacado_nunca_diminui_e_o_ultimo_relato_sempre_sai()
    {
        var progresso = new ProgressoSincrono<ProgressoExtracao>();
        _extrator.Passo(async (opcoes, aoReceber, ct) =>
        {
            for (var n = 1; n <= 100; n++)
            {
                await aoReceber(Paginas.Boa(n), ct);
                _relogio.Avancar(TimeSpan.FromMilliseconds(20)); // 5 paginas por intervalo de 100 ms
            }

            return Resultado<ResumoDaExtracao>.Ok(new ResumoDaExtracao(Paginas.Inspecao(100), 100, MotoresDeExtracao.Pdfium));
        });

        await Executar(100, progresso);

        Assert.InRange(progresso.Relatos.Count, 15, 25); // ~1 a cada 5 paginas, e nao 100
        Assert.Equal(new ProgressoExtracao(1, 100), progresso.Relatos[0]);
        Assert.Equal(new ProgressoExtracao(100, 100), progresso.Relatos[^1]);
        Assert.Equal(progresso.Relatos.Select(r => r.PaginasProcessadas).Order(), progresso.Relatos.Select(r => r.PaginasProcessadas));
        Assert.Equal(100, progresso.Relatos[^1].Percentual);
    }

    [Fact]
    public async Task Progresso_conta_a_pagina_pulada_depois_de_uma_queda()
    {
        var progresso = new ProgressoSincrono<ProgressoExtracao>();
        _extrator.CaiDepoisDa(1, 3).Completo(3);

        await Executar(3, progresso, new OpcoesDeIndexacao { IntervaloDoProgresso = TimeSpan.Zero });

        Assert.Equal(new ProgressoExtracao(3, 3), progresso.Relatos[^1]);
        Assert.Contains(new ProgressoExtracao(2, 3), progresso.Relatos); // a pagina 2 pulada
    }

    // ---------------------------------------------------------------- argumentos e opcoes

    [Fact]
    public void Dependencias_e_opcoes_invalidas_sao_defeito()
    {
        var normalizador = new NormalizadorDeTexto();
        var classificador = new ClassificadorDeTexto(normalizador);
        Assert.Throws<ArgumentNullException>(() => new ExtrairTextoDoPdf(null!, classificador, normalizador, _relogio, _log));
        Assert.Throws<ArgumentNullException>(() => new ExtrairTextoDoPdf(_extrator, null!, normalizador, _relogio, _log));
        Assert.Throws<ArgumentNullException>(() => new ExtrairTextoDoPdf(_extrator, classificador, null!, _relogio, _log));
        Assert.Throws<ArgumentNullException>(() => new ExtrairTextoDoPdf(_extrator, classificador, normalizador, null!, _log));
        Assert.Throws<ArgumentNullException>(() => new ExtrairTextoDoPdf(_extrator, classificador, normalizador, _relogio, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => Criar(new OpcoesDeIndexacao { MaximoDeReinicios = -1 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Criar(new OpcoesDeIndexacao { IntervaloDoProgresso = TimeSpan.FromMilliseconds(-1) }));
    }

    [Fact]
    public async Task Caminho_vazio_e_total_menor_que_um_sao_defeito()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Criar().ExecutarAsync(" ", 3, null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Criar().ExecutarAsync(Pdf, 0, null, CancellationToken.None));
    }

    [Fact]
    public async Task O_identificador_do_motor_sem_hifen_vira_extrator_com_versao_zero()
    {
        _extrator.Identificador = "motor-sem-versao".Replace("-", "");
        _extrator.Completo(2);

        var texto = await Executar(2);

        Assert.Equal("motorsemversao", texto.Resumo.Extrator);
        Assert.Equal("0", texto.Resumo.VersaoDoExtrator);
    }

    [Fact]
    public void ProgressoExtracao_percentual_fica_entre_0_e_100()
    {
        Assert.Equal(0, new ProgressoExtracao(0, 0).Percentual);
        Assert.Equal(50, new ProgressoExtracao(5, 10).Percentual);
        Assert.Equal(100, new ProgressoExtracao(15, 10).Percentual);
    }
}
