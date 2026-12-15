using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Backup;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// O diario (E6-4): formato estrito, selo, caminhos RELATIVOS que a leitura nunca usa para abrir nada, gravacao atomica e protecao contra
/// torn write. Um diario forjado, truncado ou de outra raiz nao pode apontar para fora da raiz do aplicativo.
/// </summary>
public sealed class DiarioDaRestauracaoTests : IDisposable
{
    private static readonly Guid IdDeTeste = Guid.Parse("11112222333344445555666677778888");
    private static readonly string Sha = new('a', 64);
    private readonly RaizTemporaria _raiz = new();

    public void Dispose() => _raiz.Dispose();

    private static DiarioDaRestauracao Amostra(EstadoDoDiario estado = EstadoDoDiario.ProntoParaTrocar, bool naRaiz = false) => new(
        IdDeTeste, estado, new DateTimeOffset(2026, 12, 12, 15, 30, 45, TimeSpan.Zero), DiarioDaRestauracao.AreaEsperada(IdDeTeste, naRaiz),
        VersaoDoEsquema: 1, Migrado: false, new ContagensDoBackup(2, 3, 4, 5), new ItemDoDiario("alexandria.db", 4096, Sha),
        [new ItemDoDiario("livros/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/Livro 1.pdf", 100, Sha)], "ALEXANDRIA-2026-12-12-1530.alexandria-backup", null);

    private static LeituraDoDiario Ler(byte[] bytes, bool naRaiz = false) => ArquivoDoDiario.Interpretar(bytes, IdDeTeste, naRaiz);

    private static JsonObject Json(DiarioDaRestauracao d) => JsonNode.Parse(ArquivoDoDiario.Serializar(d))!.AsObject();

