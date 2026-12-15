using System.Diagnostics;
using System.IO.Compression;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Catalogo;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Os 16 livros reais da amostra, importados de COPIAS em pasta temporaria (livros/ nunca e origem direta nem destino: o fixture confere
/// os SHA-256 contra tests/fixtures/amostra-manifesto.json antes e depois), viram um pacote que volta identico.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class CriarBackupDaAmostraTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly AmbienteDeBackup _ambiente = new();

    public CriarBackupDaAmostraTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    private async Task ImportarCopiasAsync()
    {
        var importar = _ambiente.Biblioteca.Importar();
        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var copia = Path.Combine(_ambiente.Biblioteca.Disco.Origens, entrada.Nome);
            File.Copy(Path.Combine(_amostra.Pasta, entrada.Nome), copia);
            var importado = await importar.ExecutarAsync(copia, CancellationToken.None);
            Assert.True(importado.Sucesso, entrada.Nome);
            File.Delete(copia);
        }
    }

    [FatoSeAmostra]
    public async Task Os_16_livros_da_amostra_vao_e_voltam_identicos_e_a_amostra_fica_intacta()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        await ImportarCopiasAsync();
        var livros = await _ambiente.Biblioteca.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(16, livros.Count);
        // Destaques, notas, marcadores, posicao e paginas indexadas num dos livros reais.
        _ambiente.Biblioteca.SemearDependentes(livros[0], destaques: 5, notasSoltas: 3, marcadores: 4, paginas: 20);
        _ambiente.EscreverArquivosQueNaoEntram();

        var progresso = new List<ProgressoBackup>();
        var cronometro = Stopwatch.StartNew();
        long inicioVerificacao = 0, inicioConclusao = 0;
        var resultado = await _ambiente.Criar().ExecutarAsync(_ambiente.Destino, new ProgressoSincrono<ProgressoBackup>(p =>
        {
            progresso.Add(p);
            if (p.Etapa == EtapaDoBackup.Verificando && inicioVerificacao == 0)
            {
                inicioVerificacao = cronometro.ElapsedMilliseconds;
            }

            if (p.Etapa == EtapaDoBackup.Concluindo && inicioConclusao == 0)
            {
                inicioConclusao = cronometro.ElapsedMilliseconds;
            }
        }), CancellationToken.None);
        cronometro.Stop();
        _saida.WriteLine($"VERIFICACAO da amostra: {inicioConclusao - inicioVerificacao} ms de {cronometro.ElapsedMilliseconds} ms totais");

        Assert.True(resultado.Sucesso, resultado.Sucesso ? "" : resultado.Erro.Codigo.Valor);
        var info = resultado.Valor;
        var totalOriginal = _amostra.Manifesto.Arquivos.Sum(a => a.Tamanho);
        _saida.WriteLine($"AMOSTRA: 16 livros, {totalOriginal / 1024.0 / 1024:F1} MB de PDFs -> ZIP {info.TamanhoEmBytes / 1024.0 / 1024:F1} MB em {cronometro.Elapsed.TotalSeconds:F2} s ({totalOriginal / 1024.0 / 1024 / cronometro.Elapsed.TotalSeconds:F0} MB/s); {progresso.Count} eventos de progresso");
        Assert.Equal(new ContagensDoBackup(16, 4, 5, 4), info.Contagens);
        Assert.Equal(16, info.PdfsNoPacote);
        Assert.Empty(info.Ausentes);

        using (var visao = new PacoteLidoDeFormaIndependente(info.CaminhoDoArquivo))
        {
            // Arvore e manifesto no relatorio do teste (formato final do pacote).
            using var fluxo = File.OpenRead(info.CaminhoDoArquivo);
            foreach (var e in DiretorioCentralDoZip.Ler(fluxo).Entradas.OrderBy(e => e.Nome, StringComparer.Ordinal))
            {
                _saida.WriteLine($"ENTRADA {e.Nome} | metodo {e.Metodo} | {e.Original} -> {e.Compactado} bytes");
            }

            _saida.WriteLine("MANIFESTO " + System.Text.Json.JsonSerializer.Serialize(visao.Manifesto.RootElement, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }

        // Criterio do plano 8.5 (linha 7), parte "ida": cada PDF do pacote tem o SHA-256 do manifesto versionado da amostra.
        using (var pacote = new PacoteLidoDeFormaIndependente(info.CaminhoDoArquivo))
        {
            Assert.Equal(
                _amostra.Manifesto.Arquivos.Select(a => a.Sha256).Order(StringComparer.Ordinal),
                pacote.Nomes.Where(n => n.StartsWith("livros/", StringComparison.Ordinal)).Select(pacote.Sha256).Order(StringComparer.Ordinal));
        }

        ConferenciaDoPacote.ConferirContraOBancoVivo(_ambiente, info, Path.Combine(_ambiente.Raiz, "trabalho"));
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [FatoSeAmostra]
    public async Task Medicao_do_nivel_de_compressao_dos_PDFs_da_amostra()
    {
        // Decisao do E6-1 (nivel dos PDFs): medida em copias dos 16 livros reais, nunca no livros/ direto como destino.
        _saida.WriteLine("nivel            tamanho       razao   tempo");
        long armazenado = 0;
        foreach (var nivel in new[] { CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal })
        {
            var contador = new FluxoContador();
            var cronometro = Stopwatch.StartNew();
            using (var pacote = new PacoteZip(contador, DateTimeOffset.UtcNow, 256 * 1024))
            {
                foreach (var entrada in _amostra.Manifesto.Arquivos)
                {
                    await using var origem = new FileStream(Path.Combine(_amostra.Pasta, entrada.Nome), FileMode.Open, FileAccess.Read, FileShare.Read);
                    await pacote.AdicionarAsync($"livros/{entrada.Nome}", origem, nivel, null, CancellationToken.None);
                }
            }

            cronometro.Stop();
            if (nivel == CompressionLevel.NoCompression)
            {
                armazenado = contador.Length;
            }

            _saida.WriteLine($"{nivel,-15} {contador.Length / 1024.0 / 1024,8:F2} MB  {(double)contador.Length / armazenado,6:P1}  {cronometro.Elapsed.TotalSeconds,6:F2} s");
        }

        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    private sealed class FluxoContador : Stream
    {
        private long _posicao;
        private long _maximo;

        public override bool CanRead => false;
        public override bool CanSeek => true;
        public override bool CanWrite => true;
        public override long Length => _maximo;
        public override long Position { get => _posicao; set => _posicao = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => _posicao = origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => _posicao + offset, _ => _maximo + offset };
        public override void SetLength(long value) => _maximo = value;

        public override void Write(byte[] buffer, int offset, int count)
        {
            _posicao += count;
            _maximo = Math.Max(_maximo, _posicao);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            _posicao += buffer.Length;
            _maximo = Math.Max(_maximo, _posicao);
        }
    }
}
