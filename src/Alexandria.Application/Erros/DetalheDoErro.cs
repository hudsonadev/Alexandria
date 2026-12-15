using Alexandria.Domain;

namespace Alexandria.Application.Erros;

/// <summary>
/// Subcausa de uma falha que o codigo sozinho nao distingue (ex.: <c>backup_destino_invalido</c> junta varias). Serve para a interface escolher
/// o texto e a acao certos. Os codigos de erro NAO mudam: a subcausa e um campo adicional (<see cref="Erro.Detalhe"/>).
/// </summary>
public enum SubcausaDoErro
{
    /// <summary>Nenhuma subcausa conhecida (o codigo basta).</summary>
    Nenhuma,

    // backup_destino_invalido
    PastaNaoInformada,
    CaminhoInvalido,
    PastaInexistente,
    SemPermissao,
    DentroDoAplicativo,
    ArquivoGrandeDemaisParaOVolume,
    NomesEsgotados,
    DestinoRecusado,

    // backup_sem_espaco
    EspacoInsuficienteNoDestino,
    EspacoInsuficienteNaPastaDoAplicativo,
    DiscoCheioDuranteAGravacao,

    // restauracao_sem_espaco (E6-5, T-1): a verificacao previa traz bytes; disco cheio no meio da gravacao usa DiscoCheioDuranteAGravacao, sem bytes
    EspacoInsuficienteParaPrepararRestauracao,

    // restauracao_anterior_pendente
    CopiaAnteriorPendente,
}

/// <summary>
/// Detalhe tipado de um <see cref="Erro"/> (campo <see cref="Erro.Detalhe"/>). Sem caminho absoluto. Os bytes so vem quando o programa os
/// conhece (verificacao previa de espaco); em falha no meio da gravacao sao nulos.
/// </summary>
public sealed record DetalheDoErro(SubcausaDoErro Subcausa, long? BytesNecessarios = null, long? BytesLivres = null)
{
    /// <summary>A interface pode oferecer "Mostrar na pasta" para a pessoa resolver (hoje: a copia anterior pendente da restauracao).</summary>
    public bool PodeMostrarNaPasta => Subcausa == SubcausaDoErro.CopiaAnteriorPendente;
}

public static class ErroComDetalhe
{
    /// <summary>O detalhe tipado do erro, ou nulo se ele nao tem.</summary>
    public static DetalheDoErro? ObterDetalhe(this Erro erro) => erro.Detalhe as DetalheDoErro;
}
