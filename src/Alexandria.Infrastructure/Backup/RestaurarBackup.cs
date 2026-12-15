using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Restauracao, parte "pedir" (E6-4; ARCHITECTURE 2.6 e 5.5, passos 2 e 3): chama <see cref="IPrepararRestauracao"/> e, com a area pronta,
/// grava o diario <c>pronto-para-trocar</c> de forma atomica e duravel. NAO troca nada e NAO toca em <c>dados\</c>, em <c>config.json</c> nem no
/// banco aberto: a troca e da <see cref="RecuperacaoDeRestauracao"/>, no inicio da proxima partida.
///
/// Ordem: prepara (o preparo ja apaga a area em falha ou cancelamento); confere que a area devolvida esta onde a recuperacao a procurara
/// (<c>temp\restauracao-&lt;guid&gt;</c> ou <c>&lt;raiz&gt;\restauracao-&lt;guid&gt;</c>, nunca outro lugar); se o cancelamento chegou, apaga a area e propaga;
/// grava o diario; so entao descarta as outras restauracoes ainda nao iniciadas (a mais nova vence), para que um pedido que falha nunca
/// leve junto o pedido anterior que estava valendo. Se o diario nao puder ser gravado, a area e apagada e o erro e
/// <c>restauracao_nao_agendada</c>. Depois que o diario esta gravado nao se cancela mais (o resultado e sucesso).
/// </summary>
public sealed class RestaurarBackup : IRestaurarBackup
{
    private readonly PastasDoAplicativo _pastas;
    private readonly IPrepararRestauracao _preparar;
    private readonly TimeProvider _relogio;
    private readonly OpcoesDaRecuperacao _opcoes;
    private readonly ILogger _log;

    public RestaurarBackup(PastasDoAplicativo pastas, IPrepararRestauracao preparar, TimeProvider relogio, ILogger<RestaurarBackup>? log = null)
        : this(pastas, preparar, relogio, new OpcoesDaRecuperacao(), log)
    {
    }

    internal RestaurarBackup(
        PastasDoAplicativo pastas, IPrepararRestauracao preparar, TimeProvider relogio, OpcoesDaRecuperacao opcoes, ILogger? log = null)
    {
        ArgumentNullException.ThrowIfNull(pastas);
        ArgumentNullException.ThrowIfNull(preparar);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(opcoes);
        _pastas = pastas;
        _preparar = preparar;
        _relogio = relogio;
        _opcoes = opcoes;
        _log = log ?? NullLogger.Instance;
    }

    public async Task<Resultado<RestauracaoAgendada>> ExecutarAsync(
        string arquivoBackup, IProgress<ProgressoDaRestauracao>? progresso, CancellationToken ct)
    {
        var preparada = await _preparar.ExecutarAsync(arquivoBackup, progresso, ct).ConfigureAwait(false);
        if (preparada.Falhou)
        {
            return Resultado<RestauracaoAgendada>.Falha(preparada.Erro);
        }

        var area = preparada.Valor;
        var agendada = false;
        try
        {
            ct.ThrowIfCancellationRequested();
            var naRaiz = EstaNaRaiz(area);
            if (naRaiz is null)
            {
                _log.LogError("A area preparada nao esta onde a recuperacao a procuraria");
                return Falha(CodigosDeErro.Restauracao.NaoAgendada);
            }

            var diario = new DiarioDaRestauracao(
                area.Id, EstadoDoDiario.ProntoParaTrocar, _relogio.GetUtcNow(), DiarioDaRestauracao.AreaEsperada(area.Id, naRaiz.Value),
                area.VersaoDoEsquemaPreparada, area.Migrado, area.Contagens,
                ParaItem(area.Arquivos.First(a => a.CaminhoRelativo == ManifestoDoBackup.NomeDoBanco)),
                [.. area.Arquivos.Where(a => a.CaminhoRelativo != ManifestoDoBackup.NomeDoBanco).Select(ParaItem)],
                area.Backup.NomeDoArquivo, null);

            try
            {
                ArquivoDoDiario.Gravar(area.PastaDaArea, diario, _opcoes.CriarTemporarioDoDiario, aposOTemporario: null);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _log.LogError(e, "Nao foi possivel gravar o diario da restauracao");
                return Falha(CodigosDeErro.Restauracao.NaoAgendada);
            }

            agendada = true; // daqui em diante a restauracao esta agendada: nao se cancela, e a area nao e mais apagada por este metodo
            DescartarOutrasAgendadas(area.Id);
            return Resultado<RestauracaoAgendada>.Ok(new RestauracaoAgendada(
                area.Id, area.Backup.NomeDoArquivo, area.Contagens, area.Backup.ContagensAtuais, area.Migrado, area.Ausentes, diario.CriadoEm));
        }
        finally
        {
            if (!agendada)
            {
                ApagarAreaPreparada(area.PastaDaArea);
            }
        }
    }

