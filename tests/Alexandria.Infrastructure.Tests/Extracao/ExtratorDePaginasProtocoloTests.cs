using System.Diagnostics;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Extracao;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>
/// O CLIENTE de <c>extrair</c> contra a Sonda (extrator de mentira): cada modo desrespeita o protocolo de um jeito, e o app tem de
/// sobreviver, entregar so o que e legitimo, dizer o que aconteceu com um codigo tipado e nao deixar processo vivo.
/// </summary>
public sealed class ExtratorDePaginasProtocoloTests : IDisposable
{
    private static readonly TimeSpan EsperaDeMorte = TimeSpan.FromSeconds(10);

    private readonly RaizTemporaria _raiz = new();

    public ExtratorDePaginasProtocoloTests() => Directory.CreateDirectory(_raiz.Caminho);

    public void Dispose() => _raiz.Dispose();

    private sealed class Coletor
    {
        public List<PaginaExtraida> Paginas { get; } = [];

        public ValueTask Receber(PaginaExtraida pagina, CancellationToken ct)
        {
            Paginas.Add(pagina);
            return ValueTask.CompletedTask;
        }
    }

    private static Task<Resultado<ResumoDaExtracao>> Extrair(
        ExtratorEmProcessoSeparado cliente, Coletor coletor, OpcoesDeExtracao? opcoes = null, CancellationToken ct = default) =>
        cliente.ExtrairAsync("C:\\qualquer.pdf", opcoes ?? new OpcoesDeExtracao(), coletor.Receber, ct);

    private static ExtratorEmProcessoSeparado Falso(params string[] argumentos) =>
        ExecutaveisDeTeste.ClienteFalsoDeExtracao(argumentos: argumentos);

    // ------------------------------------------------------------------ caminho feliz

