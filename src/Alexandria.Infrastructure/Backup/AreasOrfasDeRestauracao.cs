using System.Text.RegularExpressions;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Politica de area orfa (execucao anterior morta), compartilhada pelo preparo (E6-3) e pela recuperacao da partida (E6-4). CONSERVADORA: so
/// remove uma pasta se TODAS as condicoes valem: (1) esta em <c>temp\</c> ou na raiz do aplicativo, com nome EXATO
/// <c>restauracao-&lt;32 hex&gt;</c>, e nao e atalho; (2) so contem <c>dados\</c> e o marcador <c>.preparando</c> (qualquer outra coisa, em
/// especial <c>diario.json</c>, a deixa em paz: a recuperacao decide); (3) nada nela foi gravado dentro da idade minima (a pasta,
/// <c>dados\</c> e o banco); (4) o marcador, se existe, abre com exclusao total (nenhuma outra execucao a esta preparando).
/// Pasta COMPLETAMENTE VAZIA (sobra de uma limpeza interrompida) so e removida de imediato quando <c>removerVaziasAgora</c> e verdadeiro
/// (a recuperacao da partida, que roda sem nenhum outro preparo em andamento). Melhor esforco: nunca derruba quem chama.
/// </summary>
internal sealed partial class AreasOrfasDeRestauracao
{
    private readonly PastasDoAplicativo _pastas;
    private readonly TimeProvider _relogio;
    private readonly TimeSpan _idadeMinima;
    private readonly bool _removerVaziasAgora;
    private readonly ILogger _log;

    public AreasOrfasDeRestauracao(
        PastasDoAplicativo pastas, TimeProvider relogio, TimeSpan idadeMinima, ILogger? log = null, bool removerVaziasAgora = false)
    {
        _pastas = pastas;
        _relogio = relogio;
        _idadeMinima = idadeMinima;
        _removerVaziasAgora = removerVaziasAgora;
        _log = log ?? NullLogger.Instance;
    }

    [GeneratedRegex("^restauracao-[0-9a-f]{32}$")]
    public static partial Regex PadraoDaArea();

    public int Limpar()
    {
        var removidas = 0;
        var limite = _relogio.GetUtcNow() - _idadeMinima;
        foreach (var pasta in new[] { _pastas.Temporaria, _pastas.Raiz })
        {
            try
            {
                if (!Directory.Exists(pasta))
                {
                    continue;
                }

                foreach (var caminho in Directory.EnumerateDirectories(pasta, PrepararRestauracao.PrefixoDaArea + "*"))
                {
                    if (TentarRemover(caminho, limite))
                    {
                        removidas++;
                    }
                }
            }
            catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
            {
                _log.LogWarning(e, "Nao foi possivel varrer as areas de restauracao orfas");
            }
        }

        if (removidas > 0)
        {
            _log.LogInformation("Removida(s) {Quantidade} area(s) de restauracao orfa(s)", removidas);
        }

        return removidas;
    }

    private bool TentarRemover(string caminho, DateTimeOffset limite)
    {
        try
        {
            var area = new DirectoryInfo(caminho);
            if (!PadraoDaArea().IsMatch(area.Name) || (area.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                return false;
            }

            var conteudo = area.EnumerateFileSystemInfos().ToList();
            if (conteudo.Count == 0 && _removerVaziasAgora)
            {
                Directory.Delete(caminho, recursive: false); // so se continuar vazia
                return true;
            }

            if (conteudo.Any(i => i.Name is not (PrepararRestauracao.NomeDaPastaDeDadosDaArea or PrepararRestauracao.NomeDoMarcadorDeUso) || (i.Attributes & FileAttributes.ReparsePoint) != 0))
            {
                return false;
            }

            var dados = Path.Combine(caminho, PrepararRestauracao.NomeDaPastaDeDadosDaArea);
            var maisRecente = new[] { area.LastWriteTimeUtc, Directory.GetLastWriteTimeUtc(dados), File.GetLastWriteTimeUtc(Path.Combine(dados, ManifestoDoBackup.NomeDoBanco)) }.Max();
            if (new DateTimeOffset(maisRecente, TimeSpan.Zero) > limite)
            {
                return false;
            }

            var marcador = Path.Combine(caminho, PrepararRestauracao.NomeDoMarcadorDeUso);
            if (File.Exists(marcador))
            {
                // Aberto por outra execucao em andamento: falha aqui e a area fica.
                using var exclusivo = new FileStream(marcador, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1);
            }

            Directory.Delete(caminho, recursive: true);
            return true;
        }
        catch (Exception e) when (LeitorDePacote.EhFalhaDeArquivo(e))
        {
            return false;
        }
    }
}
