using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Confere se ficou uma <c>dados.anterior</c> de uma troca que nao terminou (E6-4). Enquanto ela existir, a recuperacao da partida CANCELARIA
/// qualquer restauracao nova para nao perder essa copia; por isso a inspecao (logo ao escolher o arquivo) e o preparo (defesa em profundidade)
/// recusam antes, com <see cref="CodigosDeErro.Restauracao.AnteriorPendente"/> e o detalhe tipado para a interface oferecer "Mostrar na pasta".
/// Nao toca em nada: so consulta a existencia.
/// </summary>
internal static class CopiaAnteriorPendente
{
    public static bool Existe(PastasDoAplicativo pastas)
    {
        var caminho = Path.Combine(pastas.Raiz, DiarioDaRestauracao.PastaAnterior);
        try
        {
            return Directory.Exists(caminho) || File.Exists(caminho);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return true; // sem conseguir olhar, a opcao segura e nao seguir
        }
    }

    public static Erro Erro() =>
        CodigosDeErro.ErroPadrao(CodigosDeErro.Restauracao.AnteriorPendente, new DetalheDoErro(SubcausaDoErro.CopiaAnteriorPendente));
}
