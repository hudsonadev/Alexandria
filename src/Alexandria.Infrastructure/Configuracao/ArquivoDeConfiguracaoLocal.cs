using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Alexandria.Application.Configuracao;

namespace Alexandria.Infrastructure.Configuracao;

/// <summary>
/// Le e grava o config.json. Leitura tolerante: arquivo ausente, vazio, corrompido, com campo desconhecido,
/// com tipo errado ou valor absurdo nunca derruba o aplicativo; o que nao puder ser lido vira o padrao.
/// Um arquivo corrompido e guardado ao lado (config.json.corrompido-AAAAMMDDHHMMSS) em vez de apagado.
/// A gravacao e atomica (arquivo temporario + troca).
/// </summary>
public sealed class ArquivoDeConfiguracaoLocal
{
    public const int LarguraMinimaDaJanela = 320;
    public const int LimiteDaJanela = 20000;
    public const int LimiteDoNomeDeArquivo = 255;

    private static readonly JsonSerializerOptions OpcoesDeEscrita = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _caminho;
    private readonly TimeProvider _relogio;

    public ArquivoDeConfiguracaoLocal(string caminhoDoArquivo, TimeProvider? relogio = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoDoArquivo);
        _caminho = Path.GetFullPath(caminhoDoArquivo);
        _relogio = relogio ?? TimeProvider.System;
    }

    public ConfiguracaoLocal Ler()
    {
        string texto;
        try
        {
            if (!File.Exists(_caminho))
            {
                return ConfiguracaoLocal.Padrao;
            }

            // Decodificacao estrita: bytes invalidos em UTF-8 contam como arquivo corrompido.
            // GetString nao remove a marca BOM (U+FEFF): o editor do Windows pode te-la gravado.
            texto = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(File.ReadAllBytes(_caminho)).TrimStart('﻿');
        }
        catch (DecoderFallbackException)
        {
            GuardarCorrompido();
            return ConfiguracaoLocal.Padrao;
        }
        catch (IOException)
        {
            return ConfiguracaoLocal.Padrao;
        }
        catch (UnauthorizedAccessException)
        {
            return ConfiguracaoLocal.Padrao;
        }

        if (string.IsNullOrWhiteSpace(texto))
        {
            return ConfiguracaoLocal.Padrao;
        }

        JsonObject? raiz;
        try
        {
            raiz = JsonNode.Parse(texto) as JsonObject;
        }
        catch (JsonException)
        {
            raiz = null;
        }

        if (raiz is null)
        {
            GuardarCorrompido();
            return ConfiguracaoLocal.Padrao;
        }

        return new ConfiguracaoLocal
        {
            UltimoBackupEm = LerData(raiz, "ultimoBackupEm"),
            UltimoBackupNome = LerNomeDeArquivo(raiz, "ultimoBackupNome"),
            UltimoBackupLivros = LerContagem(raiz, "ultimoBackupLivros"),
            UltimoBackupComAviso = LerBooleano(raiz, "ultimoBackupComAviso"),
            PastaDeBackup = LerTexto(raiz, "pastaDeBackup"),
            LarguraDaJanela = LerTamanho(raiz, "larguraDaJanela"),
            AlturaDaJanela = LerTamanho(raiz, "alturaDaJanela"),
            OrdenacaoDaEstante = LerTexto(raiz, "ordenacaoDaEstante"),
            LogDeDepuracao = LerBooleano(raiz, "logDeDepuracao"),
        };
    }

    public void Gravar(ConfiguracaoLocal configuracao)
    {
        ArgumentNullException.ThrowIfNull(configuracao);
        var pasta = Path.GetDirectoryName(_caminho)!;
        Directory.CreateDirectory(pasta);

        var temporario = Path.Combine(pasta, $"config.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporario, JsonSerializer.Serialize(configuracao, OpcoesDeEscrita), new UTF8Encoding(false));
            File.Move(temporario, _caminho, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporario))
            {
                File.Delete(temporario);
            }
        }
    }

    private void GuardarCorrompido()
    {
        try
        {
            var marca = _relogio.GetUtcNow().ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            File.Move(_caminho, $"{_caminho}.corrompido-{marca}", overwrite: true);
        }
        catch (IOException)
        {
            // Sem conseguir mover, o arquivo fica onde esta e a proxima gravacao o substitui.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string? LerTexto(JsonObject raiz, string campo) =>
        raiz[campo] is JsonValue valor && valor.TryGetValue<string>(out var texto) && !string.IsNullOrWhiteSpace(texto)
            ? texto
            : null;

    /// <summary>So o nome de um arquivo: com separador de pasta, caracter invalido ou comprido demais, o campo e ignorado (nunca vira caminho).</summary>
    private static string? LerNomeDeArquivo(JsonObject raiz, string campo)
    {
        var texto = LerTexto(raiz, campo);
        return texto is not null && texto.Length <= LimiteDoNomeDeArquivo && texto.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            ? texto
            : null;
    }

    private static int? LerContagem(JsonObject raiz, string campo) =>
        raiz[campo] is JsonValue valor && valor.TryGetValue<int>(out var numero) && numero >= 0 ? numero : null;

    private static int? LerTamanho(JsonObject raiz, string campo) =>
        raiz[campo] is JsonValue valor && valor.TryGetValue<int>(out var numero)
            && numero >= LarguraMinimaDaJanela && numero <= LimiteDaJanela
                ? numero
                : null;

    private static bool LerBooleano(JsonObject raiz, string campo) =>
        raiz[campo] is JsonValue valor && valor.TryGetValue<bool>(out var booleano) && booleano;

    private static DateTimeOffset? LerData(JsonObject raiz, string campo) =>
        raiz[campo] is JsonValue valor && valor.TryGetValue<string>(out var texto)
            && DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var data)
                ? data
                : null;
}
