using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>Um item da arvore de uma pasta: caminho relativo, tamanho e SHA-256 (pasta: tamanho -1 e hash vazio).</summary>
internal sealed record ItemDaArvore(string Caminho, long Tamanho, string Sha256);

/// <summary>Montagem do inspetor e do preparador reais sobre o <see cref="AmbienteDeBackup"/> e ferramentas de comparacao de pastas.</summary>
internal static class RestauracaoDeTeste
{
    public static IReadOnlyList<ScriptDeMigracao> Scripts => ScriptsEmbutidos.Carregar();

    /// <summary>Esquema atual do aplicativo (a versao do ultimo script embutido). Os testes de backup nunca fixam este numero: ele sobe a cada migracao nova.</summary>
    public static int Versao => Scripts.Count;

    /// <summary>Esquema SEGUINTE ao do produto (<see cref="Versao"/> + 1), de TESTE: aditivo, como manda o DATA-MODEL 5.1. Serve para provar a migracao da copia de preparo.</summary>
    public static IReadOnlyList<ScriptDeMigracao> ScriptsComVersaoSeguinte(string sql = "CREATE TABLE teste_v2 (id INTEGER PRIMARY KEY, nota TEXT); INSERT INTO teste_v2 (nota) VALUES ('migrado');") =>
        [.. Scripts, new ScriptDeMigracao(Scripts.Count + 1, "teste_v2", sql)];

    public static InspetorDeBackup Inspetor(AmbienteDeBackup a, OpcoesDoBackup? opcoes = null, IBancoDeDados? banco = null, int? versaoDoApp = null) =>
        new(banco ?? a.Banco, versaoDoApp ?? Scripts.Count, opcoes ?? new OpcoesDoBackup());

    public static PrepararRestauracao Preparar(AmbienteDeBackup a, OpcoesDoBackup? opcoes = null, IReadOnlyList<ScriptDeMigracao>? scripts = null, IBancoDeDados? banco = null) =>
        new(a.Pastas, banco ?? a.Banco, scripts ?? Scripts, a.Relogio, AmbienteDeBackup.VersaoDoApp, opcoes ?? new OpcoesDoBackup());

    /// <summary>Todos os arquivos E pastas de uma arvore, com tamanho e SHA-256: igualdade = nada mudou, nada foi criado, nada sumiu.</summary>
    public static List<ItemDaArvore> Arvore(string pasta)
    {
        var itens = new List<ItemDaArvore>();
        if (!Directory.Exists(pasta))
        {
            return itens;
        }

        foreach (var caminho in Directory.EnumerateFileSystemEntries(pasta, "*", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(pasta, caminho).Replace('\\', '/');
            itens.Add(Directory.Exists(caminho)
                ? new ItemDaArvore(relativo + "/", -1, "")
                : new ItemDaArvore(relativo, new FileInfo(caminho).Length, AmbienteDeBackup.Sha256DoArquivo(caminho)));
        }

        return [.. itens.OrderBy(i => i.Caminho, StringComparer.Ordinal)];
    }

    /// <summary>Dados atuais: ate o conteudo dos arquivos; o teste compara antes e depois.</summary>
    public static void AssertIgual(IReadOnlyList<ItemDaArvore> antes, IReadOnlyList<ItemDaArvore> depois, string descricao)
    {
        var diferencas = antes.Except(depois).Select(i => $"mudou/sumiu: {i.Caminho}")
            .Concat(depois.Except(antes).Select(i => $"novo/mudou: {i.Caminho}"))
            .ToList();
        Assert.True(diferencas.Count == 0, $"{descricao} foi alterado: {string.Join("; ", diferencas.Take(5))}");
    }

    /// <summary>Pastas <c>restauracao-*</c> em temp\ e na raiz do app: o que o preparo nao pode deixar para tras.</summary>
    public static List<string> AreasDeRestauracao(AmbienteDeBackup a) =>
        [.. new[] { a.Pastas.Temporaria, a.Pastas.Raiz }
            .Where(Directory.Exists)
            .SelectMany(p => Directory.EnumerateDirectories(p, "restauracao-*"))];

    /// <summary>Cria uma biblioteca pequena e um backup bom dela; devolve o caminho do pacote. Os PDFs sao sinteticos.</summary>
    public static async Task<string> CriarBackupBomAsync(AmbienteDeBackup a, int livros = 3, int tamanhoDoPdf = 60_000)
    {
        for (var i = 0; i < livros; i++)
        {
            var livro = await a.SemearLivroAsync($"Livro {i}", tamanhoDoPdf, semente: i + 1, nomeOriginal: $"Livro numero {i}.pdf");
            a.Biblioteca.SemearDependentes(livro);
        }

        var r = await a.Criar().ExecutarAsync(a.Destino, null, CancellationToken.None);
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        return r.Valor.CaminhoDoArquivo;
    }

    // ---------------------------------------------------------------- forjar pacotes

    /// <summary>Reescreve o pacote: o manifesto (JSON) e as entradas passam pelas funcoes dadas; o ZIP novo recalcula CRCs.</summary>
    public static string Reescrever(string bom, string destino, Action<JsonNode>? manifesto = null, Func<List<ZipDeTeste.EntradaLida>, List<ZipDeTeste.EntradaLida>>? entradas = null)
    {
        var lidas = ZipDeTeste.Ler(bom);
        if (manifesto is not null)
        {
            var indice = lidas.FindIndex(e => e.Nome == "manifesto.json");
            var json = JsonNode.Parse(lidas[indice].Conteudo)!;
            manifesto(json);
            lidas[indice] = lidas[indice] with { Conteudo = Encoding.UTF8.GetBytes(json.ToJsonString()) };
        }

        if (entradas is not null)
        {
            lidas = entradas(lidas);
        }

        ZipDeTeste.Escrever(destino, lidas);
        return destino;
    }

    /// <summary>Atualiza tamanho e SHA-256 de um caminho no manifesto (para forjar um pacote CONSISTENTE em torno de um conteudo trocado).</summary>
    public static void AtualizarNoManifesto(JsonNode manifesto, string caminho, byte[] conteudo)
    {
        var item = manifesto["arquivos"]!.AsArray().First(a => a!["caminho"]!.GetValue<string>() == caminho)!;
        item["tamanho"] = conteudo.Length;
        item["sha256"] = Convert.ToHexStringLower(SHA256.HashData(conteudo));
    }

    /// <summary>Reescreve o pacote dando ATRIBUTOS EXTERNOS a uma entrada (modo Unix na parte alta, atributos DOS na baixa).</summary>
    public static string ComAtributos(string bom, string destino, string entradaAlvo, int atributos, byte[]? novoConteudo = null)
    {
        var lidas = ZipDeTeste.Ler(bom);
        using var f = new FileStream(destino, FileMode.CreateNew);
        using var zip = new ZipArchive(f, ZipArchiveMode.Create);
        foreach (var e in lidas)
        {
            var entrada = zip.CreateEntry(e.Nome, e.Nivel);
            if (e.Nome == entradaAlvo)
            {
                entrada.ExternalAttributes = atributos;
            }

            using var s = entrada.Open();
            s.Write(e.Nome == entradaAlvo && novoConteudo is not null ? novoConteudo : e.Conteudo);
        }

        return destino;
    }

    public static string PrimeiroPdf(string pacote) => ZipDeTeste.Ler(pacote).First(e => e.Nome.EndsWith(".pdf", StringComparison.Ordinal)).Nome;

    public static string UmGuid() => Guid.NewGuid().ToString("D");

    /// <summary>Cria uma junction (nao exige privilegio). So em pasta do teste.</summary>
    public static void CriarJunction(string link, string alvo)
    {
        var info = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{alvo}\"") { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        using var processo = Process.Start(info)!;
        processo.WaitForExit();
        Assert.True(processo.ExitCode == 0 && Directory.Exists(link), "nao foi possivel criar a junction de teste");
    }
}

/// <summary>Stream que conta o que o leitor pediu: prova que a inspecao nao le o pacote inteiro.</summary>
internal sealed class FluxoQueConta : Stream
{
    private readonly Stream _interno;

