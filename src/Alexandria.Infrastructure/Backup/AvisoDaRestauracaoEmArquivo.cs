using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Aviso da restauracao guardado em <c>&lt;raiz&gt;\avisos\restauracao.json</c> (E6-5, recomendacao 1 do E6-4). Fica FORA de <c>dados\</c>
/// (restaurar nunca o apaga) e FORA do config.json (um config corrompido nao leva o aviso junto). A PARTIDA o grava logo depois da recuperacao,
/// antes de qualquer outra etapa; a interface o le e so o remove quando a pessoa o dispensa. Sobrevive a fechar o aplicativo sem ve-lo.
///
/// Conteudo (formato 1, JSON estrito: campo desconhecido, tipo errado ou mais de 16 KiB = corrompido): desfecho, guid, NOME do backup,
/// contagens, CODIGO do erro e a hora. Sem caminho absoluto e sem texto livre: a mensagem do erro vem do catalogo ao ler. Corrompido nunca derruba:
/// o arquivo e guardado ao lado (<c>.corrompido-AAAAMMDDHHMMSSfff</c>), o fato vai para o log e <see cref="ObterAvisoDaRestauracao"/> devolve null.
/// Gravacao atomica e duravel (temporario + write-through + troca). Uma nova recuperacao com desfecho Restaurado ou NaoRestaurado SUBSTITUI o
/// aviso anterior ainda nao visto; sem restauracao a fazer (ou outra instancia viva) o aviso existente nao e tocado.
/// </summary>
public sealed partial class AvisoDaRestauracaoEmArquivo : IAvisosDoApp
{
    public const int FormatoAtual = 1;
    public const int LimiteDeBytes = 16 * 1024;
    private const int LimiteDoNome = 255;
    private const int TentativasDaTroca = 8;
    private static readonly TimeSpan PausaDaTroca = TimeSpan.FromMilliseconds(25);
    private static readonly HashSet<string> CamposConhecidos = ["formato", "desfecho", "id", "nomeDoBackup", "contagens", "erro", "registradoEm"];
    private static readonly HashSet<string> CamposDasContagens = ["livros", "marcadores", "destaques", "notas"];

    private readonly string _arquivo;
    private readonly TimeProvider _relogio;
    private readonly ILogger _log;
    private readonly object _trava = new();

