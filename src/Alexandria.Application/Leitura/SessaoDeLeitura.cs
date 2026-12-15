using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Tudo que o leitor precisa para abrir um livro (ARCHITECTURE 2.2). Marcadores entram no E3-3; destaques e notas, no E4.
/// <see cref="CaminhoRelativo"/> e o da biblioteca: o caminho absoluto nunca sai da camada de armazenamento (o controlador do viewer
/// o resolve), divergencia consciente do texto da ARCHITECTURE 2.2.
/// </summary>
/// <param name="Livro">O livro, com titulo, autor, total de paginas e situacao do texto.</param>
/// <param name="PosicaoSalva">A ultima posicao gravada; nulo se o livro nunca foi aberto.</param>
/// <param name="Marcas">Os marcadores ja salvos (por pagina) e as contagens do painel.</param>
public sealed record SessaoDeLeitura(Livro Livro, PosicaoLeitura? PosicaoSalva, MarcasDoLivro Marcas)
{
    /// <summary>Sessao sem marcadores (livro novo).</summary>
    public SessaoDeLeitura(Livro livro, PosicaoLeitura? posicaoSalva)
        : this(livro, posicaoSalva, MarcasDoLivro.Vazias)
    {
    }

    public string CaminhoRelativo => Livro.ArquivoRelativo;

    /// <summary>Verdadeiro se existe posicao gravada (a tela mostra "Abrindo na p. 112"; sem ela, abre na primeira pagina).</summary>
    public bool ReabreDeOndeParou => PosicaoSalva is not null;

    /// <summary>Onde abrir: a posicao salva ou o inicio do livro.</summary>
    public PontoDeLeitura PontoDeAbertura => PosicaoSalva is { } p ? new PontoDeLeitura(p.Pagina, p.FracaoDaPagina, p.Zoom) : PontoDeLeitura.Inicio;
}
