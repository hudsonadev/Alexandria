namespace Alexandria.Infrastructure.Tests.Amostra;

/// <summary>Acha a pasta da amostra: variavel ALEXANDRIA_AMOSTRA ou &lt;raiz do repositorio&gt;\livros.</summary>
internal static class LocalizadorDaAmostra
{
    public const string VariavelDeAmbiente = "ALEXANDRIA_AMOSTRA";

    public static string Pasta { get; } = Resolver(Environment.GetEnvironmentVariable(VariavelDeAmbiente), RaizDoRepositorio());

    public static bool Disponivel { get; } = EstaDisponivel(Pasta);

    public static string Resolver(string? variavel, string raizDoRepositorio) =>
        string.IsNullOrWhiteSpace(variavel) ? Path.Combine(raizDoRepositorio, "livros") : variavel;

    /// <summary>Disponivel = a pasta existe e tem ao menos um PDF. Pasta ausente ou vazia significa "pular", nunca "falhar".</summary>
    public static bool EstaDisponivel(string pasta) =>
        Directory.Exists(pasta) && Directory.EnumerateFiles(pasta, "*.pdf").Any();

    public static string RaizDoRepositorio()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Alexandria.sln")))
                return dir.FullName;
        }
        throw new DirectoryNotFoundException("Alexandria.sln nao encontrada acima de " + AppContext.BaseDirectory);
    }
}
