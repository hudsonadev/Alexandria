using System.IO;
using Alexandria.Application.Capas;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Composicao;

/// <summary>
/// Limpeza do cache de capas na partida (1.1.0): apaga as miniaturas de PDFs que nao estao mais na biblioteca (varredura de orfaos) e os bitmaps temporarios que um
/// extrator morto deixou. Em segundo plano, melhor esforco: nunca atrasa a janela nem derruba o aplicativo.
/// </summary>
internal sealed class ManutencaoDasCapasNaPartida
{
    /// <summary>Subpasta de <see cref="PastasDoAplicativo.Temporaria"/> onde o extrator grava o bitmap de cada capa (apagado ao fim de cada geracao).</summary>
    public const string PastaDosBitmaps = "capas";

    private readonly IServicoDeCapas _capas;
    private readonly PastasDoAplicativo _pastas;
    private readonly ILogger<ManutencaoDasCapasNaPartida> _log;

    public ManutencaoDasCapasNaPartida(IServicoDeCapas capas, PastasDoAplicativo pastas, ILogger<ManutencaoDasCapasNaPartida> log)
    {
        _capas = capas ?? throw new ArgumentNullException(nameof(capas));
        _pastas = pastas ?? throw new ArgumentNullException(nameof(pastas));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public static string PastaDosBitmapsEm(PastasDoAplicativo pastas) => Path.Combine(pastas.Temporaria, PastaDosBitmaps);

    /// <summary>Volta na hora; o trabalho roda em segundo plano. O <see cref="Task"/> devolvido so serve aos testes.</summary>
    public Task Iniciar() => Task.Run(ExecutarAsync);

    internal async Task ExecutarAsync()
    {
        try
        {
            LimparBitmapsAbandonados();
            var apagados = await _capas.VarrerOrfaosAsync(CancellationToken.None).ConfigureAwait(false);
            if (apagados > 0)
            {
                _log.LogInformation("Capas: {Quantidade} miniaturas de PDFs que sairam da biblioteca foram apagadas do cache.", apagados);
            }
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "Capas: a limpeza do cache na partida falhou.");
        }
    }

    private void LimparBitmapsAbandonados()
    {
        var pasta = PastaDosBitmapsEm(_pastas);
        if (!Directory.Exists(pasta))
        {
            return;
        }

        foreach (var arquivo in Directory.EnumerateFiles(pasta, "capa-*.bmp"))
        {
            try
            {
                File.Delete(arquivo);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Em uso ou sem permissao: fica para a proxima partida.
            }
        }
    }
}
