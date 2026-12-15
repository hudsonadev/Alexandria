namespace Alexandria.Application.Backup;

/// <summary>
/// O que o aplicativo esta fazendo de longo com a biblioteca inteira (E6-5). So uma coisa por vez. Cada estado diz o que fica recusado
/// (ver <see cref="ICoordenadorDeBackup.RecusarEscrita"/>).
/// </summary>
public enum EstadoDoBackup
{
    /// <summary>Nada em andamento: tudo liberado.</summary>
    Ocioso,

    /// <summary>Um backup esta rodando. Importar, remover e editar sao recusados; ler e anotar continuam.</summary>
    FazendoBackup,

    /// <summary>Uma restauracao esta sendo preparada (nada mudou em <c>dados\</c>). Importar, remover e editar sao recusados; ler e anotar continuam.</summary>
    PreparandoRestauracao,

    /// <summary>
    /// A restauracao esta agendada e so falta reiniciar. Tudo o que grava no banco e recusado (inclusive posicao, marcadores, destaques e
    /// notas): seria perdido na troca. Sai deste estado por <see cref="IServicoDeBackup.CancelarRestauracaoAgendadaAsync"/> ou reiniciando.
    /// </summary>
    AguardandoReinicio,
}

public enum TipoDeOperacaoDeBackup
{
    Backup,
    Restauracao,
}

/// <summary>Quanto uma gravacao mexe na biblioteca (decide se um estado a recusa).</summary>
public enum TipoDeEscrita
{
    /// <summary>Importar, remover e editar metadados: mexem nos PDFs de <c>dados\</c> e/ou no cadastro dos livros.</summary>
    Estrutural,

    /// <summary>Posicao de leitura, marcadores, destaques e notas: o snapshot do backup e consistente, entao so a restauracao agendada as recusa.</summary>
    Conteudo,
}

public enum MotivoDaMudancaDeEstado
{
    Iniciada,
    Concluida,
    Cancelada,

    /// <summary>A operacao terminou com erro ou foi abandonada sem ser concluida (o coordenador volta a <see cref="EstadoDoBackup.Ocioso"/> do mesmo jeito).</summary>
    Falhou,
    RestauracaoAgendada,
    RestauracaoDesistida,
}

/// <summary>O estado mudou. Serve de aviso: leia <see cref="ICoordenadorDeBackup.Estado"/> para o valor de agora.</summary>
public sealed record MudancaDeEstadoDoBackup(EstadoDoBackup Anterior, EstadoDoBackup Atual, MotivoDaMudancaDeEstado Motivo, Guid? RestauracaoAgendada);
