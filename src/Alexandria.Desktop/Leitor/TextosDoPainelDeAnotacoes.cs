using System.Globalization;

namespace Alexandria.Desktop.Leitor;

/// <summary>As seções do painel "Nesta leitura" (abas): Marcadores, Destaques e Notas.</summary>
public enum AbaDoPainel
{
    Marcadores,
    Destaques,
    Notas,
}

/// <summary>
/// Textos da tela do painel de destaques e notas (E4-3, parte 2). Os textos de nota e de aviso que o ViewModel já entrega ficam em
/// <see cref="TextosDeNotas"/>; aqui estão os que só a tela usa: abas, estados vazios, aviso do PDF sem texto, nomes de automação e a
/// concordância de número ("1 nota", "2 notas"). Tudo em pt-BR.
/// </summary>
public static class TextosDoPainelDeAnotacoes
{
    public const string AbaMarcadores = "Marcadores";

    public const string AbaDestaques = "Destaques";

    public const string AbaNotas = "Notas";

    /// <summary>Nome da lista de abas para o leitor de tela.</summary>
    public const string NomeDasAbas = "Seções do painel";

    // ---------- vazios ----------

    public const string DestaquesVazioPrincipal = "Nenhum destaque neste livro.";

    public const string DestaquesVazioApoio = "Selecione um trecho e tecle Ctrl+H para destacar, ou Ctrl+J para anotar.";

    public const string NotasVazioPrincipal = "Nenhuma nota neste livro.";

    public const string NotasVazioApoio = "Selecione um trecho e tecle Ctrl+J, ou use “+ Nota nesta página”.";

    public const string NotasVazioApoioSemTexto = "Use “+ Nota nesta página” para anotar a página que você está lendo.";

    /// <summary>Aviso do PDF só imagem (FLUXO <c>leitor-sem-texto</c>; texto do protótipo).</summary>
    public const string AvisoDoPdfSemTexto = "Este PDF é digitalizado (as páginas são imagens): não dá para destacar trechos. Marcadores e notas de página funcionam.";

    // ---------- itens ----------

    /// <summary>Nota que nasceu da página, sem trecho destacado (o item mostra isto no lugar da citação).</summary>
    public const string NotaDePagina = "Nota de página";

    /// <summary>Nota ainda sem texto.</summary>
    public const string NotaSemTexto = "Nota sem texto";

    public const string AdicionarNota = "Adicionar nota";

    public const string VerNota = "Ver nota";

    public const string EditarNota = "Editar";

    public const string DestaqueComNota = "Com nota";

    public const string DispensarAvisoInformativo = "Dispensar o aviso";

    public const string DispensarAvisoDeAnotacao = "Dispensar o aviso";

    /// <summary>Nome do grupo da confirmação em linha (leitor de tela).</summary>
    public const string NomeDaConfirmacao = "Confirmar exclusão";

    /// <summary>Nome do grupo do rodapé da nota (leitor de tela).</summary>
    public const string NomeDoRodapeDaNota = "Ações da nota";

    // ---------- concordância ----------

    /// <summary>"0 marcadores", "1 marcador", "2 marcadores".</summary>
    public static string Marcadores(int n) => Contar(n, "marcador", "marcadores");

    public static string Destaques(int n) => Contar(n, "destaque", "destaques");

    public static string Notas(int n) => Contar(n, "nota", "notas");

    private static string Contar(int n, string singular, string plural) =>
        string.Create(CultureInfo.InvariantCulture, $"{n} {(n == 1 ? singular : plural)}");

    /// <summary>Texto visível da aba: "Marcadores 3" (o protótipo).</summary>
    public static string TextoDaAba(string nome, int n) => string.Create(CultureInfo.InvariantCulture, $"{nome} {n}");

    /// <summary>Descrição curta da aba para o leitor de tela: "3 destaques".</summary>
    public static string DescricaoDaAba(AbaDoPainel aba, int n) => aba switch
    {
        AbaDoPainel.Marcadores => Marcadores(n),
        AbaDoPainel.Destaques => Destaques(n),
        _ => Notas(n),
    };
}
