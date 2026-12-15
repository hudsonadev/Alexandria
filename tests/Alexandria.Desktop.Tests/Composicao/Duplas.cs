using Alexandria.Desktop.Composicao;

namespace Alexandria.Desktop.Tests.Composicao;

internal sealed class AvisoGravador : IAvisoDeInicializacao
{
    public List<FalhaDePartida> Falhas { get; } = [];

    public List<bool> FalhasGerais { get; } = [];

    public void MostrarFalha(FalhaDePartida falha) => Falhas.Add(falha);

    public void MostrarFalhaGeral(bool encerra) => FalhasGerais.Add(encerra);
}

internal sealed class WebView2Falso(string? versao) : IVerificadorDeWebView2
{
    public int Consultas { get; private set; }

    public string? VersaoInstalada()
    {
        Consultas++;
        return versao;
    }
}

internal sealed class RaizTemporaria : IDisposable
{
    public RaizTemporaria() =>
        Caminho = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N"));

    public string Caminho { get; }

    public static string NovoIdentificador() => "ALEXANDRIA-teste-" + Guid.NewGuid().ToString("N");

    public OpcoesDePartida Opcoes(string? identificador = null) => new(Caminho, identificador ?? NovoIdentificador());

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
            // Limpeza de melhor esforco.
        }
    }
}
