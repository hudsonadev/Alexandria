using System.Globalization;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;

namespace Alexandria.Desktop.Leitor;

/// <summary>Uma linha do aviso de destaque/nota: o que houve (mármore) e a consequência (tinta2), no mesmo molde do aviso de marcador.</summary>
public sealed record TextoDoAvisoDeAnotacao(string OQueHouve, string Consequencia)
{
    public string Completo => $"{OQueHouve} {Consequencia}";
}

/// <summary>Qual operação de destaque ou nota falhou (muda o texto do aviso).</summary>
public enum OperacaoDeAnotacao
{
    Destacar,
    Anotar,
    CriarNotaDePagina,
    CriarNotaDoDestaque,
    SalvarNota,
    ExcluirNota,
    ExcluirDestaque,
    DesfazerExclusaoDeDestaque,
}

/// <summary>
/// Textos de destaques e notas no painel (FLUXO <c>leitor-nota</c> e <c>leitor-nota-excluir</c>; gosto.md: "Excluir esta nota?" Excluir · Manter).
/// Sugestões em pt-BR para a tela da Demeter; a tela pode usar estas constantes ou os seus próprios recursos.
/// </summary>
public static class TextosDeNotas
{
    /// <summary>Rodapé da nota em edição: "✓ Salvo" (a tela põe o "✓"; é estado, não botão).</summary>
    public const string Salvo = "Salvo";

    public const string Salvando = "Salvando…";

    public const string NaoSalvo = "Não salvo";

    /// <summary>Rodapé da nota em edição: botão secundário que fecha a edição.</summary>
    public const string Pronto = "Pronto";

    /// <summary>Rodapé da nota em edição: terracota, à esquerda.</summary>
    public const string ExcluirNota = "Excluir nota";

    /// <summary>Confirmação na própria linha (foco em <see cref="Manter"/>; Esc também mantém).</summary>
    public const string PerguntaDeExclusao = "Excluir esta nota?";

    public const string Excluir = "Excluir";

    public const string Manter = "Manter";

    /// <summary>Atalho no grupo da página atual.</summary>
    public const string NotaNestaPagina = "+ Nota nesta página";

    /// <summary>Botão do rodapé quando o estado é "Não salvo".</summary>
    public const string TentarDeNovo = "Tentar de novo";

    /// <summary>Texto de apoio do campo vazio (placeholder).</summary>
    public const string CampoVazio = "Escreva a sua nota";

    /// <summary>Rótulo do campo para leitor de tela.</summary>
    public const string NomeDoCampo = "Texto da nota";

    /// <summary>Linha de apoio do estado "Não salvo" ENQUANTO o gravador ainda tenta sozinho (a cada 5 s; E7-5, A-06, desenho aprovado em DEC-049).</summary>
    public const string ApoioDoNaoSalvo = "O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos.";

    /// <summary>Linha de apoio DEPOIS das tentativas automáticas (o gravador parou; a pessoa tenta de novo ou copia).</summary>
    public const string ApoioDoNaoSalvoParou = "O ALEXANDRIA parou de tentar sozinho. O texto continua aqui: tente de novo ou copie-o.";

    /// <summary>Depois de copiar: troca a linha de apoio (a área de transferência é de um só texto).</summary>
    public const string ApoioDoCopiado = "O texto foi copiado. Cole-o em outro lugar antes de copiar outra coisa.";

    /// <summary>Linha extra em terracota quando a área de transferência recusou.</summary>
    public const string FalhaAoCopiar = "Não deu para copiar. Tente de novo.";

    /// <summary>Botão do bloco "Não salvo": copia o corpo da nota. Vira <see cref="Copiado"/> por 2 s.</summary>
    public const string CopiarOTexto = "Copiar o texto";

    public const string NomeDoCopiarOTexto = "Copiar o texto da nota";

    /// <summary>O botão depois de copiar (2 s, Polite).</summary>
    public const string Copiado = "✓ Copiado";

    /// <summary>Nome acessível do "Tentar de novo" do bloco "Não salvo".</summary>
    public const string NomeDoTentarDeNovo = "Tentar salvar a nota de novo";

    /// <summary>Rodapé em "Não salvo": no lugar de "Excluir nota" (terracota, à esquerda). A reticência diz que há confirmação.</summary>
    public const string Descartar = "Descartar…";

    /// <summary>Confirmação do descarte, na própria linha (foco em <see cref="ManterOTexto"/>; Esc também mantém).</summary>
    public const string PerguntaDeDescarte = "Descartar o texto que não foi salvo?";

    public const string ExplicacaoDoDescarte = "Perde-se o que foi escrito desde a última vez que a nota foi salva. O resto da nota fica.";

