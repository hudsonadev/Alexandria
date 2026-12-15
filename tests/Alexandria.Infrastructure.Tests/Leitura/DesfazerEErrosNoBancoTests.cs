using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Leitura;

/// <summary>E3-5 no SQLite real (raiz temporaria): desfazer a exclusao de marcador e a remocao de livro cujo PDF sumiu.</summary>
public sealed class DesfazerEErrosNoBancoTests : IDisposable
{
    private readonly AmbienteDeImportacao _amb = new();

    public void Dispose() => _amb.Dispose();

    private AlternarMarcador Alternar() => new(_amb.Escrita, TimeProvider.System, NullLogger<AlternarMarcador>.Instance);

    private ExcluirMarcador Excluir() => new(_amb.Escrita, NullLogger<ExcluirMarcador>.Instance);

    private ReinserirMarcador Reinserir() => new(_amb.Escrita, NullLogger<ReinserirMarcador>.Instance);

    private string Pdf(Livro livro) => _amb.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor;

    [Fact]
    public async Task Excluir_e_desfazer_devolve_o_mesmo_id_pagina_e_data_sem_duplicar()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var criado = (await Alternar().ExecutarAsync(livro.Id, new NumeroPagina(62), CancellationToken.None)).Valor.Marcas.Marcadores.Single();
        await Excluir().ExecutarAsync(livro.Id, criado.Id, CancellationToken.None);
        Assert.Equal(0, _amb.Linhas("bookmark", livro));

        var r1 = await Reinserir().ExecutarAsync(livro.Id, criado.Id, criado.Pagina, criado.CriadoEm, CancellationToken.None);
        var r2 = await Reinserir().ExecutarAsync(livro.Id, criado.Id, criado.Pagina, criado.CriadoEm, CancellationToken.None);

        Assert.True(r1.Sucesso);
        Assert.True(r2.Sucesso);
        Assert.Equal(1, _amb.Linhas("bookmark", livro));
        var lido = r2.Valor.Marcadores.Single();
        Assert.Equal(criado.Id, lido.Id);
        Assert.Equal(62, lido.Pagina.Valor);
        Assert.Equal(criado.CriadoEm, lido.CriadoEm);
        Assert.Equal(1, r2.Valor.Contagens.Marcadores);
    }

    [Fact]
    public async Task Desfazer_depois_de_marcar_a_mesma_pagina_de_novo_nao_duplica_a_pagina()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var criado = (await Alternar().ExecutarAsync(livro.Id, new NumeroPagina(5), CancellationToken.None)).Valor.Marcas.Marcadores.Single();
        await Excluir().ExecutarAsync(livro.Id, criado.Id, CancellationToken.None);
        await Alternar().ExecutarAsync(livro.Id, new NumeroPagina(5), CancellationToken.None); // Ctrl+D na mesma pagina

        var r = await Reinserir().ExecutarAsync(livro.Id, criado.Id, criado.Pagina, criado.CriadoEm, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(1, _amb.Linhas("bookmark", livro)); // a unicidade (livro, pagina) vale: nada foi duplicado nem derrubou o desfazer
    }

    [Fact]
    public async Task Reinserir_marcador_alem_do_fim_do_livro_e_aceito()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");

        var r = await Reinserir().ExecutarAsync(livro.Id, Guid.CreateVersion7(), new NumeroPagina(9000), DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(1, _amb.Linhas("bookmark", livro));
    }

    [Fact]
    public async Task Reinserir_em_livro_removido_devolve_livro_nao_encontrado()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        await _amb.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        var r = await Reinserir().ExecutarAsync(livro.Id, Guid.CreateVersion7(), new NumeroPagina(3), DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
    }

    [Fact]
    public async Task A_previa_diz_se_o_pdf_esta_na_pasta_e_remover_sem_o_pdf_diz_que_ja_nao_estava()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        _amb.SemearDependentes(livro);
        Assert.True((await _amb.Previsao().ExecutarAsync(livro.Id, CancellationToken.None)).Valor.PdfPresente);

        File.Delete(Pdf(livro)); // apagado por fora (A-01)

        var previa = await _amb.Previsao().ExecutarAsync(livro.Id, CancellationToken.None);
        Assert.False(previa.Valor.PdfPresente);
        Assert.True(previa.Valor.Contagem.Marcadores > 0);

        var r = await _amb.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);
        Assert.True(r.Sucesso);
        Assert.Equal(DestinoDoPdf.JaNaoEstavaNaPasta, r.Valor.Pdf);
        Assert.Equal(0, _amb.Linhas("book", livro));
    }
}
