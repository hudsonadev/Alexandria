using System.Globalization;
using System.IO.Compression;
using System.Security;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Infrastructure.Backup;

/// <summary>Um pacote aberto que passou no exame barato: o ZIP precisa ficar aberto enquanto as entradas forem usadas.</summary>
internal sealed class PacoteAberto : IDisposable
{
    private readonly Stream _fluxo;
    private readonly ZipArchive _zip;

    public PacoteAberto(Stream fluxo, ZipArchive zip, PacoteExaminado exame, string caminho)
    {
        _fluxo = fluxo;
        _zip = zip;
        Exame = exame;
        Caminho = caminho;
        TamanhoDoArquivo = fluxo.Length;
    }

    public PacoteExaminado Exame { get; }

    public string Caminho { get; }

    public long TamanhoDoArquivo { get; }

    public void Dispose()
    {
        _zip.Dispose();
        _fluxo.Dispose();
    }
}

/// <summary>
/// Passo 1 da restauracao (ARCHITECTURE 5.5), compartilhado pela inspecao e pelo preparo: abre o arquivo, confere so o diretorio central e o
/// manifesto (<see cref="ExameDoPacote"/>), recusa esquema mais novo que o do aplicativo e a traducao dos motivos em codigos de erro tipados
/// (<c>CodigosDeErro.Restauracao</c>, mensagem sem caminho absoluto e sem nome de entrada hostil). Nao le nenhum PDF nem dado do banco.
/// </summary>
internal sealed class LeitorDePacote
{
    private const int LimiteDoNomeNaMensagem = 100;

    private readonly OpcoesDoBackup _opcoes;
    private readonly int _versaoDoEsquemaDoApp;
    private readonly ILogger _log;

    public LeitorDePacote(OpcoesDoBackup opcoes, int versaoDoEsquemaDoApp, ILogger log)
    {
        _opcoes = opcoes;
        _versaoDoEsquemaDoApp = versaoDoEsquemaDoApp;
        _log = log;
    }

    public int VersaoDoEsquemaDoApp => _versaoDoEsquemaDoApp;

    public Resultado<PacoteAberto> Abrir(string arquivo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(arquivo) || !Path.IsPathFullyQualified(arquivo))
        {
            return Falha(CodigosDeErro.Restauracao.ArquivoInacessivel, "o caminho do arquivo de backup nao e valido");
        }

        Stream fluxo;
        try
        {
            fluxo = _opcoes.AbrirPacote(arquivo);
        }
        catch (Exception e) when (EhFalhaDeArquivo(e))
        {
            _log.LogWarning(e, "Nao foi possivel abrir o arquivo de backup para inspecionar");
            return Falha(
                CodigosDeErro.Restauracao.ArquivoInacessivel,
                e is FileNotFoundException or DirectoryNotFoundException ? "o arquivo de backup nao foi encontrado" : "nao foi possivel abrir o arquivo de backup para leitura");
        }

