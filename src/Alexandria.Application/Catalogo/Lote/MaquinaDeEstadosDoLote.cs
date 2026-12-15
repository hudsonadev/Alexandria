namespace Alexandria.Application.Catalogo;

/// <summary>Estado de uma importacao em lote (E2-4).</summary>
public enum EstadoDoLote
{
    /// <summary>Nenhum lote rodou ainda.</summary>
    Ociosa,

    /// <summary>Processando a fila, um arquivo por vez.</summary>
    EmAndamento,

    /// <summary>Esperando o usuario decidir o que fazer com um arquivo repetido (DEC-003).</summary>
    AguardandoDecisao,

    /// <summary>Cancelamento pedido: o item corrente esta sendo desfeito e nenhum outro comeca.</summary>
    Cancelando,

    /// <summary>O ultimo lote terminou (por fim da fila ou por cancelamento). Um novo lote pode comecar.</summary>
    Concluida,
}

/// <summary>O que pode acontecer com um lote. Cada evento so vale em certos estados (ver <see cref="MaquinaDeEstadosDoLote"/>).</summary>
public enum EventoDoLote
{
    Iniciar,
    PedirDecisao,
    ReceberDecisao,
    Cancelar,
    Concluir,
}

/// <summary>
/// Tabela de transicoes do lote, segura entre threads (o cancelamento chega de outra thread):
/// <code>
/// Ociosa | Concluida  --Iniciar-->        EmAndamento
/// EmAndamento         --PedirDecisao-->   AguardandoDecisao
/// AguardandoDecisao   --ReceberDecisao--> EmAndamento
/// Cancelando          --ReceberDecisao--> Cancelando   (a resposta chega depois do cancelamento: so encerra a espera)
/// EmAndamento | AguardandoDecisao | Cancelando --Cancelar--> Cancelando
/// EmAndamento | Cancelando --Concluir--> Concluida
/// </code>
/// Qualquer outra combinacao e recusada: <see cref="Aplicar"/> devolve false e o estado nao muda. Em especial,
/// <c>Iniciar</c> com um lote rodando e a recusa de lotes concorrentes.
/// </summary>
public sealed class MaquinaDeEstadosDoLote
{
    private readonly object _trava = new();
    private EstadoDoLote _estado = EstadoDoLote.Ociosa;

    public EstadoDoLote Estado
    {
        get
        {
            lock (_trava)
            {
                return _estado;
            }
        }
    }

    /// <summary>Aplica o evento. Devolve false (sem mudar nada) se ele nao e permitido no estado atual.</summary>
    public bool Aplicar(EventoDoLote evento)
    {
        lock (_trava)
        {
            var proximo = Proximo(_estado, evento);
            if (proximo is null)
            {
                return false;
            }

            _estado = proximo.Value;
            return true;
        }
    }

    /// <summary>A tabela pura, para teste exaustivo. Null = transicao proibida.</summary>
    public static EstadoDoLote? Proximo(EstadoDoLote estado, EventoDoLote evento) => (estado, evento) switch
    {
        (EstadoDoLote.Ociosa or EstadoDoLote.Concluida, EventoDoLote.Iniciar) => EstadoDoLote.EmAndamento,
        (EstadoDoLote.EmAndamento, EventoDoLote.PedirDecisao) => EstadoDoLote.AguardandoDecisao,
        (EstadoDoLote.AguardandoDecisao, EventoDoLote.ReceberDecisao) => EstadoDoLote.EmAndamento,
        (EstadoDoLote.Cancelando, EventoDoLote.ReceberDecisao) => EstadoDoLote.Cancelando,
        (EstadoDoLote.EmAndamento or EstadoDoLote.AguardandoDecisao or EstadoDoLote.Cancelando, EventoDoLote.Cancelar) => EstadoDoLote.Cancelando,
        (EstadoDoLote.EmAndamento or EstadoDoLote.Cancelando, EventoDoLote.Concluir) => EstadoDoLote.Concluida,
        _ => null,
    };
}
