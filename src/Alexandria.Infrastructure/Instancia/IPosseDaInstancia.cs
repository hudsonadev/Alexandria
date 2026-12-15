namespace Alexandria.Infrastructure.Instancia;

/// <summary>
/// Quem segura a instancia unica (ARCHITECTURE 5.2). So a PRIMEIRA instancia pode mexer em <c>dados\</c> na partida: a rotina de recuperacao
/// da restauracao pergunta isto antes de tocar em qualquer pasta. Existe como interface para os testes provarem a regra com uma posse falsa.
/// </summary>
public interface IPosseDaInstancia
{
    bool EhPrimeira { get; }
}
