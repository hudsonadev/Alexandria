using System.Globalization;

namespace Alexandria.Desktop.Estante;

/// <summary>
/// Textos da Estante que dependem de numeros e datas (FLUXO e receitas.md). Funcoes puras, sem cultura do sistema:
/// os meses e os plurais sao fixos, para o texto nao mudar conforme a maquina.
/// </summary>
public static class FormatadorDeTextos
{
    private static readonly string[] Meses = ["jan", "fev", "mar", "abr", "mai", "jun", "jul", "ago", "set", "out", "nov", "dez"];

    public static string Plural(int quantidade, string singular, string plural) =>
        quantidade.ToString(CultureInfo.InvariantCulture) + " " + (quantidade == 1 ? singular : plural);

    /// <summary>"3 nov" no ano corrente; "3 nov de 2025" em outro ano.</summary>
    public static string DataCurta(DateTimeOffset data, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        var local = TimeZoneInfo.ConvertTime(data, fuso);
        var hoje = TimeZoneInfo.ConvertTime(agora, fuso);
        var texto = $"{local.Day} {Meses[local.Month - 1]}";
        return local.Year == hoje.Year ? texto : $"{texto} de {local.Year}";
    }

    /// <summary>"Lido hoje, 15:12", "Lido ontem, 22:40" e, antes disso, "Lido em 5 dez, 09:30".</summary>
    public static string QuandoLido(DateTimeOffset leitura, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        var local = TimeZoneInfo.ConvertTime(leitura, fuso);
        var hoje = TimeZoneInfo.ConvertTime(agora, fuso).Date;
        var hora = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == hoje)
        {
            return $"Lido hoje, {hora}";
        }

        if (local.Date == hoje.AddDays(-1))
        {
            return $"Lido ontem, {hora}";
        }

        return $"Lido em {DataCurta(leitura, agora, fuso)}, {hora}";
    }

    /// <summary>Uma das tres marcas do livro, com o genero que pede a concordancia.</summary>
    private readonly record struct Marca(int Quantidade, string Singular, string Plural, bool Feminino);

    /// <summary>So as marcas que existem, na ordem do painel: marcadores, destaques e notas.</summary>
    private static List<Marca> Existentes(int marcadores, int destaques, int notas)
    {
        var marcas = new List<Marca>(3);
        if (marcadores > 0)
        {
            marcas.Add(new Marca(marcadores, "marcador", "marcadores", Feminino: false));
        }

        if (destaques > 0)
        {
            marcas.Add(new Marca(destaques, "destaque", "destaques", Feminino: false));
        }

        if (notas > 0)
        {
            marcas.Add(new Marca(notas, "nota", "notas", Feminino: true));
        }

        return marcas;
    }

    private static string Lista(List<Marca> marcas)
    {
        var partes = marcas.Select(m => Plural(m.Quantidade, m.Singular, m.Plural)).ToList();
        return partes.Count == 1 ? partes[0] : string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[^1];
    }

    /// <summary>
    /// "2 marcadores, 3 destaques e 1 nota" (so os que existem; lista com virgulas e "e" antes do ultimo); null se nao ha nenhuma marca.
    /// </summary>
    public static string? ContagemDeAnotacoes(int marcadores, int destaques, int notas)
    {
        var marcas = Existentes(marcadores, destaques, notas);
        return marcas.Count == 0 ? null : Lista(marcas);
    }

    /// <summary>
    /// "2 marcadores, 3 destaques e 1 nota apagados" (aviso depois de remover, sem o ponto final). Com mais de uma especie, o masculino plural;
    /// com uma so, concorda com ela: "1 nota apagada", "2 notas apagadas", "1 marcador apagado". Null se nao ha nenhuma marca.
    /// </summary>
    public static string? AnotacoesApagadas(int marcadores, int destaques, int notas)
    {
        var marcas = Existentes(marcadores, destaques, notas);
        if (marcas.Count == 0)
        {
            return null;
        }

        string participio;
        if (marcas.Count > 1)
        {
            participio = "apagados";
        }
        else
        {
            var unica = marcas[0];
            participio = (unica.Feminino ? "apagada" : "apagado") + (unica.Quantidade > 1 ? "s" : string.Empty);
        }

        return $"{Lista(marcas)} {participio}";
    }

    /// <summary>
    /// Frase de perda do dialogo de remover (LEITOR-ERROS 13.4). Com <paramref name="nasDuasOpcoes"/> (Estante, com PDF): "Nas duas opcoes, os
    /// 2 marcadores, 3 destaques e 1 nota deste livro sao apagados de vez."; sem as opcoes (livro sem PDF): "Os 2 marcadores, 3 destaques e
    /// 1 nota deste livro sao apagados de vez.". O artigo concorda com o primeiro item ("o 1 marcador", "a 1 nota", "as 2 notas") e o verbo
    /// com o conjunto ("e apagado"/"e apagada" so com uma marca de quantidade 1). Null sem nenhuma marca.
    /// </summary>
    public static string? PerdaDasAnotacoes(int marcadores, int destaques, int notas, bool nasDuasOpcoes = true)
    {
        var marcas = Existentes(marcadores, destaques, notas);
        if (marcas.Count == 0)
        {
            return null;
        }

        var primeira = marcas[0];
        var artigo = primeira.Feminino
            ? (primeira.Quantidade == 1 ? "a" : "as")
            : (primeira.Quantidade == 1 ? "o" : "os");
        var singular = marcas.Count == 1 && primeira.Quantidade == 1;
        var verbo = singular ? (primeira.Feminino ? "é apagada" : "é apagado") : (marcas.Count == 1 && primeira.Feminino ? "são apagadas" : "são apagados");
        var abertura = nasDuasOpcoes ? $"Nas duas opções, {artigo}" : char.ToUpperInvariant(artigo[0]) + artigo[1..];
        return $"{abertura} {Lista(marcas)} deste livro {verbo} de vez.";
    }
}
