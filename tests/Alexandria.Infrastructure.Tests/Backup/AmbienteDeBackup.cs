using System.Security.Cryptography;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>Relogio de teste: UTC fixo e fuso UTC (o nome do arquivo de backup sai deterministico).</summary>
internal sealed class RelogioDeBackup : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = new(2026, 12, 12, 15, 30, 45, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Agora;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

/// <summary>
/// Biblioteca de verdade numa raiz temporaria (ALEXANDRIA_RAIZ_DE_DADOS equivalente: nada em %LocalAppData% real), pasta de destino
/// propria e o <see cref="CriarBackup"/> real. A amostra livros/ so entra por COPIA.
/// </summary>
internal sealed class AmbienteDeBackup : IDisposable
{
    public AmbienteDeBackup()
    {
        Biblioteca = new AmbienteDeImportacao();
        Destino = Path.Combine(Biblioteca.Disco.Raiz, "destino");
        Directory.CreateDirectory(Destino);
        Banco = new BancoDeDadosSqlite(Biblioteca.Fabrica, TimeSpan.FromMilliseconds(10));
    }

    public AmbienteDeImportacao Biblioteca { get; }

    public RelogioDeBackup Relogio { get; } = new();

    public string Destino { get; }

    public BancoDeDadosSqlite Banco { get; }

    public PastasDoAplicativo Pastas => Biblioteca.Disco.Pastas;

    public string Raiz => Biblioteca.Disco.Raiz;

    public CriarBackup Criar(OpcoesDoBackup? opcoes = null, IBancoDeDados? banco = null, IArmazenamentoArquivos? armazenamento = null) =>
        new(Pastas, banco ?? Banco, armazenamento ?? Biblioteca.Armazenamento, Relogio, VersaoDoApp, opcoes ?? new OpcoesDoBackup());

    public const string VersaoDoApp = "teste-1.2.3";

    /// <summary>Livro com PDF gerenciado de verdade, a partir de um arquivo de origem em disco (so e lido).</summary>
    public async Task<Livro> SemearLivroDeArquivoAsync(string origem, string titulo, string nomeOriginal = "arquivo.pdf", int paginas = 100)
    {
        var instante = DateTimeOffset.UtcNow;
        var staging = (await Biblioteca.Armazenamento.CopiarParaStagingAsync(origem, null, CancellationToken.None)).Valor;
        var id = LivroId.Novo(instante);
        var relativo = (await Biblioteca.Armazenamento.ConfirmarAsync(staging, id, nomeOriginal, CancellationToken.None)).Valor;
        var livro = new Livro(
            id, titulo, null, null, null, null, FonteDosMetadados.Pdf, relativo, nomeOriginal, staging.TamanhoBytes, staging.Hash, paginas,
            SituacaoTexto.NaoIndexado, 0, instante, null);
        await using var trabalho = await Biblioteca.Escrita.CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
        return livro;
    }

    public async Task<Livro> SemearLivroAsync(string titulo, int tamanho = 20_000, int semente = 1, string nomeOriginal = "arquivo.pdf")
    {
        var origem = Path.Combine(Biblioteca.Disco.Origens, $"{Guid.NewGuid():N}.pdf");
        EscreverPdfSintetico(origem, tamanho, semente);
        return await SemearLivroDeArquivoAsync(origem, titulo, nomeOriginal);
    }

    /// <summary>Coisas que NAO podem entrar no backup: config.json, logs, copia pre-migracao, PDF solto, arquivos de -wal/-shm, cache.</summary>
    public void EscreverArquivosQueNaoEntram()
    {
        File.WriteAllText(Pastas.ArquivoDeConfiguracao, "{ \"pastaDeBackup\": \"D:\\\\segredo\" }");
        Directory.CreateDirectory(Pastas.Logs);
        File.WriteAllText(Path.Combine(Pastas.Logs, "alexandria-20261212.log"), "linha de log");
        var migracoes = Path.Combine(Pastas.Dados, "migracoes");
        Directory.CreateDirectory(migracoes);
        File.WriteAllText(Path.Combine(migracoes, "pre-migration-v0-to-v1-20261212.db"), "copia pre-migracao");
        var solto = Path.Combine(Pastas.Livros, Guid.NewGuid().ToString("D"));
        Directory.CreateDirectory(solto);
        File.WriteAllBytes(Path.Combine(solto, "orfao.pdf"), BytesDePdf(500, 99));
        File.WriteAllText(Path.Combine(Pastas.Dados, "capas.cache"), "cache");
        Directory.CreateDirectory(Path.Combine(Pastas.Raiz, "webview2"));
        File.WriteAllText(Path.Combine(Pastas.Raiz, "webview2", "perfil.bin"), "perfil");
    }

    public static byte[] BytesDePdf(int tamanho, int semente)
    {
        var bytes = new byte[tamanho];
        new Random(semente).NextBytes(bytes);
        var cabecalho = "%PDF-1.7\n"u8;
        cabecalho.CopyTo(bytes);
        "\n%%EOF\n"u8.CopyTo(bytes.AsSpan(tamanho - 7));
        return bytes;
    }

    /// <summary>PDF sintetico de qualquer tamanho, gravado em blocos (nunca inteiro na memoria). Conteudo pseudo-aleatorio (incompressivel).</summary>
    public static void EscreverPdfSintetico(string caminho, long tamanho, int semente)
    {
        using var fluxo = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20);
        var aleatorio = new Random(semente);
        var bloco = new byte[1 << 20];
        fluxo.Write("%PDF-1.7\n"u8);
        for (var escrito = 9L; escrito < tamanho - 7; )
        {
            var n = (int)Math.Min(bloco.Length, tamanho - 7 - escrito);
            aleatorio.NextBytes(bloco.AsSpan(0, n));
            fluxo.Write(bloco, 0, n);
            escrito += n;
        }

        fluxo.Write("\n%%EOF\n"u8);
    }

    public static string Sha256DoArquivo(string caminho)
    {
        using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(fluxo));
    }

    public void Dispose() => Biblioteca.Dispose();
}
