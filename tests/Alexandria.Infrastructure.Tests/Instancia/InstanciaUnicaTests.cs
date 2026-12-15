using System.Diagnostics;
using Alexandria.Infrastructure.Instancia;

namespace Alexandria.Infrastructure.Tests.Instancia;

public sealed class InstanciaUnicaTests
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(30);

    private static string NovoIdentificador() => "ALEXANDRIA-teste-" + Guid.NewGuid().ToString("N");

    [Fact]
    public void A_primeira_adquire_e_a_segunda_nao()
    {
        var id = NovoIdentificador();
        using var primeira = InstanciaUnica.Adquirir(id);
        using var segunda = InstanciaUnica.Adquirir(id);

        Assert.True(primeira.EhPrimeira);
        Assert.False(segunda.EhPrimeira);
    }

    [Fact]
    public void Segunda_ativa_a_primeira_no_mesmo_processo()
    {
        var id = NovoIdentificador();
        using var primeira = InstanciaUnica.Adquirir(id);
        using var recebido = new ManualResetEventSlim();
        primeira.AtivacaoSolicitada += (_, _) => recebido.Set();
        using var segunda = InstanciaUnica.Adquirir(id);

        var entregue = segunda.AtivarPrimeira(TimeSpan.FromSeconds(5));

        Assert.True(entregue);
        Assert.True(recebido.Wait(Limite));
    }

    [Fact]
    public void Ativacoes_repetidas_chegam_todas()
    {
        var id = NovoIdentificador();
        using var primeira = InstanciaUnica.Adquirir(id);
        var contagem = 0;
        using var tres = new CountdownEvent(3);
        primeira.AtivacaoSolicitada += (_, _) =>
        {
            Interlocked.Increment(ref contagem);
            tres.Signal();
        };

        for (var i = 0; i < 3; i++)
        {
            using var outra = InstanciaUnica.Adquirir(id);
            Assert.True(outra.AtivarPrimeira(TimeSpan.FromSeconds(5)));
        }

        Assert.True(tres.Wait(Limite));
        Assert.Equal(3, contagem);
    }

    [Fact]
    public void Excecao_no_tratador_nao_derruba_o_servidor()
    {
        var id = NovoIdentificador();
        using var primeira = InstanciaUnica.Adquirir(id);
        using var segundaVez = new ManualResetEventSlim();
        var chamadas = 0;
        primeira.AtivacaoSolicitada += (_, _) =>
        {
            if (Interlocked.Increment(ref chamadas) == 1)
            {
                throw new InvalidOperationException("falha proposital");
            }

            segundaVez.Set();
        };

        using (var a = InstanciaUnica.Adquirir(id))
        {
            a.AtivarPrimeira(TimeSpan.FromSeconds(5));
        }

        using var b = InstanciaUnica.Adquirir(id);
        Assert.True(b.AtivarPrimeira(TimeSpan.FromSeconds(5)));
        Assert.True(segundaVez.Wait(Limite));
    }

    [Fact]
    public void Sem_primeira_ativa_AtivarPrimeira_falha_dentro_do_limite()
    {
        var id = NovoIdentificador();
        using var primeira = InstanciaUnica.Adquirir(id);
        using var segunda = InstanciaUnica.Adquirir(id);
        primeira.Dispose();

        var relogio = Stopwatch.StartNew();
        var entregue = segunda.AtivarPrimeira(TimeSpan.FromMilliseconds(500));

        Assert.False(entregue);
        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Ao_liberar_a_primeira_uma_nova_instancia_vira_a_primeira()
    {
        var id = NovoIdentificador();
        var primeira = InstanciaUnica.Adquirir(id);
        primeira.Dispose();

        using var nova = InstanciaUnica.Adquirir(id);

        Assert.True(nova.EhPrimeira);
    }

    [Fact]
    public void Identificadores_diferentes_nao_se_afetam()
    {
        using var a = InstanciaUnica.Adquirir(NovoIdentificador());
        using var b = InstanciaUnica.Adquirir(NovoIdentificador());

        Assert.True(a.EhPrimeira);
        Assert.True(b.EhPrimeira);
    }

    [Theory]
    [InlineData("")]
    [InlineData("com espaco")]
    [InlineData(@"Global\nome")]
    [InlineData("a/b")]
    public void Identificador_invalido_e_recusado(string id)
    {
        Assert.Throws<ArgumentException>(() => InstanciaUnica.Adquirir(id));
    }

    [Fact]
    public void Identificador_do_usuario_e_estavel_sem_expor_nome_ou_SID()
    {
        var id = IdentificadorDeInstancia.ParaUsuarioAtual();

        Assert.Equal(id, IdentificadorDeInstancia.ParaUsuarioAtual());
        Assert.StartsWith("ALEXANDRIA-", id, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.UserName, id, StringComparison.OrdinalIgnoreCase);
        Assert.Matches("^ALEXANDRIA-[0-9a-f]{16}$", id);
    }

    // ---- Processos reais ----

    private static Process IniciarSonda(string identificador)
    {
        var processo = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { LocalizarSonda(), identificador },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        return processo ?? throw new InvalidOperationException("Nao foi possivel iniciar a sonda.");
    }

    private static string LocalizarSonda()
    {
        // ...\tests\Alexandria.Infrastructure.Tests\bin\<cfg>\<tfm>\  ->  ...\tests\Alexandria.Sonda\bin\<cfg>\<tfm>\
        var baseDir = AppContext.BaseDirectory;
        var sonda = baseDir.Replace(
            Path.DirectorySeparatorChar + "Alexandria.Infrastructure.Tests" + Path.DirectorySeparatorChar,
            Path.DirectorySeparatorChar + "Alexandria.Sonda" + Path.DirectorySeparatorChar,
            StringComparison.Ordinal);
        var dll = Path.Combine(sonda, "Alexandria.Sonda.dll");
        Assert.True(File.Exists(dll), "Sonda nao compilada: " + dll);
        return dll;
    }

    private static string LerLinha(Process processo)
    {
        var tarefa = processo.StandardOutput.ReadLineAsync();
        Assert.True(tarefa.Wait(Limite), "A sonda nao respondeu a tempo.");
        return tarefa.Result ?? "<fim da saida>";
    }

    [Fact]
    public void Processo_real_segunda_instancia_ativa_a_primeira_e_encerra()
    {
        var id = NovoIdentificador();
        using var primeira = InstanciaUnica.Adquirir(id);
        using var recebido = new ManualResetEventSlim();
        primeira.AtivacaoSolicitada += (_, _) => recebido.Set();

        using var sonda = IniciarSonda(id);
        var resposta = LerLinha(sonda);
        var saiu = sonda.WaitForExit(Limite);

        Assert.True(primeira.EhPrimeira);
        Assert.Equal("SEGUNDA ativou=True", resposta);
        Assert.True(saiu, "A segunda instancia deveria ter encerrado.");
        Assert.Equal(0, sonda.ExitCode);
        Assert.True(recebido.Wait(Limite), "A primeira instancia nao foi ativada.");
    }

    [Fact]
    public void Processo_real_primeira_e_ativada_por_uma_segunda_deste_processo()
    {
        var id = NovoIdentificador();
        using var sonda = IniciarSonda(id);
        Assert.Equal("PRIMEIRA", LerLinha(sonda));

        using var daqui = InstanciaUnica.Adquirir(id);
        var entregue = daqui.AtivarPrimeira(TimeSpan.FromSeconds(10));
        var resposta = LerLinha(sonda);

        Assert.False(daqui.EhPrimeira);
        Assert.True(entregue);
        Assert.Equal("ATIVADA", resposta);

        sonda.StandardInput.WriteLine();
        Assert.True(sonda.WaitForExit(Limite));
    }

    [Fact]
    public void Processo_real_encerrado_libera_o_mutex()
    {
        var id = NovoIdentificador();
        using var sonda = IniciarSonda(id);
        Assert.Equal("PRIMEIRA", LerLinha(sonda));
        sonda.Kill(entireProcessTree: true);
        Assert.True(sonda.WaitForExit(Limite));

        using var nova = InstanciaUnica.Adquirir(id);

        Assert.True(nova.EhPrimeira);
    }
}