        ZipArchive? zip = null;
        try
        {
            var problemas = new ColetorDeProblemas();
            zip = ExameDoPacote.Abrir(fluxo, problemas, out var entradas);
            var exame = zip is null ? null : ExameDoPacote.Examinar(entradas, _opcoes, problemas, ct);
            if (exame is null)
            {
                zip?.Dispose();
                fluxo.Dispose();
                return Resultado<PacoteAberto>.Falha(ErroDos(problemas));
            }

            if (exame.Manifesto.VersaoEsquema > _versaoDoEsquemaDoApp)
            {
                zip!.Dispose();
                fluxo.Dispose();
                return Falha(
                    CodigosDeErro.Restauracao.BackupMaisNovo,
                    $"o backup tem o esquema {exame.Manifesto.VersaoEsquema} e este aplicativo conhece ate o {_versaoDoEsquemaDoApp}");
            }

            // Tamanho declarado no ZIP = tamanho do manifesto, e todo caminho no layout de restauracao: tudo no diretorio central, nada lido.
            var consistencia = new ColetorDeProblemas();
            ExameDoPacote.ConferirTamanhosDeclarados(exame, consistencia);
            var foraDoLayout = ConferirLayout(exame);
            if (!consistencia.Vazio || foraDoLayout is not null)
            {
                zip!.Dispose();
                fluxo.Dispose();
                return Resultado<PacoteAberto>.Falha(foraDoLayout ?? ErroDos(consistencia));
            }

            return Resultado<PacoteAberto>.Ok(new PacoteAberto(fluxo, zip!, exame, arquivo));
        }
        catch (OperationCanceledException)
        {
            zip?.Dispose();
            fluxo.Dispose();
            throw;
        }
        catch (Exception e) when (EhFalhaDeArquivo(e) || e is InvalidDataException)
        {
            zip?.Dispose();
            fluxo.Dispose();
            _log.LogWarning(e, "Falha de leitura ao inspecionar o arquivo de backup");
            return e is InvalidDataException
                ? Falha(CodigosDeErro.Restauracao.NaoEBackup, "o arquivo de backup esta corrompido")
                : Falha(CodigosDeErro.Restauracao.ArquivoInacessivel, "falha de leitura do arquivo de backup");
        }
    }

    /// <summary>Confere que cada entrada tem o lugar certo no layout de restauracao (<c>alexandria.db</c> e <c>livros/&lt;guid&gt;/&lt;nome&gt;.pdf</c>).</summary>
    private static Erro? ConferirLayout(PacoteExaminado pacote)
    {
        var problemas = new ColetorDeProblemas();
        var indice = 0;
        foreach (var arquivo in pacote.Manifesto.Arquivos)
        {
            indice++;
            if (!ExtratorDoPacote.EhLayoutDeRestauracao(arquivo.Caminho))
            {
                problemas.Add($"#{indice}", "o caminho da entrada nao segue o layout do backup (livros/<id>/<nome>.pdf)", MotivoDaRecusa.Hostil);
            }
        }

        return problemas.Vazio ? null : ErroDos(problemas);
    }

    public InfoBackup MontarInfo(PacoteAberto pacote, ContagensDoBackup? contagensAtuais)
    {
        var m = pacote.Exame.Manifesto;
        return new InfoBackup(
            pacote.Caminho,
            pacote.TamanhoDoArquivo,
            DateTimeOffset.Parse(m.CriadoEm, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
            m.Formato,
            m.VersaoApp,
            m.VersaoEsquema,
            new ContagensDoBackup(m.Contagens.Livros, m.Contagens.Marcadores, m.Contagens.Destaques, m.Contagens.Notas),
            m.Arquivos.Count(a => a.Caminho != ManifestoDoBackup.NomeDoBanco),
            m.Ausentes,
            m.Divergentes,
            contagensAtuais,
            _versaoDoEsquemaDoApp);
    }

    internal static Erro ErroDos(ColetorDeProblemas problemas)
    {
        var codigo = problemas.Motivo switch
        {
            MotivoDaRecusa.NaoEBackup => CodigosDeErro.Restauracao.NaoEBackup,
            MotivoDaRecusa.Vazio => CodigosDeErro.Restauracao.ArquivoVazio,
            MotivoDaRecusa.ManifestoInvalido => CodigosDeErro.Restauracao.ManifestoInvalido,
            MotivoDaRecusa.FormatoDesconhecido => CodigosDeErro.Restauracao.FormatoDesconhecido,
            MotivoDaRecusa.Hostil => CodigosDeErro.Restauracao.PacoteHostil,
            _ => CodigosDeErro.Restauracao.PacoteCorrompido,
        };
        var primeiro = problemas.Lista[0];
        var entrada = primeiro.Entrada is { Length: > LimiteDoNomeNaMensagem } longa ? longa[..LimiteDoNomeNaMensagem] + "..." : primeiro.Entrada;
        var detalhe = entrada is null ? primeiro.Descricao : $"{entrada}: {primeiro.Descricao}";
        var restantes = problemas.Total - 1;
        return new Erro(codigo, $"{CodigosDeErro.MensagemPadrao(codigo)} Detalhe: {detalhe}{(restantes > 0 ? $" (e mais {restantes} problema(s))" : string.Empty)}.");
    }

    internal static Resultado<T> Falha<T>(CodigoErro codigo, string detalhe) =>
        Resultado<T>.Falha(new Erro(codigo, $"{CodigosDeErro.MensagemPadrao(codigo)} Detalhe: {detalhe}."));

    private static Resultado<PacoteAberto> Falha(CodigoErro codigo, string detalhe) => Falha<PacoteAberto>(codigo, detalhe);

    internal static bool EhFalhaDeArquivo(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException;
}
