using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Backup;

/// <summary>O que ha no disco, olhado na partida: <c>dados\</c>, <c>dados.anterior\</c> e a pasta <c>dados\</c> dentro da area preparada.</summary>
internal readonly record struct SituacaoDoDisco(bool Dados, bool Anterior, bool Area);

internal enum AcaoDaRecuperacao
{
    /// <summary>Revalida a area e faz as duas renomeacoes (comecando por <c>dados</c> para <c>dados.anterior</c>).</summary>
    Trocar,

    /// <summary>Estava entre as duas renomeacoes: revalida a area e faz so a segunda.</summary>
    CompletarTroca,

    /// <summary>As duas renomeacoes foram feitas: confere o banco novo e termina (limpa); se a conferencia falhar, desfaz.</summary>
    ConferirETerminar,

    /// <summary>O banco ja foi conferido: so falta a limpeza (e <c>quick_check</c> de novo antes de apagar a copia anterior).</summary>
    TerminarLimpeza,

    /// <summary>Desfaz: <c>dados</c> (o novo) sai do caminho e <c>dados.anterior</c> volta a ser <c>dados</c>.</summary>
    Reverter,

    /// <summary>So devolve <c>dados.anterior</c> como <c>dados</c> (nao ha <c>dados</c> nem area para completar a troca) e limpa.</summary>
    RestaurarAnterior,

    /// <summary>Nada foi trocado: apaga a area e o diario e informa o erro. <c>dados</c> e <c>dados.anterior</c> ficam como estao.</summary>
    Cancelar,

    /// <summary>A restauracao ja falhou e foi desfeita; so falta limpar a area e o diario e informar o erro do diario.</summary>
    FinalizarFalha,

    /// <summary>Combinacao impossivel ou ambigua: nao apaga nem renomeia NADA e informa.</summary>
    Ambiguo,
}

