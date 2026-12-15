using System.Reflection;
using System.Text.RegularExpressions;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>Carrega os scripts <c>Migracoes\NNNN_nome.sql</c> embutidos no assembly, em ordem de versao.</summary>
public static partial class ScriptsEmbutidos
{
    public static IReadOnlyList<ScriptDeMigracao> Carregar()
    {
        var assembly = typeof(ScriptsEmbutidos).Assembly;
        var scripts = new List<ScriptDeMigracao>();
        foreach (var recurso in assembly.GetManifestResourceNames())
        {
            var casamento = NomeDoRecurso().Match(recurso);
            if (!casamento.Success)
            {
                continue;
            }

            using var fluxo = assembly.GetManifestResourceStream(recurso)!;
            using var leitor = new StreamReader(fluxo);
            scripts.Add(new ScriptDeMigracao(int.Parse(casamento.Groups["versao"].Value), casamento.Groups["nome"].Value, leitor.ReadToEnd()));
        }

        return [.. scripts.OrderBy(s => s.Versao)];
    }

    [GeneratedRegex(@"\.Migracoes\.(?<versao>\d{4})_(?<nome>.+)\.sql$")]
    private static partial Regex NomeDoRecurso();
}
