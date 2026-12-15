using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Desktop.Viewer;

/// <summary>Pedido ao host virtual de livros, ja separado do WebView2 (para testar a logica sem janela).</summary>
public sealed record RequisicaoDeLivro(string Metodo, string Caminho, string? Origem, string? Range);

/// <summary>Resposta HTTP montada pelo host. O corpo (se houver) e do chamador, que o descarta.</summary>
public sealed class RespostaDeLivro
{
    public RespostaDeLivro(int status, string motivo, IReadOnlyList<KeyValuePair<string, string>> cabecalhos, Stream? corpo)
    {
        Status = status;
        Motivo = motivo;
        Cabecalhos = cabecalhos;
        Corpo = corpo;
    }

    public int Status { get; }

    public string Motivo { get; }

    public IReadOnlyList<KeyValuePair<string, string>> Cabecalhos { get; }

    public Stream? Corpo { get; }

    public string? Cabecalho(string nome) =>
        Cabecalhos.FirstOrDefault(c => string.Equals(c.Key, nome, StringComparison.OrdinalIgnoreCase)).Value;
}

/// <summary>
/// Atende o PDF do livro em <c>https://livros.alexandria.local/&lt;token&gt;.pdf</c> (ARCHITECTURE 3.3, plano B do
/// host virtual de pasta). Escolha deliberada: o viewer nunca ve um caminho nem o nome do arquivo, e so alcanca os
/// PDFs que o host publicou (cada publicacao vale um token aleatorio de 128 bits, revogado ao fechar o livro).
/// O host virtual de pasta do WebView2 entrega 200 sem Content-Length nem Accept-Ranges (spike E3-S1, 3.1) e expoe a
/// pasta toda; aqui o Range e tratado por conta propria, com cabecalhos corretos, so GET/HEAD/OPTIONS e so para a
/// origem do viewer. Somente leitura: nada aqui abre arquivo para escrita.
/// </summary>
public sealed partial class ServidorDeLivrosVirtuais
{
    /// <summary>Teto de bytes por resposta: faixas maiores sao encurtadas (legal em 206) e leitura inteira so ate este tamanho.</summary>
    public const int MaximoDeBytesPorResposta = 16 * 1024 * 1024;

    private readonly ConcurrentDictionary<string, string> _tokens = new(StringComparer.Ordinal);

    [GeneratedRegex("^/([0-9a-f]{32})\\.pdf$", RegexOptions.CultureInvariant)]
    private static partial Regex CaminhoDeLivro();

    public int PublicacoesAtivas => _tokens.Count;

