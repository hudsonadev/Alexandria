namespace Alexandria.Infrastructure.Tests.Amostra;

/// <summary>[Fact] que e pulado, com motivo visivel no relatorio, quando a amostra livros/ nao existe.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FatoSeAmostraAttribute : FactAttribute
{
    public FatoSeAmostraAttribute()
    {
        if (!LocalizadorDaAmostra.Disponivel)
        {
            Skip = $"AMOSTRA AUSENTE: '{LocalizadorDaAmostra.Pasta}' nao existe ou nao tem PDFs "
                 + $"(defina {LocalizadorDaAmostra.VariavelDeAmbiente} ou crie livros/ na raiz). Teste pulado.";
        }
    }
}
