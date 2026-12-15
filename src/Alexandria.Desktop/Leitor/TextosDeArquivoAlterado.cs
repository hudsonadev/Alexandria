namespace Alexandria.Desktop.Leitor;

/// <summary>
/// Textos do aviso de PDF alterado (E7-5, Q-10 a; desenho aprovado em DEC-049: E7-5-LACUNAS.md 2.3 e 11.1): a faixa acima da régua, as
/// ações dela e o selo "PDF alterado" da Estante. Um único lugar para os textos (nenhuma string espalhada pelas telas).
/// </summary>
public static class TextosDeArquivoAlterado
{
    /// <summary>Faixa, linha 1 (mármore).</summary>
    public const string Linha1 = "Este PDF mudou desde que entrou na biblioteca.";

    /// <summary>Faixa, linha 2 (tinta2).</summary>
    public const string Linha2 = "Os marcadores, destaques e notas continuam salvos, mas podem não cair mais no lugar certo da página.";

    /// <summary>Nome do conjunto para o leitor de tela (as duas linhas, Polite ao aparecer).</summary>
    public const string NomeDaFaixa = Linha1 + " " + Linha2;

    /// <summary>Botão fantasma da faixa. Abre o seletor do backup sem sair do livro (mesmo padrão do Ctrl+O).</summary>
    public const string RestaurarDeUmBackup = "Restaurar de um backup…";

    /// <summary>Dica e HelpText do <see cref="RestaurarDeUmBackup"/>.</summary>
    public const string AjudaDoRestaurar = "Troca a biblioteca inteira pela de um backup. Antes de trocar, mostra o que muda.";

    /// <summary>Botão fantasma da faixa: o mesmo "Abrir a pasta do livro" do erro A-01.</summary>
    public const string AbrirAPastaDoLivro = "Abrir a pasta do livro";

    /// <summary>Nome do X da faixa.</summary>
    public const string DispensarOAviso = "Dispensar o aviso";

    /// <summary>Dica do X (ele volta se o arquivo mudar de novo).</summary>
    public const string DicaDoDispensar = "Dispensar o aviso (ele volta se o PDF mudar de novo)";

    /// <summary>Selo na legenda da capa, no lugar do autor (ícone "alterado" + este texto).</summary>
    public const string SeloNaEstante = "PDF alterado";

    /// <summary>Dica do selo.</summary>
    public const string DicaDoSelo = "O PDF mudou desde que entrou na biblioteca. As marcas podem estar fora do lugar.";

    /// <summary>Complemento do nome da capa: "Meditações, Marco Aurélio, 33% lido, PDF alterado".</summary>
    public const string ParteDoNomeDaCapa = "PDF alterado";
}
