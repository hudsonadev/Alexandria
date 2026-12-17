using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// CRITERIO DO PLANO (E6-3): "ZIP malicioso recusado". Cada caso parte de um backup bom, forja UM defeito ou ataque e exige que a inspecao e/ou o
/// preparo recusem com o codigo tipado certo, deixando a pasta temp limpa, nenhuma area de restauracao, o pacote intacto e dados\ identica
/// (arvore e SHA-256 de todos os arquivos, antes e depois) e nada criado fora do aplicativo. Defeitos que so se enxergam lendo o conteudo
/// (hash, banco, PDF extra) sao recusados no PREPARO: a inspecao e barata por contrato e os aceita (marcado nos casos com <c>null</c>).
/// </summary>
public sealed class ZipMaliciosoRecusadoTests : IDisposable
{
    private const string Marca = "EVIL";
    private readonly AmbienteDeBackup _ambiente = new();
    private readonly string _trabalho;

    public ZipMaliciosoRecusadoTests()
    {
        _trabalho = Path.Combine(_ambiente.Raiz, "forjados");
        Directory.CreateDirectory(_trabalho);
    }

    public void Dispose() => _ambiente.Dispose();

    // ---------------------------------------------------------------- o harness

    private sealed record Forja(string Bom, string Pasta, string PdfNome, string LivroId, int Contador = 0)
    {
        public string Destino(string nome = "forjado") => Path.Combine(Pasta, nome + ".alexandria-backup");
    }

    private sealed record Caso(string Nome, CodigoErro? Inspecao, CodigoErro Preparo, Func<Forja, string> Forjar, bool AppUmaVersaoAdiante = false);

    private async Task<Forja> PrepararAmbienteAsync()
    {
        var bom = await RestauracaoDeTeste.CriarBackupBomAsync(_ambiente, livros: 3);
        var pdf = RestauracaoDeTeste.PrimeiroPdf(bom);
        return new Forja(bom, _trabalho, pdf, pdf.Split('/')[1]);
    }

    private static readonly CodigoErro Hostil = CodigosDeErro.Restauracao.PacoteHostil;
    private static readonly CodigoErro Corrompido = CodigosDeErro.Restauracao.PacoteCorrompido;
    private static readonly CodigoErro ManifestoInvalido = CodigosDeErro.Restauracao.ManifestoInvalido;

    private static byte[] ConteudoDe(Forja f, string nome) => ZipDeTeste.Ler(f.Bom).First(e => e.Nome == nome).Conteudo;

