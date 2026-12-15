namespace Alexandria.Application.Busca;

/// <summary>
/// Consulta FTS5 SEGURA, montada so pelo <see cref="IConstrutorDeConsultaFts"/> (ARCHITECTURE 6.4): o construtor e privado a ele, entao nenhum texto do
/// usuario chega ao <c>MATCH</c> por outro caminho. <see cref="Expressao"/> vai ao banco SEMPRE como parametro, nunca concatenada em SQL.
/// Vazia (<see cref="EstaVazia"/>) significa "nada a buscar": quem recebe nao deve consultar o banco.
/// </summary>
public sealed record ConsultaFts
{
    /// <summary>Nada a buscar (texto vazio, so simbolos ou so espacos). Nao chama o banco.</summary>
    public static ConsultaFts Vazia { get; } = new(string.Empty, [], truncada: false, comPrefixo: false);

    internal ConsultaFts(string expressao, IReadOnlyList<string> termos, bool truncada, bool comPrefixo)
    {
        Expressao = expressao;
        Termos = termos;
        Truncada = truncada;
        ComPrefixo = comPrefixo;
    }

    /// <summary>A expressao do <c>MATCH</c>: cada termo ou frase entre aspas duplas, combinados por AND implicito (ex.: <c>"duas" "palavras"*</c>). Vazia se <see cref="EstaVazia"/>.</summary>
    public string Expressao { get; }

    /// <summary>O texto NORMALIZADO de cada termo ou frase, na ordem digitada (o viewer contorna a partir deles, ARCHITECTURE 3.8). Sem aspas.</summary>
    public IReadOnlyList<string> Termos { get; }

    /// <summary>O texto foi cortado: passou de 200 caracteres ou de 12 termos (ARCHITECTURE 6.4, item 1). A parte que coube foi buscada.</summary>
    public bool Truncada { get; }

    /// <summary>O ultimo termo vai como prefixo (<c>"informac"*</c>).</summary>
    public bool ComPrefixo { get; }

    public bool EstaVazia => Expressao.Length == 0;
}
