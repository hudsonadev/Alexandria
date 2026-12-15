using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Host virtual dos livros: token, Range, CORS, metodos e vazamento de caminho (sem WebView2).</summary>
public sealed class ServidorDeLivrosVirtuaisTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", "servidor-" + Guid.NewGuid().ToString("N"));
    private readonly ServidorDeLivrosVirtuais _servidor = new();

    public ServidorDeLivrosVirtuaisTests() => Directory.CreateDirectory(_pasta);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_pasta, recursive: true);
        }
        catch (IOException)
        {
            // limpeza de melhor esforco
        }
    }

    private (string Url, byte[] Bytes) Publicar(int tamanho = 1000, string nome = "livro secreto.pdf")
    {
        var bytes = new byte[tamanho];
        for (var i = 0; i < tamanho; i++)
        {
            bytes[i] = (byte)(i % 251);
        }

        var caminho = Path.Combine(_pasta, nome);
        File.WriteAllBytes(caminho, bytes);
        var r = _servidor.Publicar(caminho);
        Assert.True(r.Sucesso);
        return (r.Valor, bytes);
    }

    private static RequisicaoDeLivro Pedido(string url, string metodo = "GET", string? range = null, string? origem = HostsDoViewer.OrigemDoViewer) =>
        new(metodo, new Uri(url).AbsolutePath, origem, range);

    private static byte[] Corpo(RespostaDeLivro r)
    {
        using var ms = new MemoryStream();
        r.Corpo?.CopyTo(ms);
        return ms.ToArray();
    }

    [Fact]
    public void Url_publicada_tem_token_aleatorio_e_nao_contem_caminho_nem_nome()
    {
        var (url, _) = Publicar(nome: "livro secreto.pdf");
        var (url2, _) = Publicar(nome: "outro.pdf");

        Assert.Matches("^https://livros\\.alexandria\\.local/[0-9a-f]{32}\\.pdf$", url);
        Assert.NotEqual(url, url2);
        Assert.DoesNotContain("secreto", url, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath(), url, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(HostsDoViewer.UrlDeLivro(), url);
    }

    [Fact]
    public void Faixa_inicial_devolve_206_com_os_cabecalhos_que_o_PDFjs_precisa()
    {
        var (url, bytes) = Publicar(1000);

        var r = _servidor.Responder(Pedido(url, range: "bytes=0-99"));

        Assert.Equal(206, r.Status);
        Assert.Equal("bytes 0-99/1000", r.Cabecalho("Content-Range"));
        Assert.Equal("100", r.Cabecalho("Content-Length"));
        Assert.Equal("bytes", r.Cabecalho("Accept-Ranges"));
        Assert.Equal("application/pdf", r.Cabecalho("Content-Type"));
        Assert.Equal(HostsDoViewer.OrigemDoViewer, r.Cabecalho("Access-Control-Allow-Origin"));
        Assert.Contains("Content-Range", r.Cabecalho("Access-Control-Expose-Headers"));
        Assert.Equal("nosniff", r.Cabecalho("X-Content-Type-Options"));
        Assert.Equal("no-store", r.Cabecalho("Cache-Control"));
        Assert.Equal(bytes[..100], Corpo(r));
    }

    [Theory]
    [InlineData("bytes=10-19", 10, 19)]
    [InlineData("bytes=990-", 990, 999)]
    [InlineData("bytes=-10", 990, 999)]
    [InlineData("bytes=-5000", 0, 999)]
    [InlineData("bytes=995-5000", 995, 999)]
    [InlineData("BYTES=0-0", 0, 0)]
    [InlineData("bytes= 5 - 6 ", 5, 6)]
    public void Faixas_validas_sao_atendidas(string cabecalho, int inicio, int fim)
    {
        var (url, bytes) = Publicar(1000);

        var r = _servidor.Responder(Pedido(url, range: cabecalho));

        Assert.Equal(206, r.Status);
        Assert.Equal($"bytes {inicio}-{fim}/1000", r.Cabecalho("Content-Range"));
        Assert.Equal(bytes[inicio..(fim + 1)], Corpo(r));
    }

    [Theory]
    [InlineData("bytes=1000-")]
    [InlineData("bytes=1000-1001")]
    [InlineData("bytes=5-4")]
    [InlineData("bytes=-0")]
    [InlineData("bytes=0-1,5-6")]
    [InlineData("bytes=abc")]
    [InlineData("bytes=a-b")]
    [InlineData("bytes=-")]
    [InlineData("bytes=--5")]
    [InlineData("bytes=0--5")]
    [InlineData("items=0-5")]
    [InlineData("bytes=99999999999999999999-")]
    [InlineData("")]
    public void Faixa_invalida_ou_inatingivel_devolve_416_sem_corpo(string cabecalho)
    {
        var (url, _) = Publicar(1000);

        var r = _servidor.Responder(Pedido(url, range: cabecalho));

        Assert.Equal(416, r.Status);
        Assert.Equal("bytes */1000", r.Cabecalho("Content-Range"));
        Assert.Null(r.Corpo);
    }

    [Fact]
    public void Sem_Range_arquivo_pequeno_vai_inteiro_com_200_e_Content_Length()
    {
        var (url, bytes) = Publicar(1000);

        var r = _servidor.Responder(Pedido(url));

        Assert.Equal(200, r.Status);
        Assert.Equal("1000", r.Cabecalho("Content-Length"));
        Assert.Equal("bytes", r.Cabecalho("Accept-Ranges"));
        Assert.Equal(bytes, Corpo(r));
    }

    [Fact]
    public void HEAD_devolve_os_cabecalhos_do_GET_sem_corpo()
    {
        var (url, _) = Publicar(1000);

        var r = _servidor.Responder(Pedido(url, "HEAD", "bytes=0-9"));

        Assert.Equal(206, r.Status);
        Assert.Equal("10", r.Cabecalho("Content-Length"));
        Assert.Null(r.Corpo);
    }

    [Fact]
    public void Faixa_maior_que_o_teto_e_encurtada_e_o_Content_Range_diz_a_verdade()
    {
        var (url, _) = Publicar(ServidorDeLivrosVirtuais.MaximoDeBytesPorResposta + 1000);

        var r = _servidor.Responder(Pedido(url, range: "bytes=0-"));

        Assert.Equal(206, r.Status);
        Assert.Equal($"bytes 0-{ServidorDeLivrosVirtuais.MaximoDeBytesPorResposta - 1}/{ServidorDeLivrosVirtuais.MaximoDeBytesPorResposta + 1000}", r.Cabecalho("Content-Range"));
        Assert.Equal(ServidorDeLivrosVirtuais.MaximoDeBytesPorResposta, Corpo(r).Length);

        var inteiro = _servidor.Responder(Pedido(url));
        Assert.Equal(416, inteiro.Status);
    }

    [Fact]
    public void Preflight_OPTIONS_so_para_a_origem_do_viewer()
    {
        var (url, _) = Publicar();

        var ok = _servidor.Responder(Pedido(url, "OPTIONS"));
        Assert.Equal(204, ok.Status);
        Assert.Equal("Range", ok.Cabecalho("Access-Control-Allow-Headers"));
        Assert.Equal(HostsDoViewer.OrigemDoViewer, ok.Cabecalho("Access-Control-Allow-Origin"));

        Assert.Equal(403, _servidor.Responder(Pedido(url, "OPTIONS", origem: "https://exemplo.com")).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://exemplo.com")]
    [InlineData("https://viewer.alexandria.local.exemplo.com")]
    [InlineData("http://viewer.alexandria.local")]
    [InlineData("null")]
    public void Origem_diferente_da_do_viewer_recebe_403_e_nenhum_byte(string? origem)
    {
        var (url, _) = Publicar();

        var r = _servidor.Responder(Pedido(url, range: "bytes=0-9", origem: origem));

        Assert.Equal(403, r.Status);
        Assert.Null(r.Corpo);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    [InlineData("PATCH")]
    public void Metodos_de_escrita_sao_recusados(string metodo)
    {
        var (url, _) = Publicar();

        Assert.Equal(405, _servidor.Responder(Pedido(url, metodo)).Status);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/livro.pdf")]
    [InlineData("/00000000000000000000000000000000.pdf")]
    [InlineData("/../../Windows/win.ini")]
    [InlineData("/..%2f..%2fWindows%2fwin.ini")]
    [InlineData("/0123456789ABCDEF0123456789ABCDEF.pdf")]
    [InlineData("/0123456789abcdef0123456789abcdef.pdf/extra")]
    [InlineData("/0123456789abcdef0123456789abcdef")]
    [InlineData("")]
    public void Caminho_desconhecido_ou_malformado_e_404(string caminho)
    {
        Publicar();

        var r = _servidor.Responder(new RequisicaoDeLivro("GET", caminho, HostsDoViewer.OrigemDoViewer, "bytes=0-9"));

        Assert.Equal(404, r.Status);
        Assert.Null(r.Corpo);
    }

    [Fact]
    public void Revogar_encerra_o_acesso_e_e_idempotente()
    {
        var (url, _) = Publicar();
        Assert.Equal(1, _servidor.PublicacoesAtivas);

        _servidor.Revogar(url);
        _servidor.Revogar(url);
        _servidor.Revogar("https://exemplo.com/x.pdf");
        _servidor.Revogar(null);

        Assert.Equal(0, _servidor.PublicacoesAtivas);
        Assert.Equal(404, _servidor.Responder(Pedido(url, range: "bytes=0-9")).Status);
    }

    [Fact]
    public void Arquivo_que_sumiu_depois_de_publicado_e_404_sem_expor_o_caminho()
    {
        var (url, _) = Publicar(nome: "vai-sumir.pdf");
        File.Delete(Path.Combine(_pasta, "vai-sumir.pdf"));

        var r = _servidor.Responder(Pedido(url, range: "bytes=0-9"));

        Assert.Equal(404, r.Status);
        Assert.DoesNotContain(r.Cabecalhos, c => c.Value.Contains("vai-sumir", StringComparison.OrdinalIgnoreCase) || c.Value.Contains(_pasta, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Arquivo_aberto_por_outro_leitor_ou_enviado_a_lixeira_nao_trava_a_leitura()
    {
        var (url, bytes) = Publicar(500, "compartilhado.pdf");
        using var outroLeitor = new FileStream(Path.Combine(_pasta, "compartilhado.pdf"), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

        var r = _servidor.Responder(Pedido(url, range: "bytes=0-9"));

        Assert.Equal(206, r.Status);
        Assert.Equal(bytes[..10], Corpo(r));
    }

    [Fact]
    public void Publicar_recusa_caminho_relativo_e_arquivo_inexistente()
    {
        var relativo = _servidor.Publicar("livros\\a.pdf");
        var inexistente = _servidor.Publicar(Path.Combine(_pasta, "nao-existe.pdf"));

        Assert.True(relativo.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.CaminhoInvalido, relativo.Erro.Codigo);
        Assert.True(inexistente.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, inexistente.Erro.Codigo);
        Assert.DoesNotContain(_pasta, inexistente.Erro.Mensagem, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public void Arquivo_vazio_responde_200_sem_corpo_e_faixa_e_416()
    {
        var (url, _) = Publicar(0, "vazio.pdf");

        var inteiro = _servidor.Responder(Pedido(url));
        var faixa = _servidor.Responder(Pedido(url, range: "bytes=0-9"));

        Assert.Equal(200, inteiro.Status);
        Assert.Equal("0", inteiro.Cabecalho("Content-Length"));
        Assert.Null(inteiro.Corpo);
        Assert.Equal(416, faixa.Status);
    }

    [Fact]
    public void RevogarTudo_limpa_todas_as_publicacoes()
    {
        Publicar();
        Publicar(nome: "b.pdf");

        _servidor.RevogarTudo();

        Assert.Equal(0, _servidor.PublicacoesAtivas);
    }

    [Fact]
    public void Leitura_da_faixa_nao_altera_o_arquivo()
    {
        var (url, bytes) = Publicar(5000, "intacto.pdf");
        var antes = File.GetLastWriteTimeUtc(Path.Combine(_pasta, "intacto.pdf"));

        _ = Corpo(_servidor.Responder(Pedido(url, range: "bytes=100-4000")));

        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_pasta, "intacto.pdf")));
        Assert.Equal(antes, File.GetLastWriteTimeUtc(Path.Combine(_pasta, "intacto.pdf")));
    }
}