    public AvisoDaRestauracaoEmArquivo(string caminhoDoArquivo, TimeProvider? relogio = null, ILogger<AvisoDaRestauracaoEmArquivo>? log = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoDoArquivo);
        _arquivo = Path.GetFullPath(caminhoDoArquivo);
        _relogio = relogio ?? TimeProvider.System;
        _log = log ?? NullLogger<AvisoDaRestauracaoEmArquivo>.Instance;
    }

    /// <summary>
    /// Grava o aviso do que a recuperacao fez. So Restaurado e NaoRestaurado geram aviso (devolve true); os demais desfechos nao tocam em nada
    /// (devolve false). Falha de E/S lanca <see cref="IOException"/> ou <see cref="UnauthorizedAccessException"/>: a partida segue sem o aviso.
    /// </summary>
    public bool Gravar(ResultadoDaRecuperacao recuperacao)
    {
        ArgumentNullException.ThrowIfNull(recuperacao);
        if (recuperacao.Desfecho is not (DesfechoDaRecuperacao.Restaurado or DesfechoDaRecuperacao.NaoRestaurado))
        {
            return false;
        }

        var restaurado = recuperacao.Desfecho == DesfechoDaRecuperacao.Restaurado;
        var ambiguo = !restaurado && recuperacao.Erro?.Codigo == CodigosDeErro.Restauracao.EstadoAmbiguo;
        var raiz = new JsonObject
        {
            ["formato"] = FormatoAtual,
            ["desfecho"] = restaurado ? TextoRestaurado : ambiguo ? TextoAmbiguo : TextoNaoRestaurado,
        };
        if (recuperacao.Id is { } id)
        {
            raiz["id"] = id.ToString("N", CultureInfo.InvariantCulture);
        }

        if (NomeSeguro(recuperacao.NomeDoBackup) is { } nome)
        {
            raiz["nomeDoBackup"] = nome;
        }

        if (restaurado && recuperacao.Contagens is { } c)
        {
            raiz["contagens"] = new JsonObject { ["livros"] = c.Livros, ["marcadores"] = c.Marcadores, ["destaques"] = c.Destaques, ["notas"] = c.Notas };
        }

        if (!restaurado)
        {
            var codigo = recuperacao.Erro?.Codigo ?? CodigosDeErro.Restauracao.TrocaFalhou;
            raiz["erro"] = CodigoDeRestauracao().IsMatch(codigo.Valor) ? codigo.Valor : CodigosDeErro.Restauracao.TrocaFalhou.Valor;
        }

        raiz["registradoEm"] = _relogio.GetUtcNow().UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

        var bytes = Encoding.UTF8.GetBytes(raiz.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        lock (_trava)
        {
            var pasta = Path.GetDirectoryName(_arquivo)!;
            Directory.CreateDirectory(pasta);
            var temporario = Path.Combine(pasta, $"restauracao.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    fluxo.Write(bytes);
                    fluxo.Flush(flushToDisk: true);
                }

                Substituir(temporario);
                MovedorAtomico.SincronizarPasta(pasta);
            }
            catch
            {
                TentarApagar(temporario);
                throw;
            }
        }

        return true;
    }

    /// <summary>A troca pode ser recusada um instante se um leitor (ou o antivirus) esta com o arquivo aberto: tenta algumas vezes antes de desistir.</summary>
    private void Substituir(string temporario)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                MovedorAtomico.SubstituirArquivo(temporario, _arquivo);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && tentativa < TentativasDaTroca)
            {
                Thread.Sleep(PausaDaTroca);
            }
        }
    }

    public AvisoDaRestauracao? ObterAvisoDaRestauracao()
    {
        lock (_trava)
        {
            byte[] bytes;
            try
            {
                if (!File.Exists(_arquivo))
                {
                    return null;
                }

                using var fluxo = new FileStream(_arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (fluxo.Length > LimiteDeBytes)
                {
                    return Corrompido("maior que o limite");
                }

                bytes = new byte[fluxo.Length];
                fluxo.ReadExactly(bytes);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _log.LogWarning("Aviso da restauracao: o arquivo nao pode ser lido ({Tipo}); ignorado nesta vez.", e.GetType().Name);
                return null; // pode ser passageiro (antivirus): nao o move nem apaga
            }

            try
            {
                return Interpretar(bytes);
            }
            catch (FormatException e)
            {
                return Corrompido(e.Message);
            }
            catch (Exception e) when (e is JsonException or ArgumentException)
            {
                return Corrompido("JSON invalido");
            }
            catch (DecoderFallbackException)
            {
                return Corrompido("texto invalido");
            }
        }
    }

    public void DispensarAvisoDaRestauracao()
    {
        lock (_trava)
        {
            try
            {
                File.Delete(_arquivo);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _log.LogWarning("Aviso da restauracao: nao foi possivel remover o arquivo ({Tipo}); ele aparecera de novo.", e.GetType().Name);
            }
        }
    }

    private const string TextoRestaurado = "restaurado";
    private const string TextoNaoRestaurado = "nao-restaurado";
    private const string TextoAmbiguo = "ambiguo";

    private static AvisoDaRestauracao Interpretar(byte[] bytes)
    {
        var texto = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('﻿');
        var raiz = JsonNode.Parse(texto) as JsonObject ?? throw new FormatException("a raiz nao e um objeto");
        foreach (var campo in raiz)
        {
            if (!CamposConhecidos.Contains(campo.Key))
            {
                throw new FormatException("campo desconhecido");
            }
        }

        if (Inteiro(raiz, "formato") != FormatoAtual)
        {
            throw new FormatException("formato desconhecido");
        }

        var desfecho = Texto(raiz, "desfecho") switch
        {
            TextoRestaurado => DesfechoDoAviso.Restaurado,
            TextoNaoRestaurado => DesfechoDoAviso.NaoRestaurado,
            TextoAmbiguo => DesfechoDoAviso.Ambiguo,
            _ => throw new FormatException("desfecho invalido"),
        };
        var restaurado = desfecho == DesfechoDoAviso.Restaurado;

        Guid? id = null;
        if (raiz.ContainsKey("id"))
        {
            id = Guid.TryParseExact(Texto(raiz, "id"), "N", out var g) ? g : throw new FormatException("id invalido");
        }

        string? nome = null;
        if (raiz.ContainsKey("nomeDoBackup"))
        {
            nome = NomeSeguro(Texto(raiz, "nomeDoBackup")) ?? throw new FormatException("nome invalido");
        }

        ContagensDoBackup? contagens = null;
        if (raiz.ContainsKey("contagens"))
        {
            var objeto = raiz["contagens"] as JsonObject ?? throw new FormatException("contagens invalidas");
            if (objeto.Count != CamposDasContagens.Count || objeto.Any(c => !CamposDasContagens.Contains(c.Key)))
            {
                throw new FormatException("contagens invalidas");
            }

            contagens = new ContagensDoBackup(Inteiro(objeto, "livros"), Inteiro(objeto, "marcadores"), Inteiro(objeto, "destaques"), Inteiro(objeto, "notas"));
        }

        Erro? erro = null;
        if (raiz.ContainsKey("erro"))
        {
            var codigo = Texto(raiz, "erro");
            if (!CodigoDeRestauracao().IsMatch(codigo))
            {
                throw new FormatException("codigo de erro invalido");
            }

            var conhecido = new CodigoErro(codigo);
            erro = CodigosDeErro.Todos.Contains(conhecido)
                ? CodigosDeErro.ErroPadrao(conhecido)
                : CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.TrocaFalhou);
        }

        if (restaurado && (erro is not null || contagens is null))
        {
            throw new FormatException("restaurado exige contagens e nao tem erro");
        }

        if (!restaurado && (erro is null || contagens is not null))
        {
            throw new FormatException("nao restaurado exige erro e nao tem contagens");
        }

        if (desfecho == DesfechoDoAviso.Ambiguo && erro?.Codigo != CodigosDeErro.Restauracao.EstadoAmbiguo)
        {
            throw new FormatException("ambiguo exige o erro de estado ambiguo");
        }

        var quando = DateTimeOffset.TryParseExact(Texto(raiz, "registradoEm"), "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var q)
            ? q
            : throw new FormatException("data invalida");
        return new AvisoDaRestauracao(desfecho, id, nome, contagens, erro, quando);
    }

    private static string Texto(JsonObject objeto, string campo) =>
        objeto[campo] is JsonValue valor && valor.TryGetValue<string>(out var texto) ? texto : throw new FormatException("campo de texto invalido");

    private static int Inteiro(JsonObject objeto, string campo) =>
        objeto[campo] is JsonValue valor && valor.TryGetValue<int>(out var numero) && numero >= 0 ? numero : throw new FormatException("campo numerico invalido");

    /// <summary>So um nome de arquivo (sem pasta, sem caracter invalido, ate 255): senao null. O nome do backup e do usuario, nunca o caminho.</summary>
    private static string? NomeSeguro(string? nome)
    {
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > LimiteDoNome || nome.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return null;
        }

        return nome;
    }

    private AvisoDaRestauracao? Corrompido(string motivo)
    {
        _log.LogWarning("Aviso da restauracao: arquivo corrompido ({Motivo}); ignorado e guardado ao lado.", motivo);
        try
        {
            var marca = _relogio.GetUtcNow().ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            File.Move(_arquivo, $"{_arquivo}.corrompido-{marca}", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Sem conseguir mover, fica onde esta: a proxima gravacao o substitui.
        }

        return null;
    }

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

    [GeneratedRegex("^restauracao_[a-z_]{1,60}$")]
    private static partial Regex CodigoDeRestauracao();
}
