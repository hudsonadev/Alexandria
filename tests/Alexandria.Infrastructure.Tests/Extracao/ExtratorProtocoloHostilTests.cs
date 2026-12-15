using System.Diagnostics;
using System.Text;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;
using Alexandria.Infrastructure.Tests.Fixtures;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>
/// Entrada hostil direto no processo do Extractor real (sem o cliente no meio): nenhuma entrada o derruba, cada uma recebe
/// uma mensagem de erro com codigo fixo e um codigo de saida definido, e nada do que foi enviado volta na saida.
/// </summary>
public sealed class ExtratorProtocoloHostilTests : IDisposable
{
    private const string Marca = "marca-unica-7f3a9c";

    private readonly RaizTemporaria _raiz = new();

    public void Dispose() => _raiz.Dispose();

    [Fact]
    public async Task Sem_nenhum_comando_o_processo_sai_com_sem_comando()
    {
        var r = await Rodar([]);

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.SemComando, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Theory]
    [InlineData("isto nao e json")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("123")]
    [InlineData("null")]
    [InlineData("\"texto\"")]
    [InlineData("{\"v\":\"um\",\"cmd\":\"inspecionar\"}")]
    [InlineData("{\"v\":1,\"cmd\":42}")]
    [InlineData("")]
    public async Task Json_invalido_ou_que_nao_e_objeto_recebe_json_invalido(string linha)
    {
        var r = await Rodar(Encoding.UTF8.GetBytes(linha + "\n"));

        // Linha vazia equivale a "nenhum comando util": tambem e entrada invalida, com codigo de json.
        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.JsonInvalido, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Fact]
    public async Task Utf8_invalido_recebe_json_invalido()
    {
        byte[] entrada = [.. "{\"v\":1,\"cmd\":\""u8, 0xFF, 0xFE, 0xC0, .. "\"}\n"u8];

        var r = await Rodar(entrada);

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.JsonInvalido, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Fact]
    public async Task Json_com_aninhamento_absurdo_nao_estoura_a_pilha()
    {
        var entrada = Encoding.UTF8.GetBytes(new string('[', 30_000) + "\n");

        var r = await Rodar(entrada);

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.JsonInvalido, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Fact]
    public async Task Versao_diferente_do_protocolo_e_recusada()
    {
        var r = await Rodar(Linha("{\"v\":2,\"cmd\":\"inspecionar\",\"pdf\":\"C:\\\\x.pdf\"}"));

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.VersaoNaoSuportada, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Theory]
    [InlineData("{\"v\":1,\"cmd\":\"formatar-disco\"}")]
    [InlineData("{\"v\":1,\"cmd\":\"INSPECIONAR\",\"pdf\":\"C:\\\\x.pdf\"}")]
    [InlineData("{\"v\":1,\"cmd\":\"\"}")]
    [InlineData("{\"v\":1}")]
    public async Task Comando_desconhecido_e_recusado(string linha)
    {
        var r = await Rodar(Linha(linha));

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.ComandoDesconhecido, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Fact]
    public async Task Linha_maior_que_o_limite_e_recusada_sem_consumir_memoria_sem_fim()
    {
        var entrada = Encoding.UTF8.GetBytes("{\"v\":1,\"cmd\":\"inspecionar\",\"pdf\":\"" + new string('a', ProtocoloDoExtrator.LimiteDeLinhaEmBytes * 4) + "\"}\n");

        var r = await Rodar(entrada);

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.LinhaGrandeDemais, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Fact]
    public async Task Linha_enorme_sem_quebra_de_linha_tambem_e_recusada()
    {
        var entrada = new byte[ProtocoloDoExtrator.LimiteDeLinhaEmBytes * 10];
        Array.Fill(entrada, (byte)'a');

        var r = await Rodar(entrada);

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.LinhaGrandeDemais, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);
    }

    [Fact]
    public async Task Inspecionar_sem_caminho_e_caminho_invalido()
    {
        var r = await Rodar(Linha("{\"v\":1,\"cmd\":\"inspecionar\"}"));

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("livro.pdf")]
    [InlineData("..\\livro.pdf")]
    [InlineData("\\livro.pdf")]
    [InlineData("C:livro.pdf")]
    [InlineData("\\\\servidor\\compartilhamento\\livro.pdf")]
    [InlineData("\\\\?\\C:\\livro.pdf")]
    [InlineData("\\\\.\\pipe\\algum")]
    [InlineData("C:\\pasta\\livro.pdf:fluxo")]
    [InlineData("C:\\pasta\\livro.pdf\u0000.txt")]
    [InlineData("C:\\pasta\\liv\u0001ro.pdf")]
    [InlineData("C:\\pasta\\li*vro?.pdf")]
    [InlineData("C:\\pasta\\livro<>|.pdf")]
    [InlineData("COM1")]
    [InlineData("C:\\pasta\\CON")]
    [InlineData("C:\\pasta\\nul.pdf")]
    public async Task Caminho_malformado_ou_perigoso_e_recusado_sem_tocar_o_disco(string caminho)
    {
        var comando = SerializadorComCaminho(caminho);

        var r = await Rodar(Linha(comando));

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
    }

    [Fact]
    public async Task Caminho_gigante_e_recusado()
    {
        var r = await Rodar(Linha(SerializadorComCaminho("C:\\" + new string('a', 20_000) + ".pdf")));

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
    }

    [Fact]
    public async Task Arquivo_inexistente_e_pasta_sao_arquivo_ilegivel_e_o_caminho_nao_volta_na_saida()
    {
        var inexistente = Path.Combine(_raiz.Caminho, Marca, "nao-existe.pdf");
        var pasta = Path.Combine(_raiz.Caminho, Marca + "-pasta");
        Directory.CreateDirectory(pasta);

        foreach (var caminho in new[] { inexistente, pasta })
        {
            var r = await Rodar(Linha(SerializadorComCaminho(caminho)));

            AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.ArquivoIlegivel, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
        }
    }

    [Fact]
    public async Task Arquivo_aberto_com_bloqueio_exclusivo_e_arquivo_ilegivel_sem_travar()
    {
        var caminho = Path.Combine(_raiz.Caminho, Marca + ".pdf");
        Directory.CreateDirectory(_raiz.Caminho);
        File.WriteAllBytes(caminho, PdfsSinteticos.Obter("texto-simples.pdf").Bytes);
        using var bloqueio = new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var r = await Rodar(Linha(SerializadorComCaminho(caminho)));

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.ArquivoIlegivel, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
    }

    [Fact]
    public async Task Cancelar_antes_de_inspecionar_encerra_sem_trabalho()
    {
        var r = await Rodar(Linha("{\"v\":1,\"cmd\":\"cancelar\"}"));

        AssertErro(r, ProtocoloDoExtrator.CodigosDeErro.Cancelado, ProtocoloDoExtrator.CodigosDeSaida.Cancelado);
    }

    [Fact]
    public async Task Comando_valido_sem_quebra_de_linha_final_e_aceito()
    {
        var caminho = GravarFixture("texto-simples.pdf");
        var comando = SerializadorComCaminho(caminho);

        var r = await Rodar(Encoding.UTF8.GetBytes(comando));

        AssertSucesso(r);
    }

    [Fact]
    public async Task Comando_com_crlf_e_lixo_depois_do_comando_e_ignorado()
    {
        var caminho = GravarFixture("texto-simples.pdf");
        var entrada = Encoding.UTF8.GetBytes(SerializadorComCaminho(caminho) + "\r\nlixo que nao e json\r\n{\"v\":1,\"cmd\":\"formatar\"}\r\n");

        var r = await Rodar(entrada);

        AssertSucesso(r);
    }

    [Fact]
    public async Task Campos_desconhecidos_no_comando_sao_tolerados()
    {
        var caminho = GravarFixture("texto-simples.pdf");
        var json = SerializadorComCaminho(caminho).TrimEnd('}') + ",\"novo\":{\"a\":[1,2,3]}}";

        var r = await Rodar(Linha(json));

        AssertSucesso(r);
    }

    [Fact]
    public async Task Argumentos_de_linha_de_comando_sao_ignorados()
    {
        var caminho = GravarFixture("texto-simples.pdf");

        var r = await Rodar(Linha(SerializadorComCaminho(caminho)), argumentos: ["--pdf", "C:\\outro.pdf", "--opcao-inexistente"]);

        AssertSucesso(r);
    }

    [Fact]
    public async Task Toda_linha_de_saida_e_json_do_protocolo_na_versao_atual_e_o_stderr_so_tem_codigos()
    {
        var caminho = GravarFixture("protegido-abrir.pdf");

        var r = await Rodar(Linha(SerializadorComCaminho(caminho)));

        Assert.Equal(0, r.CodigoDeSaida);
        Assert.NotEmpty(r.Saida);
        foreach (var linha in r.Saida)
        {
            var mensagem = SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(linha));
            Assert.Equal(ProtocoloDoExtrator.Versao, mensagem.Versao);
        }

        Assert.DoesNotContain(_raiz.Caminho, string.Join('\n', r.Saida) + r.Erro, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("protegido-abrir", string.Join('\n', r.Saida) + r.Erro, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Pdf_inspecionado_so_deixa_codigos_no_stderr()
    {
        var caminho = GravarFixture("truncado.pdf");

        var r = await Rodar(Linha(SerializadorComCaminho(caminho)));

        Assert.Equal(0, r.CodigoDeSaida);
        Assert.True(r.Erro.Length < 200, "stderr deveria ter no maximo uma linha curta: " + r.Erro);
        Assert.DoesNotContain("truncado", r.Erro, StringComparison.OrdinalIgnoreCase);
    }

    private static string SerializadorComCaminho(string caminho) =>
        SerializadorDoProtocolo.Serializar(new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Inspecionar, caminho));

    private static byte[] Linha(string json) => Encoding.UTF8.GetBytes(json + "\n");

    private string GravarFixture(string nome)
    {
        Directory.CreateDirectory(_raiz.Caminho);
        var caminho = Path.Combine(_raiz.Caminho, nome);
        File.WriteAllBytes(caminho, PdfsSinteticos.Obter(nome).Bytes);
        return caminho;
    }

    private static void AssertErro(Execucao r, string codigo, int codigoDeSaida)
    {
        Assert.Equal(codigoDeSaida, r.CodigoDeSaida);
        var ultima = SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(r.Saida[^1]));
        Assert.Equal(ProtocoloDoExtrator.Mensagens.Erro, ultima.Tipo);
        Assert.Equal(codigo, ultima.Codigo);

        // Nada enviado (caminho, marca, texto do comando) volta na saida: so codigos fixos.
        var tudo = string.Join('\n', r.Saida) + r.Erro;
        Assert.DoesNotContain(Marca, tudo, StringComparison.Ordinal);
        Assert.DoesNotContain(_raizDeTesteTemp, tudo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("formatar", tudo, StringComparison.OrdinalIgnoreCase);
        Assert.True(r.Erro.Length < 200, "stderr deveria ter no maximo uma linha curta: " + r.Erro);
    }

    private static readonly string _raizDeTesteTemp = Path.Combine(Path.GetTempPath(), "alexandria-tests");

    private static void AssertSucesso(Execucao r)
    {
        Assert.Equal(0, r.CodigoDeSaida);
        Assert.Equal(2, r.Saida.Count);
        Assert.Equal(ProtocoloDoExtrator.Mensagens.Inspecao, SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(r.Saida[0])).Tipo);
        Assert.Equal(ProtocoloDoExtrator.Mensagens.Fim, SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(r.Saida[1])).Tipo);
    }

    private sealed record Execucao(int CodigoDeSaida, IReadOnlyList<string> Saida, string Erro);

    private static async Task<Execucao> Rodar(byte[] entrada, string[]? argumentos = null)
    {
        var info = new ProcessStartInfo(ExecutaveisDeTeste.Extractor)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argumento in argumentos ?? [])
        {
            info.ArgumentList.Add(argumento);
        }

        using var processo = Process.Start(info)!;
        var saida = processo.StandardOutput.ReadToEndAsync();
        var erro = processo.StandardError.ReadToEndAsync();
        try
        {
            await processo.StandardInput.BaseStream.WriteAsync(entrada);
            await processo.StandardInput.BaseStream.FlushAsync();
        }
        catch (IOException)
        {
            // O extrator pode recusar e sair antes de ler tudo (linha grande demais): a escrita quebra, e esta tudo certo.
        }

        processo.StandardInput.Close();

        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await processo.WaitForExitAsync(limite.Token);
        }
        catch (OperationCanceledException)
        {
            processo.Kill(entireProcessTree: true);
            Assert.Fail("O Extractor nao terminou em 30 s com entrada hostil.");
        }

        var linhas = (await saida).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new Execucao(processo.ExitCode, linhas, await erro);
    }
}
