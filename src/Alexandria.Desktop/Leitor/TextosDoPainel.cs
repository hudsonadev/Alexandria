using System.Globalization;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Desktop.Leitor;

/// <summary>Uma linha do aviso de marcador: o que houve (mármore) e a consequência (tinta2), numa linha só (LEITOR-ERROS 4.2).</summary>
public sealed record TextoDoAvisoDeMarcador(string OQueHouve, string Consequencia)
{
    public string Completo => $"{OQueHouve} {Consequencia}";
}

/// <summary>Qual operação de marcador falhou (muda o texto do aviso).</summary>
public enum OperacaoDeMarcador
{
    Marcar,
    Desmarcar,
    Excluir,
    Desfazer,
}

/// <summary>Textos do painel de marcadores e do aviso de marcador (LEITOR-ERROS.md seções 4, 5 e 6), aprovados no G5/E3-5.</summary>
public static class TextosDoPainel
{
    /// <summary>Estado vazio do painel, linha principal.</summary>
    public const string VazioPrincipal = "Nenhum marcador neste livro.";

    /// <summary>Estado vazio do painel, linha de apoio.</summary>
    public const string VazioApoio = "Para marcar a página que você está lendo, tecle Ctrl+D ou use o marcador no alto.";

    /// <summary>Texto genérico do aviso de marcador (ANTERIOR ao E3-5; a tela nova usa <see cref="LeitorViewModel.AvisoDeMarcador"/>).</summary>
    public const string ErroDeMarcador = "Não deu para salvar o marcador. Nada foi alterado; tente de novo.";

    /// <summary>Rotulo do cabecalho do painel (design: "Nesta leitura").</summary>
    public const string Cabecalho = "Nesta leitura";

    /// <summary>Rótulo da seção de marcadores além do fim do PDF (a tela aplica a caixa alta).</summary>
    public const string ForaDoLivro = "Fora do livro";

    /// <summary>Texto do esqueleto para o livro nunca aberto (a reabertura continua "Abrindo na p. 112").</summary>
    public const string AbrindoDoInicio = "Abrindo do início";

    public const string MarcadorExcluido = "Marcador excluído";

    public const string Desfazer = "Desfazer";

    public const string NomeDoDispensarAviso = "Dispensar o aviso";

    /// <summary>"O PDF atual tem 340 páginas. Estes marcadores apontam para páginas que ele não tem."</summary>
    public static string ExplicacaoDoForaDoLivro(int totalPaginas) =>
        string.Create(CultureInfo.InvariantCulture, $"O PDF atual tem {totalPaginas} {(totalPaginas == 1 ? "página" : "páginas")}. Estes marcadores apontam para páginas que ele não tem.");

    public static string NomeDoDesfazer(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Desfazer a exclusão do marcador da página {pagina}");

    /// <summary>Anúncio para leitor de tela ao excluir (Polite): "Marcador da página 97 excluído."</summary>
    public static string AnuncioDeExclusao(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Marcador da página {pagina} excluído.");

    /// <summary>Anúncio para leitor de tela ao desfazer: "Marcador da página 97 de volta."</summary>
    public static string AnuncioDeVolta(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Marcador da página {pagina} de volta.");

    /// <summary>
    /// O aviso de marcador (4.2) para a falha de <paramref name="operacao"/> na <paramref name="pagina"/>. <c>livro_nao_encontrado</c> e
    /// <c>marcador_pagina_invalida</c> têm texto próprio; os demais (<c>falha_ao_gravar</c>) usam o da operação.
    /// </summary>
    /// <summary>Aviso quando "Destacar" falha (E4-2). A selecao continua feita: a pessoa pode tentar de novo.</summary>
    public static TextoDoAvisoDeMarcador AvisoDeDestaque(Erro erro)
    {
        if (erro.Codigo.Equals(CodigosDeErro.Catalogo.LivroNaoEncontrado))
        {
            return new("Este livro não está mais na biblioteca.", "O destaque não foi salvo.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Destaques.LimiteDoLivro))
        {
            return new("Este livro chegou ao limite de destaques.", "O destaque não foi salvo.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Destaques.PaginaInvalida) || erro.Codigo.Equals(CodigosDeErro.Destaques.SelecaoInvalida))
        {
            return new("Não deu para destacar essa seleção.", "O destaque não foi salvo.");
        }

        return new("Não deu para salvar o destaque.", "Nada foi alterado; a seleção continua, tente de novo.");
    }

    public static TextoDoAvisoDeMarcador AvisoDeMarcador(Erro erro, OperacaoDeMarcador operacao, int pagina)
    {
        var p = pagina.ToString(CultureInfo.InvariantCulture);
        if (operacao == OperacaoDeMarcador.Desfazer)
        {
            return new($"Não deu para desfazer.", $"O marcador da p. {p} continua excluído.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Catalogo.LivroNaoEncontrado))
        {
            return new("Este livro não está mais na biblioteca.", "O marcador não foi salvo.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Marcadores.PaginaInvalida))
        {
            return new($"A p. {p} não existe neste PDF.", "O marcador não foi salvo.");
        }

        var oQueHouve = operacao switch
        {
            OperacaoDeMarcador.Desmarcar => $"Não deu para desmarcar a p. {p}.",
            OperacaoDeMarcador.Excluir => $"Não deu para excluir o marcador da p. {p}.",
            _ => $"Não deu para marcar a p. {p}.",
        };
        return new(oQueHouve, "Nada foi alterado; tente de novo.");
    }
}
