using Alexandria.Application.Busca;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// E5-4 (parte 1) no banco REAL: a contagem por pagina do livro inteiro para a regua nos DOIS caminhos da consulta (rapido, ate 150 paginas; e o de contagem
/// separada, acima disso) e os contadores do estado parcial lidos de <c>book_file</c>. Texto sintetico; a amostra real esta em BuscaDaAmostraTests.
/// </summary>
public sealed class BuscaDoLeitorNoIndiceTests : IDisposable
{
    private readonly BibliotecaDeIndice _b = new();
    private readonly BuscarNoLivro _busca;

    public BuscaDoLeitorNoIndiceTests()
    {
        _busca = new BuscarNoLivro(new ConstrutorDeConsultaFts(), new ConsultasDoIndice(_b.Banco.Fabrica), NullLogger<BuscarNoLivro>.Instance);
    }

    public void Dispose() => _b.Dispose();

    private Task<ResultadoBusca> Buscar(Livro livro, string? texto, int limite = IBuscarNoLivro.LimiteDaListaDoLeitor, bool prefixo = true) =>
        _busca.ExecutarAsync(livro.Id, texto, limite, CancellationToken.None, prefixo);

    [Theory]
    [InlineData(40)]    // caminho rapido: o livro inteiro cabe nas 150 paginas da primeira consulta
    [InlineData(400)]   // caminho de contagem separada: acima de 150 paginas
    public async Task A_regua_recebe_uma_contagem_por_pagina_do_livro_inteiro_com_a_lista_cortada_em_200(int paginas)
    {
        var livro = await _b.SemearAsync(paginas);
        await _b.IndexarAsync(livro, [.. Enumerable.Range(1, paginas).Select(n => new PaginaIndexada(n, n % 2 == 0 ? "que coisa que fez que sim" : "nada aqui"))]);

        var r = await Buscar(livro, "que");

        var pares = Enumerable.Range(1, paginas).Where(n => n % 2 == 0).ToList();
        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Equal(pares.Count * 3, r.TotalOcorrencias);
        Assert.Equal(pares.Count, r.TotalPaginas);
        Assert.Equal(pares, r.OcorrenciasPorPagina.Select(c => c.Pagina));
        Assert.All(r.OcorrenciasPorPagina, c => Assert.Equal(3, c.Ocorrencias));
        Assert.Equal(r.TotalOcorrencias, r.OcorrenciasPorPagina.Sum(c => c.Ocorrencias));
        Assert.True(r.Ocorrencias.Count <= IBuscarNoLivro.LimiteDaListaDoLeitor);
        Assert.Equal(r.TotalOcorrencias > 200, r.Truncado);
        // A lista e as contagens contam as mesmas paginas: toda pagina da lista tem tique.
        Assert.All(r.Ocorrencias, o => Assert.Contains(r.OcorrenciasPorPagina, c => c.Pagina == o.Pagina));
    }

    [Fact]
    public async Task O_limite_da_lista_muda_o_tamanho_da_lista_e_nao_a_regua()
    {
        var livro = await _b.SemearAsync(300);
        await _b.IndexarAsync(livro, [.. Enumerable.Range(1, 300).Select(n => new PaginaIndexada(n, "que que"))]);

        var curto = await Buscar(livro, "que", limite: 10);
        var longo = await Buscar(livro, "que", limite: 2000);

        Assert.Equal(10, curto.Ocorrencias.Count);
        Assert.Equal(600, longo.Ocorrencias.Count);
        Assert.Equal(curto.OcorrenciasPorPagina, longo.OcorrenciasPorPagina);
        Assert.Equal(300, curto.OcorrenciasPorPagina.Count);
        Assert.Equal(600, curto.TotalOcorrencias);
    }

