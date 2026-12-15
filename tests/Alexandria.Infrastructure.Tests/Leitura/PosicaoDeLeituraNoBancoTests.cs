using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Leitura;

/// <summary>
/// Posicao de leitura (E3-2) no SQLite real, com o esquema real, arquivos numa raiz temporaria e o fluxo real dos casos de uso:
/// abrir, salvar, coalescer, "Continuar" e a regra last_read_at >= imported_at.
/// </summary>
public sealed class PosicaoDeLeituraNoBancoTests : IDisposable
{
    private readonly AmbienteDeImportacao _amb = new();
    private readonly ReloginhoDeTeste _relogio = new();

    public void Dispose() => _amb.Dispose();

    private ConsultasDePosicoes Posicoes => new(_amb.Fabrica);

    private SalvarPosicao Salvar() => new(_amb.Escrita, _relogio, NullLogger<SalvarPosicao>.Instance);

    private AbrirLivroParaLeitura Abrir() =>
        new(_amb.Consultas, Posicoes, new ConsultasDeMarcadores(_amb.Fabrica), _amb.Armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance);

    private static PontoDeLeitura Ponto(int pagina, double fracao = 0, double? zoom = null) =>
        new(new NumeroPagina(pagina), fracao, zoom is { } z ? ModoZoom.ComFator(z) : ModoZoom.Ajustar);

    [Fact]
    public async Task Livro_nunca_aberto_nao_tem_posicao_e_abre_na_primeira_pagina()
    {
        var livro = await _amb.SemearLivroAsync("Dom Casmurro", "Machado de Assis");

        var sessao = (await Abrir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Null(await Posicoes.ObterAsync(livro.Id, CancellationToken.None));
        Assert.Null(sessao.PosicaoSalva);
        Assert.Equal(PontoDeLeitura.Inicio, sessao.PontoDeAbertura);
        Assert.Equal("Dom Casmurro", sessao.Livro.Titulo);
    }

    [Fact]
    public async Task Salvar_e_reabrir_devolve_pagina_fracao_e_zoom_exatos()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");

        Assert.True((await Salvar().ExecutarAsync(livro.Id, Ponto(97, 0.123456789012345, zoom: 1.75), CancellationToken.None)).Sucesso);

        // Outras instancias dos servicos sobre o mesmo arquivo do banco, como depois de fechar e abrir o app.
        var reaberto = (await new AbrirLivroParaLeitura(
            new ConsultasDeLivros(new FabricaDeConexaoSqlite(_amb.Disco.Pastas.ArquivoDoBanco)),
            new ConsultasDePosicoes(new FabricaDeConexaoSqlite(_amb.Disco.Pastas.ArquivoDoBanco)),
            new ConsultasDeMarcadores(new FabricaDeConexaoSqlite(_amb.Disco.Pastas.ArquivoDoBanco)),
            _amb.Armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance).ExecutarAsync(livro.Id, CancellationToken.None)).Valor;
        Assert.True(reaberto.ReabreDeOndeParou);
        Assert.Equal(97, reaberto.PontoDeAbertura.Pagina.Valor);
        Assert.Equal(0.123456789012345, reaberto.PontoDeAbertura.Fracao);
        Assert.Equal(1.75, reaberto.PontoDeAbertura.Zoom.Fator);
        Assert.Equal(_relogio.Agora, reaberto.PosicaoSalva!.AtualizadaEm);
    }

    [Fact]
    public async Task Zoom_ajustar_e_gravado_como_nulo_e_volta_como_ajustar()
    {
        var livro = await _amb.SemearLivroAsync("Ajustar");
        await Salvar().ExecutarAsync(livro.Id, Ponto(3, 0.5), CancellationToken.None);

        using var c = _amb.AbrirBanco();
        Assert.Equal(1, c.Escalar<int>("SELECT count(*) FROM reading_progress WHERE zoom IS NULL"));
        Assert.True((await Posicoes.ObterAsync(livro.Id, CancellationToken.None))!.Zoom.EhAjustar);
    }

