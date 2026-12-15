using System.Diagnostics;
using Alexandria.Infrastructure.Instancia;

namespace Alexandria.Sonda;

/// <summary>O lado "novo processo" do reinicio da restauracao (E6-5), usando o mesmo codigo de producao (<see cref="EsperaDoReinicio"/> e <see cref="InstanciaUnica"/>).</summary>
internal static class ReiniciadaNoProcesso
{
    public static int Executar(string identificador, string pastaDeSinais)
    {
        Directory.CreateDirectory(pastaDeSinais);
        File.WriteAllText(Path.Combine(pastaDeSinais, "pid.txt"), Environment.ProcessId.ToString());
        var anterior = EsperaDoReinicio.LerProcessoAnterior(Environment.GetEnvironmentVariable, Environment.ProcessId);
        File.WriteAllText(Path.Combine(pastaDeSinais, "iniciou.txt"), anterior?.ToString() ?? "sem-pid");
        if (anterior is { } pid)
        {
            EsperaDoReinicio.Aguardar(pid, EsperaDoReinicio.LimitePadrao);
        }

        using var instancia = InstanciaUnica.Adquirir(identificador);
        File.WriteAllText(Path.Combine(pastaDeSinais, "resultado.txt"), instancia.EhPrimeira ? "PRIMEIRA" : "SEGUNDA");

        var relogio = Stopwatch.StartNew();
        while (!File.Exists(Path.Combine(pastaDeSinais, "sair")) && relogio.Elapsed < TimeSpan.FromSeconds(60))
        {
            Thread.Sleep(50);
        }

        return 0;
    }
}
