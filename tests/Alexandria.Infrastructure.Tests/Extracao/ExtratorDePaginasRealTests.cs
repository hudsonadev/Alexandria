using System.Diagnostics;
using System.Text;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Tests.Fixtures;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>
/// O comando <c>extrair</c> do Extractor REAL (PDFium em processo separado) com PDFs sinteticos: pelo cliente (caminho feliz, classes, de/ignorar,
/// cancelamento) e direto no fio (entrada hostil, cancelar por stdin, stdout estrito). PDF escaneado so existe aqui em forma sintetica (uma imagem 1x1
/// esticada, sem texto): escaneado de verdade e multi-coluna seguem sem prova (Q-02).
/// </summary>
public sealed class ExtratorDePaginasRealTests : IDisposable
{
    private const string Marca = "marca-unica-91c2d4";

    private readonly RaizTemporaria _raiz = new();
    private readonly ExtratorEmProcessoSeparado _cliente = ExecutaveisDeTeste.ClienteReal();

    public ExtratorDePaginasRealTests() => Directory.CreateDirectory(_raiz.Caminho);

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

    private string Gravar(string nome, byte[] bytes)
    {
        var caminho = Path.Combine(_raiz.Caminho, nome);
        File.WriteAllBytes(caminho, bytes);
        return caminho;
    }

    private string Fixture(string nome) => Gravar(nome, PdfsSinteticos.Obter(nome).Bytes);

    private async Task<(Resultado<ResumoDaExtracao> Resultado, Coletor Coletor)> Extrair(string caminho, OpcoesDeExtracao? opcoes = null, CancellationToken ct = default)
    {
        var coletor = new Coletor();
        var r = await _cliente.ExtrairAsync(caminho, opcoes ?? new OpcoesDeExtracao(), coletor.Receber, ct);
        return (r, coletor);
    }

    // ------------------------------------------------------------------ pelo cliente

    [Fact]
    public async Task Texto_simples_entrega_o_texto_bruto_da_pagina_com_indicadores_coerentes()
    {
        var (r, c) = await Extrair(Fixture("texto-simples.pdf"));

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        var pagina = Assert.Single(c.Paginas);
        Assert.Equal(1, pagina.Numero);
        Assert.Equal(SituacaoDaLeituraDaPagina.Ok, pagina.Situacao);
        Assert.Contains("coração", pagina.TextoBruto, StringComparison.Ordinal);
        Assert.Contains("pêssego e açaí", pagina.TextoBruto, StringComparison.Ordinal);
        Assert.Equal(0, pagina.Indicadores.Imagens);
        Assert.False(pagina.Indicadores.Truncada);
        Assert.True(pagina.Indicadores.Caracteres >= pagina.TextoBruto.Length - 4); // CR LF contam diferente; a ordem de grandeza e o contrato
        Assert.Equal(MotoresDeExtracao.Pdfium, r.Valor.Motor);
    }

