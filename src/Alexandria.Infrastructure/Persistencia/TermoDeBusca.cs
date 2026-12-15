using Alexandria.Application.Catalogo;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// Prepara o texto digitado para o <c>LIKE</c> sobre <c>book.search_key</c> (DATA-MODEL 7.3): normaliza com a mesma funcao que
/// gravou a coluna (NFD, sem marcas, minusculas, espacos colapsados), limita o tamanho e escapa <c>%</c>, <c>_</c> e <c>\</c>
/// (o SQL usa <c>ESCAPE '\'</c>), para que o texto do usuario seja sempre literal.
/// </summary>
internal static class TermoDeBusca
{
    /// <summary>Texto pronto para <c>'%' || @termo || '%'</c>; vazio quando nao ha o que buscar.</summary>
    public static string Preparar(string? texto)
    {
        var normalizado = TextoDeBusca.Normalizar(texto);
        if (normalizado.Length > ConsultaLivros.TamanhoMaximoDoTexto)
        {
            var corte = char.IsHighSurrogate(normalizado[ConsultaLivros.TamanhoMaximoDoTexto - 1]) ? ConsultaLivros.TamanhoMaximoDoTexto - 1 : ConsultaLivros.TamanhoMaximoDoTexto;
            normalizado = normalizado[..corte].TrimEnd();
        }

        return normalizado.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal).Replace("_", @"\_", StringComparison.Ordinal);
    }
}
