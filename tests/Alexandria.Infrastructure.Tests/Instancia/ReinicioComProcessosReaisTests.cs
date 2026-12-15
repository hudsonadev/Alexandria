using System.Diagnostics;
using Alexandria.Infrastructure.Instancia;

namespace Alexandria.Infrastructure.Tests.Instancia;

/// <summary>
/// O contrato de mutex do reinicio (E6-4/E6-5) provado com PROCESSOS REAIS, mas so com o Alexandria.Sonda (processo de console inofensivo que
/// existe para isso): nenhuma janela e o executavel do aplicativo NUNCA e iniciado. O "aplicativo antigo" e uma Sonda que segura a instancia
/// unica; o reiniciador de producao (<see cref="ReiniciadorDoApp"/> + <see cref="IniciadorDeProcessoDoWindows"/>) inicia o "novo", que espera
/// o antigo terminar antes de adquirir a instancia unica.
/// </summary>
public sealed class ReinicioComProcessosReaisTests : IDisposable
{
    private static readonly TimeSpan Limite = TimeSpan.FromSeconds(20);
    private readonly RaizTemporaria _raiz = new();
    private readonly List<int> _processosCriados = [];

    public ReinicioComProcessosReaisTests() => Directory.CreateDirectory(_raiz.Caminho);

    public void Dispose()
    {
        // So encerra o que ESTE teste criou, por id, e so se ainda vivo.
        foreach (var id in _processosCriados)
        {
            try
            {
                using var processo = Process.GetProcessById(id);
                if (!processo.HasExited)
                {
                    processo.Kill(entireProcessTree: true);
                    processo.WaitForExit(5000);
                }
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // ja terminou
            }
        }

        _raiz.Dispose();
    }

    private static string LocalizarSonda()
    {
        var sonda = AppContext.BaseDirectory.Replace(
            Path.DirectorySeparatorChar + "Alexandria.Infrastructure.Tests" + Path.DirectorySeparatorChar,
            Path.DirectorySeparatorChar + "Alexandria.Sonda" + Path.DirectorySeparatorChar,
            StringComparison.Ordinal);
        var dll = Path.Combine(sonda, "Alexandria.Sonda.dll");
        Assert.True(File.Exists(dll), "Sonda nao compilada: " + dll);
        return dll;
    }