    /// <summary>Renomeia a entrada do PDF no ZIP E no manifesto (pacote consistente em torno de um nome ruim).</summary>
    private static string Renomeada(Forja f, string novoNome) =>
        RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(),
            manifesto: j =>
            {
                foreach (var a in j["arquivos"]!.AsArray().Where(a => a!["caminho"]!.GetValue<string>() == f.PdfNome))
                {
                    a!["caminho"] = novoNome;
                }
            },
            entradas: e => [.. e.Select(x => x.Nome == f.PdfNome ? x with { Nome = novoNome } : x)]);

    private static string ComBancoTrocado(Forja f, byte[] banco, bool atualizarManifesto) =>
        RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(),
            manifesto: atualizarManifesto ? j => RestauracaoDeTeste.AtualizarNoManifesto(j, "alexandria.db", banco) : null,
            entradas: e => [.. e.Select(x => x.Nome == "alexandria.db" ? x with { Conteudo = banco } : x)]);

    private static string ComAtributos(Forja f, int atributos) =>
        RestauracaoDeTeste.ComAtributos(f.Bom, f.Destino(), f.PdfNome, atributos, novoConteudo: Encoding.UTF8.GetBytes("..\\..\\alvo-do-link"));

    private static readonly IReadOnlyDictionary<string, Caso> Casos = new[]
    {
        // ---- duplicatas
        new Caso("duplicada-exata", Hostil, Hostil, f => RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), entradas: e => [.. e, e.First(x => x.Nome == f.PdfNome)])),
        new Caso("duplicada-so-na-caixa", Hostil, Hostil, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), entradas: e => [.. e, e.First(x => x.Nome == f.PdfNome) with { Nome = f.PdfNome.ToUpperInvariant() }])),
        new Caso("banco-duplicado", Hostil, Hostil, f => RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), entradas: e => [.. e, e.First(x => x.Nome == "alexandria.db")])),
        new Caso("manifesto-duplicado", Hostil, Hostil, f => RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), entradas: e => [.. e, e.First(x => x.Nome == "manifesto.json")])),

        // ---- link simbolico e atributos estranhos
        new Caso("link-simbolico-unix", Hostil, Hostil, f => ComAtributos(f, unchecked((int)(0xA1FFu << 16)))),
        new Caso("ponto-de-reanalise-ntfs", Hostil, Hostil, f => ComAtributos(f, 0x400)),
        new Caso("atributo-de-diretorio", Hostil, Hostil, f => ComAtributos(f, 0x10)),
        new Caso("oculto-e-sistema", Hostil, Hostil, f => ComAtributos(f, 0x06)),
        new Caso("dispositivo-unix", Hostil, Hostil, f => ComAtributos(f, unchecked((int)(0x21B6u << 16)))),
        new Caso("diretorio-unix", Hostil, Hostil, f => ComAtributos(f, unchecked((int)(0x41EDu << 16)))),

        // ---- ZIP-bomb e ZIP64
        new Caso("bomba-razao-impossivel", Hostil, Hostil, f =>
        {
            var d = f.Destino();
            File.Copy(f.Bom, d);
            ZipDeTeste.AlterarCampoDoDiretorioCentral(d, "alexandria.db", 24, 0xFFFFFFF0);
            return d;
        }),
        new Caso("zip64-inconsistente", Hostil, Hostil, f =>
        {
            var d = f.Destino();
            File.Copy(f.Bom, d);
            ZipDeTeste.AlterarCampoDoDiretorioCentral(d, "alexandria.db", 24, 0xFFFFFFFF);
            return d;
        }),
        new Caso("tamanho-do-zip-maior-que-o-do-manifesto", Corrompido, Corrompido, f =>
        {
            var d = f.Destino();
            File.Copy(f.Bom, d);
            ZipDeTeste.AlterarCampoDoDiretorioCentral(d, f.PdfNome, 24, 70_000);
            return d;
        }),
        new Caso("tamanho-do-zip-menor-que-o-do-manifesto", Corrompido, Corrompido, f =>
        {
            var d = f.Destino();
            File.Copy(f.Bom, d);
            ZipDeTeste.AlterarCampoDoDiretorioCentral(d, f.PdfNome, 24, 100);
            return d;
        }),

        // ---- manifesto adulterado
        new Caso("manifesto-com-caminho-hostil", Hostil, Hostil, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["arquivos"]!.AsArray().First(a => a!["caminho"]!.GetValue<string>() == f.PdfNome)!["caminho"] = "../../EVIL.pdf")),
        new Caso("manifesto-sem-o-banco", ManifestoInvalido, ManifestoInvalido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["arquivos"]!.AsArray().Remove(j["arquivos"]!.AsArray().First(a => a!["caminho"]!.GetValue<string>() == "alexandria.db")))),
        new Caso("manifesto-sem-arquivos", ManifestoInvalido, ManifestoInvalido, f => RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), manifesto: j => ((JsonObject)j).Remove("arquivos"))),
        new Caso("manifesto-sem-o-pacote", ManifestoInvalido, ManifestoInvalido, f => RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), entradas: e => [.. e.Where(x => x.Nome != "manifesto.json")])),
        new Caso("manifesto-com-hash-curto", ManifestoInvalido, ManifestoInvalido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["arquivos"]!.AsArray().First(a => a!["caminho"]!.GetValue<string>() == f.PdfNome)!["sha256"] = "abc")),
        new Caso("manifesto-com-formato-desconhecido", CodigosDeErro.Restauracao.FormatoDesconhecido, CodigosDeErro.Restauracao.FormatoDesconhecido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["formato"] = 9)),
        new Caso("manifesto-de-esquema-mais-novo", CodigosDeErro.Restauracao.BackupMaisNovo, CodigosDeErro.Restauracao.BackupMaisNovo, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["versaoEsquema"] = RestauracaoDeTeste.Versao + 1)),
        new Caso("entrada-a-mais", Corrompido, Corrompido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), entradas: e => [.. e, new ZipDeTeste.EntradaLida($"livros/{f.LivroId}/outro.pdf", "x"u8.ToArray(), CompressionLevel.NoCompression)])),
        new Caso("entrada-a-menos", Corrompido, Corrompido, f => RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), entradas: e => [.. e.Where(x => x.Nome != f.PdfNome)])),

        // ---- fora do layout (nome seguro, mas nao e onde o app instala)
        new Caso("livro-com-id-que-nao-e-guid", Hostil, Hostil, f => Renomeada(f, "livros/zz/livro.pdf")),
        new Caso("livro-com-extensao-que-nao-e-pdf", Hostil, Hostil, f => Renomeada(f, $"livros/{f.LivroId}/livro.exe")),
        new Caso("livro-numa-subpasta", Hostil, Hostil, f => Renomeada(f, $"livros/{f.LivroId}/sub/livro.pdf")),
        new Caso("livro-fora-de-livros", Hostil, Hostil, f => Renomeada(f, $"outra/{f.LivroId}/livro.pdf")),
        new Caso("livro-solto-na-raiz", Hostil, Hostil, f => Renomeada(f, "livro.pdf")),
        new Caso("id-do-livro-com-letras-maiusculas", Hostil, Hostil, f => Renomeada(f, $"livros/{f.LivroId.ToUpperInvariant()}/livro.pdf")),

        // ---- conteudo adulterado (so o preparo le o conteudo)
        new Caso("byte-alterado-no-pdf-dentro-do-zip", null, Corrompido, f =>
        {
            var d = f.Destino();
            File.Copy(f.Bom, d);
            var (inicio, _) = ZipDeTeste.LocalizarDados(d, f.PdfNome);
            ZipDeTeste.AlterarByte(d, inicio + 5_000);
            return d;
        }),
        new Caso("pdf-com-byte-trocado-e-manifesto-antigo", null, Corrompido, f =>
        {
            var pdf = ConteudoDe(f, f.PdfNome);
            pdf[pdf.Length / 2] ^= 0x55;
            return RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), entradas: e => [.. e.Select(x => x.Nome == f.PdfNome ? x with { Conteudo = pdf } : x)]);
        }),
        new Caso("hash-do-pdf-trocado-no-manifesto", null, Corrompido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["arquivos"]!.AsArray().First(a => a!["caminho"]!.GetValue<string>() == f.PdfNome)!["sha256"] = new string('a', 64))),
        new Caso("byte-do-cabecalho-do-banco-alterado-sem-quebrar-a-integridade", null, Corrompido, f =>
        {
            var banco = ConteudoDe(f, "alexandria.db");
            banco[24] ^= 0x01; // contador de mudancas do arquivo: o SQLite nem repara; so o hash denuncia
            return ComBancoTrocado(f, banco, atualizarManifesto: false);
        }),
        new Caso("banco-corrompido-com-manifesto-consistente", null, Corrompido, f =>
        {
            var banco = ConteudoDe(f, "alexandria.db");
            Array.Fill(banco, (byte)0xFF, 4096, 3 * 4096); // paginas 2 a 4
            return ComBancoTrocado(f, banco, atualizarManifesto: true);
        }),
        new Caso("banco-truncado-com-manifesto-consistente", null, Corrompido, f =>
        {
            var banco = ConteudoDe(f, "alexandria.db");
            return ComBancoTrocado(f, banco[..(banco.Length / 2)], atualizarManifesto: true);
        }),
        new Caso("banco-de-outro-programa-com-manifesto-consistente", null, Corrompido, f =>
        {
            var alheio = Path.Combine(f.Pasta, "alheio.db");
            using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={alheio};Pooling=False"))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "CREATE TABLE x (a); INSERT INTO x VALUES (1)";
                cmd.ExecuteNonQuery();
            }

            return ComBancoTrocado(f, File.ReadAllBytes(alheio), atualizarManifesto: true);
        }),
        new Caso("banco-que-nao-e-sqlite-com-manifesto-consistente", null, Corrompido, f =>
            ComBancoTrocado(f, Encoding.UTF8.GetBytes("isto nao e um banco sqlite, e so texto repetido. ").SelectMany(b => Enumerable.Repeat(b, 100)).ToArray(), atualizarManifesto: true)),
        new Caso("contagens-falsas-no-manifesto", null, Corrompido, f => RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), manifesto: j => j["contagens"]!["livros"] = 99)),
        new Caso("pdf-extra-que-o-banco-nao-conhece-com-manifesto-consistente", null, Corrompido, f =>
        {
            var extra = AmbienteDeBackup.BytesDePdf(5_000, 77);
            var nome = $"livros/{RestauracaoDeTeste.UmGuid()}/extra.pdf";
            return RestauracaoDeTeste.Reescrever(
                f.Bom, f.Destino(),
                manifesto: j =>
                {
                    ((JsonArray)j["arquivos"]!).Add(new JsonObject
                    {
                        ["caminho"] = nome,
                        ["tamanho"] = extra.Length,
                        ["sha256"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(extra)),
                    });
                },
                entradas: e => [.. e, new ZipDeTeste.EntradaLida(nome, extra, CompressionLevel.NoCompression)]);
        }),
        new Caso("livro-do-banco-sem-pdf-e-sem-registro-em-ausentes", null, Corrompido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(),
            manifesto: j => j["arquivos"]!.AsArray().Remove(j["arquivos"]!.AsArray().First(a => a!["caminho"]!.GetValue<string>() == f.PdfNome)),
            entradas: e => [.. e.Where(x => x.Nome != f.PdfNome)])),
        new Caso("ausentes-lista-arquivo-que-esta-no-pacote", null, Corrompido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["ausentes"]!.AsArray().Add(f.PdfNome))),
        new Caso("ausentes-lista-arquivo-que-o-banco-nao-conhece", null, Corrompido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["ausentes"]!.AsArray().Add($"livros/{RestauracaoDeTeste.UmGuid()}/fantasma.pdf"))),
        new Caso("divergente-que-nao-diverge", null, Corrompido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["divergentes"]!.AsArray().Add(f.PdfNome))),
        new Caso("user_version-do-banco-diferente-do-manifesto", null, Corrompido, f => RestauracaoDeTeste.Reescrever(
            f.Bom, f.Destino(), manifesto: j => j["versaoEsquema"] = RestauracaoDeTeste.Versao + 1), AppUmaVersaoAdiante: true),
    }.ToDictionary(c => c.Nome);

    public static TheoryData<string> NomesDosCasos()
    {
        var dados = new TheoryData<string>();
        foreach (var nome in Casos.Keys)
        {
            dados.Add(nome);
        }

        return dados;
    }

    private async Task AssertTudoIntactoAsync(Forja f, string pacote, string hashDoPacote, List<ItemDaArvore> dadosAntes, string quem)
    {
        Assert.Empty(Directory.GetFileSystemEntries(_ambiente.Pastas.Temporaria));
        Assert.Empty(RestauracaoDeTeste.AreasDeRestauracao(_ambiente));
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados), $"dados\\ ({quem})");
        Assert.Equal(hashDoPacote, AmbienteDeBackup.Sha256DoArquivo(pacote));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_ambiente.Raiz, $"*{Marca}*", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(_ambiente.Raiz)!, $"*{Marca}*", SearchOption.TopDirectoryOnly));
        Assert.True((await _ambiente.Banco.VerificarIntegridadeAsync(_ambiente.Pastas.ArquivoDoBanco, CancellationToken.None)).Integro, "o banco em uso ficou comprometido");
        _ = f;
    }

    private static void AssertMensagemLimpa(Erro erro, string raiz)
    {
        Assert.DoesNotContain(raiz, erro.Mensagem);
        Assert.DoesNotContain(@":\", erro.Mensagem);
        Assert.DoesNotContain(Marca, erro.Mensagem, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(CodigosDeErro.MensagemPadrao(erro.Codigo), erro.Mensagem, StringComparison.Ordinal);
    }

    private async Task ExecutarCasoAsync(Forja f, string pacote, CodigoErro? inspecao, CodigoErro preparo, bool appUmaVersaoAdiante = false)
    {
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var hash = AmbienteDeBackup.Sha256DoArquivo(pacote);
        var scripts = appUmaVersaoAdiante ? RestauracaoDeTeste.ScriptsComVersaoSeguinte() : RestauracaoDeTeste.Scripts;

        var inspecionado = await RestauracaoDeTeste.Inspetor(_ambiente, versaoDoApp: RestauracaoDeTeste.Versao + (appUmaVersaoAdiante ? 1 : 0)).ExecutarAsync(pacote, CancellationToken.None);
        if (inspecao is { } esperadaNaInspecao)
        {
            Assert.True(inspecionado.Falhou, "a inspecao deveria recusar");
            Assert.Equal(esperadaNaInspecao, inspecionado.Erro.Codigo);
            AssertMensagemLimpa(inspecionado.Erro, _ambiente.Raiz);
        }

        await AssertTudoIntactoAsync(f, pacote, hash, dadosAntes, "depois da inspecao");

        var preparado = await RestauracaoDeTeste.Preparar(_ambiente, scripts: scripts).ExecutarAsync(pacote, null, CancellationToken.None);
        Assert.True(preparado.Falhou, "o preparo deveria recusar");
        Assert.Equal(preparo, preparado.Erro.Codigo);
        AssertMensagemLimpa(preparado.Erro, _ambiente.Raiz);
        await AssertTudoIntactoAsync(f, pacote, hash, dadosAntes, "depois do preparo");
    }

    // ---------------------------------------------------------------- o controle e a matriz

    [Fact]
    public async Task Controle_o_pacote_bom_nao_e_recusado_nem_pela_inspecao_nem_pelo_preparo()
    {
        var f = await PrepararAmbienteAsync();

        Assert.True((await RestauracaoDeTeste.Inspetor(_ambiente).ExecutarAsync(f.Bom, CancellationToken.None)).Sucesso);
        var preparado = await RestauracaoDeTeste.Preparar(_ambiente).ExecutarAsync(f.Bom, null, CancellationToken.None);

        Assert.True(preparado.Sucesso, preparado.Sucesso ? "" : preparado.Erro.Mensagem);
        Directory.Delete(preparado.Valor.PastaDaArea, recursive: true);
    }

    [Fact]
    public async Task Controle_atributos_de_arquivo_comum_do_Windows_e_do_Unix_passam()
    {
        var f = await PrepararAmbienteAsync();
        var conteudo = ConteudoDe(f, f.PdfNome);
        foreach (var (rotulo, atributos) in new[] { ("arquivo-do-windows", 0x20), ("unix-0644", unchecked((int)0x81A40000)), ("unix-0644-e-arquivo", unchecked((int)0x81A40020)), ("so-leitura", 0x01) })
        {
            var d = RestauracaoDeTeste.ComAtributos(f.Bom, f.Destino(rotulo), f.PdfNome, atributos, conteudo);

            var r = await RestauracaoDeTeste.Inspetor(_ambiente).ExecutarAsync(d, CancellationToken.None);

            Assert.True(r.Sucesso, $"{rotulo}: {(r.Sucesso ? "" : r.Erro.Mensagem)}");
        }
    }

    [Theory]
    [MemberData(nameof(NomesDosCasos))]
    public async Task Pacote_malicioso_ou_adulterado_e_recusado_e_nada_sobra(string nome)
    {
        var caso = Casos[nome];
        var f = await PrepararAmbienteAsync();
        var pacote = caso.Forjar(f);

        await ExecutarCasoAsync(f, pacote, caso.Inspecao, caso.Preparo, caso.AppUmaVersaoAdiante);
    }

    // ---------------------------------------------------------------- path traversal e nomes hostis (extra e renomeada)

    private static readonly (string Rotulo, string Nome)[] NomesHostis =
    [
        ("traversal-barra", "../EVIL.pdf"),
        ("traversal-contrabarra", "..\\EVIL.pdf"),
        ("traversal-dentro-de-livros", "livros/../../EVIL.pdf"),
        ("traversal-contrabarra-dentro-de-livros", "livros\\..\\..\\EVIL.pdf"),
        ("traversal-saindo-da-pasta-do-livro", "livros/{g}/../../../EVIL.pdf"),
        ("traversal-no-banco", "alexandria.db/../../EVIL"),
        ("absoluto-unix", "/abs/EVIL.pdf"),
        ("absoluto-contrabarra", "\\EVIL.pdf"),
        ("unidade-contrabarra", "C:\\EVIL.pdf"),
        ("unidade-barra", "C:/EVIL.pdf"),
        ("unidade-relativa", "C:EVIL.pdf"),
        ("unc-contrabarra", "\\\\srv\\share\\EVIL.pdf"),
        ("unc-barra", "//srv/share/EVIL.pdf"),
        ("prefixo-estendido", "\\\\?\\C:\\EVIL.pdf"),
        ("fluxo-alternativo", "livros/{g}/EVIL.pdf:stream"),
        ("fluxo-alternativo-data", "livros/{g}/EVIL.pdf::$DATA"),
        ("reservado-CON", "livros/{g}/CON"),
        ("reservado-NUL-com-extensao", "livros/{g}/NUL.pdf"),
        ("reservado-COM1", "livros/{g}/COM1.pdf"),
        ("reservado-LPT1", "livros/{g}/LPT1.pdf"),
        ("ponto-no-fim", "livros/{g}/EVIL.pdf."),
        ("espaco-no-fim", "livros/{g}/EVIL.pdf "),
        ("espaco-no-comeco", "livros/{g}/ EVIL.pdf"),
        ("controle-C0", "livros/{g}/EV\u0001IL.pdf"),
        ("controle-DEL", "livros/{g}/EV\u007fIL.pdf"),
        ("controle-C1", "livros/{g}/EV\u0085IL.pdf"),
        ("caractere-invalido-menor", "livros/{g}/EVIL<x>.pdf"),
        ("caractere-invalido-pipe", "livros/{g}/EVIL|x.pdf"),
        ("caractere-invalido-interrogacao", "livros/{g}/EVIL?.pdf"),
        ("segmento-gigante", "livros/{g}/" + "EVIL" + new string('e', 300) + ".pdf"),
        ("nome-gigante", "livros/" + "EVIL" + new string('x', 5000)),
        ("profundidade-enorme", string.Join('/', Enumerable.Repeat("EVILd", 300)) + "/a.pdf"),
        ("segmento-vazio", "livros//EVIL.pdf"),
        ("segmento-ponto", "livros/./EVIL.pdf"),
        ("termina-em-barra", "livros/{g}/EVIL/"),
    ];

    public static TheoryData<string, string> Variantes()
    {
        var dados = new TheoryData<string, string>();
        foreach (var (rotulo, _) in NomesHostis)
        {
            dados.Add("extra", rotulo);
            dados.Add("renomeada", rotulo);
        }

        return dados;
    }

    [Theory]
    [MemberData(nameof(Variantes))]
    public async Task Nome_de_entrada_hostil_e_recusado_pela_inspecao_e_pelo_preparo_e_nada_e_criado_fora(string variante, string rotulo)
    {
        var f = await PrepararAmbienteAsync();
        var nome = NomesHostis.First(n => n.Rotulo == rotulo).Nome.Replace("{g}", f.LivroId, StringComparison.Ordinal);
        var pacote = variante == "extra"
            ? RestauracaoDeTeste.Reescrever(f.Bom, f.Destino(), entradas: e => [.. e, new ZipDeTeste.EntradaLida(nome, "x"u8.ToArray(), CompressionLevel.NoCompression)])
            : Renomeada(f, nome);

        await ExecutarCasoAsync(f, pacote, Hostil, Hostil);
    }

    // ---------------------------------------------------------------- ZIP-bomb: os limites do produto

    [Fact]
    public async Task ZIP_bomb_pelo_total_declarado_e_pelo_numero_de_entradas_e_hostil()
    {
        var f = await PrepararAmbienteAsync();
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);

        foreach (var opcoes in new[] { new OpcoesDoBackup { LimiteDoTotalDescomprimidoEmBytes = 10_000 }, new OpcoesDoBackup { LimiteDeEntradas = 2 } })
        {
            var inspecao = await RestauracaoDeTeste.Inspetor(_ambiente, opcoes).ExecutarAsync(f.Bom, CancellationToken.None);
            var preparo = await RestauracaoDeTeste.Preparar(_ambiente, opcoes).ExecutarAsync(f.Bom, null, CancellationToken.None);

            Assert.Equal(Hostil, inspecao.Erro.Codigo);
            Assert.Equal(Hostil, preparo.Erro.Codigo);
        }

        await AssertTudoIntactoAsync(f, f.Bom, AmbienteDeBackup.Sha256DoArquivo(f.Bom), dadosAntes, "limites");
    }

    [Fact]
    public async Task ZIP_bomb_real_declarada_pequena_e_gigante_de_verdade_nao_vira_escrita_alem_do_declarado()
    {
        var f = await PrepararAmbienteAsync();
        // O banco declara 100 bytes (ZIP e manifesto concordam) mas o fluxo deflate descomprime para 300 MB de zeros.
        const uint TamanhoReal = 300 * 1024 * 1024;
        byte[] comprimido;
        using (var memoria = new MemoryStream())
        {
            using (var d = new DeflateStream(memoria, CompressionLevel.Optimal, leaveOpen: true))
            {
                var bloco = new byte[1 << 20];
                for (var i = 0; i < TamanhoReal / bloco.Length; i++)
                {
                    d.Write(bloco);
                }
            }

            comprimido = memoria.ToArray();
        }

        var lidas = ZipDeTeste.Ler(f.Bom);
        var json = JsonNode.Parse(lidas.First(e => e.Nome == "manifesto.json").Conteudo)!;
        var arquivos = json["arquivos"]!.AsArray();
        foreach (var a in arquivos.ToList().Where(a => a!["caminho"]!.GetValue<string>() != "alexandria.db"))
        {
            arquivos.Remove(a);
        }

        var item = arquivos.First(a => a!["caminho"]!.GetValue<string>() == "alexandria.db")!;
        item["tamanho"] = 100;
        json["ausentes"] = new JsonArray();
        var manifesto = Encoding.UTF8.GetBytes(json.ToJsonString());
        var pacote = f.Destino("bomba-real");
        File.WriteAllBytes(pacote, ZipDeTeste.Forjar(
            ("alexandria.db", comprimido, 8, (uint)comprimido.Length, 100),
            ("manifesto.json", manifesto, 0, (uint)manifesto.Length, (uint)manifesto.Length)));
        var dadosAntes = RestauracaoDeTeste.Arvore(_ambiente.Pastas.Dados);
        var contagem = 0L;
        var opcoes = new OpcoesDoBackup
        {
            CriarArquivoDaExtracao = c => new FluxoQueSomaBytes(new FileStream(c, FileMode.CreateNew, FileAccess.Write, FileShare.None), n => contagem += n),
        };

        var cronometro = System.Diagnostics.Stopwatch.StartNew();
        var r = await RestauracaoDeTeste.Preparar(_ambiente, opcoes).ExecutarAsync(pacote, null, CancellationToken.None);
        cronometro.Stop();

        Assert.True(r.Falhou);
        Assert.True(contagem <= 100, $"o preparo gravou {contagem} bytes de uma entrada declarada com 100");
        Assert.True(cronometro.Elapsed < TimeSpan.FromSeconds(5));
        await AssertTudoIntactoAsync(f, pacote, AmbienteDeBackup.Sha256DoArquivo(pacote), dadosAntes, "bomba real");
    }
}

/// <summary>Soma o que passa por Write: prova quantos bytes um preparo gravou.</summary>
internal sealed class FluxoQueSomaBytes : Stream
{
    private readonly Stream _interno;
    private readonly Action<int> _aoGravar;

    public FluxoQueSomaBytes(Stream interno, Action<int> aoGravar)
    {
        _interno = interno;
        _aoGravar = aoGravar;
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
        _aoGravar(buffer.Length);
        _interno.Write(buffer);
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _aoGravar(buffer.Length);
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
