using System.Text.RegularExpressions;
using Alexandria.Application.Capas;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Infrastructure.Capas;

/// <summary>
/// <see cref="ICacheDeCapas"/> em <c>&lt;Raiz&gt;\cache\covers\v&lt;versao&gt;\</c>. A subpasta leva a versao do gerador (render, codificador, qualidade): mudar o algoritmo e subir o numero
/// invalida tudo, e a varredura apaga as pastas das versoes antigas. Escrita atomica (<c>.tmp</c> na mesma pasta + troca de nome), leitura que trata arquivo ruim como ausente,
/// teto de tamanho que apaga os mais antigos primeiro. Nenhum caminho vem de dado do usuario (so hash hexadecimal, numeros e nomes fixos).
/// </summary>
public sealed partial class CacheDeCapasEmDisco : ICacheDeCapas
{
    /// <summary>Versao atual do gerador de miniaturas (render PDFium BGRA + JPEG q85 do WPF).</summary>
    public const int VersaoDoGerador = 1;

    /// <summary>Teto do cache: 200 MB (proposta aprovada; 100 livros ocupam ~2 MB, entao so protege contra defeito).</summary>
    public const long TetoPadraoEmBytes = 200L * 1024 * 1024;

    /// <summary>Um JPEG de capa tem dezenas de KB; acima disto o arquivo nao e uma miniatura nossa e e tratado como corrompido.</summary>
    private const long TamanhoMaximoDeUmaCapa = 8L * 1024 * 1024;

    /// <summary>Um .tmp mais novo que isto pode ser uma escrita em andamento; so os mais velhos sao abandonados.</summary>
    private static readonly TimeSpan IdadeDoTemporarioAbandonado = TimeSpan.FromMinutes(10);

    private readonly string _raiz;
    private readonly string _pasta;
    private readonly long _teto;
    private readonly TimeProvider _relogio;
    private readonly ILogger<CacheDeCapasEmDisco>? _log;
    private readonly object _trava = new();

