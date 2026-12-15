using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Alexandria.Application.Backup;

namespace Alexandria.Infrastructure.Backup;

/// <summary>Estados do diario (ARCHITECTURE 5.5). O texto de cada um e o que vai no <c>diario.json</c>.</summary>
internal enum EstadoDoDiario
{
    /// <summary>Opcional: area ainda sendo preparada. O produto nao grava (a area em preparo tem o marcador <c>.preparando</c>); se aparecer, a rotina cancela.</summary>
    Preparando,

    /// <summary>Area preparada e verificada; nenhuma renomeacao foi feita.</summary>
    ProntoParaTrocar,

    /// <summary>Gravado ANTES da primeira renomeacao: de agora ate <see cref="Trocado"/> o DISCO diz em que passo a morte ocorreu.</summary>
    Trocando,

    /// <summary>As duas renomeacoes foram feitas; falta conferir o banco novo.</summary>
    Trocado,

    /// <summary>O banco novo passou nas conferencias; falta apagar a copia anterior e o diario.</summary>
    Concluido,

    /// <summary>Uma falha obrigou a desfazer; falta devolver a copia anterior.</summary>
    Revertendo,

    /// <summary>A restauracao nao aconteceu; falta so limpar (e o erro ja foi dado).</summary>
    Falhou,
}

internal static class TextoDoEstado
{
    public static string Para(EstadoDoDiario estado) => estado switch
    {
        EstadoDoDiario.Preparando => "preparando",
        EstadoDoDiario.ProntoParaTrocar => "pronto-para-trocar",
        EstadoDoDiario.Trocando => "trocando",
        EstadoDoDiario.Trocado => "trocado",
        EstadoDoDiario.Concluido => "concluido",
        EstadoDoDiario.Revertendo => "revertendo",
        EstadoDoDiario.Falhou => "falhou",
        _ => throw new ArgumentOutOfRangeException(nameof(estado)),
    };

    public static bool TentarLer(string? texto, out EstadoDoDiario estado)
    {
        foreach (var candidato in Enum.GetValues<EstadoDoDiario>())
        {
            if (string.Equals(texto, Para(candidato), StringComparison.Ordinal))
            {
                estado = candidato;
                return true;
            }
        }

        estado = default;
        return false;
    }
}

/// <summary>Arquivo da area preparada: caminho relativo a <c>dados\</c> (com '/'), tamanho e SHA-256 (minusculas).</summary>
internal sealed record ItemDoDiario(string Caminho, long Tamanho, string Sha256);

/// <summary>
/// Conteudo do <c>diario.json</c>. Os campos de CAMINHO (<see cref="Area"/> e companhia) sao RELATIVOS a raiz do aplicativo e existem so
/// para o diario ser legivel por gente e conferivel: a recuperacao NUNCA abre um caminho tirado daqui. Ela reconstroi tudo da raiz do
/// aplicativo mais o <see cref="Id"/> validado (guid de 32 hex) e exige que estes campos sejam exatamente os esperados.
/// </summary>
internal sealed record DiarioDaRestauracao(
    Guid Id,
    EstadoDoDiario Estado,
    DateTimeOffset CriadoEm,
    string Area,
    int VersaoDoEsquema,
    bool Migrado,
    ContagensDoBackup Contagens,
    ItemDoDiario Banco,
    IReadOnlyList<ItemDoDiario> Pdfs,
    string BackupDeOrigem,
    string? Erro)
{
    public const int VersaoDoFormato = 1;
    public const string NomeDoArquivo = "diario.json";
    public const string NomeDoTemporario = "diario.json.tmp";
    public const string PastaDeDados = "dados";
    public const string PastaAnterior = "dados.anterior";

    public string DadosPreparados => Area + "/" + PastaDeDados;

    public static string AreaEsperada(Guid id, bool naRaizDoApp) =>
        (naRaizDoApp ? "" : "temp/") + PrepararRestauracao.PrefixoDaArea + id.ToString("N");

    public DiarioDaRestauracao Com(EstadoDoDiario estado, string? erro = null) => this with { Estado = estado, Erro = erro ?? Erro };
}

/// <summary>Por que um diario nao foi aceito.</summary>
internal enum ProblemaDoDiario
{
    Nenhum,

    /// <summary>Nao pode ser lido agora (arquivo preso por outro programa, erro de E/S): nada se decide, nada se apaga.</summary>
    Inacessivel,