/// <summary>
/// A maquina de estados da recuperacao (ARCHITECTURE 5.5, passo 4), como funcao pura: (estado do diario, situacao do disco) para acao.
/// O disco manda: o diario so diz de onde a execucao anterior parou; para <c>trocando</c> e os estados depois dele a decisao olha as pastas.
/// <c>null</c> no estado = diario ilegivel ou rejeitado. Regra geral: onde ha duvida, nada e apagado.
///
/// <code>
/// estado               D A R   acao                          erro
/// -------------------- ------- ----------------------------- ------------------
/// pronto-para-trocar   1 0 1   Trocar
///                      1 0 0   Cancelar                      area_alterada
///                      1 1 *   Cancelar                      anterior_pendente
///                      0 1 0   RestaurarAnterior             troca_falhou
///                      0 * *   Ambiguo                       estado_ambiguo
/// trocando             1 0 1   Trocar            (antes da 1a renomeacao)
///                      0 1 1   CompletarTroca    (entre as duas)
///                      1 1 0   ConferirETerminar (depois da 2a)
///                      1 0 0   Cancelar                      area_alterada
///                      0 1 0   RestaurarAnterior             troca_falhou
///                      1 1 1, 0 0 *  Ambiguo                 estado_ambiguo
/// trocado              1 * 0   ConferirETerminar
///                      0 1 0   RestaurarAnterior             troca_falhou
///                      qualquer R=1, 0 0 *  Ambiguo          estado_ambiguo
/// concluido            1 * 0   TerminarLimpeza
///                      0 1 0   RestaurarAnterior             troca_falhou
///                      R=1, 0 0 *   Ambiguo                  estado_ambiguo
/// revertendo           1 1 *   Reverter
///                      0 1 *   RestaurarAnterior             troca_falhou
///                      1 0 *   FinalizarFalha
///                      0 0 *   Ambiguo                       dados_irrecuperaveis
/// falhou               1 * *   FinalizarFalha
///                      0 1 *   RestaurarAnterior             troca_falhou
///                      0 0 *   Ambiguo                       dados_irrecuperaveis
/// preparando           1 * *   Cancelar                      area_alterada
///                      0 1 0   RestaurarAnterior             troca_falhou
///                      outros  Ambiguo                       estado_ambiguo
/// ilegivel (null)      1 0 *   Cancelar                      diario_invalido
///                      0 1 *   RestaurarAnterior             diario_invalido
///                      1 1 *   Ambiguo                       diario_invalido
///                      0 0 *   Ambiguo                       diario_invalido
/// </code>
/// D = dados existe, A = dados.anterior existe, R = area\dados existe (1 = sim, 0 = nao, * = tanto faz).
/// </summary>
internal static class MaquinaDaRecuperacao
{
    public static (AcaoDaRecuperacao Acao, CodigoErro? Erro) Decidir(EstadoDoDiario? estado, SituacaoDoDisco disco)
    {
        var (d, a, r) = (disco.Dados, disco.Anterior, disco.Area);
        var ambiguo = (AcaoDaRecuperacao.Ambiguo, (CodigoErro?)CodigosDeErro.Restauracao.EstadoAmbiguo);
        var restaurar = (AcaoDaRecuperacao.RestaurarAnterior, (CodigoErro?)CodigosDeErro.Restauracao.TrocaFalhou);
        var irrecuperavel = (AcaoDaRecuperacao.Ambiguo, (CodigoErro?)CodigosDeErro.Restauracao.DadosIrrecuperaveis);

        if (estado is null)
        {
            var invalido = (CodigoErro?)CodigosDeErro.Restauracao.DiarioInvalido;
            return (d, a) switch
            {
                (true, false) => (AcaoDaRecuperacao.Cancelar, invalido),
                (false, true) => (AcaoDaRecuperacao.RestaurarAnterior, invalido),
                _ => (AcaoDaRecuperacao.Ambiguo, invalido),
            };
        }

        return estado.Value switch
        {
            EstadoDoDiario.ProntoParaTrocar => (d, a, r) switch
            {
                (true, false, true) => (AcaoDaRecuperacao.Trocar, null),
                (true, false, false) => (AcaoDaRecuperacao.Cancelar, CodigosDeErro.Restauracao.AreaAlterada),
                (true, true, _) => (AcaoDaRecuperacao.Cancelar, CodigosDeErro.Restauracao.AnteriorPendente),
                (false, true, false) => restaurar,
                _ => ambiguo,
            },
            EstadoDoDiario.Trocando => (d, a, r) switch
            {
                (true, false, true) => (AcaoDaRecuperacao.Trocar, null),
                (false, true, true) => (AcaoDaRecuperacao.CompletarTroca, null),
                (true, true, false) => (AcaoDaRecuperacao.ConferirETerminar, null),
                (true, false, false) => (AcaoDaRecuperacao.Cancelar, CodigosDeErro.Restauracao.AreaAlterada),
                (false, true, false) => restaurar,
                _ => ambiguo,
            },
            EstadoDoDiario.Trocado => (d, a, r) switch
            {
                (true, _, false) => (AcaoDaRecuperacao.ConferirETerminar, null),
                (false, true, false) => restaurar,
                _ => ambiguo,
            },
            EstadoDoDiario.Concluido => (d, a, r) switch
            {
                (true, _, false) => (AcaoDaRecuperacao.TerminarLimpeza, null),
                (false, true, false) => restaurar,
                _ => ambiguo,
            },
            EstadoDoDiario.Revertendo => (d, a) switch
            {
                (true, true) => (AcaoDaRecuperacao.Reverter, CodigosDeErro.Restauracao.TrocaFalhou),
                (false, true) => restaurar,
                (true, false) => (AcaoDaRecuperacao.FinalizarFalha, null),
                _ => irrecuperavel,
            },
            EstadoDoDiario.Falhou => (d, a) switch
            {
                (true, _) => (AcaoDaRecuperacao.FinalizarFalha, null),
                (false, true) => restaurar,
                _ => irrecuperavel,
            },
            EstadoDoDiario.Preparando => (d, a, r) switch
            {
                (true, _, _) => (AcaoDaRecuperacao.Cancelar, CodigosDeErro.Restauracao.AreaAlterada),
                (false, true, false) => restaurar,
                _ => ambiguo,
            },
            _ => ambiguo,
        };
    }
}