    /// <param name="raiz"><see cref="Armazenamento.PastasDoAplicativo.CacheDeCapas"/>.</param>
    public CacheDeCapasEmDisco(string raiz, long tetoEmBytes = TetoPadraoEmBytes, TimeProvider? relogio = null, ILogger<CacheDeCapasEmDisco>? log = null, int versaoDoGerador = VersaoDoGerador)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raiz);
        ArgumentOutOfRangeException.ThrowIfLessThan(tetoEmBytes, 1L);
        ArgumentOutOfRangeException.ThrowIfLessThan(versaoDoGerador, 1);
        _raiz = Path.GetFullPath(raiz);
        _pasta = Path.Combine(_raiz, $"v{versaoDoGerador}");
        _teto = tetoEmBytes;
        _relogio = relogio ?? TimeProvider.System;
        _log = log;
    }

    /// <summary>A pasta da versao atual do gerador (onde ficam os JPEGs).</summary>
    public string Pasta => _pasta;

    public CapaEmCache? Ler(ChaveDaCapa chave)
    {
        var caminho = Path.Combine(_pasta, chave.NomeDoArquivo);
        try
        {
            var info = new FileInfo(caminho);
            if (!info.Exists)
            {
                return null;
            }

            if (info.Length is 0 or > TamanhoMaximoDeUmaCapa)
            {
                Descartar(caminho);
                return null;
            }

            var bytes = File.ReadAllBytes(caminho);
            if (!LeitorDeJpeg.TentarLerDimensoes(bytes, out var largura, out var altura) || altura != chave.Altura)
            {
                Descartar(caminho);
                return null;
            }

            return new CapaEmCache(caminho, largura, altura);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log?.LogDebug(e, "Cache de capas: nao foi possivel ler {Arquivo}; tratado como ausente.", chave.NomeDoArquivo);
            return null;
        }
    }

    public bool Gravar(ChaveDaCapa chave, ReadOnlySpan<byte> jpeg)
    {
        if (!LeitorDeJpeg.TentarLerDimensoes(jpeg, out _, out var altura) || altura != chave.Altura || jpeg.Length > TamanhoMaximoDeUmaCapa)
        {
            return false; // nunca grava no cache o que a leitura recusaria
        }

        var final = Path.Combine(_pasta, chave.NomeDoArquivo);
        var temporario = Path.Combine(_pasta, $"{chave.NomeDoArquivo}.{Guid.NewGuid():N}.tmp");
        try
        {
            Directory.CreateDirectory(_pasta);
            using (var fluxo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, 16 * 1024))
            {
                fluxo.Write(jpeg);
                fluxo.Flush(flushToDisk: true);
            }

            File.Move(temporario, final, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log?.LogWarning(e, "Cache de capas: nao foi possivel gravar {Arquivo}.", chave.NomeDoArquivo);
            Descartar(temporario);
            return false;
        }

        Podar(final);
        return true;
    }

    public int RemoverOrfaos(IReadOnlySet<HashSha256> hashesDosLivros)
    {
        ArgumentNullException.ThrowIfNull(hashesDosLivros);
        var apagados = 0;
        try
        {
            if (!Directory.Exists(_raiz))
            {
                return 0;
            }

            lock (_trava)
            {
                // Versoes antigas do gerador: a pasta inteira.
                foreach (var pasta in Directory.EnumerateDirectories(_raiz))
                {
                    if (PastaDeVersao().IsMatch(Path.GetFileName(pasta)) && !string.Equals(pasta, _pasta, StringComparison.OrdinalIgnoreCase))
                    {
                        apagados += ApagarPasta(pasta);
                    }
                }

                if (!Directory.Exists(_pasta))
                {
                    return apagados;
                }

                var agora = _relogio.GetUtcNow();
                foreach (var arquivo in Directory.EnumerateFiles(_pasta))
                {
                    var nome = Path.GetFileName(arquivo);
                    if (nome.EndsWith(".tmp", StringComparison.Ordinal))
                    {
                        if (agora - File.GetLastWriteTimeUtc(arquivo) > IdadeDoTemporarioAbandonado && Descartar(arquivo))
                        {
                            apagados++;
                        }

                        continue;
                    }

                    var nomeDeCapa = NomeDeCapa().Match(nome);
                    if (nomeDeCapa.Success && !hashesDosLivros.Contains(new HashSha256(nomeDeCapa.Groups["hash"].Value)) && Descartar(arquivo))
                    {
                        apagados++;
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log?.LogWarning(e, "Cache de capas: a varredura de orfaos parou no meio.");
        }

        return apagados;
    }

    /// <summary>Se o cache passou do teto, apaga os mais antigos (data de gravacao) ate caber; nunca apaga <paramref name="recemGravado"/>.</summary>
    private void Podar(string recemGravado)
    {
        try
        {
            lock (_trava)
            {
                var arquivos = new DirectoryInfo(_pasta).EnumerateFiles("*.jpg").OrderBy(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal).ToList();
                var total = arquivos.Sum(f => f.Length);
                foreach (var arquivo in arquivos)
                {
                    if (total <= _teto)
                    {
                        break;
                    }

                    if (string.Equals(arquivo.FullName, recemGravado, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var tamanho = arquivo.Length;
                    if (Descartar(arquivo.FullName))
                    {
                        total -= tamanho;
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log?.LogDebug(e, "Cache de capas: nao foi possivel aplicar o teto de tamanho.");
        }
    }

    private int ApagarPasta(string pasta)
    {
        try
        {
            var arquivos = Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories).Count();
            Directory.Delete(pasta, recursive: true);
            return arquivos;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log?.LogDebug(e, "Cache de capas: nao foi possivel apagar uma pasta de versao antiga.");
            return 0;
        }
    }

    private bool Descartar(string caminho)
    {
        try
        {
            File.Delete(caminho);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [GeneratedRegex("^v[0-9]+$")]
    private static partial Regex PastaDeVersao();

    [GeneratedRegex("^(?<hash>[0-9a-f]{64})-p[0-9]+-h[0-9]+\\.jpg$")]
    private static partial Regex NomeDeCapa();
}
