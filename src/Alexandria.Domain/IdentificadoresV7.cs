namespace Alexandria.Domain;

/// <summary>UUID versao 7 (RFC 9562): ordenavel no tempo, gerado pela aplicacao (DATA-MODEL 2.1).</summary>
public static class IdentificadoresV7
{
    public static Guid Novo() => Guid.CreateVersion7();

    public static Guid Novo(DateTimeOffset instante) => Guid.CreateVersion7(instante);

    public static bool EhVersao7(Guid valor) => valor != Guid.Empty && valor.Version == 7;
}