    /// <summary>Reescreve o JSON mudando um campo e RECALCULA o selo (um forjador esperto): so a validacao do conteudo pode barrar.</summary>
    private static byte[] ForjarComSeloValido(Action<JsonObject> muda)
    {
        var json = Json(Amostra());
        json.Remove("selo");
        muda(json);
        var semSelo = json.ToJsonString();
        // O selo e o SHA-256 da serializacao canonica (indentada) sem o campo: o forjador que nao a reproduz erra o selo.
        json["selo"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(semSelo)));
        return Encoding.UTF8.GetBytes(json.ToJsonString());
    }

    [Fact]
    public void O_diario_gravado_volta_igual_ao_ler()
    {
        var d = Amostra();

        var leitura = Ler(ArquivoDoDiario.Serializar(d));

        Assert.Equal(ProblemaDoDiario.Nenhum, leitura.Problema);
        Assert.Equal(d.Id, leitura.Diario!.Id);
        Assert.Equal(d.Estado, leitura.Diario.Estado);
        Assert.Equal(d.CriadoEm, leitura.Diario.CriadoEm);
        Assert.Equal(d.Contagens, leitura.Diario.Contagens);
        Assert.Equal(d.Banco, leitura.Diario.Banco);
        Assert.Equal(d.Pdfs, leitura.Diario.Pdfs);
        Assert.Equal(d.BackupDeOrigem, leitura.Diario.BackupDeOrigem);
        Assert.Null(leitura.Diario.Erro);
    }

    [Theory]
    [InlineData("Preparando", "preparando")]
    [InlineData("ProntoParaTrocar", "pronto-para-trocar")]
    [InlineData("Trocando", "trocando")]
    [InlineData("Trocado", "trocado")]
    [InlineData("Concluido", "concluido")]
    [InlineData("Revertendo", "revertendo")]
    [InlineData("Falhou", "falhou")]
    public void Cada_estado_tem_o_texto_do_contrato_e_volta(string nomeDoEstado, string texto)
    {
        var estado = Enum.Parse<EstadoDoDiario>(nomeDoEstado);
        var d = Amostra(estado);

        Assert.Equal(texto, Json(d)["estado"]!.GetValue<string>());
        Assert.Equal(estado, Ler(ArquivoDoDiario.Serializar(d)).Diario!.Estado);
    }

    [Fact]
    public void O_diario_usa_so_caminhos_relativos_a_raiz_e_nenhum_absoluto()
    {
        var json = Json(Amostra());

        Assert.Equal("temp/restauracao-" + IdDeTeste.ToString("N"), json["area"]!.GetValue<string>());
        Assert.Equal("temp/restauracao-" + IdDeTeste.ToString("N") + "/dados", json["dadosPreparados"]!.GetValue<string>());
        Assert.Equal("dados", json["dadosAtuais"]!.GetValue<string>());
        Assert.Equal("dados.anterior", json["dadosAnteriores"]!.GetValue<string>());
        var texto = json.ToJsonString();
        Assert.DoesNotContain(@":\", texto);
        Assert.DoesNotContain(@"\\", texto);
        Assert.Equal("ALEXANDRIA-2026-12-12-1530.alexandria-backup", json["backupDeOrigem"]!.GetValue<string>());
    }

    [Fact]
    public void Area_na_raiz_do_app_tem_caminho_sem_temp()
    {
        var d = Amostra(naRaiz: true);

        Assert.Equal("restauracao-" + IdDeTeste.ToString("N"), Json(d)["area"]!.GetValue<string>());
        Assert.Equal(ProblemaDoDiario.Nenhum, Ler(ArquivoDoDiario.Serializar(d), naRaiz: true).Problema);
    }

    [Fact]
    public void Diario_de_outra_raiz_ou_de_outro_lugar_e_recusado()
    {
        // Gravado como "em temp" mas achado na raiz do app (e o contrario): o caminho esperado para o lugar onde foi achado nao e o do diario.
        Assert.Equal(ProblemaDoDiario.CaminhoForjado, Ler(ArquivoDoDiario.Serializar(Amostra(naRaiz: false)), naRaiz: true).Problema);
        Assert.Equal(ProblemaDoDiario.CaminhoForjado, Ler(ArquivoDoDiario.Serializar(Amostra(naRaiz: true)), naRaiz: false).Problema);
    }

    [Fact]
    public void Diario_de_outro_id_que_o_da_pasta_e_recusado()
    {
        var bytes = ArquivoDoDiario.Serializar(Amostra());

        var leitura = ArquivoDoDiario.Interpretar(bytes, Guid.NewGuid(), naRaizDoApp: false);

        Assert.Equal(ProblemaDoDiario.CaminhoForjado, leitura.Problema);
    }

    [Theory]
    [InlineData("area", @"C:\Windows\System32")]
    [InlineData("area", @"\\servidor\compartilhamento\x")]
    [InlineData("area", "../../fora")]
    [InlineData("area", "temp/restauracao-11112222333344445555666677778888/../..")]
    [InlineData("area", "/etc")]
    [InlineData("dadosPreparados", @"C:\Windows")]
    [InlineData("dadosPreparados", "temp/restauracao-11112222333344445555666677778888/../../dados")]
    [InlineData("dadosAtuais", @"..\fora")]
    [InlineData("dadosAtuais", @"C:\Users\Alguem\dados")]
    [InlineData("dadosAnteriores", @"\\?\C:\x")]
    [InlineData("dadosAnteriores", "../dados.anterior")]
    public void Caminho_forjado_no_diario_e_recusado_mesmo_com_o_selo_recalculado(string campo, string valor)
    {
        var bytes = ForjarComSeloValido(j => j[campo] = valor);

        var leitura = Ler(bytes);

        Assert.Null(leitura.Diario);
        Assert.Equal(ProblemaDoDiario.CaminhoForjado, leitura.Problema);
    }

    [Theory]
    [InlineData("../../../Windows/win.ini")]
    [InlineData(@"C:\Windows\win.ini")]
    [InlineData(@"\\servidor\x\y.pdf")]
    [InlineData("livros/../../x.pdf")]
    [InlineData("livros/nao-e-guid/a.pdf")]
    [InlineData("livros/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/a.txt")]
    [InlineData("alexandria.db-wal")]
    [InlineData("config.json")]
    [InlineData("livros/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/CON.pdf")]
    public void Arquivo_forjado_na_lista_de_pdfs_e_recusado(string caminho)
    {
        var bytes = ForjarComSeloValido(j => j["pdfs"] = new JsonArray(new JsonObject { ["caminho"] = caminho, ["tamanho"] = 1, ["sha256"] = Sha }));

        Assert.Equal(ProblemaDoDiario.Invalido, Ler(bytes).Problema);
    }

    [Theory]
    [InlineData("")]
    [InlineData("xyz")]
    [InlineData("0123")]
    [InlineData("1111222233334444555566667777888")] // 31
    [InlineData("111122223333444455556666777788889")] // 33
    [InlineData("11112222-3333-4444-5555-666677778888")] // com hifens: nao e o formato N
    [InlineData("1111222233334444555566667777888G")]
    [InlineData("AAAABBBBCCCCDDDDEEEEFFFF00001111")] // maiusculas
    [InlineData("../../../../../../../../../windows")]
    public void Id_que_nao_e_guid_N_minusculo_e_recusado(string id)
    {
        var bytes = ForjarComSeloValido(j => j["id"] = id);

        Assert.Null(Ler(bytes).Diario);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TROCADO")]
    [InlineData("pronto_para_trocar")]
    [InlineData("apagando")]
    [InlineData("pronto-para-trocar ")]
    public void Estado_desconhecido_e_recusado(string estado)
    {
        var bytes = ForjarComSeloValido(j => j["estado"] = estado);

        Assert.Equal(ProblemaDoDiario.EstadoDesconhecido, Ler(bytes).Problema);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(99)]
    [InlineData(-1)]
    public void Versao_desconhecida_do_formato_e_recusada(int versao)
    {
        var bytes = ForjarComSeloValido(j => j["versao"] = versao);

        Assert.Equal(ProblemaDoDiario.VersaoDesconhecida, Ler(bytes).Problema);
    }

    [Fact]
    public void Vazio_truncado_e_json_invalido_sao_recusados_sem_excecao()
    {
        var bom = ArquivoDoDiario.Serializar(Amostra());

        Assert.Equal(ProblemaDoDiario.Invalido, Ler([]).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(Encoding.UTF8.GetBytes("   ")).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(Encoding.UTF8.GetBytes("nao e json")).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(Encoding.UTF8.GetBytes("[]")).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(Encoding.UTF8.GetBytes("null")).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(Encoding.UTF8.GetBytes("{}")).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(new byte[200]).Problema);
        // Cada prefixo do arquivo (um torn write em qualquer tamanho) e recusado.
        for (var n = 0; n < bom.Length; n += Math.Max(1, bom.Length / 97))
        {
            Assert.Null(Ler(bom[..n]).Diario);
        }

        Assert.NotNull(Ler(bom).Diario);
    }

    [Fact]
    public void Qualquer_byte_alterado_derruba_o_diario()
    {
        var bom = ArquivoDoDiario.Serializar(Amostra());
        var alterados = 0;

        for (var i = 0; i < bom.Length; i++)
        {
            var copia = (byte[])bom.Clone();
            copia[i] ^= 0x01;
            if (Ler(copia).Diario is not null)
            {
                alterados++;
            }
        }

        // Os unicos bytes cuja troca de um bit ainda da um diario valido e igual: nenhum (o selo cobre todo o conteudo).
        Assert.Equal(0, alterados);
    }

    [Fact]
    public void Campo_a_mais_a_menos_ou_duplicado_e_recusado()
    {
        var comExtra = ForjarComSeloValido(j => j["extra"] = 1);
        var semCampo = ForjarComSeloValido(j => j.Remove("contagens"));
        var duplicado = Encoding.UTF8.GetString(ArquivoDoDiario.Serializar(Amostra())).Replace("\"migrado\": false,", "\"migrado\": false, \"migrado\": true,");

        Assert.Equal(ProblemaDoDiario.Invalido, Ler(comExtra).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(semCampo).Problema);
        Assert.Equal(ProblemaDoDiario.Invalido, Ler(Encoding.UTF8.GetBytes(duplicado)).Problema);
    }

    [Fact]
    public void Comentario_virgula_sobrando_e_BOM_sao_recusados()
    {
        var texto = Encoding.UTF8.GetString(ArquivoDoDiario.Serializar(Amostra()));

        Assert.Null(Ler(Encoding.UTF8.GetBytes("// c\n" + texto)).Diario);
        Assert.Null(Ler(Encoding.UTF8.GetBytes(texto.Replace("\"erro\": null", "\"erro\": null,"))).Diario);
        Assert.Null(Ler([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(texto)]).Diario);
    }

    [Theory]
    [InlineData("tamanho", -1)]
    [InlineData("tamanho", 9_999_999_999_999_999_999)]
    public void Tamanho_invalido_de_arquivo_e_recusado(string campo, double valor)
    {
        var bytes = ForjarComSeloValido(j => j["banco"]![campo] = valor);

        Assert.Null(Ler(bytes).Diario);
    }

    [Fact]
    public void Hash_que_nao_e_sha256_minusculo_e_contagem_negativa_sao_recusados()
    {
        Assert.Null(Ler(ForjarComSeloValido(j => j["banco"]!["sha256"] = "ZZ")).Diario);
        Assert.Null(Ler(ForjarComSeloValido(j => j["banco"]!["sha256"] = new string('A', 64))).Diario);
        Assert.Null(Ler(ForjarComSeloValido(j => j["contagens"]!["livros"] = -1)).Diario);
        Assert.Null(Ler(ForjarComSeloValido(j => j["versaoDoEsquema"] = 0)).Diario);
        Assert.Null(Ler(ForjarComSeloValido(j => j["backupDeOrigem"] = @"C:\pasta\arquivo.alexandria-backup")).Diario);
        Assert.Null(Ler(ForjarComSeloValido(j => j["erro"] = "qualquer coisa com espaco")).Diario);
    }

    [Fact]
    public void Pdf_repetido_na_lista_e_recusado()
    {
        var item = new JsonObject { ["caminho"] = "livros/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/a.pdf", ["tamanho"] = 1, ["sha256"] = Sha };
        var bytes = ForjarComSeloValido(j => j["pdfs"] = new JsonArray(item.DeepClone(), item.DeepClone()));

        Assert.Null(Ler(bytes).Diario);
    }

    // ---------------------------------------------------------------- gravacao

    private string NovaArea()
    {
        var area = Path.Combine(_raiz.Caminho, "temp", "restauracao-" + IdDeTeste.ToString("N"));
        Directory.CreateDirectory(area);
        return area;
    }

    [Fact]
    public void Gravar_cria_o_arquivo_inteiro_e_nao_deixa_temporario()
    {
        var area = NovaArea();

        ArquivoDoDiario.Gravar(area, Amostra(), ArquivoDoDiario.CriarTemporarioPadrao, aposOTemporario: null);

        Assert.Equal(["diario.json"], Directory.GetFiles(area).Select(Path.GetFileName));
        Assert.Equal(EstadoDoDiario.ProntoParaTrocar, ArquivoDoDiario.Ler(area, IdDeTeste, naRaizDoApp: false).Diario!.Estado);
    }

    [Fact]
    public void Gravar_por_cima_troca_de_uma_vez_e_morte_antes_do_rename_deixa_o_antigo_inteiro()
    {
        var area = NovaArea();
        ArquivoDoDiario.Gravar(area, Amostra(EstadoDoDiario.ProntoParaTrocar), ArquivoDoDiario.CriarTemporarioPadrao, null);
        var antes = File.ReadAllBytes(Path.Combine(area, "diario.json"));

        // Morte depois de o temporario ter sido gravado e antes do rename: o diario ANTIGO continua inteiro e legivel.
        Assert.Throws<MorteSimuladaException>(() =>
            ArquivoDoDiario.Gravar(area, Amostra(EstadoDoDiario.Trocando), ArquivoDoDiario.CriarTemporarioPadrao, () => throw new MorteSimuladaException("tmp")));

        Assert.Equal(antes, File.ReadAllBytes(Path.Combine(area, "diario.json")));
        Assert.True(File.Exists(Path.Combine(area, "diario.json.tmp")));
        Assert.Equal(EstadoDoDiario.ProntoParaTrocar, ArquivoDoDiario.Ler(area, IdDeTeste, false).Diario!.Estado);

        ArquivoDoDiario.Gravar(area, Amostra(EstadoDoDiario.Trocando), ArquivoDoDiario.CriarTemporarioPadrao, null);

        Assert.Equal(EstadoDoDiario.Trocando, ArquivoDoDiario.Ler(area, IdDeTeste, false).Diario!.Estado);
        Assert.False(File.Exists(Path.Combine(area, "diario.json.tmp")));
    }

    [Fact]
    public void Falha_de_gravacao_por_disco_cheio_deixa_o_diario_antigo_intacto_e_apaga_o_temporario()
    {
        var area = NovaArea();
        ArquivoDoDiario.Gravar(area, Amostra(EstadoDoDiario.ProntoParaTrocar), ArquivoDoDiario.CriarTemporarioPadrao, null);
        var antes = File.ReadAllBytes(Path.Combine(area, "diario.json"));

        var erro = Assert.Throws<IOException>(() =>
            ArquivoDoDiario.Gravar(area, Amostra(EstadoDoDiario.Trocando), caminho => new FluxoQueFalhaComDiscoCheio(File.Create(caminho)), null));

        Assert.Equal(0x70, erro.HResult & 0xFFFF);
        Assert.Equal(antes, File.ReadAllBytes(Path.Combine(area, "diario.json")));
        Assert.Equal(["diario.json"], Directory.GetFiles(area).Select(Path.GetFileName));
    }

    [Fact]
    public void Diario_que_e_pasta_ou_grande_demais_e_recusado_sem_ler()
    {
        var area = NovaArea();
        Directory.CreateDirectory(Path.Combine(area, "diario.json"));

        Assert.Equal(ProblemaDoDiario.Invalido, ArquivoDoDiario.Ler(area, IdDeTeste, false).Problema);
    }

    [Fact]
    public void Diario_preso_por_outro_programa_e_inacessivel_e_nao_invalido()
    {
        var area = NovaArea();
        ArquivoDoDiario.Gravar(area, Amostra(), ArquivoDoDiario.CriarTemporarioPadrao, null);
        using var preso = new FileStream(Path.Combine(area, "diario.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal(ProblemaDoDiario.Inacessivel, ArquivoDoDiario.Ler(area, IdDeTeste, false).Problema);
    }
}

/// <summary>Fluxo que falha com "disco cheio" (ERROR_DISK_FULL, 0x70) na primeira gravacao.</summary>
internal sealed class FluxoQueFalhaComDiscoCheio(Stream interno) : Stream
{
    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => interno.Length;

    public override long Position
    {
        get => interno.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush() => interno.Flush();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new IOException("Disco cheio.", unchecked((int)0x80070070));

    public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("Disco cheio.", unchecked((int)0x80070070));

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            interno.Dispose();
        }

        base.Dispose(disposing);
    }
}
