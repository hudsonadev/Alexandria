using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Quantos itens o livro tem no painel (FLUXO: "Marcadores 2 · Destaques 3 · Notas 1"). Vem de UMA consulta (DATA-MODEL 7.4).
/// Destaques e notas so passam a ser diferentes de zero no E4.
/// </summary>
public readonly record struct ContagensDoLivro(int Marcadores, int Destaques, int Notas)
{
    public static ContagensDoLivro Zero => default;
}

/// <summary>
/// O que o leitor mostra de marcadores de um livro: a lista ordenada por pagina (uma por pagina, no maximo) e as contagens do painel.
/// E sempre uma fotografia consistente (lista e contagens lidas na mesma transacao ou na mesma conexao).
/// </summary>
public sealed record MarcasDoLivro(IReadOnlyList<Marcador> Marcadores, ContagensDoLivro Contagens)
{
    public static MarcasDoLivro Vazias { get; } = new([], ContagensDoLivro.Zero);

    /// <summary>A pagina tem marcador.</summary>
    public bool TemMarcadorEm(NumeroPagina pagina) => Marcadores.Any(m => m.Pagina == pagina);
}

/// <summary>Resultado de alternar o marcador de uma pagina: se ela ficou marcada e como ficou o conjunto do livro.</summary>
/// <param name="Pagina">A pagina que foi alternada.</param>
/// <param name="Marcada">Verdadeiro se a pagina agora tem marcador (foi criado); falso se ele foi removido.</param>
/// <param name="Marcas">Lista e contagens ja atualizadas.</param>
public sealed record EstadoDoMarcador(NumeroPagina Pagina, bool Marcada, MarcasDoLivro Marcas);