    [Fact]
    public async Task Resposta_correta_entrega_todas_as_paginas_em_ordem_e_o_resumo()
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-ok", "5"), coletor);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        Assert.Equal([1, 2, 3, 4, 5], coletor.Paginas.Select(p => p.Numero));
        Assert.Equal("pagina 3", coletor.Paginas[2].TextoBruto);
        Assert.All(coletor.Paginas, p => Assert.Equal(SituacaoDaLeituraDaPagina.Ok, p.Situacao));
        Assert.Equal(5, r.Valor.PaginasEntregues);
        Assert.Equal(5, r.Valor.Inspecao.TotalPaginas);
        Assert.Equal(ClasseDoPdf.Ok, r.Valor.Inspecao.Classe);
        Assert.Equal(MotoresDeExtracao.Pdfium, r.Valor.Motor);
        Assert.Equal(MotoresDeExtracao.Pdfium, ExecutaveisDeTeste.ClienteFalso().Identificador);
    }

    [Fact]
    public async Task De_e_ignorar_chegam_ao_extrator_e_so_as_paginas_pedidas_voltam()
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-eco"), coletor, new OpcoesDeExtracao(4, new HashSet<int> { 8, 6 }));

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        Assert.Equal([4, 5, 7, 9, 10], coletor.Paginas.Select(p => p.Numero));
        Assert.Equal(5, r.Valor.PaginasEntregues);
    }

    [Fact]
    public async Task Sem_opcoes_o_documento_inteiro_e_pedido()
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-eco"), coletor);

        Assert.True(r.Sucesso);
        Assert.Equal(Enumerable.Range(1, 10), coletor.Paginas.Select(p => p.Numero));
    }

    [Fact]
    public async Task Pdf_que_nao_abre_e_sucesso_com_a_classe_e_zero_paginas_nao_e_falha_do_extrator()
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-pdf-danificado"), coletor);

        Assert.True(r.Sucesso);
        Assert.Equal(ClasseDoPdf.Danificado, r.Valor.Inspecao.Classe);
        Assert.Equal(0, r.Valor.PaginasEntregues);
        Assert.Empty(coletor.Paginas);
    }

    [Fact]
    public async Task Retorno_de_chamada_roda_em_sequencia_uma_pagina_por_vez_e_o_extrator_espera()
    {
        var emAndamento = 0;
        var maximo = 0;
        var numeros = new List<int>();

        var r = await Falso("--falso-extrair-ok", "6").ExtrairAsync("C:\\x.pdf", new OpcoesDeExtracao(), async (pagina, ct) =>
        {
            maximo = Math.Max(maximo, Interlocked.Increment(ref emAndamento));
            await Task.Delay(40, ct);
            numeros.Add(pagina.Numero);
            Interlocked.Decrement(ref emAndamento);
        }, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(1, maximo);
        Assert.Equal([1, 2, 3, 4, 5, 6], numeros);
    }

    // ------------------------------------------------------------------ queda, corte, travamento

    [Fact]
    public async Task Extrator_que_sai_sem_mandar_o_fim_e_queda_e_diz_quantas_paginas_ja_chegaram()
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-corta", "2"), coletor);

        Assert.True(r.Falhou);
        Assert.Equal("extrator_caiu", r.Erro.Codigo.Valor);
        Assert.Equal([1, 2], coletor.Paginas.Select(p => p.Numero));
        var detalhe = Assert.IsType<InterrupcaoDaExtracao>(r.Erro.Detalhe);
        Assert.Equal(new InterrupcaoDaExtracao(TotalPaginas: 5, PaginasEntregues: 2, UltimaPaginaEntregue: 2), detalhe);
    }

    [Fact]
    public async Task Queda_nativa_com_codigo_de_acesso_invalido_vira_extrator_caiu_com_o_codigo_de_saida()
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-morre", "3"), coletor);

        Assert.True(r.Falhou);
        Assert.Equal("extrator_caiu", r.Erro.Codigo.Valor);
        Assert.Contains("0xC0000005", r.Erro.Mensagem, StringComparison.Ordinal);
        Assert.Equal(3, coletor.Paginas.Count);
        Assert.Equal(3, Assert.IsType<InterrupcaoDaExtracao>(r.Erro.Detalhe).UltimaPaginaEntregue);
    }

    [Fact]
    public async Task Extrator_travado_depois_de_algumas_paginas_estoura_o_prazo_sem_mensagem_e_o_processo_morre()
    {
        var arquivoDePid = Path.Combine(_raiz.Caminho, "pid.txt");
        var coletor = new Coletor();
        var cliente = ExecutaveisDeTeste.ClienteFalsoDeExtracao(TimeSpan.FromSeconds(1), null, "--falso-extrair-trava", "2", arquivoDePid);
        var relogio = Stopwatch.StartNew();

        var r = await Extrair(cliente, coletor);

        Assert.True(r.Falhou);
        Assert.Equal("extrator_tempo_esgotado", r.Erro.Codigo.Valor);
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(15), $"demorou {relogio.Elapsed}");
        Assert.Equal(2, coletor.Paginas.Count);
        Assert.Equal(2, Assert.IsType<InterrupcaoDaExtracao>(r.Erro.Detalhe).PaginasEntregues);
        var pid = int.Parse(await File.ReadAllTextAsync(arquivoDePid), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(pid), EsperaDeMorte), "o extrator travado ficou vivo");
    }

    [Fact]
    public async Task Prazo_sem_mensagem_e_renovado_a_cada_pagina_extracao_longa_porem_viva_nao_estoura()
    {
        // 5 paginas, uma a cada 400 ms (2 s no total) com prazo de silencio de 1 s: nenhum silencio passa de 1 s.
        var coletor = new Coletor();
        var cliente = ExecutaveisDeTeste.ClienteFalsoDeExtracao(TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1), "--falso-extrair-lento", "5", "400");

        var r = await Extrair(cliente, coletor);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        Assert.Equal(5, coletor.Paginas.Count);
    }

    [Fact]
    public async Task Tempo_total_da_extracao_vale_mesmo_com_o_extrator_vivo()
    {
        // 30 paginas a 200 ms = 6 s; o teto total e 1,5 s. O silencio nunca passa de 200 ms, mas o conjunto passa do teto.
        var coletor = new Coletor();
        var cliente = ExecutaveisDeTeste.ClienteFalsoDeExtracao(TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(1500), "--falso-extrair-lento", "30", "200");
        var relogio = Stopwatch.StartNew();

        var r = await Extrair(cliente, coletor);

        Assert.True(r.Falhou);
        Assert.Equal("extrator_tempo_esgotado", r.Erro.Codigo.Valor);
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(5), $"demorou {relogio.Elapsed}");
        Assert.InRange(coletor.Paginas.Count, 1, 29);
    }

    [Fact]
    public async Task Cancelamento_mata_o_extrator_lanca_OperationCanceled_e_nao_deixa_processo()
    {
        var arquivoDePid = Path.Combine(_raiz.Caminho, "pid-cancelar.txt");
        using var fonte = new CancellationTokenSource();
        var coletor = new Coletor();
        var cliente = Falso("--falso-extrair-trava", "2", arquivoDePid);

        var tarefa = Extrair(cliente, coletor, ct: fonte.Token);
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => File.Exists(arquivoDePid), TimeSpan.FromSeconds(15)), "o extrator nao chegou a travar");
        await fonte.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tarefa);
        var pid = int.Parse(await File.ReadAllTextAsync(arquivoDePid), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(pid), EsperaDeMorte), "o extrator cancelado ficou vivo");
    }

    [Fact]
    public async Task Token_ja_cancelado_nem_inicia_o_processo()
    {
        using var fonte = new CancellationTokenSource();
        await fonte.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Extrair(Falso("--falso-extrair-ok", "3"), new Coletor(), ct: fonte.Token));
    }

    [Fact]
    public async Task Excecao_do_retorno_de_chamada_sobe_para_quem_chamou_e_o_extrator_morre()
    {
        var arquivoDePid = Path.Combine(_raiz.Caminho, "pid-excecao.txt");
        var cliente = Falso("--falso-extrair-trava", "3", arquivoDePid);
        var vistas = 0;

        var erro = await Assert.ThrowsAsync<InvalidOperationException>(() => cliente.ExtrairAsync(
            "C:\\x.pdf",
            new OpcoesDeExtracao(),
            (pagina, ct) => ++vistas == 2 ? throw new InvalidOperationException("o banco recusou") : ValueTask.CompletedTask,
            CancellationToken.None));

        Assert.Equal("o banco recusou", erro.Message);
        var pid = int.Parse(await File.ReadAllTextAsync(arquivoDePid), System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(pid), EsperaDeMorte), "o extrator ficou vivo depois da excecao do chamador");
    }

    // ------------------------------------------------------------------ o extrator mente

    [Theory]
    [InlineData("--falso-extrair-desordem")] // 1, 3, 2
    [InlineData("--falso-extrair-repete")] // 1, 1
    [InlineData("--falso-extrair-fim-errado")] // 3 paginas, fim diz 2
    [InlineData("--falso-extrair-faltam")] // fim confere, mas faltam paginas
    [InlineData("--falso-extrair-sem-inspecao")] // pagina antes da inspecao
    [InlineData("--falso-extrair-outro-motor")] // motor diferente do esperado
    [InlineData("--falso-extrair-pagina-grande")] // linha maior que 1 MiB
    [InlineData("--falso-extrair-pagina-alem")] // pagina 4 de um documento de 3
    [InlineData("--falso-extrair-classe-ruim-com-pagina")] // PDF danificado que manda pagina
    [InlineData("--falso-extrair-versao-errada")] // pagina 2 com v:2
    public async Task Resposta_fora_do_protocolo_vira_resposta_invalida_e_nunca_entrega_pagina_ilegitima(string modo)
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso(modo), coletor);

        Assert.True(r.Falhou);
        Assert.Equal("extrator_resposta_invalida", r.Erro.Codigo.Valor);
        Assert.All(coletor.Paginas, p => Assert.InRange(p.Numero, 1, 3));
        Assert.DoesNotContain("C:\\", r.Erro.Mensagem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pagina_fora_de_ordem_nao_chega_ao_chamador_so_a_anterior_chegou()
    {
        var coletor = new Coletor();

        await Extrair(Falso("--falso-extrair-desordem"), coletor);

        Assert.Equal([1, 3], coletor.Paginas.Select(p => p.Numero)); // 3 e legitima (> 1, <= 3); a 2 depois da 3 nao
    }

    [Theory]
    [InlineData("n0")]
    [InlineData("texto")]
    [InlineData("situacao")]
    public async Task Pagina_com_valor_invalido_e_recusada_antes_de_chegar_ao_chamador(string tipo)
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-pagina-invalida", tipo), coletor);

        Assert.True(r.Falhou);
        Assert.Equal("extrator_resposta_invalida", r.Erro.Codigo.Valor);
        Assert.Empty(coletor.Paginas);
    }

    [Fact]
    public async Task Ignorada_ou_anterior_a_primeira_pedida_nao_e_aceita_mesmo_que_o_extrator_mande()
    {
        // O modo "ok" ignora o comando e manda 1..5. Pedido: a partir da 3. A pagina 1 e ilegitima.
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-ok", "5"), coletor, new OpcoesDeExtracao(3));

        Assert.True(r.Falhou);
        Assert.Equal("extrator_resposta_invalida", r.Erro.Codigo.Valor);
        Assert.Empty(coletor.Paginas);
    }

    [Theory]
    [InlineData("caminho_invalido", "pdf_inacessivel")]
    [InlineData("arquivo_ilegivel", "pdf_inacessivel")]
    [InlineData("erro_interno", "extrator_erro_interno")]
    [InlineData("limite_excedido", "extracao_limite_de_paginas")]
    [InlineData("parametro_invalido", "extrator_recusou_entrada")]
    [InlineData("cancelado", "extrator_caiu")]
    [InlineData("codigo-que-nao-existe", "extrator_recusou_entrada")]
    public async Task Erro_do_extrator_no_meio_da_extracao_vira_codigo_tipado_com_o_andamento(string codigoNoFio, string esperado)
    {
        var coletor = new Coletor();

        var r = await Extrair(Falso("--falso-extrair-erro-no-meio", "2", codigoNoFio), coletor);

        Assert.True(r.Falhou);
        Assert.Equal(esperado, r.Erro.Codigo.Valor);
        Assert.Equal(2, Assert.IsType<InterrupcaoDaExtracao>(r.Erro.Detalhe).PaginasEntregues);
    }

    [Fact]
    public async Task Programa_inexistente_e_extrator_indisponivel_sem_excecao()
    {
        var cliente = new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(Path.Combine(_raiz.Caminho, "nao-existe.exe")));

        var r = await Extrair(cliente, new Coletor());

        Assert.True(r.Falhou);
        Assert.Equal("extrator_indisponivel", r.Erro.Codigo.Valor);
    }

    [Fact]
    public async Task Argumentos_defeituosos_sao_defeito_de_quem_chama_e_nada_e_iniciado()
    {
        var cliente = Falso("--falso-extrair-ok", "1");
        var coletor = new Coletor();

        await Assert.ThrowsAnyAsync<ArgumentException>(() => cliente.ExtrairAsync(" ", new OpcoesDeExtracao(), coletor.Receber, CancellationToken.None));
        await Assert.ThrowsAnyAsync<ArgumentNullException>(() => cliente.ExtrairAsync("C:\\x.pdf", null!, coletor.Receber, CancellationToken.None));
        await Assert.ThrowsAnyAsync<ArgumentNullException>(() => cliente.ExtrairAsync("C:\\x.pdf", new OpcoesDeExtracao(), null!, CancellationToken.None));
        await Assert.ThrowsAnyAsync<ArgumentOutOfRangeException>(() => cliente.ExtrairAsync("C:\\x.pdf", new OpcoesDeExtracao(0), coletor.Receber, CancellationToken.None));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => cliente.ExtrairAsync("C:\\x.pdf", new OpcoesDeExtracao(1, new HashSet<int> { 0 }), coletor.Receber, CancellationToken.None));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => cliente.ExtrairAsync(
            "C:\\x.pdf", new OpcoesDeExtracao(1, Enumerable.Range(1, ProtocoloDoExtrator.LimiteDePaginasAIgnorar + 1).ToHashSet()), coletor.Receber, CancellationToken.None));
        Assert.Empty(coletor.Paginas);
    }

    [Fact]
    public void Codigo_de_erro_da_extracao_esta_no_catalogo_com_mensagem()
    {
        Assert.Equal("extracao_limite_de_paginas", CodigosDeErro.Extracao.LimiteDePaginasExcedido.Valor);
        Assert.False(string.IsNullOrWhiteSpace(CodigosDeErro.MensagemPadrao(CodigosDeErro.Extracao.LimiteDePaginasExcedido)));
    }
}
