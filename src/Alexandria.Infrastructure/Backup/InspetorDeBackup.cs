using Alexandria.Application.Backup;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// Inspecao rapida de um backup (E6-3, ARCHITECTURE 5.5 passo 1). So le o diretorio central do ZIP e o manifesto (<see cref="LeitorDePacote"/>:
/// limites do verificador, CRC-32 do manifesto, nomes de entrada validados, sem extrair PDFs nem ler o banco do pacote) e consulta as
/// contagens atuais da biblioteca para a tela "atual x backup". Nunca grava em disco. Se o banco em uso nao responder, a inspecao segue com
/// <see cref="InfoBackup.ContagensAtuais"/> nulo (o arquivo escolhido nao depende disso).
/// </summary>
public sealed class InspetorDeBackup : IInspecionarBackup
{
    private readonly IBancoDeDados _banco;
    private readonly PastasDoAplicativo? _pastas;
    private readonly LeitorDePacote _leitor;
    private readonly ILogger _log;

    /// <param name="versaoDoEsquemaDoApp">Ultima versao de esquema que este aplicativo conhece (<c>MigradorDeBanco.VersaoAlvo</c>).</param>
    public InspetorDeBackup(IBancoDeDados banco, int versaoDoEsquemaDoApp, ILogger<InspetorDeBackup>? log = null)
        : this(banco, versaoDoEsquemaDoApp, new OpcoesDoBackup(), log)
    {
    }

    /// <param name="pastas">Quando informado, a inspecao recusa logo se ha <c>dados.anterior</c> pendente (a restauracao seria cancelada na partida).</param>
    public InspetorDeBackup(IBancoDeDados banco, int versaoDoEsquemaDoApp, PastasDoAplicativo pastas, ILogger<InspetorDeBackup>? log = null)
        : this(banco, versaoDoEsquemaDoApp, new OpcoesDoBackup(), log, pastas)
    {
    }

    internal InspetorDeBackup(IBancoDeDados banco, int versaoDoEsquemaDoApp, OpcoesDoBackup opcoes, ILogger? log = null, PastasDoAplicativo? pastas = null)
    {
        ArgumentNullException.ThrowIfNull(banco);
        ArgumentNullException.ThrowIfNull(opcoes);
        ArgumentOutOfRangeException.ThrowIfLessThan(versaoDoEsquemaDoApp, 1);
        _banco = banco;
        _log = log ?? NullLogger.Instance;
        _pastas = pastas;
        _leitor = new LeitorDePacote(opcoes, versaoDoEsquemaDoApp, _log);
    }

    public Task<Resultado<InfoBackup>> ExecutarAsync(string arquivoBackup, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.Run(() => InspecionarAsync(arquivoBackup, ct), CancellationToken.None);
    }

    private async Task<Resultado<InfoBackup>> InspecionarAsync(string arquivo, CancellationToken ct)
    {
        if (_pastas is not null && CopiaAnteriorPendente.Existe(_pastas))
        {
            _log.LogWarning("Inspecao recusada: ha uma dados.anterior pendente de uma troca que nao terminou");
            return Resultado<InfoBackup>.Falha(CopiaAnteriorPendente.Erro());
        }

        var aberto = _leitor.Abrir(arquivo, ct);
        if (aberto.Falhou)
        {
            return Resultado<InfoBackup>.Falha(aberto.Erro);
        }

        using var pacote = aberto.Valor;
        var atuais = await ContarAtuaisAsync(ct).ConfigureAwait(false);
        return Resultado<InfoBackup>.Ok(_leitor.MontarInfo(pacote, atuais));
    }

    internal async Task<ContagensDoBackup?> ContarAtuaisAsync(CancellationToken ct)
    {
        try
        {
            return await _banco.ContarEmUsoAsync(ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is FalhaDePersistenciaException or SqliteException)
        {
            _log.LogWarning(e, "Nao foi possivel contar o conteudo atual da biblioteca para a inspecao do backup");
            return null;
        }
    }
}
