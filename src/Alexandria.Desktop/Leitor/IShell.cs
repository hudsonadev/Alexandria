namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Troca de telas da janela principal, vista pelo <see cref="LeitorViewModel"/> (ARCHITECTURE 1.2: o ViewModel nao conhece a janela).
/// Chamado na thread da interface. A implementacao e da janela (parte 2 do E3-2).
/// </summary>
public interface IShell
{
    /// <summary>
    /// Mostra a tela do Leitor (estado <c>leitor-abrindo</c>: pagina-esqueleto "Abrindo na p. 112"). Chamado no INICIO da abertura,
    /// antes de o livro estar pronto, e de novo a cada nova abertura.
    /// </summary>
    void MostrarLeitor();

    /// <summary>
    /// Volta para a Estante (<c>estante-retorno</c>). Chamado DEPOIS de a posicao ter sido gravada e de o documento ter sido fechado
    /// no viewer, entao a implementacao deve recarregar a Estante (<c>EstanteViewModel.RecarregarAsync</c>) para o Continuar
    /// mostrar "Lido hoje, 15:12" e o progresso novo.
    /// </summary>
    void MostrarEstante();
}