    [Fact]
    public async Task Quarenta_paginas_vem_todas_em_ordem_e_cada_uma_com_o_proprio_termo()
    {
        var (r, c) = await Extrair(Fixture("quarenta-paginas.pdf"));

        Assert.True(r.Sucesso);
        Assert.Equal(Enumerable.Range(1, 40), c.Paginas.Select(p => p.Numero));
        Assert.Equal(40, r.Valor.Inspecao.TotalPaginas);
        foreach (var p in c.Paginas)
        {
            Assert.Contains($"termo{p.Numero:D2}unico", p.TextoBruto, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Misto_tem_pagina_vazia_no_meio_que_e_ok_sem_texto_nao_falha()
    {
        var (r, c) = await Extrair(Fixture("misto.pdf"));

        Assert.True(r.Sucesso);
        Assert.Equal(3, c.Paginas.Count);
        Assert.All(c.Paginas, p => Assert.Equal(SituacaoDaLeituraDaPagina.Ok, p.Situacao));
        Assert.Contains("primeiramisto", c.Paginas[0].TextoBruto, StringComparison.Ordinal);
        Assert.Equal(string.Empty, c.Paginas[1].TextoBruto.Trim());
        Assert.Contains("terceiramisto", c.Paginas[2].TextoBruto, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pagina_sem_texto_e_sem_imagem_vira_vazia_pelo_classificador()
    {
        var (_, c) = await Extrair(Fixture("sem-texto.pdf"));
        var classificador = new ClassificadorDeTexto(new NormalizadorDeTexto());

        var avaliacoes = c.Paginas.Select(classificador.AvaliarPagina).ToList();

        Assert.Equal(2, avaliacoes.Count);
        Assert.All(avaliacoes, a => Assert.Equal(ClasseDaPagina.Vazia, a.Classe));
        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, classificador.Classificar(avaliacoes.Select(a => a.Classe).ToList()));
    }

    [Fact]
    public async Task Pagina_sintetica_so_com_imagem_conta_a_imagem_e_vira_suspeita_de_escaneada_sem_erro()
    {
        var bytes = PdfMinimo.Montar([new PaginaPdf(["texto de verdade aqui"]), new PaginaPdf([], ComImagem: true), new PaginaPdf([], ComImagem: true)]);
        var (r, c) = await Extrair(Gravar("escaneado-sintetico.pdf", bytes));
        var classificador = new ClassificadorDeTexto(new NormalizadorDeTexto());

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        Assert.Equal([0, 1, 1], c.Paginas.Select(p => p.Indicadores.Imagens));
        var classes = c.Paginas.Select(p => classificador.AvaliarPagina(p).Classe).ToList();
        Assert.Equal([ClasseDaPagina.TextoBom, ClasseDaPagina.SuspeitaDeEscaneada, ClasseDaPagina.SuspeitaDeEscaneada], classes);
        Assert.Equal(SituacaoTexto.Parcial, classificador.Classificar(classes));
        Assert.DoesNotContain(ClasseDaPagina.Falhou, classes);
    }

    [Theory]
    [InlineData("rotate-180.pdf", "rotacionado180")]
    [InlineData("texto-inclinado.pdf", "textoinclinado")]
    [InlineData("texto-vertical.pdf", "textovertical")]
    [InlineData("borda-cropbox.pdf", "bordacropbox")]
    public async Task Texto_rotacionado_inclinado_ou_fora_do_cropbox_continua_extraido(string nome, string termo)
    {
        var (r, c) = await Extrair(Fixture(nome));

        Assert.True(r.Sucesso);
        Assert.Contains(termo, string.Concat(c.Paginas.Select(p => p.TextoBruto)).Replace("\r", "").Replace("\n", ""), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Protegido_so_pelo_dono_extrai_como_um_pdf_qualquer()
    {
        var (r, c) = await Extrair(Fixture("protegido-dono.pdf"));

        Assert.True(r.Sucesso);
        Assert.Equal(1, r.Valor.Inspecao.TotalPaginas);
        Assert.Single(c.Paginas);
        Assert.False(string.IsNullOrWhiteSpace(c.Paginas[0].TextoBruto));
    }

    [Theory]
    [InlineData("protegido-abrir.pdf", ClasseDoPdf.ProtegidoPorSenha)]
    [InlineData("nao-e-pdf.pdf", ClasseDoPdf.NaoEPdf)]
    [InlineData("vazio.pdf", ClasseDoPdf.Vazio)]
    [InlineData("truncado.pdf", ClasseDoPdf.Danificado)]
    public async Task Pdf_que_nao_abre_devolve_a_classe_com_zero_paginas_e_sem_erro_do_extrator(string nome, ClasseDoPdf classe)
    {
        var (r, c) = await Extrair(Fixture(nome));

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        Assert.Equal(classe, r.Valor.Inspecao.Classe);
        Assert.Equal(0, r.Valor.PaginasEntregues);
        Assert.Empty(c.Paginas);
    }

    [Fact]
    public async Task De_e_ignorar_pedem_so_o_que_importa()
    {
        var (r, c) = await Extrair(Fixture("quarenta-paginas.pdf"), new OpcoesDeExtracao(36, new HashSet<int> { 38 }));

        Assert.True(r.Sucesso);
        Assert.Equal([36, 37, 39, 40], c.Paginas.Select(p => p.Numero));
        Assert.Equal(40, r.Valor.Inspecao.TotalPaginas);
    }

    [Fact]
    public async Task De_ou_ignorar_alem_do_fim_do_documento_e_parametro_recusado_e_nada_e_entregue()
    {
        // Decisao do worker: pedir pagina que o documento nao tem e erro de quem pede (o E5-2 sabe o total pela inspecao), nao "zero paginas".
        var (r, c) = await Extrair(Fixture("quarenta-paginas.pdf"), new OpcoesDeExtracao(41));
        var (r2, c2) = await Extrair(Fixture("quarenta-paginas.pdf"), new OpcoesDeExtracao(1, new HashSet<int> { 41 }));

        Assert.True(r.Falhou);
        Assert.Equal("extrator_recusou_entrada", r.Erro.Codigo.Valor);
        Assert.True(r2.Falhou);
        Assert.Equal("extrator_recusou_entrada", r2.Erro.Codigo.Valor);
        Assert.Empty(c.Paginas);
        Assert.Empty(c2.Paginas);
    }

    [Fact]
    public async Task Cancelamento_por_token_no_meio_da_extracao_longa_para_e_nao_deixa_extrator()
    {
        var caminho = Gravar("longo.pdf", PdfMinimo.Montar(Enumerable.Range(1, 3000).Select(i => new PaginaPdf([$"pagina {i} " + new string('x', 400)])).ToList()));
        using var fonte = new CancellationTokenSource();
        var vistas = 0;

        var erro = await Record.ExceptionAsync(() => _cliente.ExtrairAsync(caminho, new OpcoesDeExtracao(), (p, ct) =>
        {
            if (++vistas == 5)
            {
                fonte.Cancel();
            }

            return ValueTask.CompletedTask;
        }, fonte.Token));

        Assert.IsAssignableFrom<OperationCanceledException>(erro);
        Assert.InRange(vistas, 5, 3000);
        // Que nenhum processo fica vivo e provado de forma deterministica (por PID) nos testes com a Sonda; aqui, no fim da suite, conferimos por nome.
    }

    // ------------------------------------------------------------------ direto no fio

    [Fact]
    public async Task Cancelar_por_stdin_no_meio_da_extracao_sai_com_codigo_5_e_sem_fim()
    {
        var caminho = Gravar("longo-fio.pdf", PdfMinimo.Montar(Enumerable.Range(1, 4000).Select(i => new PaginaPdf([$"pagina {i} " + new string('y', 600)])).ToList()));

        // O comando e o cancelamento vao juntos: o vigia de stdin do extrator ve "cancelar" enquanto ainda ha milhares de paginas a ler.
        var r = await Rodar(Linha(Comando(caminho)), Linha("{\"v\":1,\"cmd\":\"cancelar\"}"));

        Assert.Equal(ProtocoloDoExtrator.CodigosDeSaida.Cancelado, r.CodigoDeSaida);
        Assert.DoesNotContain(r.Saida, l => l.Contains("\"t\":\"fim\"", StringComparison.Ordinal));
        var ultima = SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(r.Saida[^1]));
        Assert.Equal(ProtocoloDoExtrator.Mensagens.Erro, ultima.Tipo);
        Assert.Equal(ProtocoloDoExtrator.CodigosDeErro.Cancelado, ultima.Codigo);
        Assert.True(r.Saida.Count < 4000, "deveria ter parado bem antes do fim");
    }

    [Fact]
    public async Task Stdout_e_estrito_inspecao_depois_paginas_em_ordem_depois_fim_e_stderr_so_codigos()
    {
        var caminho = Fixture("quarenta-paginas.pdf");

        var r = await Rodar(Linha(Comando(caminho)));

        Assert.Equal(0, r.CodigoDeSaida);
        Assert.Equal(42, r.Saida.Count);
        var mensagens = r.Saida.Select(l => SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(l))).ToList();
        Assert.All(mensagens, m => Assert.Equal(ProtocoloDoExtrator.Versao, m.Versao));
        Assert.Equal(ProtocoloDoExtrator.Mensagens.Inspecao, mensagens[0].Tipo);
        Assert.Equal(MotoresDeExtracao.Pdfium, mensagens[0].Motor);
        Assert.All(mensagens.Skip(1).Take(40), m => Assert.Equal(ProtocoloDoExtrator.Mensagens.Pagina, m.Tipo));
        Assert.Equal(Enumerable.Range(1, 40), mensagens.Skip(1).Take(40).Select(m =>
        {
            Assert.True(m.TentarObterPagina(out var p));
            return p.Numero;
        }));
        Assert.Equal(ProtocoloDoExtrator.Mensagens.Fim, mensagens[^1].Tipo);
        Assert.Equal(40, mensagens[^1].Paginas);
        Assert.True(r.Erro.Length < 200, r.Erro);
        Assert.DoesNotContain(_raiz.Caminho, r.Erro, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("\"de\":0")]
    [InlineData("\"de\":-5")]
    [InlineData("\"de\":\"1\"")]
    [InlineData("\"de\":2147483648")]
    [InlineData("\"ignorar\":[0]")]
    [InlineData("\"ignorar\":[-1,2]")]
    [InlineData("\"ignorar\":[\"a\"]")]
    [InlineData("\"ignorar\":7")]
    public async Task Parametros_hostis_de_extrair_sao_recusados_antes_de_abrir_o_pdf(string campo)
    {
        var caminho = Fixture("texto-simples.pdf");
        var json = "{\"v\":1,\"cmd\":\"extrair\",\"pdf\":" + System.Text.Json.JsonSerializer.Serialize(caminho) + "," + campo + "}";

        var r = await Rodar(Linha(json));

        Assert.NotEqual(0, r.CodigoDeSaida);
        var ultima = SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(r.Saida[^1]));
        Assert.Equal(ProtocoloDoExtrator.Mensagens.Erro, ultima.Tipo);
        Assert.DoesNotContain(r.Saida, l => l.Contains("\"t\":\"pagina\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ignorar_com_mais_do_que_o_limite_de_itens_e_recusado()
    {
        var caminho = Fixture("texto-simples.pdf");
        var lista = string.Join(',', Enumerable.Range(1, ProtocoloDoExtrator.LimiteDePaginasAIgnorar + 1));
        var json = "{\"v\":1,\"cmd\":\"extrair\",\"pdf\":" + System.Text.Json.JsonSerializer.Serialize(caminho) + ",\"ignorar\":[" + lista + "]}";

        var r = await Rodar(Linha(json));

        Assert.Equal(ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida, r.CodigoDeSaida);
        Assert.Equal(ProtocoloDoExtrator.CodigosDeErro.ParametroInvalido, SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(r.Saida[^1])).Codigo);
    }

    [Fact]
    public async Task Extrair_com_versao_errada_ou_sem_caminho_ou_linha_enorme_e_recusado_como_o_inspecionar()
    {
        var versao = await Rodar(Linha("{\"v\":2,\"cmd\":\"extrair\",\"pdf\":\"C:\\\\x.pdf\"}"));
        var semCaminho = await Rodar(Linha("{\"v\":1,\"cmd\":\"extrair\"}"));
        var enorme = await Rodar(Linha("{\"v\":1,\"cmd\":\"extrair\",\"pdf\":\"" + new string('a', ProtocoloDoExtrator.LimiteDeLinhaEmBytes * 3) + "\"}"));

        Assert.Equal(ProtocoloDoExtrator.CodigosDeErro.VersaoNaoSuportada, SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(versao.Saida[^1])).Codigo);
        Assert.Equal(ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido, SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(semCaminho.Saida[^1])).Codigo);
        Assert.Equal(ProtocoloDoExtrator.CodigosDeErro.LinhaGrandeDemais, SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(enorme.Saida[^1])).Codigo);
        Assert.All(new[] { versao, semCaminho, enorme }, r => Assert.NotEqual(0, r.CodigoDeSaida));
    }

    [Fact]
    public async Task Extrair_arquivo_inexistente_nao_devolve_o_caminho_na_saida()
    {
        var inexistente = Path.Combine(_raiz.Caminho, Marca, "nao-existe.pdf");

        var r = await Rodar(Linha(Comando(inexistente)));

        Assert.Equal(ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido, r.CodigoDeSaida);
        Assert.DoesNotContain(Marca, string.Join('\n', r.Saida) + r.Erro, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pdf_com_mais_paginas_que_o_limite_do_protocolo_e_recusado_sem_ler_nenhuma_pagina()
    {
        // Documento de verdade com LimiteDePaginas + 1 paginas vazias: caro de gerar so no tamanho, nao no conteudo.
        var paginas = Enumerable.Repeat(PaginaPdf.Vazia(), ProtocoloDoExtrator.LimiteDePaginas + 1).ToList();
        var caminho = Gravar("gigante.pdf", PdfMinimo.Montar(paginas));

        var r = await Rodar(Linha(Comando(caminho)));

        Assert.Equal(ProtocoloDoExtrator.CodigosDeSaida.LimiteExcedido, r.CodigoDeSaida);
        Assert.Equal(ProtocoloDoExtrator.CodigosDeErro.LimiteExcedido, SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(r.Saida[^1])).Codigo);
        Assert.DoesNotContain(r.Saida, l => l.Contains("\"t\":\"pagina\"", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ infraestrutura do teste

    private static string Comando(string caminho) =>
        SerializadorDoProtocolo.Serializar(new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Extrair, caminho));

    private static byte[] Linha(string json) => Encoding.UTF8.GetBytes(json + "\n");

    private sealed record Execucao(int CodigoDeSaida, IReadOnlyList<string> Saida, string Erro);

    private static async Task<Execucao> Rodar(params byte[][] entradas)
    {
        var info = new ProcessStartInfo(ExecutaveisDeTeste.Extractor)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var processo = Process.Start(info)!;
        var saida = processo.StandardOutput.ReadToEndAsync();
        var erro = processo.StandardError.ReadToEndAsync();
        try
        {
            foreach (var entrada in entradas)
            {
                await processo.StandardInput.BaseStream.WriteAsync(entrada);
            }

            await processo.StandardInput.BaseStream.FlushAsync();
        }
        catch (IOException)
        {
            // O extrator pode recusar e sair antes de ler tudo: a escrita quebra, e esta tudo certo.
        }

        try
        {
            processo.StandardInput.Close();
        }
        catch (IOException)
        {
        }

        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        try
        {
            await processo.WaitForExitAsync(limite.Token);
        }
        catch (OperationCanceledException)
        {
            processo.Kill(entireProcessTree: true);
            Assert.Fail("O Extractor nao terminou em 90 s.");
        }

        var linhas = (await saida).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new Execucao(processo.ExitCode, linhas, await erro);
    }
}
