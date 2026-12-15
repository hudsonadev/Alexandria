using Alexandria.Infrastructure.Instancia;

namespace Alexandria.Desktop.Composicao;

/// <summary>
/// O que a partida precisa saber de fora. <see cref="RaizDosDados"/> vazia significa o padrao
/// (%LocalAppData%\ALEXANDRIA\, ARCHITECTURE 5.1); testes e execucoes manuais apontam para uma pasta temporaria.
/// <see cref="AguardarProcessoAnterior"/> so vem preenchido quando este processo foi iniciado pelo reinicio de uma restauracao (E6-5): ele espera
/// aquele processo terminar antes de adquirir a instancia unica e de rodar a recuperacao (ver <see cref="EsperaDoReinicio"/>).
/// </summary>
public sealed record OpcoesDePartida(string? RaizDosDados, string IdentificadorDaInstancia, int? AguardarProcessoAnterior = null)
{
    /// <summary>Variavel de ambiente que troca a raiz dos dados (uso de desenvolvimento e teste; nao aparece na interface).</summary>
    public const string VariavelDaRaizDosDados = "ALEXANDRIA_RAIZ_DE_DADOS";

    public static OpcoesDePartida DoAmbiente(Func<string, string?> lerVariavel)
    {
        ArgumentNullException.ThrowIfNull(lerVariavel);
        var raiz = lerVariavel(VariavelDaRaizDosDados);
        return new OpcoesDePartida(
            string.IsNullOrWhiteSpace(raiz) ? null : raiz,
            IdentificadorDeInstancia.ParaUsuarioAtual(),
            EsperaDoReinicio.LerProcessoAnterior(lerVariavel, Environment.ProcessId));
    }
}
