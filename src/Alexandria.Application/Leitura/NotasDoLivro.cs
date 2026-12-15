using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>Limites das notas (ARCHITECTURE 2.3: texto com limite proposto de 20.000; o DATA-MODEL nao tem CHECK de tamanho para <c>note.body</c>).</summary>
public static class LimitesDeNota
{
    /// <summary>Caracteres (UTF-16) do corpo de uma nota. Uma nota e um comentario, nao um documento: 20.000 cabem em dezenas de paginas.</summary>
    public const int CaracteresDoCorpo = 20_000;

    /// <summary>
    /// Notas por livro. Protege a lista que o painel carrega de uma vez. Passando disto criar nota e recusado com <c>nota_limite_do_livro</c>
    /// (editar e excluir continuam valendo).
    /// </summary>
    public const int PorLivro = 5_000;

    /// <summary>
    /// O corpo e aceito: nao nulo, ate <see cref="CaracteresDoCorpo"/> e sem caractere de controle, exceto quebra de linha e tabulacao
    /// (nota e texto de varias linhas). Vazio e aceito: a nota nasce vazia e e editada logo em seguida (a regra "nota vazia some ao
    /// concluir" e do leitor, nao do banco).
    /// </summary>
    public static bool CorpoValido(string? corpo, out bool longoDemais)
    {
        longoDemais = false;
        if (corpo is null)
        {
            return false;
        }

        if (corpo.Length > CaracteresDoCorpo)
        {
            longoDemais = true;
            return false;
        }

        foreach (var c in corpo)
        {
            if (char.IsControl(c) && c is not ('\n' or '\r' or '\t'))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Uma nota do livro com o que o painel mostra junto: a citacao do destaque ligado (nula numa nota de pagina).</summary>
public sealed record NotaDoLivro(Anotacao Nota, string? CitacaoDoDestaque)
{
    public Guid Id => Nota.Id;

    public NumeroPagina Pagina => Nota.Pagina;

    public Guid? DestaqueId => Nota.DestaqueId;

    public string Corpo => Nota.Texto;
}

/// <summary>As notas do livro em ordem estavel (pagina, criacao, id).</summary>
public sealed record NotasDoLivro(IReadOnlyList<NotaDoLivro> Itens)
{
    public static NotasDoLivro Vazias { get; } = new([]);

    public int Contagem => Itens.Count;
}

/// <summary>Uma nota que foi pedida: <see cref="Nova"/> e falso quando o pedido caiu sobre uma que ja existia (nada foi criado).</summary>
public sealed record NotaObtida(NotaDoLivro Nota, bool Nova);

/// <summary>
/// O que "Anotar a selecao" fez, na mesma transacao: os destaques novos (um por pagina), quantas paginas ja estavam destacadas
/// (<see cref="Repetidos"/>) e a nota ligada ao destaque da PRIMEIRA pagina. <see cref="Nova"/> e falso quando a selecao ja tinha nota:
/// devolve a existente (o leitor a abre em edicao). Os totais sao as contagens do painel depois da gravacao.
/// </summary>
public sealed record NotaDaSelecao(
    NotaDoLivro Nota, bool Nova, IReadOnlyList<Destaque> DestaquesCriados, int Repetidos, int TotalDeDestaques, int TotalDeNotas);