    /// <summary>Vazio, truncado, JSON invalido, campos a mais ou a menos, selo errado, valores fora do formato.</summary>
    Invalido,

    /// <summary>Versao do formato que este aplicativo nao conhece.</summary>
    VersaoDesconhecida,

    /// <summary>Estado fora da lista.</summary>
    EstadoDesconhecido,

    /// <summary>Caminho (ou id) que nao e o que a raiz do aplicativo reconstruiria: diario forjado ou de outra raiz.</summary>
    CaminhoForjado,
}

internal sealed record LeituraDoDiario(DiarioDaRestauracao? Diario, ProblemaDoDiario Problema)
{
    public static LeituraDoDiario Ok(DiarioDaRestauracao diario) => new(diario, ProblemaDoDiario.Nenhum);

    public static LeituraDoDiario Falha(ProblemaDoDiario problema) => new(null, problema);
}

/// <summary>
/// Formato e gravacao do diario. JSON ESTRITO (sem comentario, virgula sobrando, campo duplicado, campo desconhecido ou faltando) e SELO:
/// um SHA-256 do proprio conteudo, para um arquivo corrompido ou adulterado que ainda seja JSON valido ser recusado. A gravacao e
/// atomica e duravel: grava <c>diario.json.tmp</c>, fsync, renomeia por cima do <c>diario.json</c> (write-through) e tenta sincronizar a pasta;
/// quem le ve SEMPRE o diario inteiro antigo ou o inteiro novo, nunca um meio-termo (torn write).
/// </summary>
internal static partial class ArquivoDoDiario
{
    public const long LimiteDeTamanhoEmBytes = 64L * 1024 * 1024;
    private const int MaximoDePdfs = 1_000_000;

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Minusculo();

    [GeneratedRegex("^restauracao_[a-z_]{1,60}$")]
    private static partial Regex CodigoDeErro();

    // ---------------------------------------------------------------- gravar

    public static void Gravar(string pastaDaArea, DiarioDaRestauracao diario, Func<string, Stream> criarTemporario, Action? aposOTemporario)
    {
        var temporario = Path.Combine(pastaDaArea, DiarioDaRestauracao.NomeDoTemporario);
        var definitivo = Path.Combine(pastaDaArea, DiarioDaRestauracao.NomeDoArquivo);
        var bytes = Serializar(diario);
        try
        {
            using (var fluxo = criarTemporario(temporario))
            {
                fluxo.Write(bytes);
                fluxo.Flush();
                if (fluxo is FileStream arquivo)
                {
                    arquivo.Flush(flushToDisk: true);
                }
            }

            aposOTemporario?.Invoke();
            MovedorAtomico.SubstituirArquivo(temporario, definitivo);
            MovedorAtomico.SincronizarPasta(pastaDaArea);
        }
        catch (IOException)
        {
            TentarApagar(temporario);
            throw;
        }
        catch (UnauthorizedAccessException)
        {
            TentarApagar(temporario);
            throw;
        }
    }

    public static Stream CriarTemporarioPadrao(string caminho) =>
        new FileStream(caminho, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);

    private static void TentarApagar(string caminho)
    {
        try
        {
            File.Delete(caminho);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Sobra inofensiva: a recuperacao a apaga.
        }
    }

    internal static byte[] Serializar(DiarioDaRestauracao diario)
    {
        var semSelo = Escrever(diario, selo: null);
        return Escrever(diario, Convert.ToHexStringLower(SHA256.HashData(semSelo)));
    }

