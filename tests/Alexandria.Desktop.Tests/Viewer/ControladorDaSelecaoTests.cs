using System.Text.Json;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Host do viewer (ponte falsa) para a selecao do E4-1: evento tipado, so com documento aberto, e o comando limparSelecao.</summary>
public sealed class ControladorDaSelecaoTests : IDisposable
{
    private const string Selecao =
        "{\"v\":1,\"tipo\":\"selecaoMudou\",\"dados\":{\"temSelecao\":true,\"paginas\":[{\"pagina\":3,\"retangulos\":[[0.1,0.2,0.5,0.25]],\"citacao\":\"SEGREDO do livro\"}],\"incompleta\":false}}";

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", "ctrl-sel-" + Guid.NewGuid().ToString("N"));
    private readonly PonteFalsa _ponte = new();
    private readonly ArmazenamentoFalsoDoLeitor _armazenamento = new();
    private readonly ServidorDeLivrosVirtuais _servidor = new();
    private readonly LogCapturado<ControladorDoViewer> _log = new();
    private readonly ControladorDoViewer _controlador;

    public ControladorDaSelecaoTests()
    {
        Directory.CreateDirectory(_pasta);
        var arquivo = Path.Combine(_pasta, "livro.pdf");
        File.WriteAllBytes(arquivo, PdfsDeTeste.Simples());
        _armazenamento.Adicionar("livros/abc/livro.pdf", arquivo);
        _controlador = new ControladorDoViewer(_ponte, _armazenamento, _servidor, _log, new OpcoesDoControladorDoViewer
        {
            TempoParaFicarPronto = TimeSpan.FromMilliseconds(300),
            TempoParaAbrir = TimeSpan.FromMilliseconds(300),
            TempoParaFechar = TimeSpan.FromMilliseconds(300),
        });
        _ponte.AoEnviar = (_, raiz) =>
        {
            var tipo = raiz.GetProperty("tipo").GetString();
            var id = raiz.TryGetProperty("id", out var i) ? i.GetString() : null;
            if (tipo == "abrir")
            {
                _ponte.Receber(PonteFalsa.Aberto(id, 12));
            }
            else if (tipo == "fechar")
            {
                _ponte.Receber(PonteFalsa.Fechado(id));
            }
        };
    }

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

    private async Task AbertoAsync()
    {
        _ponte.AoIniciar = () =>
        {
            _ponte.Receber(PonteFalsa.Pronto());
            return Task.FromResult(Alexandria.Domain.Resultado.Ok());
        };
        Assert.True((await _controlador.IniciarAsync()).Sucesso);
        Assert.True((await _controlador.AbrirAsync(new PedidoDeAbertura("livros/abc/livro.pdf"))).Sucesso);
    }

    [Fact]
    public async Task Selecao_com_documento_aberto_vira_evento_tipado()
    {
        await AbertoAsync();
        var recebidas = new List<SelecaoDoLeitor>();
        _controlador.AoMudarSelecao += recebidas.Add;

        _ponte.Receber(Selecao);

        var s = Assert.Single(recebidas);
        Assert.True(s.PodeGravar);
        Assert.Equal(3, Assert.Single(s.Paginas).Pagina);
        Assert.Equal(0, _controlador.MensagensDescartadas);
    }

    [Fact]
    public async Task Selecao_fora_de_um_documento_aberto_e_ignorada_sem_contar_como_violacao()
    {
        _ponte.AoIniciar = () =>
        {
            _ponte.Receber(PonteFalsa.Pronto());
            return Task.FromResult(Alexandria.Domain.Resultado.Ok());
        };
        await _controlador.IniciarAsync();
        var chamadas = 0;
        _controlador.AoMudarSelecao += _ => chamadas++;

        _ponte.Receber(Selecao);

        Assert.Equal(0, chamadas);
        Assert.Equal(0, _controlador.MensagensDescartadas);
    }

    [Fact]
    public async Task Selecao_invalida_e_descartada_contada_e_nunca_vai_ao_log_com_a_citacao()
    {
        await AbertoAsync();
        var chamadas = 0;
        _controlador.AoMudarSelecao += _ => chamadas++;

        _ponte.Receber(Selecao.Replace("[0.1,0.2,0.5,0.25]", "[0.6,0.2,0.5,0.25]", StringComparison.Ordinal));

        Assert.Equal(0, chamadas);
        Assert.Equal(1, _controlador.MensagensDescartadas);
        Assert.DoesNotContain(_log.Mensagens, m => m.Contains("SEGREDO", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Limpar_selecao_envia_o_comando_so_com_documento_aberto()
    {
        _ponte.AoIniciar = () =>
        {
            _ponte.Receber(PonteFalsa.Pronto());
            return Task.FromResult(Alexandria.Domain.Resultado.Ok());
        };
        await _controlador.IniciarAsync();
        var antes = await _controlador.LimparSelecaoAsync();
        Assert.True(antes.Falhou);
        Assert.Equal(CodigosDeErro.Leitor.ViewerIndisponivel, antes.Erro.Codigo);
        Assert.DoesNotContain("limparSelecao", _ponte.Tipos);

        await _controlador.AbrirAsync(new PedidoDeAbertura("livros/abc/livro.pdf"));
        var depois = await _controlador.LimparSelecaoAsync();

        Assert.True(depois.Sucesso);
        Assert.Equal("limparSelecao", _ponte.Tipos[^1]);
        using var doc = JsonDocument.Parse(_ponte.Enviadas[^1]);
        Assert.False(doc.RootElement.TryGetProperty("dados", out _));
    }
}
