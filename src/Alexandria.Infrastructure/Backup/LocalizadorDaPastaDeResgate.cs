using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Diz qual pasta guarda os livros depois de uma restauracao interrompida sem <c>dados\</c> (E6-5, T-8). So consulta a existencia: nao abre,
/// nao move e nao apaga nada. A ordem e a da seguranca: <c>dados.anterior</c> primeiro (e a biblioteca de antes), depois a area preparada
/// (<c>restauracao-&lt;32 hex&gt;\dados</c>, em <c>temp\</c> ou na raiz). Falha ao olhar conta como "nao achei": a janela cai no texto neutro.
/// </summary>
public static class LocalizadorDaPastaDeResgate
{
    public static PastaDeResgate Descobrir(PastasDoAplicativo pastas)
    {
        ArgumentNullException.ThrowIfNull(pastas);
        try
        {
            if (Directory.Exists(Path.Combine(pastas.Raiz, DiarioDaRestauracao.PastaAnterior)))
            {
                return PastaDeResgate.DadosAnterior;
            }

            foreach (var local in new[] { pastas.Temporaria, pastas.Raiz })
            {
                if (!Directory.Exists(local))
                {
                    continue;
                }

                foreach (var area in Directory.EnumerateDirectories(local, PrepararRestauracao.PrefixoDaArea + "*"))
                {
                    var nome = Path.GetFileName(area);
                    if (AreasOrfasDeRestauracao.PadraoDaArea().IsMatch(nome)
                        && Directory.Exists(Path.Combine(area, PrepararRestauracao.NomeDaPastaDeDadosDaArea)))
                    {
                        return PastaDeResgate.AreaDaRestauracao;
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return PastaDeResgate.Nenhuma;
        }

        return PastaDeResgate.Nenhuma;
    }
}
