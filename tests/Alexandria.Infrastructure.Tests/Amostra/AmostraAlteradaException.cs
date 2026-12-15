namespace Alexandria.Infrastructure.Tests.Amostra;

/// <summary>A amostra livros/ (somente leitura) nao confere com o manifesto de hashes.</summary>
public sealed class AmostraAlteradaException : Exception
{
    public AmostraAlteradaException(string mensagem) : base(mensagem) { }
}
