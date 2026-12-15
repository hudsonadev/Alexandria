using Alexandria.Domain;

namespace Alexandria.Application.Leitura;

/// <summary>
/// O que uma selecao vai gravar: os destaques novos (um por pagina nao repetida), quantas paginas ja estavam destacadas e, quando a
/// PRIMEIRA pagina era repetida, os destaques existentes que cobrem o trecho dela (do que cobre mais para o que cobre menos).
/// </summary>
internal sealed record PlanoDeDestaques(IReadOnlyList<Destaque> Novos, int Repetidos, IReadOnlyList<Destaque> CobrindoOPrimeiro);

/// <summary>Validacao e planejamento da selecao, compartilhados por <see cref="CriarDestaque"/> e <see cref="CriarNota"/> (as regras sao as mesmas).</summary>
internal static class SelecaoParaDestaques
{
    /// <summary>1 a 2 paginas adjacentes e crescentes; 1 a 500 retangulos por pagina; citacao nao vazia e dentro do limite, sem controle.</summary>
    public static bool Valida(IReadOnlyList<TrechoParaDestacar>? trechos)
    {
        if (trechos is null || trechos.Count is < 1 or > LimitesDeDestaque.PaginasPorSelecao)
        {
            return false;
        }

        for (var i = 0; i < trechos.Count; i++)
        {
            var t = trechos[i];
            if (t is null || t.Pagina.Valor < 1 || (i > 0 && t.Pagina.Valor != trechos[i - 1].Pagina.Valor + 1))
            {
                return false;
            }

            if (t.Retangulos is null || t.Retangulos.Count is < 1 or > LimitesDeDestaque.RetangulosPorDestaque)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(t.Citacao) || t.Citacao.Length > LimitesDeDestaque.CaracteresDaCitacao || t.Citacao.Any(char.IsControl))
            {
                return false;
            }
        }

        return true;
    }

    public static PlanoDeDestaques Planejar(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, IReadOnlyList<Destaque> jaExistentes, DateTimeOffset agora)
    {
        var novos = new List<Destaque>();
        var cobrindo = new List<Destaque>();
        var repetidos = 0;
        for (var i = 0; i < trechos.Count; i++)
        {
            var trecho = trechos[i];
            var daPagina = jaExistentes.Where(d => d.Pagina == trecho.Pagina).ToList();
            var retangulosDaPagina = daPagina.SelectMany(d => d.Retangulos).ToList();
            if (GeometriaDeDestaques.FracaoCoberta(trecho.Retangulos, retangulosDaPagina) >= CriarDestaque.LimiteDeRepeticao)
            {
                repetidos++;
                if (i == 0)
                {
                    cobrindo.AddRange(daPagina
                        .Select(d => (Destaque: d, Cobertura: GeometriaDeDestaques.FracaoCoberta(trecho.Retangulos, d.Retangulos)))
                        .Where(x => x.Cobertura > 0)
                        .OrderByDescending(x => x.Cobertura)
                        .Select(x => x.Destaque));
                }

                continue;
            }

            novos.Add(Destaque.Novo(livro, trecho.Pagina, trecho.Retangulos, trecho.Citacao, agora));
        }

        return new PlanoDeDestaques(novos, repetidos, cobrindo);
    }

    /// <summary>O banco guarda milissegundos: o objeto devolvido ja nasce igual ao lido.</summary>
    public static DateTimeOffset AgoraEmMilissegundos(TimeProvider tempo)
    {
        var agora = tempo.GetUtcNow();
        return agora.AddTicks(-(agora.Ticks % TimeSpan.TicksPerMillisecond));
    }
}
