using System.Text;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

/// <summary>Passo 1 do fluxo 4.1 e o caminho do staging para o extrator (E2-3).</summary>
public sealed class ValidarOrigemPdfTests : IDisposable
{
    private readonly AmbienteDeArmazenamento _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    private static byte[] Pdf(string resto = "1.7\n%conteudo") => Encoding.ASCII.GetBytes("%PDF-" + resto);

    [Fact]
    public async Task Aceita_pdf_com_assinatura_no_inicio()
    {
        var origem = _ambiente.CriarOrigem("ok.pdf", Pdf());

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.True(resultado.Sucesso);
        Assert.Empty(_ambiente.ArquivosDeStaging()); // validar nao copia nada
    }

    [Theory]
    [InlineData("MAIUSCULA.PDF")]
    [InlineData("Misto.PdF")]
    public async Task Extensao_pdf_vale_em_qualquer_caixa(string nome)
    {
        var origem = _ambiente.CriarOrigem(nome, Pdf());

        Assert.True((await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Aceita_lixo_antes_da_assinatura_ate_1024_bytes()
    {
        var bytes = new byte[1019].Concat(Pdf()).ToArray(); // "%PDF-" termina no byte 1024
        var origem = _ambiente.CriarOrigem("lixo-antes.pdf", bytes);

        Assert.True((await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Recusa_assinatura_alem_dos_1024_primeiros_bytes()
    {
        var bytes = new byte[1020].Concat(Pdf()).ToArray(); // "%PDF-" comeca no byte 1021 e termina no 1025
        var origem = _ambiente.CriarOrigem("tarde-demais.pdf", bytes);

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Importacao.NaoEPdf, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Recusa_texto_com_extensao_pdf()
    {
        var origem = _ambiente.CriarOrigem("fake.pdf", Encoding.ASCII.GetBytes("isto nao e um pdf"));

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Importacao.NaoEPdf, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Recusa_arquivo_vazio()
    {
        var origem = _ambiente.CriarOrigem("vazio.pdf", []);

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Importacao.ArquivoVazio, resultado.Erro.Codigo);
    }

    [Theory]
    [InlineData("livro.txt")]
    [InlineData("livro.pdf.exe")]
    [InlineData("livro")]
    [InlineData("livro.pdfx")]
    public async Task Recusa_extensao_que_nao_e_pdf_mesmo_com_assinatura(string nome)
    {
        var origem = _ambiente.CriarOrigem(nome, Pdf());

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Importacao.ExtensaoInvalida, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Origem_inexistente_e_recusada_sem_caminho_na_mensagem()
    {
        var origem = Path.Combine(_ambiente.Origens, "nao-existe-segredo-777.pdf");

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemInexistente, resultado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, "segredo-777");
    }

    [Theory]
    [InlineData(@"\servidor\pasta\livro.pdf")]
    [InlineData(@"relativo\livro.pdf")]
    [InlineData("")]
    [InlineData(@"C:\pasta\*.pdf")]
    public async Task Origem_com_caminho_invalido_e_recusada(string origem)
    {
        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemInvalida, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Pasta_com_nome_de_pdf_e_recusada()
    {
        var pasta = Path.Combine(_ambiente.Origens, "pasta.pdf");
        Directory.CreateDirectory(pasta);

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(pasta, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemInvalida, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Arquivo_em_uso_exclusivo_e_recusado_como_em_uso()
    {
        var origem = _ambiente.CriarOrigem("preso.pdf", Pdf());
        using var preso = new FileStream(origem, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var resultado = await _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.OrigemEmUso, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Token_cancelado_lanca_cancelamento()
    {
        var origem = _ambiente.CriarOrigem("ok.pdf", Pdf());
        using var cancelamento = new CancellationTokenSource();
        await cancelamento.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _ambiente.Armazenamento.ValidarOrigemPdfAsync(origem, cancelamento.Token));
    }

    [Fact]
    public async Task Staging_valido_resolve_para_um_arquivo_existente_e_depois_de_descartar_falha()
    {
        var copia = await _ambiente.CopiarAsync("a.pdf", Pdf());

        var caminho = _ambiente.Armazenamento.ResolverCaminhoDoStaging(copia.Valor);

        Assert.True(caminho.Sucesso);
        Assert.True(File.Exists(caminho.Valor));
        Assert.StartsWith(_ambiente.Pastas.Temporaria, caminho.Valor, StringComparison.OrdinalIgnoreCase);

        await _ambiente.Armazenamento.DescartarStagingAsync(copia.Valor);

        var depois = _ambiente.Armazenamento.ResolverCaminhoDoStaging(copia.Valor);
        Assert.Equal(CodigosDeErro.Armazenamento.StagingInexistente, depois.Erro.Codigo);
    }

    [Fact]
    public void Staging_forjado_e_recusado()
    {
        var forjado = new ArquivoEmStaging(Guid.NewGuid(), new HashSha256(new string('a', 64)), 10);

        var resultado = _ambiente.Armazenamento.ResolverCaminhoDoStaging(forjado);

        Assert.Equal(CodigosDeErro.Armazenamento.StagingInexistente, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Staging_de_outro_armazenamento_e_recusado()
    {
        var copia = await _ambiente.CopiarAsync("a.pdf", Pdf());
        using var outro = new AmbienteDeArmazenamento();

        var resultado = outro.Armazenamento.ResolverCaminhoDoStaging(copia.Valor);

        Assert.True(resultado.Falhou);
    }
}
