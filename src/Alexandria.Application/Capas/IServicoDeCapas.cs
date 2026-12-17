using Alexandria.Domain;

namespace Alexandria.Application.Capas;

public enum EstadoDaCapa
{
    /// <summary>Mostrar a capa desenhada: o livro escolheu "capa desenhada", ou nao ha imagem nem como gerar (sem PDF e sem cache, PDF alterado, falha ao gerar).</summary>
    Desenhada,

    /// <summary>A miniatura esta sendo gerada em segundo plano; <see cref="IServicoDeCapas.CapaPronta"/> avisa quando acabar (mostrar a desenhada no lugar, sem spinner).</summary>
    Gerando,

    /// <summary>A miniatura existe no cache: <see cref="CapaDoCache.CaminhoDoJpeg"/>, <see cref="CapaDoCache.Largura"/> e <see cref="CapaDoCache.Altura"/> (pixels do JPEG).</summary>
    Pronta,
}

/// <summary>Resposta de <see cref="IServicoDeCapas.ObterAsync"/>. O JPEG tem 336 px de altura; a largura de tela vem de <see cref="MedidasDaCapa.Largura"/>.</summary>
public sealed record CapaDoCache(EstadoDaCapa Estado, string? CaminhoDoJpeg = null, int Largura = 0, int Altura = 0)
{
    public static readonly CapaDoCache Desenhada = new(EstadoDaCapa.Desenhada);

    public static readonly CapaDoCache Gerando = new(EstadoDaCapa.Gerando);
}

/// <summary>O desfecho de uma geracao em segundo plano: <see cref="Capa"/> e <see cref="EstadoDaCapa.Pronta"/> ou, se falhou, <see cref="EstadoDaCapa.Desenhada"/>.</summary>
public sealed class CapaProntaEventArgs(LivroId livro, CapaDoCache capa) : EventArgs
{
    public LivroId Livro { get; } = livro;

    public CapaDoCache Capa { get; } = capa;
}

/// <summary>
/// A capa de cada livro na Estante (DEC-055, CAPA-DO-LIVRO 3): do cache, gerada em segundo plano (uma por vez, fila limitada) ou desenhada. Nunca lanca por livro, PDF,
/// extrator ou disco: o pior caso e <see cref="EstadoDaCapa.Desenhada"/>.
/// </summary>
public interface IServicoDeCapas
{
    /// <summary>
    /// Estado da capa do livro agora, sem esperar a geracao. Do cache: <see cref="EstadoDaCapa.Pronta"/> (a interface troca sem animacao). Sem cache e com PDF: pede a geracao e
    /// responde <see cref="EstadoDaCapa.Gerando"/> (o resultado chega em <see cref="CapaPronta"/>, com o fade de 200 ms). Sem PDF e sem cache, PDF alterado ainda nao aceito
    /// (tamanho diferente do importado: nao se gera capa nova de arquivo que o aplicativo nao aceitou), escolha "capa desenhada" ou falha recente: <see cref="EstadoDaCapa.Desenhada"/>.
    /// Chamar de novo depois de mudar a escolha da capa e o jeito de pedir a nova imagem (a chave do cache muda com a pagina).
    /// </summary>
    Task<CapaDoCache> ObterAsync(LivroId id, CancellationToken ct);

    /// <summary>
    /// Termina uma geracao pedida por <see cref="ObterAsync"/>. Disparado numa thread de segundo plano (a interface despacha para a sua thread). Falha ao gerar tambem dispara,
    /// com <see cref="EstadoDaCapa.Desenhada"/>.
    /// </summary>
    event EventHandler<CapaProntaEventArgs>? CapaPronta;

    /// <summary>Varredura de orfaos na partida: apaga do cache o que nao pertence a nenhum livro (hash fora do banco). Devolve quantos arquivos apagou; falha do banco = 0 e nada e apagado.</summary>
    Task<int> VarrerOrfaosAsync(CancellationToken ct);
}
