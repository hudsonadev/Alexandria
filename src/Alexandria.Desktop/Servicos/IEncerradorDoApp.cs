namespace Alexandria.Desktop.Servicos;

/// <summary>
/// Encerra o aplicativo depois que o reinicio da restauracao deu certo: o processo novo espera este terminar. Atras de interface para os
/// testes provarem a ordem "fechar leitor, reiniciar, encerrar" sem fechar nada de verdade.
/// </summary>
public interface IEncerradorDoApp
{
    /// <summary>Fecha a janela principal pelo caminho normal (grava o que falta, solta o viewer e libera a instancia unica ao sair).</summary>
    void Encerrar();
}

/// <summary>Fecha a janela principal: o fechamento normal cuida do resto e o processo termina quando ela fecha.</summary>
public sealed class EncerradorDoAppWpf : IEncerradorDoApp
{
    public void Encerrar()
    {
        var aplicacao = System.Windows.Application.Current;
        if (aplicacao is null)
        {
            return;
        }

        if (aplicacao.MainWindow is { } janela)
        {
            janela.Close();
        }
        else
        {
            aplicacao.Shutdown();
        }
    }
}

/// <summary>Guarda e fecha o Leitor ANTES de reiniciar (a posicao de leitura nao se perde).</summary>
public interface IFechadorDoLeitor
{
    /// <summary>Grava a posicao, fecha o documento no viewer e encerra a sessao do Leitor. Reversivel: o Leitor volta a abrir livros depois.</summary>
    Task FecharAsync();
}

/// <summary>Os caminhos que o backup mostra e abre, sem expor a Infrastructure (so a raiz de composicao a conhece).</summary>
public interface ILocaisDoAplicativo
{
    /// <summary>A pasta dos PDFs da biblioteca (dados\livros).</summary>
    string PastaDosLivros { get; }

    /// <summary>A pasta de logs.</summary>
    string PastaDeLogs { get; }

    /// <summary>A pasta <c>dados.anterior</c>, com a biblioteca de antes de uma restauracao que nao terminou.</summary>
    string PastaDadosAnterior { get; }

    /// <summary>A unidade onde fica a biblioteca ("C:"), ou "esse disco" se nao houver letra.</summary>
    string DiscoDosDados { get; }
}
