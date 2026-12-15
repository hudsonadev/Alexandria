using Alexandria.Application.Armazenamento;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Marca barata de "PDF alterado" para a Estante (E7-5). NUNCA calcula hash: so olha tamanho e data (metadados) e consulta o que a ultima
/// abertura do livro guardou. Nunca lanca por arquivo ou banco.
/// </summary>
public interface IVerificadorDeArquivosAlterados
{
    /// <summary>
    /// Dos livros pedidos, os que tem o PDF diferente do importado: (1) tamanho diferente do registrado (prova, sem ler o arquivo) ou (2) uma
    /// conferencia guardada, valida para o tamanho e a data de agora, com hash diferente do registrado. Livro com PDF ausente nao entra aqui
    /// (e <c>PdfAusente</c>). Aproveita a lista completa de referencias para limpar do registro as entradas de livros que sairam da biblioteca.
    /// </summary>
    Task<IReadOnlySet<LivroId>> AlteradosEntreAsync(IReadOnlyCollection<LivroId> ids, CancellationToken ct);
}

/// <summary>
/// <see cref="IVerificadorDeArquivosAlterados"/> sobre as referencias do banco, o inspetor de arquivos e o registro local. A medida de cada arquivo
/// fica em cache por <see cref="ValidadeDoCache"/> (a Estante recarrega a lista a cada tecla da busca), como em <see cref="VerificadorDePdfs"/>.
/// <para>
/// POR QUE SEM HASH NA PARTIDA: calcular o SHA-256 de todos os livros leria a biblioteca inteira a cada abertura do aplicativo (a ~900 MB/s, 10 GB
/// levam mais de 10 s de disco, acordando HDDs e competindo com a reindexacao) para achar um caso raro. O custo e o limite assumidos: um PDF
/// trocado por outro de MESMO tamanho so recebe o selo depois de aberto uma vez (a abertura calcula o hash e o guarda); trocado por tamanho diferente, o
/// selo aparece na hora.
/// </para>
/// </summary>
public sealed class VerificadorDeArquivosAlterados : IVerificadorDeArquivosAlterados
{
    public static readonly TimeSpan ValidadeDoCache = TimeSpan.FromSeconds(10);

    private readonly IConsultasDeReferenciaDosArquivos _referencias;
    private readonly IInspetorDeArquivoDoLivro _arquivos;
    private readonly IRegistroDeArquivosConferidos _registro;
    private readonly TimeProvider _relogio;
    private readonly object _trava = new();
    private readonly Dictionary<string, (ObservacaoDoArquivo? Medida, DateTimeOffset Em)> _cache = new(StringComparer.Ordinal);

    public VerificadorDeArquivosAlterados(
        IConsultasDeReferenciaDosArquivos referencias, IInspetorDeArquivoDoLivro arquivos, IRegistroDeArquivosConferidos registro, TimeProvider? relogio = null)
    {
        _referencias = referencias ?? throw new ArgumentNullException(nameof(referencias));
        _arquivos = arquivos ?? throw new ArgumentNullException(nameof(arquivos));
        _registro = registro ?? throw new ArgumentNullException(nameof(registro));
        _relogio = relogio ?? TimeProvider.System;
    }

    public async Task<IReadOnlySet<LivroId>> AlteradosEntreAsync(IReadOnlyCollection<LivroId> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return new HashSet<LivroId>();
        }

        try
        {
            var pedidos = ids.ToHashSet();
            var todas = await _referencias.ListarAsync(ct).ConfigureAwait(false);
            _registro.RemoverOrfaos(todas.Select(r => r.Id).ToHashSet());
            return await Task.Run(() => todas.Where(r => pedidos.Contains(r.Id) && EstaAlterado(r)).Select(r => r.Id).ToHashSet(), ct).ConfigureAwait(false);
        }
        catch (FalhaDePersistenciaException)
        {
            return new HashSet<LivroId>(); // a lista da Estante nao some por causa disto: sem informacao, sem selo
        }
    }

    private bool EstaAlterado(ReferenciaDoArquivo referencia)
    {
        if (Medir(referencia.ArquivoRelativo) is not { } medida)
        {
            return false;
        }

        if (medida.TamanhoBytes != referencia.TamanhoBytes)
        {
            return true;
        }

        if (medida.ModificadoEmUtc == referencia.ModificadoEmUtc)
        {
            return false; // tamanho e data do registro: o mesmo arquivo, como na abertura do livro
        }

        return _registro.Obter(referencia.Id) is { } guardada && guardada.ValeParaOArquivo(medida) && guardada.HashObservado != referencia.Hash;
    }

    private ObservacaoDoArquivo? Medir(string relativo)
    {
        var agora = _relogio.GetUtcNow();
        lock (_trava)
        {
            if (_cache.TryGetValue(relativo, out var visto) && agora - visto.Em < ValidadeDoCache)
            {
                return visto.Medida;
            }
        }

        var medida = _arquivos.Observar(relativo);
        lock (_trava)
        {
            _cache[relativo] = (medida, agora);
        }

        return medida;
    }
}
