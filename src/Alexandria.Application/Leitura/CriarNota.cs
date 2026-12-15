using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Leitura;

/// <summary>Cria as notas do E4-3 (ver <see cref="ICriarNota"/>). Cada metodo e uma transacao curta de escrita (BEGIN IMMEDIATE).</summary>
public sealed class CriarNota : ICriarNota
{
    private readonly IFabricaDeUnidadeDeTrabalho _fabrica;
    private readonly TimeProvider _tempo;
    private readonly ILogger<CriarNota> _log;

    public CriarNota(IFabricaDeUnidadeDeTrabalho fabrica, TimeProvider tempo, ILogger<CriarNota> log)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _tempo = tempo ?? throw new ArgumentNullException(nameof(tempo));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public async Task<Resultado<NotaDaSelecao>> DeSelecaoAsync(LivroId livro, IReadOnlyList<TrechoParaDestacar> trechos, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!SelecaoParaDestaques.Valida(trechos))
        {
            _log.LogWarning("Leitura: selecao recusada ao anotar no livro {LivroId}; nada foi gravado.", livro);
            return Falha<NotaDaSelecao>(CodigosDeErro.Destaques.SelecaoInvalida);
        }

        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var existente = await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false);
            if (existente is null)
            {
                return Falha<NotaDaSelecao>(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            if (trechos.Any(t => t.Pagina.Valor > existente.TotalPaginas))
            {
                _log.LogWarning("Leitura: pagina fora do livro {LivroId} ({Total} paginas); nada foi anotado.", livro, existente.TotalPaginas);
                return Falha<NotaDaSelecao>(CodigosDeErro.Destaques.PaginaInvalida);
            }

            var jaExistentes = await trabalho.Destaques.ListarAsync(livro, ct).ConfigureAwait(false);
            var agora = SelecaoParaDestaques.AgoraEmMilissegundos(_tempo);
            var plano = SelecaoParaDestaques.Planejar(livro, trechos, jaExistentes, agora);
            if (jaExistentes.Count + plano.Novos.Count > LimitesDeDestaque.PorLivro)
            {
                _log.LogWarning("Leitura: o livro {LivroId} atingiu o limite de {Limite} destaques; nada foi gravado.", livro, LimitesDeDestaque.PorLivro);
                return Falha<NotaDaSelecao>(CodigosDeErro.Destaques.LimiteDoLivro);
            }

            // O destaque da nota e o da PRIMEIRA pagina: o novo, ou (trecho ja destacado) o existente que o cobre e ainda esta sem nota.
            var primeira = trechos[0].Pagina;
            var novoDaPrimeira = plano.Novos.FirstOrDefault(d => d.Pagina == primeira);
            Destaque? alvo = novoDaPrimeira;
            NotaDoLivro? notaQueJaExiste = null;
            if (alvo is null)
            {
                foreach (var candidato in plano.CobrindoOPrimeiro)
                {
                    var daquele = await trabalho.Notas.ObterDoDestaqueAsync(livro, candidato.Id, ct).ConfigureAwait(false);
                    if (daquele is null)
                    {
                        alvo = candidato;
                        break;
                    }

                    notaQueJaExiste ??= daquele; // o que cobre mais, se todos ja tiverem nota
                }

                if (alvo is null && notaQueJaExiste is null)
                {
                    return Falha<NotaDaSelecao>(CodigosDeErro.Destaques.SelecaoInvalida); // defeito: repeticao sem destaque que cubra
                }
            }

            var notasNoLivro = await trabalho.Notas.ContarAsync(livro, ct).ConfigureAwait(false);
            if (alvo is not null && notasNoLivro >= LimitesDeNota.PorLivro)
            {
                _log.LogWarning("Leitura: o livro {LivroId} atingiu o limite de {Limite} notas; nada foi gravado.", livro, LimitesDeNota.PorLivro);
                return Falha<NotaDaSelecao>(CodigosDeErro.Notas.LimiteDoLivro);
            }

            foreach (var destaque in plano.Novos)
            {
                await trabalho.Destaques.InserirAsync(destaque, existente.Hash, ct).ConfigureAwait(false);
            }

            NotaDoLivro nota;
            var nova = alvo is not null;
            if (alvo is not null)
            {
                var anotacao = Anotacao.NovaDeDestaque(livro, alvo.Pagina, alvo.Id, string.Empty, agora);
                await trabalho.Notas.InserirAsync(anotacao, ct).ConfigureAwait(false);
                nota = new NotaDoLivro(anotacao, alvo.Citacao);
            }
            else
            {
                nota = notaQueJaExiste!;
            }

            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<NotaDaSelecao>.Ok(new NotaDaSelecao(
                nota, nova, plano.Novos, plano.Repetidos, jaExistentes.Count + plano.Novos.Count, notasNoLivro + (nova ? 1 : 0)));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a nota da selecao do livro {LivroId}; nada foi gravado.", livro);
            return Falha<NotaDaSelecao>(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    public async Task<Resultado<NotaObtida>> DePaginaAsync(LivroId livro, NumeroPagina pagina, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (pagina.Valor < 1)
        {
            return Falha<NotaObtida>(CodigosDeErro.Notas.PaginaInvalida);
        }

        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            var existente = await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false);
            if (existente is null)
            {
                return Falha<NotaObtida>(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            if (pagina.Valor > existente.TotalPaginas)
            {
                return Falha<NotaObtida>(CodigosDeErro.Notas.PaginaInvalida);
            }

            if (await trabalho.Notas.ContarAsync(livro, ct).ConfigureAwait(false) >= LimitesDeNota.PorLivro)
            {
                return Falha<NotaObtida>(CodigosDeErro.Notas.LimiteDoLivro);
            }

            var anotacao = Anotacao.NovaDePagina(livro, pagina, string.Empty, SelecaoParaDestaques.AgoraEmMilissegundos(_tempo));
            await trabalho.Notas.InserirAsync(anotacao, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<NotaObtida>.Ok(new NotaObtida(new NotaDoLivro(anotacao, null), true));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a nota de pagina do livro {LivroId}; nada foi gravado.", livro);
            return Falha<NotaObtida>(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    public async Task<Resultado<NotaObtida>> DoDestaqueAsync(LivroId livro, Guid destaqueId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await using var trabalho = await _fabrica.CriarAsync(ct).ConfigureAwait(false);
            if (await trabalho.Livros.ObterAsync(livro, ct).ConfigureAwait(false) is null)
            {
                return Falha<NotaObtida>(CodigosDeErro.Catalogo.LivroNaoEncontrado);
            }

            var destaque = (await trabalho.Destaques.ListarAsync(livro, ct).ConfigureAwait(false)).FirstOrDefault(d => d.Id == destaqueId);
            if (destaque is null)
            {
                return Falha<NotaObtida>(CodigosDeErro.Notas.DestaqueNaoEncontrado);
            }

            if (await trabalho.Notas.ObterDoDestaqueAsync(livro, destaqueId, ct).ConfigureAwait(false) is { } daquele)
            {
                return Resultado<NotaObtida>.Ok(new NotaObtida(daquele, false));
            }

            if (await trabalho.Notas.ContarAsync(livro, ct).ConfigureAwait(false) >= LimitesDeNota.PorLivro)
            {
                return Falha<NotaObtida>(CodigosDeErro.Notas.LimiteDoLivro);
            }

            var anotacao = Anotacao.NovaDeDestaque(livro, destaque.Pagina, destaque.Id, string.Empty, SelecaoParaDestaques.AgoraEmMilissegundos(_tempo));
            await trabalho.Notas.InserirAsync(anotacao, ct).ConfigureAwait(false);
            await trabalho.ConfirmarAsync(ct).ConfigureAwait(false);
            return Resultado<NotaObtida>.Ok(new NotaObtida(new NotaDoLivro(anotacao, destaque.Citacao), true));
        }
        catch (FalhaDePersistenciaException e)
        {
            _log.LogWarning(e, "Leitura: o banco recusou a nota do destaque no livro {LivroId}; nada foi gravado.", livro);
            return Falha<NotaObtida>(CodigosDeErro.Persistencia.FalhaAoGravar);
        }
    }

    private static Resultado<T> Falha<T>(CodigoErro codigo) => Resultado<T>.Falha(CodigosDeErro.ErroPadrao(codigo));
}
