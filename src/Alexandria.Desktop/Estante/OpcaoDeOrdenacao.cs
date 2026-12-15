using Alexandria.Application.Catalogo;

namespace Alexandria.Desktop.Estante;

/// <summary>Uma escolha do menu "Ordenar". O padrao do desenho e "Lidos recentemente".</summary>
public sealed record OpcaoDeOrdenacao(string Rotulo, CampoDeOrdenacao Campo, DirecaoDaOrdenacao Direcao)
{
    public static OpcaoDeOrdenacao LidosRecentemente { get; } = new("Lidos recentemente", CampoDeOrdenacao.LidoEm, DirecaoDaOrdenacao.Decrescente);

    public static IReadOnlyList<OpcaoDeOrdenacao> Todas { get; } =
    [
        LidosRecentemente,
        new("Importados recentemente", CampoDeOrdenacao.ImportadoEm, DirecaoDaOrdenacao.Decrescente),
        new("Título (A a Z)", CampoDeOrdenacao.Titulo, DirecaoDaOrdenacao.Crescente),
        new("Autor (A a Z)", CampoDeOrdenacao.Autor, DirecaoDaOrdenacao.Crescente),
    ];
}
