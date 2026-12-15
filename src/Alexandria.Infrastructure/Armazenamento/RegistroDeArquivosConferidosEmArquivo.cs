using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Backup;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Armazenamento;

/// <summary>
/// <see cref="IRegistroDeArquivosConferidos"/> em <c>&lt;raiz&gt;\avisos\arquivos-alterados.json</c> (E7-5), no padrao de
/// <c>avisos\restauracao.json</c> (<see cref="AvisoDaRestauracaoEmArquivo"/>): FORA de <c>dados\</c> (backup e restauracao nunca o tocam) e
/// SEM mudanca de esquema do banco. Uma entrada por livro (chave: id do livro): tamanho, data (UTC, milissegundos) e SHA-256 observados na
/// ultima conferencia e, se a pessoa dispensou o aviso, o SHA-256 da versao dispensada (a dispensa so vale enquanto o hash observado for esse).
/// <para>
/// Formato 1, JSON estrito: <c>{"formato":1,"livros":[{"id","tamanho","modificadoEm","hash"[,"dispensadoPara"]}]}</c>. Campo desconhecido, tipo errado, id repetido ou
/// invalido, hash que nao seja SHA-256 minusculo, mais de <see cref="LimiteDeEntradas"/> entradas ou mais de <see cref="LimiteDeBytes"/> = arquivo corrompido: vai
/// para o log, e guardado ao lado (<c>.corrompido-AAAAMMDDHHMMSSfff</c>) e o registro recomeca vazio (o aviso volta e o hash e recalculado: sem perda
/// grave). Gravacao atomica e duravel (temporario + write-through + troca). Sem caminho absoluto e sem texto livre no arquivo.
/// </para>
/// <para>
/// Passando de <see cref="LimiteDeEntradas"/> entradas, a conferencia mais antiga SEM dispensa e descartada para dar lugar a nova.
/// Entradas de livros removidos saem em <see cref="RemoverOrfaos"/> (a Estante chama ao carregar a lista).
/// </para>
/// </summary>
public sealed class RegistroDeArquivosConferidosEmArquivo : IRegistroDeArquivosConferidos
{
    public const int FormatoAtual = 1;
    public const int LimiteDeBytes = 2 * 1024 * 1024;
    public const int LimiteDeEntradas = 10_000;
    private const int TentativasDaTroca = 8;
    private const string FormatoDaData = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    private static readonly TimeSpan PausaDaTroca = TimeSpan.FromMilliseconds(25);
    private static readonly HashSet<string> CamposDaRaiz = ["formato", "livros"];
    private static readonly HashSet<string> CamposDaEntrada = ["id", "tamanho", "modificadoEm", "hash", "dispensadoPara"];

    private readonly string _arquivo;
    private readonly TimeProvider _relogio;
    private readonly ILogger _log;
    private readonly object _trava = new();
    private Dictionary<LivroId, Entrada>? _entradas;
    private long _proximaSequencia;

