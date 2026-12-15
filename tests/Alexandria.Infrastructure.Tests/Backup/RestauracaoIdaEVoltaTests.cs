using System.Diagnostics;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Catalogo;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Ida e volta com o backup do E6-1/E6-2: criar -> inspecionar (contagens iguais) -> preparar (banco e PDFs identicos por hash). Os 16 livros
/// reais entram por COPIAS (livros/ nunca e origem direta nem destino: o hash da amostra e conferido antes e depois).
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class RestauracaoIdaEVoltaTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly AmbienteDeBackup _ambiente = new();

    public RestauracaoIdaEVoltaTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    private async Task AssertIdaEVoltaAsync(InfoBackup backup, string rotulo, IReadOnlyCollection<string>? hashesEsperados = null)
    {
        var inspecao = await RestauracaoDeTeste.Inspetor(_ambiente).ExecutarAsync(backup.CaminhoDoArquivo, CancellationToken.None);
        Assert.True(inspecao.Sucesso, inspecao.Sucesso ? "" : inspecao.Erro.Mensagem);
        Assert.Equal(backup.Contagens, inspecao.Valor.Contagens);
        Assert.Equal(backup.Contagens, inspecao.Valor.ContagensAtuais);
        Assert.Equal(backup.PdfsNoPacote, inspecao.Valor.PdfsNoPacote);

        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var cronometro = Stopwatch.StartNew();
        var r = await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(backup.CaminhoDoArquivo, null, CancellationToken.None);
        cronometro.Stop();
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        var p = r.Valor;
        var megas = p.BytesExtraidos / 1024.0 / 1024;
        _saida.WriteLine($"{rotulo}: preparo de {megas:F1} MB em {cronometro.Elapsed.TotalSeconds:F2} s ({megas / Math.Max(cronometro.Elapsed.TotalSeconds, 0.001):F0} MB/s), {p.Arquivos.Count} arquivos, pacote de {backup.TamanhoEmBytes / 1024.0 / 1024:F1} MB");

        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), "dados\\");
        Assert.Equal(backup.Contagens, p.Contagens);
        Assert.Equal(backup.PdfsNoPacote, p.Arquivos.Count - 1);
        foreach (var arquivo in p.Arquivos.Where(a => a.CaminhoRelativo != "alexandria.db"))
        {
            var naArea = Path.Combine(p.PastaDeDados, arquivo.CaminhoRelativo.Replace('/', Path.DirectorySeparatorChar));
            var original = Path.Combine(_ambiente.Pastas.Dados, arquivo.CaminhoRelativo.Replace('/', Path.DirectorySeparatorChar));
            Assert.Equal(GuardaDaAmostra.CalcularSha256(original), GuardaDaAmostra.CalcularSha256(naArea));
        }

        if (hashesEsperados is not null)
        {
            Assert.Equal(
                hashesEsperados.Order(StringComparer.Ordinal),
                p.Arquivos.Where(a => a.CaminhoRelativo != "alexandria.db").Select(a => a.Sha256).Order(StringComparer.Ordinal));
        }

        // O banco da area abre no SQLite e tem as mesmas linhas do vivo (que, sem escrita no meio, nao mudou).
        var bancoDaArea = Path.Combine(p.PastaDeDados, "alexandria.db");
        using (var copia = PacoteLidoDeFormaIndependente.AbrirPuro(bancoDaArea, somenteLeitura: true))
        {
            Assert.Equal(p.Contagens.Livros, PacoteLidoDeFormaIndependente.Escalar(copia, "SELECT count(*) FROM book"));
            Assert.Equal(p.Contagens.Notas, PacoteLidoDeFormaIndependente.Escalar(copia, "SELECT count(*) FROM note"));
        }

        Assert.Equal([p.PastaDaArea], Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        Directory.Delete(p.PastaDaArea, recursive: true);
    }

    [FatoSeAmostra]
    public async Task Os_16_livros_da_amostra_voltam_identicos_pelo_preparo_e_a_amostra_fica_intacta()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        var importar = _ambiente.Biblioteca.Importar();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var copia = Path.Combine(_ambiente.Biblioteca.Disco.Origens, entrada.Nome);
            File.Copy(Path.Combine(_amostra.Pasta, entrada.Nome), copia);
            Assert.True((await importar.ExecutarAsync(copia, CancellationToken.None)).Sucesso, entrada.Nome);
            File.Delete(copia);
        }

        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(16, livros.Count);
        _ambiente.Biblioteca.SemearDependentes(livros[0], destaques: 5, notasSoltas: 3, marcadores: 4, paginas: 20);
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);
        Assert.True(backup.Sucesso);

        await AssertIdaEVoltaAsync(backup.Valor, "AMOSTRA (16 livros)", _amostra.Manifesto.Arquivos.Select(a => a.Sha256).ToList());

        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [Fact]
    public async Task Biblioteca_vazia_volta()
    {
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        await AssertIdaEVoltaAsync(backup.Valor, "VAZIA");
    }

    [Fact]
    public async Task Um_livro_com_dependentes_volta()
    {
        _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroAsync("Unico", 250_000), destaques: 3, notasSoltas: 2, marcadores: 2, paginas: 5);
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        await AssertIdaEVoltaAsync(backup.Valor, "UM LIVRO");
    }

    [Fact]
    public async Task Um_PDF_de_100_MB_e_extraido_e_conferido_com_vazao_medida()
    {
        var origem = Path.Combine(_ambiente.Biblioteca.Disco.Origens, "grande.pdf");
        AmbienteDeBackup.EscreverPdfSintetico(origem, 100L * 1024 * 1024, semente: 9);
        _ambiente.Biblioteca.SemearDependentes(await _ambiente.SemearLivroDeArquivoAsync(origem, "Grande", "grande.pdf"));
        File.Delete(origem);
        var backup = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, null, CancellationToken.None);

        await AssertIdaEVoltaAsync(backup.Valor, "100 MB");
    }
}
