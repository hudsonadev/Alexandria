using System.Diagnostics;
using Alexandria.Infrastructure.Extracao;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>Localiza e monta os executaveis que os testes de extracao iniciam como processo.</summary>
internal static class ExecutaveisDeTeste
{
    /// <summary>Alexandria.Extractor.exe real, copiado para extractor\ ao lado dos testes (ver o csproj).</summary>
    public static string Extractor { get; } = Verificar(Path.Combine(AppContext.BaseDirectory, "extractor", "Alexandria.Extractor.exe"));

    /// <summary>Sonda (extrator de mentira), ...\tests\Alexandria.Sonda\bin\&lt;cfg&gt;\&lt;tfm&gt;\Alexandria.Sonda.exe.</summary>
    public static string Sonda { get; } = Verificar(Path.Combine(
        AppContext.BaseDirectory.Replace(
            Path.DirectorySeparatorChar + "Alexandria.Infrastructure.Tests" + Path.DirectorySeparatorChar,
            Path.DirectorySeparatorChar + "Alexandria.Sonda" + Path.DirectorySeparatorChar,
            StringComparison.Ordinal),
        "Alexandria.Sonda.exe"));

    public static ExtratorEmProcessoSeparado ClienteReal(TimeSpan? prazo = null) =>
        new(new OpcoesDoExtrator(Extractor) with { TempoLimite = prazo ?? TimeSpan.FromSeconds(60) });

    public static ExtratorEmProcessoSeparado ClienteFalso(
        TimeSpan? prazo = null, long? limiteDeMemoria = null, params string[] argumentos) =>
        new(new OpcoesDoExtrator(Sonda)
        {
            Argumentos = argumentos,
            TempoLimite = prazo ?? TimeSpan.FromSeconds(30),
            LimiteDeMemoriaBytes = limiteDeMemoria ?? OpcoesDoExtrator.LimiteDeMemoriaPadraoBytes,
        });

    /// <summary>Cliente que fala com a Sonda no modo extrair: <paramref name="silencio"/> e o prazo sem mensagem nova; <paramref name="total"/>, o da chamada inteira.</summary>
    public static ExtratorEmProcessoSeparado ClienteFalsoDeExtracao(TimeSpan? silencio = null, TimeSpan? total = null, params string[] argumentos) =>
        new(new OpcoesDoExtrator(Sonda)
        {
            Argumentos = argumentos,
            TempoLimite = silencio ?? TimeSpan.FromSeconds(30),
            TempoTotalDaExtracao = total ?? TimeSpan.FromMinutes(5),
        });

    public static bool ProcessoVivo(int pid)
    {
        try
        {
            using var processo = Process.GetProcessById(pid);
            return !processo.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static async Task<bool> EsperarAsync(Func<bool> condicao, TimeSpan limite)
    {
        var fim = DateTime.UtcNow + limite;
        while (DateTime.UtcNow < fim)
        {
            if (condicao())
            {
                return true;
            }

            await Task.Delay(50);
        }

        return condicao();
    }

    private static string Verificar(string caminho) =>
        File.Exists(caminho) ? caminho : throw new FileNotFoundException("Executavel de teste nao compilado: " + caminho);
}