    [Fact]
    public async Task O_prefixo_no_ultimo_termo_chega_ao_resultado_e_conta_as_palavras_que_comecam_assim()
    {
        var livro = await _b.SemearAsync(3);
        await _b.IndexarAsync(livro, [new(1, "a virtude e as virtudes"), new(2, "nada"), new(3, "virtuoso")]);

        var com = await Buscar(livro, "virtu", prefixo: true);
        var sem = await Buscar(livro, "virtu", prefixo: false);

        Assert.True(com.PrefixoNoUltimoTermo);
        Assert.Equal(3, com.TotalOcorrencias);
        Assert.Equal([new ContagemDaPagina(1, 2), new ContagemDaPagina(3, 1)], com.OcorrenciasPorPagina);
        Assert.False(sem.PrefixoNoUltimoTermo);
        Assert.Equal(0, sem.TotalOcorrencias);
        Assert.Empty(sem.OcorrenciasPorPagina);
    }

    [Fact]
    public async Task Estado_parcial_traz_as_paginas_sem_texto_lidas_do_book_file_sem_ler_paginas()
    {
        var livro = await _b.SemearAsync(340);
        var comTexto = Enumerable.Range(1, 322).Select(n => new PaginaIndexada(n, n == 5 ? "a virtude" : "texto comum")).ToList();
        await _b.IndexarAsync(livro, comTexto, BibliotecaDeIndice.Lido(322, falhas: 4, SituacaoTexto.Parcial));

        var achou = await Buscar(livro, "virtude");
        var nada = await Buscar(livro, "inexistente");

        foreach (var r in new[] { achou, nada })
        {
            Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
            Assert.NotNull(r.Texto);
            Assert.Equal(SituacaoTexto.Parcial, r.Texto.Situacao);
            Assert.Equal(340, r.Texto.TotalPaginas);
            Assert.Equal(322, r.Texto.PaginasComTexto);
            Assert.Equal(4, r.Texto.PaginasFalhas);
            Assert.Equal(18, r.Texto.PaginasSemTexto);
            Assert.True(r.Texto.EhParcial);
            Assert.True(r.Texto.BuscaPossivel);
        }

        Assert.Equal(1, achou.TotalOcorrencias);
        Assert.Equal(0, nada.TotalOcorrencias);
    }

    [Fact]
    public async Task Livro_ok_traz_os_contadores_mas_nao_e_parcial()
    {
        var livro = await _b.SemearAsync(10);
        await _b.IndexarAsync(livro, [.. Enumerable.Range(1, 9).Select(n => new PaginaIndexada(n, "virtude"))]);

        var r = await Buscar(livro, "virtude");

        Assert.Equal(SituacaoTexto.Ok, r.Texto!.Situacao);
        Assert.Equal(1, r.Texto.PaginasSemTexto);
        Assert.False(r.Texto.EhParcial);
    }

    [Fact]
    public async Task Sem_contadores_gravados_a_tela_nao_recebe_numero_inventado()
    {
        var livro = await _b.SemearAsync(10);
        await _b.IndexarAsync(livro, [new(1, "virtude")]);
        using (var c = _b.Abrir())
        {
            c.Executar("UPDATE book_file SET pages_with_text = NULL, pages_failed = NULL WHERE book_id = @b", ("@b", livro.Id.ToString()));
        }

        var r = await Buscar(livro, "virtude");

        Assert.Equal(EstadoDaBusca.Concluida, r.Estado);
        Assert.Equal(1, r.TotalOcorrencias);
        Assert.Null(r.Texto);
    }

    [Theory]
    [InlineData(SituacaoTexto.SemCamadaDeTexto, CausaSemBusca.SemCamadaDeTexto)]
    [InlineData(SituacaoTexto.NaoIndexado, CausaSemBusca.NaoIndexado)]
    public async Task Os_estados_sem_busca_continuam_iguais_e_sem_regua_nem_texto(SituacaoTexto situacao, CausaSemBusca causa)
    {
        var livro = await _b.SemearAsync(10);
        if (situacao == SituacaoTexto.SemCamadaDeTexto)
        {
            await _b.IndexarAsync(livro, [], BibliotecaDeIndice.Lido(0, 0, SituacaoTexto.SemCamadaDeTexto));
        }

        var r = await Buscar(livro, "virtude");

        Assert.Equal(EstadoDaBusca.LivroSemBusca, r.Estado);
        Assert.Equal(causa, r.CausaSemBusca);
        Assert.Empty(r.OcorrenciasPorPagina);
        Assert.Null(r.Texto);
    }
}