    public FluxoQueConta(Stream interno) => _interno = interno;

    public long BytesLidos { get; private set; }

    public override bool CanRead => _interno.CanRead;

    public override bool CanSeek => _interno.CanSeek;

    public override bool CanWrite => false;

    public override long Length => _interno.Length;

    public override long Position
    {
        get => _interno.Position;
        set => _interno.Position = value;
    }

    public override void Flush() => _interno.Flush();

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = _interno.Read(buffer, offset, count);
        BytesLidos += n;
        return n;
    }

    public override int Read(Span<byte> buffer)
    {
        var n = _interno.Read(buffer);
        BytesLidos += n;
        return n;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var n = await _interno.ReadAsync(buffer, cancellationToken);
        BytesLidos += n;
        return n;
    }

    public override long Seek(long offset, SeekOrigin origin) => _interno.Seek(offset, origin);

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _interno.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Arquivo de extracao que falha (IOException comum) na N-esima gravacao, contada entre todos os arquivos do preparo.</summary>
internal sealed class FluxoQueFalhaNaGravacao : Stream
{
    private readonly Stream _interno;
    private readonly ContadorDeGravacoes _contador;

    public FluxoQueFalhaNaGravacao(Stream interno, ContadorDeGravacoes contador)
    {
        _interno = interno;
        _contador = contador;
    }

    public override bool CanRead => false;

    public override bool CanSeek => _interno.CanSeek;

    public override bool CanWrite => true;

    public override long Length => _interno.Length;

    public override long Position
    {
        get => _interno.Position;
        set => _interno.Position = value;
    }

    public override void Flush() => _interno.Flush();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => _interno.Seek(offset, origin);

    public override void SetLength(long value) => _interno.SetLength(value);

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        _contador.Contar();
        _interno.Write(buffer);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _contador.Contar();
        return _interno.WriteAsync(buffer, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _interno.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>Conta gravacoes e, se pedido, falha ou cancela na N-esima.</summary>
internal sealed class ContadorDeGravacoes
{
    private int _n;

    /// <summary>Falha com IOException (nao e disco cheio) na gravacao de numero <see cref="FalharNa"/> (1 = a primeira); 0 = nunca.</summary>
    public int FalharNa { get; init; }

    public Action<int>? AoGravar { get; init; }

    public int Total => _n;

    public void Contar()
    {
        var n = Interlocked.Increment(ref _n);
        AoGravar?.Invoke(n);
        if (FalharNa != 0 && n == FalharNa)
        {
            throw new IOException("falha de gravacao simulada");
        }
    }

    public Func<string, Stream> Criar() => caminho =>
        new FluxoQueFalhaNaGravacao(new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024), this);
}
