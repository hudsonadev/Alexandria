namespace Alexandria.Domain;

/// <summary>Codigo de erro tipado (texto estavel, ex.: "arquivo_ausente"). O catalogo de codigos fica na Application.</summary>
public readonly record struct CodigoErro
{
    public string Valor { get; }

    public CodigoErro(string valor) => Valor = Guarda.TextoNaoVazio(valor, nameof(valor));

    public override string ToString() => Valor;
}

/// <summary>Falha esperada: codigo para o programa decidir, mensagem para o usuario ou o log.</summary>
public readonly record struct Erro
{
    public CodigoErro Codigo { get; }
    public string Mensagem { get; }

    /// <summary>
    /// Detalhe tipado OPCIONAL (subcausa, numeros) para a interface decidir o texto; o tipo concreto e definido pela camada que produz o erro
    /// (hoje <c>DetalheDoErro</c>, na Application). Nunca carrega caminho absoluto. Nulo quando o codigo basta.
    /// </summary>
    public object? Detalhe { get; }

    public Erro(CodigoErro codigo, string mensagem, object? detalhe = null)
    {
        Codigo = codigo;
        Mensagem = Guarda.TextoNaoVazio(mensagem, nameof(mensagem));
        Detalhe = detalhe;
    }
}

/// <summary>Resultado de operacao sem valor. Falhas esperadas voltam aqui; defeitos continuam sendo excecoes.</summary>
public class Resultado
{
    private readonly Erro? _erro;

    private protected Resultado(Erro? erro) => _erro = erro;

    public bool Sucesso => _erro is null;

    public bool Falhou => !Sucesso;

    public Erro Erro => _erro ?? throw new InvalidOperationException("O resultado e de sucesso e nao tem erro.");

    public static Resultado Ok() => new(null);

    public static Resultado Falha(Erro erro) => new(erro);
}

/// <summary>Resultado de operacao com valor.</summary>
public sealed class Resultado<T> : Resultado
{
    private readonly T? _valor;

    private Resultado(T? valor, Erro? erro) : base(erro) => _valor = valor;

    public T Valor => Sucesso ? _valor! : throw new InvalidOperationException("O resultado e de falha e nao tem valor.");

    public static Resultado<T> Ok(T valor) => new(valor, null);

    public static new Resultado<T> Falha(Erro erro) => new(default, erro);
}
