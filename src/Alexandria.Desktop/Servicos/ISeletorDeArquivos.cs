namespace Alexandria.Desktop.Servicos;

/// <summary>Dialogo de escolha de arquivos do Windows (importacao por botao e Ctrl+O).</summary>
public interface ISeletorDeArquivos
{
    /// <summary>Caminhos escolhidos (varios PDFs), ou null se a pessoa cancelou.</summary>
    IReadOnlyList<string>? EscolherPdfs();
}

/// <summary>Coisas do Windows Explorer que a Estante usa.</summary>
public interface IExploradorDeArquivos
{
    /// <summary>Abre a pasta do arquivo (selecionando-o, se existir). Nunca lanca: falha so vira um nao-fazer-nada.</summary>
    void MostrarNaPasta(string caminho);

    /// <summary>Tamanho do arquivo em bytes, ou null se nao existir ou nao der para ler.</summary>
    long? TamanhoDoArquivo(string caminho);

    /// <summary>Abre a pasta no Explorer (cria se faltar). Devolve falso se nao deu (o botao some e o caminho continua escrito).</summary>
    bool AbrirPasta(string pasta);
}
