namespace Alexandria.Infrastructure.Tests.Amostra;

/// <summary>
/// Fixture da colecao "Amostra": confere os SHA-256 antes (inicializacao) e depois (encerramento).
/// Uma divergencia lanca <see cref="AmostraAlteradaException"/>: na inicializacao reprova os testes da colecao,
/// no encerramento o xUnit registra falha de limpeza da colecao e a execucao termina com falha.
/// Sem a pasta, fica indisponivel e nao falha.
/// </summary>
public sealed class AmostraFixture : IAsyncLifetime
{
    private readonly string _pasta;
    private readonly ManifestoDaAmostra _manifesto;

    public AmostraFixture()
        : this(LocalizadorDaAmostra.Pasta, ManifestoDaAmostra.CarregarVersionado())
    {
    }

    internal AmostraFixture(string pasta, ManifestoDaAmostra manifesto)
    {
        _pasta = pasta;
        _manifesto = manifesto;
        Disponivel = LocalizadorDaAmostra.EstaDisponivel(pasta);
    }

    public bool Disponivel { get; }

    internal string Pasta => _pasta;

    internal ManifestoDaAmostra Manifesto => _manifesto;

    public Task InitializeAsync()
    {
        Conferir("antes");
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        Conferir("depois");
        return Task.CompletedTask;
    }

    private void Conferir(string momento)
    {
        if (!Disponivel)
            return;
        var divergencias = GuardaDaAmostra.Conferir(_pasta, _manifesto);
        if (divergencias.Count == 0)
            return;
        var lista = string.Join("; ", divergencias.Select(d => $"{d.Nome} ({d.Tipo})"));
        throw new AmostraAlteradaException(
            $"A amostra livros/ diverge do manifesto de hashes {momento} dos testes: {lista}. A amostra e somente leitura.");
    }
}

[CollectionDefinition(Nome)]
public sealed class AmostraCollection : ICollectionFixture<AmostraFixture>
{
    public const string Nome = "Amostra";
}
