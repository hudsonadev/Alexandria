using Alexandria.Application.Capas;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Domain;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Alexandria.Desktop.Estante;

// Editar informacoes (RF-003) e remover (RF-026) a partir da grade: F2, Del e menu do livro.
public sealed partial class EstanteViewModel
{
    [RelayCommand]
    private async Task EditarLivroAsync(LivroItemViewModel? item)
    {
        if (item is not { EhLivro: true, Id: { } id })
        {
            return;
        }

        await ComSegurancaAsync(async () =>
        {
            var capa = await CapaParaEdicaoAsync(id, item).ConfigureAwait(true);
            var dialogo = new EdicaoViewModel(item.Titulo, item.Autor, novos => EmSegundoPlano(() => _editar.ExecutarAsync(id, novos, CancellationToken.None)), capa);
            try
            {
                await Dialogos.MostrarAsync(dialogo).ConfigureAwait(true);
            }
            finally
            {
                dialogo.Dispose();
            }

            if (dialogo.LivroNaoEncontrado)
            {
                Avisos.Publicar(new AvisoViewModel("O livro não está mais na biblioteca", null, IconeDoAviso.Nenhum, ehErro: true, podeFechar: true));
            }

            if (dialogo.Salvou || dialogo.LivroNaoEncontrado)
            {
                await RecarregarAsync().ConfigureAwait(true);
            }
        }).ConfigureAwait(true);
    }

    /// <summary>A secao "Capa" do dialogo: precisa da escolha salva. Sem os servicos da capa (ou se a leitura falha) o dialogo abre sem a secao.</summary>
    private async Task<CapaNaEdicaoViewModel?> CapaParaEdicaoAsync(LivroId id, LivroItemViewModel item)
    {
        if (_obterCapa is null || _definirCapa is null)
        {
            return null;
        }

        var salva = await EmSegundoPlano(() => _obterCapa.ExecutarAsync(id, CancellationToken.None)).ConfigureAwait(true);
        if (salva.Falhou)
        {
            _log.LogWarning("Estante: a escolha da capa nao foi lida ({Codigo}); Editar informacoes abre sem a secao Capa.", salva.Erro.Codigo.Valor);
            return null;
        }

        return new CapaNaEdicaoViewModel(id, salva.Valor, new DadosDaCapaDesenhada(item.Paleta, item.TituloDaCapa, item.AutorDaCapa), _definirCapa, _miniaturas);
    }

    [RelayCommand]
    private async Task RemoverLivroAsync(LivroItemViewModel? item)
    {
        if (item is not { EhLivro: true, Id: { } id })
        {
            return;
        }

        await ComSegurancaAsync(() => RemoverPorIdAsync(id, item.Titulo)).ConfigureAwait(true);
    }

    /// <summary>
    /// A remocao pedida pela tela de erro "arquivo ausente" do Leitor: o mesmo fluxo da Estante (previa, dialogo, remocao, aviso), na variante
    /// sem PDF quando o arquivo nao esta na pasta. <c>true</c> se o livro saiu da biblioteca; <c>false</c> se a pessoa cancelou ou falhou
    /// (o aviso de falha ja foi publicado).
    /// </summary>
    public async Task<bool> RemoverLivroPeloLeitorAsync(LivroId id, string? titulo = null)
    {
        var removido = false;
        await ComSegurancaAsync(async () => removido = await RemoverPorIdAsync(id, titulo ?? "este livro").ConfigureAwait(true)).ConfigureAwait(true);
        return removido;
    }

    private async Task<bool> RemoverPorIdAsync(LivroId id, string tituloParaOAviso)
    {
        var previsao = await EmSegundoPlano(() => _previsao.ExecutarAsync(id, CancellationToken.None)).ConfigureAwait(true);
        if (previsao.Falhou)
        {
            await AoFalharARemocaoAsync(tituloParaOAviso, previsao.Erro.Codigo).ConfigureAwait(true);
            return false;
        }

        var dialogo = new RemocaoViewModel(previsao.Valor.Titulo, previsao.Valor.Contagem, previsao.Valor.PdfPresente);
        await Dialogos.MostrarAsync(dialogo).ConfigureAwait(true);
        if (!dialogo.Confirmado)
        {
            return false;
        }

        var resultado = await EmSegundoPlano(() => _remover.ExecutarAsync(id, dialogo.Modo, CancellationToken.None)).ConfigureAwait(true);
        if (resultado.Falhou)
        {
            await AoFalharARemocaoAsync(tituloParaOAviso, resultado.Erro.Codigo).ConfigureAwait(true);
            return false;
        }

        await RecarregarAsync().ConfigureAwait(true);
        PublicarQuandoVisivel(AvisoDeRemocao(resultado.Valor)); // pelo Leitor: aparece quando a Estante voltar
        return true;
    }

    private async Task AoFalharARemocaoAsync(string titulo, CodigoErro codigo)
    {
        if (codigo == CodigosDeErro.Catalogo.LivroNaoEncontrado)
        {
            Avisos.Publicar(new AvisoViewModel("O livro não está mais na biblioteca", null, IconeDoAviso.Nenhum, ehErro: true, podeFechar: true));
            await RecarregarAsync().ConfigureAwait(true);
            return;
        }

        Avisos.Publicar(new AvisoViewModel($"Não deu para remover “{titulo}”", "O livro e o PDF continuam como estavam.", IconeDoAviso.Nenhum, ehErro: true, podeFechar: true));
    }

    /// <summary>
    /// "“Odisseia” saiu da biblioteca" + "2 marcadores, 3 destaques e 1 nota apagados. O PDF continua na pasta da biblioteca." (lixeira no
    /// lugar do X). Se o PDF nao foi para a Lixeira, o aviso diz que ele continua na pasta. Sem PDF para tratar (apagado por fora e o livro
    /// saiu so da biblioteca) a frase do PDF nao aparece; sem marcas e sem frase do PDF, so a primeira linha.
    /// </summary>
    internal static AvisoViewModel AvisoDeRemocao(RelatorioRemocao relatorio)
    {
        var apagadas = FormatadorDeTextos.AnotacoesApagadas(relatorio.Contagem.Marcadores, relatorio.Contagem.Destaques, relatorio.Contagem.Notas);
        var pdf = relatorio.Pdf switch
        {
            DestinoDoPdf.ContinuaNaPasta => "O PDF continua na pasta da biblioteca.",
            DestinoDoPdf.EnviadoParaLixeira => "O PDF foi para a Lixeira do Windows.",
            DestinoDoPdf.JaNaoEstavaNaPasta => relatorio.Modo == ModoRemocao.ApagarTambemOPdf ? "O PDF já não estava na pasta da biblioteca." : null,
            _ => "O PDF não foi para a Lixeira e continua na pasta da biblioteca.",
        };
        var partes = new List<string>(2);
        if (apagadas is not null)
        {
            partes.Add(apagadas + ".");
        }

        if (pdf is not null)
        {
            partes.Add(pdf);
        }

        var detalhe = partes.Count == 0 ? null : string.Join(" ", partes);
        var temProblema = relatorio.Pdf == DestinoDoPdf.NaoFoiParaALixeira;
        return new AvisoViewModel($"“{relatorio.Titulo}” saiu da biblioteca", detalhe, IconeDoAviso.Lixeira, ficaAteFechar: temProblema);
    }
}
