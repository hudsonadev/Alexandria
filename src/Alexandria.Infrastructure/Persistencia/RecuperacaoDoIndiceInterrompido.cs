using Dapper;
using Microsoft.Extensions.Logging;

namespace Alexandria.Infrastructure.Persistencia;

/// <summary>
/// Partida do app (DATA-MODEL 2.4, regras de transicao): todo livro que ficou em <c>running</c> (indexacao interrompida por queda ou encerramento) volta
/// para <c>not_started</c>, com as linhas parciais de <c>document_page</c> apagadas (os gatilhos limpam o FTS) e os contadores zerados, para ser
/// reindexado depois (E5-5). So toca no indice: destaques, notas, marcadores e posicao ficam como estao.
/// <para>
/// O app NUNCA grava <c>running</c> (a indexacao de um livro e uma transacao so, entao uma queda no meio ja desfaz tudo); isto existe para o estado que
/// vier de fora (backup de uma versao com lotes, banco editado) e para a regra do modelo de dados nao depender de sorte. Sincrono, como o migrador.
/// </para>
/// </summary>
public sealed class RecuperacaoDoIndiceInterrompido
{
    private readonly FabricaDeConexaoSqlite _fabrica;
    private readonly ILogger<RecuperacaoDoIndiceInterrompido> _log;

    public RecuperacaoDoIndiceInterrompido(FabricaDeConexaoSqlite fabrica, ILogger<RecuperacaoDoIndiceInterrompido> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>Devolve quantos livros voltaram a <c>not_started</c>.</summary>
    public int Executar()
    {
        using var conexao = _fabrica.Abrir();
        using var transacao = conexao.IniciarEscrita();
        var paginas = conexao.Execute(
            "DELETE FROM document_page WHERE book_file_id IN (SELECT id FROM book_file WHERE index_state = 'running')");
        var livros = conexao.Execute(
            "UPDATE book_file SET index_state = 'not_started', index_error_code = NULL, index_error_detail = NULL, pages_with_text = NULL, " +
            "pages_failed = NULL, extractor = NULL, extractor_version = NULL, normalizer_version = NULL, indexed_at = NULL " +
            "WHERE index_state = 'running'");
        transacao.Confirmar();
        if (livros > 0)
        {
            _log.LogWarning("Indice: {Livros} livro(s) estavam com a indexacao interrompida e voltaram a nao indexado ({Paginas} pagina(s) parciais apagadas).", livros, paginas);
        }

        return livros;
    }
}
