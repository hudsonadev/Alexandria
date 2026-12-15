using Alexandria.Domain;

namespace Alexandria.Application.Armazenamento;

/// <summary>Abstracao da Lixeira do Windows. Os testes usam um adaptador que nunca toca a Lixeira real.</summary>
public interface ILixeira
{
    /// <summary>Envia o arquivo (caminho absoluto) para a Lixeira. Falha em vez de apagar em definitivo.</summary>
    Resultado EnviarParaLixeira(string caminhoAbsoluto);
}
