using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// Carrega o livro, a posicao salva, os marcadores (com as contagens do painel) e confere que o PDF ainda esta na pasta da biblioteca. Nao altera nada (nao toca
/// <c>last_read_at</c>: quem registra a abertura e <see cref="ISalvarPosicao"/>, depois de o viewer abrir o documento).
/// Falhas esperadas: <c>livro_nao_encontrado</c>, <c>arquivo_ausente</c> (o PDF foi apagado por fora; o livro continua na
/// biblioteca) e <c>falha_ao_ler</c> (o banco recusou a leitura).
/// </summary>
public interface IAbrirLivroParaLeitura
{
    Task<Resultado<SessaoDeLeitura>> ExecutarAsync(LivroId id, CancellationToken ct);
}