    [Fact]
    public async Task Cada_livro_tem_uma_linha_so_e_a_gravacao_nova_substitui_a_anterior_inclusive_last_read_at()
    {
        var livro = await _amb.SemearLivroAsync("Uma linha");
        await Salvar().ExecutarAsync(livro.Id, Ponto(10, 0.1, zoom: 2), CancellationToken.None);
        _relogio.Avancar(TimeSpan.FromMinutes(5));

        await Salvar().ExecutarAsync(livro.Id, Ponto(20, 0.9), CancellationToken.None);

        using var c = _amb.AbrirBanco();
        Assert.Equal(1, c.Escalar<int>("SELECT count(*) FROM reading_progress"));
        var posicao = (await Posicoes.ObterAsync(livro.Id, CancellationToken.None))!;
        Assert.Equal(20, posicao.Pagina.Valor);
        Assert.Equal(0.9, posicao.FracaoDaPagina);
        Assert.True(posicao.Zoom.EhAjustar);
        Assert.Equal(_relogio.Agora, posicao.AtualizadaEm);
    }

    [Fact]
    public async Task Continuar_aponta_para_o_ultimo_livro_lido_com_a_pagina_e_o_momento()
    {
        var a = await _amb.SemearLivroAsync("Livro A");
        var b = await _amb.SemearLivroAsync("Livro B");
        await Salvar().ExecutarAsync(a.Id, Ponto(50), CancellationToken.None);
        _relogio.Avancar(TimeSpan.FromHours(1));
        await Salvar().ExecutarAsync(b.Id, Ponto(25), CancellationToken.None);
        var antes = (await _amb.Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor.Continuar;
        Assert.Equal(b.Id, antes!.Id);

        _relogio.Avancar(TimeSpan.FromHours(1));
        await Salvar().ExecutarAsync(a.Id, Ponto(51), CancellationToken.None);

        var estado = (await _amb.Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;
        Assert.Equal(a.Id, estado.Continuar!.Id);
        Assert.Equal(51, estado.Continuar.PaginaAtual);
        Assert.Equal(51, estado.Continuar.PercentualLido); // 51 de 100 paginas
        Assert.Equal(_relogio.Agora, estado.Continuar.UltimaLeituraEm);
        Assert.Equal(51, estado.Livros.Single(l => l.Id == a.Id).PaginaAtual);
    }

    [Fact]
    public async Task Relogio_que_voltou_nunca_deixa_last_read_at_antes_de_imported_at()
    {
        var importado = _relogio.Agora.AddDays(1); // o livro foi importado "amanha" em relacao ao relogio atual
        var livro = await _amb.SemearLivroAsync("Relogio", em: importado);

        Assert.True((await Salvar().ExecutarAsync(livro.Id, Ponto(2), CancellationToken.None)).Sucesso);

        using var c = _amb.AbrirBanco();
        Assert.Equal(1, c.Escalar<int>("SELECT count(*) FROM reading_progress rp JOIN book_file f ON f.book_id = rp.book_id WHERE rp.last_read_at >= f.imported_at"));
        var lido = (await _amb.Consultas.ObterAsync(livro.Id, CancellationToken.None))!;
        Assert.Equal(importado, lido.UltimaLeituraEm);
        Assert.True((await _amb.Estante().ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Pagina_alem_do_total_e_recusada_sem_gravar_nada()
    {
        var livro = await _amb.SemearLivroAsync("Curto"); // 100 paginas

        var r = await Salvar().ExecutarAsync(livro.Id, Ponto(101), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Leitor.PosicaoInvalida, r.Erro.Codigo);
        using var c = _amb.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM reading_progress"));
    }

    [Fact]
    public async Task Salvar_posicao_de_livro_que_nao_existe_devolve_livro_nao_encontrado()
    {
        var r = await Salvar().ExecutarAsync(LivroId.Novo(_relogio.Agora), Ponto(1), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
    }

    [Fact]
    public async Task Pdf_apagado_por_fora_da_arquivo_ausente_e_o_livro_continua_na_biblioteca_com_a_posicao()
    {
        var livro = await _amb.SemearLivroAsync("Apagado por fora");
        await Salvar().ExecutarAsync(livro.Id, Ponto(40), CancellationToken.None);
        File.Delete(_amb.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor);

        var r = await Abrir().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, r.Erro.Codigo);
        Assert.NotNull(await _amb.Consultas.ObterAsync(livro.Id, CancellationToken.None));
        Assert.Equal(40, (await Posicoes.ObterAsync(livro.Id, CancellationToken.None))!.Pagina.Valor);
    }

    [Fact]
    public async Task Remover_o_livro_leva_a_posicao_junto()
    {
        var livro = await _amb.SemearLivroAsync("Para remover");
        await Salvar().ExecutarAsync(livro.Id, Ponto(9), CancellationToken.None);

        await _amb.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        Assert.Null(await Posicoes.ObterAsync(livro.Id, CancellationToken.None));
        using var c = _amb.AbrirBanco();
        Assert.Equal(0, c.Escalar<int>("SELECT count(*) FROM reading_progress"));
    }

    [Fact]
    public async Task Gravacoes_simultaneas_de_livros_diferentes_sao_serializadas_e_todas_chegam_ao_banco()
    {
        var livros = new List<Livro>();
        for (var i = 0; i < 12; i++)
        {
            livros.Add(await _amb.SemearLivroAsync($"Livro {i}"));
        }

        var resultados = await Task.WhenAll(livros.Select((l, i) => Task.Run(() => Salvar().ExecutarAsync(l.Id, Ponto(i + 1, i / 20.0), CancellationToken.None))));

        Assert.All(resultados, r => Assert.True(r.Sucesso));
        for (var i = 0; i < livros.Count; i++)
        {
            Assert.Equal(i + 1, (await Posicoes.ObterAsync(livros[i].Id, CancellationToken.None))!.Pagina.Valor);
        }

        _amb.AssertConsistente(livrosEsperados: 12);
    }

    [Fact]
    public async Task Gravador_coalesce_a_rolagem_e_ao_voltar_o_banco_tem_a_ultima_posicao_uma_unica_gravacao()
    {
        var livro = await _amb.SemearLivroAsync("Rolagem");
        var relogio = new ReloginhoDeTeste();
        var contados = new GravacoesContadas(new SalvarPosicao(_amb.Escrita, relogio, NullLogger<SalvarPosicao>.Instance));
        await using var gravador = new GravadorDePosicao(contados, livro.Id, relogio, NullLogger<GravadorDePosicao>.Instance);

        for (var pagina = 1; pagina <= 60; pagina++)
        {
            gravador.Registrar(Ponto(pagina, pagina / 100.0));
        }

        Assert.Equal(0, contados.Chamadas); // ainda dentro do debounce
        var resultado = await gravador.DescarregarAsync();

        Assert.True(resultado.Sucesso);
        Assert.Equal(1, contados.Chamadas);
        Assert.Equal(60, (await Posicoes.ObterAsync(livro.Id, CancellationToken.None))!.Pagina.Valor);
    }

    private sealed class GravacoesContadas : ISalvarPosicao
    {
        private readonly ISalvarPosicao _interna;
        private int _chamadas;

        public GravacoesContadas(ISalvarPosicao interna) => _interna = interna;

        public int Chamadas => Volatile.Read(ref _chamadas);

        public Task<Resultado> ExecutarAsync(LivroId livro, PontoDeLeitura ponto, CancellationToken ct)
        {
            Interlocked.Increment(ref _chamadas);
            return _interna.ExecutarAsync(livro, ponto, ct);
        }
    }

    /// <summary>Relogio que so anda quando o teste manda; os temporizadores nunca disparam sozinhos.</summary>
    private sealed class ReloginhoDeTeste : TimeProvider
    {
        // Sempre à frente do relógio real: o livro é semeado com o relógio real (imported_at) e a regra
        // last_read_at >= imported_at embutiria o relógio real se a data fosse fixa e já tivesse passado.
        public DateTimeOffset Agora { get; private set; } = new DateTimeOffset(DateTime.UtcNow.Date.AddDays(30).AddHours(15).AddMinutes(12), TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Agora;

        public void Avancar(TimeSpan tempo) => Agora += tempo;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => new TemporizadorParado();

        private sealed class TemporizadorParado : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
