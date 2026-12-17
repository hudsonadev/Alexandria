using System.IO;
using Alexandria.Application.Capas;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Capas;

/// <summary>Limpeza das capas na partida: varre orfaos do cache e bitmaps temporarios de um extrator morto; falha nunca sobe.</summary>
public sealed class ManutencaoDasCapasNaPartidaTests : IDisposable
{
    private readonly RaizTemporaria _raiz = new();
    private readonly PastasDoAplicativo _pastas;

    public ManutencaoDasCapasNaPartidaTests()
    {
        _pastas = new PastasDoAplicativo(_raiz.Caminho);
        _pastas.GarantirCriadas();
    }

    public void Dispose() => _raiz.Dispose();

    private sealed class ServicoFalso : IServicoDeCapas
    {
        public int Varreduras { get; private set; }

        public Exception? Falha { get; init; }

        public event EventHandler<CapaProntaEventArgs>? CapaPronta { add { } remove { } }

        public Task<CapaDoCache> ObterAsync(LivroId id, CancellationToken ct) => throw new NotSupportedException();

        public Task<int> VarrerOrfaosAsync(CancellationToken ct)
        {
            Varreduras++;
            return Falha is null ? Task.FromResult(3) : Task.FromException<int>(Falha);
        }
    }

    [Fact]
    public async Task Apaga_bitmaps_abandonados_e_pede_a_varredura_sem_tocar_em_outros_arquivos()
    {
        var pasta = ManutencaoDasCapasNaPartida.PastaDosBitmapsEm(_pastas);
        Directory.CreateDirectory(pasta);
        File.WriteAllBytes(Path.Combine(pasta, "capa-abc.bmp"), [1]);
        File.WriteAllBytes(Path.Combine(pasta, "capa-def.bmp"), [1]);
        File.WriteAllBytes(Path.Combine(pasta, "outra-coisa.txt"), [1]);
        var servico = new ServicoFalso();

        await new ManutencaoDasCapasNaPartida(servico, _pastas, NullLogger<ManutencaoDasCapasNaPartida>.Instance).Iniciar();

        Assert.Equal(1, servico.Varreduras);
        Assert.Equal(["outra-coisa.txt"], Directory.GetFiles(pasta).Select(f => Path.GetFileName(f)).ToList());
    }

    [Fact]
    public async Task Sem_a_pasta_de_bitmaps_so_varre()
    {
        var servico = new ServicoFalso();

        await new ManutencaoDasCapasNaPartida(servico, _pastas, NullLogger<ManutencaoDasCapasNaPartida>.Instance).Iniciar();

        Assert.Equal(1, servico.Varreduras);
    }

    [Fact]
    public async Task Falha_na_varredura_e_engolida()
    {
        var servico = new ServicoFalso { Falha = new IOException("disco sumiu") };

        var tarefa = new ManutencaoDasCapasNaPartida(servico, _pastas, NullLogger<ManutencaoDasCapasNaPartida>.Instance).Iniciar();

        await tarefa; // nao lanca
        Assert.Equal(1, servico.Varreduras);
    }

    [Fact]
    public async Task Bitmap_preso_por_outro_processo_nao_impede_a_varredura()
    {
        var pasta = ManutencaoDasCapasNaPartida.PastaDosBitmapsEm(_pastas);
        Directory.CreateDirectory(pasta);
        var preso = Path.Combine(pasta, "capa-preso.bmp");
        await using var fluxo = new FileStream(preso, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        var servico = new ServicoFalso();

        await new ManutencaoDasCapasNaPartida(servico, _pastas, NullLogger<ManutencaoDasCapasNaPartida>.Instance).Iniciar();

        Assert.Equal(1, servico.Varreduras);
        Assert.True(File.Exists(preso));
    }

    [Fact]
    public void Construtor_recusa_nulos()
    {
        Assert.Throws<ArgumentNullException>(() => new ManutencaoDasCapasNaPartida(null!, _pastas, NullLogger<ManutencaoDasCapasNaPartida>.Instance));
        Assert.Throws<ArgumentNullException>(() => new ManutencaoDasCapasNaPartida(new ServicoFalso(), null!, NullLogger<ManutencaoDasCapasNaPartida>.Instance));
        Assert.Throws<ArgumentNullException>(() => new ManutencaoDasCapasNaPartida(new ServicoFalso(), _pastas, null!));
    }
}
