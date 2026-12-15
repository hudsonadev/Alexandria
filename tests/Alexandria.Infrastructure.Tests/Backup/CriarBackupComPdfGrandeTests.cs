using System.Diagnostics;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Tests.Catalogo;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>PDF de ~100 MB: o backup e em fluxo (nunca o arquivo inteiro na memoria). Mede tempo e pico de memoria e os registra.</summary>
public sealed class CriarBackupComPdfGrandeTests : IDisposable
{
    private const long TamanhoDoPdf = 100L * 1024 * 1024;
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly ITestOutputHelper _saida;

    public CriarBackupComPdfGrandeTests(ITestOutputHelper saida) => _saida = saida;

    public void Dispose() => _ambiente.Dispose();

    [Fact]
    public async Task Livro_de_100_MB_e_lido_e_gravado_em_blocos_e_volta_identico()
    {
        var origem = Path.Combine(_ambiente.Biblioteca.Disco.Origens, "grande.pdf");
        AmbienteDeBackup.EscreverPdfSintetico(origem, TamanhoDoPdf, semente: 42);
        var livro = await _ambiente.SemearLivroDeArquivoAsync(origem, "Livro enorme", "grande.pdf");
        File.Delete(origem);
        _ambiente.Biblioteca.SemearDependentes(livro);

        FluxoSonda? leitura = null, escrita = null;
        var opcoes = new OpcoesDoBackup
        {
            AbrirPdf = c => leitura = new FluxoSonda(new FileStream(c, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan | FileOptions.Asynchronous)),
            CriarSaida = c => escrita = new FluxoSonda(new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024)),
        };
        var criar = _ambiente.Criar(opcoes);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var processo = Process.GetCurrentProcess();
        var gerenciadoAntes = GC.GetTotalMemory(true);
        processo.Refresh();
        var privadoAntes = processo.PrivateMemorySize64;
        var alocadoAntes = GC.GetTotalAllocatedBytes(precise: true);
        long picoGerenciado = gerenciadoAntes, picoPrivado = privadoAntes;
        var parar = false;
        var amostrador = Task.Run(() =>
        {
            using var p = Process.GetCurrentProcess();
            while (!Volatile.Read(ref parar))
            {
                picoGerenciado = Math.Max(picoGerenciado, GC.GetTotalMemory(false));
                p.Refresh();
                picoPrivado = Math.Max(picoPrivado, p.PrivateMemorySize64);
                Thread.Sleep(5);
            }
        });

        var cronometro = Stopwatch.StartNew();
        var resultado = await criar.ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        cronometro.Stop();
        Volatile.Write(ref parar, true);
        await amostrador;
        var alocado = GC.GetTotalAllocatedBytes(precise: true) - alocadoAntes;

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        var tamanhoDoZip = new FileInfo(resultado.Valor.CaminhoDoArquivo).Length;
        _saida.WriteLine($"PDF de {TamanhoDoPdf / 1024 / 1024} MB: backup em {cronometro.Elapsed.TotalSeconds:F2} s ({TamanhoDoPdf / 1024.0 / 1024 / cronometro.Elapsed.TotalSeconds:F0} MB/s); ZIP {tamanhoDoZip / 1024.0 / 1024:F1} MB");
        _saida.WriteLine($"memoria: gerenciada +{(picoGerenciado - gerenciadoAntes) / 1024.0 / 1024:F1} MB no pico; privada do processo +{(picoPrivado - privadoAntes) / 1024.0 / 1024:F1} MB no pico; alocado no total {alocado / 1024.0 / 1024:F1} MB");
        _saida.WriteLine($"maior leitura {leitura!.MaiorLeitura / 1024} KiB; maior escrita {escrita!.MaiorEscrita / 1024} KiB");

        // Em fluxo: o pedido de leitura e o de escrita sao blocos, nao o arquivo.
        Assert.True(leitura.BytesLidos >= TamanhoDoPdf, "o PDF inteiro foi lido");
        Assert.True(leitura.MaiorLeitura <= 256 * 1024, $"maior leitura {leitura.MaiorLeitura}");
        Assert.True(escrita.MaiorEscrita <= 1024 * 1024, $"maior escrita {escrita.MaiorEscrita}");

        // O total alocado no processo fica abaixo do tamanho do PDF (com 100 MB na memoria seria >= 100 MB so no buffer).
        // Limite folgado porque os testes rodam em paralelo no mesmo processo.
        Assert.True(picoGerenciado - gerenciadoAntes < TamanhoDoPdf, "o pico de memoria gerenciada passou do tamanho do PDF");

        // Volta identica, lida de forma independente.
        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, resultado.Valor, Path.Combine(_ambiente.Raiz, "trabalho"));
    }
}
