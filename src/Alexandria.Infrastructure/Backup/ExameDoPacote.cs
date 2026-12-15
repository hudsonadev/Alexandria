using System.Globalization;
using System.IO.Compression;
using Alexandria.Application.Backup;

namespace Alexandria.Infrastructure.Backup;

/// <summary>Por que um pacote foi recusado, em termos que a inspecao e o preparo da restauracao (E6-3) traduzem em codigo de erro.</summary>
internal enum MotivoDaRecusa
{
    /// <summary>Nao e um ZIP legivel (truncado, diretorio central corrompido, outro tipo de arquivo).</summary>
    NaoEBackup,

    Vazio,

    /// <summary>manifesto.json ausente, ilegivel, alterado ou com campos invalidos.</summary>
    ManifestoInvalido,

    FormatoDesconhecido,

    /// <summary>Entrada de nome inseguro, duplicada, fora do layout, link simbolico, atributo estranho ou ZIP-bomb.</summary>
    Hostil,

    /// <summary>O conteudo nao confere com o manifesto ou com o banco do pacote.</summary>
    Inconsistente,
}

/// <summary>Os problemas achados num pacote (lista limitada) e o motivo do PRIMEIRO, que decide o codigo de erro da inspecao.</summary>
internal sealed class ColetorDeProblemas
{
    public const int LimiteDeProblemas = 50;

    private readonly List<ProblemaDoBackup> _lista = [];

    public int Omitidos { get; private set; }

    public int Total => _lista.Count + Omitidos;

    public bool Vazio => Total == 0;

    public IReadOnlyList<ProblemaDoBackup> Lista => _lista;

    /// <summary>Motivo do primeiro problema adicionado; <see cref="MotivoDaRecusa.Inconsistente"/> se nao ha nenhum.</summary>
    public MotivoDaRecusa Motivo { get; private set; } = MotivoDaRecusa.Inconsistente;

    public void Add(string? entrada, string descricao, MotivoDaRecusa motivo = MotivoDaRecusa.Inconsistente)
    {
        if (Vazio)
        {
            Motivo = motivo;
        }

        if (_lista.Count < LimiteDeProblemas)
        {
            _lista.Add(new ProblemaDoBackup(entrada, descricao));
        }
        else
        {
            Omitidos++;
        }
    }
}

/// <summary>Um pacote que passou na estrutura e no manifesto: as entradas do ZIP (por nome exato) e o manifesto validado.</summary>
internal sealed record PacoteExaminado(
    ManifestoDoBackup Manifesto,
    Dictionary<string, ZipArchiveEntry> PorNome,
    long TamanhoDoManifesto,
    int TotalDeEntradas);

/// <summary>
/// Exame barato de um pacote (so diretorio central e manifesto): e o que a verificacao profunda (E6-2), a inspecao e o preparo da
/// restauracao (E6-3) fazem ANTES de ler qualquer dado. Nada aqui compoe caminho de disco a partir de nome de entrada.
/// </summary>
internal static class ExameDoPacote
{
    // Atributos DOS aceitos numa entrada: somente leitura (0x01), arquivo (0x20) e normal (0x80). Reparse point (0x400), diretorio (0x10),
    // oculto, sistema, dispositivo, offline etc. nao fazem parte de um backup do aplicativo.
    private const uint AtributosDosAceitos = 0x01 | 0x20 | 0x80;
    private const uint TipoUnixArquivoComum = 0x8000;
    private const uint TipoUnixLinkSimbolico = 0xA000;
    private const uint MascaraDoTipoUnix = 0xF000;

