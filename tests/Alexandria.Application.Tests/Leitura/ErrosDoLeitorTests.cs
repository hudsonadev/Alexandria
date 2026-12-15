using Alexandria.Application.Armazenamento;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using static Alexandria.Application.Tests.Leitura.PontosDeTeste;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>E3-5 (LEITOR-ERROS): identificar o livro para a tela de erro, reinserir marcador (desfazer), previa de remocao sem PDF e UltimoGravado.</summary>
public sealed class ErrosDoLeitorTests
{
    private readonly Trilha _trilha = new();
    private readonly BancoFalso _banco;
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly PosicoesFalsas _posicoes = new();
    private readonly MarcadoresFalsos _marcadores = new();

    public ErrosDoLeitorTests()
    {
        _banco = new BancoFalso(_trilha);
        _armazenamento = new ArmazenamentoFalso(_trilha);
    }

    private Livro Semear(bool comPdf = true)
    {
        var livro = LivrosDeTeste.Novo();
        _banco.Livros.Add(livro);
        if (comPdf)
        {
            _armazenamento.Biblioteca[livro.ArquivoRelativo] = [1];
        }

        return livro;
    }

    private ReinserirMarcador Reinserir() =>
        new(new FabricaComPosicoes(_banco, _posicoes, _marcadores), NullLogger<ReinserirMarcador>.Instance);

    [Fact]
    public async Task Identificar_devolve_titulo_autor_nome_do_pdf_e_a_pagina_gravada()
    {
        var livro = Semear(comPdf: false);
        _posicoes.Gravadas[livro.Id] = new PosicaoLeitura(livro.Id, new NumeroPagina(41), 0.5, ModoZoom.Ajustar, DateTimeOffset.UnixEpoch);

        var r = await new IdentificarLivro(_banco, _posicoes, NullLogger<IdentificarLivro>.Instance).ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(livro.Titulo, r.Valor.Titulo);
        Assert.Equal(livro.ArquivoRelativo, r.Valor.CaminhoRelativo);
        Assert.Equal(41, r.Valor.PaginaGravada);
    }

    [Fact]
    public async Task Identificar_livro_inexistente_devolve_livro_nao_encontrado()
    {
        var r = await new IdentificarLivro(_banco, _posicoes, NullLogger<IdentificarLivro>.Instance)
            .ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
    }

    [Fact]
    public async Task Reinserir_devolve_o_marcador_com_o_mesmo_id_e_pagina_inclusive_alem_do_fim_do_livro()
    {
        var livro = Semear();
        var id = Guid.CreateVersion7();

        var r = await Reinserir().ExecutarAsync(livro.Id, id, new NumeroPagina(900), DateTimeOffset.UnixEpoch, CancellationToken.None);

        Assert.True(r.Sucesso);
        var m = Assert.Single(r.Valor.Marcadores);
        Assert.Equal(id, m.Id);
        Assert.Equal(900, m.Pagina.Valor);
    }

    [Fact]
    public async Task Reinserir_duas_vezes_nao_duplica()
    {
        var livro = Semear();
        var id = Guid.CreateVersion7();

        await Reinserir().ExecutarAsync(livro.Id, id, new NumeroPagina(3), DateTimeOffset.UnixEpoch, CancellationToken.None);
        var r = await Reinserir().ExecutarAsync(livro.Id, id, new NumeroPagina(3), DateTimeOffset.UnixEpoch, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Single(r.Valor.Marcadores);
    }

    [Fact]
    public async Task Reinserir_com_falha_do_banco_devolve_falha_ao_gravar_e_nao_grava()
    {
        var livro = Semear();
        _marcadores.FalharAoGravar = true;

        var r = await Reinserir().ExecutarAsync(livro.Id, Guid.CreateVersion7(), new NumeroPagina(3), DateTimeOffset.UnixEpoch, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Empty(_marcadores.Gravados);
    }

    [Fact]
    public async Task Reinserir_em_livro_que_saiu_devolve_livro_nao_encontrado()
    {
        var r = await Reinserir().ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), Guid.CreateVersion7(), new NumeroPagina(3), DateTimeOffset.UnixEpoch, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
    }

    [Fact]
    public async Task UltimoGravado_so_muda_depois_que_o_banco_confirmou()
    {
        var relogio = new RelogioManual();
        var salvar = new SalvarFalso();
        await using var gravador = new GravadorDePosicao(salvar, LivroId.Novo(DateTimeOffset.UnixEpoch), relogio, new LogEmLista<GravadorDePosicao>());

        Assert.Null(gravador.UltimoGravado);
        gravador.Registrar(Ponto(12));
        Assert.Null(gravador.UltimoGravado); // registrado, ainda nao gravado

        relogio.Avancar(TimeSpan.FromMilliseconds(800));
        await EsperarAsync(() => gravador.UltimoGravado.HasValue, "nao gravou");
        Assert.Equal(12, gravador.UltimoGravado!.Value.Pagina.Valor);
    }
}