    private Process IniciarAntigaComoPrimeira(string identificador)
    {
        var processo = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { LocalizarSonda(), identificador },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        }) ?? throw new InvalidOperationException("Nao foi possivel iniciar a sonda.");
        _processosCriados.Add(processo.Id);
        var linha = processo.StandardOutput.ReadLineAsync();
        Assert.True(linha.Wait(Limite), "A sonda nao respondeu a tempo.");
        Assert.Equal("PRIMEIRA", linha.Result);
        return processo;
    }

    private static string Sinais(string raiz, string nome) => Path.Combine(raiz, nome);

    // O processo da sonda ainda pode estar escrevendo o sinal quando o teste o enxerga: le compartilhando e repete por pouco tempo.
    private static string LerSinal(string caminho)
    {
        for (var tentativa = 0; ; tentativa++)
        {
            try
            {
                using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var leitor = new StreamReader(fluxo);
                return leitor.ReadToEnd();
            }
            catch (IOException) when (tentativa < 50)
            {
                Thread.Sleep(20);
            }
        }
    }

    private static bool Esperar(Func<bool> condicao, TimeSpan limite)
    {
        var relogio = Stopwatch.StartNew();
        while (relogio.Elapsed < limite)
        {
            if (condicao())
            {
                return true;
            }

            Thread.Sleep(25);
        }

        return condicao();
    }

    private static ReiniciadorDoApp ReiniciadorDeProducao(string sinais, string identificador, int idDoAntigo) =>
        new(new IniciadorDeProcessoDoWindows(), new ComandoDoApp("dotnet", [LocalizarSonda(), "--reiniciada", identificador, sinais]), new Dictionary<string, string?>(), idDoAntigo);

    private int RegistrarFilho(string sinais)
    {
        Assert.True(Esperar(() => File.Exists(Sinais(sinais, "pid.txt")) && LerSinal(Sinais(sinais, "pid.txt")).Length > 0, Limite), "O processo novo nao iniciou.");
        var id = int.Parse(LerSinal(Sinais(sinais, "pid.txt")));
        _processosCriados.Add(id);
        return id;
    }

    [Fact]
    public void O_novo_processo_so_adquire_a_instancia_unica_depois_de_o_antigo_terminar_e_vira_a_primeira()
    {
        var id = "ALEXANDRIA-teste-reinicio-" + Guid.NewGuid().ToString("N");
        var sinais = Path.Combine(_raiz.Caminho, "sinais");
        using var antigo = IniciarAntigaComoPrimeira(id);

        var r = ReiniciadorDeProducao(sinais, id, antigo.Id).Reiniciar();

        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        var idDoNovo = RegistrarFilho(sinais);
        Assert.NotEqual(antigo.Id, idDoNovo);
        Assert.True(Esperar(() => File.Exists(Sinais(sinais, "iniciou.txt")), Limite));
        Assert.Equal(antigo.Id.ToString(), LerSinal(Sinais(sinais, "iniciou.txt"))); // recebeu o id do antigo pelo ambiente

        // Enquanto o antigo vive e segura a instancia, o novo ESPERA: nao adquire, nao vira "segunda instancia".
        Thread.Sleep(2000);
        Assert.False(File.Exists(Sinais(sinais, "resultado.txt")), "o novo nao deveria ter adquirido a instancia com o antigo vivo");

        // O antigo termina (como o aplicativo faz apos Reiniciar com sucesso): so entao o novo adquire, e como PRIMEIRA.
        antigo.StandardInput.WriteLine();
        Assert.True(antigo.WaitForExit((int)Limite.TotalMilliseconds), "O antigo deveria ter encerrado.");
        Assert.True(Esperar(() => File.Exists(Sinais(sinais, "resultado.txt")), Limite), "O novo nao adquiriu a instancia depois que o antigo saiu.");
        Assert.Equal("PRIMEIRA", LerSinal(Sinais(sinais, "resultado.txt")));

        File.WriteAllText(Sinais(sinais, "sair"), "");
        using var novo = Process.GetProcessById(idDoNovo);
        Assert.True(novo.WaitForExit((int)Limite.TotalMilliseconds));
    }

    [Fact]
    public void Controle_sem_o_id_do_processo_anterior_o_novo_nao_espera_e_vira_segunda_instancia_com_o_antigo_vivo()
    {
        // Prova que o teste acima discrimina: sem a espera, o processo novo se enxerga como "segunda instancia" e o usuario ficaria sem app.
        var id = "ALEXANDRIA-teste-reinicio-" + Guid.NewGuid().ToString("N");
        var sinais = Path.Combine(_raiz.Caminho, "sinais-controle");
        using var antigo = IniciarAntigaComoPrimeira(id);
        var inicio = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { LocalizarSonda(), "--reiniciada", id, sinais },
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        inicio.Environment.Remove(EsperaDoReinicio.VariavelDoProcessoAnterior);
        using var novo = Process.Start(inicio)!;
        _processosCriados.Add(novo.Id);

        Assert.True(Esperar(() => File.Exists(Sinais(sinais, "resultado.txt")), Limite));
        Assert.Equal("SEGUNDA", LerSinal(Sinais(sinais, "resultado.txt")));
        Assert.Equal("sem-pid", LerSinal(Sinais(sinais, "iniciou.txt")));

        File.WriteAllText(Sinais(sinais, "sair"), "");
        Assert.True(novo.WaitForExit((int)Limite.TotalMilliseconds));
        antigo.StandardInput.WriteLine();
        Assert.True(antigo.WaitForExit((int)Limite.TotalMilliseconds));
    }

    [Fact]
    public void O_reiniciador_de_producao_com_executavel_inexistente_falha_sem_iniciar_nada()
    {
        var iniciador = new IniciadorDeProcessoDoWindows();
        var reiniciador = new ReiniciadorDoApp(
            iniciador, new ComandoDoApp(Path.Combine(_raiz.Caminho, "nao-existe", "Alexandria.Desktop.exe"), []), new Dictionary<string, string?>(), Environment.ProcessId);

        var r = reiniciador.Reiniciar();

        Assert.True(r.Falhou);
        Assert.Equal("restauracao_reinicio_falhou", r.Erro.Codigo.Valor);
        Assert.DoesNotContain(_raiz.Caminho, r.Erro.Mensagem);
    }
}