    /// <summary>Abre o ZIP. Devolve null (com o problema anotado) se o arquivo esta vazio ou nao e um ZIP legivel.</summary>
    public static ZipArchive? Abrir(Stream fluxo, ColetorDeProblemas problemas, out IReadOnlyList<ZipArchiveEntry> entradas)
    {
        entradas = [];
        if (fluxo.Length == 0)
        {
            problemas.Add(null, "o arquivo esta vazio", MotivoDaRecusa.Vazio);
            return null;
        }

        ZipArchive zip;
        try
        {
            zip = new ZipArchive(fluxo, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or EndOfStreamException)
        {
            problemas.Add(null, "nao e um pacote ZIP integro (arquivo truncado, diretorio central corrompido ou outro tipo de arquivo)", MotivoDaRecusa.NaoEBackup);
            return null;
        }

        try
        {
            entradas = zip.Entries;
            return zip;
        }
        catch (InvalidDataException)
        {
            problemas.Add(null, "o diretorio central do ZIP esta corrompido", MotivoDaRecusa.NaoEBackup);
            zip.Dispose();
            return null;
        }
    }

    /// <summary>
    /// Estrutura (nomes seguros e no layout, sem duplicatas, sem link simbolico, limites de descompressao) e manifesto (unico, dentro do
    /// limite, CRC-32, JSON, formato 1, campos, caminhos, mesmo conjunto de entradas). Devolve null se algum problema foi anotado.
    /// </summary>
    public static PacoteExaminado? Examinar(IReadOnlyList<ZipArchiveEntry> entradas, OpcoesDoBackup opcoes, ColetorDeProblemas problemas, CancellationToken ct)
    {
        if (entradas.Count > opcoes.LimiteDeEntradas)
        {
            problemas.Add(null, $"o pacote declara {entradas.Count} entradas, mais que o limite de {opcoes.LimiteDeEntradas}", MotivoDaRecusa.Hostil);
            return null;
        }

        var porNome = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        var nomesSemCaixa = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var duplicados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var somaDeclarada = 0L;
        for (var i = 0; i < entradas.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var entrada = entradas[i];
            var nome = entrada.FullName;
            if (!NomeDeEntradaDoPacote.EhSeguro(nome))
            {
                problemas.Add($"#{i + 1}", "nome de entrada inseguro ou invalido (possivel path traversal)", MotivoDaRecusa.Hostil);
                continue;
            }

            if (!EhNomeDoFormato(nome))
            {
                problemas.Add(nome, "entrada fora do formato do backup", MotivoDaRecusa.Hostil);
            }

            if (DescreverAtributoInseguro(entrada.ExternalAttributes) is { } atributo)
            {
                problemas.Add(nome, atributo, MotivoDaRecusa.Hostil);
            }

            if (!nomesSemCaixa.Add(nome))
            {
                if (duplicados.Add(nome))
                {
                    problemas.Add(nome, "entrada duplicada", MotivoDaRecusa.Hostil);
                }

                continue;
            }

            porNome[nome] = entrada;
            somaDeclarada = unchecked(somaDeclarada + entrada.Length);
            if (entrada.Length < 0 || somaDeclarada < 0 || somaDeclarada > opcoes.LimiteDoTotalDescomprimidoEmBytes)
            {
                problemas.Add(null, "os tamanhos declarados somam mais que o limite aceito (possivel ZIP-bomb)", MotivoDaRecusa.Hostil);
                return null;
            }

            if (entrada.Length > 0 && (entrada.CompressedLength <= 0 || entrada.Length / entrada.CompressedLength > opcoes.RazaoMaximaDeCompressao))
            {
                problemas.Add(nome, "taxa de compressao impossivel para o formato (possivel ZIP-bomb)", MotivoDaRecusa.Hostil);
            }
        }

        if (!problemas.Vazio)
        {
            return null;
        }

        if (!porNome.TryGetValue(ManifestoDoBackup.NomeDaEntrada, out var entradaDoManifesto))
        {
            problemas.Add(null, "o manifesto.json nao esta no pacote", MotivoDaRecusa.ManifestoInvalido);
            return null;
        }

        var manifesto = LerManifesto(entradaDoManifesto, opcoes, problemas, ct);
        if (manifesto is null)
        {
            return null;
        }

        ConferirConjuntoDeEntradas(manifesto, porNome, problemas);
        return problemas.Vazio ? new PacoteExaminado(manifesto, porNome, entradaDoManifesto.Length, entradas.Count) : null;
    }

    /// <summary>
    /// Tamanho declarado no ZIP de cada entrada = tamanho do manifesto (so o diretorio central; nada e lido). O preparo exige isto ANTES de
    /// extrair qualquer byte: declaracao mentirosa nunca vira escrita em disco.
    /// </summary>
    public static void ConferirTamanhosDeclarados(PacoteExaminado pacote, ColetorDeProblemas problemas)
    {
        foreach (var esperado in pacote.Manifesto.Arquivos)
        {
            var entrada = pacote.PorNome[esperado.Caminho];
            if (entrada.Length != esperado.Tamanho)
            {
                problemas.Add(esperado.Caminho, $"tamanho declarado no ZIP ({entrada.Length}) difere do manifesto ({esperado.Tamanho})");
            }
        }
    }

    /// <summary>Banco do pacote x manifesto: versao, contagens e PDFs (cada PDF do pacote e conhecido pelo banco; cada PDF do banco esta no pacote ou consta como ausente).</summary>
    public static void ConferirBancoContraManifesto(InventarioDoBanco inventario, ManifestoDoBackup manifesto, ColetorDeProblemas problemas)
    {
        const string Nome = ManifestoDoBackup.NomeDoBanco;
        if (inventario.VersaoDoEsquema != manifesto.VersaoEsquema)
        {
            problemas.Add(Nome, $"user_version {inventario.VersaoDoEsquema} difere da versaoEsquema {manifesto.VersaoEsquema} do manifesto");
        }

        var k = inventario.Contagens;
        var m = manifesto.Contagens;
        if (k.Livros != m.Livros || k.Marcadores != m.Marcadores || k.Destaques != m.Destaques || k.Notas != m.Notas)
        {
            problemas.Add(Nome, "as contagens do banco (livros, marcadores, destaques, notas) diferem das do manifesto");
        }

        var pdfsDoPacote = manifesto.Arquivos.Where(a => a.Caminho != Nome).ToDictionary(a => a.Caminho, StringComparer.Ordinal);
        var noBanco = inventario.Arquivos.ToDictionary(a => a.CaminhoRelativo, StringComparer.Ordinal);
        var ausentes = new HashSet<string>(manifesto.Ausentes, StringComparer.Ordinal);
        var divergentes = new HashSet<string>(manifesto.Divergentes, StringComparer.Ordinal);
        foreach (var pdf in pdfsDoPacote.Values)
        {
            if (!noBanco.TryGetValue(pdf.Caminho, out var doBanco))
            {
                problemas.Add(pdf.Caminho, "esta no pacote e o banco do pacote nao conhece o arquivo");
                continue;
            }

            var difere = !string.Equals(doBanco.Sha256, pdf.Sha256, StringComparison.OrdinalIgnoreCase);
            if (difere != divergentes.Contains(pdf.Caminho))
            {
                problemas.Add(pdf.Caminho, "o aviso de PDF divergente do manifesto nao confere com o SHA-256 gravado no banco");
            }
        }

        var semEntrada = noBanco.Keys.Count(chave => !pdfsDoPacote.ContainsKey(chave) && !ausentes.Contains(chave));
        if (semEntrada > 0)
        {
            problemas.Add(Nome, $"{semEntrada} PDF(s) do banco nao estao no pacote nem constam como ausentes no manifesto");
        }

        if (ausentes.Any(a => pdfsDoPacote.ContainsKey(a) || !noBanco.ContainsKey(a)))
        {
            problemas.Add(ManifestoDoBackup.NomeDaEntrada, "a lista de ausentes inclui arquivo que esta no pacote ou que o banco nao conhece");
        }
    }

    public static bool EhNomeDoFormato(string nome)
    {
        if (nome is ManifestoDoBackup.NomeDaEntrada or ManifestoDoBackup.NomeDoBanco)
        {
            return true;
        }

        var partes = nome.Split('/');
        return partes.Length == 3 && partes[0] == "livros";
    }

    /// <summary>
    /// Atributos externos do ZIP (parte alta = modo Unix, parte baixa = atributos DOS). Aceita arquivo comum sem marcas especiais; recusa
    /// link simbolico, dispositivo, diretorio, ponto de reanalise (junction/symlink do NTFS) e qualquer outro atributo estranho.
    /// </summary>
    private static string? DescreverAtributoInseguro(int atributosExternos)
    {
        var bruto = unchecked((uint)atributosExternos);
        var tipoUnix = (bruto >> 16) & MascaraDoTipoUnix;
        if (tipoUnix == TipoUnixLinkSimbolico)
        {
            return "a entrada e um link simbolico";
        }

        if (tipoUnix is not (0 or TipoUnixArquivoComum))
        {
            return "a entrada nao e um arquivo comum (diretorio, dispositivo ou outro tipo)";
        }

        return (bruto & 0xFFFF & ~AtributosDosAceitos) != 0 ? "a entrada tem atributos de arquivo estranhos (ponto de reanalise, diretorio ou outro)" : null;
    }

    private static ManifestoDoBackup? LerManifesto(ZipArchiveEntry entrada, OpcoesDoBackup opcoes, ColetorDeProblemas problemas, CancellationToken ct)
    {
        const string Nome = ManifestoDoBackup.NomeDaEntrada;
        if (entrada.Length > opcoes.LimiteDoManifestoEmBytes)
        {
            problemas.Add(Nome, "o manifesto declara um tamanho acima do limite aceito", MotivoDaRecusa.ManifestoInvalido);
            return null;
        }

        var bytes = new byte[entrada.Length];
        try
        {
            using var origem = entrada.Open();
            var lidos = 0;
            while (lidos < bytes.Length)
            {
                ct.ThrowIfCancellationRequested();
                var n = origem.Read(bytes, lidos, bytes.Length - lidos);
                if (n == 0)
                {
                    break;
                }

                lidos += n;
            }

            if (lidos != bytes.Length || origem.ReadByte() != -1)
            {
                problemas.Add(Nome, "o conteudo do manifesto nao tem o tamanho declarado no ZIP", MotivoDaRecusa.ManifestoInvalido);
                return null;
            }
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or EndOfStreamException or IOException)
        {
            problemas.Add(Nome, "o manifesto esta corrompido ou ilegivel", MotivoDaRecusa.ManifestoInvalido);
            return null;
        }

        if (Crc32DoZip.Atualizar(0, bytes) != entrada.Crc32)
        {
            problemas.Add(Nome, "o CRC-32 do manifesto nao confere (conteudo alterado)", MotivoDaRecusa.ManifestoInvalido);
            return null;
        }

        ManifestoDoBackup? manifesto;
        using (var memoria = new MemoryStream(bytes, writable: false))
        {
            manifesto = ManifestoDoBackup.Ler(memoria);
        }

        if (manifesto is null)
        {
            problemas.Add(Nome, "o manifesto nao e um JSON valido do formato do backup", MotivoDaRecusa.ManifestoInvalido);
            return null;
        }

        return ValidarManifesto(manifesto, problemas) ? manifesto : null;
    }

    private static bool ValidarManifesto(ManifestoDoBackup m, ColetorDeProblemas problemas)
    {
        const string Nome = ManifestoDoBackup.NomeDaEntrada;
        const MotivoDaRecusa Invalido = MotivoDaRecusa.ManifestoInvalido;
        var antes = problemas.Total;
        if (m.Formato != CriarBackup.VersaoDoFormato)
        {
            problemas.Add(Nome, $"formato {m.Formato} nao suportado (este aplicativo le o formato {CriarBackup.VersaoDoFormato})", MotivoDaRecusa.FormatoDesconhecido);
            return false;
        }

        if (string.IsNullOrWhiteSpace(m.VersaoApp))
        {
            problemas.Add(Nome, "campo versaoApp ausente", Invalido);
        }

        if (m.VersaoEsquema < 1)
        {
            problemas.Add(Nome, "campo versaoEsquema ausente ou invalido", Invalido);
        }

        if (!DateTimeOffset.TryParse(m.CriadoEm, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
        {
            problemas.Add(Nome, "campo criadoEm ausente ou invalido", Invalido);
        }

        if (m.Contagens is null || m.Contagens.Livros < 0 || m.Contagens.Marcadores < 0 || m.Contagens.Destaques < 0 || m.Contagens.Notas < 0)
        {
            problemas.Add(Nome, "campo contagens ausente ou invalido", Invalido);
        }

        if (m.Ausentes is null || m.Ausentes.Any(a => a is null))
        {
            problemas.Add(Nome, "campo ausentes ausente ou invalido", Invalido);
        }

        if (m.Divergentes is null || m.Divergentes.Any(a => a is null))
        {
            problemas.Add(Nome, "campo divergentes ausente ou invalido", Invalido);
        }

        if (m.Arquivos is null)
        {
            problemas.Add(Nome, "campo arquivos ausente", Invalido);
            return false;
        }

        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < m.Arquivos.Count; i++)
        {
            var a = m.Arquivos[i];
            if (a is null)
            {
                problemas.Add(Nome, $"a entrada #{i + 1} da lista de arquivos esta vazia", Invalido);
                continue;
            }

            if (!NomeDeEntradaDoPacote.EhSeguro(a.Caminho) || !EhNomeDoFormato(a.Caminho) || a.Caminho == Nome)
            {
                problemas.Add(Nome, $"a entrada #{i + 1} da lista de arquivos tem caminho ausente, inseguro ou fora do formato", MotivoDaRecusa.Hostil);
                continue;
            }

            if (!vistos.Add(a.Caminho))
            {
                problemas.Add(a.Caminho, "listada mais de uma vez no manifesto", Invalido);
            }

            if (a.Tamanho < 0 || a.Sha256 is not { Length: 64 } || !a.Sha256.All(char.IsAsciiHexDigit))
            {
                problemas.Add(a.Caminho, "tamanho ou SHA-256 invalido no manifesto", Invalido);
            }
        }

        if (!vistos.Contains(ManifestoDoBackup.NomeDoBanco))
        {
            problemas.Add(Nome, "o manifesto nao lista o alexandria.db", Invalido);
        }

        return problemas.Total == antes;
    }

    private static void ConferirConjuntoDeEntradas(ManifestoDoBackup manifesto, Dictionary<string, ZipArchiveEntry> porNome, ColetorDeProblemas problemas)
    {
        var listados = new HashSet<string>(manifesto.Arquivos.Select(a => a.Caminho), StringComparer.Ordinal);
        foreach (var caminho in manifesto.Arquivos.Select(a => a.Caminho).Where(p => !porNome.ContainsKey(p)))
        {
            problemas.Add(caminho, "listada no manifesto e ausente do pacote");
        }

        foreach (var nome in porNome.Keys.Where(n => n != ManifestoDoBackup.NomeDaEntrada && !listados.Contains(n)))
        {
            problemas.Add(nome, "esta no pacote e o manifesto nao a lista");
        }
    }
}
