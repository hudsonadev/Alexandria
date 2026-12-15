namespace Alexandria.Desktop.Tests;

/// <summary>
/// Testes que montam janelas e controles do WPF. Rodam um de cada vez: o carregamento de recursos pack:// de varias threads STA
/// ao mesmo tempo falha de vez em quando dentro do System.IO.Packaging (NullReferenceException em PackagePart).
/// </summary>
[CollectionDefinition(Nome, DisableParallelization = true)]
public sealed class ColecaoWpf
{
    public const string Nome = "Wpf";
}
