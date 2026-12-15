using System.Diagnostics;
using Alexandria.Application.Extracao;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>
/// O app nunca cai nem fica com processo-filho pendurado, nao importa o que o extrator faca. Usa a Sonda como extrator de
/// mentira (um modo por defeito do protocolo) e o Job Object real do Windows.
/// </summary>
public sealed class ExtratorResilienciaTests : IDisposable
{
    private static readonly TimeSpan EsperaDeMorte = TimeSpan.FromSeconds(10);

    private readonly RaizTemporaria _raiz = new();

    public ExtratorResilienciaTests() => Directory.CreateDirectory(_raiz.Caminho);

    public void Dispose() => _raiz.Dispose();

    private string ArquivoDePids => Path.Combine(_raiz.Caminho, "pids.txt");

    [Fact]
    public async Task Extrator_de_mentira_que_responde_direito_e_aceito_controle_do_harness()
    {
        var r = await ExecutaveisDeTeste.ClienteFalso(argumentos: "--falso-ok").InspecionarAsync("C:\\qualquer.pdf", CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(ClasseDoPdf.Ok, r.Valor.Classe);
        Assert.Equal(3, r.Valor.TotalPaginas);
    }

    [Theory]
    [InlineData("caminho_invalido", "pdf_inacessivel")]
    [InlineData("arquivo_ilegivel", "pdf_inacessivel")]
    [InlineData("erro_interno", "extrator_erro_interno")]
    [InlineData("comando_desconhecido", "extrator_recusou_entrada")]
    [InlineData("json_invalido", "extrator_recusou_entrada")]
    [InlineData("versao_nao_suportada", "extrator_recusou_entrada")]
    [InlineData("codigo-que-nao-existe", "extrator_recusou_entrada")]
    public async Task Erro_do_extrator_vira_resultado_com_codigo_tipado(string codigoNoFio, string esperado)
    {
        var r = await ExecutaveisDeTeste.ClienteFalso(argumentos: ["--falso-erro", codigoNoFio]).InspecionarAsync("C:\\x.pdf", CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(esperado, r.Erro.Codigo.Valor);
    }

    [Theory]
    [InlineData("--falso-sem-fim", "extrator_caiu")]
    [InlineData("--falso-json-invalido", "extrator_resposta_invalida")]
    [InlineData("--falso-versao-errada", "extrator_resposta_invalida")]
    [InlineData("--falso-linha-grande", "extrator_resposta_invalida")]
    public async Task Saida_fora_do_protocolo_vira_erro_e_nunca_excecao(string modo, string esperado)
    {
        var r = await ExecutaveisDeTeste.ClienteFalso(argumentos: modo).InspecionarAsync("C:\\x.pdf", CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(esperado, r.Erro.Codigo.Valor);
    }

    [Fact]
    public async Task Mensagens_de_erro_nao_levam_o_caminho_do_pdf()
    {
        var caminho = "C:\\Users\\alguem\\segredo-marca-5521\\livro.pdf";

        foreach (var modo in new[] { "--falso-sem-fim", "--falso-json-invalido", "--falso-linha-grande" })
        {
            var r = await ExecutaveisDeTeste.ClienteFalso(argumentos: modo).InspecionarAsync(caminho, CancellationToken.None);
            Assert.DoesNotContain("segredo-marca-5521", r.Erro.Mensagem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Executavel_ausente_vira_extrator_indisponivel()
    {
        var cliente = new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(Path.Combine(_raiz.Caminho, "nao-existe.exe")));

        var r = await cliente.InspecionarAsync("C:\\x.pdf", CancellationToken.None);

        Assert.Equal("extrator_indisponivel", r.Erro.Codigo.Valor);
        Assert.DoesNotContain(_raiz.Caminho, r.Erro.Mensagem, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Arquivo_que_nao_e_executavel_vira_extrator_indisponivel()
    {
        var falso = Path.Combine(_raiz.Caminho, "falso.exe");
        File.WriteAllText(falso, "isto nao e um executavel");

        var r = await new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(falso)).InspecionarAsync("C:\\x.pdf", CancellationToken.None);

        Assert.Equal("extrator_indisponivel", r.Erro.Codigo.Valor);
    }

    [Fact]
    public async Task Argumentos_invalidos_do_chamador_sao_defeito_e_lancam()
    {
        var cliente = ExecutaveisDeTeste.ClienteFalso(argumentos: "--falso-ok");

        await Assert.ThrowsAsync<ArgumentException>(() => cliente.InspecionarAsync("  ", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentNullException>(() => cliente.InspecionarAsync(null!, CancellationToken.None));
    }

    [Fact]
    public async Task Token_ja_cancelado_lanca_sem_iniciar_processo()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ExecutaveisDeTeste.ClienteFalso(argumentos: ["--falso-pendurado", ArquivoDePids]).InspecionarAsync("C:\\x.pdf", cts.Token));

        Assert.False(File.Exists(ArquivoDePids));
    }

    [Fact]
    public async Task Matar_o_extrator_no_meio_devolve_erro_e_nao_deixa_nenhum_processo_filho()
    {
        var cliente = ExecutaveisDeTeste.ClienteFalso(argumentos: ["--falso-pendurado", ArquivoDePids]);
        var chamada = cliente.InspecionarAsync("C:\\x.pdf", CancellationToken.None);

        var (extrator, neto) = await EsperarPids();
        Assert.True(ExecutaveisDeTeste.ProcessoVivo(extrator));
        Assert.True(ExecutaveisDeTeste.ProcessoVivo(neto));
        using (var processo = Process.GetProcessById(extrator))
        {
            processo.Kill(); // so o extrator: o neto continua vivo ate o Job Object ser fechado
        }

        var r = await chamada.WaitAsync(EsperaDeMorte);

        Assert.True(r.Falhou);
        Assert.Equal("extrator_caiu", r.Erro.Codigo.Valor);
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(extrator), EsperaDeMorte));
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(neto), EsperaDeMorte), "o neto do extrator sobrou: o Job Object nao matou a arvore");
    }

    [Fact]
    public async Task Prazo_esgotado_devolve_erro_tipado_e_mata_extrator_e_filho()
    {
        var cliente = ExecutaveisDeTeste.ClienteFalso(TimeSpan.FromSeconds(2), argumentos: ["--falso-pendurado", ArquivoDePids]);
        var cronometro = Stopwatch.StartNew();

        var r = await cliente.InspecionarAsync("C:\\x.pdf", CancellationToken.None).WaitAsync(EsperaDeMorte * 3);

        cronometro.Stop();
        Assert.Equal("extrator_tempo_esgotado", r.Erro.Codigo.Valor);
        Assert.InRange(cronometro.Elapsed, TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(15));
        var (extrator, neto) = await EsperarPids();
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(extrator), EsperaDeMorte));
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(neto), EsperaDeMorte));
    }

    [Fact]
    public async Task Extrator_que_nunca_responde_e_cortado_pelo_prazo()
    {
        // --falso-dormir nem le o comando: prova o prazo sem depender de PID.
        var cliente = ExecutaveisDeTeste.ClienteFalso(TimeSpan.FromSeconds(1), argumentos: "--falso-dormir");

        var r = await cliente.InspecionarAsync("C:\\x.pdf", CancellationToken.None).WaitAsync(EsperaDeMorte * 3);

        Assert.Equal("extrator_tempo_esgotado", r.Erro.Codigo.Valor);
    }

    [Fact]
    public async Task Cancelamento_lanca_operation_canceled_e_mata_extrator_e_filho()
    {
        using var cts = new CancellationTokenSource();
        var cliente = ExecutaveisDeTeste.ClienteFalso(argumentos: ["--falso-pendurado", ArquivoDePids]);
        var chamada = cliente.InspecionarAsync("C:\\x.pdf", cts.Token);
        var (extrator, neto) = await EsperarPids();

        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => chamada.WaitAsync(EsperaDeMorte));
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(extrator), EsperaDeMorte));
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(neto), EsperaDeMorte));
    }

    [Fact]
    public async Task Morte_do_app_mata_extrator_e_neto_pelo_Job_Object()
    {
        // O "app" aqui e a Sonda em modo --falso-pai: ela usa o cliente real e e morta sem aviso no meio da chamada.
        using var pai = Process.Start(new ProcessStartInfo(ExecutaveisDeTeste.Sonda, ["--falso-pai", ArquivoDePids])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        })!;
        var (extrator, neto) = await EsperarPids();
        Assert.True(ExecutaveisDeTeste.ProcessoVivo(extrator));
        Assert.True(ExecutaveisDeTeste.ProcessoVivo(neto));

        pai.Kill(); // sem Dispose, sem finally: como uma queda do app
        await pai.WaitForExitAsync().WaitAsync(EsperaDeMorte);

        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(extrator), EsperaDeMorte), "o extrator sobreviveu ao app");
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => !ExecutaveisDeTeste.ProcessoVivo(neto), EsperaDeMorte), "o neto sobreviveu ao app");
    }

    [Fact]
    public async Task Limite_de_memoria_do_Job_Object_derruba_o_extrator_que_estoura_e_o_app_segue()
    {
        const long Limite = 192L * 1024 * 1024;

        var dentro = await ExecutaveisDeTeste.ClienteFalso(limiteDeMemoria: Limite, argumentos: ["--falso-memoria", "40"]).InspecionarAsync("C:\\x.pdf", CancellationToken.None);
        var estourando = await ExecutaveisDeTeste.ClienteFalso(limiteDeMemoria: Limite, argumentos: ["--falso-memoria", "600"]).InspecionarAsync("C:\\x.pdf", CancellationToken.None);
        var semLimite = await ExecutaveisDeTeste.ClienteFalso(limiteDeMemoria: 4L * 1024 * 1024 * 1024, argumentos: ["--falso-memoria", "600"]).InspecionarAsync("C:\\x.pdf", CancellationToken.None);

        Assert.True(dentro.Sucesso, "40 MB cabem no limite de 192 MB");
        Assert.True(semLimite.Sucesso, "o mesmo codigo roda se o limite for folgado: a falha vem do limite");
        Assert.True(estourando.Falhou);
        Assert.Equal("extrator_caiu", estourando.Erro.Codigo.Valor);
    }

    [Fact]
    public async Task Varias_chamadas_em_paralelo_nao_se_misturam()
    {
        var cliente = ExecutaveisDeTeste.ClienteFalso(argumentos: "--falso-ok");

        var resultados = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => cliente.InspecionarAsync("C:\\x.pdf", CancellationToken.None)));

        Assert.All(resultados, r => Assert.True(r.Sucesso));
    }

    private async Task<(int Extrator, int Neto)> EsperarPids()
    {
        Assert.True(await ExecutaveisDeTeste.EsperarAsync(() => File.Exists(ArquivoDePids), TimeSpan.FromSeconds(20)), "a Sonda nao gravou os PIDs");
        var partes = (await File.ReadAllTextAsync(ArquivoDePids)).Split(' ');
        return (int.Parse(partes[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(partes[1], System.Globalization.CultureInfo.InvariantCulture));
    }
}
