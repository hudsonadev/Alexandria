namespace Alexandria.Application.Catalogo;

/// <summary>
/// Tudo que a tela da Estante precisa para escolher o estado (FLUXO: estante, estante-vazia, estante-busca, estante-busca-vazia).
/// </summary>
/// <param name="Livros">A pagina pedida, na ordem pedida.</param>
/// <param name="TotalNaBiblioteca">Livros na biblioteca, sem filtro. Zero = estante vazia (primeiro uso ou tudo removido).</param>
/// <param name="TotalCorrespondente">Livros que casam com o texto (igual a <paramref name="TotalNaBiblioteca"/> sem texto): o "N livros com x" do cabecalho.</param>
/// <param name="Continuar">Ultimo livro lido (faixa Continuar). So vem quando nao ha texto de busca e algum livro ja foi aberto.</param>
public sealed record EstadoDaEstante(
    IReadOnlyList<LivroResumo> Livros,
    int TotalNaBiblioteca,
    int TotalCorrespondente,
    LivroResumo? Continuar,
    bool Buscando)
{
    /// <summary>Nao ha nenhum livro na biblioteca: mostra a area de soltar arquivos e Importar PDF.</summary>
    public bool EstanteVazia => TotalNaBiblioteca == 0;

    /// <summary>Ha texto de busca e nenhum livro casou, embora a biblioteca tenha livros: "Nenhum livro com x no titulo ou autor".</summary>
    public bool BuscaSemResultado => Buscando && TotalNaBiblioteca > 0 && TotalCorrespondente == 0;
}
