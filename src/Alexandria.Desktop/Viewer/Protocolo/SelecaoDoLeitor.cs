using Alexandria.Domain;

namespace Alexandria.Desktop.Viewer.Protocolo;

/// <summary>
/// O que a selecao do usuario cobre numa pagina: retangulos normalizados (espaco da pagina sem rotacao, origem no canto superior
/// esquerdo, ARCHITECTURE 3.4, ja mesclados por linha) e a citacao (texto da camada de texto; informativa, POC-1 R5).
/// </summary>
public sealed record PaginaSelecionada(int Pagina, IReadOnlyList<RetanguloNormalizado> Retangulos, string Citacao)
{
    public bool Equals(PaginaSelecionada? other) =>
        other is not null && Pagina == other.Pagina && string.Equals(Citacao, other.Citacao, StringComparison.Ordinal)
        && Retangulos.SequenceEqual(other.Retangulos);

    public override int GetHashCode() => HashCode.Combine(Pagina, Citacao, Retangulos.Count);
}

/// <summary>
/// Selecao atual do leitor (evento <c>selecaoMudou</c>, ARCHITECTURE 3.2). Sem selecao: <see cref="Vazia"/>. Com selecao, 1 ou 2
/// <see cref="Paginas"/> em ordem crescente (nenhuma, so se <see cref="Incompleta"/>). <see cref="Incompleta"/> quer dizer que a descricao NAO cobre toda a selecao (mais de
/// 2 paginas, pagina sem camada de texto carregada, retangulos acima de 500 ou citacao acima do limite): nunca grave um destaque
/// a partir dela (<see cref="PodeGravar"/>). Quando incompleta, <see cref="Paginas"/> e so o que deu para descrever (as pontas) e pode
/// estar vazia (nenhuma ponta tinha camada de texto pronta): o aviso ainda e devido.
/// </summary>
public sealed record SelecaoDoLeitor(bool TemSelecao, IReadOnlyList<PaginaSelecionada> Paginas, bool Incompleta)
{
    public static SelecaoDoLeitor Vazia { get; } = new(false, [], false);

    /// <summary>Selecao inteira e descrita: so dela pode sair um destaque (E4-2).</summary>
    public bool PodeGravar => TemSelecao && !Incompleta;

    /// <summary>Citacao de todas as paginas, em ordem, separadas por um espaco (para mostrar; cada pagina guarda a sua).</summary>
    public string Citacao => string.Join(' ', Paginas.Select(p => p.Citacao));

    public bool Equals(SelecaoDoLeitor? other) =>
        other is not null && TemSelecao == other.TemSelecao && Incompleta == other.Incompleta && Paginas.SequenceEqual(other.Paginas);

    public override int GetHashCode() => HashCode.Combine(TemSelecao, Incompleta, Paginas.Count);
}