    public RegistroDeArquivosConferidosEmArquivo(string caminhoDoArquivo, TimeProvider? relogio = null, ILogger<RegistroDeArquivosConferidosEmArquivo>? log = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoDoArquivo);
        _arquivo = Path.GetFullPath(caminhoDoArquivo);
        _relogio = relogio ?? TimeProvider.System;
        _log = log ?? NullLogger<RegistroDeArquivosConferidosEmArquivo>.Instance;
    }

    private sealed record Entrada(ObservacaoDoArquivo Arquivo, HashSha256 Hash, HashSha256? Dispensado, long Sequencia);

    public ConferenciaGuardada? Obter(LivroId livro)
    {
        lock (_trava)
        {
            return Carregar() && _entradas!.TryGetValue(livro, out var e) ? Converter(livro, e) : null;
        }
    }

    public bool GuardarConferencia(LivroId livro, ObservacaoDoArquivo arquivo, HashSha256 hash)
    {
        ArgumentNullException.ThrowIfNull(arquivo);
        lock (_trava)
        {
            if (!Carregar())
            {
                return false;
            }

            var dispensado = _entradas!.TryGetValue(livro, out var atual) ? atual.Dispensado : null;
            var novas = new Dictionary<LivroId, Entrada>(_entradas);
            novas.Remove(livro);
            if (novas.Count >= LimiteDeEntradas && !DescartarMaisAntigaSemDispensa(novas))
            {
                return false;
            }

            novas[livro] = new Entrada(arquivo, hash, dispensado, _proximaSequencia++);
            _entradas = novas; // a medida vale na memoria mesmo que o disco recuse: evita recalcular o hash a cada abertura
            return Gravar(novas);
        }
    }

    public bool GuardarDispensa(LivroId livro, HashSha256 versaoDoArquivo)
    {
        lock (_trava)
        {
            if (!Carregar())
            {
                return false;
            }

            var novas = new Dictionary<LivroId, Entrada>(_entradas!);
            if (novas.TryGetValue(livro, out var atual))
            {
                novas[livro] = atual with { Dispensado = versaoDoArquivo };
            }
            else
            {
                if (novas.Count >= LimiteDeEntradas && !DescartarMaisAntigaSemDispensa(novas))
                {
                    return false;
                }

                // Sem medida anterior: a entrada nasce so com a dispensa; o "hash observado" e a propria versao dispensada (a proxima conferencia a substitui).
                novas[livro] = new Entrada(new ObservacaoDoArquivo(1, DateTimeOffset.UnixEpoch), versaoDoArquivo, versaoDoArquivo, _proximaSequencia++);
            }

            if (!Gravar(novas))
            {
                return false; // so vale o que esta no disco: a memoria nao muda
            }

            _entradas = novas;
            return true;
        }
    }

    public int RemoverOrfaos(IReadOnlyCollection<LivroId> livrosExistentes)
    {
        ArgumentNullException.ThrowIfNull(livrosExistentes);
        lock (_trava)
        {
            if (!Carregar() || _entradas!.Count == 0)
            {
                return 0;
            }

            var existentes = livrosExistentes as IReadOnlySet<LivroId> ?? livrosExistentes.ToHashSet();
            var novas = _entradas.Where(p => existentes.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
            var removidas = _entradas.Count - novas.Count;
            if (removidas == 0)
            {
                return 0;
            }

            _entradas = novas;
            Gravar(novas); // melhor esforco: se falhar, as orfas saem na proxima gravacao
            return removidas;
        }
    }

    private static bool DescartarMaisAntigaSemDispensa(Dictionary<LivroId, Entrada> entradas)
    {
        var alvo = entradas.Where(p => p.Value.Dispensado is null).OrderBy(p => p.Value.Sequencia).Select(p => (LivroId?)p.Key).FirstOrDefault();
        return alvo is { } id && entradas.Remove(id);
    }

    private static ConferenciaGuardada Converter(LivroId livro, Entrada e) => new(livro, e.Arquivo, e.Hash, e.Dispensado);

    /// <summary>Le o arquivo uma vez (ou o recria vazio se estiver corrompido). Falso so se o arquivo existe e nao pode ser lido agora (passageiro): tenta de novo na proxima chamada.</summary>
    private bool Carregar()
    {
        if (_entradas is not null)
        {
            return true;
        }

        byte[] bytes;
        try
        {
            if (!File.Exists(_arquivo))
            {
                _entradas = new();
                return true;
            }

            using var fluxo = new FileStream(_arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fluxo.Length > LimiteDeBytes)
            {
                return Recomecar("maior que o limite");
            }

            bytes = new byte[fluxo.Length];
            fluxo.ReadExactly(bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Arquivos alterados: o registro nao pode ser lido ({Tipo}); sem ele nesta vez.", e.GetType().Name);
            return false; // pode ser passageiro (antivirus): nao o move nem o sobrescreve
        }

        try
        {
            _entradas = Interpretar(bytes, out var proxima);
            _proximaSequencia = proxima;
            return true;
        }
        catch (FormatException e)
        {
            return Recomecar(e.Message);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or DecoderFallbackException)
        {
            return Recomecar("JSON invalido");
        }
    }

    private bool Recomecar(string motivo)
    {
        _log.LogWarning("Arquivos alterados: o registro esta corrompido ({Motivo}); ignorado e guardado ao lado.", motivo);
        try
        {
            var marca = _relogio.GetUtcNow().ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            File.Move(_arquivo, $"{_arquivo}.corrompido-{marca}", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Sem conseguir mover, fica onde esta: a proxima gravacao o substitui.
        }

        _entradas = new();
        _proximaSequencia = 0;
        return true;
    }

    private static Dictionary<LivroId, Entrada> Interpretar(byte[] bytes, out long proximaSequencia)
    {
        var texto = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('﻿');
        var raiz = JsonNode.Parse(texto) as JsonObject ?? throw new FormatException("a raiz nao e um objeto");
        if (raiz.Any(c => !CamposDaRaiz.Contains(c.Key)) || !raiz.ContainsKey("formato") || !raiz.ContainsKey("livros"))
        {
            throw new FormatException("campos da raiz invalidos");
        }

        if (Inteiro(raiz, "formato") != FormatoAtual)
        {
            throw new FormatException("formato desconhecido");
        }

        var lista = raiz["livros"] as JsonArray ?? throw new FormatException("livros nao e uma lista");
        if (lista.Count > LimiteDeEntradas)
        {
            throw new FormatException("entradas demais");
        }

        var entradas = new Dictionary<LivroId, Entrada>(lista.Count);
        long sequencia = 0;
        foreach (var item in lista)
        {
            var objeto = item as JsonObject ?? throw new FormatException("entrada invalida");
            if (objeto.Any(c => !CamposDaEntrada.Contains(c.Key)) || !objeto.ContainsKey("id") || !objeto.ContainsKey("tamanho")
                || !objeto.ContainsKey("modificadoEm") || !objeto.ContainsKey("hash"))
            {
                throw new FormatException("campos da entrada invalidos");
            }

            var id = Guid.TryParseExact(Texto(objeto, "id"), "N", out var guid) && guid != Guid.Empty ? new LivroId(guid) : throw new FormatException("id invalido");
            var tamanho = Longo(objeto, "tamanho");
            if (tamanho < 1)
            {
                throw new FormatException("tamanho invalido");
            }

            var modificado = DateTimeOffset.TryParseExact(
                Texto(objeto, "modificadoEm"), FormatoDaData, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var quando)
                ? quando
                : throw new FormatException("data invalida");
            var hash = Hash(Texto(objeto, "hash"));
            HashSha256? dispensado = objeto.ContainsKey("dispensadoPara") ? Hash(Texto(objeto, "dispensadoPara")) : null;
            if (!entradas.TryAdd(id, new Entrada(new ObservacaoDoArquivo(tamanho, modificado), hash, dispensado, sequencia++)))
            {
                throw new FormatException("id repetido");
            }
        }

        proximaSequencia = sequencia;
        return entradas;
    }

    private static HashSha256 Hash(string texto)
    {
        try
        {
            return new HashSha256(texto);
        }
        catch (ArgumentException)
        {
            throw new FormatException("hash invalido");
        }
    }

    private static string Texto(JsonObject objeto, string campo) =>
        objeto[campo] is JsonValue valor && valor.TryGetValue<string>(out var texto) ? texto : throw new FormatException("campo de texto invalido");

    private static int Inteiro(JsonObject objeto, string campo) =>
        objeto[campo] is JsonValue valor && valor.TryGetValue<int>(out var numero) ? numero : throw new FormatException("campo numerico invalido");

    private static long Longo(JsonObject objeto, string campo) =>
        objeto[campo] is JsonValue valor && valor.TryGetValue<long>(out var numero) ? numero : throw new FormatException("campo numerico invalido");

    /// <summary>Grava o conjunto inteiro (atomico). Falha de E/S so vai para o log e devolve false.</summary>
    private bool Gravar(Dictionary<LivroId, Entrada> entradas)
    {
        var bytes = Serializar(entradas);
        if (bytes.Length > LimiteDeBytes)
        {
            _log.LogWarning("Arquivos alterados: o registro passaria do limite de tamanho; nao foi gravado.");
            return false;
        }

        var pasta = Path.GetDirectoryName(_arquivo)!;
        var temporario = Path.Combine(pasta, $"arquivos-alterados.{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(pasta);
            using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fluxo.Write(bytes);
                fluxo.Flush(flushToDisk: true);
            }

            Substituir(temporario);
            MovedorAtomico.SincronizarPasta(pasta);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Arquivos alterados: o registro nao pode ser gravado ({Tipo}).", e.GetType().Name);
            TentarApagar(temporario);
            return false;
        }
    }

    private static byte[] Serializar(Dictionary<LivroId, Entrada> entradas)
    {
        using var memoria = new MemoryStream();
        using (var w = new Utf8JsonWriter(memoria))
        {
            w.WriteStartObject();
            w.WriteNumber("formato", FormatoAtual);
            w.WriteStartArray("livros");
            foreach (var (id, e) in entradas.OrderBy(p => p.Value.Sequencia))
            {
                w.WriteStartObject();
                w.WriteString("id", id.Valor.ToString("N", CultureInfo.InvariantCulture));
                w.WriteNumber("tamanho", e.Arquivo.TamanhoBytes);
                w.WriteString("modificadoEm", e.Arquivo.ModificadoEmUtc.UtcDateTime.ToString(FormatoDaData, CultureInfo.InvariantCulture));
                w.WriteString("hash", e.Hash.Hex);
                if (e.Dispensado is { } dispensado)
                {
                    w.WriteString("dispensadoPara", dispensado.Hex);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return memoria.ToArray();
    }

    /// <summary>A troca pode ser recusada um instante se um leitor (ou o antivirus) esta com o arquivo aberto: tenta algumas vezes antes de desistir.</summary>
    private static void Substituir(string temporario, string destino)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                MovedorAtomico.SubstituirArquivo(temporario, destino);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && tentativa < TentativasDaTroca)
            {
                Thread.Sleep(PausaDaTroca);
            }
        }
    }

    private void Substituir(string temporario) => Substituir(temporario, _arquivo);

    private static void TentarApagar(string caminho)
    {
        try
        {
            File.Delete(caminho);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Sobra de um temporario: inofensivo.
        }
    }
}
