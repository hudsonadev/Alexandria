namespace Alexandria.Application.Catalogo;

/// <summary>O que um caminho da lista do lote e, no momento de montar a fila.</summary>
public enum TipoDeOrigem
{
    Inexistente,
    Arquivo,
    Pasta,
}

/// <summary>Porta de sistema de arquivos do lote: classifica o caminho e lista os PDFs diretamente numa pasta (sem recursao).</summary>
public interface IListadorDePastas
{
    TipoDeOrigem Classificar(string caminho);

    /// <summary>Caminhos dos arquivos .pdf diretamente na pasta, em ordem alfabetica. Falha de leitura lanca excecao.</summary>
    IReadOnlyList<string> ListarPdfs(string pasta);
}
