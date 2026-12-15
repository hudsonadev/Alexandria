using System.Diagnostics;
using Alexandria.Infrastructure.Extracao;

namespace Alexandria.Infrastructure.Tests.Extracao;

public sealed class JobObjectDoWindowsTests
{
    [Fact]
    public async Task Fechar_o_job_mata_o_processo_atribuido()
    {
        using var processo = Dormir();
        var job = JobObjectDoWindows.Criar(0);
        job.Atribuir(processo);
        Assert.False(processo.HasExited);

        job.Dispose();

        await processo.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(processo.HasExited);
    }

    [Fact]
    public async Task Terminar_mata_o_processo_e_pode_ser_chamado_de_novo_ou_depois_do_dispose()
    {
        using var processo = Dormir();
        var job = JobObjectDoWindows.Criar(256L * 1024 * 1024);
        job.Atribuir(processo);

        job.Terminar();
        job.Terminar();
        await processo.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        job.Dispose();
        job.Terminar();

        Assert.True(processo.HasExited);
    }

    [Fact]
    public async Task Processo_fora_do_job_nao_e_afetado()
    {
        using var dentro = Dormir();
        using var fora = Dormir();
        var job = JobObjectDoWindows.Criar(0);
        job.Atribuir(dentro);

        job.Dispose();
        await dentro.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(fora.HasExited);
        fora.Kill();
    }

    private static Process Dormir() =>
        Process.Start(new ProcessStartInfo(ExecutaveisDeTeste.Sonda, ["--falso-dormir"]) { UseShellExecute = false, CreateNoWindow = true })!;
}
