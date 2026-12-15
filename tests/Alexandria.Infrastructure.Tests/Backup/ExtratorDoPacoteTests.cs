using System.IO.Compression;
using System.Security.Cryptography;
using Alexandria.Infrastructure.Backup;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// O extrator e a ultima barreira: mesmo que um pacote hostil passasse pelo exame (ou que o exame tivesse um defeito), o destino so e
/// reconstruido de partes validadas e nada e gravado fora da pasta de dados nem alem do tamanho declarado.
/// </summary>
public sealed class ExtratorDoPacoteTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "alexandria-tests", Guid.NewGuid().ToString("N"));
    private readonly string _dados;
    private static readonly string Guid1 = "0f8fad5b-d9cb-469f-a165-70867728950e";

    public ExtratorDoPacoteTests()
    {
        _dados = Path.Combine(_raiz, "dados");
        Directory.CreateDirectory(_dados);
    }

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    public static TheoryData<string?> Hostis() =>
    [
        null, "", "../x.pdf", "..\\x.pdf", "livros/../x.pdf", $"livros/{Guid1}/../../x.pdf", "/abs.pdf", "\\abs.pdf", "C:\\x.pdf", "C:/x.pdf", "C:x.pdf",
        "\\\\srv\\s\\x.pdf", "//srv/s/x.pdf", $"livros/{Guid1}/x.pdf:fluxo", $"livros/{Guid1}/CON.pdf", $"livros/{Guid1}/NUL", $"livros/{Guid1}/x.pdf.",
        $"livros/{Guid1}/x.pdf ", $"livros/{Guid1}/x\u0001.pdf", $"livros/{Guid1}/" + new string('a', 400) + ".pdf", "livros/x.pdf", "livros/zz/x.pdf",
        $"livros/{Guid1}/x.exe", $"livros/{Guid1}/sub/x.pdf", $"livros/{Guid1.ToUpperInvariant()}/x.pdf", $"livros/{{{Guid1}}}/x.pdf", $"livros/{Guid.Empty:D}/x.pdf",
        "outra/" + Guid1 + "/x.pdf", "alexandria.db/x", "ALEXANDRIA.DB", "alexandria.db.", "manifesto.json", "livros/", "livros", $"livros//x.pdf",
    ];

    [Theory]
    [MemberData(nameof(Hostis))]
    public void Nome_hostil_nao_tem_destino(string? nome)
    {
        Assert.Null(ExtratorDoPacote.ResolverDestino(_dados, nome));
        Assert.False(ExtratorDoPacote.EhLayoutDeRestauracao(nome));
    }

    [Fact]
    public void Nome_valido_resolve_para_dentro_da_pasta_de_dados_e_so_pelo_layout()
    {
        var pdf = ExtratorDoPacote.ResolverDestino(_dados, $"livros/{Guid1}/Relatório – 1.pdf");
        var banco = ExtratorDoPacote.ResolverDestino(_dados, "alexandria.db");

        Assert.Equal(Path.Combine(Path.GetFullPath(_dados), "livros", Guid1, "Relatório – 1.pdf"), pdf);
        Assert.Equal(Path.Combine(Path.GetFullPath(_dados), "alexandria.db"), banco);
    }

    private static (string Zip, EntradaDoManifesto Esperado) ZipComUmaEntrada(string pasta, string nome, byte[] conteudo, long? tamanhoDeclarado = null, string? sha = null)
    {
        var caminho = Path.Combine(pasta, Guid.NewGuid().ToString("N") + ".zip");
        ZipDeTeste.Escrever(caminho, [new ZipDeTeste.EntradaLida(nome, conteudo, CompressionLevel.Optimal)]);
        return (caminho, new EntradaDoManifesto(nome, tamanhoDeclarado ?? conteudo.Length, sha ?? Convert.ToHexStringLower(SHA256.HashData(conteudo))));
    }

    private async Task<(ProblemaDaExtracao? Problema, long Gravados)> ExtrairAsync(string zip, string nomeNoZip, EntradaDoManifesto esperado, string? pastaDeDados = null)
    {
        long gravados = 0;
        var opcoes = new OpcoesDoBackup
        {
            CriarArquivoDaExtracao = c => new FluxoQueSomaBytes(new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None), n => gravados += n),
        };
        using var arquivo = ZipFile.OpenRead(zip);
        var buffer = new byte[4096];
        var problema = await new ExtratorDoPacote(opcoes).ExtrairAsync(arquivo.GetEntry(nomeNoZip)!, esperado, pastaDeDados ?? _dados, buffer, _ => { }, CancellationToken.None);
        return (problema, gravados);
    }

    [Fact]
    public async Task Entrada_valida_e_gravada_so_no_destino_reconstruido_e_confere()
    {
        var conteudo = Enumerable.Range(0, 70_000).Select(i => (byte)(i * 7)).ToArray();
        var nome = $"livros/{Guid1}/a.pdf";
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, conteudo);

        var (problema, gravados) = await ExtrairAsync(zip, nome, esperado);

        Assert.Null(problema);
        Assert.Equal(conteudo.Length, gravados);
        Assert.Equal(conteudo, File.ReadAllBytes(Path.Combine(_dados, "livros", Guid1, "a.pdf")));
    }

    [Fact]
    public async Task Entrada_com_nome_hostil_no_manifesto_nao_grava_nada()
    {
        var nome = "../fugiu.pdf";
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, "conteudo"u8.ToArray());

        var (problema, gravados) = await ExtrairAsync(zip, nome, esperado);

        Assert.Equal(MotivoDaRecusa.Hostil, problema!.Value.Motivo);
        Assert.Equal(0, gravados);
        Assert.False(File.Exists(Path.Combine(_raiz, "fugiu.pdf")));
        Assert.Empty(Directory.GetFileSystemEntries(_dados));
    }

    [Fact]
    public async Task Entrada_do_zip_com_nome_diferente_do_manifesto_e_recusada()
    {
        var (zip, esperado) = ZipComUmaEntrada(_raiz, $"livros/{Guid1}/a.pdf", "conteudo"u8.ToArray());
        var outroNome = esperado with { Caminho = $"livros/{Guid1}/b.pdf" };

        using var arquivo = ZipFile.OpenRead(zip);
        var problema = await new ExtratorDoPacote(new OpcoesDoBackup()).ExtrairAsync(arquivo.GetEntry($"livros/{Guid1}/a.pdf")!, outroNome, _dados, new byte[4096], _ => { }, CancellationToken.None);

        Assert.Equal(MotivoDaRecusa.Hostil, problema!.Value.Motivo);
        Assert.Empty(Directory.GetFileSystemEntries(_dados));
    }

    [Fact]
    public async Task Conteudo_maior_que_o_declarado_nunca_e_gravado_alem_de_um_byte_de_prova()
    {
        var conteudo = new byte[1_000_000];
        var nome = $"livros/{Guid1}/a.pdf";
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, conteudo, tamanhoDeclarado: 100);

        var (problema, gravados) = await ExtrairAsync(zip, nome, esperado);

        Assert.Equal(MotivoDaRecusa.Inconsistente, problema!.Value.Motivo);
        Assert.True(gravados <= 100, $"gravou {gravados} bytes de uma entrada declarada com 100");
    }

    [Fact]
    public async Task Conteudo_menor_que_o_declarado_e_recusado()
    {
        var nome = $"livros/{Guid1}/a.pdf";
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, new byte[50], tamanhoDeclarado: 5_000);

        var (problema, _) = await ExtrairAsync(zip, nome, esperado);

        Assert.Equal(MotivoDaRecusa.Inconsistente, problema!.Value.Motivo);
    }

    [Fact]
    public async Task Hash_diferente_e_recusado_e_um_unico_byte_basta()
    {
        var conteudo = new byte[40_000];
        new Random(5).NextBytes(conteudo);
        var nome = $"livros/{Guid1}/a.pdf";
        var hashDoOriginal = Convert.ToHexStringLower(SHA256.HashData(conteudo));
        conteudo[39_999] ^= 1;
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, conteudo, sha: hashDoOriginal);

        var (problema, _) = await ExtrairAsync(zip, nome, esperado);

        Assert.Equal(MotivoDaRecusa.Inconsistente, problema!.Value.Motivo);
        Assert.Contains("SHA-256", problema.Value.Descricao, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nao_sobrescreve_arquivo_existente()
    {
        var nome = $"livros/{Guid1}/a.pdf";
        var existente = Path.Combine(_dados, "livros", Guid1, "a.pdf");
        Directory.CreateDirectory(Path.GetDirectoryName(existente)!);
        File.WriteAllText(existente, "do usuario");
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, "conteudo"u8.ToArray());

        await Assert.ThrowsAsync<FalhaNaGravacaoDaAreaException>(() => ExtrairAsync(zip, nome, esperado));

        Assert.Equal("do usuario", File.ReadAllText(existente));
    }

    [Fact]
    public async Task Pasta_de_destino_que_e_junction_e_recusada_e_o_alvo_fica_vazio()
    {
        var nome = $"livros/{Guid1}/a.pdf";
        var alvo = Path.Combine(_raiz, "alvo");
        Directory.CreateDirectory(alvo);
        Directory.CreateDirectory(Path.Combine(_dados, "livros"));
        RestauracaoDeTeste.CriarJunction(Path.Combine(_dados, "livros", Guid1), alvo);
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, "conteudo"u8.ToArray());
        try
        {
            await Assert.ThrowsAsync<FalhaNaGravacaoDaAreaException>(() => ExtrairAsync(zip, nome, esperado));

            Assert.Empty(Directory.GetFileSystemEntries(alvo));
        }
        finally
        {
            Directory.Delete(Path.Combine(_dados, "livros", Guid1));
        }
    }

    [Fact]
    public async Task Cancelamento_interrompe_a_copia()
    {
        var nome = $"livros/{Guid1}/a.pdf";
        var (zip, esperado) = ZipComUmaEntrada(_raiz, nome, new byte[200_000]);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        using var arquivo = ZipFile.OpenRead(zip);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new ExtratorDoPacote(new OpcoesDoBackup()).ExtrairAsync(arquivo.GetEntry(nome)!, esperado, _dados, new byte[4096], _ => { }, cts.Token));
    }
}