    /// <summary>Publica um PDF ja resolvido pelo armazenamento. Devolve a URL virtual; o caminho fica so na memoria do host.</summary>
    public Resultado<string> Publicar(string caminhoAbsoluto)
    {
        if (string.IsNullOrWhiteSpace(caminhoAbsoluto) || !Path.IsPathFullyQualified(caminhoAbsoluto))
        {
            return Resultado<string>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.CaminhoInvalido));
        }

        if (!File.Exists(caminhoAbsoluto))
        {
            return Resultado<string>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.ArquivoAusente));
        }

        var token = RandomNumberGenerator.GetHexString(32, lowercase: true);
        _tokens[token] = caminhoAbsoluto;
        return Resultado<string>.Ok(HostsDoViewer.MontarUrlDeLivro(token));
    }

    /// <summary>Revoga a publicacao (idempotente). URL desconhecida ou malformada e ignorada.</summary>
    public void Revogar(string? url)
    {
        if (url is not null && HostsDoViewer.UrlDeLivro().IsMatch(url))
        {
            _tokens.TryRemove(url[(HostsDoViewer.OrigemDosLivros.Length + 1)..^4], out _);
        }
    }

    public void RevogarTudo() => _tokens.Clear();

    public RespostaDeLivro Responder(RequisicaoDeLivro requisicao)
    {
        ArgumentNullException.ThrowIfNull(requisicao);
        if (!string.Equals(requisicao.Origem, HostsDoViewer.OrigemDoViewer, StringComparison.Ordinal))
        {
            return Simples(403, "Forbidden");
        }

        var metodo = requisicao.Metodo.ToUpperInvariant();
        if (metodo == "OPTIONS")
        {
            return new RespostaDeLivro(204, "No Content", CabecalhosDeCors(
                ("Access-Control-Allow-Methods", "GET, HEAD, OPTIONS"),
                ("Access-Control-Allow-Headers", "Range"),
                ("Access-Control-Max-Age", "600")), null);
        }

        if (metodo is not ("GET" or "HEAD"))
        {
            return Simples(405, "Method Not Allowed");
        }

        var m = CaminhoDeLivro().Match(requisicao.Caminho ?? string.Empty);
        if (!m.Success || !_tokens.TryGetValue(m.Groups[1].Value, out var caminho))
        {
            return Simples(404, "Not Found");
        }

        try
        {
            return Atender(metodo == "HEAD", caminho, requisicao.Range);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return Simples(404, "Not Found");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Simples(500, "Internal Server Error");
        }
    }

    private static RespostaDeLivro Atender(bool soCabecalhos, string caminho, string? cabecalhoRange)
    {
        // Leitura compartilhada (inclusive com exclusao): ler o livro nunca impede a Lixeira nem outro leitor.
        using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.SequentialScan);
        var tamanho = arquivo.Length;

        long inicio, fim;
        var parcial = cabecalhoRange is not null;
        if (parcial)
        {
            if (!TentarLerFaixa(cabecalhoRange!, tamanho, out inicio, out fim))
            {
                return Nao416(tamanho);
            }

            fim = Math.Min(fim, inicio + MaximoDeBytesPorResposta - 1);
        }
        else
        {
            if (tamanho > MaximoDeBytesPorResposta)
            {
                return Nao416(tamanho);
            }

            inicio = 0;
            fim = tamanho - 1;
        }

        var quantidade = tamanho == 0 ? 0 : fim - inicio + 1;
        var cabecalhos = new List<KeyValuePair<string, string>>(CabecalhosDeCors(
            ("Content-Type", "application/pdf"),
            ("Accept-Ranges", "bytes"),
            ("Content-Length", quantidade.ToString(CultureInfo.InvariantCulture))));
        if (parcial)
        {
            cabecalhos.Add(new("Content-Range", string.Create(CultureInfo.InvariantCulture, $"bytes {inicio}-{fim}/{tamanho}")));
        }

        if (soCabecalhos || quantidade == 0)
        {
            return new RespostaDeLivro(parcial ? 206 : 200, parcial ? "Partial Content" : "OK", cabecalhos, null);
        }

        var bytes = new byte[quantidade];
        arquivo.Seek(inicio, SeekOrigin.Begin);
        arquivo.ReadExactly(bytes);
        return new RespostaDeLivro(parcial ? 206 : 200, parcial ? "Partial Content" : "OK", cabecalhos, new MemoryStream(bytes, writable: false));
    }

    /// <summary>
    /// Faixa unica: "bytes=a-b", "bytes=a-" ou "bytes=-n". Varias faixas, sintaxe errada ou inicio alem do fim do
    /// arquivo nao sao atendidas (416).
    /// </summary>
    public static bool TentarLerFaixa(string cabecalho, long tamanho, out long inicio, out long fim)
    {
        inicio = fim = 0;
        const string prefixo = "bytes=";
        if (tamanho <= 0 || !cabecalho.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase) || cabecalho.Contains(','))
        {
            return false;
        }

        var corpo = cabecalho[prefixo.Length..].Trim();
        var traco = corpo.IndexOf('-');
        if (traco < 0)
        {
            return false;
        }

        var esquerda = corpo[..traco].Trim();
        var direita = corpo[(traco + 1)..].Trim();
        if (esquerda.Length == 0)
        {
            // Sufixo: ultimos n bytes.
            if (!TentarLong(direita, out var ultimos) || ultimos == 0)
            {
                return false;
            }

            inicio = Math.Max(0, tamanho - ultimos);
            fim = tamanho - 1;
            return true;
        }

        if (!TentarLong(esquerda, out inicio) || inicio >= tamanho)
        {
            return false;
        }

        if (direita.Length == 0)
        {
            fim = tamanho - 1;
            return true;
        }

        if (!TentarLong(direita, out fim) || fim < inicio)
        {
            return false;
        }

        fim = Math.Min(fim, tamanho - 1);
        return true;
    }

    private static bool TentarLong(string texto, out long valor) =>
        long.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out valor);

    private static RespostaDeLivro Nao416(long tamanho) =>
        new(416, "Range Not Satisfiable", CabecalhosDeCors(("Content-Range", string.Create(CultureInfo.InvariantCulture, $"bytes */{tamanho}"))), null);

    private static RespostaDeLivro Simples(int status, string motivo) => new(status, motivo, CabecalhosDeCors(), null);

    private static List<KeyValuePair<string, string>> CabecalhosDeCors(params (string Nome, string Valor)[] extras)
    {
        var lista = new List<KeyValuePair<string, string>>
        {
            new("Access-Control-Allow-Origin", HostsDoViewer.OrigemDoViewer),
            new("Access-Control-Expose-Headers", "Content-Range, Content-Length, Accept-Ranges"),
            new("Vary", "Origin"),
            new("Cache-Control", "no-store"),
            new("X-Content-Type-Options", "nosniff"),
        };
        foreach (var (nome, valor) in extras)
        {
            lista.Add(new(nome, valor));
        }

        return lista;
    }
}