    public Task<Resultado> CancelarAgendadaAsync(Guid id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => Cancelar(id), CancellationToken.None);
    }

    private Resultado Cancelar(Guid id)
    {
        foreach (var (pasta, naRaiz) in LugaresDeArea())
        {
            var area = Path.Combine(pasta, PrepararRestauracao.PrefixoDaArea + id.ToString("N"));
            if (!Directory.Exists(area) || (new DirectoryInfo(area).Attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            var leitura = ArquivoDoDiario.Ler(area, id, naRaiz);
            if (leitura.Diario is { Estado: EstadoDoDiario.ProntoParaTrocar })
            {
                ApagarAreaPreparada(area);
                if (Directory.Exists(area))
                {
                    return Resultado.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.FalhaNaArea));
                }
            }
            else
            {
                _log.LogWarning("A restauracao {Id} nao esta agendada (sem diario pronto-para-trocar): nada foi cancelado", id);
            }
        }

        return Resultado.Ok();
    }

    private IEnumerable<(string Pasta, bool NaRaiz)> LugaresDeArea() => [(_pastas.Temporaria, false), (_pastas.Raiz, true)];

    /// <summary>A area devolvida pelo preparo tem que estar onde a recuperacao a procura; devolve se esta na raiz (true) ou em temp (false); null = fora do esperado.</summary>
    private bool? EstaNaRaiz(RestauracaoPreparada area)
    {
        var nome = PrepararRestauracao.PrefixoDaArea + area.Id.ToString("N");
        var pai = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(area.PastaDaArea)));
        if (!string.Equals(Path.GetFileName(area.PastaDaArea), nome, StringComparison.Ordinal))
        {
            return null;
        }

        if (string.Equals(pai, _pastas.Temporaria, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return string.Equals(pai, _pastas.Raiz, StringComparison.OrdinalIgnoreCase) ? true : null;
    }

    private static ItemDoDiario ParaItem(ArquivoPreparado a) => new(a.CaminhoRelativo, a.TamanhoEmBytes, a.Sha256.ToLowerInvariant());

    private static Resultado<RestauracaoAgendada> Falha(CodigoErro codigo) =>
        Resultado<RestauracaoAgendada>.Falha(CodigosDeErro.ErroPadrao(codigo));

    /// <summary>Apaga as outras restauracoes ainda nao iniciadas (so as de diario legivel <c>pronto-para-trocar</c>); as demais sao da recuperacao.</summary>
    private void DescartarOutrasAgendadas(Guid idNovo)
    {
        foreach (var (pasta, naRaiz) in LugaresDeArea())
        {
            try
            {
                if (!Directory.Exists(pasta))
                {
                    continue;
                }

                foreach (var caminho in Directory.EnumerateDirectories(pasta, PrepararRestauracao.PrefixoDaArea + "*"))
                {
                    var info = new DirectoryInfo(caminho);
                    if (!AreasOrfasDeRestauracao.PadraoDaArea().IsMatch(info.Name) || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        continue;
                    }

                    var id = Guid.ParseExact(info.Name[PrepararRestauracao.PrefixoDaArea.Length..], "N");
                    if (id != idNovo && ArquivoDoDiario.Ler(caminho, id, naRaiz).Diario is { Estado: EstadoDoDiario.ProntoParaTrocar })
                    {
                        _log.LogInformation("Restauracao {Id} substituida por {IdNovo}", id, idNovo);
                        ApagarAreaPreparada(caminho);
                    }
                }
            }
            catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
            {
                _log.LogWarning(e, "Nao foi possivel descartar restauracoes agendadas anteriores");
            }
        }
    }

    /// <summary>Apaga o diario e depois a area (melhor esforco: o que sobrar e limpo pela recuperacao ou pela varredura de orfas).</summary>
    private void ApagarAreaPreparada(string area)
    {
        for (var tentativa = 1; tentativa <= 3; tentativa++)
        {
            try
            {
                var diario = Path.Combine(area, DiarioDaRestauracao.NomeDoArquivo);
                if (File.Exists(diario))
                {
                    File.Delete(diario);
                }

                if (Directory.Exists(area))
                {
                    Directory.Delete(area, recursive: true);
                }

                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (tentativa == 3)
                {
                    _log.LogWarning(e, "Nao foi possivel apagar a area de restauracao");
                    return;
                }

                Thread.Sleep(100 * tentativa);
            }
        }
    }
}
