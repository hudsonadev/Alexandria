using System.Diagnostics;
using Alexandria.Application.Capas;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Tests.Extracao;
using Alexandria.Infrastructure.Tests.Fixtures;

namespace Alexandria.Infrastructure.Tests.Capas;

/// <summary>O comando <c>capa</c> do Extractor REAL (PDFium em processo separado) com PDFs sinteticos, mais a Sonda para o que o PDFium nao produz (prazo, erro fixo).</summary>
public sealed class ExtratorDeCapaRealTests : IDisposable
{
    private readonly RaizTemporaria _raiz = new();
    private readonly string _pastaDasCapas;
    private readonly ExtratorEmProcessoSeparado _cliente;

    public ExtratorDeCapaRealTests()
    {
        Directory.CreateDirectory(_raiz.Caminho);
        _pastaDasCapas = Path.Combine(_raiz.Caminho, "temp");
        _cliente = new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(ExecutaveisDeTeste.Extractor) { TempoLimite = TimeSpan.FromSeconds(60), PastaDasCapas = _pastaDasCapas });
    }

    public void Dispose() => _raiz.Dispose();

    private string Gravar(string nome, byte[] bytes)
    {
        var caminho = Path.Combine(_raiz.Caminho, nome);
        File.WriteAllBytes(caminho, bytes);
        return caminho;
    }

    private string Fixture(string nome) => Gravar(nome, PdfsSinteticos.Obter(nome).Bytes);

    private void AssertSemSobras() =>
        Assert.Empty(Directory.Exists(_pastaDasCapas) ? Directory.GetFileSystemEntries(_pastaDasCapas) : []);

    [Fact]
    public async Task Pagina_A4_vira_bitmap_237_por_336_com_tinta_e_sem_sobra_em_disco()
    {
        var pdf = Fixture("texto-simples.pdf");

        var r = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(237, r.Valor.Largura); // 595/842 x 336 = 237,4
        Assert.Equal(336, r.Valor.Altura);
        Assert.Equal(4 * 237 * 336, r.Valor.PixelsBgra.Length);
        Assert.True(r.Valor.PixelsNaoBrancos > 0);
        Assert.False(r.Valor.EmBranco);
        AssertSemSobras();
    }

    [Fact]
    public async Task O_fundo_e_branco_e_opaco_e_a_contagem_do_extrator_confere_com_os_pixels()
    {
        var pdf = Gravar("vazia.pdf", PdfMinimo.Montar([PaginaPdf.Vazia()]));

        var r = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(0, r.Valor.PixelsNaoBrancos);
        Assert.True(r.Valor.EmBranco);
        var p = r.Valor.PixelsBgra;
        for (var i = 0; i < p.Length; i += 4)
        {
            Assert.True(p[i] == 255 && p[i + 1] == 255 && p[i + 2] == 255, $"pixel {i / 4} nao e branco");
        }

        AssertSemSobras();
    }

    [Fact]
    public async Task Contagem_de_pixels_nao_brancos_bate_com_o_bitmap_inteiro()
    {
        var pdf = Fixture("texto-simples.pdf");

        var r = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        var contados = 0L;
        for (var i = 0; i < r.Valor.PixelsBgra.Length; i += 4)
        {
            if (r.Valor.PixelsBgra[i] != 255 || r.Valor.PixelsBgra[i + 1] != 255 || r.Valor.PixelsBgra[i + 2] != 255)
            {
                contados++;
            }
        }

        Assert.Equal(contados, r.Valor.PixelsNaoBrancos);
    }

    [Fact]
    public async Task Pagina_com_imagem_branca_de_scanner_renderiza_e_conta_como_em_branco()
    {
        var pdf = Gravar("scan.pdf", PdfMinimo.Montar([new PaginaPdf([], ComImagem: true)]));

        var r = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(0, r.Valor.PixelsNaoBrancos); // a imagem da fixture e 1x1 branca: renderiza, so nao tem tinta (a pagina em branco e mostrada assim mesmo)
    }

    [Theory]
    [InlineData(1, 237)] // A4 retrato
    [InlineData(2, 260)] // Letter retrato: 612/792 x 336 = 259,6
    [InlineData(3, 237)] // A5 (420x595)
    [InlineData(4, 475)] // paisagem 842x595: 842/595 x 336
    [InlineData(5, 475)] // /Rotate 90: a rotacao vale na razao (CAPA-DO-LIVRO 2.1)
    [InlineData(6, 475)] // /Rotate 270
    public async Task A_largura_segue_a_razao_da_pagina_ja_com_a_rotacao(int pagina, int larguraEsperada)
    {
        var pdf = Fixture("texto-variado.pdf");

        var r = await _cliente.RenderizarAsync(pdf, pagina, 336, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(larguraEsperada, r.Valor.Largura);
        Assert.Equal(336, r.Valor.Altura);
    }

    [Theory]
    [InlineData(16)]
    [InlineData(336)]
    [InlineData(504)]
    public async Task A_altura_pedida_e_a_entregue(int altura)
    {
        var pdf = Fixture("texto-simples.pdf");

        var r = await _cliente.RenderizarAsync(pdf, 1, altura, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        Assert.Equal(altura, r.Valor.Altura);
    }

    [Fact]
    public async Task Pagina_escolhida_e_a_desenhada_a_ultima_existe_e_a_seguinte_nao()
    {
        var pdf = Fixture("quarenta-paginas.pdf");

        var ultima = await _cliente.RenderizarAsync(pdf, 40, 336, CancellationToken.None);
        var alem = await _cliente.RenderizarAsync(pdf, 41, 336, CancellationToken.None);

        Assert.True(ultima.Sucesso, ultima.Sucesso ? "" : ultima.Erro.Mensagem);
        Assert.Equal(CodigosDeErro.Capa.PaginaInexistente, alem.Erro.Codigo);
        AssertSemSobras();
    }

    [Fact]
    public async Task Paginas_diferentes_dao_imagens_diferentes()
    {
        var pdf = Fixture("quarenta-paginas.pdf");

        var a = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);
        var b = await _cliente.RenderizarAsync(pdf, 2, 336, CancellationToken.None);

        Assert.NotEqual(a.Valor.PixelsBgra, b.Valor.PixelsBgra);
    }

    [Fact]
    public async Task PDF_protegido_para_abrir_diz_que_precisa_de_senha()
    {
        var pdf = Fixture("protegido-abrir.pdf");

        var r = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Capa.PdfProtegido, r.Erro.Codigo);
        AssertSemSobras();
    }

    [Fact]
    public async Task PDF_com_senha_so_de_dono_abre_sem_senha()
    {
        var pdf = Fixture("protegido-dono.pdf");

        var r = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
    }

    [Fact]
    public async Task Arquivo_que_nao_e_PDF_e_arquivo_vazio_tem_erro_proprio()
    {
        var naoPdf = await _cliente.RenderizarAsync(Fixture("nao-e-pdf.pdf"), 1, 336, CancellationToken.None);
        var vazio = await _cliente.RenderizarAsync(Fixture("vazio.pdf"), 1, 336, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Capa.PdfInvalido, naoPdf.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Capa.PdfVazio, vazio.Erro.Codigo);
        AssertSemSobras();
    }

    [Theory]
    [InlineData("truncado.pdf")]
    [InlineData("truncado-fim.pdf")]
    [InlineData("bytes-corrompidos.pdf")]
    public async Task PDF_danificado_nunca_derruba_nem_deixa_sobra_e_o_erro_e_do_catalogo(string nome)
    {
        var r = await _cliente.RenderizarAsync(Fixture(nome), 1, 336, CancellationToken.None);

        if (r.Falhou)
        {
            Assert.Contains(r.Erro.Codigo, new[] { CodigosDeErro.Capa.PdfInvalido, CodigosDeErro.Capa.RenderFalhou, CodigosDeErro.Capa.PaginaInexistente });
        }

        AssertSemSobras();
    }

    [Fact]
    public async Task Arquivo_que_nao_existe_falha_sem_lancar()
    {
        var r = await _cliente.RenderizarAsync(Path.Combine(_raiz.Caminho, "fantasma.pdf"), 1, 336, CancellationToken.None);

        Assert.True(r.Falhou);
        AssertSemSobras();
    }

    [Fact]
    public async Task O_PDF_original_nunca_e_alterado_pela_renderizacao()
    {
        var pdf = Fixture("texto-simples.pdf");
        var antes = File.ReadAllBytes(pdf);
        var horaAntes = File.GetLastWriteTimeUtc(pdf);

        await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        Assert.Equal(antes, File.ReadAllBytes(pdf));
        Assert.Equal(horaAntes, File.GetLastWriteTimeUtc(pdf));
    }

    [Fact]
    public async Task Duas_chamadas_ao_mesmo_tempo_nao_se_atropelam()
    {
        var pdf = Fixture("quarenta-paginas.pdf");

        var todas = await Task.WhenAll(Enumerable.Range(1, 6).Select(p => _cliente.RenderizarAsync(pdf, p, 336, CancellationToken.None)));

        Assert.All(todas, r => Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem));
        AssertSemSobras();
    }

    [Fact]
    public async Task Cancelar_antes_de_comecar_lanca_e_nao_deixa_processo_nem_arquivo()
    {
        var pdf = Fixture("texto-simples.pdf");
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _cliente.RenderizarAsync(pdf, 1, 336, cancelado.Token));

        AssertSemSobras();
    }

    [Theory]
    [InlineData(0, 336)]
    [InlineData(-1, 336)]
    [InlineData(1, 15)]
    [InlineData(1, 1025)]
    public async Task Parametros_fora_da_faixa_sao_recusados_antes_de_chamar_o_extrator(int pagina, int altura)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _cliente.RenderizarAsync("x.pdf", pagina, altura, CancellationToken.None));
    }

    // ---------------------------------------------------------------- a Sonda: o que o PDFium nao produz

    [Fact]
    public async Task Extrator_que_nao_responde_e_encerrado_no_prazo_e_vira_tempo_esgotado()
    {
        var cliente = ExecutaveisDeTeste.ClienteFalso(TimeSpan.FromSeconds(1), argumentos: "--falso-dormir");
        var cronometro = Stopwatch.StartNew();

        var r = await cliente.RenderizarAsync(Fixture("texto-simples.pdf"), 1, 336, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Extracao.ExtratorTempoEsgotado, r.Erro.Codigo);
        Assert.True(cronometro.Elapsed < TimeSpan.FromSeconds(20), $"demorou {cronometro.Elapsed}");
    }

    [Theory]
    [InlineData("pagina_inexistente", "capa_pagina_inexistente")]
    [InlineData("pdf_protegido", "capa_pdf_protegido")]
    [InlineData("pdf_invalido", "capa_pdf_invalido")]
    [InlineData("pdf_vazio", "capa_pdf_vazio")]
    [InlineData("render_falhou", "capa_render_falhou")]
    public async Task Erros_fixos_do_extrator_viram_codigos_da_capa(string codigoNoFio, string esperado)
    {
        var cliente = ExecutaveisDeTeste.ClienteFalso(null, null, "--falso-erro", codigoNoFio);

        var r = await cliente.RenderizarAsync(Fixture("texto-simples.pdf"), 1, 336, CancellationToken.None);

        Assert.Equal(esperado, r.Erro.Codigo.ToString());
    }

    [Fact]
    public async Task Resposta_sem_o_bitmap_prometido_e_recusada_como_falha_e_nao_como_capa()
    {
        var cliente = ExecutaveisDeTeste.ClienteFalso(null, null, "--falso-ok");

        var r = await cliente.RenderizarAsync(Fixture("texto-simples.pdf"), 1, 336, CancellationToken.None);

        Assert.True(r.Falhou);
    }

    [Fact]
    public async Task Os_comandos_antigos_do_protocolo_continuam_respondendo_no_mesmo_extrator()
    {
        var pdf = Fixture("texto-simples.pdf");

        var inspecao = await _cliente.InspecionarAsync(pdf, CancellationToken.None);
        var capa = await _cliente.RenderizarAsync(pdf, 1, 336, CancellationToken.None);

        Assert.True(inspecao.Sucesso, inspecao.Sucesso ? "" : inspecao.Erro.Mensagem);
        Assert.Equal(1, inspecao.Valor.TotalPaginas);
        Assert.True(capa.Sucesso);
    }
}
