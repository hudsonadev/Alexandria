using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Desktop.Estante;

/// <summary>
/// Texto do dialogo "Nao deu para importar" por codigo de erro (RF-027, ARCHITECTURE 4.5). Danificado e protegido por senha
/// usam o texto aprovado no prototipo; os demais seguem as propostas da secao 4.5 e aguardam o texto final de Orochi.
/// </summary>
public static class MensagensDeImportacao
{
    public const string EleNaoEntrou = "Ele não entrou na biblioteca.";

    /// <summary>A causa e o que fazer, sem o "Ele nao entrou na biblioteca." (o dialogo o coloca entre os dois).</summary>
    public static (string Causa, string Passo) Para(CodigoErro codigo)
    {
        var v = codigo.Valor;
        if (v == CodigosDeErro.Importacao.PdfDanificado.Valor)
        {
            return ("O arquivo está danificado.", "Baixe ou copie o arquivo de novo e importe outra vez.");
        }

        if (v == CodigosDeErro.Importacao.PdfProtegidoPorSenha.Valor)
        {
            return ("O PDF tem senha, e esta versão não importa PDFs protegidos.", "Remova a senha no programa que criou o arquivo e importe outra vez.");
        }

        if (v == CodigosDeErro.Importacao.NaoEPdf.Valor)
        {
            return ("Apesar do final .pdf, o arquivo não é um PDF.", "Confira o arquivo e importe outra vez.");
        }

        if (v == CodigosDeErro.Importacao.ExtensaoInvalida.Valor)
        {
            return ("O arquivo não é um PDF (não termina em .pdf).", "Escolha um arquivo PDF.");
        }

        if (v == CodigosDeErro.Importacao.ArquivoVazio.Valor)
        {
            return ("O arquivo está vazio.", "Baixe ou copie o arquivo de novo e importe outra vez.");
        }

        if (v == CodigosDeErro.Armazenamento.EspacoInsuficiente.Valor)
        {
            return ("Falta espaço no disco.", "Libere espaço e importe outra vez.");
        }

        if (v == CodigosDeErro.Armazenamento.OrigemEmUso.Valor)
        {
            return ("O arquivo está aberto em outro programa.", "Feche o outro programa e importe outra vez.");
        }

        if (v == CodigosDeErro.Armazenamento.OrigemSemPermissao.Valor)
        {
            return ("O Windows não deixou o ALEXANDRIA ler o arquivo.", "Confira as permissões do arquivo e importe outra vez.");
        }

        if (v == CodigosDeErro.Armazenamento.OrigemInexistente.Valor || v == CodigosDeErro.Armazenamento.OrigemInvalida.Valor)
        {
            return ("O arquivo não está mais no lugar de onde foi escolhido.", "Escolha o arquivo de novo.");
        }

        if (v == CodigosDeErro.Lote.PastaIlegivel.Valor)
        {
            return ("Não deu para ler a lista de arquivos da pasta.", "Confira se a pasta está acessível e importe outra vez.");
        }

        return ("Aconteceu um erro inesperado ao ler o arquivo.", "Tente importar outra vez. O detalhe técnico foi gravado no registro (log).");
    }
}
