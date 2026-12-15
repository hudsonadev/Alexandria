using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>As duas formas de remover um livro (ARCHITECTURE 2.1, FLUXO estante-remover).</summary>
public enum ModoRemocao
{
    /// <summary>Tira o livro e as suas anotacoes da biblioteca; o PDF continua na pasta (DEC-018 D2: o app nao o apaga sozinho).</summary>
    SoDaBiblioteca,

    /// <summary>Tira o livro e envia o PDF para a Lixeira do Windows. Nunca apaga em definitivo; sem desfazer (DEC-013).</summary>
    ApagarTambemOPdf,
}

/// <summary>O que sai junto com o livro (cascata, DEC-018 D1): "3 destaques e 1 nota". Marcadores e posicao tambem saem.</summary>
/// <param name="Destaques">Destaques do livro.</param>
/// <param name="Notas">Todas as notas do livro, inclusive as ligadas a destaques.</param>
/// <param name="Marcadores">Marcadores de pagina.</param>
public sealed record ContagemRemocao(int Destaques, int Notas, int Marcadores)
{
    /// <summary>Alguma coisa que o gestor escreveu ou marcou vai se perder (decide o texto "A perda das anotacoes").</summary>
    public bool TemAnotacoes => Destaques > 0 || Notas > 0 || Marcadores > 0;
}

/// <summary>O que aconteceu com o arquivo PDF.</summary>
public enum DestinoDoPdf
{
    /// <summary>Modo "so da biblioteca": o PDF segue na pasta da biblioteca.</summary>
    ContinuaNaPasta,

    /// <summary>Foi para a Lixeira do Windows.</summary>
    EnviadoParaLixeira,

    /// <summary>O arquivo ja nao estava na pasta (apagado por fora), em qualquer modo: nada a enviar e nada que "continue na pasta".</summary>
    JaNaoEstavaNaPasta,

    /// <summary>
    /// Modo "apagar tambem", mas a Lixeira nao recebeu o arquivo: o livro ja saiu da biblioteca e o PDF continua na pasta
    /// (nunca e apagado em definitivo). Veja <see cref="RelatorioRemocao.AvisoDoPdf"/>.
    /// </summary>
    NaoFoiParaALixeira,
}

/// <summary>Resultado de uma remocao bem-sucedida. O livro saiu do banco em todos os casos; o aviso trata so do PDF.</summary>
/// <param name="Titulo">Titulo do livro removido (para o aviso).</param>
/// <param name="Contagem">O que foi apagado junto.</param>
/// <param name="Modo">O modo pedido.</param>
/// <param name="Pdf">O que aconteceu com o arquivo.</param>
/// <param name="AvisoDoPdf">Presente so quando <paramref name="Pdf"/> e <see cref="DestinoDoPdf.NaoFoiParaALixeira"/>: codigo
/// <c>pdf_nao_foi_para_a_lixeira</c> e mensagem sem caminho.</param>
/// <param name="CausaDoAviso">Codigo do armazenamento que explica o aviso (ex.: <c>lixeira_indisponivel</c>); nulo se a causa foi uma excecao.</param>
public sealed record RelatorioRemocao(
    string Titulo,
    ContagemRemocao Contagem,
    ModoRemocao Modo,
    DestinoDoPdf Pdf,
    Erro? AvisoDoPdf,
    CodigoErro? CausaDoAviso);

/// <summary>
/// Previa para o dialogo de remocao: titulo, o que se perde e se o PDF ainda esta na pasta da biblioteca. Sem PDF (apagado por fora,
/// LEITOR-ERROS A-01) o dialogo nao oferece "apagar tambem o PDF": so ha o que tirar da biblioteca.
/// </summary>
public sealed record PrevisaoDeRemocao(string Titulo, ContagemRemocao Contagem, bool PdfPresente = true);
