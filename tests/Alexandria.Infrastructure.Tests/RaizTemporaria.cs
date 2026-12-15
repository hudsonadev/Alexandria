namespace Alexandria.Infrastructure.Tests;

/// <summary>Pasta raiz temporaria unica por teste (nunca o LocalAppData real).</summary>
internal sealed class RaizTemporaria : IDisposable
{
    public RaizTemporaria()
    {
        Caminho = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N"));
    }

    public string Caminho { get; }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Caminho))
            {
                Directory.Delete(Caminho, recursive: true);
            }
        }
        catch (IOException)
        {
            // Limpeza de melhor esforco: o arquivo pode estar preso por antivirus; a pasta e temporaria.
        }
    }
}
