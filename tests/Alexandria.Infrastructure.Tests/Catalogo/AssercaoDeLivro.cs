using Alexandria.Domain;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary><c>Livro</c> e uma entidade (igualdade por referencia): compara o conteudo, propriedade por propriedade.</summary>
internal static class AssercaoDeLivro
{
    public static void Igual(Livro esperado, Livro atual)
    {
        foreach (var propriedade in typeof(Livro).GetProperties())
        {
            Assert.True(
                Equals(propriedade.GetValue(esperado), propriedade.GetValue(atual)),
                $"{propriedade.Name}: esperado '{propriedade.GetValue(esperado)}', veio '{propriedade.GetValue(atual)}'");
        }
    }
}