    /// <summary>Variante da explicação para a nota nova que nunca teve texto salvo.</summary>
    public const string ExplicacaoDoDescarteDeNotaNova = "A nota fica sem texto.";

    public const string ConfirmarDescarte = "Descartar";

    public const string ManterOTexto = "Manter";

    public const string NomeParaManterOTexto = "Manter o texto";

    /// <summary>Anúncio (Polite) do descarte: "Texto não salvo da nota da página 12 descartado."</summary>
    public static string AnuncioDeTextoDescartado(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Texto não salvo da nota da página {pagina} descartado.");

    /// <summary>Nome acessível do "Descartar…": "Descartar o texto não salvo da nota da página 12".</summary>
    public static string NomeParaDescartar(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Descartar o texto não salvo da nota da página {pagina}");

    // ---------- destaque excluído (A-05, desfazer de 5 s) ----------

    /// <summary>A linha do destaque durante a janela de desfazer.</summary>
    public const string DestaqueExcluido = "Destaque excluído";

    public const string Desfazer = "Desfazer";

    public static string NomeDoDesfazerDoDestaque(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Desfazer a exclusão do destaque da página {pagina}");

    public static string AnuncioDeDestaqueExcluido(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Destaque da página {pagina} excluído.");

    public static string AnuncioDeDestaqueDeVolta(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Destaque da página {pagina} de volta.");

    /// <summary>Falha ao desfazer: a linha continua até o fim do tempo (nova tentativa possível).</summary>
    public static TextoDoAvisoDeAnotacao AvisoDeFalhaAoDesfazerODestaque(int pagina) =>
        new("Não deu para desfazer.", string.Create(CultureInfo.InvariantCulture, $"O destaque da p. {pagina} continua excluído."));

    // ---------- sair ou fechar com a nota não salva ----------

    /// <summary>Faixa quando Voltar, outro livro ou outra nota são recusados: a nota não saiu do lugar.</summary>
    public static TextoDoAvisoDeAnotacao AvisoDeSaidaBloqueada(int pagina) =>
        new(string.Create(CultureInfo.InvariantCulture, $"A nota da p. {pagina} não foi salva."), "Para sair, copie o texto ou descarte-o.");

    /// <summary>A mesma faixa depois de copiar (e enquanto o texto não for editado): o próximo Voltar sai.</summary>
    public static TextoDoAvisoDeAnotacao AvisoDeSaidaDepoisDeCopiar(int pagina) =>
        new(string.Create(CultureInfo.InvariantCulture, $"A nota da p. {pagina} não foi salva."), "O texto foi copiado; agora dá para sair.");

    /// <summary>Janela ao fechar o app com a nota não salva (título, display 20).</summary>
    public static string TituloDaJanelaDeNotaNaoSalva(int pagina) => string.Create(CultureInfo.InvariantCulture, $"A nota da p. {pagina} não foi salva");

    public static string CorpoDaJanelaDeNotaNaoSalva(string tituloDoLivro) => $"O texto dela, em “{tituloDoLivro}”, ainda não está gravado na biblioteca.";

    public const string AvisoDaJanelaDeNotaNaoSalva = "Se fechar agora, esse texto se perde.";

    public const string FecharSemANota = "Fechar sem a nota";

    public const string CopiarEFechar = "Copiar e fechar";

    public const string VoltarANota = "Voltar à nota";

    /// <summary>Região viva Assertive do 1º "Não salvo": o rodapé mais a linha de apoio.</summary>
    public static string AnuncioDoNaoSalvo(string apoio) => $"{NaoSalvo}. {apoio}";

    /// <summary>"Nota da página 12" (nome do item para leitor de tela).</summary>
    public static string NomeDaNota(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Nota da página {pagina}");

    public static string NomeDoDestaque(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Destaque da página {pagina}");

    public static string NomeParaExcluirNota(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Excluir nota da página {pagina}");

    public static string NomeParaExcluirDestaque(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Excluir destaque da página {pagina}");

    public static string NomeParaEditarNota(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Editar nota da página {pagina}");

    /// <summary>Anúncio (Polite) ao criar a nota: "Nota criada na página 12."</summary>
    public static string AnuncioDeNotaCriada(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Nota criada na página {pagina}.");

    public static string AnuncioDeNotaExcluida(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Nota da página {pagina} excluída.");

    public static string AnuncioDeNotaVaziaDescartada(int pagina) => string.Create(CultureInfo.InvariantCulture, $"Nota vazia da página {pagina} descartada.");

    /// <summary>
    /// Pergunta ANTES de excluir um destaque que tem nota (ARCHITECTURE D1): a nota não se perde. A tela mostra isto num diálogo/linha de
    /// confirmação com Excluir · Manter; <see cref="LeitorViewModel.ExcluirDestaqueDoPainelAsync"/> só roda depois do "Excluir".
    /// </summary>
    public static string ConfirmacaoDeExcluirDestaqueComNota(int pagina) =>
        string.Create(CultureInfo.InvariantCulture, $"Este destaque tem uma nota. Se você excluir o destaque, a nota continua como nota da página {pagina}.");

    /// <summary>Aviso informativo DEPOIS de excluir o destaque que tinha nota (<see cref="LeitorViewModel.AvisoInformativoDoPainel"/>).</summary>
    public static string AvisoDaNotaQueVirouDePagina(int pagina) =>
        string.Create(CultureInfo.InvariantCulture, $"Destaque excluído. A nota continua, agora como nota da página {pagina}.");

    /// <summary>O aviso de destaque/nota para a falha de <paramref name="operacao"/>. Texto próprio: não é o aviso de marcador.</summary>
    public static TextoDoAvisoDeAnotacao Aviso(Erro erro, OperacaoDeAnotacao operacao)
    {
        if (erro.Codigo.Equals(CodigosDeErro.Catalogo.LivroNaoEncontrado))
        {
            return new("Este livro não está mais na biblioteca.", operacao is OperacaoDeAnotacao.ExcluirNota or OperacaoDeAnotacao.ExcluirDestaque ? "Nada foi alterado." : "Nada foi salvo.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Destaques.LimiteDoLivro))
        {
            return new("Este livro chegou ao limite de destaques.", "Nada foi salvo.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Notas.LimiteDoLivro))
        {
            return new("Este livro chegou ao limite de notas.", "A nota não foi criada.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Notas.NaoEncontrada))
        {
            return new("Esta nota não existe mais.", "A lista foi atualizada.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Notas.DestaqueNaoEncontrado))
        {
            return new("Este destaque não existe mais.", "A lista foi atualizada.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Notas.CorpoLongoDemais))
        {
            return new(string.Create(CultureInfo.InvariantCulture, $"A nota passou do limite de {LimitesDeNota.CaracteresDoCorpo / 1000}.000 caracteres."), "O que passou do limite não foi salvo; corte um pouco do texto.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Notas.CorpoInvalido))
        {
            return new("A nota tem caracteres que não podem ser salvos.", "Apague-os para voltar a salvar.");
        }

        if (erro.Codigo.Equals(CodigosDeErro.Destaques.PaginaInvalida) || erro.Codigo.Equals(CodigosDeErro.Destaques.SelecaoInvalida)
            || erro.Codigo.Equals(CodigosDeErro.Notas.PaginaInvalida))
        {
            return operacao is OperacaoDeAnotacao.Anotar
                ? new("Não deu para anotar essa seleção.", "A anotação não foi salva.")
                : operacao is OperacaoDeAnotacao.CriarNotaDePagina
                    ? new("Esta página não existe neste PDF.", "A nota não foi criada.")
                    : new("Não deu para destacar essa seleção.", "O destaque não foi salvo.");
        }

        return operacao switch
        {
            OperacaoDeAnotacao.Destacar => new("Não deu para salvar o destaque.", "Nada foi alterado; a seleção continua, tente de novo."),
            OperacaoDeAnotacao.Anotar => new("Não deu para salvar a anotação.", "Nada foi alterado; a seleção continua, tente de novo."),
            OperacaoDeAnotacao.CriarNotaDePagina or OperacaoDeAnotacao.CriarNotaDoDestaque => new("Não deu para criar a nota.", "Nada foi alterado; tente de novo."),
            OperacaoDeAnotacao.SalvarNota => new("Não deu para salvar a nota.", "O texto continua aqui: tente de novo ou copie-o."),
            OperacaoDeAnotacao.ExcluirNota => new("Não deu para excluir a nota.", "Ela continua no livro."),
            OperacaoDeAnotacao.DesfazerExclusaoDeDestaque => new("Não deu para desfazer.", "O destaque continua excluído."), // sem a página; o caminho do ViewModel usa AvisoDeFalhaAoDesfazerODestaque(pagina)
            _ => new("Não deu para excluir o destaque.", "Ele continua no livro."),
        };
    }

    /// <summary>"Não salvo" com o motivo, para a linha de apoio sob o rodapé quando o erro não é transitório.</summary>
    public static string ApoioDoErroDeGravacao(Erro erro) => Aviso(erro, OperacaoDeAnotacao.SalvarNota).Completo;
}