    private static byte[] Escrever(DiarioDaRestauracao d, string? selo)
    {
        using var memoria = new MemoryStream();
        using (var w = new Utf8JsonWriter(memoria, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("versao", DiarioDaRestauracao.VersaoDoFormato);
            w.WriteString("id", d.Id.ToString("N"));
            w.WriteString("estado", TextoDoEstado.Para(d.Estado));
            w.WriteString("criadoEm", d.CriadoEm.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
            w.WriteString("area", d.Area);
            w.WriteString("dadosPreparados", d.DadosPreparados);
            w.WriteString("dadosAtuais", DiarioDaRestauracao.PastaDeDados);
            w.WriteString("dadosAnteriores", DiarioDaRestauracao.PastaAnterior);
            w.WriteNumber("versaoDoEsquema", d.VersaoDoEsquema);
            w.WriteBoolean("migrado", d.Migrado);
            w.WriteStartObject("contagens");
            w.WriteNumber("livros", d.Contagens.Livros);
            w.WriteNumber("marcadores", d.Contagens.Marcadores);
            w.WriteNumber("destaques", d.Contagens.Destaques);
            w.WriteNumber("notas", d.Contagens.Notas);
            w.WriteEndObject();
            w.WriteStartObject("banco");
            w.WriteString("caminho", d.Banco.Caminho);
            w.WriteNumber("tamanho", d.Banco.Tamanho);
            w.WriteString("sha256", d.Banco.Sha256);
            w.WriteEndObject();
            w.WriteStartArray("pdfs");
            foreach (var pdf in d.Pdfs)
            {
                w.WriteStartObject();
                w.WriteString("caminho", pdf.Caminho);
                w.WriteNumber("tamanho", pdf.Tamanho);
                w.WriteString("sha256", pdf.Sha256);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteString("backupDeOrigem", d.BackupDeOrigem);
            if (d.Erro is null)
            {
                w.WriteNull("erro");
            }
            else
            {
                w.WriteString("erro", d.Erro);
            }

            if (selo is not null)
            {
                w.WriteString("selo", selo);
            }

            w.WriteEndObject();
        }

        return memoria.ToArray();
    }

    // ---------------------------------------------------------------- ler

    /// <summary>Le e valida o diario de uma area. <paramref name="idDaPasta"/> e o guid do NOME da pasta onde ele foi achado (a fonte da verdade do id).</summary>
    public static LeituraDoDiario Ler(string pastaDaArea, Guid idDaPasta, bool naRaizDoApp, Func<string, byte[]?>? lerBytes = null)
    {
        var caminho = Path.Combine(pastaDaArea, DiarioDaRestauracao.NomeDoArquivo);
        byte[] bytes;
        try
        {
            var info = new FileInfo(caminho);
            if (!info.Exists || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
            {
                return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
            }

            if (info.Length > LimiteDeTamanhoEmBytes)
            {
                return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
            }

            bytes = (lerBytes ?? LerTudo)(caminho) ?? [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Inacessivel);
        }

        return Interpretar(bytes, idDaPasta, naRaizDoApp);
    }

    private static byte[] LerTudo(string caminho)
    {
        using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
        using var memoria = new MemoryStream();
        fluxo.CopyTo(memoria);
        return memoria.ToArray();
    }

    internal static LeituraDoDiario Interpretar(byte[] bytes, Guid idDaPasta, bool naRaizDoApp)
    {
        if (bytes.Length == 0)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        JsonDocument documento;
        try
        {
            documento = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 8,
                AllowDuplicateProperties = false,
            });
        }
        catch (JsonException)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        using (documento)
        {
            try
            {
                return InterpretarRaiz(documento.RootElement, bytes, idDaPasta, naRaizDoApp);
            }
            catch (Exception e) when (e is InvalidOperationException or FormatException or KeyNotFoundException or OverflowException)
            {
                return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
            }
        }
    }

    private static readonly string[] CamposDaRaiz =
    [
        "versao", "id", "estado", "criadoEm", "area", "dadosPreparados", "dadosAtuais", "dadosAnteriores", "versaoDoEsquema", "migrado",
        "contagens", "banco", "pdfs", "backupDeOrigem", "erro", "selo",
    ];

    private static LeituraDoDiario InterpretarRaiz(JsonElement raiz, byte[] bytes, Guid idDaPasta, bool naRaizDoApp)
    {
        if (raiz.ValueKind != JsonValueKind.Object)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        // A versao vem primeiro: um diario de versao futura pode ter outros campos e nao deve ser lido como "invalido".
        if (!raiz.TryGetProperty("versao", out var versao) || versao.ValueKind != JsonValueKind.Number || !versao.TryGetInt32(out var numero))
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        if (numero != DiarioDaRestauracao.VersaoDoFormato)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.VersaoDesconhecida);
        }

        var nomes = raiz.EnumerateObject().Select(p => p.Name).ToList();
        if (nomes.Count != CamposDaRaiz.Length || CamposDaRaiz.Except(nomes, StringComparer.Ordinal).Any())
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var idTexto = Texto(raiz, "id");
        if (!Guid.TryParseExact(idTexto, "N", out var id) || !string.Equals(idTexto, id.ToString("N"), StringComparison.Ordinal))
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.CaminhoForjado);
        }

        if (!TextoDoEstado.TentarLer(Texto(raiz, "estado"), out var estado))
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.EstadoDesconhecido);
        }

        // Caminhos: tem que ser EXATAMENTE o que a raiz do app reconstruiria para este guid, no lugar onde a pasta foi achada.
        if (id != idDaPasta
            || Texto(raiz, "area") != DiarioDaRestauracao.AreaEsperada(id, naRaizDoApp)
            || Texto(raiz, "dadosPreparados") != DiarioDaRestauracao.AreaEsperada(id, naRaizDoApp) + "/" + DiarioDaRestauracao.PastaDeDados
            || Texto(raiz, "dadosAtuais") != DiarioDaRestauracao.PastaDeDados
            || Texto(raiz, "dadosAnteriores") != DiarioDaRestauracao.PastaAnterior)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.CaminhoForjado);
        }

        if (!DateTimeOffset.TryParseExact(Texto(raiz, "criadoEm"), "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var criadoEm))
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var versaoDoEsquema = Inteiro(raiz, "versaoDoEsquema");
        if (versaoDoEsquema < 1 || raiz.GetProperty("migrado").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var c = raiz.GetProperty("contagens");
        if (c.ValueKind != JsonValueKind.Object || c.EnumerateObject().Count() != 4)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var contagens = new ContagensDoBackup(Inteiro(c, "livros"), Inteiro(c, "marcadores"), Inteiro(c, "destaques"), Inteiro(c, "notas"));
        if (contagens.Livros < 0 || contagens.Marcadores < 0 || contagens.Destaques < 0 || contagens.Notas < 0)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var banco = Item(raiz.GetProperty("banco"));
        if (banco is null || banco.Caminho != "alexandria.db")
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var lista = raiz.GetProperty("pdfs");
        if (lista.ValueKind != JsonValueKind.Array || lista.GetArrayLength() > MaximoDePdfs)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var pdfs = new List<ItemDoDiario>(lista.GetArrayLength());
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var elemento in lista.EnumerateArray())
        {
            var item = Item(elemento);
            if (item is null || item.Caminho == "alexandria.db" || !vistos.Add(item.Caminho))
            {
                return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
            }

            pdfs.Add(item);
        }

        var origem = Texto(raiz, "backupDeOrigem");
        if (origem.Length is 0 or > 260 || origem.Any(ch => char.IsControl(ch) || ch is '/' or '\\' or ':'))
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        string? erro = null;
        var campoErro = raiz.GetProperty("erro");
        if (campoErro.ValueKind == JsonValueKind.String)
        {
            erro = campoErro.GetString();
            if (erro is null || !CodigoDeErro().IsMatch(erro))
            {
                return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
            }
        }
        else if (campoErro.ValueKind != JsonValueKind.Null)
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        var diario = new DiarioDaRestauracao(
            id, estado, criadoEm, Texto(raiz, "area"), versaoDoEsquema, raiz.GetProperty("migrado").GetBoolean(), contagens, banco, pdfs, origem, erro);

        // O selo cobre tudo: reserializar o que foi lido (sem selo) tem que dar o mesmo hash que esta no arquivo.
        var selo = Texto(raiz, "selo");
        if (!Sha256Minusculo().IsMatch(selo)
            || !string.Equals(selo, Convert.ToHexStringLower(SHA256.HashData(Escrever(diario, selo: null))), StringComparison.Ordinal))
        {
            return LeituraDoDiario.Falha(ProblemaDoDiario.Invalido);
        }

        return LeituraDoDiario.Ok(diario);
    }

    private static ItemDoDiario? Item(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object || e.EnumerateObject().Count() != 3)
        {
            return null;
        }

        var caminho = Texto(e, "caminho");
        var tamanho = e.GetProperty("tamanho");
        var sha = Texto(e, "sha256");
        if (!tamanho.TryGetInt64(out var bytes) || bytes < 0 || !Sha256Minusculo().IsMatch(sha) || !ExtratorDoPacote.EhLayoutDeRestauracao(caminho))
        {
            return null;
        }

        return new ItemDoDiario(caminho, bytes, sha);
    }

    private static string Texto(JsonElement e, string nome)
    {
        var campo = e.GetProperty(nome);
        return campo.ValueKind == JsonValueKind.String ? campo.GetString() ?? "" : throw new InvalidOperationException("campo de texto esperado");
    }

    private static int Inteiro(JsonElement e, string nome)
    {
        var campo = e.GetProperty(nome);
        return campo.ValueKind == JsonValueKind.Number && campo.TryGetInt32(out var v) ? v : throw new InvalidOperationException("inteiro esperado");
    }
}
